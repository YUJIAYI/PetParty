using System;
using System.Collections.Generic;
using UnityEngine;

namespace PetParty.Placement
{
    /// <summary>房间 XZ 的均匀格子哈希：insert/remove/query 候选（粗筛），不负责 SAT。</summary>
    public sealed class SpatialGrid
    {
        private Dictionary<long, List<int>> _buckets = new Dictionary<long, List<int>>();
        private HashSet<int> _seen = new HashSet<int>();
        private float _cellSize;
        public SpatialGrid(float cellSize)          // cellSize <= 0 抛异常
        {
            if (cellSize <= 0f)
            {
                throw new ArgumentException("SpatialGrid cellSize <= 0");
            }
            _cellSize = cellSize;
        }

        public float CellSize => _cellSize;

        /// <summary>格子坐标 → 打包 key：((long)cx << 32) ^ (uint)cz。</summary>
        public static long CellKey(int cx, int cz)
        {
            return ((long)cx << 32) ^ (uint) cz;
        }

        public void Insert(int instanceId, Obb2 obb)
        {
            int x0;
            int x1;
            int y0;
            int y1;
            CellRange(obb, out x0, out x1, out y0, out y1);
            for (int i = x0; i <= x1; i++)
            {
                for (int j = y0; j <= y1; j++)
                {
                    long key = CellKey(i, j);
                    if (!_buckets.ContainsKey(key))
                    {
                        _buckets[key] = new List<int>();
                    }
                    _buckets[key].Add(instanceId);
                }
            }

        }

        public void Remove(int instanceId, Obb2 obb)
        {
            int x0;
            int x1;
            int y0;
            int y1;
            CellRange(obb, out x0, out x1, out y0, out y1);
            for (int i = x0; i <= x1; i++)
            {
                for (int j = y0; j <= y1; j++)
                {
                    long key = CellKey(i, j);
                    List<int> list;
                    if (_buckets.TryGetValue(key, out list))
                    {
                        list.Remove(instanceId);
                        if (list.Count == 0)
                        {
                            _buckets.Remove(key);
                        }
                    }
                }
            }
        }

        /// <summary>清空 results 后填入覆盖格里的全部 id（去重），返回数量。</summary>
        public int QueryCandidates(Obb2 obb, List<int> results)
        {
            results.Clear();
            _seen.Clear();
            int x0;
            int x1;
            int y0;
            int y1;
            CellRange(obb, out x0, out x1, out y0, out y1);
            for (int i = x0; i <= x1; i++)
            {
                for (int j = y0; j <= y1; j++)
                {
                    long key = CellKey(i, j);
                    List<int> lists;
                    if (_buckets.TryGetValue(key, out lists))
                    {
                        foreach (var id in lists)
                        {
                            if (_seen.Add(id))
                            {
                                results.Add(id);
                            }
                        }
                    }
                }
            }

            return results.Count;
        }

        /// <summary>当前有登记的格子数（诊断/测试用，可省）。</summary>
        public int OccupiedCellCount => _buckets.Count;

        // 输出所占格子的四个坐标
        // 先计算物体在向量的投影距离，up跟right
        // 再根据center和距离计算出aabb的坐标
        // 再根据aabb的坐标根据格子的长度计算格子的四个坐标
        private void CellRange(Obb2 obb, out int x0, out int x1, out int y0, out int y1)
        {
            float x = obb.ProjectRadius(Vector2.right);
            float y = obb.ProjectRadius(Vector2.up);

            float minX = obb.Center.x - x;
            float maxX = obb.Center.x + x;
            float minY = obb.Center.y - y;
            float maxY = obb.Center.y + y;

            x0 = Mathf.FloorToInt(minX / _cellSize);
            x1 = Mathf.FloorToInt(maxX / _cellSize);
            y0 = Mathf.FloorToInt(minY / _cellSize);
            y1 = Mathf.FloorToInt(maxY / _cellSize);
        }
    }
}