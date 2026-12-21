using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PetParty.Placement
{
    public enum PlacementError
    {
        Ok = 0,
        OutOfRoom,     // OBB 超出房间
        Overlap,       // 与已有家具重叠
        Blocked,       // 与不可占用区（blocker）相交
        NotOnFloor,    // 地面家具但落点不在底面
        NeedWall       // 墙面家具但落点不在墙面
    }

    public enum PlacementSurface
    {
        None = 0, 
        Floor, 
        Wall
    }

    public static class PlacementHints
    {
        /// <summary>每个错误码一句不同的人话；Ok 返回空串或「可以放置」。</summary>
        public static string Describe(PlacementError error)
        {
            switch (error)
            {
                case PlacementError.Ok:
                    return "可以放置";
                case PlacementError.OutOfRoom:
                    return "OBB 超出房间";
                case PlacementError.Overlap:
                    return "与已有家具重叠";
                case PlacementError.Blocked:
                    return "与不可占用区（blocker）相交";
                case PlacementError.NotOnFloor:
                    return "地面家具但落点不在底面";
                case PlacementError.NeedWall:
                    return "墙面家具但落点不在墙面";
            }

            return "未知错误";
        }
    }

    /// <summary>检查链：OutOfRoom → 规则(NotOnFloor/NeedWall) → Blocked → 粗筛+SAT(Overlap) → Ok。</summary>
    public sealed class PlacementValidator : IDisposable
    {
        private RoomFrame _roomFrame;
        private RoomModel _roomModel;
        private IEnumerable<Obb2> _blockers;
        private SpatialGrid _spatialGrid;
        private List<int> _resultList = new List<int>();
        private Dictionary<int,Obb2> _oldObb = new Dictionary<int, Obb2>();
        public PlacementValidator(RoomFrame frame, RoomModel room, IEnumerable<Obb2> blockers = null)
        {
            if (frame == null)
            {
                throw new ArgumentException("PlacementValidator frame == null");
            }
            if (room == null)
            {
                throw new ArgumentException("PlacementValidator room == null");
            }

            _roomFrame = frame;
            _roomModel = room;
            _blockers = blockers;


            _spatialGrid = new SpatialGrid(GetCellSize());
            
            // 处理原始数据摆放 room.Records
            foreach (var _ in room.Records)
            {
                FurnitureRecord record = _.Value;
                Pose2 pose = record.Pose;
                FurnitureDef def = _roomModel.GetDef(record.DefId);
                if (def != null)
                {
                    float scale = PlacementMath.ScaleFactor(pose.ScaleIndex, def.ScaleMin, def.ScaleMax);
                    Obb2 obb = Obb2.FromFurniture(def, pose, scale);
                    _spatialGrid.Insert(record.Id, obb);
                    _oldObb.Add(record.Id, obb);
                }
            }

            room.Changed += OnChangedRoomRecord;
        }

        private float GetCellSize()
        {
            var defs = _roomModel.Defs;
            float maxCell = 0f;
            foreach (var def in defs.All)
            {
                var maxi = Mathf.Max(def.SizeX, def.SizeZ) * def.ScaleMax;
                maxCell = Mathf.Max(maxi, maxCell);
            }
            return Mathf.Max(maxCell * 2, 0.01f);
        }

        private void OnChangedRoomRecord(RoomChange info)
        {
            Obb2 obb;
            if (info.Kind == RoomChangeKind.Added)
            {
                if (!_oldObb.TryGetValue(info.InstanceId, out obb))
                {
                    obb = GetObb2(info.Record);
                    _spatialGrid.Insert(info.InstanceId, GetObb2(info.Record));
                    _oldObb.Add(info.InstanceId, obb);
                }
            }

            if (info.Kind == RoomChangeKind.Removed)
            {
                if (_oldObb.TryGetValue(info.InstanceId, out obb))
                {
                    _spatialGrid.Remove(info.InstanceId, obb);
                    _oldObb.Remove(info.InstanceId);
                }
            }

            if (info.Kind == RoomChangeKind.PoseChanged)
            {
                if (!_oldObb.TryGetValue(info.InstanceId, out obb))
                {
                    obb = GetObb2(info.Record);
                    _spatialGrid.Insert(info.InstanceId, GetObb2(info.Record));
                    _oldObb.Add(info.InstanceId, obb);
                }
                else
                {
                    _spatialGrid.Remove(info.InstanceId, obb);
                    _oldObb.Remove(info.InstanceId);
                    obb = GetObb2(info.Record);
                    _spatialGrid.Insert(info.InstanceId, obb);
                    _oldObb.Add(info.InstanceId, obb);
                }
            }
        }

        private Obb2 GetObb2(FurnitureRecord record)
        {
            Pose2 pose = record.Pose;
            FurnitureDef def = _roomModel.GetDef(record.DefId);
            float scale = PlacementMath.ScaleFactor(pose.ScaleIndex, def.ScaleMin, def.ScaleMax);
            return Obb2.FromFurniture(def, pose, scale);
        }

        /// <summary>ignoreInstanceId != 0 时忽略该已有家具（D5 拖动自身时用）。</summary>
        public PlacementError Validate(FurnitureDef def, Pose2 pose, PlacementSurface surface, int ignoreInstanceId = 0)
        {
            // 算出物件的缩放
            float scale = PlacementMath.ScaleFactor(pose.ScaleIndex, def.ScaleMin, def.ScaleMax);
            // 根据配置，pose，缩放构造出obb
            Obb2 obb = Obb2.FromFurniture(def, pose, scale);
            
            //边界：算AABB包围盒投影长度
            float rx = obb.ProjectRadius(Vector2.right);
            float ry = obb.ProjectRadius(Vector2.up);
            if (Mathf.Abs(obb.Center.x + rx) > (_roomFrame.SizeXZ.x/2)|| Mathf.Abs(obb.Center.y + ry) > (_roomFrame.SizeXZ.y/2)|| 
                Mathf.Abs(obb.Center.x - rx) > (_roomFrame.SizeXZ.x/2)|| Mathf.Abs(obb.Center.y - ry) > (_roomFrame.SizeXZ.y/2))
            {
                return PlacementError.OutOfRoom;
            }
            
            // 规则
            if (def.Placement == FurniturePlacement.Floor && surface != PlacementSurface.Floor)
            {
                return PlacementError.NotOnFloor;
            }
            if (def.Placement == FurniturePlacement.Wall && surface != PlacementSurface.Wall)
            {
                return PlacementError.NeedWall;
            }
            
            // 阻挡区
            if (_blockers!= null)
            {
                foreach (var blocker in _blockers)
                {
                    if (obb.Overlaps(blocker))
                    {
                        return PlacementError.Blocked;
                    }
                }
            }
            
            // 粗筛 && 精筛
            FurnitureRecord rec;
            FurnitureDef existingDef;
            _spatialGrid.QueryCandidates(obb, _resultList);
            foreach (var id in _resultList)
            {
                if (id == ignoreInstanceId)
                {
                    continue;
                }

                if (!_roomModel.TryGet(id, out rec))
                {
                    continue;
                }

                if (!_roomModel.Defs.TryGet(rec.DefId, out existingDef))
                {
                    continue;
                }

                float oldScale =
                    PlacementMath.ScaleFactor(rec.Pose.ScaleIndex, existingDef.ScaleMin, existingDef.ScaleMax);
                Obb2 otherObb = Obb2.FromFurniture(existingDef, rec.Pose, oldScale);
                if (obb.Overlaps(otherObb))
                {
                    return PlacementError.Overlap;
                }

            }
            return PlacementError.Ok;
        }

        public void Dispose()   // 退订 RoomModel.Changed
        {
            _roomModel.Changed -= OnChangedRoomRecord;
        }

    }
}