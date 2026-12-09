using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using PetParty.Core;

namespace PetParty.Pool
{
    /// <summary>池化对象可选生命周期。用接口而不是基类，避免污染继承链。</summary>
    public interface IPoolable
    {
        void OnSpawn();
        void OnDespawn();
    }

    /// <summary>
    /// GameObject 池。
    ///
    /// 关键设计：
    ///   1) 用 prefab.GetInstanceID() 做 key，一个 prefab 一个池；
    ///   2) 维护 _live 字典，实现"重复回收/回收陌生实例"的检测——这是最常见的线上 bug；
    ///   3) GetComponents(List) 复用 buffer，Spawn/Despawn 稳态零分配；
    ///   4) 池有上限，超了直接 Destroy，避免无限占用内存。
    /// </summary>
    public sealed class PoolManager : IDisposable
    {
        sealed class Pool
        {
            public GameObject Prefab;
            public readonly Stack<GameObject> Free = new Stack<GameObject>(16);
            public int Live;
            public int MaxSize = 256;
        }

        readonly Dictionary<int, Pool> _pools = new Dictionary<int, Pool>(16);
        readonly Dictionary<GameObject, Pool> _live = new Dictionary<GameObject, Pool>(64);
        readonly List<IPoolable> _buffer = new List<IPoolable>(8);
        readonly Transform _root;

        public PoolManager(Transform root = null)
        {
            if (root != null)
            {
                _root = root;
                return;
            }

            var go = new GameObject("[PoolRoot]");
            // 编辑器工具/EditMode 测试里不能调用 DontDestroyOnLoad（会抛异常），只有运行时才需要常驻
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            _root = go.transform;
        }

        Pool GetPool(GameObject prefab)
        {
            int key = prefab.GetInstanceID();
            if (_pools.TryGetValue(key, out var pool)) return pool;

            pool = new Pool { Prefab = prefab };
            _pools[key] = pool;
            return pool;
        }

        /// <summary>预热：进场景前先把实例建好，避免第一次使用时卡顿。</summary>
        public void Preload(GameObject prefab, int count)
        {
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));

            var pool = GetPool(prefab);
            for (int i = 0; i < count; i++)
            {
                var go = UnityEngine.Object.Instantiate(prefab, _root);
                go.SetActive(false);
                pool.Free.Push(go);
            }
        }

        public GameObject Spawn(GameObject prefab, Transform parent = null)
        {
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));

            var pool = GetPool(prefab);
            GameObject go = pool.Free.Count > 0
                ? pool.Free.Pop()
                : UnityEngine.Object.Instantiate(prefab, _root);

            if (go == null) throw new InvalidOperationException("[Pool] 池中实例已被外部销毁");

            go.transform.SetParent(parent != null ? parent : _root, false);
            go.SetActive(true);

            if (_live.ContainsKey(go))
                throw new InvalidOperationException("[Pool] 重复 Spawn 同一实例，检查是否漏了 Despawn");

            _live[go] = pool;
            pool.Live++;

            _buffer.Clear();
            go.GetComponents(_buffer);
            for (int i = 0; i < _buffer.Count; i++) _buffer[i].OnSpawn();

            return go;
        }

        public T Spawn<T>(T prefab, Transform parent = null) where T : Component
        {
            var go = Spawn(prefab.gameObject, parent);
            var comp = go.GetComponent<T>();
            if (comp == null)
                throw new InvalidOperationException($"[Pool] 实例上找不到组件 {typeof(T).Name}");
            return comp;
        }

        public void Despawn(GameObject go)
        {
            if (go == null) return;

            if (!_live.TryGetValue(go, out var pool))
            {
                Log.E("Pool", $"Despawn 了一个不属于池的实例（可能已回收过）：{go.name}");
                return;
            }

            _live.Remove(go);
            pool.Live--;

            _buffer.Clear();
            go.GetComponents(_buffer);
            for (int i = 0; i < _buffer.Count; i++) _buffer[i].OnDespawn();

            go.SetActive(false);
            go.transform.SetParent(_root, false);

            if (pool.Free.Count >= pool.MaxSize) UnityObjectUtil.Destroy(go);
            else pool.Free.Push(go);
        }

        public void Despawn<T>(T component) where T : Component
        {
            if (component != null) Despawn(component.gameObject);
        }

        public void DespawnAll()
        {
            if (_live.Count == 0) return;
            var copy = new List<GameObject>(_live.Keys);
            for (int i = 0; i < copy.Count; i++) Despawn(copy[i]);
        }

        /// <summary>场景切换时调用：清掉空闲实例，保留正在使用的。</summary>
        public void ClearUnused()
        {
            foreach (var kv in _pools)
            {
                while (kv.Value.Free.Count > 0)
                {
                    var go = kv.Value.Free.Pop();
                    if (go != null) UnityObjectUtil.Destroy(go);
                }
            }
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("== Pool 报告 ==");
            bool any = false;
            foreach (var kv in _pools)
            {
                var p = kv.Value;
                if (p.Free.Count == 0 && p.Live == 0) continue;
                any = true;
                var name = p.Prefab != null ? p.Prefab.name : "(已销毁)";
                sb.AppendLine($"{name} : free={p.Free.Count} live={p.Live}");
            }
            if (!any) sb.AppendLine("(空)");
            if (_live.Count > 0) sb.AppendLine($"注意：仍有 {_live.Count} 个实例未回收");
            return sb.ToString();
        }

        public void Dispose()
        {
            if (_live.Count > 0) Log.W("Pool", $"关闭时仍有 {_live.Count} 个实例未回收");

            foreach (var kv in _pools)
            {
                while (kv.Value.Free.Count > 0)
                {
                    var go = kv.Value.Free.Pop();
                    if (go != null) UnityObjectUtil.Destroy(go);
                }
            }

            _pools.Clear();
            _live.Clear();

            if (_root != null) UnityObjectUtil.Destroy(_root.gameObject);
        }
    }
}
