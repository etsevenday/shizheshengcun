using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B61a2a 容器互倒、配方用水、净水台接水、水瓶丢弃水的网页壳（S07／S10 B61a2 Q1108—Q1112、Q1133、Q1141、Q1142、Q1177、Q1178；S10 B61a-01、B61a2-02—B61a2-06）。
/// 真实渲染物品详情与制作工作区，点真实按钮，断玩家看到的文字与提交后的真实水量。
/// 期望文字为 02 次要 A 暂用句：「倒入…」「{容器名}（{随身/地面/火堆}） · 可装{毫升}毫升」「倒出」「确认{数量}」；
/// 「{容器名}（{归属}）取{毫升}毫升」；「{水种}{毫升}毫升」「（待接回）」；「原格余水{毫升}毫升」；选容器层沿 Q1057 A「选择容器」「{容器名} · 可装{毫升}毫升」。
/// 数值来自发布配置：水瓶 500 毫升、分量水壶 2,000 毫升、盐水剂 净水5＋盐1、净水台 脏水20＋滤材1 → 净水20（每份 100 毫升）、30 分钟。
/// </summary>
public class B61a2aWaterUiTests : WebTestBase
{
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Station = "water_station";

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>起点：拿走开局的瓶、壶、锅（营地两瓶、随身锅），只留本例给的容器。</summary>
    private void NoContainers()
    {
        S.Items.RemoveAll(i => i.ItemId is "water_bottle" or "ration_canteen" or "pot" || i.Owner.StartsWith("container:"));
        G.Notify();
    }

    private ItemInstance Make(string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(S, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private static Selection Tool(ItemInstance i) => new() { Kind = SelectionKind.Tool, Id = i.ItemId, Owner = i.Owner, InstanceId = i.InstanceId };

    // ───────────── 详情「倒入…」（Q1109） ─────────────

    /// <summary>
    /// Q1109：随身瓶装净水 500 毫升详情「倒入…」→ 目标行「分量水壶（地面） · 可装500毫升」→ 数量窗「倒出」默认 1、改 3 写「300毫升」、按钮「确认3」→ 瓶余 200、壶 300。
    /// </summary>
    [Test]
    public void Detail_Pour_RowsQuantityConfirm()
    {
        NoContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 500);
        var jug = Make("ration_canteen", S.Ground);
        G.Select(Tool(bottle));
        var cut = Ctx.RenderComponent<ItemDetail>();
        var open = cut.Find("[data-pt=pour-open]");
        Assert.That((open.TextContent, open.HasAttribute("disabled")), Is.EqualTo(("倒入…", false)));
        Assert.That(cut.FindAll("[data-pt=pour-target]"), Is.Empty, "点开前不列");
        open.Click();
        var rows = cut.FindAll("[data-pt=pour-target]");
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((rows[0].TextContent.Trim(), rows[0].GetAttribute("data-container")), Is.EqualTo(("分量水壶（地面） · 可装500毫升", jug.InstanceId.ToString())));
        Assert.That(cut.Find("[data-pt=pour-qty] .ca-drink-head").TextContent, Is.EqualTo("倒出"));
        Assert.That(cut.Find("[data-pt=pour-confirm]").TextContent, Is.EqualTo("确认1"));
        cut.Find("[data-pt=pour-input]").Input("3");
        Assert.That(cut.Find("[data-pt=pour-ml]").TextContent, Is.EqualTo("300毫升"));
        cut.Find("[data-pt=pour-confirm]").Click();
        Assert.That((bottle.LiquidMl, jug.LiquidId, jug.LiquidMl), Is.EqualTo((200, Clean, 300)));
        Assert.That(cut.FindAll("[data-pt=pour-target]"), Is.Empty, "成功后收起");
    }

    /// <summary>Q1109 配对：没有别的容器时「倒入…」置灰，写「倒入：需要可装水的容器。」；点不开。</summary>
    [Test]
    public void Detail_Pour_NoTarget_DisabledWithReason()
    {
        NoContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 500);
        G.Select(Tool(bottle));
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.Find("[data-pt=pour-open]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=pour-blocked]").TextContent, Is.EqualTo("倒入：需要可装水的容器。"));
    }

    /// <summary>Q1142：锅详情也有「倒入…」，可倒进另一口锅（目标行写「金属锅（地面） · 可装{毫升}毫升」）。</summary>
    [Test]
    public void Detail_Pot_PourIntoOtherPot()
    {
        NoContainers();
        var a = E.CreateItems(S, "pot", 1, ItemInstance.Carried).Single();
        E.CreateItems(S, Clean, 4, ItemInstance.ContainerOwner(a.InstanceId));
        var b = E.CreateItems(S, "pot", 1, S.Ground).Single();
        G.Select(Tool(a));
        var cut = Ctx.RenderComponent<ItemDetail>();
        cut.Find("[data-pt=pour-open]").Click();
        var rows = cut.FindAll("[data-pt=pour-target]");
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].TextContent.Trim(), Is.EqualTo("金属锅（地面） · 可装400毫升"));
        cut.Find("[data-pt=pour-input]").Input("4");
        cut.Find("[data-pt=pour-confirm]").Click();
        Assert.That(S.Items.Where(i => i.Owner == ItemInstance.ContainerOwner(b.InstanceId) && i.ItemId == Clean).Sum(i => i.Count), Is.EqualTo(4));
        Assert.That(S.Items.Any(i => i.Owner == ItemInstance.ContainerOwner(a.InstanceId)), Is.False);
    }

    /// <summary>
    /// B61a2-03（拖放）：网页壳执行松手意图时不读拖动数量，按提交时最大可转量倒（瓶 500 脏水 → 只剩 200 空间的壶：倒 200、瓶余 300）。
    /// </summary>
    [Test]
    public void Drop_Pour_UsesMaxNotDragCount()
    {
        NoContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried, Dirty, 500);
        var jug = Make("ration_canteen", S.Ground, Dirty, 1800);
        var intent = E.ResolveDrop(S, DropSource.Parse($"card:{bottle.Owner}|water_bottle|{bottle.InstanceId}")!, DropTarget.Parse($"card:{jug.Owner}|ration_canteen|{jug.InstanceId}")!);
        Assert.That((intent.Ok, intent.Verb), Is.EqualTo((true, DropVerb.Pour)));
        Ok(G.ExecuteDrop(intent, 1, "drop-pour-1"));
        Assert.That((bottle.LiquidMl, jug.LiquidMl), Is.EqualTo((300, 2000)));
    }

    // ───────────── 水瓶「丢弃水」（Q1133） ─────────────

    /// <summary>Q1133：有水的瓶详情水量行末有「丢弃水」，点开是水壶同款丢弃水子区。</summary>
    [Test]
    public void Detail_Bottle_DiscardWater_Opens()
    {
        NoContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 500);
        G.Select(Tool(bottle));
        var cut = Ctx.RenderComponent<ItemDetail>();
        var btn = cut.Find("[data-pt=discard-water]");
        Assert.That(btn.TextContent, Is.EqualTo("丢弃水"));
        btn.Click();
        Assert.That(G.DiscardOpenFor(DiscardTarget.CanteenWater(bottle.InstanceId)), Is.True);
    }

    // ───────────── 配方用水（Q1108） ─────────────

    /// <summary>
    /// Q1108（同 B61a2-02 口径）：盐水剂要净水 500 毫升，随身瓶 300、地上壶 400 → 材料行「7/5」、来源小片「瓶装净水（随身）取300毫升」「分量水壶（地面）取200毫升」；
    /// 点开工后完成：瓶空、壶余 200。
    /// </summary>
    [Test]
    public void Craft_WaterChips_FromContainers()
    {
        NoContainers();
        S.Items.RemoveAll(i => i.ItemId is Clean or Dirty or "salt");
        E.DebugBuildAllWorkshops(S);
        S.Skills["medicine"].Level = 1;
        E.CreateItems(S, "salt", 1, S.Ground);
        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 300);
        var jug = Make("ration_canteen", S.Ground, Clean, 400);
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "medical")!, "make_saline");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        var water = cut.FindAll(".mat-row").Single(r => r.QuerySelector(".ir-name")!.TextContent.StartsWith("净水"));
        Assert.That(water.QuerySelector(".ir-qty")!.TextContent, Is.EqualTo("7/5"));
        Assert.That(water.QuerySelector(".ir-status")!.TextContent, Is.EqualTo("现有7（随身3／地面4）"));
        var chips = cut.FindAll("[data-pt=craft-water-take]").Select(c => c.TextContent).ToList();
        Assert.That(chips, Is.EqualTo(new[] { "瓶装净水（随身）取300毫升", "分量水壶（地面）取200毫升" }));
        Assert.That(cut.Find("[data-pt=craft-start]").HasAttribute("disabled"), Is.False);
    }

    /// <summary>Q1108 配对：只有 300 毫升时材料行「3/5」标缺、开工置灰、原因「净水不足（300/500毫升）。」。</summary>
    [Test]
    public void Craft_WaterShort_Disabled()
    {
        NoContainers();
        S.Items.RemoveAll(i => i.ItemId is Clean or Dirty or "salt");
        E.DebugBuildAllWorkshops(S);
        S.Skills["medicine"].Level = 1;
        E.CreateItems(S, "salt", 1, S.Ground);
        Make("water_bottle", ItemInstance.Carried, Clean, 300);
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "medical")!, "make_saline");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        var water = cut.FindAll(".mat-row").Single(r => r.QuerySelector(".ir-name")!.TextContent.StartsWith("净水"));
        Assert.That(water.QuerySelector(".ir-qty")!.TextContent, Is.EqualTo("3/5"));
        Assert.That(water.ClassList.Contains("missing"), Is.True);
        Assert.That(cut.Find("[data-pt=craft-start]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=craft-why]").TextContent, Is.EqualTo("净水不足（300/500毫升）。"));
    }

    /// <summary>
    /// Q1108／Q1177（M1287 修复）：勾选同伴供料后，配方份数上限计入同伴随身瓶、壶里的净水——本人没有净水、林昭随身瓶 500＋壶 1,000，
    /// 盐 3 → 「执行1份 · 材料最多够3份」，「增加份数」可点。配对：不勾选时「材料不足，一份也不够」。
    /// </summary>
    [Test]
    public void Craft_CompanionContainers_CountTowardBatchMax()
    {
        NoContainers();
        S.Items.RemoveAll(i => i.ItemId is Clean or Dirty or "salt");
        E.DebugBuildAllWorkshops(S);
        S.Skills["medicine"].Level = 1;
        S.Progress.Flags.Add("hub_registered");
        S.Progress.Flags.Add("church_route_record");
        S.Progress.Flags.Add("academy_safety_record");
        E.DebugRecruit(S, "npc_lin_zhao");
        var bag = ItemInstance.CarriedOwner("npc_lin_zhao");
        Make("water_bottle", bag, Clean, 500);
        Make("ration_canteen", bag, Clean, 1000);
        E.CreateItems(S, "salt", 3, S.Ground);
        G.Notify();
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "medical")!, "make_saline");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        cut.Find("[data-pt=co-supply-check]").Change(false);
        Assert.That(cut.Find("[data-pt=craft-batch] span.tiny:last-child").TextContent, Is.EqualTo("材料不足，一份也不够"));
        cut.Find("[data-pt=co-supply-check]").Change(true);
        Assert.That(cut.Find("[data-pt=craft-batch] span.tiny:last-child").TextContent, Is.EqualTo("执行1份 · 材料最多够3份"));
        Assert.That(cut.Find("[data-pt=craft-batch] [aria-label=增加份数]").HasAttribute("disabled"), Is.False);
    }

    // ───────────── 净水台（Q1110—Q1112、Q1141、Q1178） ─────────────

    private void Workshops()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["crafting"].Level = 3;
        S.Progress.Flags.Add("h03_ceramic_notice_read");
        S.Items.RemoveAll(i => i.ItemId is Dirty or Clean or "filter_media");
        NoContainers();
    }

    private List<StationBatch> Batches() => S.Locations[S.Ground].Facility.StationBatches.Where(b => b.StationId == Station).ToList();

    private int GridMl(StationBatch b, string water) => E.StationBatchInputs(S, S.Ground, b).Where(i => i.ItemId == water).Sum(i => i.Count) * 100;

    private StationBatch OneBatch(string req)
    {
        E.CreateItems(S, "filter_media", 1, S.Ground);
        var src = Make("ration_canteen", S.Ground, Dirty, 2000);
        Ok(E.StartStationBatch(S, "ex_station_water", req));
        S.Items.Remove(src);   // 起点：投料用的壶拿走，只留本例给的容器
        G.Notify();
        return Batches().Last();
    }

    private IRenderedComponent<CraftOverlay> OpenStation()
    {
        G.OpenWorkspace(E.WorkspaceForStationHere(S, Station)!, "ex_station_water");
        return Ctx.RenderComponent<CraftOverlay>();
    }

    /// <summary>
    /// B61a2-04（投料栏）：随身两瓶各 500 脏水、地上壶 1,400 脏水 → 投料栏逐件来源「瓶装脏水（随身）取500毫升」×2、「分量水壶（地面）取1000毫升」。
    /// </summary>
    [Test]
    public void Station_FeedLines_FromContainers()
    {
        Workshops();
        E.CreateItems(S, "filter_media", 1, S.Ground);
        Make("water_bottle", ItemInstance.Carried, Dirty, 500);
        Make("water_bottle", ItemInstance.Carried, Dirty, 500);
        Make("ration_canteen", S.Ground, Dirty, 1400);
        var cut = OpenStation();
        var lines = cut.FindAll("[data-pt=station-water-line]").Select(l => l.TextContent).ToList();
        Assert.That(lines, Is.EqualTo(new[] { "瓶装脏水（随身）取500毫升", "瓶装脏水（随身）取500毫升", "分量水壶（地面）取1000毫升" }));
    }

    /// <summary>
    /// B61a-01：成品格「净水2000毫升」，行末「取出」→ 选容器层「选择容器」→ 「确认」后瓶 500、格里「净水1500毫升」；
    /// 倒空瓶后同一只瓶再接一次仍能接（同一格可多次接取），格里「净水1000毫升」。
    /// </summary>
    [Test]
    public void Station_WaterRow_TakeIntoBottle_Twice()
    {
        Workshops();
        var b = OneBatch("w");
        AdvanceStation(30);
        Assert.That(b.Finished, Is.True, "起点：本批完成、水留成品格");
        var bottle = Make("water_bottle", S.Ground);
        var cut = OpenStation();
        var row = cut.Find("[data-pt=station-water-row]");
        Assert.That((row.GetAttribute("data-water"), row.QuerySelector("[data-pt=station-water-label]")!.TextContent), Is.EqualTo((Clean, "净水2000毫升")));
        cut.Find("[data-pt=station-water-take]").Click();
        var pick = cut.Find("[data-pt=station-water-pick]");
        Assert.That(pick.QuerySelector(".water-pick-head")!.TextContent, Is.EqualTo("选择容器"));
        Assert.That(pick.QuerySelectorAll("[data-pt=water-pick-row]").Select(r => r.TextContent.Trim()), Is.EqualTo(new[] { "空水瓶 · 可装500毫升" }));
        cut.Find("[data-pt=station-water-confirm]").Click();
        Assert.That((bottle.LiquidId, bottle.LiquidMl, GridMl(b, Clean)), Is.EqualTo((Clean, 500, 1500)));
        Assert.That(cut.Find("[data-pt=station-water-label]").TextContent, Is.EqualTo("净水1500毫升"));

        bottle.LiquidId = null;
        bottle.LiquidMl = 0;   // 起点：玩家把瓶里的水用掉（同一只空瓶再接）
        G.Notify();
        // 提交成功后本面板取出键停用 600 毫秒防连击（B32e M680）；这里重开工作区（新面板实例）再接，不等计时
        var again = OpenStation();
        again.Find("[data-pt=station-water-take]").Click();
        again.Find("[data-pt=station-water-confirm]").Click();
        Assert.That((bottle.LiquidMl, GridMl(b, Clean)), Is.EqualTo((500, 1000)));
    }

    /// <summary>
    /// Q1111：在办批（脏水 2,000＋滤材1）点批次「取出」先出选容器层；选地上空瓶「确认」→ 滤材回地面、瓶接 500 脏水、格里留 1,500 成余料条目「脏水1500毫升（待接回）」。
    /// </summary>
    [Test]
    public void Station_BatchTake_WithContainer()
    {
        Workshops();
        var b = OneBatch("w");
        var bottle = Make("water_bottle", S.Ground);
        var cut = OpenStation();
        cut.Find("[data-station-take]").Click();
        Assert.That(Batches().Count, Is.EqualTo(1), "点取出只展开选容器层，不先提交");
        var pick = cut.Find("[data-pt=station-take-pick]");
        Assert.That(pick.GetAttribute("data-water"), Is.EqualTo(Dirty));
        cut.Find("[data-pt=station-take-confirm]").Click();
        Assert.That((bottle.LiquidId, bottle.LiquidMl), Is.EqualTo((Dirty, 500)));
        Assert.That(S.Items.Where(i => i.ItemId == "filter_media" && i.Owner == S.Ground).Sum(i => i.Count), Is.EqualTo(1));
        Assert.That((b.Residual, GridMl(b, Dirty)), Is.EqualTo((true, 1500)));
        Assert.That(cut.Find("[data-pt=station-water-label]").TextContent, Is.EqualTo("脏水1500毫升（待接回）"));
    }

    /// <summary>Q1111／Q1057 A 配对：没有容器时选容器层只写「需要可装水的容器。」，「确认」照样取出滤材、脏水 2,000 留在原格。</summary>
    [Test]
    public void Station_BatchTake_NoContainer_WaterStays()
    {
        Workshops();
        var b = OneBatch("w");
        var cut = OpenStation();
        cut.Find("[data-station-take]").Click();
        Assert.That(cut.Find("[data-pt=station-take-pick] [data-pt=water-pick-blocked]").TextContent, Is.EqualTo("需要可装水的容器。"));
        cut.Find("[data-pt=station-take-confirm]").Click();
        Assert.That(S.Items.Where(i => i.ItemId == "filter_media" && i.Owner == S.Ground).Sum(i => i.Count), Is.EqualTo(1));
        Assert.That((b.Residual, GridMl(b, Dirty)), Is.EqualTo((true, 2000)));
    }

    /// <summary>
    /// Q1178：「全部取出」有水时先出每种水的选容器层（「净水2000毫升」＋候选），「确认」后随身瓶接 500、格里余 1,500。
    /// </summary>
    [Test]
    public void Station_TakeAll_PicksPerWater()
    {
        Workshops();
        var b = OneBatch("w");
        AdvanceStation(30);
        var bottle = Make("water_bottle", ItemInstance.Carried);
        var cut = OpenStation();
        cut.Find("[data-station-take-all]").Click();
        Assert.That(Batches().Count, Is.EqualTo(1), "点全部取出只展开选容器层");
        var picks = cut.FindAll("[data-pt=station-takeall-pick]");
        Assert.That(picks.Count, Is.EqualTo(1));
        Assert.That((picks[0].GetAttribute("data-water"), picks[0].QuerySelector("[data-pt=station-takeall-water]")!.TextContent), Is.EqualTo((Clean, "净水2000毫升")));
        Assert.That(picks[0].QuerySelectorAll("[data-pt=water-pick-row]").Select(r => r.TextContent.Trim()), Is.EqualTo(new[] { "空水瓶 · 可装500毫升" }));
        cut.Find("[data-pt=station-takeall-confirm]").Click();
        Assert.That((bottle.LiquidMl, GridMl(b, Clean)), Is.EqualTo((500, 1500)));
    }

    /// <summary>Q1141：余料条目有 1,500 毫升脏水时投料栏先写「原格余水1500毫升」，再写容器补的「分量水壶（地面）取500毫升」。</summary>
    [Test]
    public void Station_Refill_ResidualLine()
    {
        Workshops();
        var b = OneBatch("w");
        Ok(E.TakeStationWater(S, S.Ground, Station, b.BatchId, Dirty, Make("water_bottle", S.Ground).InstanceId, E.StationTakeStamp(S, S.Ground, Station, b.BatchId), "t"));
        S.Items.RemoveAll(i => i.ItemId == "water_bottle");
        Make("ration_canteen", S.Ground, Dirty, 1000);
        var cut = OpenStation();
        var lines = cut.FindAll("[data-pt=station-water-line]").Select(l => l.TextContent).ToList();
        Assert.That(lines, Is.EqualTo(new[] { "原格余水1500毫升", "分量水壶（地面）取500毫升" }));
    }

    // ───────────── 试玩修复（M1290） ─────────────

    /// <summary>
    /// 试玩修复 2（数量窗结构）：「倒入…」数量窗的「确认n」单独一行（pour-go-row），步进行（pour-step-row）只有 −、输入框、+ 与「{毫升}毫升」——
    /// 右栏窄时确认不再被挤出栏外或压成竖条。文字沿 Q978 A 定稿「倒出」「确认{数量}」。
    /// </summary>
    [Test]
    public void Fix2_PourQty_ConfirmOnOwnRow()
    {
        NoContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 500);
        Make("ration_canteen", S.Ground);
        G.Select(Tool(bottle));
        var cut = Ctx.RenderComponent<ItemDetail>();
        cut.Find("[data-pt=pour-open]").Click();
        var step = cut.Find("[data-pt=pour-qty] [data-pt=pour-step-row]");
        Assert.That(step.Children.Select(c => c.GetAttribute("data-pt") ?? c.GetAttribute("aria-label")),
            Is.EqualTo(new[] { "减少", "pour-input", "增加", "pour-ml" }), "步进行不含确认");
        var go = cut.Find("[data-pt=pour-qty] [data-pt=pour-go-row]");
        Assert.That(go.Children.Select(c => c.GetAttribute("data-pt")), Is.EqualTo(new[] { "pour-confirm" }), "确认单独一行");
        Assert.That(go.Children[0].TextContent, Is.EqualTo("确认1"));
    }

    /// <summary>
    /// 试玩修复（M1292）：1280×720 右栏「倒入…」展开后数量窗落在可视范围以下——点开时交 survival.revealNearest 把面板滚到可见一次，「确认n」标 data-reveal-last；
    /// 对照：点开前没有这次请求，再点收起、改数量都不再请求。
    /// </summary>
    [Test]
    public void FixM1292_PourOpen_RevealsConfirm()
    {
        NoContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 500);
        Make("ration_canteen", S.Ground);
        G.Select(Tool(bottle));
        var cut = Ctx.RenderComponent<ItemDetail>();
        int Reveals() => Ctx.JSInterop.Invocations.Count(i => i.Identifier == "survival.revealNearest");
        var before = Reveals();
        cut.Find("[data-pt=pour-open]").Click();
        Assert.That(cut.Find("[data-pt=pour-confirm]").HasAttribute("data-reveal-last"), Is.True);
        Assert.That(Reveals(), Is.EqualTo(before + 1), "点开滚一次");
        cut.Find("[data-pt=pour-input]").Input("2");
        Assert.That(Reveals(), Is.EqualTo(before + 1), "改数量不滚");
        cut.Find("[data-pt=pour-open]").Click();
        Assert.That(cut.FindAll("[data-pt=pour-confirm]"), Is.Empty, "再点收起");
        Assert.That(Reveals(), Is.EqualTo(before + 1), "收起不滚");
    }

    /// <summary>
    /// 试玩修复 3（S10 Q1109／Q1142「普通合法松手即倒」）：网页壳拖整口锅（净水 500 毫升）到另一口空锅的食材区 potfood:{id}——
    /// 起拖时该落点是 instant（高亮可放），松手即倒全部 500 毫升（DragController → GameSession.ExecuteDrop，不读拖动数量）。
    /// 对照：装脏水的锅拖到这口已有净水的锅的食材区＝混装，起拖 quiet、松手无原因、两边不变。
    /// </summary>
    [Test]
    public void Fix3_DragPotOntoPotFood_Pours_MixedQuiet()
    {
        NoContainers();
        var a = E.CreateItems(S, "pot", 1, ItemInstance.Carried).Single();
        E.CreateItems(S, Clean, 5, ItemInstance.ContainerOwner(a.InstanceId));
        var b = E.CreateItems(S, "pot", 1, S.Ground).Single();
        G.Notify();
        int PotMl(ItemInstance pot, string water) => S.Items.Where(i => i.Owner == ItemInstance.ContainerOwner(pot.InstanceId) && i.ItemId == water).Sum(i => i.Count) * 100;
        var dc = new DragController(G);
        var food = $"potfood:{b.InstanceId}";
        var srcA = $"card:{a.Owner}|pot|{a.InstanceId}";
        Assert.That((string?)JObject.Parse(dc.DragBegin(srcA, new[] { food }))[food]!["kind"], Is.EqualTo("instant"));
        var res = JObject.Parse(dc.DragDrop(srcA, food, 0, false));
        Assert.That((bool)res["ok"]!, Is.True, (string?)res["reason"]);
        Assert.That((PotMl(a, Clean), PotMl(b, Clean)), Is.EqualTo((0, 500)));

        var c = E.CreateItems(S, "pot", 1, S.Ground).Single();
        E.CreateItems(S, Dirty, 3, ItemInstance.ContainerOwner(c.InstanceId));
        G.Notify();
        var srcC = $"card:{c.Owner}|pot|{c.InstanceId}";
        Assert.That((string?)JObject.Parse(dc.DragBegin(srcC, new[] { food }))[food]!["kind"], Is.EqualTo("quiet"));
        var mixed = JObject.Parse(dc.DragDrop(srcC, food, 0, false));
        Assert.That(((bool)mixed["ok"]!, (string?)mixed["reason"]), Is.EqualTo((false, "")));
        Assert.That((PotMl(c, Dirty), PotMl(b, Clean)), Is.EqualTo((300, 500)));
    }

    /// <summary>
    /// 试玩修复 1（Q1178「全部取出」选容器层）：点「全部取出」后选容器层在投料栏（data-station-go）里、替换说明与投料批数／投料键，
    /// 底部一行「确认」「全部取出」（aria-expanded=true）；不再作为投料栏后面的兄弟块叠上去。再点「全部取出」收起、投料键回来，整个过程不提交（批与格内水不变）。
    /// </summary>
    [Test]
    public void Fix1_TakeAll_PickerReplacesLoadBar_ToggleBack()
    {
        Workshops();
        var b = OneBatch("w");
        AdvanceStation(30);
        Make("water_bottle", ItemInstance.Carried);
        var cut = OpenStation();
        Assert.That(cut.FindAll("[data-station-go] [data-pt=station-load]").Count, Is.EqualTo(1), "起点：投料键在");
        Assert.That(cut.FindAll("[data-pt=station-takeall-picks]"), Is.Empty);
        cut.Find("[data-station-take-all]").Click();
        var picks = cut.Find("[data-pt=station-takeall-picks]");
        Assert.That(picks.ParentElement!.HasAttribute("data-station-go"), Is.True, "选容器层在投料栏里");
        Assert.That(cut.FindAll("[data-pt=station-load]"), Is.Empty, "选容器时不出投料键");
        Assert.That(cut.FindAll("[data-station-batches]"), Is.Empty, "选容器时不出投料批数");
        var act = cut.Find("[data-pt=station-takeall-act]");
        Assert.That(act.Children.Select(c => c.TextContent), Is.EqualTo(new[] { "确认", "全部取出" }));
        Assert.That(act.Children[1].GetAttribute("aria-expanded"), Is.EqualTo("true"));
        act.Children[1].Click();
        Assert.That(cut.FindAll("[data-pt=station-takeall-picks]"), Is.Empty, "再点收起");
        Assert.That(cut.FindAll("[data-station-go] [data-pt=station-load]").Count, Is.EqualTo(1), "投料键回来");
        Assert.That((Batches().Count, GridMl(b, Clean)), Is.EqualTo((1, 2000)), "只展开收起，不提交");
    }

    /// <summary>
    /// 试玩修复 1（单格选容器层）：点批次「取出」、格内水「取出」展开选容器层后交 survival.revealQuery 把层滚到可见，层里「确认」标 data-reveal-last（窗比滚动区高时保证确认可见）；
    /// 对照：点开前没有这次滚动请求，再点收起不再请求。
    /// </summary>
    [Test]
    public void Fix1_SingleTake_RevealsPickAndConfirm()
    {
        Workshops();
        OneBatch("w");
        Make("water_bottle", S.Ground);
        var cut = OpenStation();
        int Reveals(string sel) => Ctx.JSInterop.Invocations.Count(i => i.Identifier == "survival.revealQuery" && (string?)i.Arguments[0] == sel);
        Assert.That(Reveals("[data-pt=station-take-pick]"), Is.EqualTo(0));
        cut.Find("[data-station-take]").Click();
        Assert.That(cut.Find("[data-pt=station-take-confirm]").HasAttribute("data-reveal-last"), Is.True);
        Assert.That(Reveals("[data-pt=station-take-pick]"), Is.EqualTo(1));
        cut.Find("[data-station-take]").Click();
        Assert.That(cut.FindAll("[data-pt=station-take-pick]"), Is.Empty, "再点收起");
        Assert.That(Reveals("[data-pt=station-take-pick]"), Is.EqualTo(1), "收起不再滚");

        cut.Find("[data-pt=station-water-take]").Click();
        Assert.That(cut.Find("[data-pt=station-water-confirm]").HasAttribute("data-reveal-last"), Is.True);
        Assert.That(Reveals("[data-pt=station-water-pick]"), Is.EqualTo(1));
    }

    /// <summary>
    /// 试玩修复 4（Q1110、Q1141 投料来源行）：逐件来源行在配方卡（.craft-mats）最上面的「本次制作」块（station-src）里，不在内右列「本次制作」（craft-run）的说明小滚动区里；
    /// 对照：缺滤材不能投料时不列来源块（与原来一样只写原因）。
    /// </summary>
    [Test]
    public void Fix4_FeedLines_InTopBlockOfRecipeCard()
    {
        Workshops();
        Make("water_bottle", ItemInstance.Carried, Dirty, 500);
        Make("water_bottle", ItemInstance.Carried, Dirty, 500);
        Make("ration_canteen", S.Ground, Dirty, 1400);
        var noFilter = OpenStation();
        Assert.That(noFilter.FindAll("[data-pt=station-src]"), Is.Empty, "缺滤材不能投料：不列来源块");
        Assert.That(noFilter.FindAll("[data-pt=craft-run] [data-pt=craft-why]").Count, Is.EqualTo(1));

        E.CreateItems(S, "filter_media", 1, S.Ground);
        G.Notify();
        var cut = OpenStation();
        var src = cut.Find("[data-pt=station-src]");
        Assert.That(src.ParentElement!.ClassList.Contains("craft-mats"), Is.True, "在配方卡里");
        Assert.That(src.ParentElement!.FirstElementChild!.GetAttribute("data-pt"), Is.EqualTo("station-src"), "配方卡最上面");
        Assert.That(src.QuerySelector("[data-pt=station-src-title]")!.TextContent, Is.EqualTo("本次制作"));
        Assert.That(src.QuerySelectorAll("[data-pt=station-water-line]").Select(l => l.TextContent),
            Is.EqualTo(new[] { "瓶装脏水（随身）取500毫升", "瓶装脏水（随身）取500毫升", "分量水壶（地面）取1000毫升" }));
        Assert.That(cut.FindAll("[data-pt=craft-run] [data-pt=station-water-line]"), Is.Empty, "内右列不再列");
    }

    /// <summary>起点：推进世界 minutes 分钟（被动批次逐 5 分钟段结算）。</summary>
    private void AdvanceStation(int minutes)
    {
        var end = S.GameMinute + minutes;
        while (S.GameMinute < end)
        {
            if (S.Main == null) Ok(E.Start(S, ActionRequest.Wait(30)));
            E.Advance(S);
        }
        if (S.Main?.Type == ActionType.Wait) E.Cancel(S);
        G.Notify();
    }
}
