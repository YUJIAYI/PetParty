using System.Text;

namespace PetParty.Core
{
    /// <summary>
    /// 统一日志入口。
    /// 为什么不直接 Debug.Log：
    ///   1) 可以一键关掉（Release 包里保留 Warning/Error）；
    ///   2) 统一 tag，方便过滤；
    ///   3) 未来接上报/埋点时只改一处。
    /// V() 用 [Conditional] 编译期剥离，正式包零开销。
    /// </summary>
    public static class Log
    {
        public static bool Enabled = true;

        /// <summary>是否输出 Verbose（高频、只在编辑器看）</summary>
        public static bool VerboseEnabled = false;

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("PETPARTY_VERBOSE")]
        public static void V(string tag, string msg)
        {
            if (VerboseEnabled) UnityEngine.Debug.Log($"<color=grey>[{tag}] {msg}</color>");
        }

        public static void I(string tag, string msg)
        {
            if (Enabled) UnityEngine.Debug.Log($"[{tag}] {msg}");
        }

        public static void W(string tag, string msg)
        {
            if (Enabled) UnityEngine.Debug.LogWarning($"[{tag}] {msg}");
        }

        public static void E(string tag, string msg)
        {
            if (Enabled) UnityEngine.Debug.LogError($"[{tag}] {msg}");
        }

        public static void E(string tag, string msg, System.Exception e)
        {
            if (Enabled) UnityEngine.Debug.LogError($"[{tag}] {msg}\n{e}");
        }

        public static string Dump(string title, System.Collections.Generic.IEnumerable<string> lines)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"===== {title} =====");
            foreach (var l in lines) sb.AppendLine(l);
            return sb.ToString();
        }
    }
}
