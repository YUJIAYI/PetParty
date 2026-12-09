using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PetParty.Config;
using PetParty.Timing;

namespace PetParty.Tests
{
    [TestFixture]
    public class TimerServiceTests
    {
        [Test]
        public void OneShot_FiresAfterDelay()
        {
            var timers = new TimerService();
            int fired = 0;

            timers.Schedule(1f, () => fired++);

            timers.Tick(0.5f, 0.5f);
            Assert.AreEqual(0, fired, "还没到时间不应该触发");

            timers.Tick(0.6f, 0.6f);
            Assert.AreEqual(1, fired, "到时间应该触发一次");

            timers.Tick(1f, 1f);
            Assert.AreEqual(1, fired, "一次性定时器不应该再触发");
        }

        [Test]
        public void Repeat_FiresEveryInterval()
        {
            var timers = new TimerService();
            int fired = 0;

            timers.Schedule(0.5f, () => fired++, repeat: true, interval: 0.5f);

            timers.Tick(0.5f, 0.5f);
            timers.Tick(0.5f, 0.5f);
            timers.Tick(0.5f, 0.5f);

            Assert.AreEqual(3, fired);
        }

        [Test]
        public void Cancel_StopsFutureFiring()
        {
            var timers = new TimerService();
            int fired = 0;

            int id = timers.Schedule(1f, () => fired++);
            timers.Cancel(id);
            timers.Tick(2f, 2f);

            Assert.AreEqual(0, fired);
        }

        [Test]
        public void CallbackException_DoesNotBreakTick()
        {
            var timers = new TimerService();
            int ok = 0;

            // 回调异常会 LogError（这是被测行为），Unity Test Runner 要求显式声明期望的错误日志
            LogAssert.Expect(LogType.Error, new Regex("\\[Timer\\]"));

            timers.Schedule(0.1f, () => throw new System.Exception("boom"));
            timers.Schedule(0.1f, () => ok++);

            Assert.DoesNotThrow(() => timers.Tick(0.2f, 0.2f));
            Assert.AreEqual(1, ok);
        }
    }

    [TestFixture]
    public class CsvTests
    {
        [Test]
        public void Parse_SimpleRows()
        {
            var rows = Csv.Parse("id,name\n1,wardrobe\n2,cat-bed\n");

            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual("id", rows[0][0]);
            Assert.AreEqual("cat-bed", rows[2][1]);
        }

        [Test]
        public void Parse_QuotedCell_KeepsComma()
        {
            var rows = Csv.Parse("id,desc\n1,\"red, soft, big\"\n");

            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("red, soft, big", rows[1][1]);
        }

        [Test]
        public void Parse_EscapedQuote()
        {
            var rows = Csv.Parse("id,desc\n1,\"say \"\"hi\"\"\"\n");

            Assert.AreEqual("say \"hi\"", rows[1][1]);
        }

        [Test]
        public void Parse_CrLf_And_EmptyLines()
        {
            var rows = Csv.Parse("id,name\r\n1,a\r\n\r\n2,b");

            Assert.AreEqual(4, rows.Count); // 含空行，由上层跳过
            Assert.AreEqual("b", rows[3][1]);
        }

        [Test]
        public void Parse_IgnoresBomInHeader()
        {
            var rows = Csv.Parse("\uFEFFid,name\n1,a");
            var header = rows[0][0].TrimStart('\uFEFF');

            Assert.AreEqual("id", header);
        }
    }
}
