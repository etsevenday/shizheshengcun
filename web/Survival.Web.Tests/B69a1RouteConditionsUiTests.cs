using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B69a1 路线「通行条件」分项（网页壳）。规则：S02 §D36「在该已公开路段原可查看的路线详情中，「通行条件」……逐项展示真实状态……点条件仅看或定位，
/// 不能代做清障、战斗、交付、开路或移动。条件改变后刷新原真实可用性，已解除的阻断不继续显示为阻断」；S14 2026-11-24「在原路线详情显示「通行条件」」与 D36-01；
/// 02 Q1080 按 A（「（已满足）」、「以下任一：」、「定位」暂用 A 句）；次要口径①—⑤按 A（开发记录 B69a1）：
/// ①只在路线区、地图右栏选中的相邻未开通地点、城市层到不了时的原因行三处分项；②路线区「出发」旁原因缩成「路线未开通」；③已满足行原句接「（已满足）」；
/// ④已开通路线不显示通行条件；⑤定位只给未满足的当前地点探索行，点了收起地图、滚到当前地点卡、高亮并给焦点（同书签定位设施分支）。
/// 原句字面量：探索句「把{地点}探索到{N}%（现在{M}%）」（Q1080 题干原例、原 GateBlockedReason）；事实句为 factLabels 原句（S02 Q30B）；地名按 A08。
/// 起点用内核 Debug* 造（只造起点）；之后点组件里真实的按钮。
/// </summary>
public class B69a1RouteConditionsUiTests : WebTestBase
{
    private const string Authorized = "在营门向值守登记员办理登记";
    private const string HubRegistered = "完成营区登记（在营门办理登记后走到营区广场）";

    private void SetupMapJs()
    {
        Ctx.JSInterop.Setup<double[]>("survivalMap.size", _ => true).SetResult(new double[] { 900, 600 });
        Ctx.JSInterop.Setup<double[]>("survivalMap.getCenter", _ => true).SetResult(new double[] { 450, 300 });
    }

    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    /// <summary>人在农野荒地（探索 10%），溪流浅滩已到访且 100%（揭示两地之间 field25 的边，未开通）；地图开着、选中溪流浅滩。</summary>
    private void FieldStart()
    {
        E.DebugTeleport(S, "stream");
        E.DebugSetProgress(S, "stream", 100);
        E.DebugTeleport(S, "field");
        E.DebugSetProgress(S, "field", 10);
        G.Notify();
        G.OpenTopPanel("map");
        G.PickMapNode("stream");
        Assert.That((G.Panel, G.MapPicked), Is.EqualTo(("map", "stream")), "起点：地图开着、选中溪流浅滩");
    }

    private static string[] RowTexts(IRenderedFragment cut) =>
        cut.FindAll("[data-pt=route-cond] .rc-text").Select(x => x.TextContent).ToArray();

    private bool Revealed(string selector) =>
        Ctx.JSInterop.Invocations.Any(i => i.Identifier == "survival.revealBookmark" && i.Arguments.Count == 1 && (string?)i.Arguments[0] == selector);

    // ───────────── 路线区（①②③⑤） ─────────────

    /// <summary>
    /// 路线区：「出发」灰，旁边只写「路线未开通」（口径②）；信息区「通行条件」一行原句「把农野荒地探索到25%（现在10%）」，未满足，带「定位」（当前地点探索行）。
    /// </summary>
    [Test]
    public void RouteArea_SummaryAndRow_WithLocate()
    {
        FieldStart();
        var cut = Ctx.RenderComponent<MapRouteArea>();
        Assert.That(cut.Find("[data-pt=map-why]").TextContent, Is.EqualTo("路线未开通"));
        Assert.That(cut.Find("[data-pt=route-conds] .rc-k").TextContent, Is.EqualTo("通行条件"));
        var rows = cut.FindAll("[data-pt=route-cond]");
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(RowTexts(cut), Is.EqualTo(new[] { "把农野荒地探索到25%（现在10%）" }));
        Assert.That(rows[0].GetAttribute("data-met"), Is.EqualTo("0"));
        var loc = cut.FindAll("[data-pt=route-cond-locate]");
        Assert.That(loc.Count, Is.EqualTo(1));
        Assert.That(loc[0].TextContent, Is.EqualTo("定位"));
    }

    /// <summary>
    /// 口径⑤：点「定位」——地图收起，当前地点卡（data-pt=here-card）滚到可见并给焦点、高亮 route-located；只看：时钟不变、人不动、不开始探索、不选中卡。
    /// 换选中即撤高亮。
    /// </summary>
    [Test]
    public void Locate_ClosesMap_RevealsHereCard_NoTimeNoAction()
    {
        FieldStart();
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<MapRouteArea>();
        cut.Find("[data-pt=route-cond-locate]").Click();
        Assert.That(G.Panel, Is.Null, "收起地图");
        Assert.That((S.GameMinute, S.CurrentLocation, S.Main, S.Locations["field"].Progress), Is.EqualTo((minute, "field", (ActionState?)null, 10)), "不耗时、不移动、不探索");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "不选中卡");

        var screen = Ctx.RenderComponent<GameScreen>();
        Assert.That(Revealed("[data-pt=here-card]"), Is.True, "滚到当前地点卡并给焦点");
        var card = screen.Find(".map-card[data-pt=here-card]");
        Assert.That(card.ClassList.Contains("route-located"), Is.True, "定位高亮");
        Assert.That(card.GetAttribute("aria-label"), Is.EqualTo("当前地点农野荒地，探索10%"), "就是当前地点卡");

        screen.InvokeAsync(() => G.Select(new Selection { Kind = SelectionKind.Location, Id = "field" }));
        Assert.That(screen.Find(".map-card[data-pt=here-card]").ClassList.Contains("route-located"), Is.False, "换选中即撤高亮");
    }

    /// <summary>配对（口径⑤重验）：会话定位只认人物真实所在地点；给别的地点什么都不做（地图仍开着、没有定位）。</summary>
    [Test]
    public void Locate_OtherNode_Ignored()
    {
        FieldStart();
        G.LocateRouteCondition("stream");
        Assert.That((G.Panel, G.RouteLocated, G.BookmarkReveal), Is.EqualTo(("map", (string?)null, (string?)null)));
        G.LocateRouteCondition("field");
        Assert.That((G.Panel, G.RouteLocated, G.BookmarkReveal), Is.EqualTo(((string?)null, (string?)"field", (string?)"[data-pt=here-card]")), "配对：当前地点照常定位");
    }

    /// <summary>
    /// 口径⑤：不是当前地点的探索行只显示文字。GT02 原例：人在检查哨（100%）看旧公路（40%），行「把旧公路探索到100%（现在40%）」没有「定位」；
    /// 配对见 <see cref="RouteArea_SummaryAndRow_WithLocate"/>。
    /// </summary>
    [Test]
    public void RouteArea_OtherLocationRow_NoLocate()
    {
        E.DebugTeleport(S, "m02_checkpoint");
        E.DebugSetProgress(S, "m02_checkpoint", 100);
        E.DebugSetProgress(S, "m01_road", 40);
        G.Notify();
        G.OpenTopPanel("map");
        G.PickMapNode("m01_road");
        var cut = Ctx.RenderComponent<MapRouteArea>();
        Assert.That(RowTexts(cut), Is.EqualTo(new[] { "把旧公路探索到100%（现在40%）" }));
        Assert.That(cut.FindAll("[data-pt=route-cond-locate]").Count, Is.EqualTo(0));
    }

    /// <summary>
    /// S02 §D36「已解除的阻断不继续显示为阻断」、口径④：探索到 25% 门槛开通，同一路线区重渲染——不再有「通行条件」与「路线未开通」，出发按钮按相邻移动出现。
    /// </summary>
    [Test]
    public void Opened_ConditionsGone()
    {
        FieldStart();
        var cut = Ctx.RenderComponent<MapRouteArea>();
        Assert.That(cut.FindAll("[data-pt=route-conds]").Count, Is.EqualTo(1), "配对：未开通时有");
        E.DebugSetProgress(S, "field", 25);
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=route-conds]").Count, Is.EqualTo(0));
        Assert.That(cut.FindAll("[data-pt=map-why]").Count, Is.EqualTo(0));
        Assert.That(cut.FindAll("[data-pt=map-depart]").Count, Is.EqualTo(1), "可出发的相邻路线");
    }

    /// <summary>
    /// 口径②只管门槛挡路：远处目的地仍只写原句「先选相邻地点。」（Q915 B），不列通行条件。
    /// 兼接原 B35cShellTests.Q793_RemoteDisabled_SelectNextInRouteArea 的源码断言（B35-Q793-01、B35S-Q915-01）：「出发」灰；底部动作条里「选中下一段：前往营区广场」，
    /// 点它只改选相邻首站、不出发（Q793 B）。主世界层农场→广场→林地两段（A08：各 25 分钟，同 B35cMapDepartTests.Mut_Route_WorldRemote）。
    /// </summary>
    [Test]
    public void Q793_RouteAreaRemote_Bunit()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, "w01_farm");
        AckAll();
        S.Locations["w02_forest"].Discovered = true;
        G.OpenTopPanel("map");
        G.PickMapNode("w02_forest");
        SetupMapJs();
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<MapOverlay>(p => p.Add(c => c.Part, "center"));
        Assert.That(cut.Find("[data-pt=map-why]").TextContent, Is.EqualTo("先选相邻地点。"), "Q915 B 原句");
        Assert.That(cut.FindAll("[data-pt=route-conds]").Count, Is.EqualTo(0));
        var go = cut.Find(".mr-actions button.mr-depart");
        Assert.That((go.TextContent, go.HasAttribute("disabled")), Is.EqualTo(("出发", true)));
        var next = cut.Find(".mr-actions [data-pt=map-next]");
        Assert.That(next.TextContent, Is.EqualTo("选中下一段：前往营区广场"));
        next.Click();
        Assert.That((G.MapPicked, S.CurrentLocation, S.Main, S.GameMinute), Is.EqualTo(("h02_square", "w01_farm", (ActionState?)null, minute)), "只改选、不出发");
    }

    /// <summary>
    /// 原 BM12MapDiscardTests.Q1006_CityRemoteBuilding 的 CityOverview 源码断言改 bUnit（B35C-Q1006-01；文案读合同 b35c-q1001-q1006-map-route-copy.json copy.nonAdjacentCity／selectNextLeg）：
    /// 城市层选不相邻的鉴定所——「出发」灰、原因行原句、下方「选中下一段：前往营区广场」点了只改选。配对（口径②）：门槛挡路时原因行才缩成「路线未开通」（<see cref="City_AnyOfGroup_PinnedAndHover"/>）。
    /// </summary>
    [Test]
    public void Q1006_CityRemote_Bunit()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, "h03_workshop");
        AckAll();
        G.OpenTopPanel("map");
        G.MapLayer = "city:h02_square";
        G.PickMapNode("h05_appraisal");
        SetupMapJs();
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "h02_square"));
        var go = cut.FindAll(".ci-actions button.primary");
        Assert.That(go.Count, Is.EqualTo(1));
        Assert.That((go[0].TextContent, go[0].HasAttribute("disabled")), Is.EqualTo(("出发", true)));
        Assert.That(cut.Find("[data-pt=city-why]").TextContent, Is.EqualTo(Contract.Text("b35c-q1001-q1006-map-route-copy.json", "copy.nonAdjacentCity")));
        Assert.That(cut.FindAll("[data-pt=route-conds]").Count, Is.EqualTo(0));
        var next = cut.Find("[data-pt=city-next]");
        Assert.That(next.TextContent, Is.EqualTo(Contract.Text("b35c-q1001-q1006-map-route-copy.json", "copy.selectNextLeg").Replace("{站}", "营区广场")));
        next.Click();
        Assert.That((G.MapPicked, S.CurrentLocation, S.Main, S.GameMinute), Is.EqualTo(("h02_square", "h03_workshop", (ActionState?)null, minute)), "点击只改选");
    }

    // ───────────── 地图右栏（①③） ─────────────

    /// <summary>
    /// 地图右栏选中相邻未开通的旧公路（QMAP01，完整新局首战未胜、已到访村庄）：原因缩成「路线未开通」，下面三行——首战一行（两种事实同句只列一行）、来客路线、
    /// 「到访过废弃村庄（已满足）」；事实与到访行没有「定位」。
    /// </summary>
    [Test]
    public void RightRail_QMAP01_MetSuffix_NoLocate()
    {
        S.Story.Legacy = false;
        S.Story.TutorialWon = false;
        S.Story.TutorialTriggered = true;
        E.DebugTeleport(S, "village");
        E.DebugSetProgress(S, "village", 100);
        G.Notify();
        G.OpenTopPanel("map");
        G.PickMapNode("m01_road");
        SetupMapJs();
        var cut = Ctx.RenderComponent<MapOverlay>(p => p.Add(c => c.Part, "detail"));
        Assert.That(cut.Find(".blocked").TextContent, Is.EqualTo("路线未开通"));
        Assert.That(RowTexts(cut), Is.EqualTo(new[] { "赢下第一场战斗（荒地的游荡尸）", "在临时营地与来客程望交谈，得知营区路线", "到访过废弃村庄（已满足）" }));
        Assert.That(cut.FindAll("[data-pt=route-cond]").Select(r => r.GetAttribute("data-met")), Is.EqualTo(new[] { "0", "0", "1" }));
        Assert.That(cut.FindAll("[data-pt=route-cond-locate]").Count, Is.EqualTo(0));
    }

    /// <summary>右栏同样给当前地点探索行「定位」；悬停临时预览（PeekNode）不给（指针一移开预览就收起）。</summary>
    [Test]
    public void RightRail_LocateOnlyWhenPinned()
    {
        FieldStart();
        SetupMapJs();
        var pinned = Ctx.RenderComponent<MapOverlay>(p => p.Add(c => c.Part, "detail"));
        Assert.That(RowTexts(pinned), Is.EqualTo(new[] { "把农野荒地探索到25%（现在10%）" }));
        Assert.That(pinned.FindAll("[data-pt=route-cond-locate]").Count, Is.EqualTo(1));
        var peek = Ctx.RenderComponent<MapOverlay>(p => p.Add(c => c.Part, "detail").Add(c => c.PeekNode, "stream"));
        Assert.That(RowTexts(peek), Is.EqualTo(new[] { "把农野荒地探索到25%（现在10%）" }));
        Assert.That(peek.FindAll("[data-pt=route-cond-locate]").Count, Is.EqualTo(0));
    }

    // ───────────── 城市层（①②、“或”） ─────────────

    /// <summary>
    /// 城市层：人在营门（未办登记），选营区广场——出发灰，原因行「路线未开通」，下面「以下任一：」再分两行原句；悬停同一栋（不选）原因行同样分项。
    /// </summary>
    [Test]
    public void City_AnyOfGroup_PinnedAndHover()
    {
        E.DebugMapTeleport(S, "h01_gate");
        AckAll();
        G.OpenTopPanel("map");
        G.MapLayer = "city:h02_square";
        G.PickMapNode("h02_square");
        SetupMapJs();
        var cut = Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "h02_square"));
        Assert.That(cut.Find("[data-pt=city-why]").TextContent, Is.EqualTo("路线未开通"));
        var any = cut.FindAll("[data-pt=route-cond-any]");
        Assert.That(any.Count, Is.EqualTo(1));
        Assert.That(any[0].QuerySelector(".rc-text")!.TextContent, Is.EqualTo("以下任一："));
        Assert.That(RowTexts(cut), Is.EqualTo(new[] { Authorized, HubRegistered }));
        Assert.That(cut.FindAll("[data-pt=city-depart]").Count, Is.EqualTo(0), "不能出发");

        cut.InvokeAsync(() => { G.PickMapNode(null); G.HoverCity("h02_square"); });
        Assert.That(cut.Find(".city-info .ci-line.warn").TextContent, Is.EqualTo("路线未开通"));
        Assert.That(RowTexts(cut), Is.EqualTo(new[] { Authorized, HubRegistered }));
    }
}
