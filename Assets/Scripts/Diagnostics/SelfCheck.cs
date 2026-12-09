using System.Text;
using PetParty.Core;

namespace PetParty.Diagnostics
{
    /// <summary>
    /// 一键体检：把三类最容易漏的泄漏集中打印出来。
    ///   1) 资源句柄没 Release；
    ///   2) 事件订阅没退订（界面销毁了还在收事件）；
    ///   3) 池对象没回收。
    /// 上线前接进 GM 面板 / 自动化冒烟测试，比事后查内存快照省一周。
    /// </summary>
    public static class SelfCheck
    {
        public static string Report()
        {
            var sb = new StringBuilder(1024);
            sb.AppendLine("╔══════ PetParty 诊断 ══════╗");

            sb.AppendLine(Game.Res != null ? Game.Res.Report() : "Res: 未初始化");
            sb.AppendLine(Game.Events != null ? Game.Events.Report() : "Events: 未初始化");
            sb.AppendLine(Game.Pool != null ? Game.Pool.Report() : "Pool: 未初始化");
            sb.AppendLine(Game.UI != null ? Game.UI.Report() : "UI: 未初始化");
            sb.AppendLine(Game.Timers != null ? Game.Timers.Report() : "Timers: 未初始化");
            sb.AppendLine(Game.Container != null ? "DI: Reflex 已构建" : "DI: 未初始化");
            sb.AppendLine("╚═════════════════════════╝");
            return sb.ToString();
        }

        public static void Dump(string tag = "SelfCheck")
        {
            Log.I(tag, "\n" + Report());
        }
    }
}
