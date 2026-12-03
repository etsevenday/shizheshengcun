using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B66（S11 D7、Q1048 A）：一张卡上可「等这一项」的一个实际加工目标（等哪一项选择层的一行）。</summary>
    public sealed class CookOneOption
    {
        /// <summary>所绑定的加工进程 ID（FacilityProcess.ProcessId）。</summary>
        public string ProcessId { get; set; } = "";
        /// <summary>火堆键（首座为区 place，其余为火堆设施 ID），请求里经 NullIfPlace 传。</summary>
        public string FireKey { get; set; } = "";
        /// <summary>{物品名}：直烤／水煮／煅烧为该目标物品名，锅食谱为成品名（Q1158 暂用 A）。</summary>
        public string Name { get; set; } = "";
        /// <summary>{工序}：进程名。</summary>
        public string Step { get; set; } = "";
        /// <summary>选择层行文案「{物品名} · {工序}」（Q1048 A）。</summary>
        public string Label => GameEngine.CookPickRow(Name, Step);
    }

    /// <summary>B66（S11 D31）：受热进度旁的真实关联热源与有依据的预估（只读）。</summary>
    public sealed class HeatSourceInfo
    {
        /// <summary>实际设施名（「火堆」「柴炉」）。</summary>
        public string Source { get; set; } = "";
        /// <summary>这份实物此刻具备受热条件时还需的有效受热分钟；缺水、待预留等无法可靠预测时为 null。</summary>
        public int? NeedMinutes { get; set; }
        /// <summary>本座此刻燃烧中、按实际燃料还能供热的分钟（按 5 分钟段计）；未燃烧或此项不具备受热条件时为 null。</summary>
        public int? SustainMinutes { get; set; }
        /// <summary>沿原短句的事实：本座未燃烧时的燃烧状态（「熄灭」「未点燃」），或「燃料不足」；没有为 null。</summary>
        public string? Note { get; set; }

        /// <summary>“热源：火堆 · 还需受热30分钟 · 当前热源约可维持20分钟 · 燃料不足”。</summary>
        public string Text
        {
            get
            {
                var parts = new List<string> { GameEngine.HeatSourceLine(Source) };
                if (NeedMinutes is int n) parts.Add(GameEngine.HeatNeedLine(n));
                if (SustainMinutes is int m) parts.Add(GameEngine.HeatSustainLine(m));
                if (Note != null) parts.Add(Note);
                return string.Join(" · ", parts);
            }
        }
    }

    /// <summary>
    /// B66 火源工位（S11 D7 单项等待、D31 受热进度旁热源；Q1046 原 C、Q1048 A）：
    /// 「等这一项」建立同一类等待加工主行动，只绑定本火源、选中的那一个加工身份（锅里纯烧水不给单项入口，只走火源级「等待加工」）；
    /// 火堆／柴炉加工位与锅里的受热进度旁显示实际热源、还需受热与当前热源约可维持。
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 逐字稿 2026-11-19 D4—D10「单项等待」与 2026-11-20 D25–D31 工位受热区 ─────────────

        /// <summary>单项等待入口（逐字稿「单项等待入口／行动名」）。</summary>
        public const string CookOneLabel = "等这一项";
        /// <summary>目标不唯一时的选择层标题（Q1048 A）。</summary>
        public const string CookPickTitle = "等哪一项";
        /// <summary>唯一目标不再适用（逐字稿「单项失效」）。</summary>
        public const string CookOneGone = "这一项已不可等待。";
        /// <summary>选择层的取消（Q1048「可以取消」，沿通用「取消」）。</summary>
        public const string CookPickCancel = "取消";

        /// <summary>选定成功的中央动作名「等待{物品名}加工」。</summary>
        public static string CookOneActionLabel(string name) => $"等待{name}加工";
        /// <summary>真实完成「等待加工结束：{物品名}已完成，成品留在原位（{已耗时}）。」。</summary>
        public static string CookOneDoneText(string name, int minutes) => $"等待加工结束：{name}已完成，成品留在原位（{Clock.Duration(minutes)}）。";
        /// <summary>选择层行「{物品名} · {工序}」（Q1048 A）。</summary>
        public static string CookPickRow(string name, string step) => $"{name} · {step}";

        /// <summary>「热源：{实际设施名}」。</summary>
        public static string HeatSourceLine(string source) => $"热源：{source}";
        /// <summary>「还需受热{时长}」。</summary>
        public static string HeatNeedLine(int minutes) => $"还需受热{Clock.Duration(minutes)}";
        /// <summary>「当前热源约可维持{时长}」。</summary>
        public static string HeatSustainLine(int minutes) => $"当前热源约可维持{Clock.Duration(minutes)}";
        /// <summary>本座燃烧段不足、此项还不能完成（沿原「燃料不足」）。</summary>
        public const string HeatFuelShort = "燃料不足";

        /// <summary>能做单项等待目标的进程：锅里的烧水批次不算（Q1046 原 C：纯烧水只走火源级「等待加工」）。</summary>
        private bool CookOneEligible(FacilityProcess p) => !Process(p.RecipeId).IsPotBatch;

        /// <summary>单项等待的 {物品名}：锅食谱为成品名（Q1158 暂用 A），其余为该进程目标物品名。</summary>
        private string CookOneName(GameState s, FacilityProcess p)
        {
            var pc = Process(p.RecipeId);
            if (pc.IsPotRecipe) return ItemName(pc.OutputId);
            var t = FindItem(s, p.TargetInstanceId);
            return t == null ? pc.Name : ItemName(t.ItemId);
        }

        private string CookOneLabelOf(GameState s, FacilityProcess p) => CookPickRow(CookOneName(s, p), Process(p.RecipeId).Name);

        /// <summary>完成回执：单项等待用「{物品名}已完成」句，设施级沿原「{地点}火堆{n}项加工全部完成」句。</summary>
        private static string CookWaitDoneText(ActionState a, string locName) =>
            a.CookSingle != null
                ? CookOneDoneText(a.CookSingle, a.ElapsedMinutes)
                : $"等待加工结束：{locName}火堆{a.CookTargets.Count}项加工全部完成，成品留在原位（{Clock.Duration(a.ElapsedMinutes)}）。";

        /// <summary>
        /// 一张火源内的卡能「等这一项」的实际目标（只读）：加工位里的直烤食材／煅烧批与锅里的食材各指向自己那一个加工进程；
        /// 锅本身（同槽多进程）列锅里全部食材加工（锅食谱算一项），不含纯烧水（Q1046）。已腐败、成品、只存放的没有进程，不列。
        /// 0 项不出入口，1 项直接绑定，多项先「等哪一项」（D7、Q1048）。
        /// </summary>
        public List<CookOneOption> CookOneOptions(GameState s, ItemInstance card)
        {
            var list = new List<CookOneOption>();
            if (IsLiquid(card)) return list;
            var fid = FireKeyOf(s, card);
            var fire = fid == null ? null : FireAt(s, fid);
            if (fire == null) return list;
            IEnumerable<FacilityProcess> ps;
            if (IsPot(card))
                ps = fire.Fac.Processes.Where(p => p.PotInstanceId == card.InstanceId)
                    .OrderBy(p => FindItem(s, p.TargetInstanceId)?.PlacedOrder ?? int.MaxValue).ThenBy(p => p.TargetInstanceId);
            else
                ps = ProcessOf(s, card) is FacilityProcess one ? new[] { one } : Array.Empty<FacilityProcess>();
            foreach (var p in ps)
            {
                if (!CookOneEligible(p) || list.Any(x => x.ProcessId == p.ProcessId)) continue;
                var t = FindItem(s, p.TargetInstanceId);
                if (t == null || IsSpoiled(s, t)) continue;
                list.Add(new CookOneOption { ProcessId = p.ProcessId, FireKey = fire.Key, Name = CookOneName(s, p), Step = Process(p.RecipeId).Name });
            }
            return list;
        }

        /// <summary>
        /// D31：这件物品（加工位食材／煅烧批、锅里的食材，或锅本身的烧水批次）受热进度旁的热源信息；没有绑定火源上的加工（存放、成品、已腐败、锅不在火上）为 null。
        /// 还需受热只在这份实物此刻具备受热条件时给（缺水、待预留等不预测）；约可维持＝本座燃烧中时按实际燃料可供的完整 5 分钟段。
        /// 燃料是本座共用的，并行工位不重复扣。已熄灭／未点燃只写事实。只读。
        /// </summary>
        public HeatSourceInfo? HeatSourceOf(GameState s, ItemInstance item)
        {
            if (IsLiquid(item) || IsSpoiled(s, item)) return null;
            var p = ProcessOf(s, item);
            var fid = FireKeyOf(s, item);
            var fire = fid == null ? null : FireAt(s, fid);
            if (p == null || fire == null || !fire.Fac.Processes.Contains(p)) return null;
            var fac = fire.Fac;
            var info = new HeatSourceInfo { Source = CardStates.FireName(fac) };
            var eligible = HeatEligible(s, fire.Key, p);
            if (eligible) info.NeedMinutes = Math.Max(0, p.RequiredHeatMinutes - p.HeatDoneMinutes);
            var hot = FireHot(s, fire.Key);
            if (!fac.FireLit) info.Note = CardStates.FireStateText(fac);
            else if (!eligible) { }
            else if (!hot) info.Note = HeatFuelShort;
            else
            {
                info.SustainMinutes = fac.FuelMinutes / Tick * Tick;
                if (info.NeedMinutes > info.SustainMinutes) info.Note = HeatFuelShort;
            }
            return info;
        }
    }
}
