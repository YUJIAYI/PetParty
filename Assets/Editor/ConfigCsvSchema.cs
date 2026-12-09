using System;
using System.Collections.Generic;
using System.Globalization;
using PetParty.Config;

namespace PetParty.EditorTools
{
    /// <summary>导表器认识的列类型。顺序/数值只在本工具内部使用，不进二进制。</summary>
    public enum ConfigColumnType
    {
        Int,
        Long,
        Float,
        Bool,
        String,
        Enum,
    }

    /// <summary>一列：CSV 表头名 + 类型 + 生成后的 C# 属性名 / enum 成员。</summary>
    public sealed class ConfigCsvColumn
    {
        public string Name;
        public string TypeText;
        public ConfigColumnType Type;
        public int Index;
        public string PropertyName;
        public string EnumTypeName;
        public readonly List<string> EnumMembers = new List<string>();

        public bool IsEnum => Type == ConfigColumnType.Enum;
    }

    /// <summary>一行已解析数据。enum 存成员下标（与二进制/生成代码一致）。</summary>
    public sealed class ConfigCsvRow
    {
        public int Id;
        public object[] Values;
    }

    /// <summary>
    /// 解析后的 CSV 表：schema + 行 + schema hash。
    /// 生成器、导表器、校验器共用这个对象，避免三处各写一套表头解析。
    /// </summary>
    public sealed class ConfigCsvTable
    {
        public string Table;
        public string SourcePath;
        public ulong SchemaHash;
        public ConfigCsvColumn[] Columns;
        public int IdIndex;
        public readonly List<ConfigCsvRow> Rows = new List<ConfigCsvRow>();

        public string RowClassName => ConfigNames.ToPascal(Table) + "Row";
    }

    /// <summary>
    /// 表头即 schema：`id:int,name:string,sizeX:float`。
    ///
    /// 为什么不另开 schema 文件：
    ///   - 一张表一个文件，改表的人只看一个地方；
    ///   - 列顺序/列数天然由表头决定，不存在 schema 与 CSV 两份事实来源漂移；
    ///   - 代价是表头变长，但换来新增表零手写代码。
    /// </summary>
    public static class ConfigCsvParser
    {
        public const string TypeId = "id:int";

        public static ConfigCsvTable Parse(string table, string text, string sourcePath, List<string> errors)
        {
            if (errors == null) throw new ArgumentNullException(nameof(errors));
            var result = new ConfigCsvTable { Table = table, SourcePath = sourcePath };

            var csvRows = Csv.Parse(text);
            if (csvRows.Count == 0)
            {
                errors.Add($"{sourcePath} 是空文件（连表头都没有）");
                return result;
            }

            string[] header = csvRows[0];
            var columns = new List<ConfigCsvColumn>(header.Length);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < header.Length; i++)
            {
                string cell = (header[i] ?? string.Empty).Trim().TrimStart('\uFEFF');
                if (cell.Length == 0)
                {
                    errors.Add($"表头第 {i + 1} 列为空（多余逗号？）");
                    continue;
                }

                int colon = cell.LastIndexOf(':');
                if (colon <= 0 || colon == cell.Length - 1)
                {
                    errors.Add($"表头第 {i + 1} 列 \"{cell}\" 缺少类型，正确写法：字段名:类型（如 {TypeId}）");
                    continue;
                }

                string name = cell.Substring(0, colon).Trim();
                string typeText = cell.Substring(colon + 1).Trim().ToLowerInvariant();
                if (name.Length == 0)
                {
                    errors.Add($"表头第 {i + 1} 列字段名为空");
                    continue;
                }
                if (name.IndexOf(':') >= 0)
                {
                    errors.Add($"表头字段 \"{name}\" 不能包含冒号（冒号用于分隔类型）");
                    continue;
                }
                if (!names.Add(name))
                {
                    errors.Add($"表头字段 \"{name}\" 重复");
                    continue;
                }

                if (!TryParseType(typeText, out ConfigColumnType type))
                {
                    errors.Add($"列 \"{name}\" 的类型 \"{typeText}\" 不支持；可用：int/long/float/bool/string/enum");
                    continue;
                }

                columns.Add(new ConfigCsvColumn
                {
                    Name = name,
                    TypeText = typeText,
                    Type = type,
                    Index = i,
                });
            }

            result.Columns = columns.ToArray();
            result.IdIndex = -1;
            for (int i = 0; i < result.Columns.Length; i++)
            {
                if (result.Columns[i].Name.Equals("id", StringComparison.OrdinalIgnoreCase))
                {
                    result.IdIndex = i;
                    break;
                }
            }

            if (result.IdIndex < 0)
                errors.Add("缺少 id 列：必须是 id:int（IConfigRow/字典主键都依赖它）");
            else if (result.Columns[result.IdIndex].Type != ConfigColumnType.Int)
                errors.Add($"id 列必须是 int，当前是 {result.Columns[result.IdIndex].TypeText}");

            // 1) 收集 enum 成员（按首次出现顺序，保证生成结果稳定）
            for (int c = 0; c < result.Columns.Length; c++)
            {
                var column = result.Columns[c];
                if (!column.IsEnum) continue;

                for (int r = 1; r < csvRows.Count; r++)
                {
                    if (!IsDataRow(csvRows[r])) continue;
                    string raw = CellAt(csvRows[r], column.Index);
                    if (string.IsNullOrEmpty(raw)) continue; // 行级错误由下面统一报

                    if (!column.EnumMembers.Contains(raw)) column.EnumMembers.Add(raw);
                }

                for (int m = 0; m < column.EnumMembers.Count; m++)
                {
                    string member = column.EnumMembers[m];
                    if (!ConfigNames.IsValidEnumMember(member))
                        errors.Add($"列 \"{column.Name}\" 的 enum 值 \"{member}\" 不是合法的 C# 枚举成员名（字母/数字/下划线，不能以数字开头、不能是关键字）");
                }

                var enumNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int m = 0; m < column.EnumMembers.Count; m++)
                {
                    if (!enumNames.Add(column.EnumMembers[m]))
                        errors.Add($"列 \"{column.Name}\" 的 enum 值 \"{column.EnumMembers[m]}\" 大小写重复，Enum.Parse(ignoreCase) 会歧义");
                }
            }

            // 2) 解析数据行
            if (result.Columns.Length > 0)
            {
                var seenIds = new HashSet<int>();
                for (int r = 1; r < csvRows.Count; r++)
                {
                    string[] cells = csvRows[r];
                    if (!IsDataRow(cells)) continue;

                    int line = r + 1;
                    if (cells.Length > header.Length)
                    {
                        errors.Add($"{sourcePath}:{line} 有 {cells.Length} 列，超过表头 {header.Length} 列");
                        continue;
                    }

                    var values = new object[result.Columns.Length];
                    bool rowOk = true;

                    for (int c = 0; c < result.Columns.Length; c++)
                    {
                        var column = result.Columns[c];
                        string raw = CellAt(cells, column.Index);

                        if (!TryParseValue(column, raw, out object value, out string error))
                        {
                            errors.Add($"{sourcePath}:{line} 列 \"{column.Name}\"：{error}");
                            rowOk = false;
                            continue;
                        }

                        values[c] = value;
                    }

                    if (!rowOk) continue;

                    // 把只判 IdIndex < 0 改成同时判类型
                    if (result.IdIndex < 0 || result.Columns[result.IdIndex].Type != ConfigColumnType.Int)
                    {
                        // 表头阶段已报过「缺 id / id 不是 int」，这里跳过行解析即可
                        continue;
                    }

                    int id = (int)values[result.IdIndex];
                    if (!seenIds.Add(id))
                    {
                        errors.Add($"{sourcePath}:{line} 主键 id={id} 重复");
                        continue;
                    }

                    result.Rows.Add(new ConfigCsvRow { Id = id, Values = values });
                }
            }

            // 3) schema hash：表名 + 列名/类型 + enum 成员。数据变化（非 enum）不影响 hash。
            result.SchemaHash = ComputeHash(result);
            return result;
        }

        static bool TryParseType(string text, out ConfigColumnType type)
        {
            switch (text)
            {
                case "int": type = ConfigColumnType.Int; return true;
                case "long": type = ConfigColumnType.Long; return true;
                case "float": type = ConfigColumnType.Float; return true;
                case "bool": type = ConfigColumnType.Bool; return true;
                case "string": type = ConfigColumnType.String; return true;
                case "enum": type = ConfigColumnType.Enum; return true;
                default: type = ConfigColumnType.String; return false;
            }
        }

        static bool TryParseValue(ConfigCsvColumn column, string raw, out object value, out string error)
        {
            error = null;
            raw = raw ?? string.Empty;

            switch (column.Type)
            {
                case ConfigColumnType.Int:
                    if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
                    {
                        value = i;
                        return true;
                    }
                    value = 0;
                    error = $"\"{raw}\" 不是合法的 int";
                    return false;

                case ConfigColumnType.Long:
                    if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                    {
                        value = l;
                        return true;
                    }
                    value = 0L;
                    error = $"\"{raw}\" 不是合法的 long";
                    return false;

                case ConfigColumnType.Float:
                    if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                    {
                        value = f;
                        return true;
                    }
                    value = 0f;
                    error = $"\"{raw}\" 不是合法的 float";
                    return false;

                case ConfigColumnType.Bool:
                    if (raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase))
                    {
                        value = true;
                        return true;
                    }
                    if (raw == "0" || raw.Equals("false", StringComparison.OrdinalIgnoreCase))
                    {
                        value = false;
                        return true;
                    }
                    value = false;
                    error = $"\"{raw}\" 不是合法的 bool（true/false/1/0）";
                    return false;

                case ConfigColumnType.String:
                    value = raw;
                    return true;

                case ConfigColumnType.Enum:
                    if (string.IsNullOrEmpty(raw))
                    {
                        value = 0;
                        error = "enum 值不能为空";
                        return false;
                    }

                    int index = column.EnumMembers.IndexOf(raw);
                    if (index < 0)
                    {
                        value = 0;
                        error = $"\"{raw}\" 不是 enum 成员（已知：{string.Join("/", column.EnumMembers)}）";
                        return false;
                    }
                    value = index;
                    return true;

                default:
                    value = null;
                    error = $"未知类型 {column.Type}";
                    return false;
            }
        }

        static string CellAt(string[] cells, int index)
        {
            if (index < 0 || index >= cells.Length) return string.Empty;
            return (cells[index] ?? string.Empty).Trim();
        }

        static bool IsDataRow(string[] cells)
        {
            bool any = false;
            for (int i = 0; i < cells.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(cells[i])) continue;
                any = true;
                break;
            }

            if (!any) return false;
            return !(cells.Length > 0 && (cells[0] ?? string.Empty).TrimStart().StartsWith("#", StringComparison.Ordinal));
        }

        static ulong ComputeHash(ConfigCsvTable table)
        {
            ulong hash = 14695981039346656037UL;
            Add(ref hash, table.Table);
            for (int c = 0; c < table.Columns.Length; c++)
            {
                var column = table.Columns[c];
                Add(ref hash, column.Name);
                Add(ref hash, column.TypeText);
                if (!column.IsEnum) continue;
                for (int m = 0; m < column.EnumMembers.Count; m++) Add(ref hash, column.EnumMembers[m]);
            }
            return hash;
        }

        static void Add(ref ulong hash, string value)
        {
            if (value == null) value = string.Empty;
            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= 1099511628211UL;
            }
            hash ^= 0xFF; // 分隔符，避免 ("ab","c") 与 ("a","bc") 撞 hash
            hash *= 1099511628211UL;
        }
    }

    /// <summary>生成代码用的命名规则：把任意表头/列名转成稳定的 C# 标识符。</summary>
    public static class ConfigNames
    {
        static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
            "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
            "void", "volatile", "while",
        };

        public static string ToPascal(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Column";

            var sb = new System.Text.StringBuilder(raw.Length + 4);
            bool upperNext = true;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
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

            string result = sb.ToString();
            if (Keywords.Contains(result)) result += "_";
            return result;
        }

        public static bool IsValidEnumMember(string value)
        {
            if (string.IsNullOrEmpty(value) || Keywords.Contains(value)) return false;

            char first = value[0];
            if (!((first >= 'a' && first <= 'z') || (first >= 'A' && first <= 'Z') || first == '_')) return false;

            for (int i = 1; i < value.Length; i++)
            {
                char c = value[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }

            return true;
        }
    }
}
