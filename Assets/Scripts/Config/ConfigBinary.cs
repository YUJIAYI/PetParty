using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PetParty.Config
{
    /// <summary>
    /// 二进制表格式 v1（RKC1）。
    ///
    ///   magic     4 bytes  "RKC1"
    ///   hash      uint64   schema hash（表名 + 列名/类型 + enum 成员）
    ///   rowCount  int32
    ///   rows      按 schema 列顺序紧排，无字段名/分隔符
    ///
    /// 字段编码：
    ///   int → int32，long → int64，float → float32，bool → bool，
    ///   string → BinaryWriter.Write(string)（7-bit 长度 + UTF8），enum → int32（成员序号）。
    ///
    /// 为什么把 hash 放头部：表结构改了但 Row/二进制没重导时，Player 必须立刻报错，
    /// 而不是按旧顺序读出「字段错位但看起来正常」的脏数据。hash 由生成器/导表器算同一份，
    /// 运行时 ConfigService 用 new T() 的 SchemaHash 对比。
    /// </summary>
    public static class ConfigBinary
    {
        public const int HeaderSize = 16; // magic(4) + hash(8) + rowCount(4)

        static readonly byte[] Magic = { (byte)'R', (byte)'K', (byte)'C', (byte)'1' };

        /// <summary>
        /// 导表器用：写 header + 回调逐行写字段。
        /// 不依赖生成代码，所以「CSV → 二进制」可以在 Row 还没编译时完成（解决生成器 bootstrap）。
        /// </summary>
        public static byte[] Write(ulong schemaHash, int rowCount, Action<BinaryWriter, int> writeRow)
        {
            if (rowCount < 0) throw new ArgumentOutOfRangeException(nameof(rowCount));
            if (writeRow == null) throw new ArgumentNullException(nameof(writeRow));

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(Magic);
                writer.Write(schemaHash);
                writer.Write(rowCount);

                for (int i = 0; i < rowCount; i++) writeRow(writer, i);

                writer.Flush();
                return stream.ToArray();
            }
        }

        public static IReadOnlyDictionary<int, T> ReadTable<T>(byte[] bytes, string table)
            where T : class, IConfigRow, new()
        {
            if (bytes == null || bytes.Length < HeaderSize)
                throw new ConfigDataException($"[Config] 表 {table} 的二进制为空或长度不足 {HeaderSize} 字节");

            if (string.IsNullOrEmpty(table))
                throw new ArgumentException("表名为空", nameof(table));

            // 用 new T() 取元信息：不反射、不依赖注册表；同时验证生成代码与二进制同源。
            var probe = new T();
            if (!(probe is IConfigBinaryRow))
                throw new ConfigDataException($"[Config] 行类型 {typeof(T).Name} 未实现 IConfigBinaryRow，不能读二进制表 {table}");
            if (!(probe is IConfigTableInfo info))
                throw new ConfigDataException($"[Config] 行类型 {typeof(T).Name} 未实现 IConfigTableInfo（生成代码版本过旧？）");

            if (!string.Equals(info.TableName, table, StringComparison.OrdinalIgnoreCase))
                throw new ConfigDataException($"[Config] 行类型 {typeof(T).Name} 属于表 \"{info.TableName}\"，不是 \"{table}\"");

            try
            {
                using (var stream = new MemoryStream(bytes, writable: false))
                using (var reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    byte[] magic = reader.ReadBytes(Magic.Length);
                    for (int i = 0; i < Magic.Length; i++)
                    {
                        if (magic.Length != Magic.Length || magic[i] != Magic[i])
                            throw new ConfigDataException($"[Config] 表 {table} 不是 RKC1 二进制表（magic 不匹配）");
                    }

                    ulong binaryHash = reader.ReadUInt64();
                    if (binaryHash != info.SchemaHash)
                    {
                        throw new ConfigDataException(
                            $"[Config] 表 {table} 的 schema 不匹配：二进制 hash=0x{binaryHash:X16}，代码 hash=0x{info.SchemaHash:X16}。" +
                            "表结构改过后请执行 PetParty/Config/Rebuild All 并等待编译，再重新出包。");
                    }

                    int rowCount = reader.ReadInt32();
                    if (rowCount < 0 || rowCount > bytes.Length)
                        throw new ConfigDataException($"[Config] 表 {table} 行数 {rowCount} 非法");

                    var result = new Dictionary<int, T>(Math.Max(rowCount, 8));
                    for (int i = 0; i < rowCount; i++)
                    {
                        var row = new T();
                        ((IConfigBinaryRow)row).Read(reader);

                        if (result.ContainsKey(row.Id))
                            throw new ConfigDataException($"[Config] 表 {table} 主键 {row.Id} 重复（第 {i + 1} 行）");

                        result.Add(row.Id, row);
                    }

                    if (stream.Position != stream.Length)
                        throw new ConfigDataException(
                            $"[Config] 表 {table} 二进制尾部还有 {stream.Length - stream.Position} 字节未消费，文件损坏或版本不匹配");

                    return result;
                }
            }
            catch (ConfigDataException)
            {
                throw;
            }
            catch (Exception e)
            {
                throw new ConfigDataException($"[Config] 表 {table} 二进制解析失败：{e.Message}", e);
            }
        }
    }
}
