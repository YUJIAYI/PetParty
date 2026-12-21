using System;
using System.IO;
using UnityEngine;

namespace PetParty.Config
{
    /// <summary>
    /// 表管线约定路径。
    ///
    /// 目录即协议：新增一张表只放一个 CSV，不改任何常量、不手写代码。
    ///   - 源数据（编辑器直读）：Assets/Config/&lt;table&gt;.csv
    ///   - 生成代码（只读）：Assets/Config/Generated/&lt;Table&gt;Row.cs + ConfigTableRegistry.cs
    ///   - 二进制表（包内读取）：Assets/Config/Resources/ConfigBin/&lt;table&gt;.bytes
    ///
    /// 为什么二进制放 Resources 而不是 StreamingAssets：
    ///   1) 现有 ResLoader 的契约是「启动期异步预加载 → 运行期同步读」，
    ///      Addressables/AssetBundle/Resources 都能满足；StreamingAssets 在 Android 上只能用
    ///      UnityWebRequest 异步读，会破坏这个契约；
    ///   2) 二进制表走和 prefab/图集同一条资源路径，换 Addressables 时只改 source 实现；
    ///   3) 仍是一表一文件，局部替换/热更粒度不变。
    /// 如果项目坚持 StreamingAssets，只需新增一个 IConfigSource，不影响生成器/行类/注册表。
    /// </summary>
    public static class TablePaths
    {
        public const string ConfigRoot = "Assets/Config";
        public const string GeneratedRoot = ConfigRoot + "/Generated";
        public const string BinaryRoot = ConfigRoot + "/Resources/ConfigBin";

        /// <summary>二进制表在资源系统里的 key 前缀（和旧的 Config/ CSV key 明确区分）。</summary>
        public const string BinaryKeyPrefix = "ConfigBin/";

        /// <summary>生成代码的命名空间。</summary>
        public const string GeneratedNamespace = "PetParty.Config.Generated";

        public static string CsvPath(string table) => ConfigRoot + "/" + table + ".csv";
        public static string GeneratedRowPath(string table) => GeneratedRoot + "/" + PascalStem(table) + "Row.cs";
        public static string GeneratedRegistryPath => GeneratedRoot + "/ConfigTableRegistry.cs";

        /// <summary>全部表的静态入口（一次预加载 + GetXxx(id)），参考 RUAlive 的 StaticData。</summary>
        public static string GeneratedDataPath => GeneratedRoot + "/ConfigData.cs";
        public static string GeneratedAsmdefPath => GeneratedRoot + "/PetParty.Config.Generated.asmdef";
        public static string BinaryAssetPath(string table) => BinaryRoot + "/" + table + ".bytes";

        /// <summary>表在资源系统里的 key：只和表名有关，和文件扩展名无关。</summary>
        public static string BinaryKey(string table) => BinaryKeyPrefix + table;

        /// <summary>
        /// 生成文件名用的 Pascal 化（与 ConfigNames.ToPascal 的主要行为一致）：
        /// 表名 furniture → FurnitureRow.cs，my_table → MyTableRow.cs。
        /// 文件名和类名对齐，避免 Linux/macOS 大小写敏感时找不到生成物。
        /// </summary>
        static string PascalStem(string table)
        {
            if (string.IsNullOrEmpty(table)) return "Column";

            var sb = new System.Text.StringBuilder(table.Length + 4);
            bool upperNext = true;
            for (int i = 0; i < table.Length; i++)
            {
                char c = table[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    if (upperNext && c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
                    sb.Append(c);
                    upperNext = false;
                }
                else
                {
                    upperNext = true;
                }
            }

            if (sb.Length == 0) sb.Append("Column");
            if (sb[0] >= '0' && sb[0] <= '9') sb.Insert(0, '_');
            return sb.ToString();
        }

        /// <summary>
        /// 表名同时用于文件名、资源 key 和生成类名，所以只允许字母/数字/下划线。
        /// 不允许 '/'、'.'、空格：它们会让路径和资源 key 在不同后端上出现歧义。
        /// </summary>
        public static bool IsValidTableName(string table)
        {
            if (string.IsNullOrEmpty(table)) return false;

            for (int i = 0; i < table.Length; i++)
            {
                char c = table[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }

            return true;
        }

        /// <summary>
        /// Assets/... 相对路径 → 磁盘绝对路径。运行时的编辑器直读会用到；Player 不会调用。
        /// </summary>
        public static string ToAbsolute(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) throw new ArgumentException("资产路径为空", nameof(assetPath));

            string p = assetPath.Replace('\\', '/');
            const string prefix = "Assets/";

            if (p.StartsWith(prefix, StringComparison.Ordinal))
            {
                // Application.dataPath 已经指向 <project>/Assets，不能重复拼 Assets
                return Path.Combine(Application.dataPath, p.Substring(prefix.Length)).Replace('\\', '/');
            }

            if (Path.IsPathRooted(p)) return p;

            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", p)).Replace('\\', '/');
        }
    }
}
