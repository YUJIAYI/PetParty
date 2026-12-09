using System;
using UnityEngine;
using Reflex.Core;
using Reflex.Enums;
using RoomKit.Config;
using RoomKit.Events;
using RoomKit.Pool;
using RoomKit.Res;
using RoomKit.Timing;
using RoomKit.UI;
using ReflexContainer = Reflex.Core.Container;
using ReflexResolution = Reflex.Enums.Resolution;

namespace RoomKit.Core
{
    /// <summary>
    /// 组合根 + 全局门面。
    ///
    /// 依赖装配只在这里发生：Game.Init 用 Reflex 的 ContainerBuilder 注册服务，
    /// Reflex 再通过构造函数把依赖注入到服务里。业务类请在自己的构造函数里声明依赖，
    /// 不要拿 <see cref="Container"/> 当 ServiceLocator 用。
    /// Game.Xxx 这些属性只是留给 Unity 侧（MonoBehaviour / 编辑器工具）的便利入口，
    /// 它们都从一次解析出来的 <see cref="GameServices"/> 转发。
    /// </summary>
    public static class Game
    {
        public static bool Inited => Services != null;

        /// <summary>Reflex 容器：给组合根、测试和编辑器工具做局部替换/诊断用。</summary>
        public static ReflexContainer Container { get; private set; }

        /// <summary>一次解析出来的服务图；所有门面属性都从这里转发。</summary>
        public static GameServices Services { get; private set; }

        public static EventBus Events => Services?.Events;
        public static ResLoader Res => Services?.Res;
        public static PoolManager Pool => Services?.Pool;
        public static UIManager UI => Services?.UI;
        public static TimerService Timers => Services?.Timers;
        public static ConfigService Config => Services?.Config;
        public static GameRoot Root { get; private set; }

        /// <summary>
        /// 唯一初始化入口。必须由 Bootstrap 在最外层调用一次。
        /// provider / uiFactory 是替换点：测试时传假实现，正式环境用默认实现。
        /// </summary>
        public static void Init(IAssetProvider provider = null, IUIViewFactory uiFactory = null)
        {
            if (Inited)
            {
                Log.W("Game", "重复 Init，已忽略");
                return;
            }

            var builder = new ContainerBuilder().SetName("RoomKit");

            // ---- 替换点：外部依赖（资源后端、UI 工厂）在组合根决定 ----
            builder.RegisterValue(
                provider ?? new ResourcesAssetProvider(),
                new[] { typeof(IAssetProvider) });

            if (uiFactory != null)
            {
                builder.RegisterValue(uiFactory, new[] { typeof(IUIViewFactory) });
            }
            else
            {
                builder.RegisterType(
                    typeof(ResourcesUIViewFactory),
                    new[] { typeof(IUIViewFactory) },
                    Lifetime.Singleton,
                    ReflexResolution.Lazy);
            }

            // ---- 服务：依赖关系写在各自的构造函数里，这里只声明"有哪些服务" ----
            builder.RegisterType(typeof(EventBus), Lifetime.Singleton, ReflexResolution.Lazy);
            builder.RegisterType(typeof(ResLoader), Lifetime.Singleton, ReflexResolution.Lazy);
            builder.RegisterType(typeof(PoolManager), Lifetime.Singleton, ReflexResolution.Lazy);
            builder.RegisterType(typeof(TimerService), Lifetime.Singleton, ReflexResolution.Lazy);

            // ---- 配置表来源：编辑器直读 CSV，包内读二进制；ConfigService 对两者无感 ----
#if UNITY_EDITOR
            builder.RegisterType(
                typeof(EditorConfigSource),
                new[] { typeof(IConfigSource) },
                Lifetime.Singleton,
                ReflexResolution.Lazy);
#else
            builder.RegisterType(
                typeof(BinaryConfigSource),
                new[] { typeof(IConfigSource) },
                Lifetime.Singleton,
                ReflexResolution.Lazy);
#endif
            builder.RegisterType(typeof(ConfigService), Lifetime.Singleton, ReflexResolution.Lazy);
            builder.RegisterType(typeof(UIManager), Lifetime.Singleton, ReflexResolution.Lazy);
            builder.RegisterType(typeof(GameServices), Lifetime.Singleton, ReflexResolution.Lazy);

            ReflexContainer container = null;
            try
            {
                container = builder.Build();
                // 一次解析服务图：Reflex 会按构造函数把依赖全部注入并创建 Singleton
                Services = container.Resolve<GameServices>();
            }
            catch
            {
                container?.Dispose();   // 别把半初始化的 UI / 资源留在场上
                Services = null;
                throw;
            }

            Container = container;

            var go = new GameObject("[GameRoot]");
            // 编辑器工具/EditMode 测试里不能调用 DontDestroyOnLoad（会抛异常），只有运行时才需要常驻
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            Root = go.AddComponent<GameRoot>();

            Log.I("Game", "初始化完成");
        }

        /// <summary>
        /// 启动期预加载配置表：
        ///   - 编辑器：检查 Assets/RoomKit/Config/&lt;table&gt;.csv 是否存在；
        ///   - 包内：通过 ResLoader 预加载 ConfigBin/&lt;table&gt;.bytes（keep=true 常驻）。
        /// 回调参数 = 是否所有表都加载成功。
        ///
        /// 为什么不在 Load 时按需加载：AssetBundle / Addressables 没有可靠的同步读手段，
        /// 阻塞主线程等 IO 在移动端等于卡死。所以统一成"启动期预加载 → 运行期同步读缓存"，
        /// 配置表和 prefab 走同一条 provider 路径，换 Addressables 时不用改配置代码。
        /// </summary>
        public static void PreloadConfig(string[] tables, Action<bool> onDone = null)
        {
            var services = Services;
            if (services == null) throw new InvalidOperationException("[Game] 还没 Init，不能预加载配置表");

            services.Config.PreloadAsync(tables, onDone);
        }

        /// <summary>唯一驱动源：所有需要帧更新的服务都从这里走，避免满地 Update。</summary>
        public static void Tick(float dt, float unscaledDt)
        {
            var services = Services;
            if (services == null) return;

            services.Timers.Tick(dt, unscaledDt);
            services.UI.Tick(dt);
        }

        public static void Shutdown()
        {
            if (!Inited) return;

            var container = Container;
            Services = null;      // 先摘门面：服务 Dispose 期间如果有人访问 Game.Xxx，拿到 null 而不是半死的对象
            Container = null;

            container?.Dispose(); // Reflex 按创建逆序释放它创建的 IDisposable Singleton

            if (Root != null) UnityObjectUtil.Destroy(Root.gameObject);
            Root = null;
            Log.I("Game", "已关闭");
        }
    }

    /// <summary>
    /// 服务图：容器按构造函数注入，把全局服务一次性交给门面。
    /// 新增一个全局服务 = 在 Game.Init 里注册 + 在这里加一个参数，门面属性跟着转发即可。
    /// </summary>
    public sealed class GameServices
    {
        public EventBus Events { get; }
        public ResLoader Res { get; }
        public PoolManager Pool { get; }
        public UIManager UI { get; }
        public TimerService Timers { get; }
        public ConfigService Config { get; }

        public GameServices(
            EventBus events,
            ResLoader res,
            PoolManager pool,
            UIManager ui,
            TimerService timers,
            ConfigService config)
        {
            Events = events ?? throw new ArgumentNullException(nameof(events));
            Res = res ?? throw new ArgumentNullException(nameof(res));
            Pool = pool ?? throw new ArgumentNullException(nameof(pool));
            UI = ui ?? throw new ArgumentNullException(nameof(ui));
            Timers = timers ?? throw new ArgumentNullException(nameof(timers));
            Config = config ?? throw new ArgumentNullException(nameof(config));
        }
    }

    /// <summary>只有一个职责：把引擎的 Update 转成 Game.Tick。</summary>
    public sealed class GameRoot : MonoBehaviour
    {
        void Update()
        {
            if (Game.Inited) Game.Tick(Time.deltaTime, Time.unscaledDeltaTime);
        }

        void OnApplicationQuit() => Game.Shutdown();

        void OnDestroy()
        {
            if (ReferenceEquals(this, Game.Root)) Game.Shutdown();
        }
    }
}
