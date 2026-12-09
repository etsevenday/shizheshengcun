using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B69a2（S02 §D4、S14 D4-01…D4-04；02 Q1077 A、Q1242 C、Q1243 A）：当前地点卡的方位出发按钮。
    /// 每条已开通、此端可走的实际相邻出边一条（沿 AdjacentUnlocked 出边顺序，同一目的地只一条），绑定各自真实路段。
    /// </summary>
    public sealed class HereDeparture
    {
        /// <summary>目的地地点 ID。</summary>
        public string Target { get; set; } = "";
        /// <summary>绑定的真实路段（出边 ID）；提交时重验这条边仍是从当前起点出发的已开通出边。</summary>
        public string EdgeId { get; set; } = "";
        /// <summary>出发时的真实起点（提交时重验）。</summary>
        public string From { get; set; } = "";
        public MapDirection Direction { get; set; }
        /// <summary>按钮文字：S02 §D4「{方向} · {地点名}」；没有可用方位时「前往{地点名}」。</summary>
        public string Label { get; set; } = "";
        public int BaseMinutes { get; set; }
        /// <summary>现有原因（移动开工校验原句）；可点为 null。未通关离开远征这种原确认窗里给「终止本次远征…」的情形不禁用（见 <see cref="LeaveConfirm"/>）。</summary>
        public string? Blocked { get; set; }
        /// <summary>原移动确认窗里会给「终止本次远征…」入口的离开（S02 §D4「远征进入或终止」先开原确认）。</summary>
        public bool LeaveConfirm { get; set; }
    }

    /// <summary>B69a2：原移动预估里需先开原确认窗的结构化理由（S02 §D4 B69a2 段；Q1077 A、Q1242 C、Q1243 A）。</summary>
    public enum TravelConfirmReason
    {
        /// <summary>预计出现工作倍率变化提醒（入夜、低体力或合并，Q1242 C）。</summary>
        FactorChange,
        /// <summary>预估到达时已入夜（Q1242 C：出发时已入夜、没有倍率变化提醒也算）。</summary>
        ArriveNight,
        /// <summary>主角或当前同行者尸变风险（Q1243 A）。</summary>
        VirusRisk,
        /// <summary>首次战斗（Q1077 A）。</summary>
        FirstBattle,
        /// <summary>途中身体进入危险（Q1077 A：身体预估截止、各人风险、概率受伤限定）。</summary>
        BodyDanger,
        /// <summary>预计途中死亡（Q1077 A）。</summary>
        WouldDie,
        /// <summary>未能预估耗时（Q1077 A）。</summary>
        PlanFailed,
        /// <summary>进入远征（Q1077 A，原「确认开始远征并前往」）。</summary>
        Expedition,
        /// <summary>未通关离开远征：原确认窗给「终止本次远征…」（S02 §D4「远征进入或终止」）。</summary>
        ExpeditionLeave,
        /// <summary>原预估里其他计划提示（Q1077 A「任一出现都先打开原移动确认窗」的兜底，现有移动预估没有）。</summary>
        OtherWarning,
    }

    /// <summary>B69a2：点方位按钮时的同源判断结果（只读，不建行动）。</summary>
    public sealed class HereDepartCheck
    {
        /// <summary>起点或该边已不是当前的（过时方向请求）：什么都不做，不误走、不回执。</summary>
        public bool Stale { get; set; }
        /// <summary>原移动请求（与相邻卡「确认移动」同一请求，远征进入带确认标记）。</summary>
        public ActionRequest? Request { get; set; }
        /// <summary>同源预估（与原移动确认窗同一 Preview）。</summary>
        public ActionPreview? Preview { get; set; }
        /// <summary>需先开原确认窗的理由（空＝可直接出发）。</summary>
        public List<TravelConfirmReason> Reasons { get; set; } = new List<TravelConfirmReason>();
        /// <summary>不能出发的现有原因（移动开工校验原句）；能为 null。</summary>
        public string? Blocked { get; set; }
        /// <summary>先开原确认窗。</summary>
        public bool NeedsConfirm => !Stale && Blocked == null && Reasons.Count > 0;
        /// <summary>直接开始这一段。</summary>
        public bool DirectGo => !Stale && Blocked == null && Reasons.Count == 0 && Request != null;
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// B69a2（S02 §D4）：当前地点卡的方位按钮，每条已开通、此端可走的实际相邻出边一条，沿出边顺序；同一目的地只列一条。
        /// 未发现、未开通的路线不纳入（沿原相邻卡与地图）。只读。
        /// </summary>
        public List<HereDeparture> HereDepartures(GameState s)
        {
            var here = s.CurrentLocation;
            var list = new List<HereDeparture>();
            foreach (var e in AdjacentUnlocked(s))
            {
                var to = e.Other(here);
                if (list.Any(x => x.Target == to)) continue;
                var dir = DirectionFromHere(s, to);
                var blocked = TravelLegBlocked(s, to);
                var leave = blocked != null && TravelLeaveAbortable(s, to);
                list.Add(new HereDeparture
                {
                    Target = to,
                    EdgeId = e.Id,
                    From = here,
                    Direction = dir,
                    Label = HereDepartLabel(dir, LocName(to)),
                    BaseMinutes = e.BaseMinutes,
                    Blocked = leave ? null : blocked,
                    LeaveConfirm = leave,
                });
            }
            return list;
        }

        /// <summary>S02 §D4 按钮文字：「{方向} · {地点名}」（方向沿区域地图八方向短名）；没有可用方位「前往{地点名}」。</summary>
        public static string HereDepartLabel(MapDirection d, string name) =>
            d == MapDirection.None ? $"前往{name}" : $"{DirectionName(d)} · {name}";

        /// <summary>原移动确认窗「☾ 到达时已入夜」的同源判断（B51b Q725：求不出可信完成时不判）。</summary>
        public bool ArrivesAtNight(ActionPreview p) => p.Ok && !p.PlanFailed && !IsDaylight(p.EstimatedEndMinute);

        /// <summary>
        /// 原移动确认窗给「终止本次远征…」的情形：移动被拒、有进行中且未在撤出的远征、目的地在本地牢外、现在能终止远征。
        /// 原 ActionPops 的判断搬进内核，与方位按钮同源。
        /// </summary>
        public bool TravelLeaveAbortable(GameState s, string to) =>
            s.Expedition != null && !s.Expedition.IsExtracting && DungeonAt(to) != s.Expedition.DungeonId && CanAbortExpedition(s) == null;

        /// <summary>
        /// B69a2（S02 §D4 B69a2 段；Q1077 A、Q1242 C、Q1243 A）：由原移动预估的结构化理由列出需先确认的情形。
        /// 只有身体普通阈值提醒（BodyAlerts「途中{属性}将越过提醒阈值，行动会暂停」）不在其中——直接出发，到线按原机制暂停。
        /// </summary>
        public List<TravelConfirmReason> TravelConfirmReasons(ActionPreview p, bool confirmExpedition)
        {
            var list = new List<TravelConfirmReason>();
            if (!p.Ok) return list;
            if (p.FactorChanges > 0) list.Add(TravelConfirmReason.FactorChange);
            if (ArrivesAtNight(p)) list.Add(TravelConfirmReason.ArriveNight);
            if (p.VirusRisks.Count > 0) list.Add(TravelConfirmReason.VirusRisk);
            if (p.FirstBattle) list.Add(TravelConfirmReason.FirstBattle);
            if (p.BodyCut || p.BodyRisks.Count > 0 || p.LaterRisks.Count > 0 || p.ProbabilityNote != null) list.Add(TravelConfirmReason.BodyDanger);
            if (p.WouldDie) list.Add(TravelConfirmReason.WouldDie);
            if (p.PlanFailed) list.Add(TravelConfirmReason.PlanFailed);
            if (confirmExpedition) list.Add(TravelConfirmReason.Expedition);
            if (p.PlanWarnings.Count > p.FactorChanges + (p.FirstBattle ? 1 : 0)) list.Add(TravelConfirmReason.OtherWarning);
            return list;
        }

        /// <summary>
        /// B69a2（S02 §D4「到提交时重验真实起点、该边、当前资格及已预览安全性。期间若仅变为需确认则进入原确认，不能直走。失败保持在真实起点」）：
        /// 点方位按钮时按此刻真实状态重算一次同源预估。起点或该边已变＝过时（Stale，什么都不做）；移动被拒且原确认窗会给「终止本次远征…」＝需确认；
        /// 其余被拒写原因；有需确认理由＝需确认；否则可直接用 <see cref="HereDepartCheck.Request"/> 开始这一段。只读。
        /// </summary>
        public HereDepartCheck CheckHereDeparture(GameState s, string from, string edgeId)
        {
            var c = new HereDepartCheck();
            if (s.CurrentLocation != from) { c.Stale = true; return c; }
            var d = HereDepartures(s).FirstOrDefault(x => x.EdgeId == edgeId);
            if (d == null) { c.Stale = true; return c; }
            var needExp = NeedsExpeditionConfirm(s, d.Target);
            var req = ActionRequest.Travel(d.Target, needExp);
            var p = Preview(s, req);
            c.Request = req;
            c.Preview = p;
            if (!p.Ok)
            {
                if (TravelLeaveAbortable(s, d.Target)) c.Reasons.Add(TravelConfirmReason.ExpeditionLeave);
                else c.Blocked = p.Reason;
                return c;
            }
            c.Reasons = TravelConfirmReasons(p, needExp);
            return c;
        }
    }
}
