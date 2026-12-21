using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PetParty.Placement
{
    /// <summary>幽灵预览：半透明、单独 Layer、无 Collider，颜色走 MaterialPropertyBlock。</summary>
    public sealed class GhostView : IDisposable
    {
        private Transform _parent;
        private GameObject _ghostPrefab;
        private Material _baseMaterial;
        private int _layer;
        private float _groundY;
        private bool _visible;
        private FurnitureDef _def;
        private Pose2 _pose;
        private Renderer _renderer;
        
        static readonly Color OkColor   = new Color(0.25f, 0.9f, 0.45f, 0.45f);
        static readonly Color BadColor  = new Color(0.95f, 0.3f, 0.3f, 0.45f);
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        
        public GhostView(Transform parent, GameObject sourcePrefabOrNull, Material baseMaterial, int layer, float groundY)
        {
            if (parent == null)
            {
                throw new ArgumentNullException("GhostView parent is null");
            }

            _parent = parent;
            if (sourcePrefabOrNull)
            {
                _ghostPrefab = sourcePrefabOrNull;
            }
            else
            {
                _ghostPrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            }

            
            _baseMaterial = baseMaterial;
            _layer = layer;
            
            if (_ghostPrefab.TryGetComponent<Collider>(out var c))
            {
                Object.DestroyImmediate(c);
            }
            _ghostPrefab.transform.SetParent(_parent, false);
            _ghostPrefab.layer = _layer;

            foreach (var child in _ghostPrefab.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = _layer;
            }

            _groundY = groundY;

            _renderer = _ghostPrefab.GetComponent<Renderer>();
            _renderer.sharedMaterial = _baseMaterial;
            
            _ghostPrefab.SetActive(false);
            _visible = false;
        }

        public bool Visible => _visible;

        public void Show(FurnitureDef def) // 按 def 尺寸初始化（缩放档位由 SetPose 决定）
        {
            if (def == null)
            {
                throw new ArgumentNullException("GhostView def is null");
            }
            _def = def;
            _pose = new Pose2();
            _ghostPrefab.SetActive(true);
            _visible = true;
        }

        private bool _hasPose;
        private bool _hasColor;
        private bool _lastValid; //上一次可行

        public void SetPose(Pose2 pose, float scaleFactor, bool valid)
        {
            if (!_hasPose || !_pose.Approximately(pose))
            {
                _pose = pose;
                _hasPose = true;
                _ghostPrefab.transform.localScale = new Vector3(_def.SizeX*scaleFactor, 0.02f, _def.SizeZ*scaleFactor);
                _ghostPrefab.transform.localPosition = new Vector3(pose.Pos.x, 0.01f + _groundY, pose.Pos.y);
                _ghostPrefab.transform.localRotation = PlacementMath.RotationY(pose.RotY);
            }

            if (!_hasColor || valid != _lastValid)
            {
                _hasColor = true;
                _lastValid = valid;
                _mpb.SetColor(ColorId, valid? OkColor: BadColor);
                _renderer.SetPropertyBlock(_mpb);
            }
        }

        public void Hide()
        {
            _ghostPrefab.SetActive(false);
            _visible = false;
        }

        public void Dispose()
        {
            Object.Destroy(_ghostPrefab);
            _ghostPrefab = null;
        }
    }
}