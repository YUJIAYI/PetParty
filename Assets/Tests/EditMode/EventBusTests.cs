using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PetParty.Events;

namespace PetParty.Tests
{
    [TestFixture]
    public class EventBusTests
    {
        struct Ping
        {
            public int Value;
        }

        struct Pong
        {
        }

        [Test]
        public void Dispatch_WithoutBinding_DoesNotThrow()
        {
            var bus = new EventBus();
            Assert.DoesNotThrow(() => bus.Dispatch(new Ping { Value = 1 }));
        }

        [Test]
        public void Bind_ThenDispatch_ReceivesPayload()
        {
            var bus = new EventBus();
            int received = 0;

            using (bus.Bind<Ping>(e => received = e.Value))
            {
                bus.Dispatch(new Ping { Value = 7 });
            }

            Assert.AreEqual(7, received);
        }

        [Test]
        public void Dispose_StopsReceiving()
        {
            var bus = new EventBus();
            int count = 0;

            var binding = bus.Bind<Ping>(_ => count++);
            bus.Dispatch(new Ping());
            binding.Dispose();
            bus.Dispatch(new Ping());

            Assert.AreEqual(1, count);
        }

        [Test]
        public void HigherPriority_RunsFirst()
        {
            var bus = new EventBus();
            var order = new List<int>();

            bus.Bind<Ping>(_ => order.Add(1), priority: 0);
            bus.Bind<Ping>(_ => order.Add(2), priority: 10);
            bus.Dispatch(new Ping());

            CollectionAssert.AreEqual(new[] { 2, 1 }, order);
        }

        [Test]
        public void BindDuringDispatch_IsNotCalledInSameDispatch()
        {
            var bus = new EventBus();
            int first = 0;
            int late = 0;

            bus.Bind<Ping>(_ =>
            {
                first++;
                bus.Bind<Ping>(__ => late++);
            });

            bus.Dispatch(new Ping());

            Assert.AreEqual(1, first);
            Assert.AreEqual(0, late);
        }

        [Test]
        public void DisposeDuringDispatch_IsSafe()
        {
            var bus = new EventBus();
            int second = 0;
            IDisposable secondBinding = null;

            bus.Bind<Ping>(_ => secondBinding.Dispose());
            secondBinding = bus.Bind<Ping>(_ => second++);

            Assert.DoesNotThrow(() => bus.Dispatch(new Ping()));
            Assert.AreEqual(0, second);
        }

        [Test]
        public void HandlerException_IsIsolated()
        {
            var bus = new EventBus();
            int ok = 0;

            // 事件总线会 LogError（这是被测行为），Unity Test Runner 要求显式声明期望的错误日志
            LogAssert.Expect(LogType.Error, new Regex("\\[EventBus\\]"));

            bus.Bind<Ping>(_ => throw new Exception("boom"));
            bus.Bind<Ping>(_ => ok++);

            Assert.DoesNotThrow(() => bus.Dispatch(new Ping()));
            Assert.AreEqual(1, ok);
        }

        [Test]
        public void UnbindOwner_RemovesAllBindings()
        {
            var bus = new EventBus();
            var owner = new object();
            int count = 0;

            bus.Bind<Ping>(_ => count++, owner: owner);
            bus.Bind<Pong>(_ => count++, owner: owner);
            bus.UnbindOwner(owner);

            bus.Dispatch(new Ping());
            bus.Dispatch(new Pong());

            Assert.AreEqual(0, count);
        }
    }
}
