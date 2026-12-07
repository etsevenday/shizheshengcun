using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a2a 变异测试补测（第一次 72.0%，dbb7bbb9..db9339a3；处理表见开发记录 B61a2a.9）。
/// 期望值均为策划案字面数字或发布配置：水瓶 500 毫升、分量水壶 2,000 毫升、金属锅 1,000 毫升、每份 100 毫升、每 100 毫升 100 克；
/// 盐水剂 净水5＋盐1；净水台 脏水20＋滤材1 → 净水20、30 分钟；陶窑 陶壳 黏土2＋木炭1；随身硬上限 30 公斤；supplyReady 净水≥15 份且熟食≥2（B61a-04／Q1055 A）。
/// </summary>
public class B61a2aMutationGapTests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Station = "water_station";
    private const string StationRecipe = "ex_station_water";
    private const string Lin = "npc_lin_zhao";
    private const string Tang = "npc_tang_li";

    protected override bool NoEnemyApproach => true;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);
    private static string Bag(string actor) => ItemInstance.CarriedOwner(actor);

    private static void NoContainers(GameState s) =>
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or "pot" || i.Owner.StartsWith("container:"));

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    /// <summary>起点：锅里放 counts 各一堆（不合堆，实例号递增）。</summary>
    private ItemInstance PotWith(GameState s, string owner, string? water, params int[] counts)
    {
        var pot = E.CreateItems(s, "pot", 1, owner).Single();
        foreach (var n in counts)
            s.Items.Add(new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = water!, Count = n, Owner = ItemInstance.ContainerOwner(pot.InstanceId) });
        return pot;
    }

    private static int PotMl(GameState s, ItemInstance pot) =>
        s.Items.Where(i => i.Owner == ItemInstance.ContainerOwner(pot.InstanceId)).Sum(i => i.Count) * 100;

    private void LeaveRoom(GameState s, int maxRoom)
    {
        var over = Cfg.Carry.HardGrams - maxRoom - E.CarriedGrams(s);
        var f = E.CreateItems(s, "fiber", 1, ItemInstance.Carried).Single();
        f.Count = (over + 99) / 100;
        var room = Cfg.Carry.HardGrams - E.CarriedGrams(s);
        Assert.That(room, Is.InRange(maxRoom - 99, maxRoom), "起点余量");
    }

    private static void LightFire(GameState s)
    {
        var f = s.Locations["camp"].Facility;
        f.FireLit = true;
        f.FuelMinutes = 240;
    }

    // ───────────── 互倒（Q1109、Q1142） ─────────────

    /// <summary>Q1109：同一件、非容器不能互倒「暂不支持此组合」；源只有 50 毫升「水分不足。」；源恰好 100 毫升可倒 100。</summary>
    [Test]
    public void Pour_SelfOrNonContainer_Unsupported_Exact100()
    {
        var s = New();
        NoContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var salt = E.CreateItems(s, "salt", 1, ItemInstance.Carried).Single();
        E.PourMaxMl(s, b, b, out var self);
        Assert.That(self, Is.EqualTo("暂不支持此组合"));
        E.PourMaxMl(s, b, salt, out var nonDst);
        Assert.That(nonDst, Is.EqualTo("暂不支持此组合"));
        E.PourMaxMl(s, salt, b, out var nonSrc);
        Assert.That(nonSrc, Is.EqualTo("暂不支持此组合"));

        var jug = Make(s, Canteen, s.Ground);
        var half = Make(s, Bottle, ItemInstance.Carried, Clean, 50);
        Assert.That(E.PourMaxMl(s, half, jug, out var shortWhy), Is.EqualTo(0));
        Assert.That(shortWhy, Is.EqualTo("水分不足。"));
        var one = Make(s, Bottle, ItemInstance.Carried, Clean, 100);
        Assert.That(E.PourMaxMl(s, one, jug, out var oneWhy), Is.EqualTo(100));
        Assert.That(oneWhy, Is.Null);
        Assert.That(E.PourTargetsBlocked(s, one), Is.Null, "恰好 100 毫升的源有目标");
        Ok(E.DoInstant(s, InstantRequest.PourWater(one.InstanceId, jug.InstanceId, 100)));
        Assert.That((one.LiquidMl, jug.LiquidMl), Is.EqualTo((0, 100)));
    }

    /// <summary>Q1109：两件的门槛分别生效——源不在可操作处报源的原因，目标被占用报目标的原因，两件都不行时先报源。</summary>
    [Test]
    public void Pour_BlockedSourceThenTarget()
    {
        var s = New();
        NoContainers(s);
        var ok = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var far = Make(s, Bottle, "village", Clean, 500);
        var held = Make(s, Canteen, s.Ground);
        held.ReservedBy = 99;   // 起点：被别的行动占用
        E.PourMaxMl(s, far, Make(s, Canteen, s.Ground), out var src);
        Assert.That(src, Is.EqualTo("只能操作随身或当前地面的水壶"));
        E.PourMaxMl(s, ok, held, out var dst);
        Assert.That(dst, Is.EqualTo("行动占用：这个水壶正被使用"));
        E.PourMaxMl(s, far, held, out var both);
        Assert.That(both, Is.EqualTo("只能操作随身或当前地面的水壶"), "两件都不行时先报源");
    }

    /// <summary>Q1109（Q1056 A 30 公斤）：随身余量 100—199 克时只能接 100 毫升（整百）。</summary>
    [Test]
    public void Pour_Weight_Room100()
    {
        var s = New();
        NoContainers(s);
        var jug = Make(s, Canteen, ItemInstance.Carried);
        var src = Make(s, Bottle, s.Ground, Clean, 500);
        LeaveRoom(s, 199);
        Assert.That(E.PourMaxMl(s, src, jug, out var why), Is.EqualTo(100));
        Assert.That(why, Is.Null);
    }

    /// <summary>
    /// Q1109：没有合法目标时按「超重 → 已满 → 混装」取原因——随身空壶因 30 公斤接不了、地面瓶已满时报「装入后携带将超过30公斤」。
    /// </summary>
    [Test]
    public void PourTargetsBlocked_OverweightBeforeFull()
    {
        var s = New();
        NoContainers(s);
        var src = Make(s, Bottle, s.Ground, Clean, 500);
        Make(s, Canteen, ItemInstance.Carried);
        Make(s, Bottle, s.Ground, Clean, 500);
        LeaveRoom(s, 99);
        Assert.That(E.PourTargets(s, src), Is.Empty);
        Assert.That(E.PourTargetsBlocked(s, src), Is.EqualTo("装入后携带将超过30公斤"));
    }

    /// <summary>Q1109 目标范围：别处地面的锅、别处火堆里的锅都不是目标（没有别的容器「需要可装水的容器。」）；同处的目标按实例号排。</summary>
    [Test]
    public void PourTargets_OnlyHere_OrderedByInstance()
    {
        var s = New();
        NoContainers(s);
        var src = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        E.CreateItems(s, "pot", 1, "village");
        E.CreateItems(s, "pot", 1, "facility:village:fire");   // 起点：别处火堆里的锅
        Assert.That(E.PourTargetsBlocked(s, src), Is.EqualTo("需要可装水的容器。"));
        var a = Make(s, Bottle, s.Ground);
        var b = Make(s, Bottle, s.Ground);
        Assert.That(E.PourTargets(s, src).Select(r => r.InstanceId), Is.EqualTo(new[] { a.InstanceId, b.InstanceId }));
    }

    /// <summary>Q1109：精确数量的拒绝句「请输入 1 到 {上限} 之间的整数。」（上限按份）；目标不在了「容器已变，请重选。」。</summary>
    [Test]
    public void PourWater_RangeText_And_MissingTarget()
    {
        var s = New();
        NoContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var jug = Make(s, Canteen, s.Ground);
        var odd = E.DoInstant(s, InstantRequest.PourWater(b.InstanceId, jug.InstanceId, 250));
        Assert.That((odd.Ok, odd.Reason), Is.EqualTo((false, "请输入 1 到 5 之间的整数。")));
        var over = E.DoInstant(s, InstantRequest.PourWater(b.InstanceId, jug.InstanceId, 600));
        Assert.That((over.Ok, over.Reason), Is.EqualTo((false, "请输入 1 到 5 之间的整数。")));
        var gone = E.DoInstant(s, InstantRequest.PourWater(b.InstanceId, 999999, 100));
        Assert.That((gone.Ok, gone.Reason), Is.EqualTo((false, "容器已变，请重选。")));
        Assert.That(b.LiquidMl, Is.EqualTo(500));
    }

    /// <summary>Q1142：锅里分两堆（200、300）时倒出 300：先按实例号用完第一堆、再从第二堆取 100，锅余 200；倒空后锅里不留 0 份的水。</summary>
    [Test]
    public void PourFromPot_Partial_TwoStacks_EmptyLeavesNothing()
    {
        var s = New();
        NoContainers(s);
        var pot = PotWith(s, ItemInstance.Carried, Clean, 2, 3);
        var jug = Make(s, Canteen, s.Ground);
        Ok(E.DoInstant(s, InstantRequest.PourWater(pot.InstanceId, jug.InstanceId, 300)));
        Assert.That((PotMl(s, pot), jug.LiquidMl), Is.EqualTo((200, 300)));
        var left = s.Items.Where(i => i.Owner == ItemInstance.ContainerOwner(pot.InstanceId)).ToList();
        Assert.That(left.Count, Is.EqualTo(1));
        Assert.That(left[0].Count, Is.EqualTo(2));
        Ok(E.DoInstant(s, InstantRequest.PourWater(pot.InstanceId, jug.InstanceId, 200)));
        Assert.That(s.Items.Any(i => i.Owner == ItemInstance.ContainerOwner(pot.InstanceId)), Is.False, "倒空不留 0 份");
        Assert.That(E.ContainerLiquid(s, pot), Is.Null);
    }

    /// <summary>
    /// 设施与烹饪案 5.2／第 6 节沿用：脏水倒进火上正在净化的锅「整锅净化进度清零」并写「金属锅追加脏水，整锅净化进度清零。」；
    /// 从正在净化的锅倒出也清零。对照：倒进空的火上锅立刻开始净化记录。
    /// </summary>
    [Test]
    public void PourWithPotOnFire_RestartAndInterrupt()
    {
        var s = New();
        NoContainers(s);
        LightFire(s);
        var pot = PotWith(s, ItemInstance.Carried, null);
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var b1 = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        Ok(E.DoInstant(s, InstantRequest.PourWater(b1.InstanceId, pot.InstanceId, 300)));
        Assert.That(E.ProcessOf(s, pot), Is.Not.Null, "倒进火上空锅立刻有净化记录");
        E.ProcessOf(s, pot)!.HeatDoneMinutes = 10;   // 起点：已加热 10 分钟
        Ok(E.DoInstant(s, InstantRequest.PourWater(b1.InstanceId, pot.InstanceId, 100)));
        Assert.That(E.ProcessOf(s, pot)!.HeatDoneMinutes, Is.EqualTo(0));
        Assert.That(s.Log.Last().Text, Is.EqualTo("金属锅追加脏水，整锅净化进度清零。"));
        var logs = s.Log.Count;
        Ok(E.DoInstant(s, InstantRequest.PourWater(b1.InstanceId, pot.InstanceId, 100)));   // 进度已是 0 时追加：没有可清的进度，不写追加句
        Assert.That(s.Log.Skip(logs).Select(l => l.Text), Is.EqualTo(new[] { "从瓶装脏水倒脏水100毫升到金属锅。" }));

        E.ProcessOf(s, pot)!.HeatDoneMinutes = 10;
        var out1 = Make(s, Bottle, s.Ground);
        Ok(E.DoInstant(s, InstantRequest.PourWater(pot.InstanceId, out1.InstanceId, 100)));
        Assert.That((out1.LiquidMl, E.ProcessOf(s, pot)!.HeatDoneMinutes), Is.EqualTo((100, 0)));
    }

    /// <summary>对照：从火上正在净化的脏水锅倒出到瓶里只是中断（进度清零），不写「追加…整锅净化进度清零。」句。</summary>
    [Test]
    public void PourOutOfPurifyingPot_InterruptOnly_NoAppendLine()
    {
        var s = New();
        NoContainers(s);
        LightFire(s);
        var pot = PotWith(s, ItemInstance.Carried, Dirty, 3);
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        E.ProcessOf(s, pot)!.HeatDoneMinutes = 10;
        var empty = Make(s, Bottle, s.Ground);
        var logs = s.Log.Count;
        Ok(E.DoInstant(s, InstantRequest.PourWater(pot.InstanceId, empty.InstanceId, 100)));
        Assert.That(E.ProcessOf(s, pot)!.HeatDoneMinutes, Is.EqualTo(0));
        Assert.That(s.Log.Skip(logs).Select(l => l.Text), Is.EqualTo(new[] { "从金属锅倒脏水100毫升到空水瓶。" }), "倒出不写追加句");
    }

    /// <summary>战斗中锅不能参与倒水「战斗中不能整理物品或饮水」。</summary>
    [Test]
    public void PourPot_InBattle_Blocked()
    {
        var s = New();
        NoContainers(s);
        var pot = PotWith(s, ItemInstance.Carried, Clean, 3);
        var w = E.DebugSpawnEnemy(s, "shambler", "camp");
        Assert.That(E.DebugStartBattle(s, new[] { w.Id }, GameEngine.FearEncounter), Is.True);
        Assert.That(E.PourContainerBlocked(s, pot), Is.EqualTo("战斗中不能整理物品或饮水"));
    }

    /// <summary>
    /// Q1109（supplyReady 沿 Q1055 A 计数）：在别处把地面瓶里的水倒进随身壶后，随身净水达 15 份、熟食 2 份，立刻记 supplyReady。
    /// </summary>
    [Test]
    public void Pour_UpdatesSupplyFlag()
    {
        var s = New();
        NoContainers(s);
        s.Items.RemoveAll(i => i.ItemId == Clean);
        E.DebugMapTeleport(s, "village");
        if (s.Locations["village"].Progress < 100) E.DebugSetProgress(s, "village", 100);
        ReadDialogues(s);
        E.CreateItems(s, "cooked_root", 2, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Clean, 1000);
        var src = Make(s, Bottle, s.Ground, Clean, 500);
        E.UpdateFlags(s);
        Assert.That(s.Progress.Flags.Contains("supplyReady"), Is.False, "起点：随身 10 份");
        Ok(E.DoInstant(s, InstantRequest.PourWater(src.InstanceId, jug.InstanceId, 500)));
        Assert.That(s.Progress.Flags.Contains("supplyReady"), Is.True);
    }

    // ───────────── 拖放（Q1109、Q1142） ─────────────

    /// <summary>Q1142：锅里的水拖到瓶卡上不合法（混装）静默；瓶整卡拖到不合法瓶卡上不静默（回落原整理）。</summary>
    [Test]
    public void Drop_PotWaterOntoCard_MixedQuiet_CardFallsThrough()
    {
        var s = New();
        NoContainers(s);
        var pot = PotWith(s, ItemInstance.Carried, Dirty, 3);
        var water = s.Items.Single(i => i.Owner == ItemInstance.ContainerOwner(pot.InstanceId));
        var cleanBottle = Make(s, Bottle, s.Ground, Clean, 300);
        var mixed = E.ResolveDrop(s, DropSource.Parse($"potchild:{water.InstanceId}")!, DropTarget.Parse($"card:{cleanBottle.Owner}|{Bottle}|{cleanBottle.InstanceId}")!);
        Assert.That((mixed.Ok, mixed.Silent), Is.EqualTo((false, true)));
        var dirtyBottle = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var card = E.ResolveDrop(s, DropSource.Parse($"card:{dirtyBottle.Owner}|{Bottle}|{dirtyBottle.InstanceId}")!, DropTarget.Parse($"card:{cleanBottle.Owner}|{Bottle}|{cleanBottle.InstanceId}")!);
        Assert.That(card.Silent, Is.False);
        Assert.That(card.Verb, Is.Not.EqualTo(DropVerb.Pour));
    }

    /// <summary>锅里的食材拖到另一口锅不是倒水，仍是原句「先把它从原来的锅里取出来」（锅里同时有水也一样）。</summary>
    [Test]
    public void Drop_PotFoodOntoPot_NotPour()
    {
        var s = New();
        NoContainers(s);
        var a = PotWith(s, ItemInstance.Carried, Clean, 3);
        var root = E.CreateItems(s, "raw_root", 1, ItemInstance.ContainerOwner(a.InstanceId)).Single();
        var b = PotWith(s, s.Ground, null);
        var d = E.ResolveDrop(s, DropSource.Parse($"potchild:{root.InstanceId}")!, DropTarget.Parse($"potfill:{b.InstanceId}")!);
        Assert.That((d.Ok, d.Reason), Is.EqualTo((false, "先把它从原来的锅里取出来")));
        Assert.That(d.Verb, Is.Not.EqualTo(DropVerb.Pour));
    }

    // ───────────── 配方用水（Q1108、Q1177） ─────────────

    private GameState Medical()
    {
        var s = New();
        NoContainers(s);
        s.Items.RemoveAll(i => i.ItemId is Clean or Dirty or "salt");
        E.DebugBuildAllWorkshops(s);
        s.Skills["medicine"].Level = 1;
        return s;
    }

    /// <summary>
    /// Q1108 来源资格：装净水、未预留、可取 ≥100 毫升的瓶壶才算（恰好 100 毫升算 1 份）；脏水瓶、被预留的瓶不算。
    /// </summary>
    [Test]
    public void CraftWater_EligibleContainers()
    {
        var s = Medical();
        Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var reserved = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        reserved.ReservedBy = 99;   // 起点：被别的行动预留
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(0));
        Assert.That(E.OwnCraftWaterContainers(s), Is.Empty);
        var one = Make(s, Bottle, s.Ground, Clean, 100);
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(1));
        Assert.That(E.OwnCraftWaterContainers(s).Select(c => c.InstanceId), Is.EqualTo(new[] { one.InstanceId }));
    }

    /// <summary>
    /// Q1108 顺序：先随身、再地面（随身 400 多于地面 200 也先用随身）；同处同量按实例号。盐水剂 500：随身 400 全取、地面取 100。
    /// </summary>
    [Test]
    public void CraftWater_CarriedBeforeGround_TieByInstance()
    {
        var s = Medical();
        Make(s, Bottle, ItemInstance.Carried, Clean, 400);
        Make(s, Bottle, s.Ground, Clean, 200);
        Assert.That(E.CraftWaterLines(s, E.Recipe("make_saline"), 1, null), Is.EqualTo(new[] { "瓶装净水（随身）取400毫升", "瓶装净水（地面）取100毫升" }));

        var t = Medical();
        E.CreateItems(t, "salt", 1, t.Ground);
        var first = Make(t, Bottle, ItemInstance.Carried, Clean, 300);
        var second = Make(t, Bottle, ItemInstance.Carried, Clean, 300);
        Start(t, ActionRequest.Craft("make_saline"));
        Run(t);
        Assert.That((first.LiquidMl, second.LiquidMl), Is.EqualTo((0, 100)), "同量先用实例号小的");
    }

    /// <summary>Q1108：两份盐水剂要 1,000 毫升——来源行与开工预留都按份数乘；完成后随身瓶 500、地面壶 500 都扣到。</summary>
    [Test]
    public void CraftWater_TwoBatches()
    {
        var s = Medical();
        E.CreateItems(s, "salt", 2, s.Ground);
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var jug = Make(s, Canteen, s.Ground, Clean, 2000);
        Assert.That(E.CraftWaterLines(s, E.Recipe("make_saline"), 2, null), Is.EqualTo(new[] { "瓶装净水（随身）取500毫升", "分量水壶（地面）取500毫升" }));
        Start(s, ActionRequest.Craft("make_saline", null, null, 2));
        Assert.That((E.ContainerHeldMl(s, b), E.ContainerHeldMl(s, jug)), Is.EqualTo((500, 500)));
        Run(s);
        Assert.That((b.LiquidMl, jug.LiquidMl), Is.EqualTo((0, 1500)));
        Assert.That(Count(s, "saline"), Is.EqualTo(2));
    }

    /// <summary>
    /// Q1108／Q1177：本人没水，林昭瓶 500 → 报价只从瓶取 5 份；开工瓶只按毫升预留 500、不移到工作地面；完成后瓶空、仍在林昭身上。
    /// B61a2b 改（S10 B61a Q1053 撤水卡）：原起点另有林昭 2 份净水卡且先用（Q596 转到工作地面，过渡期开发假设），水卡撤除后去掉；
    /// 报价由（水卡 2、瓶 3）改为（瓶 5），瓶预留 300→500、终值 200→0。
    /// </summary>
    [Test]
    public void CompanionWater_ContainerOnly_StaysWithCompanion()
    {
        var s = Party();
        E.CreateItems(s, "salt", 1, s.Ground);
        var bottle = Make(s, Bottle, Bag(Lin), Clean, 500);
        var q = E.CraftCompanionQuote(s, E.Recipe("make_saline"), 1, true);
        Assert.That(q.Takes.Select(t => (t.ItemId, t.FromContainer, t.Count)), Is.EqualTo(new[] { (Clean, true, 5) }));
        Assert.That(E.CraftWaterLines(s, E.Recipe("make_saline"), 1, q), Is.EqualTo(new[] { "瓶装净水（林昭随身）取500毫升" }));
        var res = E.Start(s, new ActionRequest { Type = ActionType.Craft, TargetId = "make_saline", UseCompanions = true, SupplyKey = q.Key });
        Assert.That(res.Ok, Is.True, res.Reason);
        Assert.That(E.ContainerHeldMl(s, bottle), Is.EqualTo(500));
        Assert.That(bottle.Owner, Is.EqualTo(Bag(Lin)), "瓶不移到工作地面");
        Run(s);
        Assert.That((bottle.LiquidMl, bottle.Owner), Is.EqualTo((0, Bag(Lin))));
        Assert.That(Count(s, "saline"), Is.EqualTo(1));
    }

    /// <summary>Q1177 只管净水：本人净水够、只缺盐时，同伴那份只取盐，不从同伴瓶壶取水。</summary>
    [Test]
    public void CompanionQuote_NonWaterShort_NoWaterTakes()
    {
        var s = Party();
        Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        E.CreateItems(s, "salt", 1, Bag(Lin));
        Make(s, Canteen, Bag(Lin), Clean, 1000);
        var q = E.CraftCompanionQuote(s, E.Recipe("make_saline"), 1, true);
        Assert.That(q.Takes.Select(t => (t.ItemId, t.FromContainer, t.Count)), Is.EqualTo(new[] { ("salt", false, 1) }));
    }

    /// <summary>Q1177：同伴之间按队伍顺序，同一人同量的瓶按实例号——林昭两瓶各 300、唐黎一瓶 500，要 500：林昭第一瓶 300、第二瓶 200。</summary>
    [Test]
    public void CompanionContainers_TieByInstance()
    {
        var s = Party();
        E.CreateItems(s, "salt", 1, s.Ground);
        var a = Make(s, Bottle, Bag(Lin), Clean, 300);
        var b = Make(s, Bottle, Bag(Lin), Clean, 300);
        var t = Make(s, Bottle, Bag(Tang), Clean, 500);
        var q = E.CraftCompanionQuote(s, E.Recipe("make_saline"), 1, true);
        Assert.That(q.Takes.Select(x => (x.InstanceId, x.Count)), Is.EqualTo(new[] { (a.InstanceId, 3), (b.InstanceId, 2) }));
        Assert.That(t.LiquidMl, Is.EqualTo(500));
    }

    /// <summary>
    /// Q1108「锅水不计」：手工配方的可用份数不算离火锅里的净水；固定净水台（Q1110）算离火锅。
    /// B61a2b 改（S10 B61a Q1053 撤水卡）：原「地面 3 份脏水卡也算」改为地面 300 毫升脏水的水瓶（同算 3 份）；另验散落水卡不再计入（7 不变）。
    /// </summary>
    [Test]
    public void RecipeOwnCount_PotOnlyForStation_GroundBottleCounts()
    {
        var s = Medical();
        PotWith(s, ItemInstance.Carried, Clean, 5);
        Assert.That(E.RecipeOwnCount(s, E.Recipe("make_saline"), Clean), Is.EqualTo(0));
        PotWith(s, ItemInstance.Carried, Dirty, 4);
        Make(s, Bottle, s.Ground, Dirty, 300);
        E.CreateItems(s, Dirty, 3, s.Ground);   // 散落水卡（不再产生；只验不计）
        Assert.That(E.RecipeOwnCount(s, E.Recipe(StationRecipe), Dirty), Is.EqualTo(7));
    }

    /// <summary>Q1108：有配方预留水的瓶（暂存工作里的预留同样算）不能整只丢水「物品被占用，不能丢弃。」；对照：没有预留时可丢。</summary>
    [Test]
    public void DiscardWater_HeldByStashedWork_Busy()
    {
        var s = New();
        NoContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Assert.That(E.DiscardViewOf(s, DiscardTarget.CanteenWater(b.InstanceId)).Blocked, Is.Null);
        s.StashedWork = new ActionState { ActionId = 77, Type = ActionType.Craft };
        s.StashedWork.WaterHolds.Add(new WaterHold { ContainerId = b.InstanceId, Ml = 300 });   // 起点：暂存的制作预留了 300 毫升
        Assert.That(E.DiscardViewOf(s, DiscardTarget.CanteenWater(b.InstanceId)).Blocked, Is.EqualTo("物品被占用，不能丢弃。"));
    }

    // ───────────── 水瓶给同行者喝（Q1133） ─────────────

    /// <summary>Q1133：给同行者喝水瓶里的水，结果句写喝前的三态名「瓶装净水」；水壶照旧「分量水壶」。</summary>
    [Test]
    public void Feed_Bottle_ResultUsesBottleName()
    {
        var s = Party();
        foreach (var a in s.Actors.Values) a.Stats.Hydration = 50;
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var req = new FeedRequest { TargetActorId = Lin, SourceActorId = GameState.PlayerId, InstanceId = b.InstanceId, WaterUnits = 1 };
        var preview = E.FeedPreview(s, req);
        Assert.That(preview.Feed!.ResultText, Does.Contain("瓶装净水"));
        Assert.That(preview.Feed.ResultText, Does.Not.Contain("水瓶"));
        Ok(E.Feed(s, req));
        Run(s);
        Assert.That(s.Log.Any(l => l.Text.Contains("瓶装净水")), Is.True);
        var jug = Make(s, Canteen, ItemInstance.Carried, Clean, 500);
        var before = s.Log.Count;
        Ok(E.Feed(s, new FeedRequest { TargetActorId = Lin, SourceActorId = GameState.PlayerId, InstanceId = jug.InstanceId, WaterUnits = 1 }));
        Run(s);
        Assert.That(s.Log.Skip(before).Any(l => l.Text.Contains("分量水壶")), Is.True);
    }

    private GameState Party()
    {
        var s = Medical();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        E.DebugRecruit(s, Tang);
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin, Tang }), "起点：两名同行、编队顺序");
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or Clean or Dirty or "salt" || i.Owner.StartsWith("container:"));
        return s;
    }

    // ───────────── 净水台（Q1110—Q1112、Q1141、Q1178、B61a-01） ─────────────

    private GameState Workshop()
    {
        var s = New();
        s.Skills["crafting"].Level = 3;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        E.DebugBuildAllWorkshops(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or Dirty or "filter_media" or "ceramic_shell" or Clean);
        NoContainers(s);
        return s;
    }

    private List<StationBatch> Batches(GameState s, string station = Station) => E.FacOf(s, s.Ground)!.StationBatches.Where(b => b.StationId == station).ToList();

    private int GridMl(GameState s, StationBatch b, string water) =>
        E.StationBatchInputs(s, s.Ground, b).Where(i => i.ItemId == water).Sum(i => i.Count) * 100;

    private string Stamp(GameState s, StationBatch b) => E.StationTakeStamp(s, s.Ground, Station, b.BatchId);

    private StationBatch OneBatch(GameState s, string req)
    {
        E.CreateItems(s, "filter_media", 1, s.Ground);
        var src = Make(s, Canteen, s.Ground, Dirty, 2000);
        Ok(E.StartStationBatch(s, StationRecipe, req));
        s.Items.Remove(src);   // 起点：投料用的空壶拿走
        return Batches(s).Last();
    }

    private void Finish(GameState s) => AdvanceTo(s, s.GameMinute + 30);

    /// <summary>
    /// Q1110 投料顺序：先随身（随身壶 1,800 比地面瓶 300 多也先用）；同处先余水少的（随身瓶 400 先于随身壶）。
    /// </summary>
    [Test]
    public void StationFeed_CarriedFirst_LessFirst()
    {
        var s = Workshop();
        E.CreateItems(s, "filter_media", 1, s.Ground);
        Make(s, Canteen, ItemInstance.Carried, Dirty, 1800);
        Make(s, Bottle, s.Ground, Dirty, 300);
        Assert.That(E.StationWaterLines(s, E.Recipe(StationRecipe), 1), Is.EqualTo(new[] { "分量水壶（随身）取1800毫升", "瓶装脏水（地面）取200毫升" }));

        var t = Workshop();
        E.CreateItems(t, "filter_media", 1, t.Ground);
        Make(t, Canteen, ItemInstance.Carried, Dirty, 1800);
        Make(t, Bottle, ItemInstance.Carried, Dirty, 400);
        Assert.That(E.StationWaterLines(t, E.Recipe(StationRecipe), 1), Is.EqualTo(new[] { "瓶装脏水（随身）取400毫升", "分量水壶（随身）取1600毫升" }));
    }

    /// <summary>
    /// Q1110：同量按实例号，先扣第一瓶；恰好 100 毫升的瓶也能供。
    /// B61a2b 改（S10 B61a Q1053 撤水卡）：原起点用地面 13 份／19 份脏水卡先用、只从容器补缺口（过渡期开发假设），水卡撤除后改为地面 1,300 毫升／1,900 毫升的分量水壶。
    /// 第一段来源行：随身两瓶先于地面（Q1108 顺序）、同量按实例号 → 瓶 500、瓶 500、地面壶 1,000（原「瓶 500、瓶 200」，两瓶终值 0、300 → 0、0）；
    /// 第二段：随身没有，地面壶 1,900 与 100 毫升的瓶同处，余水少的瓶先用（候选顺序瓶在前，原只列那只瓶）。
    /// </summary>
    [Test]
    public void StationFeed_TieByInstance_Exact100()
    {
        var s = Workshop();
        E.CreateItems(s, "filter_media", 1, s.Ground);
        var jug = Make(s, Canteen, s.Ground, Dirty, 1300);
        var a = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var b = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        Assert.That(E.StationWaterLines(s, E.Recipe(StationRecipe), 1), Is.EqualTo(new[] { "瓶装脏水（随身）取500毫升", "瓶装脏水（随身）取500毫升", "分量水壶（地面）取1000毫升" }));
        Ok(E.StartStationBatch(s, StationRecipe, "w"));
        Assert.That((a.LiquidMl, b.LiquidMl, jug.LiquidMl), Is.EqualTo((0, 0, 300)));

        var t = Workshop();
        E.CreateItems(t, "filter_media", 1, t.Ground);
        Make(t, Canteen, t.Ground, Dirty, 1900);
        var one = Make(t, Bottle, t.Ground, Dirty, 100);
        Assert.That(E.StationWaterContainers(t, Dirty).First().InstanceId, Is.EqualTo(one.InstanceId), "余水少的先用");
        Ok(E.StartStationBatch(t, StationRecipe, "w"));
        Assert.That(one.LiquidMl, Is.EqualTo(0));
    }

    /// <summary>Q1110：投 2 批要 4,000 毫升——来源行按批数（随身壶 2,000＋地面壶 2,000）。</summary>
    [Test]
    public void StationFeed_TwoBatches()
    {
        var s = Workshop();
        E.CreateItems(s, "filter_media", 2, s.Ground);
        Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        Make(s, Canteen, s.Ground, Dirty, 2000);
        Assert.That(E.StationWaterLines(s, E.Recipe(StationRecipe), 2), Is.EqualTo(new[] { "分量水壶（随身）取2000毫升", "分量水壶（地面）取2000毫升" }));
    }

    /// <summary>
    /// Q1141：补投后本格的水由余水 1,500 与新补 500 两堆组成，格内水行按合计写「脏水2000毫升」；补投预览只列非水余料（容器补的水另列来源行）。
    /// B61a2b 改（S10 B61a Q1053 撤水卡）：原先验地面 10 份脏水卡时写「…，再从随身与当前地面取脏水×5」，水卡撤除后这一分句不再出现；改验散落水卡也不写进这句。
    /// </summary>
    [Test]
    public void StationRefill_RowSumsStacks_RefillTextNoWater()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Ok(E.TakeStationWater(s, s.Ground, Station, b.BatchId, Dirty, Make(s, Bottle, s.Ground).InstanceId, Stamp(s, b), "t"));
        s.Items.RemoveAll(i => i.ItemId == Bottle);
        E.CreateItems(s, Dirty, 10, s.Ground);
        var rc = E.Recipe(StationRecipe);
        Assert.That(E.StationRefillText(s, rc, 1), Is.EqualTo("先用余料滤材×1"), "散落水卡不再计入");
        s.Items.RemoveAll(i => i.ItemId == Dirty && i.Owner == s.Ground);
        Make(s, Canteen, s.Ground, Dirty, 1000);
        Assert.That(E.StationRefillText(s, rc, 1), Is.EqualTo("先用余料滤材×1"), "容器补的水不写进这句（另列来源行）");
        Ok(E.StartStationBatch(s, StationRecipe, "re"));
        var now = Batches(s).Single();
        Assert.That(E.StationWaterRows(s, s.Ground, now).Select(r => r.Text), Is.EqualTo(new[] { "脏水2000毫升" }));
    }

    /// <summary>
    /// Q1111「批次自行中止时，仍可取回的脏水同样留在原格」：滤材在加工中丢了，到点本批失败——脏水 2,000 留格（余料条目）；
    /// 余料只有水时，补投预览「从随身与当前地面取滤材×1」。
    /// </summary>
    [Test]
    public void StationFail_WaterOnly_StaysInGrid_RefillText()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        s.Items.RemoveAll(i => i.ItemId == "filter_media");   // 起点：批内滤材丢失
        Finish(s);
        Assert.That(Batches(s).Count, Is.EqualTo(1));
        Assert.That((b.Residual, b.Finished, GridMl(s, b, Dirty)), Is.EqualTo((true, false, 2000)));
        Assert.That(Count(s, Dirty, s.Ground), Is.EqualTo(0));
        Assert.That(E.StationRefillText(s, E.Recipe(StationRecipe), 1), Is.EqualTo("从随身与当前地面取滤材×1"), "非水原料按配方要求列，不按手上张数截");
        E.CreateItems(s, "filter_media", 1, s.Ground);
        Assert.That(E.StationRefillText(s, E.Recipe(StationRecipe), 1), Is.EqualTo("从随身与当前地面取滤材×1"));
    }

    /// <summary>Q1111：脏水少了 500（加工中被取走一部分）到点失败——余下 1,500 留格，滤材回地面。</summary>
    [Test]
    public void StationFail_WaterShort_FilterToGround()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        E.StationBatchInputs(s, s.Ground, b).Single(i => i.ItemId == Dirty).Count = 15;   // 起点：批内脏水只剩 1,500
        Finish(s);
        Assert.That((b.Residual, GridMl(s, b, Dirty)), Is.EqualTo((true, 1500)));
        Assert.That(E.StationBatchInputs(s, s.Ground, b).Any(i => i.ItemId == "filter_media"), Is.False);
        Assert.That(Count(s, "filter_media", s.Ground), Is.EqualTo(1));
    }

    /// <summary>对照（陶窑没有水）：黏土少了到点失败，余下原料照原回地面、本批记录删除。</summary>
    [Test]
    public void KilnFail_InputsToGround()
    {
        var s = Workshop();
        E.CreateItems(s, "clay", 2, s.Ground);
        E.DebugStationFuel(s, "kiln", "charcoal", 1);
        Ok(E.StartStationBatch(s, "ex_ceramic_shell", "k"));
        var k = Batches(s, "kiln").Single();
        E.StationBatchInputs(s, s.Ground, k).Single(i => i.ItemId == "clay").Count = 1;   // 起点：批内黏土只剩 1
        AdvanceTo(s, s.GameMinute + k.RequiredMinutes);
        Assert.That(Batches(s, "kiln"), Is.Empty);
        Assert.That(Count(s, "clay", s.Ground), Is.EqualTo(1));
    }

    /// <summary>B61a-01：成品格行「批次1 · 净水台处理脏水 · 成品」；接走一部分后仍是成品格（不变余料）。落点句按配方：净水台写成品格、陶窑写地面。</summary>
    [Test]
    public void Finished_RowText_StaysFinishedAfterPartialTake_OutputText()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Finish(s);
        Assert.That(E.StationBatchRow(s, b, 1), Is.EqualTo("批次1 · 净水台处理脏水 · 成品"));
        Assert.That(s.Log.Any(l => l.Text.StartsWith("临时营地固定净水台：净水2000毫升已完成，留在成品格；")), Is.True);
        Ok(E.TakeStationWater(s, s.Ground, Station, b.BatchId, Clean, Make(s, Bottle, s.Ground).InstanceId, Stamp(s, b), "t"));
        Assert.That((b.Finished, b.Residual), Is.EqualTo((true, false)));
        Assert.That(E.StationWaterRows(s, s.Ground, b).Single().Text, Is.EqualTo("净水1500毫升"));
        Assert.That(E.StationOutputGround(s, s.Ground, StationRecipe), Is.EqualTo("完成后留在本批成品格，用容器接取。"));
        Assert.That(E.StationOutputGround(s, s.Ground, "ex_ceramic_shell"), Is.EqualTo("完成后放在临时营地地面。"));
    }

    /// <summary>
    /// Q1111／Q1112 接水门槛：格里没有这种水「物品已变，请重选。」；不选容器时给候选原因（只有满瓶「容器已满。」）；所选容器不在此处「容器已变，请重选。」。
    /// </summary>
    [Test]
    public void StationWaterTakeBlocked_Reasons()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Assert.That(E.StationWaterTakeBlocked(s, s.Ground, Station, b.BatchId, Clean, null), Is.EqualTo("物品已变，请重选。"));
        Make(s, Bottle, s.Ground, Dirty, 500);
        Assert.That(E.StationWaterTakeBlocked(s, s.Ground, Station, b.BatchId, Dirty, null), Is.EqualTo("容器已满。"));
        var far = Make(s, Bottle, "village");
        Assert.That(E.StationWaterTakeBlocked(s, s.Ground, Station, b.BatchId, Dirty, far.InstanceId), Is.EqualTo("容器已变，请重选。"));
    }

    /// <summary>Q1112：容器只剩 100 毫升空间时接 100；同一请求号重复提交只接一次。</summary>
    [Test]
    public void StationTake_Room100_RepeatedRequestOnce()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        var c = Make(s, Bottle, s.Ground, Dirty, 400);
        Ok(E.TakeStationWater(s, s.Ground, Station, b.BatchId, Dirty, c.InstanceId, Stamp(s, b), "same"));
        Assert.That((c.LiquidMl, GridMl(s, b, Dirty)), Is.EqualTo((500, 1900)));
        var jug = Make(s, Canteen, s.Ground);
        var again = E.TakeStationWater(s, s.Ground, Station, b.BatchId, Dirty, jug.InstanceId, Stamp(s, b), "same");
        Assert.That(again.Duplicate, Is.True);
        Assert.That((jug.LiquidMl, GridMl(s, b, Dirty)), Is.EqualTo((0, 1900)));
    }

    /// <summary>
    /// Q1178：「全部取出」时一格已没有水（只剩滤材）、另一格有脏水——仍按选的容器接水：滤材都回地面，脏水 2,000 进所选壶，地面没有水卡。
    /// </summary>
    [Test]
    public void TakeAll_OneBatchWithoutWater_StillPicksWater()
    {
        var s = Workshop();
        var a = OneBatch(s, "w1");
        OneBatch(s, "w2");
        var first = Make(s, Canteen, s.Ground);
        Ok(E.TakeStationWater(s, s.Ground, Station, a.BatchId, Dirty, first.InstanceId, Stamp(s, a), "t"));
        Assert.That(Batches(s).Count, Is.EqualTo(2));
        Assert.That(GridMl(s, a, Dirty), Is.EqualTo(0), "起点：第一格只剩滤材");
        var jug = Make(s, Canteen, s.Ground);
        Ok(E.TakeAll(s, s.Ground, Station, E.TakeAllStamp(s, s.Ground, Station), "all", new Dictionary<string, int?> { [Dirty] = jug.InstanceId }));
        Assert.That(jug.LiquidMl, Is.EqualTo(2000));
        Assert.That(Count(s, Dirty, s.Ground), Is.EqualTo(0));
        Assert.That(Count(s, "filter_media", s.Ground), Is.EqualTo(2));
        Assert.That(Batches(s), Is.Empty);
    }
}
