using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    public sealed partial class GameEngine
    {
        private const int SimLimit = 4000;

        /// <summary>
        /// 只读预览：在状态副本上真实执行一遍（风险视为未触发、提醒自动继续），
        /// 得到预计耗时、完成时刻与状态变化。不修改传入状态。
        /// B47a3（R09 Q682—Q687）：完成计划在副本上假设存活完成（不抽致死、不尸变）；身体值与阈值提醒只到相关人物最早的危险段（见 GameEngine.Forecast）。
        /// </summary>
        public ActionPreview Preview(GameState s, ActionRequest r)
        {
            var p = new ActionPreview { Type = r.Type, StartMinute = s.GameMinute, StatsBefore = s.Stats.Clone() };
            var err = Validate(s, r, out var plan);
            if (err != null)
            {
                p.Ok = false;
                p.Reason = err;
                p.Label = DefaultLabel(r);
                FillStatic(s, r, p, null);
                p.ToolBreaksAfterOrder = false;   // B51c1（Q772）：开不了工没有本单，不报损坏
                // Q254：开不了工（在办、已搜空、已领取）时点选详情也读得到全句；未发现的资源不公开
                if (r.Type == ActionType.Gather && _res.TryGetValue(r.TargetId, out var res0) && s.Resources.TryGetValue(res0.NodeId, out var rs0) && rs0.Discovered
                    && NoOutputYieldLine(res0) is string yieldLine) p.Notes.Add(yieldLine);
                return p;
            }

            p.Ok = true;
            p.Type = plan.Type;
            p.Label = plan.Label;
            p.AsSubAction = plan.IsSub;
            FillStatic(s, r, p, plan);

            var c = s.Clone();
            c.SuppressEnemyApproach = true;   // B41b：模拟副本里敌踪不抽、不扣、不开战
            c.SimCopy = true;
            SimReadDialogues(c);
            var res = Start(c, r.WithRequestId(null));
            if (!res.Ok) { p.Ok = false; p.Reason = res.Reason; p.ConsumeText = p.ConsumePercent = null; return p; }
            var id = res.ActionId!.Value;
            var here = s.CurrentLocation;
            // 点火与自用的结构化字段（v0.7 第 4.1、7 节）：开始那一刻的结果在副本上直接读出，与真实开始同一路径
            if (plan.Type == ActionType.Ignite)
            {
                // B57a（Q981）：点的那一座（plan.TargetId 为火堆键）
                p.FuelBefore = FireFac(s, plan.TargetId)!.FuelMinutes;
                p.FuelAfterStart = FireFac(c, plan.TargetId)!.FuelMinutes;
                p.AutoWood = plan.IgniteConsumesWood;
                if (plan.IgniteConsumesWood) p.AutoWoodInstanceId = UsableBatches(s, "wood", true).FirstOrDefault()?.InstanceId;
            }
            if (plan.Type == ActionType.Use) p.StatsAfterImmediate = c.Stats.Clone();
            var a = plan.IsSub ? c.Sub : c.Main;
            p.NoExit = a != null && ExitLocked(a);
            // B51a（Q724-A01）原在这里附通用说明「加工时原料暂停保质。」；B58（S06／S14 Q1025 选 A）：不含时间的通用保质规则归入系统说明「保质与腐败」，生产预估不再附
            // B41c2（Q516、Q517）：真实开工会不会锁定（与真实开工同一认定，副本上不留标记）
            if (a != null)
            {
                a.HazardHit = false;
                a.EncounterRoll = 1;   // 预览不触发接敌、不推进真实随机
            }
            // Q61：余额与需求工作量（在副本上开工后读出，预览不花真实余额）
            var carryKey = a?.CarryKey;
            var needWork = a?.BaseWorkMinutes ?? 0;
            var heldCarry = a?.CarryReserved ?? 0;

            // B47a3（R09 Q682—Q687）：相关人物＝主角与当前同行的存活者（含濒死，不含候补）；副本按原 5 分钟段推到行动结束（完成计划假设存活），
            // 同时记下各人首个危险段，身体预估在最早的一段截止
            var who = s.PartyActors.Where(x => !IsDead(s, x)).Select(x => x.Id).ToList();
            if (!who.Contains(GameState.PlayerId)) who.Insert(0, GameState.PlayerId);
            c.PendingEvents.Clear();
            // 逐段跟踪工作倍率：火堆燃尽、入夜、体力跌破阈值都会让后续段变慢，
            // 预览必须把变化的时刻与原因列出来（UI 案 06、地图案 07）。
            var trackFactor = p.IsWork && !plan.IsSub;
            var prevFactor = p.FactorAtStart;
            // B57a（Q981）：照明按区内任一座燃烧判断
            bool LitAt(GameState g) => FacOf(g, g.Ground) == null ? g.Locations[g.CurrentLocation].Facility.FireLit : AnyFireLitAt(g, g.Ground);
            var prevLit = LitAt(s);
            var run = RunForecast(c, id, plan.IsSub, who, cs =>
            {
                if (!trackFactor) return;
                var reasons = new List<string>();
                var f = WorkFactor(cs, r.Type, reasons, r.TargetId, r.Type == ActionType.Gather && plan.Tool != null, r.Type == ActionType.Gather ? plan.Tool?.ItemId : null);
                var litNow = LitAt(cs);
                if (System.Math.Abs(f - prevFactor) > Eps)
                {
                    var cause = prevLit && !litNow && r.Type != ActionType.Travel ? "火堆燃尽，" : "";
                    var why = reasons.Count > 0 ? $"（{string.Join("，", reasons)}）" : "";
                    p.Warnings.Add($"预计{Clock.HHmm(cs.GameMinute)}起{cause}工作倍率变为×{f:0.##}{why}");
                    p.FactorChanges++;   // B69a2（Q1242 C）：方位出发按结构化条数判断，不解析文案
                    prevFactor = f;
                }
                prevLit = litNow;
            });
            p.WouldDie = c.Progress.Dead;
            p.PlanFailed = !run.Done;
            p.PlanFailReason = run.FailReason;
            p.PlanFailShort = ShortFailReason(run.FailReason, run.FailFromResume);   // B51c1（Q775、Q873 A 暂用）：未预估括号里的同源短原因
            // B51c1（S08／R02 B51 Q772；Q875 A 暂用）：完成可信时工具行接损坏后缀、原保障说明在说明区只一次；不可信不凭中途值断言损坏
            if (p.ToolBreaksAfterOrder && p.PlanFailed) p.ToolBreaksAfterOrder = false;
            if (p.ToolBreaksAfterOrder && !p.Notes.Contains(ToolGuardNote)) p.Notes.Add(ToolGuardNote);
            p.StatsAfter = c.Stats.Clone();
            if (p.Feed != null) p.Feed.TargetAfter = c.Actors[p.Feed.TargetActorId].Stats.Clone();
            p.EstimatedEndMinute = c.GameMinute;
            p.EstimatedMinutes = c.GameMinute - s.GameMinute;
            // B35b（Q597 A、Q801 A、Q873 A）：制作／建造／维修／拆解的开工按钮带与“预计耗时”同源的时长，求不出可信完成写“未预估”及实际原因
            if (r.Type is ActionType.Craft or ActionType.Build && _recipes.TryGetValue(r.TargetId, out var startRc)) p.ConfirmText = StartButtonText(startRc, p);
            // B61a1 试玩修复 B2（Q1057 A「取水（{耗时}）」）：散水取水的确认按钮耗时与选容器层耗时行同一实际预估（含当前倍率），不再写原基础耗时
            if (plan.DrawContainer != null && plan.Res is Survival.Core.Config.ResourceConfig dres && dres.BulkWater) p.ConfirmText = DrawWaterConfirmText(dres, p);
            if (carryKey != null && run.Done)
            {
                var done = (plan.IsSub ? c.Sub : c.Main)?.ActionId != id;
                p.WorkMinutes = needWork;
                p.CarryBefore = heldCarry;
                p.CarryAfter = done ? CarryOf(c, carryKey) : (double?)null;
                var after = p.CarryAfter is double ca ? $"，完成后余量{Fmt.N(ca)}分钟" : "";
                p.Notes.Add($"需求工作量{Fmt.N(needWork)}分钟，已有同类余量{Fmt.N(heldCarry)}分钟；预计{p.EstimatedMinutes}分钟{after}（不足5分钟的余量留给下次同类工作）");
            }
            else if (carryKey != null)
            {
                p.WorkMinutes = needWork;
                p.CarryBefore = heldCarry;
            }
            // Q682：求不出可信完成时不把中途快照当完成结果（设施／燃料变化只在完成计划可信时列出）
            if (run.Done) p.FacilityChanges = FacilityChanges(s, c);
            if (plan.Type == ActionType.Ignite && run.Done)
            {
                p.FuelAtEnd = FireFac(c, plan.TargetId)!.FuelMinutes;
                p.DiesOutAtEnd = !FireFac(c, plan.TargetId)!.FireLit;
                if (p.DiesOutAtEnd)
                    p.Warnings.Add($"现有燃料{p.FuelBefore}分钟只够点火过程：点火完成时燃尽熄灭，请先投入木材");
            }

            // B47a3：身体区（截止、风险、阈值提醒）与完成计划区分开；旧“按当前状态，行动途中可能死亡”由 Q675 六句与 Q684 尸变句取代
            p.PlanWarnings = p.Warnings.ToList();
            ApplyBodyForecast(s, c, p, run, who);
            p.Warnings = FlatWarnings(p);
            return p;
        }

        /// <summary>对比行动前后的状态，列出期间设施的自动加工完成、受热进度与燃料变化（不含随机结果）。</summary>
        private List<string> FacilityChanges(GameState before, GameState after)
        {
            var list = new List<string>();
            foreach (var ev in after.PendingEvents)
            {
                if (ev.Kind == GameEventKind.FacilityDone || ev.Kind == GameEventKind.FireOut)
                    list.Add($"{Clock.HHmm(ev.Minute)} {ev.Text.TrimEnd('。')}");
            }
            foreach (var fr in AllFires(before).ToList())
            {
                var place = fr.Place;
                var bf = fr.Fac;
                var af = FireFac(after, fr.Id);   // B57a（Q981）：逐座对比
                if (bf == null || af == null) continue;
                foreach (var p in bf.Processes)
                {
                    var q = af.Processes.FirstOrDefault(x => x.ProcessId == p.ProcessId);
                    if (q == null || q.HeatDoneMinutes == p.HeatDoneMinutes) continue;
                    var t = FindItem(before, p.TargetInstanceId);
                    var name = t == null ? "" : $"{ItemName(t.ItemId)}";
                    list.Add($"{name}{Process(p.RecipeId).Name}受热{p.HeatDoneMinutes}→{q.HeatDoneMinutes}/{q.RequiredHeatMinutes}分钟");
                }
                if (bf.FuelMinutes != af.FuelMinutes)
                    list.Add($"{LocName(place)}火堆燃料{bf.FuelMinutes}→{af.FuelMinutes}分钟");
            }
            return list;
        }

        private static string DefaultLabel(ActionRequest r) => MainActionName(r.Type);

        /// <summary>行动类型的玩家说法（预演标题、编队禁用原因）。</summary>
        public static string MainActionName(ActionType type) => type switch
        {
            ActionType.Travel => "移动",
            ActionType.Explore => "探索周边",
            ActionType.Gather => "采集",
            ActionType.Craft => "制作",
            ActionType.Build => "建造",
            ActionType.Wait => "等待",
            ActionType.Rest => "休息",
            ActionType.Sleep => "睡眠",
            ActionType.Use => "使用",
            ActionType.Clear => "清理",
            ActionType.Bypass => "绕行",
            ActionType.Survey => "遗迹勘整",
            ActionType.Butcher => "处理尸体",
            ActionType.Fuse => "吞噬融合",
            ActionType.WaitCook => "等待加工",
            ActionType.Salvage => "拆解",
            _ => "点燃火堆",
        };

        private void FillStatic(GameState s, ActionRequest r, ActionPreview p, Plan? plan)
        {
            p.IsWork = ActionState.IsWork(r.Type) && !(plan?.FixedWait ?? false);
            if (p.IsWork)
            {
                var reasons = new List<string>();
                p.FactorAtStart = WorkFactor(s, r.Type, reasons, r.TargetId, r.Type == ActionType.Gather && plan?.Tool != null, r.Type == ActionType.Gather ? plan?.Tool?.ItemId : null);
                p.FactorReasons = reasons;
            }
            p.OutputPlace = $"{ZoneName(s, s.Ground)}地面";

            switch (r.Type)
            {
                case ActionType.Travel:
                {
                    var edge = EdgeBetween(s.CurrentLocation, r.TargetId);
                    if (edge != null) p.BaseMinutes = edge.BaseMinutes;
                    if (edge != null) p.XpGains.Add(TravelXpPreview(s, s.CurrentLocation, r.TargetId));
                    p.ConfirmText = "确认移动";
                    var tb = Config.Story.TutorialBattle;
                    if (TutorialGateOpen(s) && !s.Story.TutorialTriggered && s.CurrentLocation == tb.FromLocationId && r.TargetId == tb.LocationId)
                    {
                        p.Warnings.Add($"第一次到达{LocName(tb.LocationId)}会遇到一只{_enemies[tb.EnemyId].Name}（首战）");   // B41b（R05 Q421 第 3 项）：到达不再直接开战
                        p.FirstBattle = true;   // B69a2（Q1077 A）
                    }
                    break;
                }
                case ActionType.Explore:
                {
                    p.BaseMinutes = ExploreMinutesAt(s.CurrentLocation);
                    var ls = s.Locations[s.CurrentLocation];
                    if (ls.Progress < 100)
                    {
                        var next = System.Math.Min(100, ls.Progress + ExploreIncrementAt(s.CurrentLocation));
                        p.Notes.Add($"完成后探索度{ls.Progress}%→{next}%");
                        p.Notes.Add(NextMilestoneHasContent(s, s.CurrentLocation) ? "本次可能发现新线索" : "本次没有新线索，仍会推进探索度");
                        var lootOn = _locs[s.CurrentLocation].ExplorationLootEnabled;
                        if (lootOn)
                        {
                            p.Notes.Add("探索推进地块调查，并有机会取得零散物资");
                            p.Notes.Add("完成时按下表抽取1次本地物资，产物留在当前地面，不会自动拾取");
                        }
                        else p.Notes.Add("探索推进地块调查；这里探索不出零散物资");
                        p.Notes.Add("探索不扣清理次数");
                        if (_locs[s.CurrentLocation].Danger is int danger) p.Notes.Add(DangerText(danger));
                        if (Config.CombatEnabled) p.Notes.Add(EncounterNote(s, s.CurrentLocation, ActionType.Explore));
                        if (lootOn) p.LootOdds = LootOdds(s.CurrentLocation);
                    }
                    else p.Notes.Add("该地点不再探索，可清理或搜集已发现资源");
                    p.ConfirmText = "开始探索";
                    break;
                }
                case ActionType.Clear:
                {
                    var here = s.CurrentLocation;
                    var lc = _locs[here];
                    var cfg = lc.Clear;
                    var label = ClearLabelAt(here);
                    var (charges, _) = ClearChargesAt(s, here);
                    p.BaseMinutes = ClearMinutesAt(here);
                    p.ClearCharges = charges;
                    p.ClearCap = cfg.Cap;
                    p.NextRefillMinutes = NextClearRefillMinutes(s, here);
                    p.LootOdds = LootOdds(here);
                    p.Notes.Add($"开始时扣1次{label}机会（当前{charges}/{cfg.Cap}）；取消、中途死亡或未找到物资都不返还");
                    if (lc.ClearPerGeneration)
                        p.Notes.Add($"地牢房间每代{cfg.Cap}次：不随世界时间恢复，地牢换代后才恢复；不领物资箱、守卫或核心记录");
                    else
                        p.Notes.Add(p.NextRefillMinutes.HasValue
                            ? $"次数随世界时间串行恢复：每{Clock.Duration(cfg.RefillIntervalMinutes)}恢复1次，距下一次{Clock.Duration(p.NextRefillMinutes.Value)}"
                            : $"次数已满；用掉后每{Clock.Duration(cfg.RefillIntervalMinutes)}恢复1次");
                    p.Notes.Add("不增加探索度，不发现新路线或资源点，不消耗资源点库存");
                    p.Notes.Add("产物留在当前地面，不会自动拾取");
                    if (lc.Danger is int danger) p.Notes.Add(DangerText(danger));
                    if (Config.CombatEnabled) p.Notes.Add(EncounterNote(s, here, ActionType.Clear));
                    p.ConfirmText = $"开始{label}·{p.BaseMinutes}分钟";
                    break;
                }
                case ActionType.Gather:
                {
                    if (!_res.TryGetValue(r.TargetId, out var res)) break;
                    p.BaseMinutes = res.BaseMinutes;
                    if (res.Hazard != null)
                    {
                        p.HazardProbability = HazardChance(s, res);
                        p.HazardHealthLoss = HazardLoss(s, res);
                        p.HazardLabel = res.Hazard.Label;
                    }
                    var tool = plan != null ? plan.Tool : res.ToolBonus != null && !r.BareHands ? BestToolFor(s, res) : null;
                    if (tool != null)
                    {
                        if (res.ToolBonus!.BaseMinutesOverride.HasValue) p.BaseMinutes = res.ToolBonus.BaseMinutesOverride.Value;
                        p.ToolName = ItemName(tool.ItemId);
                        p.ToolItemId = tool.ItemId;
                        p.ToolExplicit = plan != null && plan.ExplicitTool;
                        p.ToolDurabilityBefore = tool.Durability;
                        p.ToolMaxDurability = tool.MaxDurability;
                        if (tool.Durability.HasValue)
                            p.ToolDurabilityAfter = System.Math.Max(0, tool.Durability.Value - GatherWear);
                    }
                    else if (res.ToolBonus != null)
                    {
                        var tname = QualifiedToolNames(res);
                        p.Notes.Add(r.BareHands ? $"徒手进行（不使用随身的{tname}）" : $"随身携带可用的{tname}可提高效率");
                    }
                    p.ToolChoice = res.ToolBonus != null && (tool != null || r.BareHands);
                    p.BareHands = r.BareHands;
                    if (plan != null)
                    {
                        p.Outputs = plan.Outputs;
                        p.Notes.AddRange(plan.Notes);
                        // B69b（S05 D37、Q1083 A）：本次计划扣量占上限的百分比（与 Start 扣的同一 plan.Units）
                        if (ConsumeLine(res, plan.Units) is string consume)
                        {
                            p.ConsumeText = consume;
                            p.ConsumePercent = consume.Substring(ResourcePercentCopy.ConsumeLabel.Length);
                        }
                    }
                    if (res.BulkWater)
                    {
                        // B61a1（S05 D6「水源说明及预估展示选定容器、按公式算出的预计可装水量和原耗时」；Q1057 A 暂用）：水直接装进所选容器，不落地面
                        p.WaterFillLine = plan?.FillLine;
                        if (plan?.DrawContainer is ItemInstance dc && dc.Owner == ItemInstance.Carried)
                            p.CarriedGramsAfter = CarriedGrams(s) + plan.Units * WaterGramsPerUnit(BulkWaterOf(res));
                        p.XpGains.Add(GatherXpPreview(s, res));
                        p.ConfirmText = DrawWaterCopy.PickConfirmText(BulkVerb(res), Clock.Duration(res.BaseMinutes));
                        break;
                    }
                    if (!res.IsCampaign) p.Notes.Add("产物先放在当前地点地面，不会自动拾取");
                    if (res.IsInstance) p.Notes.Add("地牢物资箱按本次地牢记账：搜空后要等地牢换代才恢复，不随午夜补充");
                    p.XpGains.Add(GatherXpPreview(s, res));
                    p.ConfirmText = res.IsCampaign && CampaignClaimed(s, res.NodeId) ? "开始核对" : $"开始{GatherVerb(res)}";
                    break;
                }
                case ActionType.Craft:
                case ActionType.Build:
                {
                    if (!_recipes.TryGetValue(r.TargetId, out var rc)) break;
                    var batch = Math.Max(1, r.BatchCount);
                    p.BaseMinutes = rc.BaseMinutes * batch;
                    p.Outputs = rc.Outputs.Select(kv => Line(kv.Key, kv.Value * batch)).ToList();
                    // B61a2b 试玩修复 3：净水片／滤芯的产物整行改写（不写「净水×20」、不写放在地面）
                    if (TreatOutputText(s, rc, r.ToolInstanceId) is string treat) foreach (var o in p.Outputs.Where(o => IsWaterItem(o.ItemId))) o.Text = treat;
                    // B35b（Q597、Q947、Q912、Q965）：先写动作名（不能开工时就是全文，份数不再拼进按钮）；能开工时在预估跑完后换成“{动作名}（{时长}）”（见 Preview 末尾）
                    p.ConfirmText = StartVerb(rc);
                    // Q57 选 B：制造等级不再折减工作量，只看装备与节点效果（见工作倍率行）
                    // B10b 试玩修复：经验归医疗的配方不写“制造等级”，免得误以为看制造
                    // B16 试玩修复 M351：固定等待不写“基础工作量”（模式说明里已写固定等待分钟）
                    // B22d 试玩修复 M418：陶窑/净水台被动批次按世界时间推进，不吃工作倍率（夜间/装备/熟练），也不按主动制作给经验
                    var stationBatch = IsStationBatchRecipe(rc);
                    if (stationBatch) { p.IsWork = false; p.FactorAtStart = 1; }
                    if (!rc.IsFixedWait && !stationBatch) p.Notes.Add(rc.XpSkill == null
                        ? $"基础工作量{rc.BaseMinutes * batch}分钟（制造等级不改变工作量）"
                        : $"基础工作量{rc.BaseMinutes * batch}分钟（完成经验给{SkillName(rc.XpSkill)}，不给制造）");
                    if (rc.IsSalvage)
                    {
                        if (plan != null) p.Outputs = plan.Outputs;
                        var tgt = plan?.Tool ?? (r.InstanceId.HasValue ? FindItem(s, r.InstanceId.Value) : null);
                        if (tgt != null && EquipTier(tgt.ItemId) is int tier && SalvageCraftingLevel(tier) is int need)
                            p.Notes.Add($"{tier}阶装备：{SkillName(Crafting)}{need}级可拆（当前{SkillLevel(s, Crafting)}级）");
                        p.Notes.Add("完成后原装备移除，产物放在当前地点地面");
                        p.XpGains.Add(XpText(s, Crafting, Config.Progression.Dismantle.Xp));
                    }
                    else if (rc.IsRepair && !IsFieldPatchRecipe(rc) && plan?.Tool is ItemInstance rt && rt.Durability is double d0 && rt.MaxDurability is double dm)   // B22b：现场修补的说明行在 plan.Notes
                        p.Notes.Add($"{ItemName(rt.ItemId)}耐久{Fmt.N(d0)}→{Fmt.N(Math.Min(dm, d0 + dm * RepairFraction(s, rc)))}/{Fmt.N(dm)}：恢复自身最大耐久的{Fmt.Pct(RepairFraction(s, rc))}（不超过上限、不重抽最大耐久，品质与词条不变）");
                    // Q946 B：右栏燃料短注记「每份／每批耗{燃料名}{数量}」；预览只读不预留（B35a2a：燃料从本座库存预留，见 GameEngine.StationFuel.cs）
                    if (!rc.IsSalvage && RecipeFuelSummary(rc, batch) is string fuelNote) p.Notes.Add(fuelNote);
                    if (stationBatch) p.XpGains.Add(StationBatchXpPreview(s, rc, batch));   // B22d Q174；B32e Q380 按所选批数与队列分日
                    else if (rc.IsFixedWait) p.XpGains.Add(rc.XpSkill == Cooking ? FixedWaitWaterXpPreview(s, rc, batch) : "固定等待不给经验");   // B22a Q166
                    else if (!rc.IsSalvage && rc.XpSkill == Cooking) p.XpGains.Add(CookActiveXpPreview(s, (int)(CraftXp(rc.BaseMinutes) * batch)));   // B22f Q207
                    else if (!rc.IsSalvage) p.XpGains.Add(XpText(s, rc.XpSkill ?? Crafting, CraftXp(rc.BaseMinutes) * batch));
                    if (rc.Mode != null) p.Notes.Add(RecipeModeText(rc));
                    if (rc.ShelfRule == Survival.Core.Config.RecipeConfig.ShelfFromFinish) p.Notes.AddRange(FinishShelfNotes(rc));   // B51a Q720：替代旧 min_inputs 说明
                    if (plan != null) p.Notes.AddRange(plan.Notes);
                    if (rc.NeedsFire)
                    {
                        var f = FacOf(s, s.Ground) ?? s.Locations[s.CurrentLocation].Facility;
                        p.Notes.Add($"火堆剩余燃料{f.FuelMinutes}分钟；燃尽时加工暂停");
                    }
                    break;
                }
                case ActionType.Wait:
                    p.BaseMinutes = r.Minutes;
                    p.ConfirmText = $"等待{Clock.Duration(r.Minutes)}";
                    break;
                case ActionType.Survey:
                    FillSurveyPreview(s, p);
                    break;
                case ActionType.Butcher:
                {
                    var inst = r.InstanceId.HasValue ? FindItem(s, r.InstanceId.Value) : null;
                    var c = inst == null ? null : CarcassOf(inst.ItemId);
                    if (c == null) break;
                    p.BaseMinutes = c.ButcherBaseMinutes;
                    p.Outputs = c.Outputs.Select(kv => Line(kv.Key, kv.Value)).ToList();
                    p.ConfirmText = $"处理尸体·{c.ButcherBaseMinutes}分钟";
                    var tool = plan?.Tool ?? ButcherTool(s, c);
                    if (tool != null)
                    {
                        p.ToolName = $"{ItemName(tool.ItemId)}";
                        p.ToolDurabilityBefore = tool.Durability;
                        p.ToolMaxDurability = tool.MaxDurability;
                        if (tool.Durability.HasValue) p.ToolDurabilityAfter = Math.Max(0, tool.Durability.Value - c.ToolWearOnSuccess);
                        // B51c1（Q772）：本单保障工具（开工真实 D>0）按本单成功磨损完成后归 0；完成计划不可信时在推演后撤下（Q875 A）
                        p.ToolBreaksAfterOrder = tool.Durability is double d0 && d0 > 0 && c.ToolWearOnSuccess > 0 && d0 - c.ToolWearOnSuccess <= ToolZeroEps;
                    }
                    // B51a（Q722／Q701，逐字稿 B51 表 butcherNote／corpseBefore／corpseDuring）：撤“保质期不刷新／完成时已腐败则没有产物／尸体还有…腐败”假失败语义
                    p.Notes.Add("按制造消耗，制造熟练不加速；取消退回原尸体，无产物。");
                    // B58（S06／S14 Q1027）：尸体处理预估用「尸体新鲜度{n}%」；冻结中的尸体按冻结余量（Q1021 只写百分比），取代「保质暂停，剩余{时长}」「尸体剩余保质：{时长}」
                    if (inst != null && FreshnessPercent(s, inst) is int cp) p.Notes.Add(CorpseFreshnessText(cp));
                    break;
                }
                case ActionType.Rest:
                {
                    p.BaseMinutes = r.Minutes;
                    p.ConfirmText = $"休息{Clock.Duration(r.Minutes)}";
                    p.Notes.Add("休息只恢复体力，不恢复清醒度");
                    break;
                }
                case ActionType.Sleep:
                {
                    p.BaseMinutes = r.Minutes;
                    p.ConfirmText = $"睡眠{Clock.Duration(r.Minutes)}";
                    var sheltered = SleepSheltered(s, s.Ground);
                    var sr = Config.HourlyRates[sheltered ? "sleep_sheltered" : "sleep_exposed"];
                    p.Notes.Add($"{(sheltered ? "遮蔽" : "露天")}睡眠：每小时清醒度{Fmt.SignedT(sr.Wakefulness)}、体力{Fmt.SignedT(sr.Energy)}、精神{Fmt.SignedT(sr.Morale)}");
                    if (sheltered && (FacOf(s, s.Ground) ?? s.Locations[s.CurrentLocation].Facility).BedBuilt)
                        p.Notes.Add($"床垫：睡眠体力每小时额外{Fmt.SignedT(Config.FacilityEffects.BedExtraSleepEnergyPerHour)}");
                    p.Notes.Add("睡眠中仍会消耗饱食、水分和火堆燃料");
                    break;
                }
                case ActionType.Use:
                {
                    p.BaseMinutes = Config.ItemActions.UseMinutes;
                    if (plan?.Feed != null) { FillFeedPreview(s, p, plan.Feed); break; }
                    // B65a（S12 Q1117 B「按原自用药品的确认步骤」）：给同行者用药——确认文字沿自用「{标签}·5分钟」；
                    // 试玩修复 2：临近上限的溢出沿自用原判定原句，按患者数值算（绷带回血按主角医疗等级，同 StartMedicineOn）
                    if (plan?.Patient != null)
                    {
                        p.ConfirmText = $"{plan.Label}·{Config.ItemActions.UseMinutes}分钟";
                        if (plan.UseItem != null && _items[plan.UseItem.ItemId].Use is Survival.Core.Config.ItemUseConfig pu && s.Actors.ContainsKey(plan.Patient))
                        {
                            var healer = SkillLevel(s.Actors[GameState.PlayerId], Medicine);
                            using (FocusOutOfBattleOn(s, plan.Patient))
                                p.Overflow = OverflowLines(s.Stats, pu, pu.IsBandage ? BandageHeal(s, healer) : pu.Health);
                        }
                        break;
                    }
                    p.ConfirmText = plan != null ? $"{plan.Label}·{Config.ItemActions.UseMinutes}分钟" : "使用";
                    // 临近上限的溢出（原在网页 ItemDetail 里算，v0.7 起放进内核，卡下按钮与右栏共用）
                    var cfg = plan?.UseItem != null ? _items[plan.UseItem.ItemId] : _items.TryGetValue(r.TargetId, out var tc) ? tc : null;
                    if (plan?.UseItem != null && plan.WaterUnits > 0)
                    {
                        // B56：自选饮水按所选 N 单位的同源效果算溢出，并给右栏「饮水／补水／耗时」三行；开始文字沿 Q929「饮用{毫升}毫升（5分钟）」
                        var liquid = DrinkLiquidOf(plan.UseItem)!;
                        var du = DrinkUse(liquid, plan.WaterUnits);
                        p.Overflow = OverflowLines(s.Stats, du, du.Health);
                        p.Drink = DrinkPreview(s, plan.UseItem, plan.WaterUnits);
                        p.ConfirmText = DrinkCopy.ActionText(p.Drink.Ml);
                        break;
                    }
                    if (cfg?.Use != null) p.Overflow = OverflowLines(s.Stats, cfg.Use, UseHealthAmount(s, cfg.Use));
                    // Q23：吃掉正在加工的食材，提前写明终止加工与预留释放
                    if (plan?.UseItem != null && UseCookNote(s, plan.UseItem) is string cookNote) p.Notes.Add(cookNote);
                    break;
                }
                case ActionType.Fuse:
                {
                    var fc = Config.ActiveSubstance.Fusion;
                    p.BaseMinutes = fc.Minutes;
                    p.ConfirmText = $"吞噬融合·{fc.Minutes}分钟";
                    if (plan?.UseItem != null)
                    {
                        p.Notes.Add($"饱饱吞噬融合1份{SubstanceLabel(plan.UseItem)}（{WherePath(s, plan.UseItem)}）");
                        p.Notes.Add($"结果：{FusionOutcomeText(s, plan.UseItem)}");
                    }
                    p.Notes.Add($"确认后立即消耗并结算，之后固定{fc.Minutes}分钟按等待消耗、额外体力0，期间不能取消或做别的事");
                    break;
                }
                case ActionType.Ignite:
                {
                    p.BaseMinutes = Config.Fire.IgniteMinutes;
                    p.ConfirmText = $"点燃火堆·{Config.Fire.IgniteMinutes}分钟";
                    // 拖拽与按钮两条路径都写明绑定的那一把打火器
                    if (plan?.Lighter != null)
                    {
                        p.LighterInstanceId = plan.Lighter.InstanceId;
                        p.LighterPlace = plan.Lighter.IsCarried ? "随身" : "当前地面";
                        p.Notes.Add($"使用{ItemName(plan.Lighter.ItemId)}（{p.LighterPlace}），成功点火磨损{Fmt.T(LighterWear)}（耐久{DurabilityText(plan.Lighter)}）");
                    }
                    if (plan != null && plan.IgniteConsumesWood) p.Notes.Add($"将消耗1木材，提供{Config.Fire.BurnMinutesPerWood}分钟燃料");
                    p.Notes.Add($"点火过程也消耗{Config.Fire.IgniteMinutes}分钟燃料");
                    break;
                }
            }
            if (p.WorkMinutes <= 0) p.WorkMinutes = p.BaseMinutes;
            // B23 试玩修复：不能开始的行动（plan 为空）不写倍率行
            if (plan != null && p.IsWork && System.Math.Abs(p.FactorAtStart - 1) > Eps)
                p.Notes.Add($"当前工作倍率×{p.FactorAtStart:0.##}：{string.Join("，", p.FactorReasons)}");
            // B4 试玩修复：装备的负小时率效果也写一行（与“装备工作量×…”同样写法），右栏状态预估已按它计算
            if (plan != null && p.IsWork && GearRateNote(s, r.Type, r.TargetId) is string gr) p.Notes.Add(gr);
        }

        /// <summary>即时效果超过该项上限的部分（两位小数）：“饱食溢出12.00”“健康溢出0.30”。健康用实际恢复量（含医疗加成）。</summary>
        public static List<string> OverflowLines(Stats st, Survival.Core.Config.ItemUseConfig u, double healthAmount, double? satietyAmount = null)
        {
            var over = new List<string>();
            void Check(StatId id, string name, double amount)
            {
                if (amount <= 0) return;
                var raw = st.Get(id) + amount;
                if (raw > st.Max(id) + 1e-9) over.Add($"{name}溢出{Fmt.N(raw - st.Max(id))}");
            }
            Check(StatId.Satiety, "饱食", satietyAmount ?? u.Satiety);
            Check(StatId.Hydration, "水分", u.Hydration);
            Check(StatId.Health, "健康", healthAmount);
            Check(StatId.Morale, "精神", u.Morale);
            return over;
        }

        /// <summary>估算当前行动的完成时刻（提醒自动继续、风险不计；B47a3 起副本按假设存活完成求，与预估的完成计划同源）。中途中止、火堆会熄灭等无法预估时返回 null。limit：最多模拟几段（B41c2 开工认定只看前两段），超出也返回 null。</summary>
        public int? EstimateEndMinute(GameState s, int limit = SimLimit)
        {
            var a = s.Sub ?? s.Main;
            if (a == null) return null;
            var c = s.Clone();
            c.SuppressEnemyApproach = true;   // B41b：模拟副本里敌踪不抽、不扣、不开战
            c.SimCopy = true;
            SimReadDialogues(c);
            var target = (c.Sub ?? c.Main)!;
            var id = target.ActionId;
            var sub = target.IsSub;
            target.HazardHit = false;
            target.EncounterRoll = 1;
            if (!sub && target.Status == ActionStatus.Paused) ResumeCore(c, false);
            var last = SegmentStatus.Running;
            for (var k = 0; k <= limit; k++)
            {
                SimReadDialogues(c);
                var cur = sub ? c.Sub : c.Main;
                // B47a3（Q682）：与预估同一完成计划——副本里濒死／致死判定按仍可存活继续；中途中止（原料腐败、燃料不足停止）不是完成，不猜时刻
                if (cur == null || cur.ActionId != id) return last == SegmentStatus.Aborted ? (int?)null : c.GameMinute;
                if (c.Progress.Dead || k == limit) return null;
                if (!sub && cur.Status == ActionStatus.Paused) ResumeCore(c, false);
                last = Advance(c).Status;
            }
            return null;
        }
    }
}
