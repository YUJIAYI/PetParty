using UnityEngine;

namespace PetParty.Placement
{
    /// <summary>屏幕点 → 房间地面上的局部点。不做 Physics，只做一次射线与水平面求交。</summary>
    public sealed class GroundPicker
    {
        private Camera _camera;
        private RoomFrame _frame;
        private float _groundWorldY;
        public GroundPicker(Camera camera, RoomFrame frame, float groundWorldY)
        {
            _camera = camera;
            _frame = frame;
            _groundWorldY = groundWorldY;
        }

        /// <summary>屏幕坐标 → 房间局部 XZ。失败（射线平行/打到身后/数值非法）返回 false。</summary>
        public bool TryPick(Vector2 screenPos, out Vector2 localXZ)
        {
            Ray ray = _camera.ScreenPointToRay(screenPos);
            Vector3 n = Vector3.up;                                  // 地面法线
            Vector3 p0 = new Vector3(0f, _groundWorldY, 0f);         // 平面上一点
            float denom = Vector3.Dot(n, ray.direction);             // 分母
            if (Mathf.Abs(denom) < 1e-6f)// 平行 → 退化，必须早退
            {
                localXZ = new Vector2();
                return false;  
            }
                            
            float t = Vector3.Dot(n, p0 - ray.origin) / denom;
            if (t < 0f)                               // 交点在身后（相机在地面下方/仰视）
            {
                localXZ = new Vector2();
                return false;  
            }
            Vector3 hit = ray.origin + ray.direction * t;
            localXZ = _frame.LocalFromWorld(hit);
            return true;
        }
    }
}