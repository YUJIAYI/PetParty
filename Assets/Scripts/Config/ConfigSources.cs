using System;
using System.IO;
using UnityEngine;
using PetParty.Core;
using PetParty.Res;

namespace PetParty.Config
{
    /// <summary>
    /// 表数据来源。ConfigService 只认这个接口，不关心字节来自 CSV 文件、Resources、
    /// AssetBundle 还是测试里的一段内存。
    ///
    /// 契约：**启动期预加载，运行期同步读**。Read 返回 null 表示"没有这张表"，
    /// 不要抛异常；真正的解析错误由 ConfigService/ConfigBinary 抛。
    /// </summary>
    public interface IConfigSource
    {
        /// <summary>true = Read 返回二进制表；false = Read 返回 UTF-8 CSV 字节。</summary>
        bool IsBinary { get; }

        byte[] Read(string table);
    }

    /// <summary>
    /// 编辑器双模式用：除了 CSV 还能读同表的二进制，ForceBinary 时切换过去验证打包路径。
    /// Player 的 BinaryConfigSource 只实现 IConfigSource，不暴露 CSV。
    /// </summary>
    public interface IConfigBinarySource : IConfigSource
    {
        byte[] ReadBinary(string table);
    }

    /// <summary>需要异步预加载的来源（Resources/Addressables/AssetBundle）。</summary>
    public interface IConfigSourcePreload
    {
        void PreloadAsync(string[] tables, Action<bool> onDone);
    }

    /// <summary>
    /// 包内二进制来源：通过 ResLoader 异步预加载 TextAsset（.bytes），运行期同步取 bytes。
    /// 不直接 File.ReadAllBytes，所以 Android/iOS/AssetBundle 都是同一条路径。
    /// </summary>
    public sealed class BinaryConfigSource : IConfigSource, IConfigSourcePreload
    {
        readonly ResLoader _res;

        public BinaryConfigSource(ResLoader res)
        {
            _res = res ?? throw new ArgumentNullException(nameof(res));
        }

        public bool IsBinary => true;

        public byte[] Read(string table)
        {
            if (string.IsNullOrEmpty(table)) return null;
            return _res.TryGet<TextAsset>(TablePaths.BinaryKey(table), out var asset) ? asset.bytes : null;
        }

        public void PreloadAsync(string[] tables, Action<bool> onDone)
        {
            if (tables == null || tables.Length == 0)
            {
                onDone?.Invoke(true);
                return;
            }

            int pending = tables.Length;
            bool allOk = true;

            for (int i = 0; i < tables.Length; i++)
            {
                string key = TablePaths.BinaryKey(tables[i]);
                _res.LoadAsync<TextAsset>(key, asset =>
                {
                    if (asset == null)
                    {
                        allOk = false;
                        Log.E("Config", $"二进制表预加载失败：{key}（先执行 PetParty/Config/Rebuild All）");
                    }

                    if (--pending == 0) onDone?.Invoke(allOk);
                }, keep: true);
            }
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// 编辑器来源：CSV 直接读磁盘（改表后 Reload 即生效，不用等资源导入）；
    /// 同时持有 BinaryConfigSource，ForceBinary=true 时走包内同一份二进制，提前暴露"打包才炸"的问题。
    /// </summary>
    public sealed class EditorConfigSource : IConfigBinarySource, IConfigSourcePreload
    {
        readonly BinaryConfigSource _binary;

        public EditorConfigSource(ResLoader res)
        {
            _binary = new BinaryConfigSource(res);
        }

        public bool IsBinary => false;

        public byte[] Read(string table)
        {
            if (string.IsNullOrEmpty(table)) return null;
            string path = TablePaths.ToAbsolute(TablePaths.CsvPath(table));
            if (!File.Exists(path)) return null;
            return File.ReadAllBytes(path);
        }

        public byte[] ReadBinary(string table) => _binary.Read(table);

        public void PreloadAsync(string[] tables, Action<bool> onDone)
        {
            if (tables == null || tables.Length == 0)
            {
                onDone?.Invoke(true);
                return;
            }

            bool csvOk = true;
            for (int i = 0; i < tables.Length; i++)
            {
                string path = TablePaths.ToAbsolute(TablePaths.CsvPath(tables[i]));
                if (File.Exists(path)) continue;

                csvOk = false;
                Log.E("Config", $"CSV 表不存在：{TablePaths.CsvPath(tables[i])}");
            }

            // 即使本次不强制二进制，也把二进制常驻起来：切 ForceBinary 时不必重新预加载。
            _binary.PreloadAsync(tables, binaryOk =>
            {
                if (!binaryOk)
                    Log.W("Config", "有二进制表缺失：编辑器普通模式仍可跑 CSV，ForceBinary 会失败（执行 Rebuild All 可修复）");
                onDone?.Invoke(csvOk);
            });
        }
    }
#endif

    /// <summary>测试/工具用：直接喂两个委托，不碰文件系统和资源系统。</summary>
    public sealed class DelegateConfigSource : IConfigBinarySource, IConfigSourcePreload
    {
        readonly Func<string, byte[]> _read;
        readonly Func<string, byte[]> _readBinary;
        readonly bool _isBinary;

        public DelegateConfigSource(
            Func<string, byte[]> read,
            bool isBinary = false,
            Func<string, byte[]> readBinary = null)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _readBinary = readBinary;
            _isBinary = isBinary;
        }

        public bool IsBinary => _isBinary;

        public byte[] Read(string table) => _read(table);

        public byte[] ReadBinary(string table)
        {
            if (_readBinary == null)
                throw new InvalidOperationException("DelegateConfigSource 没有配置二进制读取委托");
            return _readBinary(table);
        }

        public void PreloadAsync(string[] tables, Action<bool> onDone)
        {
            bool ok = true;
            if (tables != null)
            {
                for (int i = 0; i < tables.Length; i++)
                {
                    if (Read(tables[i]) == null) ok = false;
                }
            }
            onDone?.Invoke(ok);
        }
    }
}
