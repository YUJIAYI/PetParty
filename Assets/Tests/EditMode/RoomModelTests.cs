using System;
using System.Collections.Generic;
using NUnit.Framework;
using PetParty.Placement;

namespace PetParty.Tests
{ 
    [TestFixture]
    public class RoomModelTests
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
        public void Add_100Records_CountIs100()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            var ids = new HashSet<int>();
            for (int i = 0; i < 100; i++)
            {
                var id = roomModel.AllocateId();
                roomModel.Add(Rec(id));
                Assert.IsTrue(ids.Add(id), "AllocateId 返回的 id 必须互不相同");
            }
            Assert.AreEqual(100, roomModel.Count, "加了100次后Count等于100");
        }

        [Test]
        public void Add_DuplicateId_Throws()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            roomModel.Add(Rec(1));
            Assert.Throws<InvalidOperationException>(() => roomModel.Add(Rec(1)));
            Assert.AreEqual(1, roomModel.Count, "重复添加id还是1");
            Assert.AreEqual(1, roomModel.Version, "重复添加Version还是1");
        }

        [Test]
        public void SetPose_RaisesChangedAndBumpsVersion()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            FurnitureRecord recordA = Rec(1);
            roomModel.Add(recordA);
            roomModel.SetPose(1, new Pose2(1f, 2f, 2f, 20));
            Assert.AreEqual(2, roomModel.Version, "修改位姿后版本为2");

            FurnitureRecord recordB;
            roomModel.TryGet(1, out recordB);
            var isSame = recordB.Pose.Approximately(recordA.Pose);
            Assert.IsFalse(isSame, "修改位姿后应该不相等");
        }

        [Test]
        public void Remove_ThenTryGet_ReturnsFalse()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            FurnitureRecord recordA = Rec(1);
            roomModel.Add(recordA);
            var result = roomModel.Remove(1);
            Assert.IsTrue(result, "第一次删除应该删除成功");
            FurnitureRecord recordB;
            var isHave = roomModel.TryGet(1, out recordB);
            Assert.IsFalse(isHave, "已经被删了应该是获取失败");
            Assert.AreEqual(0, roomModel.Count, "删除了数量应该是0了");
            var removed = roomModel.Remove(1);
            Assert.IsFalse(removed, "再次删除应该是失败");
        }

        [Test]
        public void Changed_FiresOnce_ForEachOperation()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            
            var log = new List<RoomChange>();
            roomModel.Changed += e=> log.Add(e);
            FurnitureRecord recordA = Rec(1);
            roomModel.Add(recordA);
            
            roomModel.SetPose(1, new Pose2(1f, 2f, 2f, 20));

            roomModel.Remove(1);
            
            Assert.AreEqual(RoomChangeKind.Added, log[0].Kind, "第一条是新增消息");
            Assert.AreEqual(RoomChangeKind.PoseChanged, log[1].Kind, "第二条是修改消息");
            Assert.AreEqual(RoomChangeKind.Removed, log[2].Kind, "第三条是删除消息");
            
            Assert.AreEqual(3, log.Count, "应该各自触发了一次");
            Assert.AreEqual(1, log[0].InstanceId, "第1个事件的id是1");
            Assert.AreEqual(1, log[1].InstanceId, "第2个事件的id是1");
            Assert.AreEqual(1, log[2].InstanceId, "第3个事件的id是1");
            
            
        }

        [Test]
        public void SetPose_InvalidPose_Rejected()
        {
            FakeDefSource fakeDefSource = new FakeDefSource(1,2,3);
            RoomModel roomModel = new RoomModel(fakeDefSource);
            
            roomModel.Add(Rec(1));
            roomModel.TryGet(1, out FurnitureRecord furnitureRecord);
            bool result = roomModel.SetPose(1, new Pose2(float.NaN, 0f, 0f, 0));
            Assert.IsFalse(result, "传入错误参数返回失败");

            roomModel.TryGet(1, out FurnitureRecord furnitureRecord2);
            Assert.IsTrue(furnitureRecord.Pose.Approximately(furnitureRecord2.Pose));
            Assert.AreEqual(1, roomModel.Version, "非法位姿不该涨版本");

        }
        
    }
}