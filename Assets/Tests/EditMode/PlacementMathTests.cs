using NUnit.Framework;
using PetParty.Placement;
using UnityEngine;

namespace PetParty.Tests
{
    [TestFixture]
    public class PlacementMathTests
    {
        [Test]
        public void SnapToCell_PositivePoint_LandsOnCellCenter()
        {
            Vector2 pos = PlacementMath.SnapToCell(new Vector2(0.23f, 0.61f), 0.5f);
            Assert.AreEqual(0.25f, pos.x, "0.23f处理完后的数据等于0.25f");
            Assert.AreEqual(0.75f, pos.y, "0.61f处理完后的数据等于0.75f");
        }

        [Test]
        public void SnapToCell_NegativePoint_LandsOnCellCenter()
        {
            Vector2 pos = PlacementMath.SnapToCell(new Vector2(-0.23f, -0.61f), 0.5f);
            Assert.AreEqual(-0.25f, pos.x, "-0.23f处理完后的数据等于-0.25f");
            Assert.AreEqual(-0.75f, pos.y, "-0.61f处理完后的数据等于-0.75f");
        }
        
        [Test]
        public void SnapToCell_OnCellLine_StaysConsistent()
        {
            Vector2 pos = PlacementMath.SnapToCell(new Vector2(0.5f, 0.5f), 0.5f);
            Assert.AreEqual(0.75f, pos.x, "0.5f处理完后的数据等于0.75f");
            Assert.AreEqual(0.75f, pos.y, "0.5f处理完后的数据等于0.75f");
        }

        [Test]
        public void QuantizeRotation_WrapsAround()
        {
            float a = PlacementMath.QuantizeRotation(7);
            Assert.AreEqual(0, a, "7角度用15的整数倍处理为0");
            float b = PlacementMath.QuantizeRotation(8);
            Assert.AreEqual(15, b, "8角度用15的整数倍处理为15");
            float c = PlacementMath.QuantizeRotation(-7);
            Assert.AreEqual(0, c, "-7角度用15的整数倍处理为0");
            float d = PlacementMath.QuantizeRotation(-8);
            Assert.AreEqual(345, d, "-8角度用15的整数倍处理为345");
        }

        [Test]
        public void ScaleFactor_ClampsIndex()
        {
            float a = PlacementMath.ScaleFactor(-1, 10, 20);
            Assert.AreEqual(10, a, "index小于0则取最小的");
            
            float b = PlacementMath.ScaleFactor(999, 10, 20);
            Assert.AreEqual(20, b, "index大于最大则取最大的");
            
            float c = PlacementMath.ScaleFactor(1, 10, 20);
            Assert.AreEqual(15, c, "index取第二档则是15");
        }
    }
}