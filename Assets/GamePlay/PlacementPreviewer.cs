using System;
using System.Collections.Generic;
using System.Linq;
using PetParty.Commands;
using PetParty.Core;
using PetParty.Save;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PetParty.Placement
{

    /// <summary>放置预览的临时驱动：输入 → 位姿 → 幽灵；松手才提交到 RoomModel。D5 会被状态机替换。</summary>
    public sealed class PlacementPreviewer : MonoBehaviour
    {
        [SerializeField] Camera _camera;
        [SerializeField] Transform _furnitureRoot;
        [SerializeField] float _groundY = 0f;
        [SerializeField] float _cellSize = 0.5f;
        [SerializeField] Vector2 _roomSizeXZ = new Vector2(10f, 10f);
        [SerializeField] Material _ghostMaterial;
        [SerializeField] int _ghostLayer = 8;
        [SerializeField] int _defId = 1001;

        private GroundPicker _groundPicker;
        private GhostView _ghostView;
        private RoomFrame _roomFrame;

        private IFurnitureDefSource _defs;
        private RoomModel _roomModel;
        private FurnitureDef _currentDef;
        private PlacementValidator _validator;
        
        private PlacementStateMachine _state;   //状态机状态
        
        private CommandStack _commands;           // 命令 new CommandStack()
        private RoomLoadService _roomLoad;      
        

        private void Awake()
        {
            if (_camera == null)
            {
                throw new ArgumentNullException("PlacementPreviewer _camera is null");
            }
            _roomFrame = new RoomFrame(_furnitureRoot.parent, _groundY, _cellSize, _roomSizeXZ);
            _groundPicker = new GroundPicker(_camera, _roomFrame, _roomFrame.WorldFromLocal(Vector2.zero).y);
            _ghostView = new GhostView(_furnitureRoot, null, _ghostMaterial, _ghostLayer, _groundY);
            _state = new PlacementStateMachine();
        }

        private float _rotDeg;
        private int _scaleIndex;

        private PlacementError _lastValid;
        private void Update()
        {
            if (_state == null || _currentDef == null) return;

            HandleGlobalKeys();                  // Tab 切 Def（Dragging 时忽略）、Q/E 旋转、滚轮档位
            HandleActionKeys();                  // B 开始摆放、Esc/右键取消、选中时取消
            HandleHistoryKeys();

            bool active = _state.State == PlacementState.Placing || _state.State == PlacementState.Dragging;
            if (!active)
            {
                _ghostView.Hide();
                return;
            }

            if (!_groundPicker.TryPick(Input.mousePosition, out Vector2 local))
            {
                _ghostView.Hide();               // 没打到地面：藏幽灵，不提交
                if (_state.State == PlacementState.Dragging && Input.GetMouseButtonUp(0))
                    _state.TryPointerUp(false);  // 松手了但没落点 → 丢弃
                return;
            }

            if (!_ghostView.Visible) _ghostView.Show(_currentDef);

            Vector2 snapped = PlacementMath.SnapToCell(local, _cellSize);
            Pose2 pose = new Pose2(snapped.x, snapped.y, _rotDeg, _scaleIndex);
            float factor = PlacementMath.ScaleFactor(_scaleIndex, _currentDef.ScaleMin, _currentDef.ScaleMax);

            PlacementError error = _validator.Validate(_currentDef, pose, PlacementSurface.Floor);
            bool valid = error == PlacementError.Ok;
            _ghostView.SetPose(pose, factor, valid);
            LogErrorIfChanged(error);            // 提示只在变化时打印

            if (_state.State == PlacementState.Placing)
            {
                if (valid && Input.GetMouseButtonDown(0)) _state.TryPointerDown();
            }
            else if (_state.State == PlacementState.Dragging)
            {
                if (Input.GetMouseButtonUp(0))
                {
                    if (valid)
                    {
                        int id = _roomModel.AllocateId();
                        var record = new FurnitureRecord(id, _currentDef.Id, 0, pose);
                        _commands.Execute(new PlaceCommand(_roomModel, record));   // Do → Changed → Validator网格 + ViewSync 都会同步
                        _state.TryPointerUp(true, id);
                        _ghostView.Hide();
                    }
                    else
                    {
                        _state.TryPointerUp(false);     // 回到 Placing，丢弃 → 无数据写入
                    }
                }
            }
        }

        private void HandleGlobalKeys()
        {
            if (_state.State != PlacementState.Dragging)
            {
                // ① 切换家具（2.2 的录屏需要能放不同 Def，没有就先不做）
                if (Input.GetKeyDown(KeyCode.Tab))
                    SelectNextDef();                      // 在 _defs.All 里轮换，Show 新的
            }

            if (_state.State == PlacementState.Placing || _state.State == PlacementState.Dragging)
            {
                // ② 旋转：15° 一步。Q/E 是 KeyDown，不是 GetKey
                if (Input.GetKeyDown(KeyCode.Q)) _rotDeg -= 15f;
                if (Input.GetKeyDown(KeyCode.E)) _rotDeg += 15f;

                // ③ 缩放档位：滚轮
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f) _scaleIndex += wheel > 0 ? 1 : -1;
            }
        }

        private void HandleActionKeys()
        {
            // 未开始建造或者刚摆完的时候按B触发
            if (Input.GetKeyDown(KeyCode.B) && (_state.State == PlacementState.Idle || _state.State == PlacementState.Selected))
            {
                _state.TryStartPlacing();
                _ghostView.Show(_currentDef);
            }
            
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonUp(1))
            {
                if (_state.State == PlacementState.Placing || _state.State == PlacementState.Dragging)
                {
                    _state.TryCancel();
                    _ghostView.Hide();
                }

                if (_state.State == PlacementState.Selected)
                {
                    _state.TryDeselect();
                }
            }
        }

        private void HandleHistoryKeys()
        {
            if (_state.State != PlacementState.Dragging)   // 手势进行中不让历史操作打断它
            {
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (ctrl && Input.GetKeyDown(KeyCode.Z)) TryUndo();
                if (ctrl && Input.GetKeyDown(KeyCode.Y)) TryRedo();
            }
            if (_state.State == PlacementState.Selected && Input.GetKeyDown(KeyCode.Delete))
            {
                int id = _state.SelectedInstanceId;
                if (_roomModel.Contains(id))
                {
                    _commands.Execute(new RemoveCommand(_roomModel, id));  // 入栈，可 Ctrl+Z 撤销
                    _state.TryDeselect();
                }
            }
            
        }
        void TryUndo()
        {
            if (!_commands.Undo()) return;
            // 撤销可能删掉了当前 Selected 的那件：
            if (_state.State == PlacementState.Selected && !_roomModel.Contains(_state.SelectedInstanceId))
                _state.TryDeselect();
        }

        void TryRedo()
        {
            if (!_commands.Redo()) return;
        }
        

        private void LogErrorIfChanged(PlacementError error)
        {
            if (error != _lastValid)
            {
                _lastValid = error;
                Log.I("PlacementPreviewer ",PlacementHints.Describe(error));
            }
        }

        public void Setup(IFurnitureDefSource defs, RoomModel room)
        {
            _defs = defs;
            _roomModel = room;
            _validator = new PlacementValidator(_roomFrame, room); 
            _commands = new CommandStack();
            _roomLoad = new RoomLoadService(_roomModel, _furnitureRoot, _groundY);

            if (_currentDef != null) 
            {
                SelectNextDef();
            }
            else
            {
                _defs.TryGet(_defId, out FurnitureDef currentDef);
                _currentDef = currentDef;
                //_ghostView.Show(_currentDef);
            }
        }

        private List<FurnitureDef> _allDefs;
        private void SelectNextDef()
        {
            if (_allDefs == null)
            {
                _allDefs = _defs.All.ToList();
            }
            
            // 先取出列表（Setup 里缓存一份 List<FurnitureDef> 更好）
            int idx = _allDefs.IndexOf(_currentDef);
            _currentDef = _allDefs[(idx + 1) % _allDefs.Count];
            _ghostView.Show(_currentDef);   // 关键：让 GhostView 知道新的 def
        }

        private void OnDestroy()
        {
            _ghostView?.Dispose();
            _validator?.Dispose();
            _roomLoad?.Dispose();
        }
            
    }
}