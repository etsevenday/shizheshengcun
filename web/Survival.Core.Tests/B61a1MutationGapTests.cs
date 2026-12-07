using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a1「水瓶与取水装进容器」变异测试补测（基线 b198f7f7..a6e533f6 第一次 78.6%、存活 81、无覆盖 15；逐条处理见开发记录 B61a1.8）。
/// 期望值出处：S05 D6／D6a（散水取水开始与完成重验水种、空余、位置、可用库存和锁定；「取水」「领取」）、S06 D6b（水瓶 500 毫升、空瓶 30 克、每 100 毫升 100 克）、
/// S07 D13（「好想用来装点什么。」）、S10 B61a／B61a1（包装水改发水瓶、按所选容器实际可装量发放）、Q1053（不混装、水瓶不接水卡装倒）、Q1054 A（配给处「领取」）、
/// Q1056 A（30 公斤硬上限、整百毫升）、Q1057 A（选容器层顺序与暂用句）、Q1106 B（兑换与救助净水选容器）；数值取 data/config.v0.6.json
/// （溪流浅滩每次 10 分钟、山间服务站蓄水池每日补 20、施济处净水 5 份、鉴定所换物 5 分钟、布料 100 克、锅 1000 毫升）。
/// 结果句沿开发记录 B61a1.5 暂用文案。
/// </summary>
public class B61a1MutationGapTests : TestBase
{
    protected override bool NoEnemyApproach => true;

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

    /// <summary>起点：把随身的水容器放回营地，只留测试自己给的容器。</summary>
    private void NoCarriedContainers(GameState s)
    {
        foreach (var c in s.Items.Where(i => i.IsCarried && E.IsWaterContainer(i)).ToList()) c.Owner = "camp";
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    /// <summary>起点：用 100 克一份的植物纤维压重，使随身余量落在 [maxRoom−99, maxRoom] 克。</summary>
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

    // ───────────── 默认值（配置缺字段、界面行未填时不冒出文字） ─────────────

    /// <summary>水瓶配置与选容器行的文字字段默认为空串（配置里缺字段时不显示任何占位文字）。</summary>
    [Test]
    public void Defaults_BottleConfigAndTargetRow_Empty()
    {
        var b = new BottleConfig();
        Assert.That((b.EmptyName, b.EmptyHint), Is.EqualTo(("", "")));
        var r = new WaterTargetRow();
        Assert.That((r.ItemId, r.Name, r.Text), Is.EqualTo(("", "", "")));
        // 正向对照：发布配置里的水瓶名与短句（S10 D6「空水瓶」、S07 D13「好想用来装点什么。」）
        var cfg = E.Item(Bottle).Bottle!;
        Assert.That((cfg.EmptyName, cfg.EmptyHint), Is.EqualTo(("空水瓶", "好想用来装点什么。")));
    }

    // ───────────── 水瓶详情与容器读数 ─────────────

    /// <summary>S07 D13：瓶里记着水种但 0 毫升仍是空瓶，详情只写短句；有水才用 S10 目录句。</summary>
    [Test]
    public void BottleHint_ZeroMlWithLiquidId_IsEmptyHint()
    {
        var s = New();
        var b = Make(s, Bottle, "camp", "clean_water", 0);
        Assert.That(E.BottleHint(b), Is.EqualTo("好想用来装点什么。"));
        b.LiquidMl = 100;
        Assert.That(E.BottleHint(b), Is.EqualTo("取水要用容器。脏水倒进锅烧成净水后，可以装回空水瓶。"));
    }

    /// <summary>Q1053：瓶里残留脏水记号但 0 毫升，算空瓶，可以装净水 500 毫升；真有 100 毫升脏水才是混装。</summary>
    [Test]
    public void ContainerLiquid_ZeroMl_NotMixed()
    {
        var s = New();
        var b = Make(s, Bottle, "camp", "dirty_water", 0);
        Assert.That(E.ContainerLiquid(s, b), Is.Null);
        Assert.That(E.WaterIntakeMl(s, b, "clean_water", null, out var why), Is.EqualTo(500));
        Assert.That(why, Is.Null);
        b.LiquidMl = 100;
        Assert.That(E.WaterIntakeMl(s, b, "clean_water", null, out var why2), Is.EqualTo(0));
        Assert.That(why2, Is.EqualTo("不能混装不同水种。"));
    }

    /// <summary>锅里 3 份脏水＝300 毫升，锅 1000 毫升还能装 700 毫升（锅读锅里的水，不读锅实例的 LiquidMl）。</summary>
    [Test]
    public void ContainerMl_Pot_FromContents()
    {
        var s = New();
        var pot = Make(s, "pot", "camp");
        E.CreateItems(s, "dirty_water", 3, ItemInstance.ContainerOwner(pot.InstanceId));
        Assert.That(E.ContainerMl(s, pot), Is.EqualTo(300));
        Assert.That(E.WaterIntakeMl(s, pot, "dirty_water", null, out var why), Is.EqualTo(700));
        Assert.That(why, Is.Null);
    }

    /// <summary>锅里有被别的行动预留的东西时锅不是候选（S05 D6「锁定」）；同一锅内容未预留时是候选。</summary>
    [Test]
    public void PotWithReservedContent_NotUsable()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var pot = Make(s, "pot", ItemInstance.Carried);
        var w = E.CreateItems(s, "dirty_water", 2, ItemInstance.ContainerOwner(pot.InstanceId)).Single();
        Assert.That(E.WaterContainerUsable(s, pot), Is.True, "内容未预留");
        Assert.That(E.WaterTargets(s, "dirty_water", null).Select(r => (r.InstanceId, r.IntakeMl)), Is.EqualTo(new[] { (pot.InstanceId, 800) }));
        w.ReservedBy = 999;
        Assert.That(E.WaterContainerUsable(s, pot), Is.False);
        Assert.That(E.WaterTargets(s, "dirty_water", null), Is.Empty);
    }

    // ───────────── 整百毫升裁量（Q1056 A） ─────────────

    /// <summary>余量正好 100 毫升（瓶里 400）→ 能装 100 毫升；上限 0 毫升（来源已发完）→「容器已满。」装 0。</summary>
    [Test]
    public void Intake_Exactly100_And_LimitZero()
    {
        var s = New();
        var b = Make(s, Bottle, "camp", "clean_water", 400);
        Assert.That(E.WaterIntakeMl(s, b, "clean_water", null, out var why), Is.EqualTo(100));
        Assert.That(why, Is.Null);
        var e = Make(s, Bottle, "camp");
        Assert.That(E.WaterIntakeMl(s, e, "clean_water", 0, out var why0), Is.EqualTo(0));
        Assert.That(why0, Is.EqualTo("容器已满。"));
        Assert.That(E.WaterIntakeMl(s, e, "clean_water", 50, out var why50), Is.EqualTo(0), "不足 100 毫升的上限也装不了");
        Assert.That(why50, Is.EqualTo("容器已满。"));
    }

    /// <summary>Q1056 A：随身只容许 100—199 克 → 装 100 毫升（整百）。</summary>
    [Test]
    public void Intake_CarriedRoom100to199_Gives100()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        LeaveRoom(s, 199);
        Assert.That(E.WaterIntakeMl(s, b, "dirty_water", null, out var why), Is.EqualTo(100));
        Assert.That(why, Is.Null);
    }

    // ───────────── 候选顺序、动作名、卡面原因 ─────────────

    /// <summary>Q1057 A：同处的容器按实例号升序（随身在前）。</summary>
    [Test]
    public void Targets_SamePlace_AscendingInstanceId()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var a = Make(s, Bottle, ItemInstance.Carried);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var g1 = Make(s, Bottle, s.Ground);
        var g2 = Make(s, Bottle, s.Ground);
        var ids = E.WaterTargets(s, "dirty_water", null).Select(r => r.InstanceId).ToList();
        Assert.That(ids.Count, Is.EqualTo(4));
        Assert.That(ids, Is.EqualTo(new[] { a.InstanceId, b.InstanceId, g1.InstanceId, g2.InstanceId }));
    }

    /// <summary>S05 D6／S07 D11：营门蓄水渠（不给经验但不限量）与蓄水池动作名「取水」；Q1054 A：营区净水配给处「领取」。</summary>
    [Test]
    public void BulkVerb_GateRawWater_Cistern_Ration()
    {
        Assert.That(GameEngine.BulkVerb(E.Resource("h01_gate_raw_water")), Is.EqualTo("取水"));
        Assert.That(GameEngine.BulkVerb(E.Resource("w16_service_cistern")), Is.EqualTo("取水"));
        Assert.That(GameEngine.BulkVerb(E.Resource("h02_square_water")), Is.EqualTo("领取"));
    }

    /// <summary>在办时卡面只写资源自身状态：只因 30 公斤装不下不写原因；不在办时照常给「装入后携带将超过30公斤」。</summary>
    [Test]
    public void ResourceCardReason_OverweightOnly_HiddenWhileBusy()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        Make(s, Bottle, ItemInstance.Carried);
        LeaveRoom(s, 99);
        Assert.That(E.ResourceCardReason(s, ActionRequest.Gather("water"), true), Is.Null);
        Assert.That(E.ResourceCardReason(s, ActionRequest.Gather("water"), false), Is.EqualTo("装入后携带将超过30公斤"));
    }

    /// <summary>有限散水源库存 0：会补充的写原句「库存为0，下次00:00补充20」；不补充的写「已采尽，不再补充」（同普通采集原句）。</summary>
    [Test]
    public void BulkStockZero_RefillOrExhausted()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        s.Resources["w16_service_cistern"].Available = 0;
        Assert.That(E.CanStart(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId)), Is.EqualTo("库存为0，下次00:00补充20"));

        var cfg = LoadConfig();
        cfg.Resources.Single(r => r.NodeId == "w16_service_cistern").DailyRefill = 0;   // 起点：配置变体，蓄水池不再补充
        E = new GameEngine(cfg);
        var t = AtNode("w16_service");
        NoCarriedContainers(t);
        var c = Make(t, Bottle, ItemInstance.Carried);
        t.Resources["w16_service_cistern"].Available = 0;
        Assert.That(E.CanStart(t, ActionRequest.DrawWater("w16_service_cistern", c.InstanceId)), Is.EqualTo("已采尽，不再补充"));
    }

    // ───────────── 取水开工与完成 ─────────────

    /// <summary>开工行动名「采集{水源名}」（沿原采集行动名）；完成句「已从{水源名}取{水种}{毫升}毫升，装入{容器名}。」＋经验＋句号；预估经验行与完成一致。</summary>
    [Test]
    public void Draw_LabelXpAndExactResultText()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var req = ActionRequest.DrawWater("water", b.InstanceId);
        Assert.That(E.Preview(s, req).XpGains, Is.EqualTo(new[] { "采集经验+4（此处今日第1/3次计经验；今日采集经验0/60）" }));   // B7b Q55：野外 10 分钟 → 2×ceil(10/5)＝4；同点每日前 3 次、采集日上限 60
        Start(s, req);
        Assert.That(s.Main!.Label, Is.EqualTo("采集脏水源"));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(s.Log.Count(l => l.Text == "已从脏水源取脏水500毫升，装入空水瓶。采集经验+4。"), Is.EqualTo(1));
    }

    /// <summary>装进锅：水在锅里成份数（10 份），锅实例本身不记水量与水种。</summary>
    [Test]
    public void Draw_IntoPot_PotInstanceHasNoLiquidFields()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var pot = Make(s, "pot", ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("water", pot.InstanceId));
        Run(s);
        Assert.That((E.PotLiquid(s, pot.InstanceId), E.PotUnits(s, pot.InstanceId)), Is.EqualTo(("dirty_water", 10)));
        Assert.That((pot.LiquidId, pot.LiquidMl), Is.EqualTo(((string?)null, 0)));
    }

    /// <summary>有限水源只剩 1 份：装 100 毫升、扣 1 份（整百毫升最小一份照样成功）。</summary>
    [Test]
    public void Draw_StockOne_Gives100()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(s);
        var rs = s.Resources["w16_service_cistern"];
        rs.Available = 1;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId));
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(100));
        Assert.That((rs.Available, rs.Reserved), Is.EqualTo((0, 0)));
    }

    /// <summary>
    /// S05 D6 完成重验位置：取水中途容器被放回营地 →「未完成。容器已变，请重选。未获得产物。」，有限库存原样退回；
    /// 这是正常结束（不是腐败中止），行动清掉、容器解锁。
    /// </summary>
    [Test]
    public void Draw_ContainerMovedAway_Fails_ActionCleared()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(s);
        var rs = s.Resources["w16_service_cistern"];
        rs.Available = 3;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId));
        b.Owner = "camp";   // 起点：中途容器离开随身与当前地面
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(b.LiquidMl, Is.EqualTo(0));
        Assert.That((rs.Available, rs.Reserved), Is.EqualTo((3, 0)));
        Assert.That(s.Log.Count(l => l.Text == "采集山间服务站蓄水池未完成。容器已变，请重选。未获得产物。"), Is.EqualTo(1));
        Assert.That(s.Main, Is.Null);
        b.Owner = ItemInstance.Carried;
        Assert.That(E.WaterContainerUsable(s, b), Is.True, "行动结束后容器解锁");
    }

    /// <summary>S05 D6 完成重验：容器在中途不见了 → 同样「容器已变，请重选。」、库存退回。</summary>
    [Test]
    public void Draw_ContainerGone_Fails()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(s);
        var rs = s.Resources["w16_service_cistern"];
        rs.Available = 3;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId));
        s.Items.Remove(b);   // 起点：中途容器消失
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That((rs.Available, rs.Reserved), Is.EqualTo((3, 0)));
        Assert.That(s.Log.Count(l => l.Text == "采集山间服务站蓄水池未完成。容器已变，请重选。未获得产物。"), Is.EqualTo(1));
    }

    /// <summary>S05 D6 完成重验锁定：容器中途被别的行动预留 → 失败；本行动自己的锁不算（正向对照见其它完成用例）。</summary>
    [Test]
    public void Draw_ContainerReservedByOther_Fails()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("water", b.InstanceId));
        b.ReservedBy = 999;   // 起点：被别的行动预留
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(0));
        Assert.That(s.Log.Count(l => l.Text == "采集脏水源未完成。容器已变，请重选。未获得产物。"), Is.EqualTo(1));
        // 正向对照：没被别人预留时照常装满
        var t = AtNode("stream");
        NoCarriedContainers(t);
        var c = Make(t, Bottle, ItemInstance.Carried);
        Start(t, ActionRequest.DrawWater("water", c.InstanceId));
        Run(t);
        Assert.That(c.LiquidMl, Is.EqualTo(500));
    }

    // ───────────── 空瓶饮用、水瓶不走水卡装倒（Q1053） ─────────────

    /// <summary>空水瓶喝不了：「水分不足。」；空的分量水壶仍是原句「水壶是空的」。</summary>
    [Test]
    public void Drink_EmptyBottle_Short_EmptyCanteen_Original()
    {
        var s = New();
        var b = Make(s, Bottle, ItemInstance.Carried);
        var c = Make(s, Canteen, ItemInstance.Carried);
        Assert.That(E.CanStart(s, ActionRequest.UseInstance(b.InstanceId)), Is.EqualTo("水分不足。"));
        Assert.That(E.CanStart(s, ActionRequest.UseInstance(c.InstanceId)), Is.EqualTo("水壶是空的"));
    }

    /// <summary>Q1053：水卡装进水瓶、水瓶倒成水卡都不行（「这不是水壶」）；分量水壶照旧能装能倒。</summary>
    [Test]
    public void FillPour_Bottle_NotACanteen_CanteenStillWorks()
    {
        var s = New();
        var card = E.CreateItems(s, "clean_water", 3, ItemInstance.Carried).Single();
        var b = Make(s, Bottle, ItemInstance.Carried, "clean_water", 300);
        var c = Make(s, Canteen, ItemInstance.Carried, "clean_water", 300);
        Assert.That(E.MaxFillCanteen(s, card, b, out var f1), Is.EqualTo(0));
        Assert.That(f1, Is.EqualTo("这不是水壶"));
        Assert.That(E.MaxPourCanteen(s, b, ItemInstance.Carried, out var p1), Is.EqualTo(0));
        Assert.That(p1, Is.EqualTo("这不是水壶"));
        Assert.That(E.MaxFillCanteen(s, card, c, out var f2), Is.EqualTo(3));
        Assert.That(f2, Is.Null);
        Assert.That(E.MaxPourCanteen(s, c, ItemInstance.Carried, out var p2), Is.EqualTo(3));
        Assert.That(p2, Is.Null);
    }

    // ───────────── 拖放 ─────────────

    /// <summary>S05 D6：容器拖到散水源合法松手即开始；静默拒绝的不开始。</summary>
    [Test]
    public void Drop_DrawWater_StartsAction_QuietDoesNot()
    {
        var s = AtNode("stream");
        NoCarriedContainers(s);
        var b = Make(s, Bottle, ItemInstance.Carried);
        var ok = DropOn(s, b, "water");
        Assert.That((ok.Ok, ok.Verb, ok.StartsAction), Is.EqualTo((true, DropVerb.DrawWater, true)));
        b.LiquidMl = 500;
        b.LiquidId = "dirty_water";
        var full = DropOn(s, b, "water");
        Assert.That((full.Ok, full.Silent, full.StartsAction), Is.EqualTo((false, true, false)));
    }

    /// <summary>D6-07：容器拖到别处（未到达地点）的资源点静默；不是容器的东西沿原句「只能对当前地点已发现的资源点使用」。</summary>
    [Test]
    public void Drop_OffsiteResource_ContainerQuiet_OtherOriginal()
    {
        var s = New();
        Assert.That(s.CurrentLocation, Is.Not.EqualTo(E.Resource("water").LocationId));
        var b = Make(s, Bottle, ItemInstance.Carried);
        var d = DropOn(s, b, "water");
        Assert.That((d.Ok, d.Silent), Is.EqualTo((false, true)));
        var fiber = E.CreateItems(s, "fiber", 1, ItemInstance.Carried).Single();
        var n = DropOn(s, fiber, "water");
        Assert.That((n.Ok, n.Silent, n.Reason), Is.EqualTo((false, false, "只能对当前地点已发现的资源点使用")));
    }

    // ───────────── 同伴喂水来源 ─────────────

    /// <summary>
    /// B61a2a 改期望（Q1133 A：水瓶也用于合格同行同伴饮水，S12 B61a2）：原断言 B61a2 前水瓶不列为来源，现有水的瓶与有水的壶都列；记着净水但 0 毫升的壶不列。
    /// </summary>
    [Test]
    public void FeedRows_BottleIncluded_CanteenNeedsWater()
    {
        var s = New();
        s.Progress.Flags.UnionWith(new[] { "hub_registered", "church_route_record", "academy_safety_record" });
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, "npc_lin_zhao");
        foreach (var a in s.Actors.Values) a.Stats.Hydration = 50;
        var bottle = Make(s, Bottle, ItemInstance.Carried, "clean_water", 500);
        var dry = Make(s, Canteen, ItemInstance.Carried, "clean_water", 0);
        var jug = Make(s, Canteen, ItemInstance.Carried, "clean_water", 300);
        var ids = E.FeedClassRows(s, "npc_lin_zhao", "clean_water").Select(r => r.InstanceId).ToList();
        Assert.That(ids, Does.Contain(jug.InstanceId), "有水的壶列为来源");
        Assert.That(ids, Does.Contain(bottle.InstanceId), "有水的瓶列为来源（Q1133 A）");
        Assert.That(ids, Does.Not.Contain(dry.InstanceId));
    }

    // ───────────── 远行确认随身行 ─────────────

    /// <summary>远行确认随身行用水瓶三态名（S10 D6）；有耐久的物品带「（耐久{当前}/{上限}）」，其余不带。</summary>
    [Test]
    public void JourneyCarryLines_BottleName_Durability()
    {
        var s = New();
        foreach (var i in s.Items.Where(i => i.IsCarried).ToList()) i.Owner = "camp";   // 起点：清空随身
        Make(s, Bottle, ItemInstance.Carried, "clean_water", 500);
        var lighter = E.CreateItems(s, "lighter", 1, ItemInstance.Carried).Single();
        lighter.Durability = 40;
        lighter.MaxDurability = 60;   // 起点：打火器耐久上限配置为 40—80 随机，这里定为 60
        var lines = E.JourneyPreviewOf(s).CarryLines;
        Assert.That(lines, Is.EqualTo(new[] { "瓶装净水×1", "打火器×1（耐久40.00/60.00）" }));   // 耐久沿原 DurabilityText 两位小数写法
    }

    /// <summary>第二轮：远行准备净水＝随身净水卡份数＋随身瓶、壶每满 100 毫升 1 份（Q1055 A、B61a-04）：3 份卡＋一瓶 500 毫升＝8 份。</summary>
    [Test]
    public void JourneyCleanWater_CardsPlusBottle()
    {
        var s = New();
        foreach (var i in s.Items.Where(i => i.IsCarried).ToList()) i.Owner = "camp";   // 起点：清空随身
        E.CreateItems(s, "clean_water", 3, ItemInstance.Carried);
        Assert.That(E.JourneyPreviewOf(s).CleanWater, Is.EqualTo(3), "只有卡");
        Make(s, Bottle, ItemInstance.Carried, "clean_water", 500);
        Assert.That(E.JourneyPreviewOf(s).CleanWater, Is.EqualTo(8));
    }

    /// <summary>
    /// 第二轮：旧档在办的有限散水采集（没有容器记录）沿原兼容落水卡、不改发水瓶（开发假设 B61a1.3；S10 B61a 改发水瓶只针对原包装水）：
    /// 蓄水池预留 3 份 → 地面 3 份脏水卡，水瓶数不变。
    /// </summary>
    [Test]
    public void LegacyBulkUnitsGather_DropsCards_NoBottles()
    {
        var s = AtNode("w16_service");
        NoCarriedContainers(s);
        s.Resources["w16_service_cistern"].Available = 3;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Start(s, ActionRequest.DrawWater("w16_service_cistern", b.InstanceId));
        Assert.That(s.Main!.ReservedResourceUnits, Is.EqualTo(3));
        s.Main.DrawContainerId = null;   // 起点：旧档在办（无容器记录、未锁容器）
        s.Main.DrawUnits = 0;
        s.Main.LockedItemIds.Clear();
        var bottles = s.Items.Count(i => i.ItemId == Bottle);
        Run(s);
        Assert.That(Count(s, "dirty_water", "w16_service"), Is.EqualTo(3));
        Assert.That(s.Items.Count(i => i.ItemId == Bottle), Is.EqualTo(bottles), "不改发水瓶");
        Assert.That(b.LiquidMl, Is.EqualTo(0));
    }

    // ───────────── 包装水改发水瓶（B61a-03）结果句 ─────────────

    /// <summary>B61a-03：村里补给箱原净水 5 份（500 毫升）→ 一瓶 500 毫升；结果句「罐头+2，瓶装净水×1，已放在…地面」；地面没有净水卡。</summary>
    [Test]
    public void SupplyBox_GivesOneBottle_ExactText()
    {
        var s = New(7);
        E.DebugTeleport(s, "village");
        E.DebugSetProgress(s, "village", 100);
        Start(s, ActionRequest.Gather("supply_box"));
        Run(s);
        var got = s.Items.Where(i => i.ItemId == Bottle && i.Owner == "village").ToList();
        Assert.That(got.Count, Is.EqualTo(1));
        Assert.That((got[0].LiquidId, got[0].LiquidMl), Is.EqualTo(("clean_water", 500)));
        Assert.That(Count(s, "clean_water", "village"), Is.EqualTo(0));
        Assert.That(s.Log.Count(l => l.Text == "罐头+2，瓶装净水×1，已放在废弃村庄地面；搜集经验+12。"), Is.EqualTo(1));   // 罐头沿原「{物品}+{n}」；搜集 30 分钟＝12（B7b Q55）
    }

    /// <summary>B61a-03：检查哨值勤补给箱领取句写「瓶装净水×2」（原净水 10 份＝1000 毫升），并沿原写法「，已放在…地面」。</summary>
    [Test]
    public void CampaignClaim_ExactText()
    {
        var s = New();
        s.Progress.Flags.Add("checkpoint_obstruction_cleared");   // 起点：检查哨拦路战已胜
        E.DebugMapTeleport(s, "m02_checkpoint");
        E.DebugSetProgress(s, "m02_checkpoint", 100);
        ReadDialogues(s);
        s.Resources["m02_checkpoint_duty"].Discovered = true;
        Start(s, ActionRequest.Gather("m02_checkpoint_duty"));
        Run(s);
        Assert.That(s.Log.Count(l => l.Text == "已领取检查哨值勤补给箱（本局唯一）。罐头+2，瓶装净水×2，已放在检查哨地面。唯一领取不计采集/搜集经验。"), Is.EqualTo(1));
    }

    // ───────────── 鉴定所换物（Q1106 B） ─────────────

    private GameState AtOffice()
    {
        var s = New();
        E.DebugMapTeleport(s, "h05_appraisal");
        ReadDialogues(s);
        return s;
    }

    private ItemInstance Sample(GameState s) =>
        E.CreateItems(s, "active_substance_white_unidentified", 1, ItemInstance.Carried, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b61a1" }).Single();

    /// <summary>非水报价沿原写法「{物品}×{n}（普通，{公斤}公斤）」、无水上限；水报价写毫升。布料每份 100 克（配置）。</summary>
    [Test]
    public void Quote_NonWater_OriginalText_NoWaterLimit()
    {
        var s = AtOffice();
        E.AppraisalPreview(s);
        var q = s.City.Quotes.Single();
        q.Offers["white_for_cloth"] = 3;   // 起点：当日报价布料取上限 3 份
        q.Offers["white_for_water"] = 5;
        var offers = E.AppraisalPreview(s).Offers;
        var cloth = offers.Single(o => o.OfferId == "white_for_cloth");
        Assert.That((cloth.Text, cloth.WaterLimitMl), Is.EqualTo(("布料×3（普通，0.30公斤）", (int?)null)));
        var water = offers.Single(o => o.OfferId == "white_for_water");
        Assert.That((water.Text, water.WaterLimitMl), Is.EqualTo(("净水500毫升", (int?)500)));
    }

    /// <summary>
    /// 换物在办名：水写实际可装毫升「换物（5分钟）：交出1份→净水500毫升」，非水沿原「→布料×3」；
    /// 在办期间所选容器被锁（不是候选）；完成后样本交出、额度记 1/2、日志全句。
    /// </summary>
    [Test]
    public void Trade_LabelLockConsumeAndExactLog()
    {
        var s = AtOffice();
        NoCarriedContainers(s);
        var sample = Sample(s);
        E.AppraisalPreview(s);
        s.City.Quotes.Single().Offers["white_for_water"] = 10;   // 起点：报价 1000 毫升
        var jug = Make(s, Canteen, ItemInstance.Carried, "clean_water", 1500);
        Assert.That(E.WaterTargets(s, "clean_water", 1000).Select(r => r.InstanceId), Is.EqualTo(new[] { jug.InstanceId }));
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, jug.InstanceId).Ok, Is.True);
        Assert.That(s.Main!.Label, Is.EqualTo("换物（5分钟）：交出1份→净水500毫升"));
        Assert.That(E.WaterTargets(s, "clean_water", 1000), Is.Empty, "在办期间所选壶被锁");
        Run(s);
        ReadDialogues(s);
        Assert.That(E.FindItem(s, sample.InstanceId), Is.Null, "样本已交出");
        Assert.That(s.Log.Count(l => l.Text == "换物完成：交出未鉴定的活性物质（白色）1份，净水500毫升（普通，0.50公斤）装入分量水壶；按第1日报价，计入第1日额度（已用1/2包）。"), Is.EqualTo(1));

        var t = AtOffice();
        var sample2 = Sample(t);
        E.AppraisalPreview(t);
        t.City.Quotes.Single().Offers["white_for_cloth"] = 3;
        Assert.That(E.StartAppraisalTrade(t, sample2.InstanceId, "white_for_cloth").Ok, Is.True);
        Assert.That(t.Main!.Label, Is.EqualTo("换物（5分钟）：交出1份→布料×3"));
    }

    /// <summary>Q1106 B：指定的容器已不在随身或当前地面 →「容器已变，请重选。」，不开工。</summary>
    [Test]
    public void Trade_ContainerNotHere_Changed()
    {
        var s = AtOffice();
        NoCarriedContainers(s);
        var sample = Sample(s);
        E.AppraisalPreview(s);
        var camp = Make(s, Bottle, "camp");
        var r = E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, camp.InstanceId);
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "容器已变，请重选。")));
        Assert.That(s.Main, Is.Null);
        var here = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, here.InstanceId).Ok, Is.True);
    }

    /// <summary>Q1106 B 完成重验：换物中途容器离开或消失 → 安全取消（「容器已变，请重选」），样本留着、额度未用、容器没装水。</summary>
    [Test]
    public void Trade_ContainerMovedOrGone_Cancels()
    {
        foreach (var gone in new[] { false, true })
        {
            var s = AtOffice();
            NoCarriedContainers(s);
            var sample = Sample(s);
            E.AppraisalPreview(s);
            s.City.Quotes.Single().Offers["white_for_water"] = 5;
            var b = Make(s, Bottle, ItemInstance.Carried);
            Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, b.InstanceId).Ok, Is.True);
            if (gone) s.Items.Remove(b); else b.Owner = "camp";   // 起点：中途容器离开／消失
            Run(s);
            ReadDialogues(s);
            Assert.That(b.LiquidMl, Is.EqualTo(0), gone ? "消失" : "离开");
            Assert.That(E.FindItem(s, sample.InstanceId), Is.Not.Null, "样本未交出");
            Assert.That(s.City.QuotaUsed.Values.Sum(), Is.EqualTo(0));
            Assert.That(s.Log.Count(l => l.Text == "换物没有完成：容器已变，请重选（样本未交出、日额度未扣、没有产物，原物在原处）。"), Is.EqualTo(1));
        }
    }

    /// <summary>旧档在办换净水（没有容器记录）沿原兼容：净水卡落当前地面（份数＝报价）。</summary>
    [Test]
    public void Trade_LegacyWater_NoContainerRecord_DropsCards()
    {
        var s = AtOffice();
        NoCarriedContainers(s);
        var sample = Sample(s);
        E.AppraisalPreview(s);
        s.City.Quotes.Single().Offers["white_for_water"] = 5;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, b.InstanceId).Ok, Is.True);
        s.City.Pending!.WaterContainerId = null;   // 起点：旧档在办（无容器记录、未锁容器）
        s.Main!.LockedItemIds.Clear();
        Run(s);
        ReadDialogues(s);
        Assert.That(Count(s, "clean_water", "h05_appraisal"), Is.EqualTo(5));
        Assert.That(b.LiquidMl, Is.EqualTo(0));
    }

    // ───────────── 施济处救助净水（Q1106 B） ─────────────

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

    /// <summary>救助选项名：发水的把「净水5份」改写为原额度毫升，括注沿原配置；没有括注不补；括注在开头也照抄。</summary>
    [Test]
    public void ReliefChoiceLabel_Variants()
    {
        var w = new Dictionary<string, int> { ["clean_water"] = 5 };
        Assert.That(E.ReliefChoiceLabel(new CityServiceChoiceConfig { Label = "净水5份（水分低于40）", Outputs = w }), Is.EqualTo("净水500毫升（水分低于40）"));
        Assert.That(E.ReliefChoiceLabel(new CityServiceChoiceConfig { Label = "净水5份", Outputs = w }), Is.EqualTo("净水500毫升"));
        Assert.That(E.ReliefChoiceLabel(new CityServiceChoiceConfig { Label = "（水分低于40）", Outputs = w }), Is.EqualTo("净水500毫升（水分低于40）"));
        Assert.That(E.ReliefChoiceLabel(new CityServiceChoiceConfig { Label = "罐头1份", Outputs = new Dictionary<string, int> { ["canned_food"] = 1 } }), Is.EqualTo("罐头1份"), "不发水原样");
    }

    /// <summary>救助在办期间所选瓶被锁（不是候选）；放在地面的瓶照常装 500 毫升。</summary>
    [Test]
    public void Relief_LockedWhileRunning_GroundBoxFills()
    {
        var s = AtAlms();
        NoCarriedContainers(s);
        var g = Make(s, Bottle, s.Ground);
        Assert.That(E.StartCityService(s, "church_relief_ration", GameState.PlayerId, "relief_water", null, g.InstanceId).Ok, Is.True);
        Assert.That(E.WaterTargets(s, "clean_water", 500), Is.Empty, "在办期间被锁");
        Run(s);
        ReadDialogues(s);
        Assert.That((g.Owner, g.LiquidId, g.LiquidMl), Is.EqualTo((s.Ground, "clean_water", 500)));
        Assert.That(s.Log.Count(l => l.Text.Contains("装入空水瓶：500毫升。")), Is.EqualTo(1));
    }

    /// <summary>Q1106 B 完成重验：救助中途瓶离开或消失 → 未完成（「容器已变，请重选」），额度不扣、瓶没装水。</summary>
    [Test]
    public void Relief_BoxMovedOrGone_Fails()
    {
        foreach (var gone in new[] { false, true })
        {
            var s = AtAlms();
            NoCarriedContainers(s);
            var b = Make(s, Bottle, ItemInstance.Carried);
            Assert.That(E.StartCityService(s, "church_relief_ration", GameState.PlayerId, "relief_water", null, b.InstanceId).Ok, Is.True);
            if (gone) s.Items.Remove(b); else b.Owner = "camp";   // 起点：中途瓶离开／消失
            Run(s);
            ReadDialogues(s);
            Assert.That(b.LiquidMl, Is.EqualTo(0), gone ? "消失" : "离开");
            Assert.That(s.City.QuotaUsed.Values.Sum(), Is.EqualTo(0));
            Assert.That(s.Log.Count(l => l.Text == "领取救助配给未完成。容器已变，请重选。材料和额度均未扣除。"), Is.EqualTo(1));
        }
    }
}
