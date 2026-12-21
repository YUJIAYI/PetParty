using System.Collections.Generic;
using NUnit.Framework;
using PetParty.Placement;

namespace PetParty.Tests
{
    [TestFixture]
    public class SpatialGridTests
    {
        // 测试用 Def 源：只认 3 个 id，够跑全部用例
        sealed class FakeDefSource : IFurnitureDefSource
        {
            readonly Dictionary<int, FurnitureDef> _defs = new Dictionary<int, FurnitureDef>(32);

            public FakeDefSource(params int[] ids)
            {
                foreach (var id in ids) _defs[id] = NewDef(id);
            }
            static FurnitureDef NewDef(int id) =>
                new FurnitureDef(id, "def-" + id, 1f, 1f, 0.5f, 2f, FurniturePlacement.Floor, true, "Decor");
            public bool TryGet(int defId, out FurnitureDef def) => _defs.TryGetValue(defId, out def);
            public IReadOnlyCollection<FurnitureDef> All => _defs.Values;
        }

        static FurnitureRecord Rec(int id, int defId = 1, float x = 0f, float z = 0f, float rot = 0f, int scale = 0)
            => new FurnitureRecord(id, defId, 0, new Pose2(x, z, rot, scale));
        [Test]
        public void CellKey_DistinctForDifferentCells()
        {
            long key0 = SpatialGrid.CellKey(1, 0);
            long key1 = SpatialGrid.CellKey(-1, 0);
            Assert.IsFalse(key0 == key1, "坐标含-，key不一致");
            
            long key2 = SpatialGrid.CellKey(1, 0);
            long key3 = SpatialGrid.CellKey(0, 1);
            Assert.IsFalse(key2 == key3, "xy坐标不一样，key不一致");
            
            long key4 = SpatialGrid.CellKey(1, 0);
            long key5 = SpatialGrid.CellKey(1, 1);
            Assert.IsFalse(key4 == key5, "y坐标不一样，key不一致");
            
            long key6 = SpatialGrid.CellKey(0, 0);
            long key7 = SpatialGrid.CellKey(0, 1);
            Assert.IsFalse(key6 == key7, "z坐标不一样，key不一致");
        }
        
        [Test]
        public void Insert_ThenQuery_FindsItem()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            FurnitureRecord recordA = Rec(1);
            roomModel.Add(recordA);
            List<int> results = new List<int>();
            
            SpatialGrid spatialGrid = new SpatialGrid(4f);
            FurnitureDef def;
            fakeDefSource.TryGet(1, out def);
            float scale = PlacementMath.ScaleFactor(recordA.Pose.ScaleIndex, def.ScaleMin, def.ScaleMax);
            Obb2 obb = Obb2.FromFurniture(def, recordA.Pose, scale);
            spatialGrid.Insert(1, obb);
            spatialGrid.QueryCandidates(obb ,results);
            bool result = false;
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i] == 1)
                {
                    result = true;
                }
            }
            Assert.IsTrue(result, "格子里存在id为1的数据");
        }
        
    }
}