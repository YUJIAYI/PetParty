using NUnit.Framework;
using PetParty.Placement;
using UnityEngine;

namespace PetParty.Tests
{
    [TestFixture]
    public class Obb2Tests
    {
        // A 的局部 X 轴在 (X,Z) 里的方向——和 Obb2 构造函数里的 AxisX 同一条公式
        static Vector2 AxisOf(float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));
        }

        static Obb2 Box(Vector2 center, float hx, float hz, float angle)
            => new Obb2(center, new Vector2(hx, hz), angle);
        
        [TestCase(0f)]
        [TestCase(15f)]
        [TestCase(45f)]
        [TestCase(90f)]
        public void Overlaps_Touching_IsNotOverlap(float angle)
        {
            const float deg30 = 30f * Mathf.Deg2Rad;
            float sum = 1f + 0.5f * Mathf.Cos(deg30) + 0.25f * Mathf.Sin(deg30);
            // A: half(1, 0.5) rot angle，B: half(0.5, 0.25) rot angle+30
            // 沿 A 的 X 轴把 B 推到「B 的边正好贴住 A 的边」
            var a = Box(Vector2.zero, 1f, 0.5f, angle);
            var b = Box(AxisOf(angle) * sum, 0.5f, 0.25f, angle + 30f);

            Assert.IsFalse(a.Overlaps(b), $"{angle}° 时相切不算重叠");
        }

        [TestCase(0f)]
        [TestCase(15f)]
        [TestCase(45f)]
        [TestCase(90f)]
        public void Overlaps_Contained_IsOverlap(float angle)
        {
            var a = Box(Vector2.zero, 1f, 0.5f, angle);
            var b = Box(Vector2.zero, 0.5f, 0.25f, angle + 30f);

            Assert.IsTrue(a.Overlaps(b), $"{angle}° 时相切不算重叠");
        }
        
        [TestCase(0f)]
        [TestCase(15f)]
        [TestCase(45f)]
        [TestCase(90f)]
        public void Overlaps_Separated_IsNotOverlap(float angle)
        {
            const float deg30 = 30f * Mathf.Deg2Rad;
            float sum = 1f + 0.5f * Mathf.Cos(deg30) + 0.25f * Mathf.Sin(deg30);
            var a = Box(Vector2.zero, 1f, 0.5f, angle);
            var b = Box(AxisOf(angle) * sum * 2f, 0.5f, 0.25f, angle + 30f);

            Assert.IsFalse(a.Overlaps(b), $"{angle}° 时相切不算重叠");
        }
        
        
        [Test]
        public void Overlaps_1000Checks_Under1Ms()
        {
            var a = Box(Vector2.zero, 1f, 0.5f, 0f);
            var b = Box(new Vector2(0f, 0f), 0.5f, 0.25f, 30f);

            bool r = false;
            for (int i = 0; i < 100; i++) r = a.Overlaps(b);   // 预热，不计时

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++) r = a.Overlaps(b);
            sw.Stop();

            Assert.Less(sw.Elapsed.TotalMilliseconds, 1.0,
                $"1000 次要 <1ms，实际 {sw.Elapsed.TotalMilliseconds:F3}ms");
            Assert.IsTrue(r);   // 这组要真的重叠，防止循环被优化掉
        }
        
    }
}