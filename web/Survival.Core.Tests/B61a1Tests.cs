using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a1 水瓶与取水装进容器（S05 D6／D6a、S06 D6／D6b、S07 D6／D13、S10 B61a／B61a1、S14 D6-01—D6-07／D13-01；Q1054—Q1056、Q1106、Q1114）。
/// 期望值均为策划案字面数字：水瓶 500 毫升、空瓶 30 克、每 100 毫升 100 克（S06 D6b）；溪流浅滩每次 10 分钟（S05 资源表）；
/// 随身硬上限 30 公斤（Q1056 A 沿「装入后携带将超过30公斤」）。
/// </summary>
public class B61a1Tests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";

    private GameState AtNode(string node)
    {
        var s = New();
        E.DebugMapTeleport(s, node);
        if (s.Locations[node].Progress < 100) E.DebugSetProgress(s, node, 100);
        ReadDialogues(s);
        return s;
    }

    /// <summary>起点：把开局随身的锅等容器放回营地，只留测试自己给的容器。</summary>
    private static void NoCarriedContainers(GameEngine e, GameState s)
    {
        foreach (var c in s.Items.Where(i => i.IsCarried && e.IsWaterContainer(i)).ToList()) c.Owner = "camp";
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    /// <summary>
    /// 起点：用 100 克一份的植物纤维压重（一叠，占一张根卡），使随身余量落在 [maxRoom−99, maxRoom] 克（整百毫升口径下与 maxRoom 同档）。
    /// </summary>
    private void LeaveRoom(GameState s, int maxRoom)
    {
        var over = Cfg.Carry.HardGrams - maxRoom - E.CarriedGrams(s);
        var f = E.CreateItems(s, "fiber", 1, ItemInstance.Carried).Single();
        f.Count = (over + 99) / 100;
        var room = Cfg.Carry.HardGrams - E.CarriedGrams(s);
        Assert.That(room, Is.InRange(maxRoom - 99, maxRoom), "起点余量");
    }

    private static DropSource Card(ItemInstance i) => DropSource.Parse($"card:{i.Owner}|{i.ItemId}|{i.InstanceId}")!;
    private DropIntent DropOn(GameState s, ItemInstance i, string node) => E.ResolveDrop(s, Card(i), DropTarget.Parse("res:" + node)!);

    // ───────────── 水瓶本身（S06 D6／D6b、S10 D6、S14 D6-01／D6-05／D13-01） ─────────────

    /// <summary>D6-01：新局营地地面两瓶，每瓶 500 毫升、530 克，共 1000 毫升、1060 克；地面没有净水卡。</summary>
    [Test]
    public void D6_01_NewGame_TwoBottles_500ml_530g()
    {
        var s = New();
        var bottles = s.Items.Where(i => i.ItemId == Bottle).OrderBy(i => i.InstanceId).ToList();
        Assert.That(bottles.Count, Is.EqualTo(2));
        foreach (var b in bottles)
        {
            Assert.That((b.Owner, b.LiquidId, b.LiquidMl), Is.EqualTo(("camp", "clean_water", 500)));
            Assert.That((E.InstanceName(b), E.ItemGrams(s, b), E.BottleCardLine(b)), Is.EqualTo(("瓶装净水", 530, "500毫升")));
        }
        Assert.That(bottles.Sum(b => E.ItemGrams(s, b)), Is.EqualTo(1060));
        Assert.That(Count(s, "clean_water", "camp"), Is.EqualTo(0), "原开局 10 份净水卡改为两瓶");
        Assert.That(E.Item(Bottle).Canteen!.CapacityMl, Is.EqualTo(500));
        Assert.That(E.Item(Bottle).WeightGrams, Is.EqualTo(30));
    }

    /// <summary>D6-05：同一件水瓶 530→330→30 克；名字 瓶装净水→瓶装净水→空水瓶；卡面第二行 500→300 毫升→不写；仍是同一实例。</summary>
    [Test]
    public void D6_05_DrinkDown_WeightNameLine_SameInstance()
    {
        var s = New();
        SetStats(s, 20, 80, 20, 20, 90, 60);
        var b = s.Items.Where(i => i.ItemId == Bottle).OrderBy(i => i.InstanceId).First();
        var id = b.InstanceId;
        Start(s, ActionRequest.UseInstance(id, 2));
        Run(s);
        Assert.That((b.LiquidMl, E.ItemGrams(s, b), E.InstanceName(b), E.BottleCardLine(b)), Is.EqualTo((300, 330, "瓶装净水", "300毫升")));
        SetStats(s, 20, 80, 20, 20, 90, 60);
        Start(s, ActionRequest.UseInstance(id, 3));
        Run(s);
        Assert.That((b.LiquidMl, E.ItemGrams(s, b), E.InstanceName(b), E.BottleCardLine(b)), Is.EqualTo((0, 30, "空水瓶", (string?)null)));
        Assert.That(E.FindItem(s, id), Is.SameAs(b), "喝空后仍是同一件");
        Assert.That(E.CanStart(s, ActionRequest.UseInstance(id, 1)), Is.Not.Null, "空瓶不能喝");
    }

    /// <summary>S10 D6：瓶装脏水按真实水种命名。</summary>
    [Test]
    public void D6_DirtyBottleName()
    {
        var s = New();
        var b = Make(s, Bottle, "camp", "dirty_water", 200);
        Assert.That((E.InstanceName(b), E.ItemGrams(s, b), E.BottleCardLine(b)), Is.EqualTo(("瓶装脏水", 230, "200毫升")));
    }

    /// <summary>D13-01：空水瓶详情只显示「好想用来装点什么。」，换到没有水源的地点仍是这句；有水的瓶不显示这句；不是水瓶为 null。</summary>
    [Test]
    public void D13_01_EmptyBottleHint()
    {
        var s = New();
        var empty = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.BottleHint(empty), Is.EqualTo("好想用来装点什么。"));
        E.DebugMapTeleport(s, "village");
        Assert.That(E.BottleHint(empty), Is.EqualTo("好想用来装点什么。"), "换地点短句仍在");
        var full = s.Items.First(i => i.ItemId == Bottle && i.LiquidMl == 500);
        Assert.That(E.BottleHint(full), Is.EqualTo(E.Item(Bottle).Desc));
        Assert.That(E.BottleHint(full), Does.Not.Contain("好想用来装点什么"));
        Assert.That(E.BottleHint(First(s, "pot")), Is.Null);
    }

    // ───────────── 取水装进所选容器（S05 D6／D6a、S14 D6-02／D6-04／D6-06） ─────────────

    /// <summary>D6-02：没有容器不能取（「需要可装水的容器。」）；有合格容器时卡面原因是「选择容器」占位（打开选容器层）。</summary>
    [Test]
    public void D6_02_NoContainer_CannotDraw_WithContainer_PickPending()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        Assert.That(E.CanStart(s, ActionRequest.Gather("water")), Is.EqualTo("需要可装水的容器。"));
        Assert.That(E.WaterTargets(s, "dirty_water", null), Is.Empty);
        Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.CanStart(s, ActionRequest.Gather("water")), Is.EqualTo(GameEngine.WaterPickPending));
        Assert.That(GameEngine.WaterPickPending, Is.EqualTo("选择容器"));
        Assert.That(E.ResourceCardReason(s, ActionRequest.Gather("water"), false), Is.Null, "卡面不写原因，按钮打开选容器层");
    }

    /// <summary>D6-04：空的 2000 毫升水壶在不限量的溪流浅滩取一次（原 10 分钟）装满 2000 毫升，地面没有散水。</summary>
    [Test]
    public void D6_04_Canteen_Unlimited_FillsWhole2000_TenMinutes_NoGroundWater()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var jug = Make(s, Canteen, ItemInstance.Carried);
        var t0 = s.GameMinute;
        Start(s, ActionRequest.DrawWater("water", jug.InstanceId));
        Run(s);
        Assert.That(s.GameMinute - t0, Is.EqualTo(10));
        Assert.That((jug.LiquidId, jug.LiquidMl), Is.EqualTo(("dirty_water", 2000)));
        Assert.That(Count(s, "dirty_water", "stream"), Is.EqualTo(0));
        Assert.That(s.Log.Count(l => l.Text.StartsWith("已从脏水源取脏水2000毫升，装入分量水壶。")), Is.EqualTo(1));
    }

    /// <summary>D6-04 后半：有限水源只有 300 毫升库存时本次只装 300 毫升，库存只扣 300 毫升（3 份）。</summary>
    [Test]
    public void D6_04_Limited300_Takes300_DeductsSame()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(E, s);
        Assert.That(s.Resources["w16_service_cistern"].Discovered, Is.True);
        s.Resources["w16_service_cistern"].Available = 3;
        var jug = Make(s, Canteen, ItemInstance.Carried);
        Assert.That(E.Preview(s, ActionRequest.DrawWater("w16_service_cistern", jug.InstanceId)).WaterFillLine, Is.EqualTo("装入分量水壶：预计300毫升"));
        Start(s, ActionRequest.DrawWater("w16_service_cistern", jug.InstanceId));
        Run(s);
        Assert.That(jug.LiquidMl, Is.EqualTo(300));
        Assert.That(s.Resources["w16_service_cistern"].Available, Is.EqualTo(0));
        Assert.That(Count(s, "dirty_water", "w16_service"), Is.EqualTo(0));
    }

    /// <summary>D6-06：把空水瓶拖到合法水源直接开始原行动；同一瓶装满 500 毫升，另一只同名空瓶不变。</summary>
    [Test]
    public void D6_06_DragEmptyBottle_StartsDirectly_OnlyThatBottleFills()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var a = Make(s, Bottle, ItemInstance.Carried);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var d = DropOn(s, a, "water");
        Assert.That((d.Ok, d.Verb, d.Label), Is.EqualTo((true, DropVerb.DrawWater, "取水")));
        Assert.That(d.Action!.ContainerInstanceId, Is.EqualTo(a.InstanceId));
        Start(s, d.Action);
        Run(s);
        Assert.That((a.LiquidId, a.LiquidMl, E.InstanceName(a)), Is.EqualTo(("dirty_water", 500, "瓶装脏水")));
        Assert.That((b.LiquidMl, E.InstanceName(b)), Is.EqualTo((0, "空水瓶")));
    }

    /// <summary>D6-07（Q1114）：已有 300 毫升净水的瓶拖到营区净水配给处，直接开始「领取」，完成后加 200 毫升、只扣 2 份库存。</summary>
    [Test]
    public void D6_07_PartialBottle_OnRationPoint_Adds200_Deducts2()
    {
        var s = AtNode("h02_square");
        NoCarriedContainers(E, s);
        var rs = s.Resources["h02_square_water"];
        var before = rs.Available!.Value;
        var b = Make(s, Bottle, ItemInstance.Carried, "clean_water", 300);
        var d = DropOn(s, b, "h02_square_water");
        Assert.That((d.Ok, d.Verb, d.Label), Is.EqualTo((true, DropVerb.DrawWater, "领取")));
        Start(s, d.Action!);
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(500));
        Assert.That(rs.Available, Is.EqualTo(before - 2));
        Assert.That(Count(s, "clean_water", "h02_square"), Is.EqualTo(0));
    }

    /// <summary>D6-07（Q1114 A）：本地散水源也接受兼容且有余量的分量水壶与金属锅（拖上去直接开始「取水」）；锅里已有净水时拖到脏水源静默。</summary>
    [Test]
    public void Q1114_CanteenAndPot_AcceptedOnLocalSource()
    {
        var s = AtNode("stream");
        var pot = First(s, "pot", ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, "dirty_water", 300);
        foreach (var c in new[] { pot, jug })
        {
            var d = DropOn(s, c, "water");
            Assert.That((d.Ok, d.Verb, d.Label, d.Action!.ContainerInstanceId), Is.EqualTo((true, DropVerb.DrawWater, "取水", (int?)c.InstanceId)));
        }
        Start(s, DropOn(s, pot, "water").Action!);
        Run(s);
        Assert.That((E.PotLiquid(s, pot.InstanceId), E.PotUnits(s, pot.InstanceId)), Is.EqualTo(("dirty_water", 10)), "锅容量 1000 毫升＝10 份");
        var t = AtNode("stream");
        var cleanPot = First(t, "pot", ItemInstance.Carried);
        E.CreateItems(t, "clean_water", 2, ItemInstance.ContainerOwner(cleanPot.InstanceId));
        var q = DropOn(t, cleanPot, "water");
        Assert.That((q.Ok, q.Silent), Is.EqualTo((false, true)));
    }

    /// <summary>D6-07 静默：满瓶、水种不合、拖到只发瓶装水的补给点都静默拒绝（不亮、不开始）。</summary>
    [Test]
    public void D6_07_Quiet_Full_Mixed_BottledPoint()
    {
        var s = AtNode("h02_square");
        NoCarriedContainers(E, s);
        var full = Make(s, Bottle, ItemInstance.Carried, "clean_water", 500);
        var dirty = Make(s, Bottle, ItemInstance.Carried, "dirty_water", 100);
        foreach (var c in new[] { full, dirty })
        {
            var d = DropOn(s, c, "h02_square_water");
            Assert.That((d.Ok, d.Silent, d.Action), Is.EqualTo((false, true, (ActionRequest?)null)));
        }
        Assert.That(E.CanStart(s, ActionRequest.DrawWater("h02_square_water", full.InstanceId)), Is.EqualTo("容器已满。"));
        Assert.That(E.CanStart(s, ActionRequest.DrawWater("h02_square_water", dirty.InstanceId)), Is.EqualTo("不能混装不同水种。"));

        var t = AtNode("w34_depot");
        NoCarriedContainers(E, t);
        Assert.That(t.Resources["w34_depot_bottles"].Discovered, Is.True);
        var empty = Make(t, Bottle, ItemInstance.Carried);
        var q = DropOn(t, empty, "w34_depot_bottles");
        Assert.That((q.Ok, q.Silent), Is.EqualTo((false, true)), "只发瓶装水的补给点不接受容器");
    }

    /// <summary>Q1057 A：选容器层只列合格容器（随身在前），每行「{容器名} · 可装{毫升}毫升」；全不合格时按 满→混装 给原因。</summary>
    [Test]
    public void Q1057_TargetsOnlyEligible_CarriedFirst_BlockedOrder()
    {
        var s = AtNode("h02_square");
        NoCarriedContainers(E, s);
        var ground = Make(s, Bottle, s.Ground);
        var carried = Make(s, Bottle, ItemInstance.Carried, "clean_water", 200);
        Make(s, Bottle, ItemInstance.Carried, "dirty_water", 100);
        Make(s, Bottle, ItemInstance.Carried, "clean_water", 500);
        var rows = E.WaterTargets(s, "clean_water", null);
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows.Select(r => (r.InstanceId, r.Carried, r.IntakeMl, r.Text)), Is.EqualTo(new[]
        {
            (carried.InstanceId, true, 300, "瓶装净水 · 可装300毫升"),
            (ground.InstanceId, false, 500, "空水瓶 · 可装500毫升"),
        }));
        ground.Owner = "camp";
        carried.LiquidMl = 500;
        Assert.That(E.WaterTargets(s, "clean_water", null), Is.Empty);
        Assert.That(E.WaterTargetsBlocked(s, "clean_water", null), Is.EqualTo("容器已满。"));
        carried.Owner = "camp";
        s.Items.Where(i => i.ItemId == Bottle && i.LiquidMl == 500 && i.IsCarried).ToList().ForEach(i => i.Owner = "camp");
        Assert.That(E.WaterTargetsBlocked(s, "clean_water", null), Is.EqualTo("不能混装不同水种。"));
    }

    /// <summary>选容器层（界面）的候选与开工同口径：有限水源按可用库存封顶（D6a），不是散水源为空表。</summary>
    [Test]
    public void DrawWaterTargets_LimitedByStock_NonBulkEmpty()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(E, s);
        s.Resources["w16_service_cistern"].Available = 3;
        var jug = Make(s, Canteen, ItemInstance.Carried);
        var rows = E.DrawWaterTargets(s, "w16_service_cistern");
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((rows[0].InstanceId, rows[0].IntakeMl, rows[0].Text), Is.EqualTo((jug.InstanceId, 300, "分量水壶 · 可装300毫升")));
        var t = AtNode("w34_depot");
        NoCarriedContainers(E, t);
        Make(t, Bottle, ItemInstance.Carried);
        Assert.That(E.DrawWaterTargets(t, "w34_depot_bottles"), Is.Empty, "瓶装水点不是散水源");
        Assert.That(E.DrawWaterTargets(t, "no_such_node"), Is.Empty);
    }

    /// <summary>预览：确认句「取水（10分钟）」、估算行「装入{容器名}：预计{毫升}毫升」；配给处动作名「领取」。</summary>
    [Test]
    public void Preview_ConfirmAndEstimate()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var p = E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId));
        Assert.That((p.ConfirmText, p.WaterFillLine), Is.EqualTo(("取水（10分钟）", "装入空水瓶：预计500毫升")));
        var t = AtNode("h02_square");
        NoCarriedContainers(E, t);
        var c = Make(t, Bottle, ItemInstance.Carried);
        var q = E.Preview(t, ActionRequest.DrawWater("h02_square_water", c.InstanceId));
        Assert.That((q.ConfirmText, q.WaterFillLine), Is.EqualTo(("领取（10分钟）", "装入空水瓶：预计500毫升")));
    }

    /// <summary>
    /// B61a1 修复（取水预测负重行）：装进随身容器时预估给装入后的随身重量＝现重＋预计整百毫升×每 100 毫升 100 克（S06 D6b、Q1056 A）；
    /// 随身只容许 200—299 克时按 200 毫升算；地面容器不增随身重量（null，界面沿原「采集后不自动增加」）。
    /// </summary>
    [Test]
    public void Preview_CarriedGramsAfter_Whole100_GroundNull()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var g0 = E.CarriedGrams(s);
        Assert.That(E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId)).CarriedGramsAfter, Is.EqualTo(g0 + 500));
        LeaveRoom(s, 299);
        var g1 = E.CarriedGrams(s);
        var p = E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId));
        Assert.That((p.WaterFillLine, p.CarriedGramsAfter), Is.EqualTo(("装入空水瓶：预计200毫升", (int?)(g1 + 200))));
        b.Owner = s.Ground;
        var q = E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId));
        Assert.That((q.WaterFillLine, q.CarriedGramsAfter), Is.EqualTo(("装入空水瓶：预计500毫升", (int?)null)));
        Assert.That(E.Preview(s, ActionRequest.Explore()).CarriedGramsAfter, Is.Null, "对照：别的行动不给");
    }

    /// <summary>
    /// B61a1 试玩修复 B1（Q1056 A、Q1057 A）：地面两只满瓶＋随身锅只因 30 公斤装不下 → 写「装入后携带将超过30公斤」，不被「容器已满。」盖掉；
    /// 对照：只有满瓶时「容器已满。」；满瓶＋混装（无超重）沿原先满；混装＋超重也写超重句。
    /// </summary>
    [Test]
    public void B1_FullBottlesPlusOverweightPot_ReportsOverweight()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        Make(s, Bottle, s.Ground, "dirty_water", 500);
        Make(s, Bottle, s.Ground, "dirty_water", 500);
        Assert.That(E.WaterTargetsBlocked(s, "dirty_water", null), Is.EqualTo("容器已满。"), "对照：只有满瓶");
        var pot = Make(s, "pot", ItemInstance.Carried);
        E.CreateItems(s, "dirty_water", 6, ItemInstance.ContainerOwner(pot.InstanceId));   // 锅 600/1000 毫升
        LeaveRoom(s, 99);
        Assert.That(E.WaterTargets(s, "dirty_water", null), Is.Empty);
        Assert.That(E.WaterTargetsBlocked(s, "dirty_water", null), Is.EqualTo("装入后携带将超过30公斤"));
        Assert.That(E.CanStart(s, ActionRequest.Gather("water")), Is.EqualTo("装入后携带将超过30公斤"), "点「取水」与右栏同句");

        var t = AtNode("h02_square");
        NoCarriedContainers(E, t);
        Make(t, Bottle, t.Ground, "clean_water", 500);
        Make(t, Bottle, t.Ground, "dirty_water", 100);
        Assert.That(E.WaterTargetsBlocked(t, "clean_water", null), Is.EqualTo("容器已满。"), "满＋混装、无超重：沿原先满");
        Make(t, Bottle, ItemInstance.Carried);
        LeaveRoom(t, 99);
        Assert.That(E.WaterTargetsBlocked(t, "clean_water", null), Is.EqualTo("装入后携带将超过30公斤"), "混装＋超重：超重句");
    }

    /// <summary>
    /// B61a1 试玩修复 B2（Q1057 A「取水（{耗时}）」）：确认按钮的耗时与预估耗时同源——随身超过 20 公斤软上限时工作变慢，按钮跟着写实际预估；
    /// 对照：轻装时仍「取水（10分钟）」。
    /// </summary>
    [Test]
    public void B2_ConfirmText_UsesEstimatedMinutes()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var b = Make(s, Bottle, s.Ground);
        var light = E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId));
        Assert.That((light.EstimatedMinutes, light.ConfirmText), Is.EqualTo((10, "取水（10分钟）")));
        LeaveRoom(s, 1000);   // 起点：随身约 29 公斤（超过 20 公斤软上限）
        var heavy = E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId));
        Assert.That(heavy.EstimatedMinutes, Is.GreaterThan(10), "起点：超重后变慢");
        Assert.That(heavy.ConfirmText, Is.EqualTo($"取水（{Clock.Duration(heavy.EstimatedMinutes)}）"));
        Assert.That(heavy.ConfirmText, Is.EqualTo("取水（15分钟）"));   // 10 分钟 × 超重 1.25＝12.5 分钟，按 5 分钟段推到 15 分钟（配置 workFactors.overweight）
        var m0 = s.GameMinute;
        Start(s, ActionRequest.DrawWater("water", b.InstanceId));
        Run(s);
        Assert.That(s.GameMinute - m0, Is.EqualTo(heavy.EstimatedMinutes), "实际耗时与按钮一致");
    }

    /// <summary>所选容器在开工前失效（被放回营地）→「容器已变，请重选。」；占用中的容器不出现在候选里。</summary>
    [Test]
    public void Changed_And_LockedContainerNotOffered()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var req = ActionRequest.DrawWater("water", b.InstanceId);
        Assert.That(E.CanStart(s, req), Is.Null);
        b.Owner = "camp";
        Assert.That(E.CanStart(s, req), Is.EqualTo("容器已变，请重选。"));
        b.Owner = ItemInstance.Carried;
        Start(s, req);
        Assert.That(E.WaterTargets(s, "dirty_water", null).Select(r => r.InstanceId), Does.Not.Contain(b.InstanceId), "行动占用的瓶不再是候选");
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(500));
    }

    // ───────────── 30 公斤（Q1056 A、B61a-04） ─────────────

    /// <summary>开始：随身只容许 200—299 克时只计划 200 毫升；不足 100 克时不能开始，点「取水」给原因、拖放静默。</summary>
    [Test]
    public void Q1056_Start_FitsWhole100_OrRefuses()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        LeaveRoom(s, 299);
        Assert.That(E.Preview(s, ActionRequest.DrawWater("water", b.InstanceId)).WaterFillLine, Is.EqualTo("装入空水瓶：预计200毫升"));
        Assert.That(E.WaterTargets(s, "dirty_water", null).Single().IntakeMl, Is.EqualTo(200));

        var t = AtNode("stream");
        NoCarriedContainers(E, t);
        var c = Make(t, Bottle, ItemInstance.Carried);
        LeaveRoom(t, 99);
        Assert.That(E.CanStart(t, ActionRequest.DrawWater("water", c.InstanceId)), Is.EqualTo("装入后携带将超过30公斤"));
        Assert.That(E.CanStart(t, ActionRequest.Gather("water")), Is.EqualTo("装入后携带将超过30公斤"), "点「取水」给原因");
        var d = DropOn(t, c, "water");
        Assert.That((d.Ok, d.Silent), Is.EqualTo((false, true)), "拖放静默拒绝");
        // 同一件放在地面不受随身重量限制（正向对照）
        c.Owner = t.Ground;
        Assert.That(E.CanStart(t, ActionRequest.DrawWater("water", c.InstanceId)), Is.Null);
    }

    /// <summary>B61a-04 后半：原计划取 300 毫升，结束时随身只容许再装 200 毫升 → 容器加 200 毫升，水源扣 200 毫升。</summary>
    [Test]
    public void B61a_04_End_OnlyLegalWhole100_DeductsSame()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(E, s);
        var rs = s.Resources["w16_service_cistern"];
        rs.Available = 3;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId));
        Assert.That((s.Main!.ReservedResourceUnits, rs.Reserved), Is.EqualTo((3, 3)), "开工按 300 毫升预留");
        LeaveRoom(s, 299);
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(200));
        Assert.That((rs.Available, rs.Reserved), Is.EqualTo((1, 0)), "只扣实际装入的 2 份，多预留的 1 份退回");
    }

    /// <summary>结束时一份都装不下：不产水、不扣水、不发经验，写未完成。</summary>
    [Test]
    public void End_NothingFits_NoWater_NoDeduct()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(E, s);
        var rs = s.Resources["w16_service_cistern"];
        rs.Available = 3;
        var b = Make(s, Bottle, ItemInstance.Carried);
        var xp = s.Skills["gathering"].Xp;
        Start(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId));
        LeaveRoom(s, 99);
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(0));
        Assert.That((rs.Available, rs.Reserved), Is.EqualTo((3, 0)));
        Assert.That(s.Skills["gathering"].Xp, Is.EqualTo(xp));
        Assert.That(s.Log.Count(l => l.Text == "采集山间服务站蓄水池未完成。装入后携带将超过30公斤。未获得产物。"), Is.EqualTo(1));
    }

    // ───────────── 包装水改发水瓶（B61a-03） ─────────────

    /// <summary>B61a-03：瓶装水点一次原 1000 毫升 → 两瓶各 500 毫升；库存只剩 700 毫升时按 500＋200 分装；地面没有净水卡。</summary>
    [Test]
    public void B61a_03_BottledPoint_TwoBottles_LastHoldsRemainder()
    {
        var s = AtNode("w34_depot");
        var rs = s.Resources["w34_depot_bottles"];
        rs.Available = 10;
        Start(s, ActionRequest.Gather("w34_depot_bottles"));
        Run(s);
        var got = s.Items.Where(i => i.ItemId == Bottle && i.Owner == "w34_depot").OrderBy(i => i.InstanceId).ToList();
        Assert.That(got.Count, Is.EqualTo(2));
        Assert.That(got.Select(b => (b.LiquidId, b.LiquidMl)), Is.EqualTo(new[] { ("clean_water", 500), ("clean_water", 500) }));
        Assert.That(Count(s, "clean_water", "w34_depot"), Is.EqualTo(0));
        Assert.That(s.Log.Count(l => l.Text.Contains("瓶装净水×2")), Is.EqualTo(1));

        var t = AtNode("w34_depot");
        t.Resources["w34_depot_bottles"].Available = 7;
        Start(t, ActionRequest.Gather("w34_depot_bottles"));
        Run(t);
        var got2 = t.Items.Where(i => i.ItemId == Bottle && i.Owner == "w34_depot").OrderBy(i => i.InstanceId).ToList();
        Assert.That(got2.Count, Is.EqualTo(2));
        Assert.That(got2.Select(b => b.LiquidMl), Is.EqualTo(new[] { 500, 200 }));
    }

    /// <summary>B61a-03：检查哨任务领取原 1000 毫升净水 → 两瓶各 500 毫升（任务奖励改发水瓶）。</summary>
    [Test]
    public void B61a_03_CampaignClaim_GivesBottles()
    {
        var s = New();
        s.Progress.Flags.Add("checkpoint_obstruction_cleared");   // 起点：检查哨拦路战已胜（旧档可信清障事实，B22f Q193）
        E.DebugMapTeleport(s, "m02_checkpoint");
        E.DebugSetProgress(s, "m02_checkpoint", 100);
        ReadDialogues(s);
        s.Resources["m02_checkpoint_duty"].Discovered = true;
        var res = E.Resource("m02_checkpoint_duty");
        Assert.That(res.Outputs["clean_water"], Is.EqualTo(10));
        Assert.That(E.CanStart(s, ActionRequest.Gather("m02_checkpoint_duty")), Is.Null);
        Start(s, ActionRequest.Gather("m02_checkpoint_duty"));
        Run(s);
        var got = s.Items.Where(i => i.ItemId == Bottle && i.Owner != "camp").ToList();
        Assert.That(got.Count, Is.EqualTo(2));
        Assert.That(got.Select(b => b.LiquidMl), Is.EqualTo(new[] { 500, 500 }));
        Assert.That(s.Items.Count(i => i.ItemId == "clean_water" && i.Owner != "camp"), Is.EqualTo(0));
    }

    // ───────────── 净水计数（B61a-04 前半、Q1055 A） ─────────────

    /// <summary>B61a-04：营地瓶、壶各 500 毫升净水计 10 份；再加 5 份净水卡满 15 份才算补给检查达标（另需 2 份熟制块根）。</summary>
    [Test]
    public void B61a_04_SupplyCheck_BottleAndCanteenCount10()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == Bottle);   // 起点：只留本例给的瓶与壶
        E.DebugGive(s, "cooked_root", 2, "camp");
        Make(s, Bottle, "camp", "clean_water", 500);
        Make(s, Canteen, "camp", "clean_water", 500);
        Assert.That(E.CleanWaterPortionsIn(s, p => p == "camp"), Is.EqualTo(10));
        E.DebugGive(s, "clean_water", 4, "camp");
        E.UpdateFlags(s);
        Assert.That(s.Progress.Flags, Does.Not.Contain("supplyReady"), "14 份不达标");
        E.DebugGive(s, "clean_water", 1, "camp");
        E.UpdateFlags(s);
        Assert.That(s.Progress.Flags, Does.Contain("supplyReady"), "瓶 5＋壶 5＋卡 5＝15");
    }

    /// <summary>检查范围外（别处地面）的瓶装净水不计；瓶里的脏水不计。</summary>
    [Test]
    public void B61a_04_SupplyCheck_OutOfScopeOrDirty_NotCounted()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == Bottle);
        E.DebugGive(s, "cooked_root", 2, "camp");
        Make(s, Bottle, "field", "clean_water", 500);
        Make(s, Bottle, "camp", "dirty_water", 500);
        E.DebugGive(s, "clean_water", 10, "camp");
        E.UpdateFlags(s);
        Assert.That(s.Progress.Flags, Does.Not.Contain("supplyReady"));
        Assert.That(E.CleanWaterPortionsIn(s, p => p == "camp" || p == ItemInstance.Carried), Is.EqualTo(0));
    }

    /// <summary>B61a-04：远行准备只数随身：随身瓶、壶各 500 毫升净水计 10 份；营地地面的瓶不计。</summary>
    [Test]
    public void B61a_04_JourneyPrep_CarriedBottleAndCanteen10()
    {
        var s = New();
        Make(s, Bottle, ItemInstance.Carried, "clean_water", 500);
        Make(s, Canteen, ItemInstance.Carried, "clean_water", 500);
        var carriedCards = s.Items.Where(i => i.ItemId == "clean_water" && E.PlaceOf(s, i) == ItemInstance.Carried).Sum(i => i.Count);
        Assert.That(E.JourneyPreviewOf(s).CleanWater, Is.EqualTo(carriedCards + 10));
        Assert.That(s.Items.Count(i => i.ItemId == Bottle && i.Owner == "camp" && i.LiquidMl == 500), Is.EqualTo(2), "营地两瓶在地面，不计");
    }

    // ───────────── 城里兑换与救助（B61a1-01、Q1106 B） ─────────────

    private GameState AtOffice()
    {
        var s = New();
        E.DebugMapTeleport(s, "h05_appraisal");
        ReadDialogues(s);
        return s;
    }

    private ItemInstance Sample(GameState s) =>
        E.CreateItems(s, "active_substance_white_unidentified", 1, ItemInstance.Carried, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b61a1" }).Single();

    /// <summary>B61a1-01：报价 1000 毫升、所选水壶只能再装 500 毫升 → 确认显示 500 毫升、实际装 500 毫升、新增重量按 500 克。</summary>
    [Test]
    public void B61a1_01_Appraisal_Quote1000_Room500_Gives500()
    {
        var s = AtOffice();
        var sample = Sample(s);
        E.AppraisalPreview(s);
        s.City.Quotes.Single().Offers["white_for_water"] = 10;   // 起点：当日报价取上限 10 份（S10 B61a1：1 份＝100 毫升 → 1000 毫升）
        var v = E.AppraisalPreview(s).Offers.Single(o => o.OfferId == "white_for_water");
        Assert.That((v.Text, v.WaterLimitMl), Is.EqualTo(("净水1000毫升", (int?)1000)));
        var jug = Make(s, Canteen, ItemInstance.Carried, "clean_water", 1500);
        var row = E.WaterTargets(s, "clean_water", 1000).Single(r => r.InstanceId == jug.InstanceId);
        Assert.That((row.IntakeMl, DrawWaterCopy.IntoLineText(row.Name, row.IntakeMl)), Is.EqualTo((500, "装入分量水壶：500毫升")));
        var g0 = E.ItemGrams(s, jug);
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, jug.InstanceId).Ok, Is.True);
        Run(s);
        ReadDialogues(s);
        Assert.That(jug.LiquidMl, Is.EqualTo(2000));
        Assert.That(E.ItemGrams(s, jug) - g0, Is.EqualTo(500));
        Assert.That(Count(s, "clean_water", "h05_appraisal"), Is.EqualTo(0));
        Assert.That(s.Log.Count(l => l.Text.Contains("净水500毫升（普通，0.50公斤）装入分量水壶")), Is.EqualTo(1));
    }

    /// <summary>Q1106 B：兑换净水不选容器不能开工；一个合格容器都没有时给「需要可装水的容器。」。</summary>
    [Test]
    public void Q1106_Appraisal_NeedsContainer()
    {
        var s = AtOffice();
        NoCarriedContainers(E, s);
        var sample = Sample(s);
        E.AppraisalPreview(s);
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water").Reason, Is.EqualTo("需要可装水的容器。"));
        var b = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water").Reason, Is.EqualTo("选择容器"));
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, b.InstanceId).Ok, Is.True);
    }

    private GameState AtAlms()
    {
        var s = New();
        s.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, "c04_alms");
        ReadDialogues(s);
        SetStats(s, 15, 30, 30, 15, 80, 70);
        return s;
    }

    /// <summary>B61a1-01：原额 500 毫升的救助净水，所选瓶只能再装 300 毫升 → 装 300 毫升；选项文字「净水500毫升」。</summary>
    [Test]
    public void B61a1_01_Relief_Gives_ActualRoom()
    {
        var s = AtAlms();
        var choice = E.CityServicePreview(s, "church_relief_ration")!.Choices.Single(c => c.Id == "relief_water");
        Assert.That((choice.WaterId, choice.WaterLimitMl), Is.EqualTo(("clean_water", (int?)500)));
        Assert.That(choice.Label, Does.StartWith("净水500毫升"));
        var b = Make(s, Bottle, ItemInstance.Carried, "clean_water", 200);
        Assert.That(E.StartCityService(s, "church_relief_ration", GameState.PlayerId, "relief_water", null, b.InstanceId).Ok, Is.True);
        Run(s);
        ReadDialogues(s);
        Assert.That(b.LiquidMl, Is.EqualTo(500));
        Assert.That(Count(s, "clean_water", "c04_alms"), Is.EqualTo(0));
        Assert.That(s.Log.Count(l => l.Text.Contains("装入瓶装净水：300毫升。")), Is.EqualTo(1));
    }

    /// <summary>救助净水只用玩家本人随身或当前地面的容器：同伴随身的瓶不是候选，指定它开工被拒「容器已变，请重选。」。</summary>
    [Test]
    public void Q1106_Relief_OnlyPlayerOrGroundContainers()
    {
        var s = AtAlms();
        NoCarriedContainers(E, s);
        var mate = Make(s, Bottle, ItemInstance.CarriedOwner("a1"));
        Assert.That(E.WaterTargets(s, "clean_water", 500), Is.Empty);
        Assert.That(E.StartCityService(s, "church_relief_ration", GameState.PlayerId, "relief_water", null, mate.InstanceId).Reason, Is.EqualTo("容器已变，请重选。"));
        var ground = Make(s, Bottle, s.Ground);
        Assert.That(E.WaterTargets(s, "clean_water", 500).Single().InstanceId, Is.EqualTo(ground.InstanceId));
        Assert.That(E.StartCityService(s, "church_relief_ration", GameState.PlayerId, "relief_water", null, ground.InstanceId).Ok, Is.True);
    }

    // ───────────── 存档 62→63 ─────────────

    /// <summary>
    /// 旧档 62：在办旧取水（无容器记录）。
    /// B61a2b 改（读档链再经 63→64；S10 B61a Q1053 撤水卡；00 总则 04 旧档保守）：原「已有水卡数量不变、不补水瓶；在办旧取水落脏水卡」，
    /// 现营地 10 份净水卡读档时就地装成 2 只 500 毫升的水瓶，在办旧取水完成时等量装成水瓶落地面。
    /// </summary>
    [Test]
    public void Migration62To63_LegacyGather_CardsBottled()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        s.Items.RemoveAll(i => i.ItemId == Bottle);
        E.DebugGive(s, "clean_water", 10, "camp");
        var jug = Make(s, Canteen, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("water", jug.InstanceId));
        var json = JObject.Parse(SaveSerializer.Serialize(s));
        json["SchemaVersion"] = "62";
        var main = (JObject)json["Main"]!;
        main.Remove("DrawContainerId");
        main.Remove("DrawUnits");
        main["LockedItemIds"] = new JArray();
        var t = SaveSerializer.Deserialize(json.ToString(), Cfg);
        Assert.That(t.SchemaVersion, Is.EqualTo("65"));   // B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That(t.Main!.DrawContainerId, Is.Null);
        Assert.That(Count(t, "clean_water"), Is.EqualTo(0), "不再有水卡");
        Assert.That(t.Items.Where(i => i.ItemId == Bottle).Select(i => (i.Owner, i.LiquidId, i.LiquidMl)), Is.EqualTo(new[] { ("camp", "clean_water", 500), ("camp", "clean_water", 500) }), "10 份净水就地装成 2 瓶");
        Run(t);
        var drawn = t.Items.Where(i => i.ItemId == Bottle && i.Owner == "stream").Sum(i => i.LiquidMl);
        Assert.That(drawn, Is.EqualTo(Cfg.Resources.Single(r => r.NodeId == "water").Outputs["dirty_water"] * 100), "旧在办取水等量装瓶落地面");
        Assert.That(Count(t, "dirty_water"), Is.EqualTo(0));
        Assert.That(E.FindItem(t, jug.InstanceId)!.LiquidMl, Is.EqualTo(0));
    }

    /// <summary>新档（63）在办取水读档后仍装进原容器，不落水卡（正向对照）。</summary>
    [Test]
    public void Save63_InProgressDraw_ResumesIntoSameContainer()
    {
        var s = AtNode("stream");
        NoCarriedContainers(E, s);
        var jug = Make(s, Canteen, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("water", jug.InstanceId));
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That((t.SchemaVersion, t.Main!.DrawContainerId), Is.EqualTo(("65", (int?)jug.InstanceId)));   // B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Run(t);
        Assert.That(E.FindItem(t, jug.InstanceId)!.LiquidMl, Is.EqualTo(2000));
        Assert.That(Count(t, "dirty_water", "stream"), Is.EqualTo(0));
    }
}
