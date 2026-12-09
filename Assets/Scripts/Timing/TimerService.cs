using System;
using System.Collections.Generic;
using PetParty.Core;

namespace PetParty.Timing
{
    /// <summary>
    /// 定时器服务。
    ///
    /// 为什么不用协程：
    ///   1) 协程跟着 MonoBehaviour 走，界面销毁就断，业务上经常需要"跨界面"的计时；
    ///   2) 无法统一暂停/变速/统计（上线要做时长统计时会很痛）；
    ///   3) 每次 StartCoroutine 都有分配，且异常处理很差。
    /// 为什么不用时间轮：当前量级只有几十~几百个定时器，Dictionary + 快照轮询足够，
    ///   时间轮适合上万定时器（比如每个技能 buff 一个），属于过度设计。
    /// </summary>
    public sealed class TimerService : IDisposable
    {
        sealed class Timer
        {
            public int Id;
            public Action Callback;
            public float Remaining;
            public float Interval;
            public bool Repeat;
            public bool Unscaled;
            public bool Paused;
        }

        readonly Dictionary<int, Timer> _timers = new Dictionary<int, Timer>(64);
        readonly List<Timer> _buffer = new List<Timer>(64); // 复用，避免每帧 GC
        int _nextId = 1;

        public int Count => _timers.Count;

        /// <summary>延迟 delay 秒后执行；repeat=true 时按 interval 循环。</summary>
        public int Schedule(float delay, Action callback, bool repeat = false, float interval = 0f, bool unscaled = false)
        {
            if (callback == null) throw new ArgumentNullException(nameof(callback));
            if (delay < 0f) delay = 0f;

            var timer = new Timer
            {
                Id = _nextId++,
                Callback = callback,
                Remaining = delay,
                Repeat = repeat,
                Interval = interval > 0f ? interval : Math.Max(delay, 0.01f),
                Unscaled = unscaled,
            };

            _timers[timer.Id] = timer;
            return timer.Id;
        }

        public bool Cancel(int id) => _timers.Remove(id);

        public void CancelAll() => _timers.Clear();

        public void Pause(int id)
        {
            if (_timers.TryGetValue(id, out var t)) t.Paused = true;
        }

        public void Resume(int id)
        {
            if (_timers.TryGetValue(id, out var t)) t.Paused = false;
        }

        /// <summary>由 Game.Tick 驱动，每帧一次。</summary>
        public void Tick(float dt, float unscaledDt)
        {
            if (_timers.Count == 0) return;

            _buffer.Clear();
            foreach (var kv in _timers) _buffer.Add(kv.Value); // 快照：回调里增删定时器不影响本次遍历

            for (int i = 0; i < _buffer.Count; i++)
            {
                var timer = _buffer[i];
                if (timer.Paused) continue;

                timer.Remaining -= timer.Unscaled ? unscaledDt : dt;
                if (timer.Remaining > 0f) continue;

                if (timer.Repeat) timer.Remaining += timer.Interval;
                else _timers.Remove(timer.Id);

                try
                {
                    timer.Callback();
                }
                catch (Exception e)
                {
                    Log.E("Timer", $"定时器 {timer.Id} 回调异常，已移除：", e);
                    _timers.Remove(timer.Id);
                }
            }
        }

        public string Report() => $"== Timer 报告 ==\n活跃定时器：{_timers.Count}";

        public void Dispose() => _timers.Clear();
    }
}
