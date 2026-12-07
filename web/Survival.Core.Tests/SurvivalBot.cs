using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 求生案 07“数值可行性的检查方法”的脚本化玩家。只通过 GameEngine 的公开接口行动，
/// 每次出行都返回营地放下物资，晚间回营地睡眠。
/// </summary>
public sealed class SurvivalBot
{
    public enum Route { StreamAndRoots, BerriesAndCaches }

    private readonly GameEngine E;
    private readonly GameState S;
    private readonly Route _route;
    public readonly List<string> Trace = new();
    private const string Camp = "camp";

    private static readonly HashSet<string> Keep = new() { "pot", "lighter", "hatchet", "stone_knife" };
    private static readonly HashSet<string> Junk = new() { "scrap", "parts", "hide" };

    /// <summary>战斗策略：false 时遇敌踪一律绕行；true 时接敌，并主动接近出行地点的可见敌人（体力与健康充足时）。</summary>
    private readonly bool _fight;

    public SurvivalBot(GameEngine e, GameState s, Route route, bool fight = false)
    {
        E = e;
        S = s;
        _route = route;
        _fight = fight;
    }

    public int Battles { get; private set; }
    public int Retreats { get; private set; }

    /// <summary>
    /// 简单战斗策略：轮到自己时，健康低于上限30%撤退；有出血且有绷带先包扎；体力不够普通攻击就调整呼吸或勉强拳击；
    /// 否则用当前武器普通攻击第一个可打的目标；都不行就结束行动。只调公开接口。
    /// </summary>
    private void FightBattle()
    {
        Battles++;
        for (var guard = 0; guard < 400 && S.Battle != null && !S.Progress.Dead; guard++)
        {
            ReadDialogues();
            if (!E.AwaitingPlayer(S)) { E.BattleStep(S); continue; }
            var opts = E.BattleOptions(S);
            BattleCommandOption? Opt(string id) => opts.FirstOrDefault(o => o.Action == id && o.Available);
            BattleCommand cmd;
            if (S.Stats.Health < 0.3 * S.Stats.HealthMax && Opt("retreat") != null) { cmd = BattleCommand.Of("retreat"); Retreats++; }
            else if (S.Body.BleedTriggers > 0 && Opt("bandage") != null) cmd = BattleCommand.Of("bandage");
            else if (Opt("basic_attack") is BattleCommandOption atk && atk.Targets.Count > 0) cmd = BattleCommand.Of("basic_attack", atk.Targets[0]);
            else if (Opt("reload") != null) cmd = BattleCommand.Of("reload");
            else if (Opt("breathe") != null) cmd = BattleCommand.Of("breathe");
            else if (Opt("desperate_punch") is BattleCommandOption dp && dp.Targets.Count > 0) cmd = BattleCommand.Of("desperate_punch", dp.Targets[0]);
            else cmd = BattleCommand.Of("end_turn");
            if (!E.ExecuteCommand(S, cmd).Ok) E.ExecuteCommand(S, BattleCommand.Of("end_turn"));
        }
        Log($"战斗结束 H{S.Stats.Health:0.00}");
        ReadDialogues();
        PickUpUseful();
    }

    private void MaybeHunt()
    {
        if (!_fight || S.Battle != null || S.Main != null) return;
        if (S.Stats.Health < 0.8 * S.Stats.HealthMax || S.Stats.Energy < 0.5 * S.Stats.EnergyMax) return;
        var target = E.VisibleEnemiesAt(S, Here).FirstOrDefault(w => E.Enemy(w.EnemyId).Rarity == "common");
        if (target == null) return;
        EquipBest();
        if (E.Approach(S, target.Id).Ok) FightBattle();
    }

    private void EquipBest()
    {
        // B3：最好的一把穿进武器Ⅰ（原武器Ⅰ退回随身）；没有可用武器时卸下武器Ⅰ（卡位不够则留着）
        var best = E.CarriedWeapons(S).OrderByDescending(i => E.Weapon(i.ItemId)!.DamageMax).FirstOrDefault(i => GameEngine.HasWear(i, 1));
        if (best == null) { E.Unequip(S, GameState.PlayerId, EquipSlots.Weapon1, false); return; }
        if (best.IsWornBy(GameState.PlayerId)) return;
        E.Equip(S, GameState.PlayerId, best.InstanceId, EquipSlots.Weapon1);
    }

    private int Tod => Clock.MinuteOfDay(S.GameMinute);

    /// <summary>脚本的休息线：体力低于上限的30%（v0.6 起上限20，原写死30/100）。</summary>
    private bool LowEnergy => S.Stats.Energy < 0.3 * S.Stats.EnergyMax;
    private string Here => S.CurrentLocation;

    public void Play(int untilMinute)
    {
        var guard = 0;
        while (S.GameMinute < untilMinute && !S.Progress.Dead && guard++ < 20000)
        {
            var before = S.GameMinute;
            HandleEncounter();
            Step();
            if (S.GameMinute == before && !S.Progress.Dead) Do(ActionRequest.Wait(30));
        }
    }

    private void Log(string msg) => Trace.Add($"{Clock.DayTime(S.GameMinute)} H{S.Stats.Health:0.00} N{S.Stats.Satiety:0} W{S.Stats.Hydration:0} E{S.Stats.Energy:0.00} S{S.Stats.Wakefulness:0} M{S.Stats.Morale:0} I{S.Body.Immunity:0.0} V{S.Body.VirusLoad:0.0} | {msg}");

    // ───────────── 执行 ─────────────

    /// <summary>像玩家一样读完当前所有对话（Q10：读完才能操作；不耗时）。</summary>
    private void ReadDialogues()
    {
        for (var k = 0; k < 64 && E.DialogueLocked(S); k++)
            E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
    }

    private bool Do(ActionRequest r)
    {
        ReadDialogues();
        var res = SiteFlow.Start(E, S, r);   // B57b（S09 Q935 B）：建造走 放置工地→投料→开工
        if (!res.Ok) return false;
        Log($"{r.Type} {r.TargetId}{(r.Minutes > 0 ? " " + r.Minutes : "")}");
        Drive();
        HandleStory();
        HandleEncounter();
        return true;
    }

    /// <summary>
    /// 系统策划总册 v1.0：首次到达荒地强制首战（不论战斗策略都要打，撤退条件同普通战斗）；读完饱饱对白（不耗时）；
    /// 首战胜利后像玩家一样把教学活性物质吞噬融合（5 分钟）。
    /// </summary>
    private void HandleStory()
    {
        ReadDialogues();
        // B41b（R05 Q421）：首次到荒地只出教学卡、不直接开战——脚本像玩家一样马上主动接近它，保持“到荒地先打首战”的节奏
        if (S.Battle == null && S.Main == null && S.Sub == null && !S.Progress.Dead && GameEngine.TutorialGateOpen(S)
            && S.Story.TutorialEnemyId is int tid && E.EnemyCardsHere(S).Any(c => c.Key == GameEngine.SingleCardKey(tid)))
            E.ApproachCard(S, GameEngine.SingleCardKey(tid));
        if (S.Battle != null && !S.Progress.Dead)
        {
            Log(S.Battle.Tutorial ? "首战" : "战斗");
            EquipBest();
            FightBattle();
        }
        if (S.Progress.Dead || S.Main != null || S.Battle != null) return;
        var sub = S.Items.FirstOrDefault(i => i.Source?.TutorialReward == true && (i.Owner == Here || i.IsCarried));
        if (sub != null && E.Start(S, ActionRequest.Fuse(sub.InstanceId)).Ok)
        {
            Log("吞噬融合教学活性物质");
            Drive();
        }
        ReadDialogues();
    }

    /// <summary>
    /// 探索／清理后在当地形成随机组卡（B41e3 起只有新版敌踪卡，旧版“绕行10分钟＋60分钟保护”已删）：
    /// 战斗策略且健康够就主动接近打掉；否则不理会（到期由敌方开战时 Drive 照常打完、能撤就撤）。
    /// </summary>
    private void HandleEncounter()
    {
        if (!_fight || S.Progress.Dead || S.Battle != null || S.Main != null || S.Sub != null || S.Stats.Health < 0.6 * S.Stats.HealthMax) return;
        var card = E.EnemyCardsHere(S).FirstOrDefault(c => c.Kind == "group" && !c.Hidden && !c.Engaged);
        if (card == null) return;
        Encounters++;
        EquipBest();
        if (E.ApproachCard(S, card.Key).Ok) FightBattle();
    }

    public int Encounters { get; private set; }

    private void Drive()
    {
        for (var i = 0; i < 3000 && !S.Progress.Dead; i++)
        {
            if (S.Main == null && S.Sub == null) return;
            if (S.Battle != null) { EnemyApproachBattle(); continue; }
            var st = E.Advance(S).Status;
            if (st == SegmentStatus.Dialogue) { ReadDialogues(); continue; }
            if (st == SegmentStatus.Paused) HandlePause();
            else if (st != SegmentStatus.Running) { if (S.Main == null) return; }
        }
    }

    /// <summary>
    /// B41b（R05 Q416）：敌踪到期主动开战打断了当前行动——像普通战斗一样打完；战后原行动暂停，能继续就继续，
    /// 不能继续（撤退离地等）就退出原行动（预留按来源返还）。
    /// </summary>
    private void EnemyApproachBattle()
    {
        Log(S.Battle!.Tutorial ? "首战（敌方接近）" : "敌方接近");
        EquipBest();
        FightBattle();
        ReadDialogues();
        if (S.Progress.Dead || S.Battle != null || S.Main == null || S.Main.Status != ActionStatus.Paused || S.Sub != null) return;
        if (E.ResumeBlockReason(S) == null) E.Resume(S);
        else { Log($"无法继续{S.Main.Label}：{E.ResumeBlockReason(S)}，退出"); E.Cancel(S); }
    }

    private void DriveSub()
    {
        for (var i = 0; i < 100 && S.Sub != null && !S.Progress.Dead; i++) { ReadDialogues(); E.Advance(S); }
    }

    private void HandlePause()
    {
        var m = S.Main;
        if (m == null) return;
        if (m.PauseReason == PauseReason.FireOut)
        {
            E.DoInstant(S, InstantRequest.AddFuel());
            if (E.Start(S, IgniteRequest()).Ok) DriveSub();
            if (!S.Locations[Here].Facility.FireLit) { E.Cancel(S); Log("缺燃料，取消加工"); return; }
            E.Resume(S);
            return;
        }
        SupplyAsSub();
        E.Resume(S);
    }

    private void SupplyAsSub()
    {
        for (var k = 0; k < 4; k++)
        {
            var req = NextNeed(sub: true);
            if (req == null || !E.Start(S, req).Ok) return;
            DriveSub();
        }
    }

    // ───────────── 需求 ─────────────

    /// <summary>B56：原 1 份 500 毫升＝现 5 份×100 毫升（S10 文首 B53a Q929）。</summary>
    private const int WaterUnitsPerDrink = 5;

    /// <summary>B56（S10／S12 文首 B53a Q929：饮水自选份数，一次 5 分钟）：脚本仍按原「一次喝 500 毫升」口径，能喝 5 份就喝 5 份，不够喝能喝的最多份数。</summary>
    private ActionRequest Drink(string waterId)
    {
        for (var n = WaterUnitsPerDrink; n > 1; n--)
        {
            var r = ActionRequest.UseItem(waterId, n);
            if (E.CanStart(S, r) == null) return r;
        }
        return ActionRequest.UseItem(waterId);
    }

    /// <summary>B61a1（S12 D6 瓶装水在既有饮水入口进行）：从有净水的水瓶喝，仍按一次 500 毫升口径，不够喝瓶里实有。</summary>
    private ActionRequest? DrinkBottle(bool allowGround)
    {
        foreach (var b in S.Items.Where(i => i.ItemId == "water_bottle" && i.LiquidId == "clean_water" && i.LiquidMl >= 100 && (i.IsCarried || (allowGround && i.Owner == S.Ground))))
            for (var n = Math.Min(WaterUnitsPerDrink, b.LiquidMl / 100); n >= 1; n--)
            {
                var r = ActionRequest.UseInstance(b.InstanceId, n);
                if (E.CanStart(S, r) == null) return r;
            }
        return null;
    }

    private ActionRequest? NextNeed(bool sub)
    {
        var st = S.Stats;
        var allowGround = !(sub && S.Main?.Type == ActionType.Travel);
        bool Has(string id) => E.AvailableCount(S, id, allowGround, includeContainers: true) > 0;

        if (st.Hydration < 60 && Has("clean_water")) return Drink("clean_water");
        if (st.Hydration < 60 && DrinkBottle(allowGround) is ActionRequest fromBottle) return fromBottle;   // B61a1：开局净水在两只水瓶里（S15 D6）
        if (st.Hydration < 12 && Has("dirty_water")) return Drink("dirty_water");

        // 快要腐败的野果先吃
        var berry = E.UsableBatches(S, "berry", allowGround).FirstOrDefault();
        if (berry != null && st.Satiety < 90 && berry.ExpiresAt - S.GameMinute < 8 * 60) return ActionRequest.UseInstance(berry.InstanceId);

        if (st.Satiety < 60)
        {
            foreach (var f in new[] { "boiled_root", "cooked_root", "berry", "canned_food" })
                if (Has(f)) return ActionRequest.UseItem(f);
        }
        if (st.Health < 0.7 * st.HealthMax && Has("bandage") && S.BandageReadyAt <= S.GameMinute) return ActionRequest.UseItem("bandage");
        return null;
    }

    private void Needs()
    {
        for (var k = 0; k < 6; k++)
        {
            var r = NextNeed(sub: false);
            if (r == null || !Do(r)) return;
        }
    }

    // ───────────── 移动与物资 ─────────────

    private List<string>? Path(string to)
    {
        var prev = new Dictionary<string, string?> { [Here] = null };
        var q = new Queue<string>();
        q.Enqueue(Here);
        while (q.Count > 0)
        {
            var cur = q.Dequeue();
            if (cur == to) break;
            foreach (var e in E.Config.Edges.Where(e => e.Touches(cur) && S.UnlockedEdges.Contains(e.Id)))
            {
                var nx = e.Other(cur);
                if (prev.ContainsKey(nx)) continue;
                prev[nx] = cur;
                q.Enqueue(nx);
            }
        }
        if (!prev.ContainsKey(to)) return null;
        var path = new List<string>();
        for (var c = to; c != Here; c = prev[c]!) path.Insert(0, c);
        return path;
    }

    private bool GoTo(string loc)
    {
        if (Here == loc) return true;
        var p = Path(loc);
        if (p == null) return false;
        foreach (var step in p)
        {
            Needs();
            if (!Do(ActionRequest.Travel(step)) || Here != step) return false;
            MaybeHunt();
        }
        return true;
    }

    private void PickUpUseful()
    {
        foreach (var inst in S.Items.Where(i => i.Owner == Here && i.ReservedBy == null && !Junk.Contains(i.ItemId)).ToList())
        {
            if (E.IsSpoiled(S, inst)) continue;
            var w = E.Item(inst.ItemId).WeightGrams;
            var room = 18000 - E.CarriedGrams(S);
            var n = Math.Min(inst.Count, Math.Max(0, room / w));
            if (n > 0) E.DoInstant(S, InstantRequest.Pickup(inst.InstanceId, n));
        }
    }

    private void DropAtCamp()
    {
        foreach (var inst in S.Items.Where(i => i.IsCarried && !Keep.Contains(i.ItemId)).ToList())
            E.DoInstant(S, InstantRequest.Drop(inst.InstanceId, inst.Count));
        // 出行携带一份净水（B56：原 1 份 500 毫升＝5 份×100，不足按实有）
        var w = S.Items.FirstOrDefault(i => i.Owner == Camp && i.ItemId == "clean_water" && i.ReservedBy == null);
        if (w != null) E.DoInstant(S, InstantRequest.Pickup(w.InstanceId, Math.Min(WaterUnitsPerDrink, w.Count)));
        // B61a1：没有净水卡可带时，带一瓶最满的瓶装净水（开局净水在营地地面两只水瓶里；水瓶占卡位，只带一瓶）
        else if (S.Items.Where(i => i.Owner == Camp && i.ItemId == "water_bottle" && i.LiquidId == "clean_water" && i.LiquidMl > 0 && i.ReservedBy == null)
                     .OrderByDescending(i => i.LiquidMl).FirstOrDefault() is ItemInstance b)
            E.DoInstant(S, InstantRequest.Pickup(b.InstanceId, 1));
    }

    private void ReturnToCamp()
    {
        PickUpUseful();
        GoTo(Camp);
        DropAtCamp();
    }

    /// <summary>随身与营地的存量，锅里的水按锅所在计入。</summary>
    private int Stock(string id) => S.Items.Where(i => i.ItemId == id && !E.IsSpoiled(S, i))
        .Where(i => { var p = E.PlaceOf(S, i); return p == ItemInstance.Carried || p == Camp; })
        .Sum(i => i.Count)
        + S.Items.Where(i => i.ItemId == "water_bottle" && i.LiquidId == id && (i.IsCarried || i.Owner == Camp)).Sum(i => i.LiquidMl / 100);   // B61a1：瓶装水按 100 毫升一份计

    /// <summary>点火必须选定一把打火器（策划答复 2026-10-24 第 1 条）：脚本用随身或地面上的第一把。</summary>
    private ActionRequest IgniteRequest() => ActionRequest.Ignite(E.AccessibleTool(S, "lighter")?.InstanceId);

    private ItemInstance? CampPot() => S.Items.FirstOrDefault(i => i.ItemId == "pot" && E.PlaceOf(S, i) is var p && (p == ItemInstance.Carried || p == Camp));

    /// <summary>v0.4：取出火堆与锅里的成品放到营地地面，锅里未被预留的净水倒到地面（出行时才能带走）。</summary>
    private void CollectFromFire()
    {
        foreach (var done in S.Items.Where(i => (i.InFacility || i.InContainer) && (i.ItemId == "cooked_root" || i.ItemId == "boiled_root" || E.IsSpoiled(S, i))).ToList())
            if (E.PlaceOf(S, done) == Camp) E.DoInstant(S, InstantRequest.TakeOut(done.InstanceId, Camp));
        var pot = CampPot();
        if (pot == null) return;
        // B61a2b（S10 B61a Q1053 撤水卡）：锅里未被预留的净水不再倒成地面水卡，改为倒进营地／随身的瓶、壶（Q1109 互倒）
        if (E.ContainerLiquid(S, pot) == "clean_water")
            foreach (var row in E.PourTargets(S, pot).Where(r => E.FindItem(S, r.InstanceId) is ItemInstance c && !E.IsPot(c)).ToList())
                E.DoInstant(S, InstantRequest.PourWater(pot.InstanceId, row.InstanceId, 0));
    }

    /// <summary>不自动补水：把可用的脏水装进锅（半锅也能烧）。</summary>
    private void FillPotWithDirtyWater(ItemInstance pot)
    {
        foreach (var w in E.UsableBatches(S, "dirty_water", true))
        {
            var space = E.PotConfig(pot).CapacityUnits - E.PotUnits(S, pot.InstanceId);
            if (space <= 0 || E.PotLiquid(S, pot.InstanceId) == "clean_water") break;
            E.DoInstant(S, InstantRequest.FillPot(w.InstanceId, pot.InstanceId, Math.Min(space, w.Count)));
        }
    }

    /// <summary>
    /// v0.4 营地加工：有脏水就把锅放进火堆烧水；生块根放进空加工位直接烤（烤制无需净水，水分−2 由饮水补足）；
    /// 火堆有东西在加工时保持燃烧并等待30分钟推进世界时间，没有就熄火省燃料。
    /// </summary>
    private bool TendFire()
    {
        var fac = S.Locations[Camp].Facility;
        CollectFromFire();
        var pot = CampPot();
        var dirtyOutside = E.AvailableCount(S, "dirty_water", true);
        if (pot != null)
        {
            var inFire = pot.InFacility;
            var potDirty = E.PotLiquid(S, pot.InstanceId) == "dirty_water";
            if (dirtyOutside > 0 || potDirty)
            {
                FillPotWithDirtyWater(pot);
                if (!inFire) E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId));
            }
            else if (inFire && E.PotFood(S, pot.InstanceId).Count == 0)
                E.DoInstant(S, InstantRequest.TakeOut(pot.InstanceId, ItemInstance.Carried));
        }
        foreach (var root in E.UsableBatches(S, "raw_root", true).ToList())
        {
            var free = E.FireFreeSlots(S, Camp);
            if (free <= 0) break;
            E.DoInstant(S, InstantRequest.PutInFire(root.InstanceId, Math.Min(free, root.Count)));
        }
        var working = S.Locations[Camp].Facility.Processes.Any(p =>
        {
            var t = E.FindItem(S, p.TargetInstanceId);
            return t != null && !E.IsSpoiled(S, t) && E.ContentStatus(S, t) is var st && !st.StartsWith("缺水") && !st.StartsWith("待");
        });
        if (!working)
        {
            if (fac.FireLit) E.DoInstant(S, InstantRequest.Extinguish());
            return false;
        }
        if (fac.FuelMinutes < 35 && E.MaxWoodForFire(fac) > 0 && E.AvailableCount(S, "wood", true) > 0) E.DoInstant(S, InstantRequest.AddFuel());
        if (!fac.FireLit && !Do(IgniteRequest())) return false;
        return Do(ActionRequest.Wait(30));
    }

    private int Avail(string node) => S.Resources[node].Discovered ? S.Resources[node].Available ?? 99 : 0;

    // ───────────── 营地 ─────────────

    private bool CampWork()
    {
        var fac = S.Locations[Camp].Facility;
        if (TendFire()) return true;

        if (!fac.ShelterBuilt && Do(ActionRequest.Craft("shelter"))) return true;
        if (fac.ShelterBuilt && !fac.BedBuilt && Do(ActionRequest.Craft("bed"))) return true;
        if (fac.BedBuilt && Stock("hatchet") == 0 && Stock("wood") >= 4 && Do(ActionRequest.Craft("axe"))) return true;
        if (LowEnergy) return Do(ActionRequest.Rest(60));
        return false;
    }

    // ───────────── 每一步 ─────────────

    private void Step()
    {
        Needs();
        if (S.Progress.Dead) return;

        var night = Tod >= 20 * 60 + 30 || Tod < 5 * 60;
        if (night)
        {
            if (Here != Camp) { ReturnToCamp(); return; }
            if (CampWork()) return;
            if (S.Stats.Wakefulness < 80) Do(ActionRequest.Sleep(E.RestTierMinutes(S, ActionType.Sleep).Max()));   // B71（S13 D39）：按当前环境档位表取最长睡眠（无床 240、有床 480 分钟）
            else Do(ActionRequest.Wait(60));
            return;
        }

        if (Here != Camp) { ReturnToCamp(); return; }
        if (CampWork()) return;
        if (Tod < 6 * 60) { Do(ActionRequest.Wait(30)); return; }
        if (S.Stats.Wakefulness < 25) { Do(ActionRequest.Sleep(240)); return; }
        if (LowEnergy) { Do(ActionRequest.Rest(60)); return; }
        // B41e3：新版敌踪到期会主动开战（不再能绕行），重伤出门容易被一路打死——健康不到上限一半先在营地休息
        if (S.Stats.Health < 0.5 * S.Stats.HealthMax) { if (!Do(ActionRequest.Rest(60))) Do(ActionRequest.Wait(60)); return; }
        if (Tod > 18 * 60 + 30) { Do(ActionRequest.Wait(60)); return; }

        Trip();
    }

    /// <summary>
    /// B61a1（S05 D6：取水须装进所选容器）：原「取 3 次脏水卡」改为装满随身的锅（回营后照旧放火上烧开、倒出净水），
    /// 锅不在身上或已满就不取；水瓶只装净水，不拿来装脏水（倒水在 B61a2）。
    /// </summary>
    private void DrawAtStream()
    {
        for (var i = 0; i < 3 && PotCanDraw() is ItemInstance pot; i++)
            if (!Do(ActionRequest.DrawWater("water", pot.InstanceId))) return;
    }

    /// <summary>随身、未装净水且还有空的锅；没有为 null。</summary>
    private ItemInstance? PotCanDraw() => S.Items.FirstOrDefault(x => x.ItemId == "pot" && x.IsCarried
        && E.PotLiquid(S, x.InstanceId) != "clean_water" && E.PotUnits(S, x.InstanceId) < E.PotConfig(x).CapacityUnits);

    private void Trip()
    {
        var fac = S.Locations[Camp].Facility;
        var field = S.Locations["field"];
        var water = Stock("clean_water") + Stock("dirty_water");
        var food = Stock("cooked_root") + Stock("raw_root") + Stock("berry") + Stock("canned_food");

        if (field.Progress < 50) { GoTo("field"); Do(ActionRequest.Explore()); Do(ActionRequest.Explore()); ReturnToCamp(); return; }

        if (water < 6 * WaterUnitsPerDrink && PotCanDraw() != null && GoTo("stream"))   // B61a1：取水须装进容器（S05 D6），锅在身上有空才去取（锅还在火上烧就先做别的）   // B56：原 6 份×500＝30 份×100 毫升
        {
            DrawAtStream();
            ReturnToCamp();
            return;
        }

        var woods = S.Locations["woods"];
        var needWood = (!fac.ShelterBuilt && Stock("wood") < 5) || Stock("wood") < 3;
        if (needWood && GoTo("woods"))
        {
            while (woods.Progress < 25) { if (!Do(ActionRequest.Explore())) break; }   // B41b：被敌方接近打断、撤退离地后原地动作开不了就停，不空转
            for (var i = 0; i < 3 && Avail("wood") > 0; i++) Do(ActionRequest.Gather("wood"));
            ReturnToCamp();
            return;
        }

        var needFiber = (!fac.ShelterBuilt && Stock("fiber") < 4) || (!fac.BedBuilt && Stock("fiber") < 4);
        if (needFiber && GoTo("field"))
        {
            for (var i = 0; i < 2 && Avail("field_fiber") > 0; i++) Do(ActionRequest.Gather("field_fiber"));
            ReturnToCamp();
            return;
        }

        if (_route == Route.StreamAndRoots && food < 6 && Avail("roots") >= 2 && GoTo("field"))
        {
            while (Avail("roots") > 0 && Tod < 19 * 60) { if (!Do(ActionRequest.Gather("roots"))) break; }   // B41b：被敌方接近打断、撤退离地后原地动作开不了就停，不空转
            ReturnToCamp();
            return;
        }

        if (_route == Route.BerriesAndCaches && food < 8 && GoTo("woods"))
        {
            while (woods.Progress < 75) { if (!Do(ActionRequest.Explore())) break; }   // B41b：被敌方接近打断、撤退离地后原地动作开不了就停，不空转
            while (Avail("berries") > 0) { if (!Do(ActionRequest.Gather("berries"))) break; }   // B41b：被敌方接近打断、撤退离地后原地动作开不了就停，不空转
            ReturnToCamp();
            return;
        }

        // 探索与遗迹搜集
        foreach (var loc in new[] { "field", "woods", "stream", "village", "hardware", "clinic", "scrapyard" })
        {
            if (!S.Locations[loc].Discovered || Path(loc) == null) continue;
            var caches = E.Config.Resources.Where(r => r.LocationId == loc && r.IsCache && S.Resources[r.NodeId].Discovered && Avail(r.NodeId) > 0).ToList();
            if (S.Locations[loc].Progress >= 100 && caches.Count == 0 && S.Locations[loc].Visited) continue;
            if (!GoTo(loc)) continue;
            for (var i = 0; i < 2 && S.Locations[loc].Progress < 100; i++) Do(ActionRequest.Explore());
            foreach (var r in E.Config.Resources.Where(r => r.LocationId == loc && r.IsCache && S.Resources[r.NodeId].Discovered && Avail(r.NodeId) > 0))
                Do(ActionRequest.Gather(r.NodeId));
            ReturnToCamp();
            return;
        }

        // 无事可做：补充木材与食物
        if (GoTo("woods"))
        {
            for (var i = 0; i < 2 && Avail("wood") > 0; i++) Do(ActionRequest.Gather("wood"));
            if (Avail("berries") > 0) Do(ActionRequest.Gather("berries"));
            ReturnToCamp();
            return;
        }
        Do(ActionRequest.Wait(60));
    }
}
