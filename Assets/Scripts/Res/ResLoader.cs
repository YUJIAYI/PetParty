using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using PetParty.Core;

namespace PetParty.Res
{
    /// <summary>
    /// 资源提供者抽象。默认实现用 Resources 保证"开箱能跑"；
    /// 正式项目请换成 Addressables 实现（同一接口，业务层无感）。
    /// </summary>
    public interface IAssetProvider
    {
        void LoadAsync<T>(string key, Action<T> onLoaded) where T : UnityEngine.Object;
        void Unload(UnityEngine.Object asset);
    }

    /// <summary>Resources 版实现，只用于 Demo / 单机小工具。</summary>
    public sealed class ResourcesAssetProvider : IAssetProvider
    {
        public void LoadAsync<T>(string key, Action<T> onLoaded) where T : UnityEngine.Object
        {
            var request = Resources.LoadAsync<T>(key);
            request.completed += _ =>
            {
                var asset = request.asset as T;
                if (asset == null) Log.E("Res", $"加载失败：{key} ({typeof(T).Name})");
                onLoaded?.Invoke(asset);
            };
        }

        public void Unload(UnityEngine.Object asset)
        {
            if (asset != null) Resources.UnloadAsset(asset);
        }
    }

    /// <summary>
    /// 引用计数资源加载器。
    ///
    /// 为什么还要在 Addressables 之上包一层：
    ///   1) 业务层不持有 handle —— handle 泄漏是最难查的一类泄漏，收口到一个地方才能审计；
    ///   2) 可切换 provider（Resources / AssetBundle / Addressables），业务代码零改动；
    ///   3) 能做泄漏报表（谁加载了没释放）；
    ///   4) 能加重试、超时、并发合并（同一个 key 并发加载只发一次请求）。
    /// 代价：多一层间接，句柄生命周期由这里统一管，出问题要在这个文件里查。
    /// </summary>
    public sealed class ResLoader : IDisposable
    {
        sealed class Entry
        {
            public UnityEngine.Object Asset;
            public int RefCount;
            public bool Loading;
            public bool Keep;   // 常驻资源（配置、公共图集），不随计数归零卸载
            public readonly List<Action<UnityEngine.Object>> Waiters = new List<Action<UnityEngine.Object>>(4);
        }

        readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(64);
        readonly IAssetProvider _provider;

        public ResLoader(IAssetProvider provider)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        }

        public void LoadAsync<T>(string key, Action<T> onLoaded, bool keep = false) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("key 为空", nameof(key));

            if (_entries.TryGetValue(key, out var existing))
            {
                existing.RefCount++;

                if (existing.Asset != null)
                {
                    onLoaded?.Invoke(existing.Asset as T);
                    return;
                }

                if (existing.Loading)
                {
                    // 同一 key 的并发请求合并，避免重复 IO
                    existing.Waiters.Add(asset => onLoaded?.Invoke(asset as T));
                    return;
                }
            }
            else
            {
                existing = new Entry();
                _entries[key] = existing;
            }

            var entry = existing;
            entry.RefCount = 1;
            entry.Loading = true;
            entry.Keep = keep;

            _provider.LoadAsync<T>(key, asset =>
            {
                entry.Loading = false;
                entry.Asset = asset;

                onLoaded?.Invoke(asset);

                for (int i = 0; i < entry.Waiters.Count; i++) entry.Waiters[i](asset);
                entry.Waiters.Clear();

                if (asset == null)
                {
                    // 失败也把条目清掉，避免卡在 Loading 状态
                    _entries.Remove(key);
                }
            });
        }

        /// <summary>
        /// 同步取已加载的资产（不发起加载）。加载中 / 失败 / 从没请求过都返回 false。
        /// 给"启动期预加载、运行期同步读"的场景用（配置表、常驻图集）。
        /// </summary>
        public bool TryGet<T>(string key, out T asset) where T : UnityEngine.Object
        {
            asset = null;
            if (string.IsNullOrEmpty(key)) return false;
            if (!_entries.TryGetValue(key, out var entry)) return false;

            asset = entry.Asset as T;
            return asset != null;   // 已销毁的 Unity 对象也按"没有"处理
        }

        public void Release(string key)
        {
            if (!_entries.TryGetValue(key, out var entry)) return;

            entry.RefCount--;
            if (entry.RefCount > 0) return;

            if (entry.Keep)
            {
                entry.RefCount = 0;
                return;
            }

            _entries.Remove(key);
            if (entry.Asset != null) _provider.Unload(entry.Asset);
        }

        /// <summary>强制释放（切场景时兜底用）。正常流程必须靠 Release。</summary>
        public void ReleaseAll()
        {
            foreach (var kv in _entries)
            {
                if (kv.Value.Asset != null) _provider.Unload(kv.Value.Asset);
            }
            _entries.Clear();
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("== ResLoader 报告 ==");
            bool any = false;
            foreach (var kv in _entries)
            {
                var e = kv.Value;
                if (e.RefCount <= 0 && !e.Keep) continue; // 已经没人引用，属于待回收（异常态）
                any = true;
                sb.AppendLine($"{kv.Key} : ref={e.RefCount} keep={e.Keep} loading={e.Loading}");
            }
            if (!any) sb.AppendLine("(无活跃资源)");
            return sb.ToString();
        }

        /// <summary>泄漏检测：计数 &gt; 0 但业务已经不需要的资源，会在这里暴露。</summary>
        public int ActiveCount
        {
            get
            {
                int n = 0;
                foreach (var kv in _entries) if (kv.Value.RefCount > 0) n++;
                return n;
            }
        }

        public void Dispose() => ReleaseAll();
    }
}
