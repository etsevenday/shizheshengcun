using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a2a 容器互倒、配方用水、净水台接水、水瓶丢水与给同行者喝（S10 B61a2 Q1108—Q1112、Q1133、Q1141、Q1142、Q1176—Q1178；S10 B61a 验收 B61a-01；
/// S10 B61a2 验收 B61a2-02—B61a2-06）。
/// 期望值均为策划案字面数字或发布配置：水瓶 500 毫升、空瓶 30 克（S06 D6b）；分量水壶 2,000 毫升；金属锅 1,000 毫升、每份 100 毫升；
/// 每 100 毫升水 100 克；消毒液 实验室试剂1＋净水5（500 毫升）、医疗 5 级；盐水剂 净水5＋盐1、医疗 1 级；
/// 净水台 ex_station_water 脏水20（2,000 毫升）＋滤材1 → 净水20（2,000 毫升）、30 分钟；随身硬上限 30 公斤。
/// 暂用文案按 02 次要 A（开发记录 B61a2a「暂用文案」）。
/// </summary>
public class B61a2aTests : TestBase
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

    /// <summary>起点：拿走开局的瓶、壶、锅（营地两瓶净水、随身锅），只留测试自己给的容器。</summary>
    private static void NoContainers(GameState s) =>
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or "pot" || i.Owner.StartsWith("container:"));

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private ItemInstance PotWith(GameState s, string owner, string? water = null, int units = 0)
    {
        var pot = E.CreateItems(s, "pot", 1, owner).Single();
        if (water != null && units > 0) E.CreateItems(s, water, units, ItemInstance.ContainerOwner(pot.InstanceId));
        return pot;
    }

    private static int PotMl(GameState s, ItemInstance pot, string water) =>
        s.Items.Where(i => i.Owner == ItemInstance.ContainerOwner(pot.InstanceId) && i.ItemId == water).Sum(i => i.Count) * 100;

    /// <summary>起点：用 100 克一份的植物纤维压重，使随身余量落在 [maxRoom−99, maxRoom] 克（同 B61a1Tests）。</summary>
    private void LeaveRoom(GameState s, int maxRoom)
    {
        var over = Cfg.Carry.HardGrams - maxRoom - E.CarriedGrams(s);
        var f = E.CreateItems(s, "fiber", 1, ItemInstance.Carried).Single();
        f.Count = (over + 99) / 100;
        var room = Cfg.Carry.HardGrams - E.CarriedGrams(s);
        Assert.That(room, Is.InRange(maxRoom - 99, maxRoom), "起点余量");
    }

    private static DropSource Card(ItemInstance i) => DropSource.Parse($"card:{i.Owner}|{i.ItemId}|{i.InstanceId}")!;

    private DropIntent Drop(GameState s, DropSource src, string target) => E.ResolveDrop(s, src, DropTarget.Parse(target)!);

    private static string CardKey(ItemInstance i) => $"card:{i.Owner}|{i.ItemId}|{i.InstanceId}";

    // ───────────── 互倒（S10 B61a2 Q1109、Q1142） ─────────────

    /// <summary>
    /// B61a2-03：装 500 毫升脏水的水瓶拖到只剩 200 毫升空间的同种水容器上，松手即倒 200 毫升（不弹数量窗），原瓶余 300 毫升；0 分钟。
    /// 结果句暂用「从{源容器}倒{水种}{毫升}毫升到{目标容器}。」。
    /// </summary>
    [Test]
    public void B61a2_03_DragBottleOntoCanteen_PoursMax200_Left300()
    {
        var s = New();
        NoContainers(s);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var jug = Make(s, Canteen, s.Ground, Dirty, 1800);
        var intent = Drop(s, Card(bottle), CardKey(jug));
        Assert.That((intent.Ok, intent.Verb, intent.Label, intent.AskQuantity), Is.EqualTo((true, DropVerb.Pour, "倒水", false)));
        Assert.That((intent.Instant!.Kind, intent.Instant.InstanceId, intent.Instant.TargetInstanceId, intent.Instant.Count),
            Is.EqualTo((InstantKind.PourWater, bottle.InstanceId, (int?)jug.InstanceId, 0)), "Count 0＝按提交时最大可转量");
        var t0 = s.GameMinute;
        Ok(E.DoInstant(s, intent.Instant));
        Assert.That((bottle.LiquidId, bottle.LiquidMl, jug.LiquidId, jug.LiquidMl), Is.EqualTo((Dirty, 300, Dirty, 2000)));
        Assert.That(s.GameMinute, Is.EqualTo(t0), "0 分钟");
        Assert.That(s.Log.Last().Text, Is.EqualTo("从瓶装脏水倒脏水200毫升到分量水壶。"));
    }

    /// <summary>
    /// Q1109：不同水种不能互倒「不能混装不同水种。」（拖放时瓶壶整卡回落原整理，不倒）；对照：同一瓶倒进空壶全倒 500 毫升，瓶成空水瓶仍是同一件。
    /// </summary>
    [Test]
    public void Q1109_Mixed_Rejected_EmptyTarget_TakesAll()
    {
        var s = New();
        NoContainers(s);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var dirtyJug = Make(s, Canteen, s.Ground, Dirty, 1000);
        Assert.That(E.PourMaxMl(s, bottle, dirtyJug, out var why), Is.EqualTo(0));
        Assert.That(why, Is.EqualTo("不能混装不同水种。"));
        var before = SaveSerializer.Serialize(s);
        var res = E.DoInstant(s, InstantRequest.PourWater(bottle.InstanceId, dirtyJug.InstanceId, 100));
        Assert.That((res.Ok, res.Reason), Is.EqualTo((false, "不能混装不同水种。")));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "被拒不改任何东西");
        Assert.That(Drop(s, Card(bottle), CardKey(dirtyJug)).Verb, Is.Not.EqualTo(DropVerb.Pour), "不合法不给倒水");

        var empty = Make(s, Canteen, s.Ground);
        Assert.That(E.PourMaxMl(s, bottle, empty, out var ok), Is.EqualTo(500));
        Assert.That(ok, Is.Null);
        Ok(E.DoInstant(s, InstantRequest.PourWater(bottle.InstanceId, empty.InstanceId, 500)));
        Assert.That((bottle.LiquidId, bottle.LiquidMl, empty.LiquidId, empty.LiquidMl), Is.EqualTo(((string?)null, 0, Clean, 500)));
        Assert.That(E.FindItem(s, bottle.InstanceId), Is.SameAs(bottle));
        Assert.That(E.InstanceName(bottle), Is.EqualTo("空水瓶"));
    }

    /// <summary>Q1109：目标已满「容器已满。」；源没水「水分不足。」；对照：目标有 100 毫升空间时只倒 100。</summary>
    [Test]
    public void Q1109_Full_Short_Rejected_RoomLimited()
    {
        var s = New();
        NoContainers(s);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var full = Make(s, Bottle, s.Ground, Clean, 500);
        E.PourMaxMl(s, bottle, full, out var why);
        Assert.That(why, Is.EqualTo("容器已满。"));
        var dry = Make(s, Bottle, s.Ground);
        E.PourMaxMl(s, dry, full, out var why2);
        Assert.That(why2, Is.EqualTo("水分不足。"));

        full.LiquidMl = 400;
        Assert.That(E.PourMaxMl(s, bottle, full, out var none), Is.EqualTo(100));
        Assert.That(none, Is.Null);
    }

    /// <summary>
    /// Q1109：手动倒水数量须为整百且不超过此刻最大可转量；不合法拒数量范围句，合法按所选毫升倒（Q978 数量窗口径）。
    /// </summary>
    [Test]
    public void Q1109_ManualQuantity_WholeHundreds_UpToMax()
    {
        var s = New();
        NoContainers(s);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var jug = Make(s, Canteen, s.Ground);
        var odd = E.DoInstant(s, InstantRequest.PourWater(bottle.InstanceId, jug.InstanceId, 250));
        Assert.That(odd.Ok, Is.False);
        var over = E.DoInstant(s, InstantRequest.PourWater(bottle.InstanceId, jug.InstanceId, 600));
        Assert.That(over.Ok, Is.False);
        Assert.That((bottle.LiquidMl, jug.LiquidMl), Is.EqualTo((500, 0)), "被拒不动水");
        Ok(E.DoInstant(s, InstantRequest.PourWater(bottle.InstanceId, jug.InstanceId, 300)));
        Assert.That((bottle.LiquidMl, jug.LiquidMl), Is.EqualTo((200, 300)));
    }

    /// <summary>
    /// Q1109（沿 Q1056 A 30 公斤）：从地面倒进随身容器按随身硬上限，余量 300—399 克只能接 300 毫升；随身之间转水不增重，可全倒 500 毫升。
    /// 余量不足 100 克时「装入后携带将超过30公斤」。
    /// </summary>
    [Test]
    public void Q1109_CarriedWeightLimit_OnlyWhenSourceNotCarried()
    {
        var s = New();
        NoContainers(s);
        var carriedJug = Make(s, Canteen, ItemInstance.Carried);
        var groundBottle = Make(s, Bottle, s.Ground, Clean, 500);
        var carriedBottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        LeaveRoom(s, 399);
        Assert.That(E.PourMaxMl(s, groundBottle, carriedJug, out var a), Is.EqualTo(300));
        Assert.That(a, Is.Null);
        Assert.That(E.PourMaxMl(s, carriedBottle, carriedJug, out var b), Is.EqualTo(500), "同在随身转水不增重");
        Assert.That(b, Is.Null);

        var s2 = New();
        NoContainers(s2);
        var jug2 = Make(s2, Canteen, ItemInstance.Carried);
        var src2 = Make(s2, Bottle, s2.Ground, Clean, 500);
        LeaveRoom(s2, 99);
        Assert.That(E.PourMaxMl(s2, src2, jug2, out var c), Is.EqualTo(0));
        Assert.That(c, Is.EqualTo("装入后携带将超过30公斤"));
    }

    /// <summary>
    /// Q1142：锅里的水拖到另一口锅＝倒水（撤「暂不支持锅与锅之间倒水」），合法松手按最大可转量；不合法（混装）静默。
    /// </summary>
    [Test]
    public void Q1142_PotWaterOntoPot_Pours_MixedQuiet()
    {
        var s = New();
        NoContainers(s);
        var a = PotWith(s, ItemInstance.Carried, Clean, 5);
        var b = PotWith(s, s.Ground);
        var water = s.Items.Single(i => i.Owner == ItemInstance.ContainerOwner(a.InstanceId));
        var intent = Drop(s, DropSource.Parse($"potchild:{water.InstanceId}")!, $"potfill:{b.InstanceId}");
        Assert.That((intent.Ok, intent.Verb), Is.EqualTo((true, DropVerb.Pour)));
        Ok(E.DoInstant(s, intent.Instant!));
        Assert.That((PotMl(s, a, Clean), PotMl(s, b, Clean)), Is.EqualTo((0, 500)));

        var dirtyPot = PotWith(s, s.Ground, Dirty, 3);
        var dw = s.Items.Single(i => i.Owner == ItemInstance.ContainerOwner(dirtyPot.InstanceId));
        var mixed = Drop(s, DropSource.Parse($"potchild:{dw.InstanceId}")!, $"potfill:{b.InstanceId}");
        Assert.That((mixed.Ok, mixed.Silent), Is.EqualTo((false, true)), "混装静默");
        Assert.That((PotMl(s, dirtyPot, Dirty), PotMl(s, b, Clean)), Is.EqualTo((300, 500)));
    }

    /// <summary>
    /// 02 次要按 A：水瓶、分量水壶拖到锅食材区＝倒水（合法即倒）；拖到火堆卡面静默。
    /// </summary>
    [Test]
    public void Minor_BottleOntoPotFood_Pours_OntoFire_Quiet()
    {
        var s = New();
        NoContainers(s);
        var pot = PotWith(s, ItemInstance.Carried);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var onFire = Drop(s, Card(bottle), "fire:camp");
        Assert.That((onFire.Ok, onFire.Silent), Is.EqualTo((false, true)));
        var onFuel = Drop(s, Card(bottle), "fuel:camp");
        Assert.That((onFuel.Ok, onFuel.Silent), Is.EqualTo((false, true)));

        var onFood = Drop(s, Card(bottle), $"potfood:{pot.InstanceId}");
        Assert.That((onFood.Ok, onFood.Verb), Is.EqualTo((true, DropVerb.Pour)));
        Ok(E.DoInstant(s, onFood.Instant!));
        Assert.That((bottle.LiquidMl, PotMl(s, pot, Dirty)), Is.EqualTo((0, 500)));

        var cleanBottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var mixed = Drop(s, Card(cleanBottle), $"potfood:{pot.InstanceId}");
        Assert.That((mixed.Ok, mixed.Silent), Is.EqualTo((false, true)), "不合法静默");
    }

    /// <summary>
    /// Q1109 详情「倒入…」目标行（暂用「{容器名}（{随身/地面/火堆}） · 可装{毫升}毫升」）：只列此刻能接的，随身在前、同处按实例号；
    /// 混装的不列。没有目标时给原因：没有别的容器「需要可装水的容器。」、只有混装的「不能混装不同水种。」、源没水「水分不足。」。
    /// </summary>
    [Test]
    public void Q1109_PourTargets_Rows_And_Blocked()
    {
        var s = New();
        NoContainers(s);
        var src = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Assert.That(E.PourTargets(s, src), Is.Empty);
        Assert.That(E.PourTargetsBlocked(s, src), Is.EqualTo("需要可装水的容器。"));
        var dirtyPot = PotWith(s, s.Ground, Dirty, 2);
        Assert.That(E.PourTargetsBlocked(s, src), Is.EqualTo("不能混装不同水种。"));

        var groundBottle = Make(s, Bottle, s.Ground);
        var jug = Make(s, Canteen, ItemInstance.Carried, Clean, 1700);
        var rows = E.PourTargets(s, src);
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows.Select(r => r.InstanceId), Is.EqualTo(new[] { jug.InstanceId, groundBottle.InstanceId }));
        Assert.That(rows.Select(r => r.Text), Is.EqualTo(new[] { "分量水壶（随身） · 可装300毫升", "空水瓶（地面） · 可装500毫升" }));
        Assert.That(E.PourTargetsBlocked(s, src), Is.Null);
        Assert.That(rows.Any(r => r.InstanceId == dirtyPot.InstanceId), Is.False);

        var dry = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.PourTargetsBlocked(s, dry), Is.EqualTo("水分不足。"));
    }

    /// <summary>Q1109：当前区火堆里的锅也是目标，位置写「火堆」。</summary>
    [Test]
    public void Q1109_PourTargets_PotInFire_PlaceFire()
    {
        var s = New();
        NoContainers(s);
        var pot = PotWith(s, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var src = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var rows = E.PourTargets(s, src);
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((rows[0].InstanceId, rows[0].Text), Is.EqualTo((pot.InstanceId, "金属锅（火堆） · 可装500毫升")));
    }

    // ───────────── 配方用水（S10 B61a2 Q1108、Q1177） ─────────────

    private GameState Medical(int level)
    {
        var s = New();
        NoContainers(s);
        s.Items.RemoveAll(i => i.ItemId is Clean or Dirty or "salt" or "lab_reagent");
        E.DebugBuildAllWorkshops(s);
        s.Skills["medicine"].Level = level;
        return s;
    }

    /// <summary>
    /// B61a2-02：做消毒液（净水5＝500 毫升），随身瓶 300 毫升、地上水壶 400 毫升。开工前列出「瓶取 300、壶取 200」；确认后瓶空、壶余 200 毫升。
    /// 开工只预留液体、容器留原处；完成时才扣。
    /// </summary>
    [Test]
    public void B61a2_02_Disinfectant_Bottle300_Canteen200()
    {
        var s = Medical(5);
        E.CreateItems(s, "lab_reagent", 1, s.Ground);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 300);
        var jug = Make(s, Canteen, s.Ground, Clean, 400);
        var rc = E.Recipe("make_disinfectant");
        var lines = E.CraftWaterLines(s, rc, 1, null);
        Assert.That(lines.Count, Is.EqualTo(2));
        Assert.That(lines, Is.EqualTo(new[] { "瓶装净水（随身）取300毫升", "分量水壶（地面）取200毫升" }));
        var p = E.Preview(s, ActionRequest.Craft("make_disinfectant"));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.Notes, Does.Contain("瓶装净水（随身）取300毫升"));
        Assert.That(p.Notes, Does.Contain("分量水壶（地面）取200毫升"));

        Start(s, ActionRequest.Craft("make_disinfectant"));
        Assert.That((bottle.LiquidMl, jug.LiquidMl), Is.EqualTo((300, 400)), "开工只预留");
        Assert.That((E.ContainerHeldMl(s, bottle), E.ContainerHeldMl(s, jug)), Is.EqualTo((300, 200)));
        Assert.That((E.ContainerFreeMl(s, bottle), E.ContainerFreeMl(s, jug)), Is.EqualTo((0, 200)));
        Run(s);
        Assert.That((bottle.LiquidId, bottle.LiquidMl, jug.LiquidId, jug.LiquidMl), Is.EqualTo(((string?)null, 0, Clean, 200)));
        Assert.That((bottle.Owner, jug.Owner), Is.EqualTo((ItemInstance.Carried, s.Ground)), "容器留原处");
        Assert.That(E.FindItem(s, bottle.InstanceId), Is.SameAs(bottle), "取空也保留");
        Assert.That(Count(s, "disinfectant"), Is.EqualTo(1));
        Assert.That(E.ContainerHeldMl(s, jug), Is.EqualTo(0));
    }

    /// <summary>Q1108：中途取消释放预留，水一滴不扣；对照：不取消完成时扣（B61a2_02）。</summary>
    [Test]
    public void Q1108_Cancel_ReleasesHolds()
    {
        var s = Medical(1);
        E.CreateItems(s, "salt", 1, s.Ground);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Start(s, ActionRequest.Craft("make_saline"));
        Assert.That(E.ContainerHeldMl(s, bottle), Is.EqualTo(500));
        Ok(E.Cancel(s));
        Assert.That((bottle.LiquidId, bottle.LiquidMl), Is.EqualTo((Clean, 500)));
        Assert.That((E.ContainerHeldMl(s, bottle), E.ContainerFreeMl(s, bottle)), Is.EqualTo((0, 500)));
    }

    /// <summary>
    /// Q1108：净水不够时开工被拒「净水不足（{有}/{需}毫升）。」（暂用），什么都不预留；对照 B61a2_02 够时开工。
    /// </summary>
    [Test]
    public void Q1108_Short_Rejected_WithMl()
    {
        var s = Medical(1);
        E.CreateItems(s, "salt", 1, s.Ground);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 300);
        var before = SaveSerializer.Serialize(s);
        var res = E.Start(s, ActionRequest.Craft("make_saline"));
        Assert.That((res.Ok, res.Reason), Is.EqualTo((false, "净水不足（300/500毫升）。")));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before));
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(3));

        Make(s, Bottle, s.Ground, Clean, 200);
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(5));
        Assert.That(E.Start(s, ActionRequest.Craft("make_saline")).Ok, Is.True);
    }

    /// <summary>
    /// Q1108 顺序：本人随身 → 当前地面；同一处余水少的先用。随身 200、400 两瓶各取 200、300；地面壶不动。
    /// B61a2b 改（S10 B61a Q1053 撤水卡）：原起点另有当前地面 2 份净水卡且先用（过渡期开发假设），水卡撤除后去掉；随身大瓶由取 100 改取 300，终值 300→100。
    /// </summary>
    [Test]
    public void Q1108_Order_CarriedLessFirst_GroundUntouched()
    {
        var s = Medical(1);
        E.CreateItems(s, "salt", 1, s.Ground);
        var big = Make(s, Bottle, ItemInstance.Carried, Clean, 400);
        var small = Make(s, Bottle, ItemInstance.Carried, Clean, 200);
        var jug = Make(s, Canteen, s.Ground, Clean, 1000);
        var lines = E.CraftWaterLines(s, E.Recipe("make_saline"), 1, null);
        Assert.That(lines, Is.EqualTo(new[] { "瓶装净水（随身）取200毫升", "瓶装净水（随身）取300毫升" }));
        Start(s, ActionRequest.Craft("make_saline"));
        Run(s);
        Assert.That((small.LiquidMl, big.LiquidMl, jug.LiquidMl), Is.EqualTo((0, 100, 1000)));
    }

    private GameState Party()
    {
        var s = Medical(1);
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        E.DebugRecruit(s, Tang);
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin, Tang }), "起点：两名同行、编队顺序");
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or Clean or Dirty || i.Owner.StartsWith("container:"));
        return s;
    }

    /// <summary>
    /// Q1177：同伴随身的瓶、壶按队伍顺序、同一人余水少的先用；只取水，容器留在同伴身上，取空也保留。
    /// 林昭随身壶 1,000、瓶 200，唐黎瓶 500；盐水剂要 500 → 林昭瓶 200、林昭壶 300，唐黎不动。
    /// </summary>
    [Test]
    public void Q1177_CompanionContainers_TeamOrder_LessFirst_StayWithCompanion()
    {
        var s = Party();
        E.CreateItems(s, "salt", 1, s.Ground);
        var linJug = Make(s, Canteen, Bag(Lin), Clean, 1000);
        var linBottle = Make(s, Bottle, Bag(Lin), Clean, 200);
        var tangBottle = Make(s, Bottle, Bag(Tang), Clean, 500);
        var rc = E.Recipe("make_saline");
        var q = E.CraftCompanionQuote(s, rc, 1, true);
        Assert.That((q.Show, q.Active), Is.EqualTo((true, true)));
        Assert.That(E.ActorDisplayName(s, Lin), Is.EqualTo("林昭"));
        Assert.That(E.CraftWaterLines(s, rc, 1, q), Is.EqualTo(new[] { "瓶装净水（林昭随身）取200毫升", "分量水壶（林昭随身）取300毫升" }));

        var res = E.Start(s, new ActionRequest { Type = ActionType.Craft, TargetId = "make_saline", UseCompanions = true, SupplyKey = q.Key });
        Assert.That(res.Ok, Is.True, res.Reason);
        Assert.That((linBottle.LiquidMl, linJug.LiquidMl), Is.EqualTo((200, 1000)), "开工只预留");
        Run(s);
        Assert.That((linBottle.LiquidId, linBottle.LiquidMl, linJug.LiquidMl, tangBottle.LiquidMl), Is.EqualTo(((string?)null, 0, 700, 500)));
        Assert.That((linBottle.Owner, linJug.Owner, tangBottle.Owner), Is.EqualTo((Bag(Lin), Bag(Lin), Bag(Tang))), "容器留在同伴身上");
        Assert.That(Count(s, "saline"), Is.EqualTo(1));
    }

    /// <summary>
    /// Q1108／Q1177（M1287 修复：份数上限）：同伴可补的配方净水份数＝合格同伴随身瓶、壶里的整份；
    /// 林昭壶 1,000＋瓶 250（只算整份 2）、唐黎瓶 500 → 10＋2＋5＝17。非净水原料不加容器（盐只算同伴的盐 1）。
    /// B61a2b 改（S10 B61a Q1053 撤水卡）：原起点另有林昭 2 份净水卡（合计 19），水卡撤除后去掉，19→17；原「只数水卡」口径 CompanionCount 对水恒为 0。
    /// </summary>
    [Test]
    public void Q1177_CraftCompanionCount_ContainersOnly()
    {
        var s = Party();
        Make(s, Canteen, Bag(Lin), Clean, 1000);
        Make(s, Bottle, Bag(Lin), Clean, 250);
        Make(s, Bottle, Bag(Tang), Clean, 500);
        Make(s, Bottle, Bag(Tang), Dirty, 500);   // 脏水不算
        E.CreateItems(s, "salt", 1, Bag(Lin));
        Assert.That(E.CompanionCount(s, Clean), Is.EqualTo(0), "水不走物资卡口径");
        Assert.That(E.CraftCompanionCount(s, Clean), Is.EqualTo(17));
        Assert.That(E.CraftCompanionCount(s, "salt"), Is.EqualTo(1));
        var q = E.CraftCompanionQuote(s, E.Recipe("make_saline"), 1, true);
        Assert.That(q.Lines.Single(l => l.ItemId == Clean).Companion, Is.EqualTo(17), "报价同伴可用同口径");
    }

    /// <summary>Q1177 配对：未勾选同伴供料只算本人与地面，被拒且同伴的水不动。</summary>
    [Test]
    public void Q1177_Unchecked_DoesNotTouchCompanionWater()
    {
        var s = Party();
        E.CreateItems(s, "salt", 1, s.Ground);
        var linJug = Make(s, Canteen, Bag(Lin), Clean, 1000);
        var res = E.Start(s, ActionRequest.Craft("make_saline"));
        Assert.That((res.Ok, res.Reason), Is.EqualTo((false, "净水不足（0/500毫升）。")));
        Assert.That(linJug.LiquidMl, Is.EqualTo(1000));
        Assert.That(E.CraftWaterLines(s, E.Recipe("make_saline"), 1, null), Is.Empty);
    }

    // ───────────── 净水台（S10 B61a2 Q1110—Q1112、Q1141、Q1178；B61a-01） ─────────────

    /// <summary>临时营地建好陶窑与固定净水台（同 B51c2a1Tests.Workshop），拿走开局容器、相关原料与产物。</summary>
    private GameState Workshop()
    {
        var s = New();
        s.Skills["crafting"].Level = 3;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        foreach (var (id, n) in new[] { ("stone", 8), ("clay", 6), ("iron_plate", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("build_kiln", null, null, 1));
        Run(s);
        foreach (var (id, n) in new[] { ("ceramic_shell", 4), ("plank", 2), ("cloth", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("build_water_station", null, null, 1));
        Run(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or Dirty or "filter_media" or "ceramic_shell" or Clean);
        NoContainers(s);
        return s;
    }

    private List<StationBatch> Batches(GameState s) => E.FacOf(s, s.Ground)!.StationBatches.Where(b => b.StationId == Station).ToList();

    private int GridMl(GameState s, StationBatch b, string water) =>
        E.StationBatchInputs(s, s.Ground, b).Where(i => i.ItemId == water).Sum(i => i.Count) * 100;

    private string Stamp(GameState s, StationBatch b) => E.StationTakeStamp(s, s.Ground, Station, b.BatchId);

    private ActionResult TakeWater(GameState s, StationBatch b, string water, ItemInstance c, string req) =>
        E.TakeStationWater(s, s.Ground, Station, b.BatchId, water, c.InstanceId, Stamp(s, b), req);

    /// <summary>投一批：水来自地面 2,000 毫升脏水壶，滤材1在地面。</summary>
    private StationBatch OneBatch(GameState s, string req)
    {
        E.CreateItems(s, "filter_media", 1, s.Ground);
        Make(s, Canteen, s.Ground, Dirty, 2000);
        Ok(E.StartStationBatch(s, StationRecipe, req));
        return Batches(s).Last();
    }

    private void Finish(GameState s) => AdvanceTo(s, s.GameMinute + 30);

    /// <summary>
    /// B61a2-04：净水台从随身两只各 500 毫升脏水的瓶、地上 1,400 毫升脏水的壶投一批，投足 2,000 毫升后壶还剩 400 毫升；瓶空了仍在随身。
    /// 投料预览逐件来源行（暂用「{容器名}（{归属}）取{毫升}毫升」）。
    /// </summary>
    [Test]
    public void B61a2_04_Feed_TwoBottlesAndCanteen_Left400()
    {
        var s = Workshop();
        E.CreateItems(s, "filter_media", 1, s.Ground);
        var b1 = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var b2 = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var jug = Make(s, Canteen, s.Ground, Dirty, 1400);
        var rc = E.Recipe(StationRecipe);
        Assert.That(E.StationWaterLines(s, rc, 1), Is.EqualTo(new[] { "瓶装脏水（随身）取500毫升", "瓶装脏水（随身）取500毫升", "分量水壶（地面）取1000毫升" }));
        Assert.That(E.RecipeOwnCount(s, rc, Dirty), Is.EqualTo(24));
        Ok(E.StartStationBatch(s, StationRecipe, "w"));
        Assert.That((b1.LiquidMl, b2.LiquidMl, jug.LiquidMl), Is.EqualTo((0, 0, 400)));
        Assert.That((b1.Owner, b2.Owner, jug.Owner), Is.EqualTo((ItemInstance.Carried, ItemInstance.Carried, s.Ground)));
        var b = Batches(s).Single();
        Assert.That(GridMl(s, b, Dirty), Is.EqualTo(2000));
    }

    /// <summary>Q1110 配对：容器里的脏水不够 2,000 毫升时开不了工，容器不动。</summary>
    [Test]
    public void Q1110_NotEnough_Rejected_ContainersUntouched()
    {
        var s = Workshop();
        E.CreateItems(s, "filter_media", 1, s.Ground);
        var jug = Make(s, Canteen, s.Ground, Dirty, 1900);
        Assert.That(E.StartStationBatch(s, StationRecipe, "w").Ok, Is.False);
        Assert.That(jug.LiquidMl, Is.EqualTo(1900));
        Assert.That(Batches(s), Is.Empty);
    }

    /// <summary>
    /// B61a-01：一批净化出 2,000 毫升后在成品格可见（批次状态「成品」）；用空瓶接走 500 毫升，瓶里 500 毫升，成品格留 1,500，直到取空才释放本批位置。0 分钟。
    /// </summary>
    [Test]
    public void B61a_01_Finished_TakeWithBottle_UntilEmpty()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Finish(s);
        Assert.That(Batches(s).Count, Is.EqualTo(1));
        Assert.That((b.Finished, b.Residual), Is.EqualTo((true, false)));
        Assert.That(GameEngine.IsProcessing(b), Is.False);
        Assert.That(E.StationWaterRows(s, s.Ground, b).Select(r => r.Text), Is.EqualTo(new[] { "净水2000毫升" }));
        Assert.That(Count(s, Clean, s.Ground), Is.EqualTo(0), "净水不落地面");

        var bottle = Make(s, Bottle, s.Ground);
        var t0 = s.GameMinute;
        Ok(TakeWater(s, b, Clean, bottle, "t1"));
        Assert.That(s.GameMinute, Is.EqualTo(t0), "0 分钟");
        Assert.That((bottle.LiquidId, bottle.LiquidMl, GridMl(s, b, Clean)), Is.EqualTo((Clean, 500, 1500)));
        Assert.That(s.Log.Last().Text, Is.EqualTo("净水500毫升装入空水瓶。"));
        Assert.That(Batches(s).Count, Is.EqualTo(1), "没取空不释放");

        var jug = Make(s, Canteen, s.Ground);
        Ok(TakeWater(s, b, Clean, jug, "t2"));
        Assert.That((jug.LiquidMl, Batches(s).Count), Is.EqualTo((1500, 0)), "取空才释放");
    }

    /// <summary>
    /// B61a2-05：未完批次原有 2,000 毫升脏水，只拿一只空瓶取回 500 毫升后，同一格仍有 1,500 毫升脏水（「脏水1500毫升（待接回）」），可再次接取。
    /// </summary>
    [Test]
    public void B61a2_05_Unfinished_TakeDirty500_Left1500_TakeAgain()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        var bottle = Make(s, Bottle, s.Ground);
        Ok(TakeWater(s, b, Dirty, bottle, "t1"));
        Assert.That((bottle.LiquidId, bottle.LiquidMl), Is.EqualTo((Dirty, 500)));
        Assert.That(Batches(s).Count, Is.EqualTo(1));
        Assert.That((b.Residual, GridMl(s, b, Dirty)), Is.EqualTo((true, 1500)), "在办批结束成余料条目，余水留格");
        Assert.That(E.StationWaterRows(s, s.Ground, b).Select(r => r.Text), Is.EqualTo(new[] { "脏水1500毫升（待接回）" }));

        var second = Make(s, Bottle, s.Ground);
        Ok(TakeWater(s, b, Dirty, second, "t2"));
        Assert.That((second.LiquidMl, GridMl(s, b, Dirty)), Is.EqualTo((500, 1000)));
    }

    /// <summary>Q1111 配对：没有容器时接水被拒「需要可装水的容器。」，格里的水不动；选的容器装不下别种水「不能混装不同水种。」。</summary>
    [Test]
    public void Q1111_NoContainer_Or_Mixed_Rejected()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        s.Items.RemoveAll(i => i.ItemId == Canteen);   // 投料用的空壶也拿走
        Assert.That(E.StationWaterTakeBlocked(s, s.Ground, Station, b.BatchId, Dirty, null), Is.EqualTo("需要可装水的容器。"));
        var clean = Make(s, Bottle, s.Ground, Clean, 100);
        Assert.That(E.StationWaterTakeBlocked(s, s.Ground, Station, b.BatchId, Dirty, clean.InstanceId), Is.EqualTo("不能混装不同水种。"));
        var res = TakeWater(s, b, Dirty, clean, "x");
        Assert.That((res.Ok, res.Reason), Is.EqualTo((false, "不能混装不同水种。")));
        Assert.That((GridMl(s, b, Dirty), clean.LiquidMl, b.Residual), Is.EqualTo((2000, 100, false)));

        var ok = Make(s, Bottle, s.Ground, Dirty, 100);
        Assert.That(E.StationWaterTakeBlocked(s, s.Ground, Station, b.BatchId, Dirty, ok.InstanceId), Is.Null);
        Ok(TakeWater(s, b, Dirty, ok, "y"));
        Assert.That((ok.LiquidMl, GridMl(s, b, Dirty)), Is.EqualTo((500, 1600)));
    }

    /// <summary>
    /// B61a2-06：成品格 2,000 毫升，「全部取出」先选空瓶（随身），随身只容许再加 300 克时立即接 300 毫升，余 1,700 毫升仍在格中。
    /// </summary>
    [Test]
    public void B61a2_06_TakeAll_CarriedBottle_Room300_Left1700()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Finish(s);
        var bottle = Make(s, Bottle, ItemInstance.Carried);
        LeaveRoom(s, 399);
        Assert.That(E.StationWaterKinds(s, s.Ground, Station), Is.EqualTo(new[] { Clean }));
        Ok(E.TakeAll(s, s.Ground, Station, E.TakeAllStamp(s, s.Ground, Station), "all", new Dictionary<string, int?> { [Clean] = bottle.InstanceId }));
        Assert.That((bottle.LiquidMl, GridMl(s, b, Clean)), Is.EqualTo((300, 1700)));
        Assert.That(Batches(s).Count, Is.EqualTo(1));
    }

    /// <summary>
    /// Q1178：「全部取出」每种水最多选一只容器，同种水按批格从上到下接到容器可接量用完：上格 1,500、下格 2,000 用空水壶（2,000）接 → 上格取空释放、下格取 500 余 1,500。
    /// </summary>
    [Test]
    public void Q1178_TakeAll_TopToBottom()
    {
        var s = Workshop();
        var top = OneBatch(s, "w1");
        var bottom = OneBatch(s, "w2");
        Finish(s);
        Assert.That((top.Finished, bottom.Finished), Is.EqualTo((true, true)));
        Ok(TakeWater(s, top, Clean, Make(s, Bottle, s.Ground), "t"));
        Assert.That(GridMl(s, top, Clean), Is.EqualTo(1500));
        s.Items.RemoveAll(i => i.ItemId == Canteen);
        var jug = Make(s, Canteen, s.Ground);
        Ok(E.TakeAll(s, s.Ground, Station, E.TakeAllStamp(s, s.Ground, Station), "all", new Dictionary<string, int?> { [Clean] = jug.InstanceId }));
        Assert.That(jug.LiquidMl, Is.EqualTo(2000));
        var left = Batches(s);
        Assert.That(left.Count, Is.EqualTo(1));
        Assert.That((left[0].BatchId, GridMl(s, left[0], Clean)), Is.EqualTo((bottom.BatchId, 1500)));
    }

    /// <summary>
    /// Q1178：同一容器不能同时承接两个水种（整次拒「不能混装不同水种。」，什么都不动）；对照：两种水各选一只容器各自接走。
    /// 上格成品净水 2,000、下格在办脏水 2,000。
    /// </summary>
    [Test]
    public void Q1178_SameContainerTwoKinds_Rejected_TwoContainers_Ok()
    {
        var s = Workshop();
        var top = OneBatch(s, "w1");
        Finish(s);
        var bottom = OneBatch(s, "w2");
        s.Items.RemoveAll(i => i.ItemId == Canteen);
        Assert.That(E.StationWaterKinds(s, s.Ground, Station), Is.EqualTo(new[] { Clean, Dirty }));
        var c1 = Make(s, Canteen, s.Ground);
        var c2 = Make(s, Canteen, s.Ground);
        var before = SaveSerializer.Serialize(s);
        var bad = E.TakeAll(s, s.Ground, Station, E.TakeAllStamp(s, s.Ground, Station), "bad", new Dictionary<string, int?> { [Clean] = c1.InstanceId, [Dirty] = c1.InstanceId });
        Assert.That((bad.Ok, bad.Reason), Is.EqualTo((false, "不能混装不同水种。")));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before));

        Ok(E.TakeAll(s, s.Ground, Station, E.TakeAllStamp(s, s.Ground, Station), "ok", new Dictionary<string, int?> { [Clean] = c1.InstanceId, [Dirty] = c2.InstanceId }));
        Assert.That((c1.LiquidId, c1.LiquidMl, c2.LiquidId, c2.LiquidMl), Is.EqualTo((Clean, 2000, Dirty, 2000)));
        Assert.That(Batches(s), Is.Empty, "两格取空都释放");
        Assert.That(Count(s, "filter_media", s.Ground), Is.EqualTo(1), "在办批的滤材回地面");
    }

    /// <summary>
    /// Q1141：补投先用原格余水，预览「原格余水{毫升}毫升」＋来源行；余水 1,500 时只从容器补 500。
    /// </summary>
    [Test]
    public void Q1141_Refill_UsesResidualWaterFirst_Only500FromContainer()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Ok(TakeWater(s, b, Dirty, Make(s, Bottle, s.Ground), "t"));
        Assert.That((b.Residual, GridMl(s, b, Dirty)), Is.EqualTo((true, 1500)));
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen);
        var jug = Make(s, Canteen, s.Ground, Dirty, 1000);
        var rc = E.Recipe(StationRecipe);
        Assert.That(E.StationWaterLines(s, rc, 1), Is.EqualTo(new[] { "原格余水1500毫升", "分量水壶（地面）取500毫升" }));
        Ok(E.StartStationBatch(s, StationRecipe, "re"));
        Assert.That(jug.LiquidMl, Is.EqualTo(500));
        var now = Batches(s).Single();
        Assert.That((GameEngine.IsProcessing(now), GridMl(s, now, Dirty)), Is.EqualTo((true, 2000)));
    }

    /// <summary>Q1111：在办批中途「取出」（不选容器）时滤材回地面、脏水留在原格待接回；对照 Q1178 选了容器时脏水接走。</summary>
    [Test]
    public void Q1111_TakeBatch_NoContainer_WaterStays()
    {
        var s = Workshop();
        var b = OneBatch(s, "w");
        Ok(E.TakeStationBatch(s, s.Ground, Station, b.BatchId, Stamp(s, b), "t"));
        Assert.That(Count(s, "filter_media", s.Ground), Is.EqualTo(1));
        Assert.That((b.Residual, GridMl(s, b, Dirty)), Is.EqualTo((true, 2000)));
        Assert.That(Count(s, Dirty, s.Ground), Is.EqualTo(0), "脏水不落地面");
    }

    // ───────────── 水瓶（S10 B61a2 Q1133） ─────────────

    /// <summary>
    /// Q1133：水瓶可单独「丢弃水」（沿水壶专用窗口）：可丢 5 份、丢 2 份余 300 毫升，全部丢后成空水瓶、瓶仍在。
    /// </summary>
    [Test]
    public void Q1133_Bottle_DiscardWater()
    {
        var s = New();
        NoContainers(s);
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var t = DiscardTarget.CanteenWater(bottle.InstanceId);
        var v = E.DiscardViewOf(s, t);
        Assert.That((v.Available, v.UnitMl, v.MaxUnits, v.Blocked), Is.EqualTo((500, 100, 5, (string?)null)));
        var p = E.DiscardPreview(s, t, 2, false, out var why)!;
        Assert.That(why, Is.Null);
        Ok(E.Discard(s, new DiscardRequest { Target = t, Count = 2, Stamp = p.Stamp }));
        Assert.That((bottle.LiquidId, bottle.LiquidMl), Is.EqualTo((Clean, 300)));
        var all = E.DiscardPreview(s, t, 0, true, out _)!;
        Ok(E.Discard(s, new DiscardRequest { Target = t, All = true, Stamp = all.Stamp }));
        Assert.That((bottle.LiquidId, bottle.LiquidMl, E.InstanceName(bottle)), Is.EqualTo(((string?)null, 0, "空水瓶")));
        Assert.That(s.Items.Contains(bottle), Is.True, "瓶保留");
        Assert.That(E.DiscardViewOf(s, t).Blocked, Is.EqualTo("无可丢弃的水。"), "空瓶没有水可丢");
    }

    private GameState Thirsty()
    {
        var s = New();
        NoContainers(s);
        s.Progress.Flags.UnionWith(new[] { "hub_registered", "church_route_record", "academy_safety_record" });
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        foreach (var a in s.Actors.Values) a.Stats.Hydration = 50;
        return s;
    }

    /// <summary>
    /// Q1133：水瓶可给同行者喝，来源行沿水壶格式「{谁}的随身{容器名} · {水种}{当前}/{容量}毫升（可用{n}份，每份100毫升）」；喝 2 份后瓶余 300 毫升。
    /// 对照：空瓶不列为来源。
    /// </summary>
    [Test]
    public void Q1133_Bottle_FeedCompanion_CanteenRow()
    {
        var s = Thirsty();
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var empty = Make(s, Bottle, ItemInstance.Carried);
        var rows = E.FeedClassRows(s, Lin, Clean);
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((rows[0].InstanceId, rows[0].Kind), Is.EqualTo((bottle.InstanceId, FeedSourceKind.Canteen)));
        Assert.That(rows[0].Text, Is.EqualTo("你的随身瓶装净水 · 净水500/500毫升（可用5份，每份100毫升）"));
        Assert.That(rows.Any(r => r.InstanceId == empty.InstanceId), Is.False);

        var res = E.Feed(s, new FeedRequest { TargetActorId = Lin, SourceActorId = GameState.PlayerId, InstanceId = bottle.InstanceId, WaterUnits = 2 });
        Assert.That(res.Ok, Is.True, res.Reason);
        Assert.That((bottle.LiquidId, bottle.LiquidMl), Is.EqualTo((Clean, 300)));
    }

    // ───────────── 试玩修复（M1290） ─────────────

    /// <summary>
    /// 试玩修复 3（S10 Q1109、Q1142「普通合法松手即倒」；02 次要按 A 锅食材区＝倒水）：整口锅（净水 500 毫升）拖到另一口空锅的食材区（potfood）＝倒水，
    /// 合法即倒全部 500 毫升；对照：装脏水的锅拖到这口已有净水的锅的食材区＝混装，静默、两边不变。
    /// 原只认水瓶、分量水壶，锅落食材区无反应。
    /// </summary>
    [Test]
    public void Fix3_PotOntoPotFood_Pours_MixedQuiet()
    {
        var s = New();
        NoContainers(s);
        var a = PotWith(s, ItemInstance.Carried, Clean, 5);
        var b = PotWith(s, s.Ground);
        var intent = Drop(s, Card(a), $"potfood:{b.InstanceId}");
        Assert.That((intent.Ok, intent.Verb), Is.EqualTo((true, DropVerb.Pour)));
        Ok(E.DoInstant(s, intent.Instant!));
        Assert.That((PotMl(s, a, Clean), PotMl(s, b, Clean)), Is.EqualTo((0, 500)));

        var dirtyPot = PotWith(s, s.Ground, Dirty, 3);
        var mixed = Drop(s, Card(dirtyPot), $"potfood:{b.InstanceId}");
        Assert.That((mixed.Ok, mixed.Silent), Is.EqualTo((false, true)), "混装静默");
        Assert.That((PotMl(s, dirtyPot, Dirty), PotMl(s, b, Clean)), Is.EqualTo((300, 500)));
    }

    /// <summary>
    /// 试玩修复 5（Q1133 水瓶可给同行者喝；结尾句暂用按瓶说「瓶内剩余{水量}」，开发记录 B61a2a 暂用文案）：林昭喝随身水瓶净水 2 份（200 毫升，水分 +12，同 B28 PLAN02），
    /// 日志「…；瓶内剩余净水 300/500毫升。」；对照：分量水壶照旧「壶内剩余」（B28 resultCanteen 原句）。
    /// </summary>
    [Test]
    public void Fix5_FeedFromBottle_SaysBottleRemain_CanteenUnchanged()
    {
        var s = Thirsty();
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Ok(E.Feed(s, new FeedRequest { TargetActorId = Lin, SourceActorId = GameState.PlayerId, InstanceId = bottle.InstanceId, WaterUnits = 2 }));
        Run(s);
        Assert.That(s.Log.Last().Text, Is.EqualTo("林昭饮用了瓶装净水内的净水200毫升（取自你的随身物品）：水分+12；瓶内剩余净水 300/500毫升。"));

        var jug = Make(s, Canteen, ItemInstance.Carried, Clean, 1000);
        Ok(E.Feed(s, new FeedRequest { TargetActorId = Lin, SourceActorId = GameState.PlayerId, InstanceId = jug.InstanceId, WaterUnits = 2 }));
        Run(s);
        Assert.That(s.Log.Last().Text, Is.EqualTo("林昭饮用了分量水壶内的净水200毫升（取自你的随身物品）：水分+12；壶内剩余净水 800/2000毫升。"));
    }
}
