using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B63a1 已建成设施从面板标题设书签（网页壳）：02 Q1231 A；S14 文首「2026-12-08 B63a1、B63b 卡片快捷取用与设施书签」节「已建成设施从面板标题设书签」与验收 Q1231
/// （点已建成床垫在其面板标题旁设为 3 号，关面板后按 3 或点底栏 3，滚到并高亮床垫卡，时钟不变、面板不打开；同名两座工坊只定位原实例、工地没有入口、火堆仍能从右栏设签）。
/// 沿 D9：1—9 选择、覆盖、移除、读屏「书签{n}，{对象名}」、空位／无法定位原句、Q1066 A 面板开着时数字键不定位、Q1225 A 数字层开着时数字选号且 Esc 先收层。
/// 起点用设施标记（ShelterBuilt／BedBuilt／Workshops）与 DebugBuildSafehouse 造；之后点真实设施卡、面板标题旁按钮与号键，或走 GameScreen.OnKey。
/// </summary>
public class B63a1FacilityBookmarkUiTests : WebTestBase
{
    private FacilityState Camp => S.Locations["camp"].Facility;

    private void Built(params string[] workshops)
    {
        Camp.ShelterBuilt = true;
        Camp.BedBuilt = true;
        foreach (var w in workshops) Camp.Workshops.Add(w);
        E.UpdateFlags(S);
        G.Notify();
    }

    private IRenderedComponent<FacilityCard> Card(string kind, string? station = null) =>
        Ctx.RenderComponent<FacilityCard>(ps => ps.Add(p => p.View, E.FacilityCardsHere(S).Single(c => c.Kind == kind && (station == null || c.StationId == station))));

    private static void Key(IRenderedComponent<GameScreen> cut, string key) => cut.InvokeAsync(() => cut.Instance.OnKey(key));

    private bool Revealed(string selector) =>
        Ctx.JSInterop.Invocations.Any(i => i.Identifier == "survival.revealBookmark" && i.Arguments.Count == 1 && (string?)i.Arguments[0] == selector);

    /// <summary>
    /// Q1231 验收：点已建成床垫（打开「床垫」检查层），在面板标题旁「设为书签」设为 3 号；关面板后按 3——滚到并高亮床垫卡、给焦点，时钟不变、面板不打开、不选中物品不弹操作窗。
    /// 底栏 3 号键帽读屏「书签3，床垫」，点它同样定位。
    /// </summary>
    [Test]
    public void Q1231_Bed_SetFromPanelTitle_Key3_LocatesCard_NoPanel()
    {
        Built();
        Card("bed").Find(".ocard").Click();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel), "起点核对：点卡照常开床垫检查层");
        var panel = Ctx.RenderComponent<RestOverlay>(ps => ps.Add(p => p.Bed, true));
        var head = panel.Find(".sub-head");
        Assert.That(head.QuerySelector("[data-pt=bookmark-set]")!.TextContent.Trim(), Is.EqualTo("设为书签"), "入口在面板标题栏（S14 D9 原句）");
        head.QuerySelector("[data-pt=bookmark-set]")!.Click();
        Assert.That(panel.FindAll("[data-pt=bookmark-pick-key]"), Has.Count.EqualTo(9), "沿 D9 / Q1065 A：1—9 号键");
        panel.Find("[data-pt=bookmark-pick-key][data-n=\"3\"]").Click();
        Assert.That(panel.Find("[data-pt=bookmark-tag]").TextContent, Is.EqualTo("书签3"), "02 Q1065 暂用 A 句");
        Assert.That(S.Bookmarks.Select(b => (b.Map, b.Slot, b.Kind, b.FacilityKey)), Is.EqualTo(new[] { ("camp", 3, BookmarkKinds.Facility, (string?)"bed|camp") }));
        panel.Find("[data-pt=rest-close]").Click();
        Assert.That(G.Panel, Is.Null);

        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "3");
        Assert.That(G.Panel, Is.Null, "不打开面板");
        Assert.That((G.Selected.Kind, G.CardPopShown), Is.EqualTo((SelectionKind.None, false)), "不弹物品操作窗");
        Assert.That(Revealed("#fac-bed"), Is.True, "滚到床垫卡并给焦点");
        Assert.That(cut.Find("#fac-bed").ClassList.Contains("bm-located"), Is.True, "原定位高亮");
        Assert.That(S.GameMinute, Is.EqualTo(minute), "时钟不变");

        cut.InvokeAsync(G.ClearSelection);
        Assert.That(cut.Find("#fac-bed").ClassList.Contains("bm-located"), Is.False, "清选中即撤高亮");
        var go = cut.Find("[data-pt=bookmark-go][data-n=\"3\"]");
        Assert.That(go.GetAttribute("aria-label"), Is.EqualTo("书签3，床垫"), "S14 D9 读屏「书签{n}，{对象名}」");
        go.Click();
        Assert.That((G.Panel, G.BookmarkFacilityLocated), Is.EqualTo(((string?)null, (string?)"bed|camp")), "底栏同号键帽同一定位");
        Assert.That(S.GameMinute, Is.EqualTo(minute));
    }

    /// <summary>Q1231「之后仍可点卡按原入口使用」：定位后点床垫卡照常打开床垫检查层，定位高亮撤下。</summary>
    [Test]
    public void Q1231_AfterLocate_CardClickOpensPanelAsBefore()
    {
        Built();
        Assert.That(E.SetBookmark(S, 1, BookmarkTarget.Facility("bed|camp")).Ok, Is.True);
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "1");
        Assert.That(G.BookmarkFacilityLocated, Is.EqualTo("bed|camp"));
        cut.Find("#fac-bed").Click();
        Assert.That((G.Panel, G.BookmarkFacilityLocated), Is.EqualTo(((string?)GameSession.BedPanel, (string?)null)));
    }

    /// <summary>
    /// Q1231「共用面板进入具体合法设施时才展示该实例入口」：顶栏手工制作（未进具体设施）与休息页没有入口；配对：从工作台卡进入的工作区、点遮蔽棚卡打开的遮蔽棚条目有入口，
    /// 各绑这一座；遮蔽棚条目换成别的配方后入口撤下。
    /// </summary>
    [Test]
    public void Q1231_SharedPanels_EntryOnlyInSpecificFacility()
    {
        Built("workbench");
        G.OpenHandCraft("knife");
        Assert.That(Ctx.RenderComponent<CraftOverlay>(ps => ps.Add(p => p.Part, "center")).FindAll("[data-pt=bookmark-tools]"), Is.Empty, "顶栏手工制作无入口");
        G.OpenPanel("rest");
        Assert.That(Ctx.RenderComponent<RestOverlay>().FindAll("[data-pt=bookmark-tools]"), Is.Empty, "休息页无入口");
        G.OpenPanel(null);

        Card("station", "workbench").Find(".ocard").Click();
        var craft = Ctx.RenderComponent<CraftOverlay>(ps => ps.Add(p => p.Part, "center"));
        Assert.That(craft.Find(".sub-head h2").TextContent, Is.EqualTo("工作台"), "起点核对：工作台工作区");
        craft.Find(".sub-head [data-pt=bookmark-set]").Click();
        craft.Find("[data-pt=bookmark-pick-key][data-n=\"2\"]").Click();
        Assert.That(S.Bookmarks.Single().FacilityKey, Is.EqualTo($"ws|{S.Seed}|camp|camp|workbench"), "绑这一座工作台（实例键：种子＋地点＋区＋设施类别）");
        G.OpenPanel(null);

        Card("shelter").Find(".ocard").Click();
        craft = Ctx.RenderComponent<CraftOverlay>(ps => ps.Add(p => p.Part, "center"));
        Assert.That(craft.FindAll(".sub-head [data-pt=bookmark-set]"), Has.Count.EqualTo(1), "点遮蔽棚卡打开的遮蔽棚条目有入口");
        craft.Find(".sub-head [data-pt=bookmark-set]").Click();
        craft.Find("[data-pt=bookmark-pick-key][data-n=\"4\"]").Click();
        Assert.That(E.FindBookmark(S, 4).FacilityKey, Is.EqualTo("shelter|camp"));
        craft.InvokeAsync(() => G.SelectCraftRecipe("knife"));
        Assert.That(craft.FindAll("[data-pt=bookmark-tools]"), Is.Empty, "换成别的配方后不再是遮蔽棚的面板");
    }

    /// <summary>
    /// 试玩修复 3（02 Q1231 A「共用面板进入具体合法设施时才展示该实例入口」「绑定本次面板实际对应的合法设施实例」）：点过遮蔽棚卡之后，
    /// 关掉面板再从顶栏按 C 打开手工制作，列表仍停在遮蔽棚条目——这不是遮蔽棚卡打开的那次面板，标题旁没有「设为书签」；
    /// 直接从顶栏打开并选中遮蔽棚条目也没有。配对：再点遮蔽棚卡打开的那次有。
    /// </summary>
    [Test]
    public void Q1231_TopBarCraft_OnShelterRecipe_NoEntry_CardOpenHas()
    {
        Built();
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.Find("#fac-shelter").Click();
        Assert.That((G.Panel, G.CraftRecipe), Is.EqualTo(((string?)"craft", (string?)"shelter")), "起点核对：点遮蔽棚卡开遮蔽棚条目");
        Assert.That(cut.FindAll(".sub-head [data-pt=bookmark-set]"), Has.Count.EqualTo(1), "配对：遮蔽棚卡打开的那次有入口");
        cut.InvokeAsync(() => G.OpenPanel(null));
        Assert.That(G.Panel, Is.Null);

        Key(cut, "c");
        Assert.That(G.Panel, Is.EqualTo("craft"), "起点核对：按 C 开顶栏手工制作");
        if (G.CraftRecipe != "shelter") cut.InvokeAsync(() => G.SelectCraftRecipe("shelter"));
        Assert.That((G.CraftRecipe, G.CraftSite), Is.EqualTo(((string?)"shelter", (CraftWorkspace?)null)), "起点核对：列表停在遮蔽棚条目、没进设施工作区");
        Assert.That((G.FacilityPanelMark, cut.FindAll("[data-pt=bookmark-tools]").Count), Is.EqualTo(((string?)null, 0)), "顶栏打开的不是遮蔽棚的面板");
        cut.InvokeAsync(() => G.OpenPanel(null));

        cut.InvokeAsync(() => G.OpenHandCraft("shelter"));
        Assert.That((G.Panel, G.CraftRecipe), Is.EqualTo(((string?)"craft", (string?)"shelter")), "起点核对：顶栏预选遮蔽棚");
        Assert.That(cut.FindAll("[data-pt=bookmark-tools]"), Is.Empty, "顶栏预选遮蔽棚也没有");
        cut.InvokeAsync(() => G.OpenPanel(null));

        cut.Find("#fac-shelter").Click();
        Assert.That(G.FacilityPanelMark, Is.EqualTo("shelter|camp"), "配对：再点遮蔽棚卡又有");
    }

    /// <summary>Q1231 范围：晾制架面板、安全屋面板（当前地点已建成）标题旁也有入口，各绑这一座。</summary>
    [Test]
    public void Q1231_DryingAndSafehouse_Entries()
    {
        Built(GameEngine.DryingStationId);
        G.OpenPanel("drying");
        var dry = Ctx.RenderComponent<DryingOverlay>();
        dry.Find(".sub-head [data-pt=bookmark-set]").Click();
        dry.Find("[data-pt=bookmark-pick-key][data-n=\"6\"]").Click();
        Assert.That(E.FindBookmark(S, 6).FacilityKey, Is.EqualTo("drying|camp"));
        G.OpenPanel(null);

        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"));
        G.OpenPanel("safehouse");
        var sh = Ctx.RenderComponent<SafehouseOverlay>();
        sh.Find(".sub-head [data-pt=bookmark-set]").Click();
        sh.Find("[data-pt=bookmark-pick-key][data-n=\"7\"]").Click();
        Assert.That(E.FindBookmark(S, 7).FacilityKey, Is.EqualTo("safehouse|camp"));
        G.OpenPanel(null);
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "7");
        Assert.That(Revealed("#safehouse-card"), Is.True, "滚到安全屋卡");
        Assert.That(cut.FindAll("#safehouse-card"), Has.Count.EqualTo(1), "这个选择器确实落在安全屋卡上");
        Assert.That(cut.Find("#safehouse-card").ClassList.Contains("bm-located"), Is.True, "原定位高亮");
        Key(cut, "6");
        Assert.That(Revealed("#drying-rack"), Is.True, "滚到晾制架卡");
        Assert.That(cut.Find("#drying-rack").ClassList.Contains("bm-located"), Is.True);
    }

    /// <summary>
    /// Q1231「工地等不开放」（Q1063）：未完工的遮蔽棚工地页没有「设为书签」；配对：建成床垫的检查层有（见上）。
    /// </summary>
    [Test]
    public void Q1231_SitePage_NoEntry()
    {
        Assert.That(E.PlaceSite(S, "shelter").Ok, Is.True);
        G.OpenSite(E.SitesHere(S).Single().Id);
        Assert.That(G.Panel, Is.EqualTo(GameSession.SitePanel), "起点核对：工地页");
        Assert.That(G.FacilityPanelMark, Is.Null);
        Assert.That(Ctx.RenderComponent<SiteOverlay>(ps => ps.Add(p => p.Part, "center")).FindAll("[data-pt=bookmark-tools]"), Is.Empty);
    }

    /// <summary>
    /// D9／Q1225 A 沿到面板：数字层开着时它承接 Esc（先收数字层，面板留着）、数字键选号；面板关掉时数字层一起收起。Q1066 A：面板开着时按数字不定位（数字层没开时）。
    /// </summary>
    [Test]
    public void Q1231_NumberLayerInPanel_EscAndDigits_ClosesWithPanel()
    {
        Built();
        Assert.That(E.SetBookmark(S, 2, BookmarkTarget.Facility("shelter|camp")).Ok, Is.True);
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(G.OpenBed);
        Key(cut, "2");
        Assert.That((G.Panel, G.BookmarkFacilityLocated), Is.EqualTo(((string?)GameSession.BedPanel, (string?)null)), "Q1066 A：面板开着时数字键不定位");

        cut.Find(".sub-head [data-pt=bookmark-set]").Click();
        Assert.That(G.EscOwner, Is.EqualTo(EscOwner.BookmarkPick), "数字层先承接 Esc");
        Key(cut, "Escape");
        Assert.That((G.BookmarkPicking, G.Panel), Is.EqualTo((false, (string?)GameSession.BedPanel)), "Esc 只收数字层");

        cut.Find(".sub-head [data-pt=bookmark-set]").Click();
        Key(cut, "8");
        Assert.That(E.FindBookmark(S, 8).FacilityKey, Is.EqualTo("bed|camp"), "数字键选号");
        cut.Find(".sub-head [data-pt=bookmark-set]").Click();
        Assert.That(G.BookmarkPicking, Is.True);
        cut.InvokeAsync(() => G.OpenPanel(null));
        Assert.That(G.BookmarkPicking, Is.False, "面板关了数字层一起收起");
    }

    /// <summary>S14 D9「目标当前不可见或已失效用「书签{n}的对象当前无法定位。」」沿到设施（Q1231）：晾制架设 5 号后拆掉，按 5 写原句、不高亮别的卡。</summary>
    [Test]
    public void Q1231_FacilityGone_LostFeedback()
    {
        Built(GameEngine.DryingStationId);
        Assert.That(E.SetBookmark(S, 5, BookmarkTarget.Facility("drying|camp")).Ok, Is.True);
        Camp.Workshops.Remove(GameEngine.DryingStationId);
        E.UpdateFlags(S);
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "5");
        Assert.That(cut.Find(".toast span").TextContent, Is.EqualTo("书签5的对象当前无法定位。"));
        Assert.That(G.BookmarkFacilityLocated, Is.Null);
    }
}
