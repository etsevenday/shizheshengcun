using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    public sealed partial class GameEngine
    {
        /// <summary>一个 5 分钟段开始时确定的全部变化率（每小时）。</summary>
        public sealed class SegmentContext
        {
            public RateBlock Rates = new RateBlock();
            /// <summary>本段健康净速率（负项合计 + 自然恢复），预估与说明用；真实结算按下面两项分开提交（B47a1，R09 §3.2）。</summary>
            public double HealthPerHour;
            /// <summary>本段健康负项小时率合计（≤0：饥饿、缺水、缺乏睡眠、体力透支等），每段合成该人一次身体损伤事件（R09 §3.2）。</summary>
            public double HealthLossPerHour;
            /// <summary>本段自然健康恢复小时率（≥0）：只给负项事件后仍正常存活的人；段首已濒死为 0（R09 §5）。</summary>
            public double HealthRecoveryPerHour;
            public double Factor = 1;
            public bool IsWork;
            public bool Sheltered;
            public string DamageCause = "";
            /// <summary>
            /// B52b（R09 Q732）：本段本人真实贡献正伤的原因（小时率确为负才列，按饥饿、缺水、缺乏睡眠、体力透支原序）；
            /// 只用于生命特写标题（一个原名、多个“多原因伤害：{原因清单}”），不改伤害、死因与意志判定次数。
            /// </summary>
            public List<string> DamageCauses = new List<string>();
            public List<string> FactorReasons = new List<string>();
            /// <summary>本段角色在做什么（免疫的睡眠/休息加成按它判断）；战斗与无行动为 null。</summary>
            public ActionType? ActionType;
        }

        private static string RateKey(ActionType t) => t switch
        {
            ActionType.Travel => "travel",
            ActionType.Explore => "explore",
            ActionType.Gather => "gather",
            ActionType.Clear => "clear",
            ActionType.Craft => "craft",
            ActionType.Build => "build",
            ActionType.Ignite => "ignite",
            ActionType.Use => "use",
            ActionType.Rest => "rest",
            ActionType.Butcher => "butcher",
            ActionType.Repair => "repair",
            ActionType.Salvage => "salvage",
            ActionType.Survey => "gather",   // 遗迹勘整按正常搜集身体费率（Q55）
            _ => "wait",
        };

        /// <summary>按段首状态计算主角本段速率、工作倍率、归零伤害与自然恢复（求生案 01/02/04/05）。</summary>
        public SegmentContext ComputeSegment(GameState s, ActionState a) => ComputeSegment(s, a, s.Player);

        /// <summary>按某角色的段首状态计算本段速率（R08 §2：各角色身体各自结算；同行者的行动类型见 CompanionAction）。</summary>
        public SegmentContext ComputeSegment(GameState s, ActionState a, ActorState actor) => ComputeSegment(s, a, actor, s.Ground);

        /// <summary>
        /// 按角色实际所在地点 loc 的已完工设施计算本段速率（Q90 PTY-Q90d、S09 本轮章：主角、同行者、候补同一设施判定；
        /// 候补用营区地点，主角与同行者用当前地点）。设施按段首状态，本段末完工的下一段才生效。
        /// </summary>
        public SegmentContext ComputeSegment(GameState s, ActionState a, ActorState actor, string loc)
        {
            var ctx = new SegmentContext();
            var st = actor.Stats;
            if (a.Type == ActionType.Extract) return ExtractSegment(s, actor, ctx);   // B21：撤出段（固定包已含五项负率）
            // B17：loc 是角色所在区（place）——外部区为地点 ID，安全屋屋内为屋内地面 owner
            var inside = !_locs.ContainsKey(loc);
            var locCfg = _locs[inside ? LocationOfPlace(loc) : loc];
            var fac = FacOf(s, loc) ?? s.Locations[locCfg.Id].Facility;
            var c = Config;

            // B17：野营遮雨布只把睡眠条件变为遮蔽（A07 X1.6），休息不算
            ctx.Sheltered = !a.ForceOutdoor && (a.Type == ActionType.Sleep ? SleepSheltered(s, loc) : IsSheltered(s, loc));
            // B16 fixed_wait：固定等待的处理不算工作（身体按等待、不吃工作倍率、0 体力不按工作扣血）
            ctx.IsWork = a.IsWorkType && !a.FixedWait;
            ctx.ActionType = a.Type;

            string key;
            if (a.Type == ActionType.Sleep) key = ctx.Sheltered ? "sleep_sheltered" : "sleep_exposed";
            else
            {
                var raw = RateKey(a.FixedWait ? ActionType.Wait : a.Type);
                key = c.Actions.RateAliases.TryGetValue(raw, out var alias) ? alias : raw;
            }
            ctx.Rates = c.HourlyRates[key].Copy();

            // 棚/安全屋休息精神额外 +2/小时（S09 X2.7 复用旧营地棚效果）：营地外部已建棚，或已完工安全屋屋内
            if (a.Type == ActionType.Rest && !a.ForceOutdoor && (inside ? ctx.Sheltered : locCfg.CanBuildShelter && fac.ShelterBuilt))
                ctx.Rates.Morale += c.FacilityEffects.ShelteredCampRestMoralePerHour;
            if (a.Type == ActionType.Sleep && ctx.Sheltered && fac.BedBuilt)
                ctx.Rates.Energy += c.FacilityEffects.BedExtraSleepEnergyPerHour;
            // 装备求生效果（R16、A05 §2/§4，B4 H3）：负小时率缩放（下限×0.75），正恢复先加算，之后才受精神低于阈值折半
            ApplyGearRates(s, actor, a, ctx);
            if ((a.Type == ActionType.Rest || a.Type == ActionType.Sleep) && ctx.Rates.Energy > 0
                && c.Thresholds["morale"].IsBelow(st.Morale))
                ctx.Rates.Energy *= c.FacilityEffects.LowMoraleEnergyRecoveryFactor;
            if (actor.DiarrheaUntil.HasValue && actor.DiarrheaUntil.Value > s.GameMinute)
                ctx.Rates.Hydration += c.ItemActions.DiarrheaExtraHydrationPerHour;

            // 归零伤害：段首为0才计（求生案 02 统一伤害计算）
            var hr = c.HealthRules;
            var causes = new List<string>();
            double health = 0;
            if (st.Satiety <= 0) { health += hr.ZeroSatietyPerHour; causes.Add("饥饿"); }
            if (st.Hydration <= 0) { health += hr.ZeroHydrationPerHour; causes.Add("缺水"); }
            if (st.Wakefulness <= 0) { health += hr.ZeroWakefulnessPerHour; causes.Add("缺乏睡眠"); }
            if (st.Energy <= 0 && ctx.IsWork) { health += hr.ZeroEnergyWhileWorkingPerHour; causes.Add("体力透支"); }
            if (causes.Count > 0) ctx.DamageCause = causes[0];
            ctx.DamageCauses = RealDamageCauses(causes, hr.ZeroSatietyPerHour, hr.ZeroHydrationPerHour, hr.ZeroWakefulnessPerHour, hr.ZeroEnergyWhileWorkingPerHour);
            ctx.HealthLossPerHour = health;

            // 自然恢复：休息或睡眠、遮蔽、段首饱食与水分≥40、精神≥20（求生案 04）；B47a1（R09 §5、S13 Q616）：段首濒死者自然恢复为 0，不累存
            if ((a.Type == ActionType.Rest || a.Type == ActionType.Sleep) && ctx.Sheltered
                && st.Satiety >= hr.RecoveryMinSatiety && st.Hydration >= hr.RecoveryMinHydration
                && st.Morale >= hr.RecoveryMinMorale && !IsDying(s, actor))
                ctx.HealthRecoveryPerHour = hr.ShelteredRestRecoveryPerHour;
            ctx.HealthPerHour = health + ctx.HealthRecoveryPerHour;

            if (ctx.IsWork)
            {
                // Q61：新规则装备/节点倍率已在开工时乘进需求工作量，段内只按 S01 倍率 M 推进；旧在途动作照旧逐段乘装备倍率
                ctx.Factor = a.RuleVersion >= WorkRuleVersion
                    ? TimeFactor(s, actor, a.Type, ctx.FactorReasons)
                    : WorkFactor(s, actor, a.Type, ctx.FactorReasons, a.TargetId);
            }
            return ctx;
        }

        /// <summary>
        /// 执行者以外的同行者本段按什么行动计速率（R08 §2“S01统一一名执行者，其他同行wait，移动全员travel，休息睡眠同计划各自条件”）。
        /// </summary>
        public static ActionState CompanionAction(ActionState a)
        {
            var c = a.Clone();
            if (a.Type != ActionType.Travel && a.Type != ActionType.Rest && a.Type != ActionType.Sleep && a.Type != ActionType.Extract) c.Type = ActionType.Wait;
            return c;
        }

        /// <summary>M = min(上限, 夜间×负重×低体力)（主角）。</summary>
        public double WorkFactor(GameState s, ActionType type, List<string>? reasons = null, string? targetId = null, bool qualifiedTool = false, string? toolItemId = null) =>
            WorkFactor(s, s.Player, type, reasons, targetId, qualifiedTool, toolItemId);

        /// <summary>
        /// M = min(上限, 夜间×负重×低体力)。移动始终视为无照明；其他工作在火堆燃烧的地点不吃夜间系数。负重与体力按该角色本人。
        /// 再乘装备的求生工作量倍率（B4：A05 §4 末段“求生同类工作量合成下限×0.70，后乘现行S01工作倍率”，等价于基础工作量先乘装备倍率）。
        /// </summary>
        public double WorkFactor(GameState s, ActorState actor, ActionType type, List<string>? reasons = null, string? targetId = null, bool qualifiedTool = false, string? toolItemId = null) =>
            TimeFactor(s, actor, type, reasons) * GearWorkFactor(s, actor.Id, type, targetId, reasons, qualifiedTool, toolItemId);

        /// <summary>
        /// S01 时间倍率 M = min(上限, 夜间×负重×低体力)（不含装备与熟练节点的工作量倍率）。
        /// 多人移动（S01 多角色段、TX01，B8）：主角带队移动时取同行者里最大（最慢）的倍率，原因写最慢的人。
        /// </summary>
        public double TimeFactor(GameState s, ActorState actor, ActionType type, List<string>? reasons = null)
        {
            if (type == ActionType.Travel && actor.IsPlayer && s.Party.Count > 1)
            {
                var best = actor;
                var bestF = TimeFactorOf(s, actor, type, null);
                foreach (var other in s.PartyActors.Where(a => !a.IsPlayer))
                {
                    var f = TimeFactorOf(s, other, type, null);
                    if (f > bestF + 1e-12) { best = other; bestF = f; }
                }
                var own = new List<string>();
                var res = TimeFactorOf(s, best, type, own);
                if (reasons != null)
                {
                    if (!best.IsPlayer) reasons.Add($"按最慢的同行者{ActorLabel(best)}");
                    reasons.AddRange(own);
                }
                return res;
            }
            return TimeFactorOf(s, actor, type, reasons);
        }

        private double TimeFactorOf(GameState s, ActorState actor, ActionType type, List<string>? reasons)
        {
            var c = Config.WorkFactors;
            double f = 1;
            var night = !IsDaylight(s.GameMinute);
            // B57a（Q981“原用于判断所在区有无可用火源的效果仍按有无判定”）：区内任一座燃烧即有照明
            var lit = type != ActionType.Travel && (FacOf(s, s.Ground) == null ? s.Locations[s.CurrentLocation].Facility.FireLit : AnyFireLitAt(s, s.Ground));
            if (night && !lit)
            {
                f *= c.Night;
                reasons?.Add($"夜间无照明 ×{c.Night}");
            }
            if (CarriedGramsOf(s, actor.Id) > Config.Carry.SoftGrams)
            {
                f *= c.Overweight;
                reasons?.Add($"负重超过{Config.Carry.SoftGrams / 1000}公斤 ×{c.Overweight}");
            }
            if (Config.Thresholds["energy"].IsBelow(actor.Stats.Energy))
            {
                f *= c.LowEnergy;
                reasons?.Add($"体力低于{Fmt.T(Config.Thresholds["energy"].Value)} ×{c.LowEnergy}");
            }
            if (f > c.Cap)
            {
                f = c.Cap;
                reasons?.Add($"倍率封顶 {c.Cap}");
            }
            return f;
        }

        /// <summary>
        /// 推进一个 5 分钟段（求生案 06 每个5分钟段）：先做一次世界 tick（WorldTick），再累积主行动进度与提交结果。
        /// 战斗中与敌踪待选时不经这里推进；B52a（R03 Q735）起战斗轮末与收束也不再调用 WorldTick，实际战斗中世界时间冻结。
        /// </summary>
        public SegmentResult Advance(GameState s)
        {
            if (s.Progress.Dead) return new SegmentResult(SegmentStatus.Dead);
            // 对白安全边界（S01 §8）：上一段已完整提交并存档；有未读对话时本段不开始，原行动/进度/预留原样保留
            if (DialogueLocked(s)) return new SegmentResult(SegmentStatus.Dialogue);
            if (InCombatFlow(s)) return new SegmentResult(SegmentStatus.Idle);
            var a = s.Sub ?? s.Main;
            if (a == null) return new SegmentResult(SegmentStatus.Idle);
            if (!a.IsSub && a.Status == ActionStatus.Paused) return new SegmentResult(SegmentStatus.Paused);

            // 0. 段前持续条件：原料腐败（烧水、烤制、水煮已是设施自动进程，熄火不再暂停角色行动）
            if ((a.Type == ActionType.Craft || a.Type == ActionType.Build || a.Type == ActionType.Butcher) && AnyReservedSpoiled(s, a))
            {
                AbortSpoiled(s, a);
                SubstituteIntroBoundary(s);   // 这两处段前中止不走段末 UpdateFlags，行动锁放开也要重验待补播（Q243）
                return new SegmentResult(SegmentStatus.Aborted);
            }
            // 等待烹饪：火堆不能给这一段完整供热就停止，不 tick（S11 §9、开发假设 A8）
            if (CookWaitStoppedBeforeSegment(s, a))
            {
                SubstituteIntroBoundary(s);
                return new SegmentResult(SegmentStatus.Aborted);
            }

            // 1–3. 段首计算角色本段速率，再做一次世界 tick（身体、燃料、设施、免疫、病毒、终局、刷新）
            s.DyingEntries = new List<string>();   // B47a2（Q673）：本段真实进入濒死者，段末提醒边界读
            var ctx = ComputeSegment(s, a);
            var companion = CompanionAction(a);
            if (!WorldTick(s, actor => actor.IsPlayer ? ctx : ComputeSegment(s, companion, actor), a, false)) return new SegmentResult(SegmentStatus.Dead);
            // B41c（Q508）：练习者在本段世界 tick 里死亡，这次练习已收束，本段不再累计
            if (IsStealthPractice(a) && !ReferenceEquals(s.Main, a)) { UpdateFlags(s); return new SegmentResult(SegmentStatus.Aborted); }

            // 4. 累积进度
            bool done;
            SegmentStatus? cookEnded = null;
            if (a.IsWorkType)
            {
                a.WorkDone += Tick / ctx.Factor;
                a.ElapsedMinutes += Tick;
                if (a.SiteId != null) SyncSiteWork(s, a);   // B57b（Q935）：进度逐段写回工地（退出、读档都保留）
                // Q61：原锁余额 C + 本次已做工作 ≥ 需求工作量即完成（旧在途动作 C=0）；每次至少推进一个真实 5 分钟段
                done = a.CarryReserved + a.WorkDone >= a.BaseWorkMinutes - Eps;
            }
            else if (a.Type == ActionType.WaitCook)
            {
                a.ElapsedMinutes += Tick;
                if (CookWaitAfterSegment(s, a, out var cooked)) cookEnded = cooked ? SegmentStatus.Completed : SegmentStatus.Aborted;
                done = cookEnded != null;
            }
            else
            {
                a.ElapsedMinutes += Tick;
                done = a.ElapsedMinutes >= a.PlannedMinutes;
            }
            if (a.Type == ActionType.Sleep) { s.Progress.Flags.Add("sleptOnce"); NoteSleepSegment(s, Tick); }
            if (a.Type == ActionType.Extract && !done) ExtractStep(s, a);   // B21-8：过完一条返程边才更新所在地点

            var status = SegmentStatus.Running;
            if (cookEnded != null) status = cookEnded.Value;
            else if (done)
            {
                // 5. 提交结果（含末尾环境伤害）；探索/清理先提交原产物，再按密度检查随机接敌（v0.6 §15）
                var ok = Complete(s, a);
                if (ok) SettleCarry(s, a); else RestoreCarry(s, a);
                if (s.Progress.Dead) return new SegmentResult(SegmentStatus.Dead);
                status = ok ? SegmentStatus.Completed : SegmentStatus.Aborted;
                // BM5c（R05 Q605 §2—§3）：探索的唯一随机检查落在实际完成边界（含旧开工规则的在办探索）时成果先交、再检查；清理仍原完成后成组卡
                if (ok && a.Type == ActionType.Explore) ExploreEncounterCheck(s, a, true);
                else if (ok) CheckRandomEncounter(s, a);
            }
            // BM5c（R05 Q605 §2）：未完成的新规则探索在第 K 个实际探索段完整提交后检查一次；命中则本段后暂停、直接被动入战
            else if (ExploreCheckDueMidway(a)) ExploreEncounterCheck(s, a, false);

            // B41b（R05 Q416、Q467、Q470）：段提交后的敌踪接近边界——抽首次可操作现身的接近时间；已到期且边界合法的卡开战，
            // 正在进行的可暂停多段主行动先暂停（在阈值提醒之前：同段的状态提醒照常写提醒日志，但不再重复一条状态造成的「已暂停」）
            EnemyApproachBoundary(s);

            // 6. 阈值提醒
            if (CheckAlerts(s, a, done) && status == SegmentStatus.Running)
                status = SegmentStatus.Paused;
            if (status == SegmentStatus.Running && !a.IsSub && a.Status == ActionStatus.Paused) status = SegmentStatus.Paused;

            // B13：七日检查退役（S15 §7），不再弹七日成功窗；序章边界在 UpdateFlags 末尾
            UpdateFlags(s);
            return new SegmentResult(status);
        }

        /// <summary>
        /// 单段世界 tick（v0.6 §16 建议顺序）：段首快照 → 身体/燃料/药物时间/免疫/病毒 → 终局判定 → 自然治愈 →
        /// 清理及资源恢复 → 设施加工提交（死亡先于本段未提交产物）→ 敌人刷新/巡游。只由战外 5 分钟段调用（B52a 起战斗不再调用），每段只结算一次。
        /// 多角色（R08 §2、COMP04，开发计划 v0.9 B3 H10）：世界部分（时间、燃料、设施、清理、刷新）每段只推进一次；
        /// 身体部分对 Party 每人各结算一次（ApplyRates/TickBody/终局/自然治愈），速率由 ctxOf 按各自段首状态给出。只有主角时与单人版逐段一致。
        /// 返回 false 表示本段主角死亡或尸变（已锁局）。
        /// </summary>
        private bool WorldTick(GameState s, Func<ActorState, SegmentContext> ctxOf, ActionState? running, bool battle)
        {
            // BM8（R09 Q699）：本段生命态日志统一记已提交段末分钟 E（只换记录时间来源，真实时钟与结算顺序不动）
            var prevLifeMinute = s.LifeLogMinute;
            s.LifeLogMinute = s.GameMinute + Tick;
            try { return WorldTickCore(s, ctxOf, running, battle); }
            finally { s.LifeLogMinute = prevLifeMinute; }
        }

        private bool WorldTickCore(GameState s, Func<ActorState, SegmentContext> ctxOf, ActionState? running, bool battle)
        {
            var party = s.PartyActors.ToList();
            var ctxs = party.Select(ctxOf).ToList();
            // 候补（B8，R08 §3、A11 §5.3；Q90/B8c）：同一世界 tick 里按自主 rest/sleep 与营区实际设施各结算一次（B52a 起战斗中世界冻结，不结算）
            var reserves = ReserveActors(s);
            var rctxs = reserves.Select(a => ReserveSegment(s, a)).ToList();
            // 段首：火堆加工资格与身体快照（免疫、病毒按段首状态计算）
            SyncFacilities(s);
            var snap = SnapshotFacilities(s, running);
            var starts = party.Select(actor => TickStart.Capture(s, actor)).ToList();
            var rstarts = reserves.Select(actor => TickStart.Capture(s, actor)).ToList();

            // 身体变化（每小时速率 × 5/60），按项上限夹紧；B47a1（R09 §3.2）：健康负项合成一次身体损伤事件先提交并判生死，之后只给仍正常者自然恢复
            for (var k = 0; k < party.Count; k++) ApplyRates(s, party[k], ctxs[k]);
            // 候补（Q90）：先结算该段 rest/sleep 自然变化，再加公共 N/W/M 补给增量（每项只补到 80、高值不截降、不生成任何物品）
            for (var k = 0; k < reserves.Count; k++)
            {
                ApplyRates(s, reserves[k], rctxs[k]);
                if (!IsDead(s, reserves[k])) ApplyReserveCare(reserves[k]);
            }

            s.GameMinute += Tick;
            s.SegmentCount++;
            BurnFires(s);
            // B47a1：本段已确实死亡的人不再结算免疫、病毒与出血（R09 §3.1 确死后不再给死者执行后续反应／新状态）
            for (var k = 0; k < party.Count; k++) if (!IsDead(s, party[k])) TickBody(s, party[k], starts[k], ctxs[k], battle);
            for (var k = 0; k < reserves.Count; k++) if (!IsDead(s, reserves[k])) TickBody(s, reserves[k], rstarts[k], rctxs[k], false);

            // 终局：本段确实死亡（致死抵抗失败）先于尸变，二者都先于自然治愈与本段未提交的设施产物；B47a1（R09 §2）：健康 0 的濒死者仍是活人
            for (var k = 0; k < party.Count; k++)
            {
                var actor = party[k];
                if (IsDead(s, actor))
                {
                    if (actor.IsPlayer) { Kill(s, s.Progress.LastDamageCause); return false; }
                    CompanionDown(s, actor, string.IsNullOrEmpty(ctxs[k].DamageCause) ? "伤势过重" : ctxs[k].DamageCause);
                    continue;
                }
                if (Zombified(actor))
                {
                    // B47a3（R09 Q682、Q684）：预估副本不在副本里尸变／离队提前截止计划，只记本人病毒已到上限的风险
                    if (s.SimCopy) { s.SimProbe?.Virus.Add(actor.Id); continue; }
                    if (actor.IsPlayer) { Zombify(s); return false; }
                    NoteZombieLife(s, actor);   // B52b（R09 Q732）：尸变生命镜头（离队前记地点）
                    CompanionDown(s, actor, ZombifiedCause);
                }
            }
            for (var k = 0; k < party.Count; k++)
                if (s.Party.Contains(party[k].Id)) TickNaturalCure(s, party[k], starts[k]);
            // 候补终局（到达死亡条件立即判死，同段不靠自然恢复复活）→ 自然治愈 → 红线提示（不暂停主行动）
            for (var k = 0; k < reserves.Count; k++)
            {
                var actor = reserves[k];
                if (IsDead(s, actor)) { CompanionDown(s, actor, string.IsNullOrEmpty(rctxs[k].DamageCause) ? "伤势过重" : rctxs[k].DamageCause); continue; }
                if (Zombified(actor)) { if (!s.SimCopy) { NoteZombieLife(s, actor); CompanionDown(s, actor, ZombifiedCause); } continue; }   // B52b（Q732）
                TickNaturalCure(s, actor, rstarts[k]);
                ReserveRedLines(s, actor);
            }

            UpdateAllClearCharges(s);
            if (s.GameMinute % Clock.MinutesPerDay == 0) NewDay(s);
            RecruitTick(s);   // B19：周期交界换批（死亡已优先判过；在办登记的候选与名额随事务保留）

            // 设施自动加工：按段首快照给合格目标 +5 受热分钟，达标即原地转化；不替换、不暂停角色主行动
            AdvanceFacilities(s, snap);
            AdvanceStationBatches(s);   // B17：陶窑、固定净水台的被动批次（同一世界时钟，离开也继续）
            AdvancePurifyBatches(s);   // B61a2b（Q1127）：净水片批次跟随容器按世界时间到点
            AdvanceDrying(s);   // B22c（Q170）：晾制架八位被动晾制（同一世界时钟，离开也继续）
            // BM5b2（Q610）：本段受热保护／熟成与晾制失败都结算后，再把本段截止已到、未受保护的物品转为腐败物
            ConvertDueSpoilage(s);
            if (!battle) TickCardTimers(s);   // B41b（R05 Q416）：同地同区非战斗段扣敌踪接近余量（巡游前，按本段在场的卡）
            TickWorldEnemies(s);
            return true;
        }

        /// <summary>
        /// 一个角色本段的六项状态变化（每小时速率 × 5/60，按项上限夹紧）；主角记最近伤害原因。
        /// B47a1（R09 §3.2、Q616-A04）：健康负项小时率合计 × 5/60 是该人本段一次“身体损伤”事件（不按原因个数多判），走统一受伤入口先提交生死；
        /// 自然正恢复不与负项相抵，只在该事件后仍正常存活时才加（已濒死或本段刚进入濒死为 0）。
        /// </summary>
        private void ApplyRates(GameState s, ActorState actor, SegmentContext ctx)
        {
            if (IsDead(s, actor)) return;
            var h = Tick / 60.0;
            var st = actor.Stats;
            st.Add(StatId.Satiety, ctx.Rates.Satiety * h);
            st.Add(StatId.Hydration, ctx.Rates.Hydration * h);
            st.Add(StatId.Energy, ctx.Rates.Energy * h);
            st.Add(StatId.Wakefulness, ctx.Rates.Wakefulness * h);
            st.Add(StatId.Morale, ctx.Rates.Morale * h);
            if (actor.IsPlayer && !string.IsNullOrEmpty(ctx.DamageCause)) s.Progress.LastDamageCause = ctx.DamageCause;
            var loss = -ctx.HealthLossPerHour * h;
            // B47b（R09 Q691）：只有一个原因时生命特写标题用该原因；B52b（Q732）：多个真实原因合成的一次身体损伤标题“多原因伤害：{原因清单}”
            if (loss > 0)
                using (LifeCause(DamageLifeTitle(ctx.DamageCauses)))
                    DamageActor(s, actor, loss);
            if (ctx.HealthRecoveryPerHour > 0 && LifeOf(s, actor) == LifeState.Normal) st.Add(StatId.Health, ctx.HealthRecoveryPerHour * h);
        }

        /// <summary>
        /// 队友（同行或候补）健康归零或尸变（R08 §4、A11 §8，B8）：永久退出可控名册（名称、技能与死亡记录保留），离开同行与预设、
        /// 战斗中清出号位（不压紧）；穿戴与随身一次原子迁到死亡地点的遗物容器（owner 唯一、保质/耐久不变）。容量 C 不降。主角不走这里。
        /// </summary>
        /// <param name="inBattle">战斗中同行者战死（B38b Q284：即时提醒改“{人物}已战死（{原因}）”，位置与次数不变）。</param>
        /// <returns>实际迁进遗物容器的件数。</returns>
        private int CompanionDown(GameState s, ActorState actor, string cause, bool inBattle = false)
        {
            if (actor.IsPlayer) return 0;
            if (cause != ZombifiedCause) actor.Stats.Health = 0;
            actor.Dead = true;   // B47a1（R09 §2）：确实死亡
            var wasActive = s.Party.Contains(actor.Id);
            // 候补死在营区公共居所（Q89：迁址前为替身地点）；B22g（Q183 death）：驻屋候补死在该安全屋屋内，遗物保留实际屋内
            var houseOf = wasActive ? null : RosterOf(s, actor.Id)?.ReserveSafehouse;
            var where = wasActive ? (s.Battle?.LocationId ?? s.CurrentLocation) : houseOf ?? HubLocation(s);
            s.Party.Remove(actor.Id);
            RepairFormation(s);   // Q86：只清死者那一格，其余槽与空位不动
            s.FormationVersion++;
            if (s.Battle != null)
            {
                var b = s.Battle;
                for (var k = 0; k < b.Allies.Count; k++) if (b.Allies[k] == actor.Id) b.Allies[k] = "";
                while (b.Allies.Count > 0 && string.IsNullOrEmpty(b.Allies[b.Allies.Count - 1])) b.Allies.RemoveAt(b.Allies.Count - 1);
            }
            if (RosterOf(s, actor.Id) is RosterEntry r && !r.Dead)
            {
                r.Dead = true;
                r.DeathMinute = s.GameMinute;
                r.DeathLocation = where;
                r.DeathCause = cause;
            }
            var moved = MoveToRemains(s, actor, where, cause, wasActive ? s.Battle?.BattleId : null, !wasActive && houseOf == null, houseOf != null ? SafehouseZone : null);
            var whereName = houseOf != null ? $"{SafehouseName(s, houseOf)}屋内" : LocName(where);
            // B47a2（Q689）：世界中的队友死亡主结果前接“{人物}未能抵抗致死。”（战斗中的战死由 AllyDownInBattle 在战报主结果前接，原即时提醒不再弹前缀）
            var failed = TakeFailedResistPrefix(actor, ActorLabel(actor));
            // BM8（R09 Q699）：世界段内（含前接的致死抵抗失败前缀，同一条）记该段末分钟 E；段外（战斗 0 时间出手等）仍当前分钟
            Emit(s, GameEventKind.Alert, inBattle && wasActive ? $"{ActorLabel(actor)}已战死（{cause}）"
                : failed + $"{ActorLabel(actor)}死了（{cause}）" + (moved > 0 ? $"，遗物留在{whereName}。" : "。"), at: s.LifeLogMinute);
            AfterSquadLeave(s, actor.Id);   // B41c：队长回退、练习潜行收束（先写原死亡结果再追加）
            return moved;
        }

        /// <summary>角色在文案里的称呼：主角为“你”，队友为名册名（B8）；没有名字的测试注入角色为“队友&lt;id&gt;”。</summary>
        public static string ActorLabel(ActorState actor) => actor.IsPlayer ? "你" : !string.IsNullOrEmpty(actor.Name) ? actor.Name : $"队友{actor.Id}";

        /// <summary>队友提示前缀（主角为空，保持单人版文案不变）。</summary>
        private static string ActorPrefix(ActorState actor) => actor.IsPlayer ? "" : $"{ActorLabel(actor)}：";

        /// <summary>段首快照：免疫、病毒、出血按它计算（v0.6 §08“每5分钟读取段首状态”）。</summary>
        private sealed class TickStart
        {
            public int Minute;
            public Stats Stats = new Stats();
            public double Immunity;
            public bool Infected;
            public bool Diarrhea;
            public bool AntibioticActive;

            public static TickStart Capture(GameState s, ActorState actor) => new TickStart
            {
                Minute = s.GameMinute,
                Stats = actor.Stats.Clone(),
                Immunity = actor.Body.Immunity,
                Infected = actor.Body.Infected,
                Diarrhea = actor.DiarrheaUntil.HasValue && actor.DiarrheaUntil.Value > s.GameMinute,
                AntibioticActive = actor.Body.AntibioticUntil.HasValue && actor.Body.AntibioticUntil.Value > s.GameMinute,
            };
        }

        private void Pause(GameState s, ActionState a, PauseReason reason, StatId? stat, string text)
        {
            a.Status = ActionStatus.Paused;
            a.PauseReason = reason;
            a.PauseStat = stat;
            Emit(s, GameEventKind.ActionPaused, text, stat);
        }

        private void BurnFires(GameState s)
        {
            // B57a（Q981）：逐座燃烧（同区多座各自扣燃料、各自熄灭）
            foreach (var fr in AllFires(s).ToList())
            {
                var (place, f) = (fr.Place, fr.Fac);
                if (!f.FireLit) continue;
                f.FuelMinutes -= Tick;
                if (f.FuelMinutes <= 0)
                {
                    f.FuelMinutes = 0;
                    f.FireLit = false;
                    f.WentOut = true;
                    Emit(s, GameEventKind.FireOut, $"{LocName(place)}的火堆燃料耗尽，已熄灭。");
                }
            }
        }

        /// <summary>00:00 跨日：自然资源补充，补充上限按“可用+已预留”计算（搜集案 04/05）。</summary>
        private void NewDay(GameState s)
        {
            var day = s.GameMinute / Clock.MinutesPerDay;
            foreach (var r in Config.Resources)
            {
                var rs = s.Resources[r.NodeId];
                if (rs.LastRefillDay >= day) continue;
                rs.LastRefillDay = day;
                if (!r.Refills || !r.Cap.HasValue) continue;
                var avail = rs.Available ?? 0;
                rs.Available = Math.Min(r.Cap.Value - rs.Reserved, avail + r.DailyRefill);
                if (rs.Available < avail) rs.Available = avail;
            }
            Emit(s, GameEventKind.NewDay, $"第{Clock.Day(s.GameMinute)}日 00:00。自然资源已补充。");
        }

        private bool AnyReservedSpoiled(GameState s, ActionState a) =>
            a.ReservedItemIds.Any(id => s.Items.Any(i => i.InstanceId == id && IsSpoiled(s, i)));

        private void AbortSpoiled(GameState s, ActionState a)
        {
            if (a.SiteId != null && _recipes.TryGetValue(a.TargetId, out var siteRc))
            {
                // B57b（S09 Q980）：工地建造的材料不返地面，工地与进度保留；原因沿原“原料已腐败”
                SpoilWorkInputs(s, a.ReservedItemIds.ToList());
                FailSiteBuild(s, a, siteRc, "原料已腐败");
                return;
            }
            // BM5b2（Q610）：预留里到期的输入先静默转为腐败物（只这次真实腐败的部分），再按原规则返还当前地面
            var turned = SpoilWorkInputs(s, a.ReservedItemIds.ToList());
            Release(s, a, s.Ground, bySource: false);
            if (a.IsSub) s.Sub = null; else s.Main = null;
            Emit(s, GameEventKind.ActionAborted, $"{a.Label}中止：原料已腐败，预留物返还当前地面，未生成产物。" + (turned ? SpoiledWorkClause : ""));
        }

        /// <summary>提交行动结果。返回 false 表示在完成时刻因原料腐败而中止。</summary>
        private bool Complete(GameState s, ActionState a)
        {
            var here = s.CurrentLocation;
            switch (a.Type)
            {
                case ActionType.Travel:
                {
                    var from = s.CurrentLocation;
                    var walked = EdgeBetween(from, a.TargetId);
                    if (walked != null) s.TraveledEdges.Add(walked.Id);
                    // B22h（Q196 选 C）：记最近一次已完成的地点移动（普通主世界战斗撤退的来处只读它）
                    s.LastMove = new LastMoveRecord { From = from, To = a.TargetId, EdgeId = walked?.Id, Minute = s.GameMinute };
                    s.CurrentLocation = a.TargetId;
                    s.CurrentZone = ExteriorZone;   // B17：移动只从外部区出发、到达外部区
                    var mapNotes = new List<string>();
                    var revealed = Visit(s, a.TargetId, mapNotes);
                    ClearAction(s, a);
                    // B41b（R05 Q472 第 4 条）：先提交到达，再把暂存的原工作放回主行动位、仍暂停（在到达后的敌踪入战／对白触发前回填）
                    var keptWork = RestoreStashedWork(s);
                    var t = $"到达{LocName(a.TargetId)}（{AwardTravelXp(s, from, a.TargetId)}）。";
                    if (revealed.Count > 0) t += $"发现{string.Join("、", revealed.Select(id => _res[id].Name))}。";
                    foreach (var n in mapNotes) t += n + "。";
                    if (keptWork != null) t += StillPausedText(keptWork);
                    Emit(s, GameEventKind.ActionCompleted, t, null, revealed);
                    ExpeditionAfterArrive(s, a.TargetId);   // B21：维护来路轨迹；通关后离开地牢结束远征
                    NoteArrive(s, from, a.TargetId);   // B13：PRO14 往返、到达反应、出区抵达
                    // 首次 camp→field：落点并提交到达后，由保留游荡尸触发一次剧情首战（S15 §5、S02 §7）
                    TryStartTutorialBattle(s, a);
                    return true;
                }
                case ActionType.Explore:
                    return CompleteExplore(s, a);
                case ActionType.Clear:
                    return CompleteClear(s, a);
                case ActionType.Gather:
                    return CompleteGather(s, a);
                case ActionType.Craft:
                case ActionType.Build:
                case ActionType.Repair:
                {
                    if (AnyReservedSpoiled(s, a))
                    {
                        AbortSpoiled(s, a);
                        return false;
                    }
                    var rc = _recipes[a.TargetId];
                    var batch = Math.Max(1, a.BatchCount);
                    // B57b（S09 Q980）：工地完工终验没通过——工地、材料与累计进度保留，回未完工，无经验
                    if (a.SiteId != null && SiteCompleteBlocked(s, a, rc) is string siteFail)
                    {
                        FailSiteBuild(s, a, rc, siteFail);
                        return false;
                    }
                    // B51a（Q720 选 C）：口粮棒/应急恢复剂成品从真实完成起按自身保质，不再取原料最早截止（取代 B16 min_inputs）
                    // B17（Q107、S09 X2.4）：建造完工时重验地点与所在区，失败不扣料、不多建、不给经验，预留材料返回当前地面
                    if (a.SiteId == null && rc.FacilityResult != null && BuildSiteBlockedAtCompletion(s, rc) is string siteWhy)
                    {
                        // B54（S08 Q788）：原失败条件与当前地面返料不变，失败句换逐字稿 buildSiteFailure；BM11（Q882 用户新裁定）撤恢复保质短句
                        Release(s, a, s.Ground, bySource: false);
                        if (a.IsSub) s.Sub = null; else s.Main = null;
                        Emit(s, GameEventKind.ActionAborted, BuildSiteFailureText(s, rc.Name, siteWhy));
                        return true;
                    }
                    foreach (var id in a.ReservedItemIds) s.Items.RemoveAll(i => i.InstanceId == id);
                    a.ReservedItemIds.Clear();
                    ConsumeWaterHolds(s, a);   // B61a2a（Q1108／Q1177）：瓶壶只扣本单预留的毫升，容器留原处
                    ConsumeStationFuelHolds(s, a.ActionId);   // B35a2a（Q799）：本座燃料预留完成时一次核销
                    if (a.SiteId is int doneSite) RemoveSite(s, doneSite);   // B57b（Q980-02）：只核销本工地材料、移除这处工地
                    var made = new List<string>();
                    var intoFilter = false;
                    foreach (var kv in rc.Outputs)
                    {
                        // B61a2b（S10 Q1107）：滤芯处理脏水的净水进所选滤水器（FilterIntoVessel 已写好产物句时跳过）
                        if (FilterOutput(s, a, rc, kv.Key, kv.Value * batch) is string filtered) { made.Add(filtered); intoFilter = true; continue; }
                        // B61a2b（S10 B61a Q1053 撤水卡）：旧档在办的净水片／滤芯处理（无绑定滤水器）完成时，净水按同总量装成水瓶放在当前地面
                        if (GrantPackaged(s, kv.Key, kv.Value * batch, s.Ground, null) is string bottled) { made.Add(bottled); continue; }
                        // 制造产物按“普通制造”来源定品质（A05 §4：普通制造默认绿色1条，B4 H4）
                        var crafted = CreateItems(s, kv.Key, kv.Value * batch, s.Ground, false, null, Config.Equipment.CraftOrigin == "" ? null : Config.Equipment.CraftOrigin);
                        made.Add($"{ItemName(kv.Key)}+{kv.Value * batch}{QualitySuffix(crafted)}");
                    }
                    var patchOk = true;
                    if (rc.IsRepair && a.PatchInstanceId.HasValue)
                    {
                        // B22b（Q168）：品阶修补包一次性结算；目标或包不在时不改、不给经验
                        var (ok, patchText) = CompleteFieldPatch(s, a);
                        made.Add(patchText);
                        patchOk = ok;
                    }
                    else if (rc.IsRepair) made.Add(CompleteRepair(s, a));
                    // 有效制造按实际提交的配方次数发经验（v0.6 §03）；门类按开工快照（Q110：医疗台三材料给医疗、不双发制造；旧档在途为 null 按制造）
                    var xpSkill = a.XpSkill ?? Crafting;
                    if (patchOk) made.Add(CraftCompleteXp(s, a, rc, xpSkill, batch));
                    if (rc.FacilityResult != null) CommitFacility(s, rc);
                    NoteCraft(s, a, rc);   // B13 PRO10
                    ClearAction(s, a);
                    var text = rc.FacilityResult != null
                        ? $"{rc.Name.Replace("建", "").Replace("铺", "")}已完成（{made.Last()}）。"
                        : rc.IsRepair || intoFilter ? $"{string.Join("，", made)}。"   // B61a2b：净水存进滤水器，不说放在地面
                        : $"{string.Join("，", made)}；产物已放在{ZoneName(s, s.Ground)}地面。";
                    if (rc.FacilityResult != null && FacilityDoneText(s, rc) is string doneText) text = doneText + $"（{made.Last()}）";
                    if (rc.Id == "shelter") text = "遮蔽棚建成：营地可遮蔽睡眠，休息时额外恢复精神。";
                    if (rc.Id == "bed") text = $"床垫铺好：营地睡眠体力恢复每小时额外{Fmt.SignedT(Config.FacilityEffects.BedExtraSleepEnergyPerHour)}。";
                    Emit(s, GameEventKind.ActionCompleted, text, null, rc.Outputs.Keys);
                    return true;
                }
                case ActionType.Salvage:
                    return CompleteSalvage(s, a);
                case ActionType.Survey:
                    return CompleteSurvey(s, a);
                case ActionType.Extract:
                    return CompleteExtract(s, a);   // B21：撤出抵达父地点
                case ActionType.Sleep:
                    ClearAction(s, a);
                    Emit(s, GameEventKind.ActionCompleted, $"睡眠结束（{Clock.Duration(a.PlannedMinutes)}）。");
                    return true;
                case ActionType.Rest:
                    ClearAction(s, a);
                    if (a.TargetId.StartsWith(CityServicePrefix)) { CompleteCityRest(s, a); return true; }
                    Emit(s, GameEventKind.ActionCompleted, $"休息结束（{Clock.Duration(a.PlannedMinutes)}）。");
                    return true;
                case ActionType.Wait:
                    ClearAction(s, a);
                    if (a.TargetId == EscortRegistrationTarget) { CompleteEscortRegistration(s, a); return true; }
                    if (a.TargetId.StartsWith(RecruitTargetPrefix)) { CompleteRecruit(s, a); return true; }
                    if (a.TargetId.StartsWith(CityServicePrefix)) { CompleteCityService(s, a); return true; }
                    if (IsCampingTarget(a.TargetId)) { CompleteCamping(s, a); return true; }
                    if (IsStealthCheck(a) && a.Stealth != null) return CompleteStealthCheck(s, a);
                    if (IsStealthPractice(a)) return CompletePractice(s, a);
                    Emit(s, GameEventKind.ActionCompleted, $"等待结束（{Clock.Duration(a.PlannedMinutes)}）。");
                    return true;
                case ActionType.Butcher:
                    return CompleteButcher(s, a);
                case ActionType.Ignite:
                {
                    ClearAction(s, a);
                    var f = FireFac(s, IgniteTargetFire(s, a) ?? s.Ground) ?? FacOf(s, s.Ground)!;   // B57a（Q981）：点的那一座
                    // 成功点火磨损打火器（v0.6 §05）；点火不可取消，完成即成功
                    var lighter = a.ToolInstanceId.HasValue ? FindItem(s, a.ToolInstanceId.Value) : null;
                    var worn = lighter != null ? "；" + Wear(lighter, LighterWear) : "";
                    Emit(s, GameEventKind.ActionCompleted, f.FireLit
                        ? $"火堆已点燃，剩余燃料{f.FuelMinutes}分钟{worn}。"
                        : $"火堆点燃后燃料随即耗尽{worn}。");
                    NoteIgnite(s, a);   // B13 PRO07
                    return true;
                }
                default:
                    ClearAction(s, a);
                    return true;
            }
        }

        private void ClearAction(GameState s, ActionState a)
        {
            a.LockedItemIds.Clear();
            if (a.IsSub) s.Sub = null;
            else s.Main = null;
        }

        private bool CompleteGather(GameState s, ActionState a)
        {
            var here = s.CurrentLocation;
            var res = _res[a.TargetId];
            if (res.IsCampaign) return CompleteClaim(s, a, res);
            if (a.DrawContainerId != null) return CompleteDraw(s, a, res);   // B61a1：散水装进所选容器；旧档在办（无容器记录）走下面，B61a2b 起改发等量水瓶
            var rs = s.Resources[res.NodeId];
            var made = new List<string>();
            // B22（R03 D7.1）：地牢实例普通箱的产物记本实例来源（可封存）
            var origin = res.IsInstance ? RewardOriginAt(s, here) : null;
            if (res.IsUnits)
            {
                rs.Reserved -= a.ReservedResourceUnits;
                var kv = res.Outputs.First();
                // B61a1（S10 B61a）：原瓶装补给点发水卡的改发同水种同总量的水瓶；B61a2b（Q1053 撤水卡）：散水源只有旧档在办（无容器记录）才走到这里，同样改发水瓶
                if (GrantPackaged(s, kv.Key, a.ReservedResourceUnits, here, origin) is string bottles) made.Add(bottles);
                else
                {
                    CreateItems(s, kv.Key, a.ReservedResourceUnits, here, rewardOrigin: origin);
                    made.Add($"{ItemName(kv.Key)}+{a.ReservedResourceUnits}");
                }
                a.ReservedResourceUnits = 0;
            }
            else
            {
                if (res.IsCache)
                {
                    rs.Reserved -= a.ReservedResourceUnits;
                    a.ReservedResourceUnits = 0;
                }
                foreach (var kv in res.Outputs)
                {
                    // B61a1（S10 B61a）：物资箱原发水卡的改发水瓶
                    if (GrantPackaged(s, kv.Key, kv.Value, here, origin) is string bottles) { made.Add(bottles); continue; }
                    CreateItems(s, kv.Key, kv.Value, here, res.Scavenged, rewardOrigin: origin);
                    made.Add($"{ItemName(kv.Key)}+{kv.Value}");
                }
                if (res.ExclusiveLoot != null && a.LootPlanned && a.LootItemId != null && a.LootCount > 0)
                {
                    CreateItems(s, a.LootItemId, a.LootCount, here, res.Scavenged);
                    made.Add($"{ItemName(a.LootItemId)}+{a.LootCount}");
                }
                if (res.IndependentRare != null && a.RareHit)
                {
                    CreateItems(s, res.IndependentRare.ItemId, res.IndependentRare.Count, here);
                    made.Add($"{ItemName(res.IndependentRare.ItemId)}+{res.IndependentRare.Count}（稀有）");
                }
            }

            var text = $"{string.Join("，", made)}，已放在{ZoneName(s, here)}地面；{AwardGatherXp(s, res, a)}";
            if (a.ToolInstanceId.HasValue)
            {
                var tool = s.Items.FirstOrDefault(i => i.InstanceId == a.ToolInstanceId.Value);
                if (tool?.Durability != null) text += "；" + Wear(tool, GatherWear);
            }
            ClearAction(s, a);
            Emit(s, GameEventKind.ActionCompleted, text + "。", null, res.Outputs.Keys);
            s.LastSettled = new SettledWork(ActionType.Gather, res.NodeId, s.Ground);   // B69b（S05 D38）：成功结算，界面可保留原对象
            NoteGather(s, res);   // B13 PRO06

            if (a.HazardHit && res.Hazard != null)
            {
                var loss = HazardLoss(s, res);
                // B47a1（R09 §3.2）：搜集划伤是一次真实健康伤害事件，走统一受伤入口；归 0 先濒死，濒死后再受伤才判致死
                var notes = new List<string>();
                DamageOutcome life;
                using (LifeCause(SearchLifeTitle(res.Hazard.Label))) life = DamageActor(s, s.Player, loss, notes);   // B52b（R09 Q732）：搜集划伤的生命特写标题“搜索：{伤因短名}”
                s.Progress.LastDamageCause = $"搜集时{res.Hazard.Label}";
                Emit(s, GameEventKind.Hazard, $"{res.Hazard.Label}，健康−{Fmt.T(loss)}。");
                WriteLifeNotes(s, s.Player, notes);
                if (life == DamageOutcome.Died) Kill(s, s.Progress.LastDamageCause);
            }
            else if (res.Hazard != null && HazardChance(s, res) > 0) SimPossibleHit(s, s.Player, HazardLoss(s, res));   // B47a3（Q675、Q687）：预估副本记未触发的概率伤
            return true;
        }

        /// <summary>某角色死亡：主角终局（同 Kill(s, cause)）；队友死亡留遗物（R08 §4，CompanionDown）。</summary>
        private void Kill(GameState s, ActorState actor, string cause)
        {
            if (actor.IsPlayer) Kill(s, cause);
            else CompanionDown(s, actor, cause);
        }

        private void Kill(GameState s, string cause)
        {
            var loc = s.Ground;
            foreach (var a in new[] { s.Sub, s.Main, s.StashedWork })   // B41b Q472 第 7 条：终局同时收束暂存的原工作，各占用只释放一次
                if (a != null) Release(s, a, loc);
            s.Main = null;
            s.Sub = null;
            s.StashedWork = null;
            var failed = TakeFailedResistPrefix(s.Actor(GameState.PlayerId), "你");   // B47a2（Q689）：主角原死亡主结果前接一次
            s.Actor(GameState.PlayerId).Stats.Health = 0;   // B9a：战斗中 s.Stats 可能指向当前视角的队友，主角终局只改主角
            s.Actor(GameState.PlayerId).Dead = true;   // B47a1（R09 §2）：确实死亡
            s.Progress.Dead = true;
            s.Progress.Death = new DeathInfo
            {
                Cause = string.IsNullOrEmpty(cause) ? "伤势过重" : cause,
                Minute = s.GameMinute,
                LocationId = loc,
            };
            ExpeditionOnDeath(s);   // B21：主角终局，远征停止（不再推进返程、不到父地点）
            // BM8（R09 Q699）：世界段内的死亡主结果（含致死抵抗失败前缀）记段末分钟 E；终局时刻 DeathInfo.Minute 不动
            Emit(s, GameEventKind.Death, $"{failed}你在{LocName(loc)}倒下了。直接原因：{s.Progress.Death.Cause}。", at: s.LifeLogMinute);
        }

        private static readonly StatId[] ZeroStats = { StatId.Satiety, StatId.Hydration, StatId.Wakefulness, StatId.Energy };

        public static string StatName(StatId id) => id switch
        {
            StatId.Health => "健康",
            StatId.Satiety => "饱食",
            StatId.Hydration => "水分",
            StatId.Energy => "体力",
            StatId.Wakefulness => "清醒度",
            _ => "精神",
        };

        public static string StatKey(StatId id) => id switch
        {
            StatId.Health => "health",
            StatId.Satiety => "satiety",
            StatId.Hydration => "hydration",
            StatId.Energy => "energy",
            StatId.Wakefulness => "wakefulness",
            _ => "morale",
        };

        public string AlertText(StatId id, bool zero)
        {
            if (zero)
            {
                return id switch
                {
                    StatId.Satiety => $"饱食归零：健康每小时减{Fmt.T(-Config.HealthRules.ZeroSatietyPerHour)}，请尽快进食。",
                    StatId.Hydration => $"水分归零：健康每小时减{Fmt.T(-Config.HealthRules.ZeroHydrationPerHour)}，请立即饮水。",
                    StatId.Wakefulness => $"清醒度归零：健康每小时减{Fmt.T(-Config.HealthRules.ZeroWakefulnessPerHour)}，请尽快睡眠。",
                    _ => $"体力归零：继续工作时健康每小时减{Fmt.T(-Config.HealthRules.ZeroEnergyWhileWorkingPerHour)}，建议休息。",
                };
            }
            var th = Config.Thresholds[StatKey(id)];
            var cmp = th.Inclusive ? "降至" : "低于";
            return id switch
            {
                StatId.Health => $"健康{cmp}{Fmt.T(th.Value)}，处于高危状态。",
                StatId.Satiety => $"饱食{cmp}{Fmt.T(th.Value)}，请尽快进食。",
                StatId.Hydration => $"水分{cmp}{Fmt.T(th.Value)}，请尽快饮水。",
                StatId.Wakefulness => $"清醒度{cmp}{Fmt.T(th.Value)}，需要睡眠。",
                StatId.Energy => $"体力{cmp}{Fmt.T(th.Value)}，工作耗时增加，建议休息。",
                _ => $"精神{cmp}{Fmt.T(th.Value)}，休息与睡眠的体力恢复减半。",
            };
        }

        /// <summary>
        /// 阈值与归零提醒（求生案 02）。返回是否暂停了刚推进的主行动。子行动不会被暂停（实施方案 9A）。
        /// 多角色（B3 H10）：同行每人各自锁存；队友的提醒带“队友xx：”前缀，同样会暂停主行动（只有主角时与单人版一致）。
        /// </summary>
        private bool CheckAlerts(GameState s, ActionState ran, bool completed)
        {
            var triggers = new List<(ActorState actor, StatId stat, bool zero)>();
            foreach (var actor in s.PartyActors.ToList()) CollectAlerts(s, actor, triggers);
            // B47a2（R09 Q673、Q681）：本段真实进入濒死、此刻仍活且仍同行的人（原触发顺序；候补、已确死不算）
            var dying = (s.DyingEntries ?? new List<string>()).Distinct()
                .Where(id => s.Party.Contains(id) && s.Actors.TryGetValue(id, out var da) && !IsDead(s, da)).ToList();
            s.DyingEntries = null;
            if (triggers.Count == 0 && dying.Count == 0) return false;

            // 归零优先于普通提醒
            triggers = triggers.OrderBy(t => t.zero ? 0 : 1).ToList();
            if (s.SimCopy) s.SimProbe?.Alerts.AddRange(triggers.Select(t => (t.actor.Id, t.stat, t.zero)));   // B51b（Q728）：预估副本记下本边界全部触发
            foreach (var t in triggers)
                Emit(s, GameEventKind.Alert, ActorPrefix(t.actor) + AlertText(t.stat, t.zero), t.stat);

            var main = s.Main;
            // B21-9：撤出不因阈值暂停（只写日志，R03 D5.2/S13“不可取消”）
            if (ran.Type == ActionType.Extract) return false;
            if (!ran.IsSub && !completed && main != null && main.ActionId == ran.ActionId && main.Status == ActionStatus.Running)
            {
                // Q681：同一边界新进入濒死优先于属性归零、再普通阈值；只暂停一次，其余原因照原日志（进入濒死日志已在受伤时写过，不再造同义句）
                if (dying.Count > 0)
                {
                    var who = ActorDisplayName(s, dying[0]);
                    Pause(s, main, PauseReason.Dying, null, DyingPauseText(main.Label, who));
                    main.PauseNote = DyingPauseReasonText(who);
                    return true;
                }
                var first = triggers[0];
                Pause(s, main, first.zero ? PauseReason.StatZero : PauseReason.StatAlert, first.stat,
                    $"{main.Label}已暂停：{ActorPrefix(first.actor)}{AlertText(first.stat, first.zero)}");
                return true;
            }
            return false;
        }

        /// <summary>某角色本段新触发的归零与阈值提醒（锁存按角色）。</summary>
        private void CollectAlerts(GameState s, ActorState actor, List<(ActorState actor, StatId stat, bool zero)> triggers)
        {
            foreach (var id in ZeroStats)
            {
                var isZero = actor.Stats.Get(id) <= 0;
                var latched = actor.ZeroLatched.TryGetValue(id, out var z) && z;
                if (isZero && !latched) { actor.ZeroLatched[id] = true; triggers.Add((actor, id, true)); }
                else if (!isZero) actor.ZeroLatched[id] = false;
            }
            foreach (var id in Stats.All)
            {
                var below = Config.Thresholds[StatKey(id)].IsBelow(actor.Stats.Get(id));
                var latched = actor.AlertLatched.TryGetValue(id, out var al) && al;
                if (below && !latched)
                {
                    actor.AlertLatched[id] = true;
                    // BM8（R09 Q698）：真实濒死者不新增旧健康高危提醒（也就不据此暂停）；锁仍按真实低值置上，
                    // 回到低正健康但未过原解除条件时不补刷，恢复到解除条件后再下降才重获资格（与濒死提醒锁 DyingNotified 互不清除）
                    if (!(id == StatId.Health && IsDying(s, actor))) triggers.Add((actor, id, false));
                }
                else if (!below) actor.AlertLatched[id] = false;
            }
        }

        /// <summary>引导“熟制块根”接受的物品（设施与烹饪案 5.3 goals.acceptedIds）。</summary>
        public static readonly string[] CookedFoodIds = { "cooked_root", "boiled_root" };

        /// <summary>引导与七日检查标记：达成即锁存（实施方案 9B-13）。</summary>
        public void UpdateFlags(GameState s)
        {
            // B59b（§Q1036）：不再受烹饪保护的冻结原料先按 C＋R 恢复计时，再做到期转换
            ReleaseCookFreeze(s);
            // BM5b2（Q610）：每个变更边界补做到期转换（不走世界段的时间跳跃、取出解除保护后等）；无到期物时不做事
            ConvertDueSpoilage(s);
            PruneEmptyDryingSlots(s);   // B59a（S11 §Q1029）：空的异常停止位等无物非在制位自动恢复成空位
            var f = s.Progress.Flags;
            if (s.Locations.TryGetValue("field", out var field) && field.Progress >= 50) f.Add("field50");
            if ((s.Locations.TryGetValue("stream", out var st) && st.Visited) || (s.Locations.TryGetValue("woods", out var wd) && wd.Visited))
                f.Add("visitedStreamOrWoods");
            if (s.Locations.TryGetValue("village", out var vg) && vg.Visited) f.Add("visitedVillage");
            if (s.Locations.Values.Any(l => l.Facility.ShelterBuilt)) f.Add("shelterBuilt");
            // 引导“走遍新手区”只数旧 8 地点（v3 地图导入后其余 135 个节点不计，B11）
            if (Config.Locations.Where(l => l.IsStarter).All(l => s.Locations.TryGetValue(l.Id, out var ls) && ls.Visited)) f.Add("allVisited");

            var camp = Config.Locations.FirstOrDefault(l => l.CanBuildShelter)?.Id ?? "camp";
            // 按根位置计入：随身、营地地面，以及营地火堆与锅里的有效物品；每个实例只算一次（设施与烹饪案 5.3）
            int Count(params string[] ids) => s.Items
                .Where(i => ids.Contains(i.ItemId) && !IsSpoiled(s, i))
                .Where(i => { var p = PlaceOf(s, i); return p == ItemInstance.Carried || p == camp; })
                .GroupBy(i => i.InstanceId).Sum(g => g.First().Count);
            // “熟制块根”按烤熟与水煮合计
            // B56（Q929 数量换算×5）：净水 3 份×500 毫升＝15 份×100 毫升，与目标文字「净水15」一致
            // B61a1（S10 B61a、Q1055 A）：原检查范围（随身、营地）内水瓶与分量水壶里的净水每满 100 毫升计 1 份，营地锅水照旧
            if (Count("clean_water") + CleanWaterPortionsIn(s, p => p == ItemInstance.Carried || p == camp) >= 15 && Count(CookedFoodIds) >= 2) f.Add("supplyReady");
            SyncBookmarks(s);   // B63b（S14 D9 B63b Q1064）：地面单件书签记原位、被拾入随身转原位灰卡——要在 SyncLayout 剪掉手排旧键之前
            SyncLayout(s);
            // B15 任务安全边界：核心记录到手的主线完成、营区广场的公开说明与备份回报（幂等，不推进时间）
            QuestBoundary(s);
            // B20 旧精英可选挑战告示第一次出现时写一条日志（不建敌人、不挡行动）
            EliteNoticeBoundary(s);
            // B13 序章安全边界：任务追认、来客登记/通知/抵达、排队的反应、主目标重算（幂等，不推进时间）
            PrologueBoundary(s);
            // B26a Q243：待补播的代班说明放最后，序章这一步新开的对白先读
            SubstituteIntroBoundary(s);
        }
    }
}
