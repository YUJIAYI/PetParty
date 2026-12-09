using System;
using System.Collections.Generic;
using System.Text;
using PetParty.Core;

namespace PetParty.Events
{
    /// <summary>
    /// 类型安全事件总线。
    ///
    /// 关键设计：
    ///   1) 泛型委托 Action&lt;T&gt; + struct 事件 → 派发零装箱、零 GC（最重要的性能点）；
    ///   2) 派发用"快照数组"，回调里绑定/解绑都安全；
    ///   3) 绑定时按优先级插入排序，派发时零排序成本；
    ///   4) 绑定带 owner，界面/场景退出时按 owner 一把清掉（防泄漏）；
    ///   5) 单个回调抛异常被隔离，不影响其他绑定（取舍：健壮性 vs 掩盖 bug）。
    /// </summary>
    public sealed class EventBus
    {
        const int MaxDispatchDepth = 16; // 防循环派发

        sealed class Sub
        {
            public Delegate Handler;
            public int Priority;
            public object Owner;
            public bool Alive = true;
        }

        interface IHandlerList
        {
            int Count { get; }
            void ClearAll();
            int RemoveOwner(object owner);
            string DumpOwners();
        }

        sealed class HandlerList<T> : IHandlerList
        {
            readonly List<Sub> _subs = new List<Sub>(8);
            Sub[] _snapshot;
            bool _dirty = true;

            public int Count => _subs.Count;

            public void Add(Sub sub)
            {
                // 优先级高的排前面；同优先级保持绑定顺序（稳定）
                int i = _subs.Count;
                while (i > 0 && _subs[i - 1].Priority < sub.Priority) i--;
                _subs.Insert(i, sub);
                _dirty = true;
            }

            public void Remove(Sub sub)
            {
                if (_subs.Remove(sub)) _dirty = true;
            }

            public Sub[] Snapshot()
            {
                if (_dirty)
                {
                    _snapshot = _subs.ToArray();
                    _dirty = false;
                }
                return _snapshot;
            }

            public void ClearAll()
            {
                _subs.Clear();
                _snapshot = null;
                _dirty = true;
            }

            public int RemoveOwner(object owner)
            {
                int removed = 0;
                for (int i = _subs.Count - 1; i >= 0; i--)
                {
                    if (!ReferenceEquals(_subs[i].Owner, owner)) continue;
                    _subs[i].Alive = false;
                    _subs[i].Handler = null;
                    _subs[i].Owner = null;
                    _subs.RemoveAt(i);
                    removed++;
                }
                if (removed > 0) _dirty = true;
                return removed;
            }

            public string DumpOwners()
            {
                var sb = new StringBuilder();
                for (int i = 0; i < _subs.Count; i++)
                {
                    var o = _subs[i].Owner;
                    sb.Append(o == null ? "(no-owner)" : o.GetType().Name).Append(' ');
                }
                return sb.ToString();
            }
        }

        readonly Dictionary<Type, IHandlerList> _lists = new Dictionary<Type, IHandlerList>(32);
        int _depth;

        HandlerList<T> GetList<T>(bool create)
        {
            if (_lists.TryGetValue(typeof(T), out var list)) return (HandlerList<T>)list;
            if (!create) return null;
            var created = new HandlerList<T>();
            _lists[typeof(T)] = created;
            return created;
        }

        /// <summary>
        /// 绑定事件。返回 IDisposable，用 using 或手动 Dispose 解绑。
        /// owner 建议传 this，方便 UnbindOwner 与泄漏报告。
        /// </summary>
        public IDisposable Bind<T>(Action<T> handler, int priority = 0, object owner = null)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            var list = GetList<T>(true);
            var sub = new Sub { Handler = handler, Priority = priority, Owner = owner };
            list.Add(sub);

            return new Binding(() =>
            {
                if (!sub.Alive) return;
                sub.Alive = false;
                sub.Handler = null; // 断开委托引用，避免继续持有目标对象
                sub.Owner = null;
                list.Remove(sub);
            });
        }

        public void Dispatch<T>(T evt)
        {
            var list = GetList<T>(false);
            if (list == null || list.Count == 0) return;

            if (_depth >= MaxDispatchDepth)
            {
                Log.E("EventBus", $"事件 {typeof(T).Name} 派发层级过深({_depth})，疑似循环派发，已阻断");
                return;
            }

            var snapshot = list.Snapshot(); // 快照：遍历期间绑定/解绑安全
            _depth++;
            try
            {
                for (int i = 0; i < snapshot.Length; i++)
                {
                    var sub = snapshot[i];
                    if (!sub.Alive) continue; // 本轮已被解绑
                    try
                    {
                        ((Action<T>)sub.Handler)(evt);
                    }
                    catch (Exception e)
                    {
                        Log.E("EventBus", $"绑定者处理 {typeof(T).Name} 抛异常（已隔离）：", e);
                    }
                }
            }
            finally
            {
                _depth--;
            }
        }

        /// <summary>按 owner 批量解绑（界面关闭、场景卸载时调用）。</summary>
        public void UnbindOwner(object owner)
        {
            if (owner == null) return;
            foreach (var kv in _lists) kv.Value.RemoveOwner(owner);
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("== EventBus 绑定报告 ==");
            bool any = false;
            foreach (var kv in _lists)
            {
                if (kv.Value.Count == 0) continue;
                any = true;
                sb.AppendLine($"{kv.Key.Name} : {kv.Value.Count} 个绑定 -> {kv.Value.DumpOwners()}");
            }
            if (!any) sb.AppendLine("(无活跃绑定)");
            return sb.ToString();
        }

        public void Clear()
        {
            foreach (var kv in _lists) kv.Value.ClearAll();
        }

        sealed class Binding : IDisposable
        {
            Action _unbind;
            public Binding(Action unbind) => _unbind = unbind;

            public void Dispose()
            {
                var u = _unbind;
                _unbind = null;
                u?.Invoke();
            }
        }
    }
}
