using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Reflex.Attributes;
using RoomKit.Core;
using RoomKit.Res;

namespace RoomKit.Config
{
    /// <summary>
    /// 一行配置。
    ///
    /// 旧实现要求每张表手写 Parse；新管线由生成器生成 XxxRow.Parse，业务侧不再手写。
    /// 接口保留 Id + Parse，是为了：
    ///   1) 旧表/测试仍然可以手写行类型；
    ///   2) 文本模式（编辑器直读 CSV）统一走这个入口；
    ///   3) 二进制模式只要求额外实现 IConfigBinaryRow。
    /// </summary>
    public interface IConfigRow
    {
        int Id { get; }
        void Parse(string[] cells, IReadOnlyDictionary<string, int> header);
    }

    /// <summary>
    /// 极简 CSV 解析（支持引号包裹、引号内逗号、双引号转义、CRLF）。
    /// 为什么不用 JsonUtility：它不支持泛型容器、不支持顶层数组、不支持 Dictionary，
    /// 而策划最顺手的就是 Excel → CSV。
    /// </summary>
    public static class Csv
    {
        public static List<string[]> Parse(string text)
        {
            var rows = new List<string[]>();
            if (string.IsNullOrEmpty(text)) return rows;

            var row = new List<string>(16);
            var cell = new StringBuilder(32);
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            cell.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        cell.Append(c);
                    }
                    continue;
                }

                switch (c)
                {
                    case '"':
                        inQuotes = true;
                        break;
                    case ',':
                        row.Add(cell.ToString());
                        cell.Clear();
                        break;
                    case '\r':
                        break;
                    case '\n':
                        row.Add(cell.ToString());
                        cell.Clear();
                        rows.Add(row.ToArray());
                        row.Clear();
                        break;
                    default:
                        cell.Append(c);
                        break;
                }
            }

            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row.ToArray());
            }

            return rows;
        }
    }

    /// <summary>
    /// 旧文本来源抽象。新管线用 IConfigSource（支持二进制），这里保留用于兼容手写行类型和旧测试。
    /// </summary>
    public interface IConfigTextSource
    {
        /// <summary>按资源 key 取 CSV 文本；取不到返回 null（不要抛异常）。</summary>
        string Read(string key);
    }

    /// <summary>旧：正式环境从 ResLoader 已加载的常驻资产里同步取文本。</summary>
    public sealed class ResConfigTextSource : IConfigTextSource
    {
        readonly ResLoader _res;

        public ResConfigTextSource(ResLoader res)
        {
            _res = res ?? throw new ArgumentNullException(nameof(res));
        }

        public string Read(string key)
        {
            return _res.TryGet<TextAsset>(key, out var asset) ? asset.text : null;
        }
    }

    /// <summary>测试/工具用：直接喂一个委托，不碰任何资源系统。</summary>
    public sealed class DelegateConfigTextSource : IConfigTextSource
    {
        readonly Func<string, string> _read;

        public DelegateConfigTextSource(Func<string, string> read)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
        }

        public string Read(string key) => _read(key);
    }

    /// <summary>
    /// 配置表服务：字节/文本 → 行对象字典。
    ///
    /// 双模式（同一个类、同一个缓存、同一个行类型）：
    ///   - CSV 模式：编辑器直读 Assets/RoomKit/Config/&lt;table&gt;.csv，改表 + Reload 即生效；
    ///   - 二进制模式：包内读 ConfigBin/&lt;table&gt;.bytes，启动期预加载，运行期同步读；
    ///   - ForceBinary：编辑器里强制走二进制，提前验证打包路径（G3）。
    ///
    /// 契约仍是「启动期预加载，运行期同步读」：
    ///   - 预加载：Game.PreloadConfig → ConfigService.PreloadAsync → IConfigSource
    ///   - 读取：Load/TryLoad 只查缓存 + 已预加载的 TextAsset，不发起同步 IO
    /// 为什么不在 Load 时按需加载：AssetBundle/Addressables 没有可靠的同步读手段，
    /// 阻塞主线程等 IO 在移动端等于卡死。
    /// </summary>
    public sealed class ConfigService : IDisposable
    {
        /// <summary>旧 CSV 路径的 key 前缀（仅 legacy 模式使用）。</summary>
        public const string Root = "Config/";

        /// <summary>旧：表名 → 资源 key。新 IConfigSource 直接使用表名。</summary>
        public static string Key(string table) => Root + table;

        readonly IConfigSource _source;
        readonly IConfigTextSource _textSource;
        readonly Dictionary<string, object> _cache = new Dictionary<string, object>(16);
        bool _forceBinary;

        /// <summary>
        /// 编辑器专用开关：即使当前 source 是 CSV，也强制按二进制解析。
        /// 切换时清缓存，避免同一张表混用两种来源的数据。
        /// </summary>
        public bool ForceBinary
        {
            get => _forceBinary;
            set
            {
                if (_forceBinary == value) return;
                _forceBinary = value;
                _cache.Clear();
            }
        }

        public bool UsingBinary => _source != null && (_source.IsBinary || ForceBinary);

        public string Mode
        {
            get
            {
                if (_source == null) return "legacy-text";
                return UsingBinary ? "binary" : "csv";
            }
        }

        /// <summary>
        /// 容器注入用的主构造函数。有多个构造函数时 Reflex 靠 [ReflexConstructor] 选中它。
        /// </summary>
        [ReflexConstructor]
        public ConfigService(IConfigSource source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>旧构造：只读文本（保留给手写行类型/旧测试）。</summary>
        public ConfigService(IConfigTextSource source)
        {
            _textSource = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>便捷重载：测试里直接传 lambda，等价于 DelegateConfigTextSource。</summary>
        public ConfigService(Func<string, string> readText)
            : this(new DelegateConfigTextSource(readText))
        {
        }

        public IReadOnlyDictionary<int, T> Load<T>(string table) where T : class, IConfigRow, new()
        {
            if (string.IsNullOrEmpty(table)) throw new ArgumentException("表名为空", nameof(table));

            if (TryLoad(table, out IReadOnlyDictionary<int, T> rows)) return rows;

            throw new InvalidOperationException(
                $"[Config] 表 \"{table}\" 不可用（mode={Mode}）：未预加载或资源缺失。" +
                "启动时先调用 Game.PreloadConfig(...)，等回调完成后再同步取表；" +
                "编辑器检查 Assets/RoomKit/Config/<table>.csv，包内检查 .bytes 是否执行过 Rebuild All。");
        }

        public bool TryLoad<T>(string table, out IReadOnlyDictionary<int, T> rows) where T : class, IConfigRow, new()
        {
            rows = null;
            if (string.IsNullOrEmpty(table)) return false;

            if (_cache.TryGetValue(table, out var cached))
            {
                rows = cached as IReadOnlyDictionary<int, T>;
                if (rows != null) return true;
                throw new InvalidOperationException(
                    $"[Config] 表 {table} 已按另一种行类型加载过，同一张表只能用同一个 T");
            }

            try
            {
                byte[] bytes;
                IReadOnlyDictionary<int, T> result;

                if (_source == null)
                {
                    // ---- legacy：旧 IConfigTextSource，只支持 CSV 文本 ----
                    string text = _textSource.Read(Key(table));
                    if (text == null) return false; // 不缓存失败：资源晚一点到位时可以直接重试
                    result = ParseText<T>(table, text);
                }
                else if (_source.IsBinary)
                {
                    bytes = _source.Read(table);
                    if (bytes == null) return false;
                    result = ParseBinary<T>(table, bytes);
                }
                else if (ForceBinary)
                {
                    var dual = _source as IConfigBinarySource;
                    if (dual == null)
                        throw new InvalidOperationException($"[Config] 当前 source 不支持 ForceBinary（{_source.GetType().Name}）");

                    bytes = dual.ReadBinary(table);
                    if (bytes == null)
                    {
                        Log.E("Config", $"ForceBinary 开启但二进制表 {TablePaths.BinaryAssetPath(table)} 不存在");
                        return false;
                    }
                    result = ParseBinary<T>(table, bytes);
                }
                else
                {
                    bytes = _source.Read(table);
                    if (bytes == null) return false;
                    result = ParseText<T>(table, Encoding.UTF8.GetString(bytes));
                }

                _cache[table] = result;
                rows = result;
                return true;
            }
            catch (ConfigDataException)
            {
                throw;
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"[Config] 读取表 {table} 失败（mode={Mode}）", e);
            }
        }

        IReadOnlyDictionary<int, T> ParseBinary<T>(string table, byte[] bytes) where T : class, IConfigRow, new()
        {
            if (!typeof(IConfigBinaryRow).IsAssignableFrom(typeof(T)))
            {
                throw new ConfigDataException(
                    $"[Config] 表 {table} 的 T={typeof(T).Name} 不支持二进制（未实现 IConfigBinaryRow）。" +
                    "请用 RoomKit/Config/Rebuild All 生成的 XxxRow。");
            }

            var rows = ConfigBinary.ReadTable<T>(bytes, table);
            Log.I("Config", $"加载 {table}（binary）：{rows.Count} 行");
            return rows;
        }

        IReadOnlyDictionary<int, T> ParseText<T>(string table, string text) where T : class, IConfigRow, new()
        {
            var csvRows = Csv.Parse(text);
            var result = new Dictionary<int, T>(Math.Max(csvRows.Count, 8));

            if (csvRows.Count == 0)
            {
                Log.E("Config", $"{table} 是空表");
                return result;
            }

            var header = BuildHeader(csvRows[0]);
            if (!header.ContainsKey("id"))
            {
                Log.E("Config", $"{table} 表头缺少 id 列");
                return result;
            }

            for (int r = 1; r < csvRows.Count; r++)
            {
                var cells = csvRows[r];
                if (cells.Length == 0 || string.IsNullOrEmpty(cells[0])) continue; // 跳过空行/注释行

                var row = new T();
                try
                {
                    row.Parse(cells, header);
                }
                catch (Exception e)
                {
                    Log.E("Config", $"{table} 第 {r + 1} 行解析失败：", e);
                    continue;
                }

                if (result.ContainsKey(row.Id))
                {
                    Log.W("Config", $"{table} 出现重复 Id={row.Id}，后者被忽略");
                    continue;
                }

                result[row.Id] = row;
            }

            Log.I("Config", $"加载 {table}（csv）：{result.Count} 行");
            return result;
        }

        /// <summary>
        /// 表头支持两种写法：
        ///   - 新：id:int,name:string（类型声明，生成器/导表器使用）
        ///   - 旧：id,name（纯列名）
        /// 运行时只取冒号前的列名，类型由生成的 Parse 负责。
        /// </summary>
        static Dictionary<string, int> BuildHeader(string[] headerRow)
        {
            var header = new Dictionary<string, int>(headerRow.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < headerRow.Length; i++)
            {
                string key = (headerRow[i] ?? string.Empty).Trim().TrimStart('\uFEFF');
                if (key.Length == 0) continue;

                int colon = key.IndexOf(':');
                if (colon > 0) key = key.Substring(0, colon).Trim();
                if (key.Length == 0) continue;

                header[key] = i;
            }
            return header;
        }

        /// <summary>
        /// 启动期预加载。CSV 模式检查文件存在；二进制模式通过 ResLoader 预加载 .bytes（keep=true）。
        /// </summary>
        public void PreloadAsync(string[] tables, Action<bool> onDone = null)
        {
            if (tables == null || tables.Length == 0)
            {
                onDone?.Invoke(true);
                return;
            }

            if (_source is IConfigSourcePreload preload)
            {
                preload.PreloadAsync(tables, onDone);
                return;
            }

            onDone?.Invoke(true);
        }

        /// <summary>编辑器内改表后热重载（只丢缓存，下次 Load 重新取数据）。</summary>
        public void Reload(string table) => _cache.Remove(table);

        public void ReloadAll() => _cache.Clear();

        public void Dispose() => _cache.Clear();
    }
}
