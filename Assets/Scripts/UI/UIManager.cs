using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using PetParty.Core;
using PetParty.Res;

namespace PetParty.UI
{
    /// <summary>UI 层级。层与层之间各用一个 Canvas，做动静分离。</summary>
    public enum UILayer
    {
        Panel = 0, // 主界面/主面板：替换语义
        Popup = 1, // 弹窗：栈语义，可层层叠
        Toast = 2, // 飘字：不参与栈管理
        Top   = 3, // 最高层：引导、模态遮罩
    }

    /// <summary>
    /// UI 视图基类。生命周期：OnCreate → OnOpen → OnRefresh/OnClose。
    /// 视图只负责表现，数据通过 Open(args) 传进来，不直接读全局状态。
    /// </summary>
    public class UIView : MonoBehaviour
    {
        public UILayer Layer = UILayer.Panel;
        public bool DestroyOnClose = true;
        public string Address { get; internal set; }

        public RectTransform Rect => (RectTransform)transform;

        public virtual void OnCreate() { }
        public virtual void OnOpen(object args) { }
        public virtual void OnRefresh(object args) { }
        public virtual void OnClose() { }
    }

    /// <summary>视图工厂：把"怎么创建"与"怎么管理"分开，测试时可以注入假视图。</summary>
    public interface IUIViewFactory
    {
        void CreateAsync(string address, Action<UIView> onCreated);
    }

    /// <summary>正式环境：从资源里加载预制体。</summary>
    public sealed class ResourcesUIViewFactory : IUIViewFactory
    {
        readonly ResLoader _res;

        public ResourcesUIViewFactory(ResLoader res) => _res = res;

        public void CreateAsync(string address, Action<UIView> onCreated)
        {
            _res.LoadAsync<GameObject>(address, prefab =>
            {
                if (prefab == null)
                {
                    onCreated?.Invoke(null);
                    return;
                }

                var go = UnityEngine.Object.Instantiate(prefab);
                var view = go.GetComponent<UIView>();
                if (view == null)
                {
                    Log.E("UI", $"预制体 {address} 上没有挂 UIView 子类");
                    UnityObjectUtil.Destroy(go);
                    onCreated?.Invoke(null);
                    return;
                }

                onCreated?.Invoke(view);
            });
        }
    }

    /// <summary>测试/Demo：用委托现搭视图，不依赖任何资源。</summary>
    public sealed class DelegateUIViewFactory : IUIViewFactory
    {
        readonly Dictionary<string, Func<UIView>> _builders = new Dictionary<string, Func<UIView>>();

        public void Register(string address, Func<UIView> builder)
        {
            if (string.IsNullOrEmpty(address)) throw new ArgumentException("address 为空");
            _builders[address] = builder ?? throw new ArgumentNullException(nameof(builder));
        }

        public void CreateAsync(string address, Action<UIView> onCreated)
        {
            if (!_builders.TryGetValue(address, out var builder))
            {
                Log.E("UI", $"未注册的视图：{address}");
                onCreated?.Invoke(null);
                return;
            }
            onCreated?.Invoke(builder());
        }
    }

    /// <summary>
    /// UI 管理器。
    ///
    /// 关键设计：
    ///   1) 每层一个 Canvas：改一个 Panel 不会导致整棵 UI 重建（Canvas Rebuild 是 UI 卡顿头号原因）；
    ///   2) 栈式管理：Popup 可叠，Panel 是替换语义；
    ///   3) 防连点：同一个 address 在打开过程中重复调用直接忽略；
    ///   4) 缓存策略交给 UIView.DestroyOnClose，频繁开关的面板缓存，重面板销毁；
    ///   5) 安卓返回键/ESC 统一在这里处理，业务层不各写一份。
    /// </summary>
    public sealed class UIManager : IDisposable
    {
        readonly IUIViewFactory _factory;
        readonly Transform _canvasRoot;
        readonly RectTransform[] _layers = new RectTransform[4];
        readonly List<UIView>[] _stacks;
        readonly Dictionary<string, UIView> _cache = new Dictionary<string, UIView>(16);
        readonly HashSet<string> _opening = new HashSet<string>();
        private int _openCount =>_cache.Count;
        bool _inputSupported = true;

        public UIManager(ResLoader res, IUIViewFactory factory)
        {
            if (res == null) throw new ArgumentNullException(nameof(res));
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));

            _stacks = new List<UIView>[4];
            for (int i = 0; i < 4; i++) _stacks[i] = new List<UIView>(4);

            var go = new GameObject("[UICanvasRoot]");
            // 编辑器工具/EditMode 测试里不能调用 DontDestroyOnLoad（会抛异常），只有运行时才需要常驻
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            _canvasRoot = go.transform;

            BuildLayers();
        }

        void BuildLayers()
        {
            for (int i = 0; i < 4; i++)
            {
                var layerGo = new GameObject(((UILayer)i).ToString());
                layerGo.transform.SetParent(_canvasRoot, false);

                var canvas = layerGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 100 + i * 100;

                var scaler = layerGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.matchWidthOrHeight = 0.5f;

                layerGo.AddComponent<GraphicRaycaster>();

                _layers[i] = (RectTransform)layerGo.transform;
            }
        }

        public void Open(string address, object args = null, UILayer layer = UILayer.Panel, Action<UIView> onOpened = null)
        {
            if (string.IsNullOrEmpty(address)) throw new ArgumentException("address 为空", nameof(address));

            if (_opening.Contains(address))
            {
                Log.W("UI", $"{address} 正在打开中，忽略重复点击");
                return;
            }

            if (_cache.TryGetValue(address, out var cached) && cached != null)
            {
                PushToLayer(cached, layer, args);
                onOpened?.Invoke(cached);
                return;
            }

            _opening.Add(address);
            _factory.CreateAsync(address, view =>
            {
                _opening.Remove(address);
                if (view == null) return;

                view.Address = address;
                view.Layer = layer;
                view.transform.SetParent(_layers[(int)layer], false);
                view.OnCreate();

                if (!view.DestroyOnClose) _cache[address] = view;

                PushToLayer(view, layer, args);
                onOpened?.Invoke(view);
            });
        }

        void PushToLayer(UIView view, UILayer layer, object args)
        {
            var stack = _stacks[(int)layer];

            if (layer == UILayer.Panel)
            {
                // Panel 是替换语义：先关掉旧的
                for (int i = stack.Count - 1; i >= 0; i--) CloseInternal(stack[i]);
                stack.Clear();
            }

            stack.Add(view);
            view.gameObject.SetActive(true);
            view.transform.SetAsLastSibling();
            view.OnOpen(args);
        }

        public void Close(UIView view)
        {
            if (view == null) return;
            _stacks[(int)view.Layer].Remove(view);
            CloseInternal(view);
        }

        public bool CloseTop(UILayer layer)
        {
            var stack = _stacks[(int)layer];
            if (stack.Count == 0) return false;
            Close(stack[stack.Count - 1]);
            return true;
        }

        public void CloseAll()
        {
            for (int i = 0; i < _stacks.Length; i++)
            {
                for (int j = _stacks[i].Count - 1; j >= 0; j--) CloseInternal(_stacks[i][j]);
                _stacks[i].Clear();
            }
        }

        void CloseInternal(UIView view)
        {
            if (view == null) return;

            view.OnClose();

            if (view.DestroyOnClose)
            {
                // 销毁的视图要从缓存里摘掉，否则下次拿到的是已销毁对象（Unity 假 null）
                if (view.Address != null) _cache.Remove(view.Address);
                UnityObjectUtil.Destroy(view.gameObject);
            }
            else
            {
                // 缓存视图：只隐藏，保留在 _cache 里，下次直接复用
                view.gameObject.SetActive(false);
            }
        }

        /// <summary>统一处理返回键。新输入系统下 UnityEngine.Input 会抛异常，这里做一次降级。</summary>
        public void Tick(float dt)
        {
            if (!_inputSupported) return;

            try
            {
                if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
                {
                    if (CloseTop(UILayer.Popup)) return;
                    if (CloseTop(UILayer.Top)) return;
                }
            }
            catch (Exception e)
            {
                _inputSupported = false;
                Log.W("UI", $"Input 不可用（可能启用了新 Input System），返回键功能已关闭：{e.Message}");
            }
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("== UI 报告 ==");
            for (int i = 0; i < _stacks.Length; i++)
                sb.AppendLine($"{((UILayer)i)} : {_stacks[i].Count} 个打开中");
            sb.AppendLine($"缓存视图 : {_cache.Count} 个");
            return sb.ToString();
        }

        public int OpenCount => _openCount;

        public void Dispose()
        {
            CloseAll();
            _cache.Clear();
            if (_canvasRoot != null) UnityObjectUtil.Destroy(_canvasRoot.gameObject);
        }
    }
}
