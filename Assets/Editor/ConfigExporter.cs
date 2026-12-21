using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PetParty.Config;

namespace PetParty.EditorTools
{
    /// <summary>
    /// 导表器：扫描 Assets/Config/*.csv →
    ///   1) 校验表头/类型/主键；
    ///   2) 生成 XxxRow.cs + ConfigTableRegistry.cs；
    ///   3) 导出 ConfigBin/*.bytes（RKC1）。
    ///
    /// 入口：
    ///   - 菜单 PetParty/Config/Rebuild All（开发时一条龙）
    ///   - 菜单 PetParty/Config/Validate（只校验）
    ///   - Build Hook 在构建前只重导二进制并检查生成代码是否过期
    ///   - 命令行 -executeMethod PetParty.EditorTools.ConfigCli.RebuildAll（CI）
    /// </summary>
    public static class ConfigExporter
    {
        const string GeneratedAsmdef =
            "{\n" +
            "    \"name\": \"PetParty.Config.Generated\",\n" +
            "    \"rootNamespace\": \"PetParty.Config.Generated\",\n" +
            "    \"references\": [\n" +
            "        \"PetParty.Scripts\"\n" +
            "    ],\n" +
            "    \"includePlatforms\": [],\n" +
            "    \"excludePlatforms\": [],\n" +
            "    \"allowUnsafeCode\": false,\n" +
            "    \"overrideReferences\": false,\n" +
            "    \"precompiledReferences\": [],\n" +
            "    \"autoReferenced\": true,\n" +
            "    \"defineConstraints\": [],\n" +
            "    \"versionDefines\": [],\n" +
            "    \"noEngineReferences\": false\n" +
            "}\n";

        /// <summary>完整重建：生成代码 + 二进制。代码变化后需要等 Unity 重新编译，再进 Play/出包。</summary>
        public static void RebuildAll(bool throwOnError = true)
        {
            var report = ScanAndParse();
            if (report.Errors.Count > 0)
            {
                LogErrors("Rebuild All", report.Errors);
                if (throwOnError) throw new InvalidOperationException($"导表失败，共 {report.Errors.Count} 个错误，详见 Console");
                return;
            }

            EnsureGeneratedAsmdef();
            Directory.CreateDirectory(TablePaths.ToAbsolute(TablePaths.GeneratedRoot));
            Directory.CreateDirectory(TablePaths.ToAbsolute(TablePaths.BinaryRoot));

            int codeChanged = 0;
            int binaryChanged = 0;
            int totalRows = 0;

            foreach (var table in report.Tables)
            {
                string rowCode = ConfigCodeGenerator.GenerateRow(table);
                if (WriteTextIfChanged(TablePaths.GeneratedRowPath(table.Table), rowCode)) codeChanged++;

                byte[] bytes = ConfigBinaryBuilder.Build(table);
                if (WriteBytesIfChanged(TablePaths.BinaryAssetPath(table.Table), bytes)) binaryChanged++;

                totalRows += table.Rows.Count;
            }

            string registry = ConfigCodeGenerator.GenerateRegistry(report.Tables);
            if (WriteTextIfChanged(TablePaths.GeneratedRegistryPath, registry)) codeChanged++;

            // 全部表的静态入口：业务直接 ConfigData.GetXxx(id)，不用自己 Load<T> + 建字典。
            string dataHub = ConfigCodeGenerator.GenerateDataHub(report.Tables);
            if (WriteTextIfChanged(TablePaths.GeneratedDataPath, dataHub)) codeChanged++;

            AssetDatabase.Refresh();
            Debug.Log($"[Config] Rebuild All 完成：{report.Tables.Count} 张表，{totalRows} 行，代码变更 {codeChanged}，二进制变更 {binaryChanged}。"
                      + (codeChanged > 0 ? " 等 Unity 编译完成后再生效。" : string.Empty));
        }

        /// <summary>
        /// Build Hook 用：只重导二进制，且检查生成代码是否是最新的。
        /// 为什么不在 build 里重新生成代码：Unity 构建前已经编译完脚本，此时写 .cs 不会参与本次构建，
        /// 只会让「代码 hash」和「二进制 hash」对不上；正确做法是让用户先 Rebuild All 并等编译。
        /// </summary>
        public static void RebuildBinaryOnly(bool throwOnError = true, bool refresh = true)
        {
            var report = ScanAndParse();
            var errors = new List<string>(report.Errors);

            if (errors.Count == 0)
            {
                foreach (var table in report.Tables)
                {
                    string expected = ConfigCodeGenerator.GenerateRow(table);
                    string path = TablePaths.ToAbsolute(TablePaths.GeneratedRowPath(table.Table));
                    if (!File.Exists(path) || File.ReadAllText(path) != expected)
                        errors.Add($"生成代码过期：{TablePaths.GeneratedRowPath(table.Table)}，请先执行 PetParty/Config/Rebuild All 并等待编译");
                }

                string expectedRegistry = ConfigCodeGenerator.GenerateRegistry(report.Tables);
                string registryPath = TablePaths.ToAbsolute(TablePaths.GeneratedRegistryPath);
                if (!File.Exists(registryPath) || File.ReadAllText(registryPath) != expectedRegistry)
                    errors.Add("生成注册表过期：请先执行 PetParty/Config/Rebuild All 并等待编译");

                string expectedData = ConfigCodeGenerator.GenerateDataHub(report.Tables);
                string dataPath = TablePaths.ToAbsolute(TablePaths.GeneratedDataPath);
                if (!File.Exists(dataPath) || File.ReadAllText(dataPath) != expectedData)
                    errors.Add("生成静态入口 ConfigData.cs 过期：请先执行 PetParty/Config/Rebuild All 并等待编译");
            }

            if (errors.Count > 0)
            {
                LogErrors("Build", errors);
                if (throwOnError) throw new InvalidOperationException($"配置表未通过构建前校验：\n{string.Join("\n", errors)}");
                return;
            }

            Directory.CreateDirectory(TablePaths.ToAbsolute(TablePaths.BinaryRoot));
            int changed = 0;
            foreach (var table in report.Tables)
            {
                if (WriteBytesIfChanged(TablePaths.BinaryAssetPath(table.Table), ConfigBinaryBuilder.Build(table))) changed++;
            }

            if (refresh) AssetDatabase.Refresh();
            Debug.Log($"[Config] 构建前二进制已刷新：{report.Tables.Count} 张表，变更 {changed} 个文件。");
        }

        /// <summary>只校验，不写任何文件。CI/提交前用。</summary>
        public static List<string> ValidateAll()
        {
            var report = ScanAndParse();
            if (report.Errors.Count > 0) LogErrors("Validate", report.Errors);
            else Debug.Log($"[Config] 校验通过：{report.Tables.Count} 张表，{report.TotalRows} 行。");
            return report.Errors;
        }

        public static void EnsureGeneratedAsmdef()
        {
            string dir = TablePaths.ToAbsolute(TablePaths.GeneratedRoot);
            Directory.CreateDirectory(dir);

            string path = TablePaths.ToAbsolute(TablePaths.GeneratedAsmdefPath);
            if (File.Exists(path)) return;
            File.WriteAllText(path, GeneratedAsmdef, new UTF8Encoding(false));
        }

        sealed class ScanReport
        {
            public readonly List<ConfigCsvTable> Tables = new List<ConfigCsvTable>();
            public readonly List<string> Errors = new List<string>();

            public int TotalRows
            {
                get
                {
                    int n = 0;
                    for (int i = 0; i < Tables.Count; i++) n += Tables[i].Rows.Count;
                    return n;
                }
            }
        }

        static ScanReport ScanAndParse()
        {
            var report = new ScanReport();
            string root = TablePaths.ToAbsolute(TablePaths.ConfigRoot);
            if (!Directory.Exists(root)) return report;

            string[] files = Directory.GetFiles(root, "*.csv", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                string table = Path.GetFileNameWithoutExtension(file);
                if (!TablePaths.IsValidTableName(table))
                {
                    report.Errors.Add($"表名 \"{table}\" 非法：只允许字母、数字、下划线（{file}）");
                    continue;
                }
                if (!seen.Add(table))
                {
                    report.Errors.Add($"表名重复：{table}");
                    continue;
                }

                string text;
                try
                {
                    text = File.ReadAllText(file);
                }
                catch (Exception e)
                {
                    report.Errors.Add($"读取失败 {file}: {e.Message}");
                    continue;
                }

                var tableErrors = new List<string>();
                var parsed = ConfigCsvParser.Parse(table, text, TablePaths.CsvPath(table), tableErrors);

                if (tableErrors.Count > 0)
                {
                    report.Errors.AddRange(tableErrors);
                    continue;
                }

                report.Tables.Add(parsed);
            }

            ValidateDataHubNames(report);
            return report;
        }

        /// <summary>
        /// 静态入口的命名是「表名 Pascal + s / Get + 表名 Pascal」，两张表可能撞名。
        /// 撞名时生成器会自动加下划线兜底，但对业务是隐形的，所以导表期直接报错让策划改表名。
        /// </summary>
        static void ValidateDataHubNames(ScanReport report)
        {
            var reserved = new HashSet<string>(StringComparer.Ordinal)
            {
                "ConfigData", "TableNames", "IsReady", "Clear", "Init", "PreloadAsync",
            };
            var dictNames = new Dictionary<string, string>(StringComparer.Ordinal);
            var getterNames = new Dictionary<string, string>(StringComparer.Ordinal);

            for (int i = 0; i < report.Tables.Count; i++)
            {
                var table = report.Tables[i];
                string dict = ConfigCodeGenerator.DataHubDictionaryName(table.Table);
                string getter = ConfigCodeGenerator.DataHubGetterName(table.Table);

                if (reserved.Contains(dict))
                    report.Errors.Add($"表 \"{table.Table}\" 生成的访问器名 {dict} 与 ConfigData 内置成员重名，请改表名");
                else if (dictNames.TryGetValue(dict, out string other))
                    report.Errors.Add($"表 \"{table.Table}\" 与 \"{other}\" 生成的访问器重名（{dict}），请改表名");
                else
                    dictNames.Add(dict, table.Table);

                if (getterNames.TryGetValue(getter, out string otherGetter))
                    report.Errors.Add($"表 \"{table.Table}\" 与 \"{otherGetter}\" 生成的方法重名（{getter}），请改表名");
                else
                    getterNames.Add(getter, table.Table);
            }
        }

        static bool WriteTextIfChanged(string assetPath, string content)
        {
            string path = TablePaths.ToAbsolute(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path) && File.ReadAllText(path) == content) return false;

            File.WriteAllText(path, content, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return true;
        }

        static bool WriteBytesIfChanged(string assetPath, byte[] bytes)
        {
            string path = TablePaths.ToAbsolute(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            if (File.Exists(path))
            {
                byte[] old = File.ReadAllBytes(path);
                if (SameBytes(old, bytes)) return false;
            }

            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return true;
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        static void LogErrors(string stage, List<string> errors)
        {
            Debug.LogError($"[Config] {stage} 失败，共 {errors.Count} 个问题：");
            for (int i = 0; i < errors.Count; i++) Debug.LogError("  " + errors[i]);
        }
    }
}
