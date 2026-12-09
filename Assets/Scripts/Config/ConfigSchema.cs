using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace PetParty.Config
{
    /// <summary>
    /// 生成行接口：Player 读二进制时只需要 Read，导表/测试时用 Write 反向验证。
    /// 放在 Runtime 程序集，生成代码（独立程序集）引用它，避免框架反向依赖业务生成物。
    /// </summary>
    public interface IConfigBinaryRow
    {
        void Read(BinaryReader reader);
        void Write(BinaryWriter writer);
    }

    /// <summary>
    /// 生成行携带的表元信息。
    /// ConfigService 用 new T() 拿到 TableName/SchemaHash 做校验，因此既不反射、也不依赖注册表，
    /// 更不会出现「注册表没生成/没加载」导致运行时读不到表。
    /// </summary>
    public interface IConfigTableInfo
    {
        string TableName { get; }
        ulong SchemaHash { get; }
    }

    /// <summary>表数据/结构错误。带上表名、列名、行号，方便策划直接定位。</summary>
    public sealed class ConfigDataException : Exception
    {
        public ConfigDataException(string message) : base(message)
        {
        }

        public ConfigDataException(string message, Exception inner) : base(message, inner)
        {
        }
    }

    /// <summary>
    /// 生成代码共用的单元格解析器。
    /// 所有数字走 InvariantCulture：避免玩家系统区域设置把小数点当逗号（1,5 → 1）。
    /// </summary>
    public static class ConfigParse
    {
        public static string Cell(string[] cells, IReadOnlyDictionary<string, int> header, string column)
        {
            if (header == null || !header.TryGetValue(column, out int index))
                throw new ConfigDataException($"表头缺少列 \"{column}\"");

            if (index < 0 || index >= cells.Length) return string.Empty;
            return cells[index] ?? string.Empty;
        }

        public static string String(string raw) => (raw ?? string.Empty).Trim();

        public static int Int(string raw, string column)
        {
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) return value;
            throw new ConfigDataException($"列 \"{column}\" 的值 \"{raw}\" 不是合法的 int");
        }

        public static long Long(string raw, string column)
        {
            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value)) return value;
            throw new ConfigDataException($"列 \"{column}\" 的值 \"{raw}\" 不是合法的 long");
        }

        public static float Float(string raw, string column)
        {
            if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) return value;
            throw new ConfigDataException($"列 \"{column}\" 的值 \"{raw}\" 不是合法的 float");
        }

        public static bool Bool(string raw, string column)
        {
            raw = raw == null ? string.Empty : raw.Trim();
            if (raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (raw == "0" || raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            throw new ConfigDataException($"列 \"{column}\" 的值 \"{raw}\" 不是合法的 bool（true/false/1/0）");
        }

        public static T Enum<T>(string raw, string column) where T : struct
        {
            if (string.IsNullOrEmpty(raw))
                throw new ConfigDataException($"列 \"{column}\" 的 enum 值为空");

            try
            {
                return (T)System.Enum.Parse(typeof(T), raw.Trim(), ignoreCase: true);
            }
            catch (Exception e)
            {
                throw new ConfigDataException($"列 \"{column}\" 的值 \"{raw}\" 不是枚举 {typeof(T).Name} 的成员", e);
            }
        }
    }

    /// <summary>
    /// 生成的注册表条目：表名 → 行类型 / schema hash / 二进制文件名。
    /// 运行时加载不依赖它（ConfigService 通过泛型 T 拿元信息），它用于工具、诊断和「列出所有表」。
    /// </summary>
    public sealed class ConfigTableMeta
    {
        public string Table { get; }
        public Type RowType { get; }
        public ulong SchemaHash { get; }
        public string FileName { get; }

        public ConfigTableMeta(string table, Type rowType, ulong schemaHash, string fileName)
        {
            Table = table ?? string.Empty;
            RowType = rowType;
            SchemaHash = schemaHash;
            FileName = fileName ?? string.Empty;
        }
    }
}
