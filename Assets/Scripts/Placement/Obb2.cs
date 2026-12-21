using UnityEngine;

namespace PetParty.Placement
{
    /// <summary>房间 XZ 平面内的旋转矩形（OBB）：中心 + 半长宽 + 朝向。只做几何，不碰数据层。</summary>
    public readonly struct Obb2
    {
        public readonly Vector2 Center;
        public readonly Vector2 HalfExtents;   // x=半宽(X 方向)，y=半深(Z 方向)
        public readonly float RotY;            // 度
        public readonly Vector2 AxisX;         // 局部 X 轴在 XZ 平面的方向（单位向量）
        public readonly Vector2 AxisZ;         // 局部 Z 轴
        private readonly float _eps;

        public Obb2(Vector2 center, Vector2 halfExtents, float rotY)
        {
            Center = center;
            HalfExtents = halfExtents;
            RotY = rotY;
            _eps = 1e-5f;
            var qua = Quaternion.Euler(0, rotY, 0);
            var ix = qua * Vector3.right;      //向→
            var iy = qua * Vector3.forward;    //向前
            AxisX = new Vector2(ix.x, ix.z);
            AxisZ = new Vector2(iy.x, iy.z);

            /*var rad = Mathf.Deg2Rad * rotY;
            var s = Mathf.Sin(rad);
            var c = Mathf.Cos(rad);
            AxisX = new Vector2(c, -s);
            AxisZ = new Vector2(s, c);*/
        }

        /// <summary>由 Def + Pose + 缩放倍率构造；half = Size * scaleFactor / 2。</summary>
        public static Obb2 FromFurniture(FurnitureDef def, Pose2 pose, float scaleFactor)
        {
            return new Obb2(pose.Pos, new Vector2(def.SizeX*scaleFactor/2, def.SizeZ*scaleFactor/2), pose.RotY);
        }

        /// <summary>该盒在任意轴上的投影半径。</summary>
        public float ProjectRadius(Vector2 axis)
        {
            return HalfExtents.x * Mathf.Abs(Vector2.Dot(axis, AxisX)) +
                   HalfExtents.y * Mathf.Abs(Vector2.Dot(axis, AxisZ));
        }

        /// <summary>是否重叠（相切约定见 §2.5）。</summary>
        public bool Overlaps(in Obb2 other)
        {
            var delta = other.Center - Center;

            if (!_overlapByOne(other, delta, AxisX))
            {
                return false;
            }
            if (!_overlapByOne(other, delta, AxisZ))
            {
                return false;
            }
            if (!_overlapByOne(other, delta, other.AxisX))
            {
                return false;
            }
            if (!_overlapByOne(other, delta, other.AxisZ))
            {
                return false;
            }
            return true;
        }

        private bool _overlapByOne(Obb2 other, Vector2 delta, Vector2 line)
        {
            var d = Mathf.Abs(Vector2.Dot(delta, line));
            var thisRa = ProjectRadius(line);
            var otherRa = other.ProjectRadius(line);
            if (d >= thisRa + otherRa - _eps)
            {
                return false;
            }

            return true;
        }
    }
}