using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B71 床位检查与休息睡眠档位（S13「2026-11-20 D39 从床位检查休息和睡眠」「2026-11-24 Q1043／Q1044 床垫检查和已选档位」；
/// S14 D39 第一条与验收 D39-01／02／03、Q1043-01、Q1044-01）。
/// 起点用内核设施标记、开发建屋只造环境；之后点真实的床垫卡、时长格、开始键，环境变化用真实的进出安全屋门。
/// 期望档位全部是 S13 D39 档位表的字面量：有可用床位 休息 30／60／120、睡眠 120／240／480 分钟；无可用床位 休息 15／30／60、睡眠 60／120／240 分钟；
/// 本页按小时写（Q897 A、S14 D39「无床的短档照当前小时制展示，例如 0.25小时」）。
/// </summary>
public class B71BedUiTests : WebTestBase
{
    /// <summary>有床表（S13 D39）的小时写法。</summary>
    private static readonly string[] BedRest = { "0.5小时", "1小时", "2小时" };
    private static readonly string[] BedSleep = { "2小时", "4小时", "8小时" };
    /// <summary>无床表（S13 D39）的小时写法。</summary>
    private static readonly string[] NoBedRest = { "0.25小时", "0.5小时", "1小时" };
    private static readonly string[] NoBedSleep = { "1小时", "2小时", "4小时" };

    private FacilityState Camp => S.Locations["camp"].Facility;

    /// <summary>起点：营地外部区建好遮蔽棚与床垫（床垫配方要求先有遮蔽棚）。</summary>
    private void BedAtCamp()
    {
        Camp.ShelterBuilt = true;
        Camp.BedBuilt = true;
        G.Notify();
    }

    /// <summary>起点：营地建好安全屋（开发直接建成），屋内是否铺床垫由参数定；营地外部区不建床。</summary>
    private void SafehouseAtCamp(bool interiorBed)
    {
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"), "起点核对：营地建屋");
        S.Locations["camp"].Safehouse!.Interior.BedBuilt = interiorBed;
        G.Notify();
    }

    private static string Own(AngleSharp.Dom.IElement b) => string.Concat(b.ChildNodes.OfType<AngleSharp.Dom.IText>().Select(t => t.Data)).Trim();

    private static string[] Row<T>(IRenderedComponent<T> cut, string kind) where T : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll($"[data-pt=rest-pick][data-kind={kind}]").Select(b => b.TextContent.Trim()).ToArray();

    private static AngleSharp.Dom.IElement Pick<T>(IRenderedComponent<T> cut, string kind, int min) where T : Microsoft.AspNetCore.Components.IComponent =>
        cut.Find($"[data-pt=rest-pick][data-kind={kind}][data-min='{min}']");

    private static string[] Picked<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll("[data-pt=rest-pick].on").Select(b => $"{b.GetAttribute("data-kind")}:{b.GetAttribute("data-min")}").ToArray();

    private IRenderedComponent<FacilityCard> BedCard() =>
        Ctx.RenderComponent<FacilityCard>(ps => ps.Add(p => p.View, E.FacilityCardsHere(S).Single(c => c.Kind == "bed")));

    // ───────────── Q1043-01、D39-01：点已建成床垫打开「床垫」检查层 ─────────────

    /// <summary>
    /// Q1043-01（02 Q1043 选 C）：点已建成的床垫卡，打开标题「床垫」的检查层，当次没有预选档；两行用有床表（D39-01：休息 30／60／120、睡眠 120／240／480 分钟）；
    /// 中间「休息条件」写这张床垫的真实条件，右栏悬停是同一真实行动预估（含床垫的睡眠体力加成说明）。检查层里不另设建造入口（只有时长格、开始键与关闭）。
    /// </summary>
    [Test]
    public void BuiltBedCard_OpensBedLayer_TitleBed_NoPreselect_BedTiers()
    {
        BedAtCamp();
        BedCard().Find(".ocard").Click();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel));

        var cut = Ctx.RenderComponent<RestOverlay>(ps => ps.Add(p => p.Bed, true));
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(cut.Find("[data-pt=rest-title]").TextContent, Is.EqualTo("床垫"));
        Assert.That(cut.FindAll("[data-pt=bed-panel]"), Has.Count.EqualTo(1));
        Assert.That(Row(cut, "rest"), Is.EqualTo(BedRest));
        Assert.That(Row(cut, "sleep"), Is.EqualTo(BedSleep));
        Assert.That(Picked(cut), Is.Empty, "当次没有预选档");
        var start = cut.Find("[data-pt=rest-start]");
        Assert.That(start.HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=rest-why]").TextContent, Is.EqualTo("先选时长"));
        Assert.That(cut.Find("[data-pt=rest-cond-text]").TextContent, Does.Contain("床垫"), "休息条件是这张床垫的真实条件");
        // 不另设建造入口：检查层里的按钮只有 6 个时长格、开始键与关闭，
        // B68 改（S14 Q1045「休息与睡眠页 → 休息与睡眠」方形「?」，原期望 8 个按钮）：再加标题旁一个帮助角标，共 9 个
        // B63a1 改（02 Q1231 A：床垫等已建成设施在原面板标题旁显示「设为书签」，原期望 9 个）：再加标题旁「设为书签」，共 10 个
        var buttons = cut.FindAll("button");
        Assert.That(buttons, Has.Count.EqualTo(10));
        Assert.That(buttons.Count(b => b.GetAttribute("data-pt") == "bookmark-set"), Is.EqualTo(1), "B63a1：多出的一个是「设为书签」，不是建造入口");
        Assert.That(buttons.Count(b => b.GetAttribute("data-pt") == "rest-pick"), Is.EqualTo(6));
        Assert.That(buttons.Count(b => b.GetAttribute("data-pt") == "help-badge" && b.GetAttribute("data-help-target") == "rest"), Is.EqualTo(1), "B68：多出的一个是帮助角标，不是建造入口");
        Assert.That(rail.FindAll("[data-pt=pv-minutes]"), Is.Empty, "没选没悬停时右栏回常规内容（Q1125 A）");

        Pick(cut, "sleep", 480).TriggerEvent("onmouseenter", new MouseEventArgs());
        Assert.That(rail.Find("[data-pt=pv-minutes]").TextContent, Is.EqualTo("8小时"));
        Assert.That(rail.Find(".rail-head h2").TextContent.Trim(), Is.EqualTo("睡眠8小时"));
        // 右栏用同一真实行动预估（G.Preview）：这张床垫的睡眠体力加成在预估里（S13 2026-10-27【实现同步】床垫睡眠体力额外 +1/h；说明组默认收起，断预估本身）
        Assert.That(G.Preview(ActionRequest.Sleep(480)).Notes, Has.Member("床垫：睡眠体力每小时额外+1"));
        Assert.That(Picked(cut), Is.Empty, "悬停不选中");
    }

    /// <summary>
    /// D39-01 后半：明确选 8 小时再开始，走原睡眠（内核仍收 480 分钟、开工后检查层留在进度浮窗下，结束回到本层保留所选，焦点落所选时长）。
    /// </summary>
    [Test]
    public async Task BedLayer_Pick8Hours_Start_RealSleep480()
    {
        BedAtCamp();
        G.OpenBed();
        var cut = Ctx.RenderComponent<GameScreen>();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel), "起点核对：床垫检查层已开");
        cut.Find("[data-pt=rest-pick][data-kind=sleep][data-min='480']").Click();
        var start = cut.Find("[data-pt=rest-start]");
        Assert.That(Own(start), Is.EqualTo("睡眠8小时"));
        var logBefore = S.Log.Count;
        await start.ClickAsync(new MouseEventArgs());
        await cut.InvokeAsync(() => cut.Render());

        var lines = S.Log.Skip(logBefore).Select(l => l.Text).ToList();
        Assert.That(lines, Has.Some.Contains("睡眠8小时"), "内核行动名照原分钟规则（480 分钟＝8小时）");
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel), "开工后检查层留在进度浮窗下，结束回到本层");
        Assert.That(Picked(cut), Is.EqualTo(new[] { "sleep:480" }), "原选档保留（Q1123 A）");
        var end = Ctx.JSInterop.Invocations.Where(i => i.Identifier == "survival.progLockEnd").ToList();
        Assert.That(end, Is.Not.Empty, "起点核对：浮窗退出时通知了网页");
        Assert.That(end[^1].Arguments[0], Is.EqualTo(new[] { ".rest-panel [data-pt=rest-pick].on", ".rest-panel" }));
    }

    /// <summary>Q1043（02 Q887 B 沿用）：每次真正新开床垫检查层都不预选；配对：盖上系统说明再返回同一层保留所选。</summary>
    [Test]
    public void BedLayer_ReopenClears_SubPageReturnKeeps()
    {
        BedAtCamp();
        G.OpenBed();
        var cut = Ctx.RenderComponent<RestOverlay>(ps => ps.Add(p => p.Bed, true));
        Pick(cut, "rest", 60).Click();
        G.OpenTopPanel("help");
        G.CloseHelp();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel), "起点核对：回到床垫检查层");
        cut.Render();
        Assert.That(Picked(cut), Is.EqualTo(new[] { "rest:60" }), "子页返回保留草稿");

        cut.Find("[data-pt=rest-close]").Click();
        Assert.That(G.Panel, Is.Null);
        BedCard().Find(".ocard").Click();
        cut.Render();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel));
        Assert.That(Picked(cut), Is.Empty, "关掉再开不预选");

        // 检查层被顶栏页盖在下层时再点床垫卡：替换打开是真正新开，同样不预选（不恢复下层那份草稿）
        Pick(cut, "sleep", 240).Click();
        G.OpenTopPanel("log");
        Assert.That(G.PanelsUnder, Has.Member(GameSession.BedPanel), "起点核对：检查层在下层");
        BedCard().Find(".ocard").Click();
        cut.Render();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel));
        Assert.That(Picked(cut), Is.Empty, "从卡再开是新开，不预选");
    }

    /// <summary>
    /// Q1043-01「灰卡仍进入实际工地」：未建成的床垫不出床垫设施卡，而是灰色工地卡，点开进这处工地页，不进床垫检查层。配对见 BuiltBedCard_OpensBedLayer…。
    /// B57b 改起点（S09 Q935 B：建造改为持续工地，原期望用“暂存的建造行动＋设施卡 Building 阶段”造施工中床垫，新流程里工地是独立状态、设施卡只表示已建成）：
    /// 放置床垫工地，点灰色工地卡（data-pt=site-card）进工地页（G.Panel == site），不进床垫检查层。
    /// </summary>
    [Test]
    public void BuildingBedCard_StillOpensSite()
    {
        Camp.ShelterBuilt = true;
        var placed = E.PlaceSite(S, "bed");
        Assert.That(placed.Ok, Is.True, placed.Reason);
        G.Notify();
        Assert.That(E.FacilityCardsHere(S).Where(c => c.Kind == "bed"), Is.Empty, "B57b：未建成不出床垫设施卡");
        Assert.That(E.SitesHere(S).Select(x => x.RecipeId), Is.EqualTo(new[] { "bed" }), "起点核对：床垫工地一处");
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.Find($"[data-pt=site-card]#site-{placed.ActionId}").Click();
        Assert.That((G.Panel, G.SiteAt), Is.EqualTo((GameSession.SitePanel, placed.ActionId)), "进这处工地页");
        Assert.That(G.BedAt, Is.Null, "不进床垫检查层");
    }

    // ───────────── D39-02：无可用床位用短档 ─────────────

    /// <summary>
    /// D39-02：露天无床（新局营地外部区）与天然室内有遮蔽无床（五金店），顶栏「休息与睡眠」两行都用无床表（休息 15／30／60、睡眠 60／120／240 分钟），
    /// 按小时写「0.25小时」等；各自原遮蔽条件保持（露天／遮蔽），没有床垫条件。悬停 15 分钟一档右栏写「0.25小时」，开始后内核与日志仍按原分钟（「休息15分钟」）。
    /// </summary>
    [Test]
    public async Task NoBed_OutdoorAndIndoor_ShortTiersInHours()
    {
        G.OpenTopPanel("rest");
        var cut = Ctx.RenderComponent<GameScreen>();
        var rest = cut.Find("[data-pt=rest-panel]");
        Assert.That(rest.QuerySelector("[data-pt=rest-title]")!.TextContent, Is.EqualTo("休息与睡眠"));
        Assert.That(Row(cut, "rest"), Is.EqualTo(NoBedRest));
        Assert.That(Row(cut, "sleep"), Is.EqualTo(NoBedSleep));
        Assert.That(cut.Find("[data-pt=rest-cond-text]").TextContent, Is.EqualTo("露天"));

        Pick(cut, "rest", 15).TriggerEvent("onmouseenter", new MouseEventArgs());
        Assert.That(cut.Find("[data-pt=pv-minutes]").TextContent, Is.EqualTo("0.25小时"));
        Assert.That(cut.Find(".rail-head h2").TextContent.Trim(), Is.EqualTo("休息0.25小时"));
        Pick(cut, "rest", 15).TriggerEvent("onmouseleave", new MouseEventArgs());
        Pick(cut, "rest", 15).Click();
        var start = cut.Find("[data-pt=rest-start]");
        Assert.That(Own(start), Is.EqualTo("休息0.25小时"));
        var logBefore = S.Log.Count;
        await start.ClickAsync(new MouseEventArgs());
        await cut.InvokeAsync(() => cut.Render());
        Assert.That(S.Log.Skip(logBefore).Select(l => l.Text), Has.Some.Contains("休息15分钟"), "日志照原分钟规则");

        E.DebugTeleport(S, "hardware");
        G.Notify();
        cut.Render();
        Assert.That(G.Panel, Is.EqualTo("rest"), "起点核对：休息页仍开着");
        Assert.That(Row(cut, "rest"), Is.EqualTo(NoBedRest), "天然室内有遮蔽，但不算床");
        Assert.That(Row(cut, "sleep"), Is.EqualTo(NoBedSleep));
        Assert.That(cut.Find("[data-pt=rest-cond-text]").TextContent, Is.EqualTo("遮蔽"), "原遮蔽条件保持，没有床垫条件");
    }

    /// <summary>D39-02 配对：有可用床位时同一个顶栏入口给有床表（常用入口与床垫检查层同一张表，S13 D39）。</summary>
    [Test]
    public void TopRestPage_WithBed_SameBedTiers()
    {
        BedAtCamp();
        G.OpenTopPanel("rest");
        var cut = Ctx.RenderComponent<RestOverlay>();
        Assert.That(Row(cut, "rest"), Is.EqualTo(BedRest));
        Assert.That(Row(cut, "sleep"), Is.EqualTo(BedSleep));
    }

    // ───────────── Q1044-01、D39-03：环境变化后重验已选 ─────────────

    /// <summary>
    /// Q1044-01 前半：屋内有床垫时已选「休息 1 小时」，出门到没有床的屋外后 1 小时仍在无床表里——保留同一方式和时长，开始键照旧可用；
    /// 休息条件随当前条件刷新（屋内遮蔽、床垫 → 屋外露天）。
    /// </summary>
    [Test]
    public void Q1044_StillValidPick_KeptAndRefreshed()
    {
        SafehouseAtCamp(interiorBed: true);
        Assert.That(E.EnterSafehouse(S).Ok, Is.True, "起点：进屋");
        G.OpenTopPanel("rest");
        var cut = Ctx.RenderComponent<RestOverlay>();
        Assert.That(Row(cut, "rest"), Is.EqualTo(BedRest), "起点核对：屋内床垫可用");
        Assert.That(cut.Find("[data-pt=rest-cond-text]").TextContent, Does.Contain("床垫"));
        Pick(cut, "rest", 60).Click();

        Assert.That(E.ExitSafehouse(S).Ok, Is.True, "出门：床位不再可用");
        G.Notify();
        cut.Render();
        Assert.That(Row(cut, "rest"), Is.EqualTo(NoBedRest), "档位刷新为无床表");
        Assert.That(Picked(cut), Is.EqualTo(new[] { "rest:60" }), "仍合法：保留休息1小时");
        var start = cut.Find("[data-pt=rest-start]");
        Assert.That(start.HasAttribute("disabled"), Is.False);
        Assert.That(Own(start), Is.EqualTo("休息1小时"));
        Assert.That(cut.Find("[data-pt=rest-cond-text]").TextContent, Is.EqualTo("露天"), "条件随当前环境刷新");
    }

    /// <summary>
    /// Q1044-01 中段、D39-03：已选「睡眠 8 小时」，床位失效（出门）后无床表没有 8 小时——回到未选，开始键禁用「先选时长」，不自动改选 4 小时、不开工；
    /// 内核同样拒绝 480 分钟。重新选合规档（4 小时）后才可提交。
    /// </summary>
    [Test]
    public void Q1044_D39_03_InvalidPickCleared_NoAutoReplace_RepickToSubmit()
    {
        SafehouseAtCamp(interiorBed: true);
        Assert.That(E.EnterSafehouse(S).Ok, Is.True, "起点：进屋");
        G.OpenTopPanel("rest");
        var cut = Ctx.RenderComponent<RestOverlay>();
        Pick(cut, "sleep", 480).Click();
        Assert.That(cut.Find("[data-pt=rest-start]").HasAttribute("disabled"), Is.False, "起点核对：屋内 8 小时可开始");

        Assert.That(E.ExitSafehouse(S).Ok, Is.True, "出门：床位不再可用");
        G.Notify();
        cut.Render();
        Assert.That(Picked(cut), Is.Empty, "失效回未选，不自动改选 4 小时");
        Assert.That((G.RestKind, G.RestMinutes), Is.EqualTo(((string?)null, (int?)null)));
        var start = cut.Find("[data-pt=rest-start]");
        Assert.That(start.HasAttribute("disabled"), Is.True);
        Assert.That(Own(start), Is.EqualTo("开始"));
        Assert.That(cut.Find("[data-pt=rest-why]").TextContent, Is.EqualTo("先选时长"));
        Assert.That(S.Main, Is.Null, "不开工");
        Assert.That(E.CanStart(S, ActionRequest.Sleep(480)), Is.EqualTo("睡眠时长无效"), "原计划不得开工");

        Pick(cut, "sleep", 240).Click();
        start = cut.Find("[data-pt=rest-start]");
        Assert.That(start.HasAttribute("disabled"), Is.False, "重选合规档后可提交");
        Assert.That(Own(start), Is.EqualTo("睡眠4小时"));
    }

    /// <summary>
    /// Q1044-01 后半：床垫检查层绑定的这张床垫失去（人进了安全屋，不再和床垫同区）——检查层沿原返回规则关闭（换区返回链作废，回主界面），草稿与绑定清掉。
    /// 配对：环境不变时刷新不关层。
    /// </summary>
    [Test]
    public void BedLayer_BoundBedGone_ReturnsByRule()
    {
        BedAtCamp();
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"), "起点：营地另有安全屋（屋内无床）");
        G.OpenBed();
        var cut = Ctx.RenderComponent<RestOverlay>(ps => ps.Add(p => p.Bed, true));
        Pick(cut, "sleep", 480).Click();
        G.Notify();
        Assert.That(G.Panel, Is.EqualTo(GameSession.BedPanel), "配对：环境不变时检查层留着");
        Assert.That(G.BedPage.Kind, Is.EqualTo("sleep"));

        Assert.That(E.EnterSafehouse(S).Ok, Is.True, "进屋：不再与床垫同区");
        G.Notify();
        Assert.That(G.Panel, Is.Null, "检查层按原返回规则退回主界面");
        Assert.That(G.BedAt, Is.Null);
        Assert.That((G.BedPage.Kind, G.BedPage.Minutes), Is.EqualTo(((string?)null, (int?)null)));
    }
}
