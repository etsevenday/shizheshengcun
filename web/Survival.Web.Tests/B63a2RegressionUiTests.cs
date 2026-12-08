using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B63a2 回归验收（S06 2026-11-19 D18–D24「D18、D20 继续通过分类筛选找物」「D21、D23、D24 保留现有存取和配批」；S14 D18–D24 验收表 D18-01、D20-01、D21-01、D23-01、D24-01）：
/// 这几条在本批保持现状，只验加了共享筛选与每行排序后原行为不变。起点用内核 CreateItems／Debug* 造，之后点真实按钮或走会话的拖放提交。
/// </summary>
public class B63a2RegressionUiTests : WebTestBase
{
    private void Clean()
    {
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        S.Layout.Clear();
        G.Notify();
    }

    private IRenderedComponent<ItemShelf> Ground() =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, S.Ground).Add(x => x.Title, "当前地面"));

    private IRenderedComponent<ItemShelf> Carried() =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried).Add(x => x.Title, "随身物品"));

    private static List<string> Names(IRenderedComponent<ItemShelf> cut) =>
        cut.FindAll(".row-scroll .k2-name").Select(e => e.TextContent.Trim()).ToList();

    private static void Cat(IRenderedComponent<ItemShelf> ground, string category)
    {
        if (ground.FindAll("[data-pt=shelf-filter-pop]").Count == 0) ground.Find("[data-pt=shelf-filter]").Click();
        ground.Find($"[data-pt='shelf-cat-{category}'] input").Change(true);
    }

    private static void Sort(IRenderedComponent<ItemShelf> row, ShelfSort sort)
    {
        row.Find("[data-pt=shelf-sort]").Click();
        row.Find($"[data-pt=shelf-sort-{sort}]").Click();
    }

    private ItemInstance Fresh(string itemId, int count, string owner, int remaining, int full)
    {
        var i = E.CreateItems(S, itemId, count, owner).Single();
        i.ExpiresAt = S.GameMinute + remaining;
        i.ShelfFullMinutes = full;
        return i;
    }

    /// <summary>D18-01：共享「筛选」同时筛地面与随身，没有额外物名搜索框；随身仍按五张真实根卡（行首说明 n/5张卡 按全部实物）。</summary>
    [Test]
    public void D18_01_SharedFilter_NoSearch_FiveRootCards()
    {
        Clean();
        E.CreateItems(S, "berry", 1, S.Ground);
        E.CreateItems(S, "berry", 1, ItemInstance.Carried);
        E.CreateItems(S, "wood", 1, ItemInstance.Carried);
        G.Notify();
        var g = Ground();
        var c = Carried();
        Cat(g, "材料");
        c.Render();
        Assert.That(g.FindAll("input:not([type=checkbox])").Count + c.FindAll("input").Count, Is.EqualTo(0), "无物名搜索输入");
        Assert.That(g.FindAll("[data-pt=shelf-filter-pop] input[type=checkbox]"), Has.Count.EqualTo(8));
        Assert.That(Names(c), Is.EqualTo(new[] { "木材" }));
        Assert.That(c.Find(".row-tag").GetAttribute("aria-label"), Does.Contain("2/5张卡"));
        Assert.That(g.FindAll("[data-pt=shelf-nomatch]"), Has.Count.EqualTo(1), "同一组类别同时筛地面");
    }

    /// <summary>
    /// D20-01：地面筛到「食物」时清理实际获得石块（强制抽中 1 份石块）：筛选不跳变、结算不多出定位入口，地面行仍只画食物；石块真实在地面；
    /// 玩家「重置筛选」后看到石块卡。
    /// </summary>
    [Test]
    public void D20_01_ClearGetsStone_FilterStays()
    {
        E.DebugMapTeleport(S, "w11_orchard");
        E.DebugExploreHere100(S);
        S.Items.RemoveAll(i => i.Owner == S.Ground);
        E.CreateItems(S, "berry", 1, S.Ground);
        G.Notify();
        var g = Ground();
        Cat(g, "食物");
        Assert.That(E.Start(S, ActionRequest.Clear()).Ok, Is.True, "起点：开始清理");
        S.Main!.LootItemId = "stone";
        S.Main.LootCount = 1;
        for (var k = 0; k < 40 && S.Main != null; k++) E.Advance(S);
        Assert.That(S.Main, Is.Null, "清理结束");
        G.Notify();
        g.Render();
        Assert.That(S.Items.Where(i => i.Owner == S.Ground && i.ItemId == "stone").Sum(i => i.Count), Is.EqualTo(1), "石块真实落在地面");
        Assert.That(S.Log.Any(l => l.Text.StartsWith("清理翻找完成")), Is.True, "保留原结算反馈（清理完成日志）");
        Assert.That(G.ShelfFilter, Is.EqualTo(new[] { "食物" }), "筛选不跳变");
        Assert.That(Names(g), Is.EqualTo(new[] { "野果" }));
        Assert.That(g.Markup, Does.Not.Contain("定位"), "不多出定位入口");
        g.Find("[data-pt=shelf-filter-reset]").Click();
        Assert.That(Names(g), Does.Contain("石块"));
    }

    /// <summary>
    /// D21-01：普通柜关着时没有新增内容预览或缩略图——屋内安全屋卡只写柜子重量，不列柜内物名（筛选中也一样）；按原入口「柜子」打开后看到实际存物，
    /// 共享筛选不作用于柜子面板（柜内木材在「食物」筛选下照样列出）。
    /// </summary>
    [Test]
    public void D21_01_ClosedCabinet_NoPreview_OpenShowsAll()
    {
        S.Progress.Flags.Add("hub_registered");
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"));
        Assert.That(E.EnterSafehouse(S).Ok, Is.True);
        S.Items.RemoveAll(i => i.IsCarried || i.Owner == S.Ground);
        var cab = E.CabinetOwnerOf(S, S.CurrentLocation)!;
        E.CreateItems(S, "berry", 2, cab);
        E.CreateItems(S, "wood", 3, cab);
        G.Notify();
        Cat(Ground(), "食物");
        var card = Ctx.RenderComponent<SafehouseCard>();
        Assert.That(card.Markup, Does.Not.Contain("野果").And.Not.Contain("木材"), "关着不预览柜内");
        Assert.That(card.FindAll("[data-pt^=card-]"), Is.Empty, "无缩略卡");
        card.FindAll("button").Single(b => b.TextContent.Trim() == "柜子").Click();
        Assert.That(G.Panel, Is.EqualTo("safehouse"));
        var panel = Ctx.RenderComponent<SafehouseOverlay>();
        var rows = panel.FindAll("[data-pt=cab-col-cabinet] [data-pt=cab-group]").Select(r => r.GetAttribute("data-item")).ToList();
        Assert.That(rows, Is.EquivalentTo(new[] { "berry", "wood" }));
    }

    /// <summary>
    /// D23-01：木材和石块分别经原同组路径（柜子面板随身组行「放进柜子」）存入普通柜；地面、随身的筛选与排序开着也照原事务，一次处理原同组数量。
    /// </summary>
    [Test]
    public void D23_01_StoreWoodAndStone_GroupPath_WithShelfViewOn()
    {
        S.Progress.Flags.Add("hub_registered");
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"));
        Assert.That(E.EnterSafehouse(S).Ok, Is.True);
        S.Items.RemoveAll(i => i.IsCarried || i.Owner == S.Ground);
        var cab = E.CabinetOwnerOf(S, S.CurrentLocation)!;
        E.CreateItems(S, "wood", 3, ItemInstance.Carried);
        E.CreateItems(S, "stone", 2, ItemInstance.Carried);
        G.Notify();
        Cat(Ground(), "食物");
        Sort(Carried(), ShelfSort.Name);
        G.OpenPanel("safehouse");
        var panel = Ctx.RenderComponent<SafehouseOverlay>();
        foreach (var (id, n) in new[] { ("wood", 3), ("stone", 2) })
        {
            var row = panel.Find($"[data-pt=cab-col-carried] [data-pt=cab-group][data-item={id}]");
            row.QuerySelector("[data-pt=cab-qty]")!.Input(n.ToString());
            panel.Find($"[data-pt=cab-col-carried] [data-pt=cab-group][data-item={id}] [data-pt=cab-store]").Click();
        }
        Assert.That((S.Items.Where(i => i.Owner == cab && i.ItemId == "wood").Sum(i => i.Count), S.Items.Where(i => i.Owner == cab && i.ItemId == "stone").Sum(i => i.Count)), Is.EqualTo((3, 2)));
        Assert.That(S.Items.Count(i => i.IsCarried), Is.EqualTo(0));
    }

    /// <summary>
    /// D24-01：同组早到期 1 份、晚到期 4 份，地面按新鲜度、随身按名称排着时转移 3 份到随身：实际分配早 1 晚 2（S06 Q606 早到期优先），卡面排序不参与该计算。
    /// </summary>
    [Test]
    public void D24_01_EarlyFirst_WhileSorted()
    {
        Clean();
        var early = Fresh("berry", 1, S.Ground, 120, 1440);
        var late = Fresh("berry", 4, S.Ground, 1440, 1440);
        var earlyAt = early.ExpiresAt;
        var lateAt = late.ExpiresAt;
        G.Notify();
        Sort(Ground(), ShelfSort.Fresh);
        Sort(Carried(), ShelfSort.Name);
        var intent = E.ResolveDrop(S, DropSource.Parse($"card:{S.Ground}|berry")!, DropTarget.Parse("zone:carried")!);
        Assert.That((intent.Ok, intent.Quantifiable), Is.EqualTo((true, true)), "起点：可选数量的拾取");
        Assert.That(G.ExecuteDrop(intent, 3, Guid.NewGuid().ToString("N")).Ok, Is.True);
        var got = S.Items.Where(i => i.IsCarried && i.ItemId == "berry").ToList();
        Assert.That(got.Where(i => i.ExpiresAt == earlyAt).Sum(i => i.Count), Is.EqualTo(1), "早 1");
        Assert.That(got.Where(i => i.ExpiresAt == lateAt).Sum(i => i.Count), Is.EqualTo(2), "晚 2");
        Assert.That(S.Items.Where(i => i.Owner == S.Ground && i.ItemId == "berry").Select(i => (i.ExpiresAt, i.Count)), Is.EqualTo(new[] { (lateAt, 2) }));
    }
}
