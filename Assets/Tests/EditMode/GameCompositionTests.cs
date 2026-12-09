using System;
using NUnit.Framework;
using PetParty.Config;
using PetParty.Core;
using PetParty.Events;
using PetParty.Res;
using PetParty.UI;

namespace PetParty.Tests
{
    /// <summary>
    /// 组合根冒烟测试：Game.Init 必须能把完整服务图装起来，Shutdown 必须清干净。
    /// Reflex 本身有上游测试，这里只验证 PetParty 的注册是否完整、关闭是否干净。
    /// </summary>
    [TestFixture]
    public class GameCompositionTests
    {
        sealed class FakeAssetProvider : IAssetProvider
        {
            public void LoadAsync<T>(string key, Action<T> onLoaded) where T : UnityEngine.Object
                => onLoaded?.Invoke(null);

            public void Unload(UnityEngine.Object asset)
            {
            }
        }

        [TearDown]
        public void TearDown()
        {
            Game.Shutdown();
        }

        [Test]
        public void Init_BuildsTheWholeServiceGraph()
        {
            Game.Init();

            Assert.IsTrue(Game.Inited);
            Assert.IsNotNull(Game.Container, "容器应该保留下来供诊断/测试使用");
            Assert.IsNotNull(Game.Services, "服务图应该已经解析完成");

            Assert.IsNotNull(Game.Events);
            Assert.IsNotNull(Game.Res);
            Assert.IsNotNull(Game.Pool);
            Assert.IsNotNull(Game.UI);
            Assert.IsNotNull(Game.Timers);
            Assert.IsNotNull(Game.Config);
            Assert.IsNotNull(Game.Root);

            // 门面拿到的就是容器里的单例，不是又 new 了一份
            Assert.AreSame(Game.Events, Game.Container.Resolve<EventBus>());
            Assert.AreSame(Game.Res, Game.Container.Resolve<ResLoader>());
            Assert.AreSame(Game.Config, Game.Container.Resolve<ConfigService>());

            // 接口注册确实指向可用的适配器：编辑器直读 CSV，包内读二进制
            Assert.IsTrue(Game.Container.HasBinding<IConfigSource>());
#if UNITY_EDITOR
            Assert.IsInstanceOf<EditorConfigSource>(Game.Container.Resolve<IConfigSource>());
            Assert.AreEqual("csv", Game.Config.Mode);
#endif
        }

        [Test]
        public void Init_KeepsExternalProviderAndUiFactory()
        {
            var provider = new FakeAssetProvider();
            var uiFactory = new DelegateUIViewFactory();

            Game.Init(provider, uiFactory);

            Assert.AreSame(provider, Game.Container.Resolve<IAssetProvider>());
            Assert.AreSame(uiFactory, Game.Container.Resolve<IUIViewFactory>());
        }

        [Test]
        public void Shutdown_ClearsFacade_AndContainerCanBeRebuilt()
        {
            Game.Init();
            var oldRes = Game.Res;

            Game.Shutdown();

            Assert.IsFalse(Game.Inited);
            Assert.IsNull(Game.Container);
            Assert.IsNull(Game.Services);
            Assert.IsNull(Game.Res);
            Assert.IsNull(Game.Events);

            // 重新初始化：证明关掉后容器/静态状态是干净的，可以再次启动
            Game.Init();

            Assert.IsTrue(Game.Inited);
            Assert.IsNotNull(Game.Res);
            Assert.AreNotSame(oldRes, Game.Res);
        }
    }
}
