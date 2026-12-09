using System;
using PetParty.Config;

namespace PetParty.EditorTools
{
    /// <summary>
    /// 纯函数版「CSV → RKC1 二进制」，不依赖 UnityEditor。
    ///
    /// 单独抽出来的原因：
    ///   1) 导表器、离线生成工具、测试共用同一份写字节逻辑，不会出现两套格式；
    ///   2) 没有 Unity 授权/编辑器时也能在 CI 里复现二进制；
    ///   3) 生成代码里的 Read/Write 与这里的字段顺序一一对应，G2 测试可以逐字段比对。
    /// </summary>
    public static class ConfigBinaryBuilder
    {
        public static byte[] Build(ConfigCsvTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));

            return ConfigBinary.Write(table.SchemaHash, table.Rows.Count, (writer, rowIndex) =>
            {
                var row = table.Rows[rowIndex];
                for (int c = 0; c < table.Columns.Length; c++)
                {
                    var column = table.Columns[c];
                    object value = row.Values[c];

                    switch (column.Type)
                    {
                        case ConfigColumnType.Int:
                            writer.Write((int)value);
                            break;
                        case ConfigColumnType.Long:
                            writer.Write((long)value);
                            break;
                        case ConfigColumnType.Float:
                            writer.Write((float)value);
                            break;
                        case ConfigColumnType.Bool:
                            writer.Write((bool)value);
                            break;
                        case ConfigColumnType.String:
                            writer.Write((string)value ?? string.Empty);
                            break;
                        case ConfigColumnType.Enum:
                            writer.Write((int)value); // 成员下标，与生成代码的 (int)enum 一致
                            break;
                    }
                }
            });
        }
    }
}
