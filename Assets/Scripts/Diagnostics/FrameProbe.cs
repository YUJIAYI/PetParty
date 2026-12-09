using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PetParty.Diagnostics
{
    /// <summary>
    /// 帧观测：FPS（EMA）/ 每帧 GC 增量（上界近似）/ 规模计数。
    /// GC 精确值请看 Development Build 的 Profiler「GC.Alloc」列。
    /// </summary>
    public sealed class FrameProbe : MonoBehaviour
    {
        public static FrameProbe Instance { get; private set; }

        readonly List<(string Name, Func<int> Get)> _counters = new List<(string, Func<int>)>(8);
        readonly StringBuilder _sb = new StringBuilder(256);

        long _lastMemory;
        float _fps = 60f;
        float _gcPerFrame;
        float _timer;
        string _label = "";
        GUIStyle _style;
        
        const int Window = 600;                 // ≈10 秒 @60fps
        readonly long[] _ring = new long[Window]; // 预分配，运行期零分配
        int _head, _count;
        const long GcDropThreshold = 256 * 1024;   // 只有掉超过 256KB 才算一次回收
        long _sum, _gcCount;
        bool _visible = true;

        public static FrameProbe Attach()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[FrameProbe]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            return Instance = go.AddComponent<FrameProbe>();
        }

        void Awake()
        {
            _lastMemory = GC.GetTotalMemory(false);
        }

        void OnDestroy() { if (ReferenceEquals(this, Instance)) Instance = null; }

        public void RegisterCounter(string name, Func<int> get) => _counters.Add((name, get));

        void Update()
        {
            long now = GC.GetTotalMemory(false);
            long delta = now - _lastMemory;
            _lastMemory = now;

            // —— 采集：无论面板开不开，都照常进环形缓冲 ——
            long alloc = delta > 0 ? delta : 0;
            _sum -= _ring[_head];
            _ring[_head] = alloc;
            _sum += alloc;
            _head = (_head + 1) % Window;
            if (_count < Window) _count++;
            
            if (delta < -GcDropThreshold) _gcCount++;

            if (Input.GetKeyDown(KeyCode.F1))
            {
                _visible = !_visible;
                if (_visible) RebuildSummary();   // 只在打开时做一次字符串（一次分配，可接受）
            }
            //if (Input.GetKeyDown(KeyCode.F2)) DumpCsv();  // 导出证据
        }
        
        void RebuildSummary()
        {
            if (_count == 0) return;
            long avg = _sum / _count;
            long max = 0;
            for (int i = 0; i < _count; i++) if (_ring[i] > max) max = _ring[i];

            _sb.Clear();
            _sb.Append("FPS ").Append(_fps.ToString("F1"));
            _sb.Append("  hidden ").Append(_count).Append("f");
            _sb.Append("  avg ").Append(avg).Append(" B/f");
            _sb.Append(" (").Append((avg * 60 / 1024).ToString("F0")).Append(" KB/s@60)");
            _sb.Append("  max ").Append(max);
            _sb.Append("  gc ").Append(_gcCount);
            _label = _sb.ToString();
        }

        void OnGUI()
        {
            if (!_visible) return;
            if (_label.Length == 0) return;
            // GUI.skin 只能在 OnGUI 里读；Awake/Start 访问会抛 ArgumentException
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            GUI.Label(new Rect(8, 8, 700, 24), _label, _style);
        }
    }
}