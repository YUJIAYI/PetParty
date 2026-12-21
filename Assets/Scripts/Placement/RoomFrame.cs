using System;
using UnityEngine;

namespace PetParty.Placement
{
    /// <summary>房间的空间基准：根节点 + 地面高度 + 网格尺寸 + 房间范围。局部坐标的唯一来源。</summary>
    public sealed class RoomFrame
    {
        private Transform _root;
        private float _groundY;
        private float _cellSize;
        private Vector2 _sizeXZ;
        public RoomFrame(Transform root, float groundY, float cellSize, Vector2 sizeXZ)
        {
            if (root == null )
            {
                throw new ArgumentException("RoomFrame root is null");
            }
            if (cellSize <= 0 )
            {
                throw new ArgumentException("RoomFrame cellSize < 0");
            }
            _root = root;
            _groundY = groundY;
            _cellSize = cellSize;
            _sizeXZ = sizeXZ;
        }

        public Transform Root => _root;
        public float GroundY => _groundY;    // 地面在「房间局部」里的高度（地板抬高就改它）
        public float CellSize => _cellSize;
        public Vector2 SizeXZ => _sizeXZ;     // 房间范围（局部 XZ，单位米），临时用于红绿判断

        /// <summary>局部 XZ + 局部高度 → 世界坐标。</summary>
        public Vector3 WorldFromLocal(Vector2 localXZ, float localY = 0f)
        {
            return _root.TransformPoint(new Vector3(localXZ.x, localY + GroundY, localXZ.y));
        }

        /// <summary>世界坐标 → 局部 XZ（丢弃 Y）。</summary>
        public Vector2 LocalFromWorld(Vector3 world)
        {
            Vector3 position = _root.InverseTransformPoint(world);
            return new Vector2(position.x, position.z);
            
        }

        /// <summary>临时：点是否在房间矩形内。D3 用真正的检查链替换。</summary>
        public bool Contains(Vector2 localXZ)
        {
            if (Mathf.Abs(localXZ.x) <= _sizeXZ.x * 0.5f && Mathf.Abs(localXZ.y) <= _sizeXZ.y * 0.5f)
            {
                return true;
            }
            return false;
        }
    }
}