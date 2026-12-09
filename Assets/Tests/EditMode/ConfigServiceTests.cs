using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PetParty.Config;
using PetParty.Res;

namespace PetParty.Tests
{
    /// <summary>测试用配置行：只认 id / name 两列。</summary>
    sealed class TestRow : IConfigRow
    {
        public int Id { get; private set; }
        public string Name;

        public void Parse(string[] cells, IReadOnlyDictionary<string, int> header)
        {
            Id = int.Parse(cells[header["id"]]);
            Name = cells[header["name"]];
        }
    }

    /// <summary>
    /// 配置表只依赖"按 key 取文本"这一个委托，所以不用碰 Resources / Addressables
    /// 就能把缓存、去重、失败语义全测掉。
    /// </summary>
    [TestFixture]
    public class ConfigServiceTests
    {
        const string Sample = "id,name\n1,wardrobe\n2,cat-bed\n";

        [Test]
        public void Load_ParsesRows()
        {
            int reads = 0;
            var config = new ConfigService(_ => { reads++; return Sample; });

            var rows = config.Load<TestRow>("furniture");

            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("cat-bed", rows[2].Name);
            Assert.AreEqual(1, reads, "一次 Load 只读一次文本");
        }

        [Test]
        public void Load_SecondCall_HitsCache()
        {
            int reads = 0;
            var config = new ConfigService(_ => { reads++; return Sample; });

            config.Load<TestRow>("furniture");
            config.Load<TestRow>("furniture");

            Assert.AreEqual(1, reads, "第二次应该命中缓存");
        }

        [Test]
        public void Load_ReadsKeyWithConfigPrefix()
        {
            string seen = null;
            var config = new ConfigService(key => { seen = key; return Sample; });

            config.Load<TestRow>("furniture");

            Assert.AreEqual(ConfigService.Key("furniture"), seen);
        }

        [Test]
        public void Load_MissingText_Throws()
        {
            var config = new ConfigService(_ => null);

            var e = Assert.Throws<InvalidOperationException>(() => config.Load<TestRow>("furniture"));
            StringAssert.Contains("未预加载", e.Message);
        }

        [Test]
        public void Load_MissingText_DoesNotPoisonCache()
        {
            string text = null;
            var config = new ConfigService(_ => text);

            Assert.IsFalse(config.TryLoad<TestRow>("furniture", out _));

            text = Sample;   // 资源晚一步到位：不需要 Reload，重试就该成功
            var rows = config.Load<TestRow>("furniture");

            Assert.AreEqual(2, rows.Count);
        }

        [Test]
        public void TryLoad_MissingText_ReturnsFalseAndNull()
        {
            var config = new ConfigService(_ => null);

            Assert.IsFalse(config.TryLoad<TestRow>("furniture", out var rows));
            Assert.IsNull(rows);
        }

        [Test]
        public void Load_DuplicateId_KeepsFirst()
        {
            var config = new ConfigService(_ => "id,name\n1,first\n1,second\n");

            var rows = config.Load<TestRow>("t");

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual("first", rows[1].Name);
        }

        [Test]
        public void Load_SkipsBlankLine()
        {
            var config = new ConfigService(_ => "id,name\n\n1,chair\n");

            var rows = config.Load<TestRow>("t");

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual("chair", rows[1].Name);
        }

        [Test]
        public void Reload_DropsCache_SoNextLoadRefetches()
        {
            int reads = 0;
            var config = new ConfigService(_ => { reads++; return Sample; });

            config.Load<TestRow>("furniture");
            config.Reload("furniture");
            config.Load<TestRow>("furniture");

            Assert.AreEqual(2, reads);
        }

        [Test]
        public void Load_SameTableWithDifferentRowType_Throws()
        {
            var config = new ConfigService(_ => Sample);
            config.Load<TestRow>("furniture");

            Assert.Throws<InvalidOperationException>(() => config.Load<OtherRow>("furniture"));
        }

        sealed class OtherRow : IConfigRow
        {
            public int Id { get; private set; }
            public void Parse(string[] cells, IReadOnlyDictionary<string, int> header) => Id = int.Parse(cells[0]);
        }
    }

    /// <summary>
    /// 端到端：配置表真的走 ResLoader（keep=true 常驻），而不是绕过它去读 Resources。
    /// </summary>
    [TestFixture]
    public class ConfigThroughResLoaderTests
    {
        sealed class FakeProvider : IAssetProvider
        {
            public readonly Dictionary<string, UnityEngine.Object> Assets =
                new Dictionary<string, UnityEngine.Object>();

            public int LoadCalls;

            public void LoadAsync<T>(string key, Action<T> onLoaded) where T : UnityEngine.Object
            {
                LoadCalls++;
                Assets.TryGetValue(key, out var asset);
                onLoaded?.Invoke(asset as T);
            }

            public void Unload(UnityEngine.Object asset) { }
        }

        [Test]
        public void PreloadOnce_ThenReadSynchronously()
        {
            string key = ConfigService.Key("furniture");
            var provider = new FakeProvider();
            provider.Assets[key] = new TextAsset("id,name\n1,chair\n");

            var res = new ResLoader(provider);

            // 等价于 Game.PreloadConfig("furniture") 做的事
            res.LoadAsync<TextAsset>(key, null, keep: true);

            var config = new ConfigService(new ResConfigTextSource(res));

            Assert.IsTrue(config.TryLoad<TestRow>("furniture", out var rows));
            Assert.AreEqual("chair", rows[1].Name);
            Assert.AreEqual(1, provider.LoadCalls);

            // 常驻资源：Release 之后仍然可读，这正是 keep 的语义
            res.Release(key);
            Assert.IsTrue(res.TryGet<TextAsset>(key, out _), "keep=true 的配置表不该被卸载");
            Assert.IsTrue(config.TryLoad<TestRow>("furniture", out _));

            res.Dispose();
        }

        [Test]
        public void MissingAsset_TryLoadFails_AndLoadThrows()
        {
            var res = new ResLoader(new FakeProvider());

            var config = new ConfigService(new ResConfigTextSource(res));

            Assert.IsFalse(config.TryLoad<TestRow>("furniture", out _));
            Assert.Throws<InvalidOperationException>(() => config.Load<TestRow>("furniture"));

            res.Dispose();
        }
    }
}
