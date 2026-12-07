using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// 批次 BM14「次要问题合并」网页壳行为（02 Q1096、Q1099；2026-11-24 用户定：次要问题设计按 A、文案先用 A 句）：
/// Q1096 A——已晾好位成品卡上方小标题「成品」（原「原料」）；设施物品卡按住 Shift 拖出的数量框标题「取出 · {物名}」，与点卡本体数量窗一致（原「从设施取出 · {物名}」）。
/// Q1099 A——陶窑／固定净水台点「投料」成功后，把这次新投的批次行滚到可见（调 survival.revealQuery 选中该批 data-station-batch；布局不变）。
/// 真正渲染晾制架面板（DryingOverlay）、Shift 数量框（DropQuantity）与陶窑／净水台工作区（CraftOverlay），并直接调拖放控制器（DragController）；
/// 起点用内核入口或 Debug 造，之后只经组件或控制器操作。滚动本身 bUnit 看不到，只断交给浏览器脚本的调用与参数。
/// </summary>
public class BM14UiTests : WebTestBase
{
    private const string Reveal = "survival.revealQuery";   // wwwroot/js/app.js：选择器元素最近边对齐滚到可见

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private List<DryingSlot> DrySlots => S.Locations[S.Ground].Facility.DryingSlots;

    private List<string?> Reveals() =>
        Ctx.JSInterop.Invocations.Where(i => i.Identifier == Reveal).Select(i => (string?)i.Arguments[0]).ToList();

    /// <summary>营地建好晾制架，位 1 投果干（野果×2），烹饪 5 级。</summary>
    private void BerriesDrying()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        S.Items.RemoveAll(i => i.ItemId is "berry" or "dried_berries");
        E.CreateItems(S, "berry", 2, ItemInstance.Carried);
        Ok(E.StartDrying(S, "dry_berries"));
    }

    // ───────────── Q1096 A：已晾好位小标题、Shift 拖出数量框标题 ─────────────

    /// <summary>
    /// Q1096 A：已晾好位展开后成品卡上方小标题「成品」（02 Q1096 A 句）。起点：果干晾好（配置 dry_berries 120 分钟），推进世界时间到完成。
    /// </summary>
    [Test]
    public void Q1096_DoneSlot_HeadIsProduct()
    {
        BerriesDrying();
        var end = S.GameMinute + 120;
        while (S.GameMinute < end)
        {
            if (S.Main == null) Ok(E.Start(S, ActionRequest.Wait(30)));
            E.Advance(S);
        }
        if (S.Main?.Type == ActionType.Wait) E.Cancel(S);
        Assert.That(DrySlots.Single().Status, Is.EqualTo(DryingSlot.Done), "起点：已晾好");

        var cut = Ctx.RenderComponent<DryingOverlay>();
        cut.Find("[data-pt=dry-toggle][data-slot='0']").Click();

        Assert.That(cut.Find("[data-dry-items-head='0']").TextContent, Is.EqualTo("成品"), "02 Q1096 A");
        Assert.That(cut.FindAll("[data-dry-items='0'] .ir-name").Select(x => x.TextContent).First(), Is.EqualTo("果干"), "下面是成品果干卡");
    }

    /// <summary>配对（Q1096 只改已晾好位）：晾制中的位小标题仍是「原料」。</summary>
    [Test]
    public void Q1096_DryingSlot_HeadStaysMaterial()
    {
        BerriesDrying();
        Assert.That(DrySlots.Single().Status, Is.EqualTo(DryingSlot.Drying), "起点：晾制中");
        var cut = Ctx.RenderComponent<DryingOverlay>();
        cut.Find("[data-pt=dry-toggle][data-slot='0']").Click();

        Assert.That(cut.Find("[data-dry-items-head='0']").TextContent, Is.EqualTo("原料"));
    }

    /// <summary>
    /// Q1096 A：晾制位里的野果卡（同一实例 2 份）按住 Shift 拖到当前地面松手——数量框标题「取出 · 野果」（02 Q1096 A，与点卡数量窗 S11 §Q925 B「取出」一致），
    /// 不再是「从设施取出 · 野果」；确认 2 后两份到地面、这一位空出。
    /// </summary>
    [Test]
    public void Q1096_ShiftDragOut_QuantityBoxTitle()
    {
        BerriesDrying();
        var berry = S.Items.Single(i => i.ItemId == "berry");
        Assert.That((berry.Owner, berry.Count), Is.EqualTo((ItemInstance.DryingOwner(S.Ground, 0), 2)), "起点：位 1 里一张野果×2");
        var dc = new DragController(G);
        var key = $"card:{berry.Owner}|berry|{berry.InstanceId}";
        var box = Ctx.RenderComponent<DropQuantity>();
        dc.DragBegin(key, new[] { $"zone:{S.Ground}" });
        dc.DragDrop(key, $"zone:{S.Ground}", 0, true);
        box.Render();

        Assert.That(G.PendingDrop?.Verb, Is.EqualTo(DropVerb.TakeOut), "起点：设施物品卡拖出的数量框");
        Assert.That(box.Find("h3.dq-head").TextContent, Is.EqualTo("取出 · 野果"), "02 Q1096 A");

        box.Find("input[aria-label=数量]").Input("2");
        box.Find("button.primary").Click();
        Assert.That(S.Items.Where(i => i.ItemId == "berry" && i.Owner == S.Ground).Sum(i => i.Count), Is.EqualTo(2));
        Assert.That(DrySlots, Is.Empty);
    }

    // ───────────── Q1099 A：投料后滚到新批次行 ─────────────

    /// <summary>营地建好陶窑与净水台，制造 3 级，陶工告示已读；清掉相关原料与产物。</summary>
    private void Workshops()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["crafting"].Level = 3;
        S.Progress.Flags.Add("h03_ceramic_notice_read");
        S.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or "ceramic_shell" or "dirty_water" or "filter_media");
    }

    private List<StationBatch> Batches(string stationId) => S.Locations[S.Ground].Facility.StationBatches.Where(b => b.StationId == stationId).ToList();

    /// <summary>
    /// Q1099 A：陶窑工作区已有一批在加工，再点「投料（1批）」——成功后渲染新增第二行，并把这一行（新批号的 data-station-batch）交给 revealQuery 滚到可见，只调一次。
    /// </summary>
    [Test]
    public void Q1099_Kiln_Load_RevealsNewBatchRow()
    {
        Workshops();
        E.CreateItems(S, "clay", 4, S.Ground);   // ex_ceramic_shell：黏土2＋木炭1／批（config.v0.6）
        E.DebugStationFuel(S, "kiln", "charcoal", 2);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        Ok(E.StartStationBatch(S, "ex_ceramic_shell", "k0"));
        var old = Batches("kiln").Single().BatchId;
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "kiln")!, "ex_ceramic_shell");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        Assert.That(Reveals(), Is.Empty, "起点：打开工作区不滚");

        cut.Find("[data-pt=station-load]").Click();

        var list = Batches("kiln");
        Assert.That(list, Has.Count.EqualTo(2), "投进第二批");
        var fresh = list.Single(b => b.BatchId != old).BatchId;
        Assert.That(cut.FindAll($"[data-station-batch='{fresh}']"), Has.Count.EqualTo(1), "新批行已渲染");
        Assert.That(Reveals(), Is.EqualTo(new[] { $"[data-station-batch='{fresh}']" }), "Q1099 A：滚到新投的那一批");
    }

    /// <summary>
    /// Q1099 A：复用余料条目的新批在列表原位（第 1 行，不是最后一行）——滚的是这条新批（按新批号找），不是列表末尾那批。
    /// </summary>
    [Test]
    public void Q1099_Kiln_RefillResidual_RevealsReplacedRowNotLast()
    {
        Workshops();
        E.CreateItems(S, "clay", 4, S.Ground);
        E.DebugStationFuel(S, "kiln", "charcoal", 2);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        Ok(E.StartStationBatch(S, "ex_ceramic_shell", "k0", 2));
        var first = Batches("kiln")[0];
        var second = Batches("kiln")[1].BatchId;
        var clay = E.StationBatchInputs(S, S.Ground, first).Single();
        Ok(E.DoInstant(S, InstantRequest.FacilityTake(clay.InstanceId, 1, S.Ground, E.FacilityItemStamp(S, clay))));
        E.DebugStationFuel(S, "kiln", "charcoal", 1);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        Assert.That(Batches("kiln").Select(b => b.Residual), Is.EqualTo(new[] { true, false }), "起点：第 1 条余料、第 2 批加工中");
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "kiln")!, "ex_ceramic_shell");
        var cut = Ctx.RenderComponent<CraftOverlay>();

        cut.Find("[data-pt=station-load]").Click();

        var list = Batches("kiln");
        Assert.That(list, Has.Count.EqualTo(2), "复用余料位，不另占一条（S11 §Q924 B）");
        Assert.That(list[1].BatchId, Is.EqualTo(second), "第 2 批不动");
        var fresh = list[0].BatchId;
        Assert.That(list[0].Residual, Is.False);
        Assert.That(Reveals(), Is.EqualTo(new[] { $"[data-station-batch='{fresh}']" }), "滚到原位的新批，不是末尾");
    }

    /// <summary>Q1099 A：固定净水台同样——空台投 1 批后滚到这一批的行。</summary>
    [Test]
    public void Q1099_WaterStation_Load_RevealsNewBatchRow()
    {
        Workshops();
        // ex_station_water：脏水×20＋滤材×1（config.v0.6）；B61a2b：2,000 毫升脏水改装在地面水壶里（S10 B61a Q1053、Q1110 只从容器取水）
        var jug = E.CreateItems(S, "ration_canteen", 1, S.Ground).Single();
        jug.LiquidId = "dirty_water";
        jug.LiquidMl = 2000;
        E.CreateItems(S, "filter_media", 1, S.Ground);
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "water_station")!, "ex_station_water");
        var cut = Ctx.RenderComponent<CraftOverlay>();

        cut.Find("[data-pt=station-load]").Click();

        var list = Batches("water_station");
        Assert.That(list, Has.Count.EqualTo(1));
        Assert.That(Reveals(), Is.EqualTo(new[] { $"[data-station-batch='{list[0].BatchId}']" }));
    }

    /// <summary>配对（Q1099 只管投料成功）：同一工作区点某批「取出」成功不滚；投料成功时才滚（上面三条）。</summary>
    [Test]
    public void Q1099_TakeBatch_DoesNotReveal()
    {
        Workshops();
        E.CreateItems(S, "clay", 4, S.Ground);
        E.DebugStationFuel(S, "kiln", "charcoal", 2);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        Ok(E.StartStationBatch(S, "ex_ceramic_shell", "k0", 2));
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "kiln")!, "ex_ceramic_shell");
        var cut = Ctx.RenderComponent<CraftOverlay>();

        cut.FindAll("[data-station-take]")[0].Click();

        Assert.That(Batches("kiln"), Has.Count.EqualTo(1), "起点：第一批已取出");
        Assert.That(Reveals(), Is.Empty);
    }
}
