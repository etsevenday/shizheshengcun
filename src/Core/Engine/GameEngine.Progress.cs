using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>点“退出”会怎样（S01 §9）。</summary>
    public enum ExitKind
    {
        /// <summary>不能退出（没有行动、战斗中、对话中、已死亡；B41c2 起也包括开工 5 分钟锁定的行动，见 <see cref="ActionProgressInfo.Locked"/>）。</summary>
        None,
        /// <summary>在当前 5 分钟段边界停止，不再调度下一段；已发生的保留、未发生的不结算。</summary>
        StopAtBoundary,
    }

    /// <summary>
    /// 中央推进条的数据（S14 §11、S01 §9）：行动名、进度、剩余游戏时间（“预计”标记）、暂停原因、对话等待、退出语义。
    /// 全部由玩法层给出，界面不另建现实秒表；剩余时间在副本上只读模拟（开发假设 A9），不推进真实时间、不抽真实随机。
    /// </summary>
    public sealed class ActionProgressInfo
    {
        public int ActionId { get; set; }
        public ActionType Type { get; set; }
        public string Label { get; set; } = "";
        public bool IsSub { get; set; }
        /// <summary>B41b（R05 Q472）：暂存中的原工作名（只读摘要；没有暂存为 null）。</summary>
        public string? StashedLabel { get; set; }
        /// <summary>B41b（R05 Q440、Q472）：撤退离地保留的原工作的行动地点／区域公开名（当前行动或暂存的原工作；没有为 null）。</summary>
        public string? WorkPlace { get; set; }
        /// <summary>主行动暂停中（危险阈值、熄火等）：中央条显示“继续/退出”与真实原因。</summary>
        public bool Paused { get; set; }
        public string? PauseText { get; set; }
        /// <summary>有未读对话：中央条标“对话中，时间未推进”。</summary>
        public bool DialogueWaiting { get; set; }
        public int ElapsedMinutes { get; set; }
        /// <summary>B31b（Q320）：固定时长行动（含补给子行动、单段事务）的计划总时长，用于「已推进{已耗时} / {计划时长}」；工作量型与等待烹饪没有计划总时长，为 null。</summary>
        public int? PlannedMinutes { get; set; }
        /// <summary>剩余游戏分钟（按 5 分钟段）；无法给出可信倒计时（如燃料不足会停止）为 null，此时看 StopNote。</summary>
        public int? RemainingMinutes { get; set; }
        /// <summary>工作与等待烹饪的剩余是按当前及可预知条件重算的“预计”；固定时长为 false。</summary>
        public bool Estimated { get; set; }
        /// <summary>进度 0–1。</summary>
        public double Fraction { get; set; }
        /// <summary>“尚需至少45有效分钟，当前燃料不足，耗尽时停止”等；没有为 null。</summary>
        public string? StopNote { get; set; }
        public ExitKind Exit { get; set; }
        /// <summary>退出入口旁的说明（单段事务“已开始结算，完成后结束”、对话中/战斗中不能退出的原因）。</summary>
        public string ExitNote { get; set; } = "";
        /// <summary>退出会作废本次行动的成果（探索、清理、采集、制作、处理尸体、移动）：中央条在“退出”旁常驻写明后果。</summary>
        public bool ExitForfeits { get; set; }
        /// <summary>等待烹饪的目标与各自预计（其他行动为空）。</summary>
        public List<CookTargetInfo> CookTargets { get; set; } = new List<CookTargetInfo>();
        /// <summary>B41c2（S01 Q506、S14 Q506）：本次行动不可中途退出——界面不放「退出行动」及其后果行与焦点，只写「本次行动不可中途退出。」。</summary>
        public bool Locked { get; set; }
        /// <summary>B41c2（S01 Q514、逐字稿 Q517）：锁定行动暂停中「继续行动」此刻的只读复核原因（可以继续或更高输入锁时为 null）。</summary>
        public string? ResumeNote { get; set; }
        /// <summary>B41c2：复核为永久失效，真正点「继续行动」会自动中止（旁显「本次行动无法继续，点击「继续行动」后将自动中止。」）。</summary>
        public bool ResumeAborts { get; set; }
        /// <summary>
        /// B41e2（R05 Q440；逐字稿「异地尝试继续原行动」「原行动地点／地牢世代失效」）：撤退离地保留的原工作此刻不能继续的原因（异地或原地点失效）；
        /// 能继续或不适用为 null。界面据此禁用「继续行动」并写原因。
        /// </summary>
        public string? KeptResumeBlock { get; set; }
        /// <summary>
        /// BM5c（R05 Q624）：行动名说明里追加的独立句——仅旧在办、缺新检查段、沿旧原签在结束时检查的那次探索为「本次探索沿原开工规则，在结束时检查随机遭遇。」；
        /// 其余为 null。只读，不抽签、不推进。
        /// </summary>
        public string? LabelNote { get; set; }
    }

    public sealed partial class GameEngine
    {
        /// <summary>等待加工的中央条数据：目标行、预计剩余、燃料说明与进度（已有完成回执的目标按已完成）。只读。</summary>
        private void FillCookProgress(GameState s, ActionState a, ActionProgressInfo info)
        {
            var plan = new CookWaitPlan { LocationId = a.TargetId };
            // B41c2 试玩修复（P1）：暂停期间（休息、补给等）已完成的目标有完成回执但还没登记进 CookDone，同样算已完成——
            // 不再交给 AnalyzeCook 模拟（否则按内部编号显示、并把它算进预计剩余）
            var cookFac = a.Type == ActionType.WaitCook ? FireFac(s, a.TargetId) : FacOf(s, a.TargetId);   // B57a：等待加工绑定的那一座
            bool Receipted(string pid) => a.CookDone.Contains(pid)
                || (cookFac != null && !cookFac.Processes.Any(x => x.ProcessId == pid) && cookFac.Completed.Any(x => x.StartsWith(pid + "@")));
            var open = a.CookTargets.Where(p => !Receipted(p)).ToList();
            AnalyzeCook(s, a.TargetId, open, plan);
            info.CookTargets = a.CookTargets.Select((pid, k) => (open.Contains(pid) ? plan.Targets.FirstOrDefault(t => t.ProcessId == pid) : null)
                ?? new CookTargetInfo { ProcessId = pid, TargetInstanceId = k < a.CookTargetItems.Count ? a.CookTargetItems[k] : 0, Done = true,
                                        Label = CookDoneLabel(s, a, pid, k) })
                .Select(t => { if (Receipted(t.ProcessId)) { t.Done = true; t.EtaMinutes = 0; } return t; }).ToList();
            info.Estimated = true;
            info.RemainingMinutes = open.Count == 0 ? 0 : plan.EstimatedMinutes;
            info.StopNote = plan.FuelNote;
            var total = a.ElapsedMinutes + (info.RemainingMinutes ?? plan.NeededEffectiveMinutes);
            info.Fraction = total <= 0 ? 0 : Math.Min(1, a.ElapsedMinutes / (double)total);
        }

        /// <summary>B41c2 试玩修复（P1）：暂停层「剩余时长」用的等待加工预计剩余（与中央条同源；补给子行动进行中也取主行动）；不是等待加工或算不出时为 null。</summary>
        public int? MainCookRemainingMinutes(GameState s)
        {
            if (s.Main is not ActionState a || a.Type != ActionType.WaitCook) return null;
            var info = new ActionProgressInfo();
            FillCookProgress(s, a, info);
            return info.RemainingMinutes;
        }

        /// <summary>
        /// 等待加工已完成目标在中央条上的名字：原目标物品（成品与原料同一实例）的名字；实例已不在（合并或被取走）时用该加工的名字。
        /// 不显示内部进程编号（逐字稿 Q517 节）。
        /// </summary>
        private string CookDoneLabel(GameState s, ActionState a, string pid, int k)
        {
            if (k < a.CookTargetItems.Count && FindItem(s, a.CookTargetItems[k]) is ItemInstance t) return ItemName(t.ItemId);
            var id = pid.Split('#')[0];
            return Config.Processes.FirstOrDefault(p => p.Id == id)?.Name ?? "";
        }

        /// <summary>只有一个 5 分钟原子事务、开始时就提交效果的行动（S01 §9）。</summary>
        public static bool IsSingleTransaction(ActionType t) => t == ActionType.Use || t == ActionType.Ignite || t == ActionType.Fuse;

        /// <summary>开工后不可中途取消的行动：B41c2 开工 5 分钟锁定（S01 Q506、Q516），以及原本就不可取消的单段事务与潜行接近／躲避。</summary>
        public static bool NotCancellable(ActionState a) => ExitLocked(a);

        private static bool IsFixedDuration(ActionType t) =>
            t == ActionType.Wait || t == ActionType.Rest || t == ActionType.Sleep || t == ActionType.Bypass || t == ActionType.Extract || IsSingleTransaction(t);

        /// <summary>
        /// 当前行动（子行动优先）的中央推进数据；没有行动为 null。固定时长按未发生时长；工作按剩余工作量与当前/已知未来倍率逐段模拟（预计）；
        /// 等待烹饪按绑定目标依赖与并行取最晚（预计），燃料不足时 RemainingMinutes 为 null 并写 StopNote。只读。
        /// </summary>
        public ActionProgressInfo? ActionProgress(GameState s)
        {
            var a = s.Sub ?? s.Main;
            if (a == null) return null;
            var info = new ActionProgressInfo
            {
                ActionId = a.ActionId, Type = a.Type, Label = a.Label, IsSub = a.IsSub,
                Paused = !a.IsSub && a.Status == ActionStatus.Paused,
                PauseText = !a.IsSub && a.Status == ActionStatus.Paused ? PauseText(s, a) : null,
                DialogueWaiting = DialogueLocked(s),
                ElapsedMinutes = a.ElapsedMinutes,
                LabelNote = LegacyExploreNoteFor(a),
            };
            if (a.Type == ActionType.WaitCook)
            {
                FillCookProgress(s, a, info);
            }
            else if (IsFixedDuration(a.Type))
            {
                info.RemainingMinutes = Math.Max(0, a.PlannedMinutes - a.ElapsedMinutes);
                info.PlannedMinutes = a.PlannedMinutes;
                info.Fraction = a.PlannedMinutes <= 0 ? 0 : Math.Min(1, a.ElapsedMinutes / (double)a.PlannedMinutes);
            }
            else
            {
                var end = EstimateEndMinute(s);
                info.Estimated = true;
                info.RemainingMinutes = end.HasValue ? end.Value - s.GameMinute : (int?)null;
                info.Fraction = a.BaseWorkMinutes <= 0 ? 0 : Math.Min(1, (a.CarryReserved + a.WorkDone) / a.BaseWorkMinutes);
                // B57b（S09 Q982）：工地施工的中央条显示整座工程的累计进度（续建承接此前已完成工作量）
                if (SiteProgressOf(s, a) is double siteFrac) info.Fraction = siteFrac;
            }
            var why = ExitBlocked(s);
            // B41c2（S01 Q506、S14 Q506）：锁定行动没有退出入口（不是灰色按钮），说明固定「本次行动不可中途退出。」
            info.Locked = NotCancellable(a);
            info.Exit = why != null || info.Locked ? ExitKind.None : ExitKind.StopAtBoundary;
            var forfeit = info.Exit == ExitKind.StopAtBoundary ? ExitForfeitText(s, a) : null;
            if (info.Paused && info.Locked && !info.DialogueWaiting)
            {
                var v = LockedResume(s);
                if (v.Kind == LockedResumeKind.Temporary || v.Kind == LockedResumeKind.Permanent) info.ResumeNote = v.Reason;
                info.ResumeAborts = v.Kind == LockedResumeKind.Permanent;
            }
            // B41b（R05 Q472 第 6 条）：暂存的原工作只读摘要与撤退离地保留行动的原地点（界面文字见 B41e2）
            info.StashedLabel = s.StashedWork?.Label;
            var kept = s.StashedWork ?? (a.RetreatKept ? a : null);
            info.WorkPlace = kept != null ? WorkPlaceName(s, kept) : null;
            if (info.Paused && !info.Locked && ReferenceEquals(s.Main, a)) info.KeptResumeBlock = KeptWorkResumeBlock(s, a);
            info.ExitForfeits = forfeit != null;
            // B21：撤出不可取消（R03 D5.2、A10 §7“已经提交的撤出进程不可取消，UI 显示原因”）
            if (a.Type == ActionType.Extract && s.Expedition?.IsExtracting == true)
            {
                var e = s.Expedition;
                var next = e.ExtractRoute.SkipWhile(n => n != s.CurrentLocation).Skip(1).FirstOrDefault() ?? a.TargetId;
                // 试玩修复 M399：标题只写终点（长了会被截断），当前一段写在条下
                info.Label = $"撤出到{LocName(a.TargetId)}（不可取消）";
                info.StopNote = next == a.TargetId
                    ? $"现在：{LocName(s.CurrentLocation)}→{LocName(a.TargetId)}"
                    : $"现在：{LocName(s.CurrentLocation)}→{LocName(next)}→…→{LocName(a.TargetId)}";
            }
            info.ExitNote = info.Locked ? NoExitNote : why ?? forfeit ?? "在当前5分钟段结束处停止，已发生的消耗与收获保留";
            return info;
        }

        /// <summary>中途退出会作废成果的行动：退出后果短提示（与 Cancel 的实际结算一致，已耗时间不退）。其余行动返回 null。</summary>
        private string? ExitForfeitText(GameState s, ActionState a) => a.SiteId != null ? null   // B57b（S09 Q984 用户定）：施工退出省去施工专用预告
            : KeptExitApplies(s, a) ? KeptExitText(s, a, KeptSources(s, a), false) : a.Type switch
        {
            ActionType.Explore => "退出将放弃本次探索：探索度不变、不获得物资（已耗时间不退）",
            ActionType.Clear => "退出将放弃本次清理：不获得物资，已扣的1次清理机会不返还（已耗时间不退）",
            ActionType.Gather => $"退出将放弃本次{GatherVerbOf(a.TargetId)}：不获得产物（已耗时间不退）",
            ActionType.Survey => "退出将放弃本次遗迹勘整：不获得经验，不占今日次数（已耗时间不退）",
            // B51c1（S08 B51 Q771）：制作／建造／维修／现场修补／拆解／处理尸体退出预告按实际动作分句，与 Cancel 结果同源
            ActionType.Craft or ActionType.Build or ActionType.Repair or ActionType.Salvage or ActionType.Butcher =>
                PlainExitText(s, a, false, a.ReservedItemIds.Any(id => FindItem(s, id) is ItemInstance ri && ri.ReservedBy == a.ActionId)),
            ActionType.Travel => $"退出将留在{LocName(a.SourceLocation)}（已走的时间与消耗不退）",
            _ => null,
        };

        private string PauseText(GameState s, ActionState a) => a.PauseReason switch
        {
            PauseReason.FireOut => "火堆熄灭",
            PauseReason.StatZero when a.PauseStat.HasValue => AlertText(a.PauseStat.Value, true),
            PauseReason.StatAlert when a.PauseStat.HasValue => AlertText(a.PauseStat.Value, false),
            PauseReason.EnemyApproach => a.PauseNote ?? EnemyApproachPauseNote(null),   // B41b（Q444、Q470）：开战瞬间快照
            PauseReason.ExploreEncounter => ExploreEncounterPauseNote,   // BM5c（逐字稿 Q621）
            PauseReason.Dying => a.PauseNote ?? "已暂停",   // B47a2（逐字稿 Q673「暂停原因」）：“{人物}进入濒死状态”，人物取暂停时快照
            _ => "已暂停",
        };

        private string? ExitBlocked(GameState s)
        {
            if (s.Progress.Dead) return "角色已死亡";
            if (DialogueLocked(s)) return "对话中，时间未推进；读完对话后才能退出";
            if (s.Battle != null) return "战斗中不能退出：请用撤退或战斗指令";
            if (s.Sub == null && s.Main == null) return "没有进行中的行动";
            if ((s.Sub ?? s.Main)!.Type == ActionType.Extract) return "撤出已经开始，不能取消：会一直走到外部入口（途中不能吃喝、用药或休息）";
            return null;
        }

        /// <summary>
        /// 中央条“退出”（S01 §9）：内核每次推进都是完整的 5 分钟原子段，所以收到请求时总在段边界——立即停止调度后续段，
        /// 未发生的时长/工作不结算、按各玩法释放预留；已提交的时间、消耗、收获不回滚。子行动退出后回原主行动暂停态（父行动不解除占用）。
        /// B41c2（S01 Q506 第 3 条）：开工 5 分钟锁定的行动（含点火、自用、融合与潜行接近／躲避）旧请求一律拒绝「该行动不可中途取消」，
        /// 不返料、不清行动、不推进额外时间。对话中、战斗中、死亡后拒绝。
        /// </summary>
        public ActionResult RequestExit(GameState s)
        {
            var why = ExitBlocked(s);
            if (why != null) return ActionResult.Fail(why);
            return Cancel(s);
        }
    }
}
