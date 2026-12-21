using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using PetParty.Config;
using PetParty.Config.Generated;
using PetParty.EditorTools;

namespace PetParty.Tests
{
    /// <summary>
    /// 表管线测试。G2（文本/二进制逐字段一致）是红线：
    /// 只验证生成器输出"看起来对"不够，必须用同一份 CSV 走两条真实读取路径再比较。
    /// </summary>
    [TestFixture]
    public class ConfigPipelineTests
    {
        const string FurnitureCsv =
            "id:int,name:string,sizeX:float,canRotate:bool,kind:enum\n" +
            "1,chair,1.5,true,Seat\n" +
            "2,table,2.0,false,Table\n";

        static ConfigCsvTable ParseOrFail(string csv, out List<string> errors)
        {
            errors = new List<string>();
            return ConfigCsvParser.Parse("furniture", csv, "test.csv", errors);
        }

        [TearDown]
        public void TearDown()
        {
            // ConfigData 是进程级静态入口，测试之间必须清掉，否则后一个用例会看到前一个的数据。
            ConfigData.Clear();
        }

        [Test]
        public void HeaderSchema_SupportsArbitraryColumnsAndOrder()
        {
            const string csv =
                "kind:enum,id:int,name:string,sizeX:float,canRotate:bool\n" +
                "Seat,1,chair,1.5,true\n" +
                "Table,2,table,2.0,false\n";

            var table = ConfigCsvParser.Parse("furniture", csv, "test.csv", new List<string>());

            Assert.AreEqual(5, table.Columns.Length);
            Assert.AreEqual(1, table.IdIndex);
            Assert.AreEqual(2, table.Rows.Count);
            Assert.AreEqual(1, table.Rows[0].Id);
            Assert.AreEqual((float)1.5, (float)table.Rows[0].Values[3]);
            CollectionAssert.AreEqual(new[] { "Seat", "Table" }, table.Columns[0].EnumMembers);
        }

        [Test]
        public void HeaderSchema_UnknownType_PointsAtColumn()
        {
            const string csv = "id:int,sizeX:flaot\n1,1.0\n";
            var errors = new List<string>();

            ConfigCsvParser.Parse("furniture", csv, "test.csv", errors);

            Assert.IsTrue(errors.Exists(e => e.Contains("sizeX") && e.Contains("flaot")), string.Join("\n", errors));
        }

        [Test]
        public void HeaderSchema_RequiresIntId()
        {
            var errors = new List<string>();
            ConfigCsvParser.Parse("furniture", "id:string,name:string\na,chair\n", "test.csv", errors);
            Assert.IsTrue(errors.Exists(e => e.Contains("id 列必须是 int")), string.Join("\n", errors));

            errors.Clear();
            ConfigCsvParser.Parse("furniture", "name:string\nchair\n", "test.csv", errors);
            Assert.IsTrue(errors.Exists(e => e.Contains("缺少 id 列")), string.Join("\n", errors));
        }

        [Test]
        public void HeaderSchema_DuplicateId_IsRejected()
        {
            var errors = new List<string>();
            ConfigCsvParser.Parse("furniture", "id:int,name:string\n1,a\n1,b\n", "test.csv", errors);
            Assert.IsTrue(errors.Exists(e => e.Contains("重复")), string.Join("\n", errors));
        }

        [Test]
        public void HeaderSchema_CommentAndBlankLines_AreSkipped()
        {
            var table = ParseOrFail("id:int,name:string\n# comment\n\n1,chair\n", out var errors);
            Assert.IsEmpty(errors);
            Assert.AreEqual(1, table.Rows.Count);
        }

        [Test]
        public void CodeGenerator_IsDeterministic_AndContainsTypedMembers()
        {
            var first = ParseOrFail(FurnitureCsv, out var errors);
            Assert.IsEmpty(errors);
            var second = ParseOrFail(FurnitureCsv, out errors);
            Assert.IsEmpty(errors);

            string a = ConfigCodeGenerator.GenerateRow(first);
            string b = ConfigCodeGenerator.GenerateRow(second);

            Assert.AreEqual(a, b, "同一份输入生成两次必须字节一致");
            StringAssert.Contains("public sealed class FurnitureRow", a);
            StringAssert.Contains("public int Id { get; private set; }", a);
            StringAssert.Contains("public FurnitureKind Kind { get; private set; }", a);
            StringAssert.Contains($"0x{first.SchemaHash:X16}UL", a);
            StringAssert.Contains("public void Read(BinaryReader reader)", a);
        }

        [Test]
        public void CodeGenerator_SanitizesOddColumnNames()
        {
            var table = ParseOrFail("id:int,size-x:float,2d:bool\n1,1.0,true\n", out var errors);
            Assert.IsEmpty(errors);

            string code = ConfigCodeGenerator.GenerateRow(table);

            StringAssert.Contains("public float SizeX", code);
            StringAssert.Contains("public bool _2d", code);
        }

        [Test]
        public void CodeGenerator_NormalizesIdCase_AndReservedMemberNames()
        {
            var table = ParseOrFail("ID:int,TableName:string,Parse:string\n1,a,b\n", out var errors);
            Assert.IsEmpty(errors);

            string code = ConfigCodeGenerator.GenerateRow(table);

            StringAssert.Contains("public int Id { get; private set; }", code);
            StringAssert.Contains("public string TableName_", code);
            StringAssert.Contains("public string Parse_", code);
        }

        [Test]
        public void CodeGenerator_GeneratesStaticDataHub()
        {
            var table = ParseOrFail(FurnitureCsv, out var errors);
            Assert.IsEmpty(errors);

            string hub = ConfigCodeGenerator.GenerateDataHub(new[] { table });

            StringAssert.Contains("public static partial class ConfigData", hub);
            StringAssert.Contains("public static IReadOnlyDictionary<int, FurnitureRow> Furnitures", hub);
            StringAssert.Contains("public static FurnitureRow GetFurniture(int id", hub);
            StringAssert.Contains("public static void PreloadAsync(ConfigService config", hub);
            StringAssert.Contains("\"furniture\",", hub);
            Assert.AreEqual(hub, ConfigCodeGenerator.GenerateDataHub(new[] { table }), "同一输入生成两次必须字节一致");
        }

        [Test]
        public void DataHub_LoadsRealTable_AndFindsById()
        {
            byte[] csv = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.CsvPath("furniture")));
            var service = new ConfigService(new DelegateConfigSource(_ => csv));

            Assert.IsTrue(ConfigData.Init(service), "Init 应加载全部表");
            Assert.IsTrue(ConfigData.IsReady);
            Assert.AreEqual(5, ConfigData.Furnitures.Count);
            Assert.AreEqual("wardrobe", ConfigData.GetFurniture(1001).Name);
            Assert.AreEqual(FurnitureKind.Sanitary, ConfigData.GetFurniture(1004).Kind);

            Assert.IsNull(ConfigData.GetFurniture(9999), "不存在的 id 默认返回 null");
            var e = Assert.Throws<ConfigDataException>(() => ConfigData.GetFurniture(9999, needException: true));
            StringAssert.Contains("furniture", e.Message);
        }

        [Test]
        public void DataHub_PreloadAsync_LoadsAllTables()
        {
            byte[] csv = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.CsvPath("furniture")));
            var service = new ConfigService(new DelegateConfigSource(_ => csv));

            bool? result = null;
            ConfigData.PreloadAsync(service, ok => result = ok);

            Assert.AreEqual(true, result, "DelegateConfigSource 是同步的，回调应立即拿到 true");
            Assert.IsTrue(ConfigData.IsReady);
            Assert.IsNotNull(ConfigData.GetFurniture(1001));
        }

        [Test]
        public void DataHub_MissingTable_ReportsNotReady()
        {
            var service = new ConfigService(new DelegateConfigSource(_ => null));

            Assert.IsFalse(ConfigData.Init(service));
            Assert.IsFalse(ConfigData.IsReady);
            Assert.IsNull(ConfigData.GetFurniture(1));
        }

        [Test]
        public void GeneratedDataHub_IsInSyncWithCsv()
        {
            string csvPath = TablePaths.ToAbsolute(TablePaths.CsvPath("furniture"));
            var table = ConfigCsvParser.Parse("furniture", File.ReadAllText(csvPath), TablePaths.CsvPath("furniture"), new List<string>());
            string expected = ConfigCodeGenerator.GenerateDataHub(new[] { table });

            string path = TablePaths.ToAbsolute(TablePaths.GeneratedDataPath);
            Assert.IsTrue(File.Exists(path), "缺少 ConfigData.cs，请执行 PetParty/Config/Rebuild All");
            Assert.AreEqual(expected.Replace("\r\n", "\n"), File.ReadAllText(path).Replace("\r\n", "\n"),
                "生成物过期，请执行 PetParty/Config/Rebuild All");
        }

        [Test]
        public void BinaryHeader_HashMatchesGeneratedRow()
        {
            byte[] bin = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.BinaryAssetPath("furniture")));
            Assert.GreaterOrEqual(bin.Length, 16, "二进制表头至少 16 字节");
            Assert.AreEqual((byte)'R', bin[0]);
            Assert.AreEqual((byte)'K', bin[1]);
            Assert.AreEqual((byte)'C', bin[2]);
            Assert.AreEqual((byte)'1', bin[3]);

            ulong hash = BitConverter.ToUInt64(bin, 4);
            Assert.AreEqual(FurnitureRow.SchemaHash, hash, "生成代码与二进制必须同源；改表后执行 Rebuild All");
        }

        /// <summary>G2：同一份数据，CSV 路径和二进制路径逐字段相等。</summary>
        [Test]
        public void G2_TextAndBinary_AreFieldEqual()
        {
            byte[] csv = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.CsvPath("furniture")));
            byte[] bin = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.BinaryAssetPath("furniture")));

            var textService = new ConfigService(new DelegateConfigSource(_ => csv));
            var textRows = textService.Load<FurnitureRow>("furniture");

            var binaryService = new ConfigService(new DelegateConfigSource(_ => bin, isBinary: true));
            var binaryRows = binaryService.Load<FurnitureRow>("furniture");

            Assert.AreEqual(textRows.Count, binaryRows.Count);
            foreach (var pair in textRows)
            {
                Assert.IsTrue(binaryRows.TryGetValue(pair.Key, out FurnitureRow b), $"二进制缺少 id={pair.Key}");
                var a = pair.Value;
                Assert.AreEqual(a.Name, b.Name);
                Assert.AreEqual(a.SizeX, b.SizeX);
                Assert.AreEqual(a.SizeZ, b.SizeZ);
                Assert.AreEqual(a.ScaleMin, b.ScaleMin);
                Assert.AreEqual(a.ScaleMax, b.ScaleMax);
                Assert.AreEqual(a.Placement, b.Placement);
                Assert.AreEqual(a.CanRotate, b.CanRotate);
                Assert.AreEqual(a.Kind, b.Kind);
            }
        }

        [Test]
        public void ForceBinary_UsesBinarySource_WhenEnabled()
        {
            byte[] csv = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.CsvPath("furniture")));
            byte[] bin = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.BinaryAssetPath("furniture")));

            var source = new DelegateConfigSource(_ => csv, isBinary: false, readBinary: _ => bin);
            var service = new ConfigService(source) { ForceBinary = true };

            var rows = service.Load<FurnitureRow>("furniture");

            Assert.AreEqual("binary", service.Mode);
            Assert.Greater(rows.Count, 0);
        }

        [Test]
        public void BinaryHashMismatch_ThrowsInsteadOfReadingGarbage()
        {
            byte[] bin = File.ReadAllBytes(TablePaths.ToAbsolute(TablePaths.BinaryAssetPath("furniture")));
            bin[4] ^= 0xFF;

            var service = new ConfigService(new DelegateConfigSource(_ => bin, isBinary: true));

            var e = Assert.Throws<ConfigDataException>(() => service.Load<FurnitureRow>("furniture"));
            StringAssert.Contains("schema 不匹配", e.Message);
        }

        [Test]
        public void TextMode_LoadsGeneratedRow_FromSchemaHeader()
        {
            string csv = "id:int,name:string,sizeX:float,sizeZ:float,scaleMin:float,scaleMax:float,placement:string,canRotate:bool,kind:enum\n" +
                         "7,desk,1.2,0.8,0.5,1.5,floor,true,Storage\n";
            var service = new ConfigService(new DelegateConfigSource(_ => Encoding.UTF8.GetBytes(csv)));

            var rows = service.Load<FurnitureRow>("furniture");

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual("desk", rows[7].Name);
            Assert.AreEqual(FurnitureKind.Storage, rows[7].Kind);
            Assert.IsTrue(rows[7].CanRotate);
        }
    }
}
