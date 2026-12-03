using AngleSharp.Dom;
using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B62 工地自动填充与来源概况网页壳（S09 文首 2026-11-19 D2、2026-11-20 D45、2026-11-24 D26；S14 D2-01—04、D26-01—03、D45-01；
/// 02 Q1050 暂用 A 句、Q1051 A、Q1052 A、Q1115 A、Q1134；B62 次要 ①②④⑤⑥⑦ 按 A）。
/// D2／D26／D45 没有合同 json，玩家可见原句写字面量并注明出处。起点用内核 CreateItems／PlaceSite／DebugRecruit 造，之后点真实按钮、槽，调拖放控制器。
/// 配方数值来自发布配置（遮蔽棚 木材4 植物纤维4；野外火堆 石块4 木材2）。
/// </summary>
public class B62SiteFillUiTests : WebTestBase
{
    private const string Lin = "npc_lin_zhao";
    private static string Bag => ItemInstance.CarriedOwner(Lin);

    private void CleanCamp()
    {
        S.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
        G.Notify();
    }

    private void AtField()
    {
        E.DebugTeleport(S, "field");
        S.WorldEnemies.RemoveAll(w => w.LocationId == "field");
        S.Items.RemoveAll(i => i.ItemId is "stone" or "wood");
        G.Notify();
    }

    private void WithLin()
    {
        S.Progress.Flags.Add("hub_registered");
        S.Progress.Flags.Add("church_route_record");
        S.Progress.Flags.Add("academy_safety_record");
        E.DebugRecruit(S, Lin);
        Assert.That(E.CompanionSuppliers(S), Is.EqualTo(new[] { Lin }), "起点：林昭同行");
        S.Items.RemoveAll(i => i.ItemId is "fiber" or "wood" or "stone");
        G.Notify();
    }

    private int Place(string recipeId)
    {
        var r = E.PlaceSite(S, recipeId);
        Assert.That(r.Ok, Is.True, r.Reason);
        G.Notify();
        return r.ActionId!.Value;
    }

    private IRenderedComponent<GameScreen> OpenSite(int site)
    {
        G.OpenSite(site);
        return Ctx.RenderComponent<GameScreen>();
    }

    private int Sum(string item, string owner) => S.Items.Where(i => i.ItemId == item && i.Owner == owner).Sum(i => i.Count);

    private static IElement Slot(IRenderedFragment cut, string item) => cut.Find($"[data-pt=site-mat][data-item={item}]");
    private static string[] MatLines(IRenderedFragment cut) => cut.FindAll("[data-pt=site-mat-line]").Select(x => x.TextContent).ToArray();
    private static IElement Fill(IRenderedFragment cut) => cut.Find("[data-pt=site-autofill]");
    private static string? FillWhy(IRenderedFragment cut) => cut.FindAll("[data-pt=site-autofill-why]").SingleOrDefault()?.TextContent;

    // ───────────── D26 材料槽 ─────────────

    /// <summary>
    /// S14 D26-01：多种建材按种分别显示卡片槽（配方顺序：木材、植物纤维），每槽是落点 sitemat:{工地}:{物品}；野外火堆需两份木材——0/2 与 1/2 均为灰色虚线（short），
    /// 到 2/2 转彩色（full），其他材料槽不变。
    /// </summary>
    [Test]
    public void D26_01_OneSlotPerMaterial_GreyUntilFull()
    {
        AtField();
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        var site = Place("wild_fixed_fire");
        var cut = OpenSite(site);
        Assert.That(cut.FindAll("[data-pt=site-mat]").Select(x => x.GetAttribute("data-item")), Is.EqualTo(new[] { "stone", "wood" }));
        Assert.That(Slot(cut, "wood").GetAttribute("data-drop"), Is.EqualTo($"sitemat:{site}:wood"));
        Assert.That(Slot(cut, "wood").QuerySelector("[data-pt=site-slot-art]"), Is.Not.Null, "槽内有材料图");
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "石块 0/4", "木材 0/2" }));
        Assert.That(Slot(cut, "wood").ClassList, Does.Contain("short").And.Not.Contain("full"));

        Assert.That(E.InvestSite(S, site, "wood", 1).Ok, Is.True);
        G.Notify();
        Assert.That(MatLines(cut)[1], Is.EqualTo("木材 1/2"));
        Assert.That(Slot(cut, "wood").ClassList, Does.Contain("short"), "1/2 仍灰色虚线");
        Assert.That(E.InvestSite(S, site, "wood", 1).Ok, Is.True);
        G.Notify();
        Assert.That(Slot(cut, "wood").ClassList, Does.Contain("full").And.Not.Contain("short"), "2/2 转彩色");
        Assert.That(Slot(cut, "stone").ClassList, Does.Contain("short"), "其他槽不变");
    }

    /// <summary>
    /// 次要 ① 按 A（S09 D26 例）：点未满的木材槽在槽下展开「材料来源」——「还缺2」「当前可补1」「当前地面×1」；再点收起。仅浏览不投料、不改时钟。
    /// 已投满的槽点了不展开。
    /// </summary>
    [Test]
    public void D26_SourceExpand_UnderSlot_Toggle_ReadOnly()
    {
        AtField();
        E.CreateItems(S, "wood", 1, S.Ground);
        E.CreateItems(S, "stone", 4, S.Ground);
        var site = Place("wild_fixed_fire");
        Assert.That(E.InvestSite(S, site, "stone", 4).Ok, Is.True);
        G.Notify();
        var cut = OpenSite(site);
        var t0 = S.GameMinute;
        Assert.That(cut.FindAll("[data-pt=site-src]"), Is.Empty, "默认收起");

        Slot(cut, "wood").Click();
        var src = cut.Find("[data-pt=site-src][data-item=wood]");
        Assert.That(src.ParentElement!.ClassList, Does.Contain("site-slot-wrap"), "内容在槽下方（同一槽位里紧随其后）");
        Assert.That((src.PreviousElementSibling!.GetAttribute("data-pt"), src.PreviousElementSibling.GetAttribute("data-item")), Is.EqualTo(("site-mat", "wood")));
        Assert.That(src.QuerySelector(".site-src-title")!.TextContent, Is.EqualTo("材料来源"));
        Assert.That((src.QuerySelector("[data-pt=site-src-short]")!.TextContent, src.QuerySelector("[data-pt=site-src-fill]")!.TextContent), Is.EqualTo(("还缺2", "当前可补1")));
        Assert.That(src.QuerySelectorAll("[data-pt=site-src-group]").Select(x => x.TextContent), Is.EqualTo(new[] { "当前地面×1" }));
        Assert.That((Sum("wood", S.Ground), S.GameMinute, MatLines(cut)[1]), Is.EqualTo((1, t0, "木材 0/2")), "仅浏览");

        Slot(cut, "wood").Click();
        Assert.That(cut.FindAll("[data-pt=site-src]"), Is.Empty, "再点收起");
        Slot(cut, "stone").Click();
        Assert.That(cut.FindAll("[data-pt=site-src]"), Is.Empty, "已投满的槽不展开");
    }

    /// <summary>
    /// 次要 ② 按 A（S14 D26-02）：槽下来源按自动填充口径（D45）计同伴，不看「允许使用同伴的材料」是否勾选；「投入材料」数量窗不另加来源块，未勾选时上限不计同伴（Q1016）。
    /// 林昭有木材2、本人没有：未勾选时槽下「当前可补2」「同伴×2」，投入数量窗不开（没有可用的木材）。
    /// </summary>
    [Test]
    public void D26_02_SourceCountsCompanion_ManualStillNeedsConsent()
    {
        AtField();
        WithLin();
        E.CreateItems(S, "wood", 2, Bag);
        var site = Place("wild_fixed_fire");
        var cut = OpenSite(site);
        Assert.That(G.CompanionSupply, Is.False, "起点：未勾选");
        Slot(cut, "wood").Click();
        var src = cut.Find("[data-pt=site-src][data-item=wood]");
        Assert.That(src.QuerySelector("[data-pt=site-src-fill]")!.TextContent, Is.EqualTo("当前可补2"));
        Assert.That(src.QuerySelectorAll("[data-pt=site-src-group]").Select(x => x.TextContent), Is.EqualTo(new[] { "同伴×2" }), "不列名");
        Assert.That(cut.Find("[data-pt=site-invest][data-item=wood]").HasAttribute("disabled"), Is.True, "手动投料仍按 Q1016 要勾选");
        Assert.That(cut.FindAll("[data-pt=site-qty]"), Is.Empty);
    }

    // ───────────── D2 自动填充 ─────────────

    /// <summary>
    /// S14 D2-01（遮蔽棚换算）：本人随身2木、地面1木2纤维，点「自动填充」——无确认，材料槽显示「木材 3/4」「植物纤维 2/4」，不开工。
    /// 之后置灰并只写一条「没有可投材料。」；补齐后写「已投齐。」。
    /// </summary>
    [Test]
    public void D2_01_Click_PartialFill_ThenReasons()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        E.CreateItems(S, "wood", 1, S.Ground);
        E.CreateItems(S, "fiber", 2, S.Ground);
        var site = Place("shelter");
        var cut = OpenSite(site);
        Assert.That(Fill(cut).TextContent.Trim(), Is.EqualTo("自动填充"));
        Assert.That((Fill(cut).HasAttribute("disabled"), FillWhy(cut)), Is.EqualTo((false, (string?)null)), "配对：可点时无原因");

        Fill(cut).Click();
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 3/4", "植物纤维 2/4" }));
        Assert.That(cut.FindAll("[data-pt=site-qty]"), Is.Empty, "没有第二个确认窗");
        Assert.That(S.Main, Is.Null, "不开工");
        Assert.That((Fill(cut).HasAttribute("disabled"), FillWhy(cut)), Is.EqualTo((true, "没有可投材料。")));

        E.CreateItems(S, "wood", 1, S.Ground);
        E.CreateItems(S, "fiber", 2, S.Ground);
        G.Notify();
        Fill(cut).Click();
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 4/4", "植物纤维 4/4" }));
        Assert.That(cut.FindAll("[data-pt=site-autofill-why]").Select(x => x.TextContent), Is.EqualTo(new[] { "已投齐。" }), "只显示一条");
    }

    /// <summary>
    /// 次要 ⑤ 按 A：行动进行中「自动填充」置灰，说明沿 Q986「行动进行中，暂不能整理物品」，只一条（即便同时没有可投材料）。
    /// </summary>
    [Test]
    public void Minor5_BusyGreysAutoFill_OneReason()
    {
        CleanCamp();
        var site = Place("shelter");
        var cut = OpenSite(site);
        Assert.That(FillWhy(cut), Is.EqualTo("没有可投材料。"), "起点：空闲时是没有可投材料");
        Assert.That(E.Start(S, ActionRequest.Wait(30)).Ok, Is.True);
        G.Notify();
        Assert.That(Fill(cut).HasAttribute("disabled"), Is.True);
        Assert.That(cut.FindAll("[data-pt=site-autofill-why]").Select(x => x.TextContent), Is.EqualTo(new[] { "行动进行中，暂不能整理物品" }));
    }

    /// <summary>
    /// S14 D45-01（网页壳）与 Q1052 A：林昭有木材、木材缺——自动填充旁「可使用当前同伴的材料。」；不勾复选框直接点，林昭的木材进工地；补齐后短说明消失。
    /// </summary>
    [Test]
    public void D45_CompanionHint_AndFillUsesCompanion()
    {
        AtField();
        WithLin();
        E.CreateItems(S, "wood", 2, Bag);
        var site = Place("wild_fixed_fire");
        var cut = OpenSite(site);
        Assert.That(cut.Find("[data-pt=site-autofill-co]").TextContent, Is.EqualTo("可使用当前同伴的材料。"));
        Fill(cut).Click();
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "石块 0/4", "木材 2/2" }));
        Assert.That(Sum("wood", Bag), Is.EqualTo(0));
        Assert.That(cut.FindAll("[data-pt=site-autofill-co]"), Is.Empty, "林昭再没有能补缺口的材料");
    }

    /// <summary>
    /// S14 D2-03（网页壳）：按钮渲染后、点击前可用批发生变化——旧请求整笔拒绝，提示「物品已变，请重选。」，材料不搬入；刷新后再点按新计划投入。
    /// </summary>
    [Test]
    public void D2_03_StalePlan_RejectedWhole_ThenFresh()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 2, S.Ground);
        var fiber = E.CreateItems(S, "fiber", 2, S.Ground).Single();
        var site = Place("shelter");
        var cut = OpenSite(site);
        var button = Fill(cut);
        S.Items.Remove(fiber);   // 不经界面刷新：按钮仍是旧计划
        button.Click();
        Assert.That(G.Notice, Is.EqualTo("物品已变，请重选。"));
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 0/4", "植物纤维 0/4" }), "无部分搬入");
        Assert.That(Sum("wood", S.Ground), Is.EqualTo(2));
        Fill(cut).Click();
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 2/4", "植物纤维 0/4" }), "配对：刷新后的计划照投");
    }

    // ───────────── Q1115 A／Q1134 拖到材料槽 ─────────────

    /// <summary>
    /// S14 D26-03（网页壳，DragController 即 drag.js 调的同一组接口）：随身木材×3 起拖——木材槽 instant、短动作「投入材料」、可 Shift；石块槽（拖错格）quiet。
    /// 普通松手直接投 2（min(缺 2, 这张卡 3)），无数量窗，随身余 1；满槽再拖 quiet。
    /// </summary>
    [Test]
    public void D26_03_Drag_NormalReleaseFillsGap_WrongAndFullQuiet()
    {
        AtField();
        var wood = E.CreateItems(S, "wood", 3, ItemInstance.Carried).Single();
        var site = Place("wild_fixed_fire");
        var cut = OpenSite(site);
        var woodKey = Slot(cut, "wood").GetAttribute("data-drop")!;
        var stoneKey = Slot(cut, "stone").GetAttribute("data-drop")!;
        var src = $"card:{ItemInstance.Carried}|wood|{wood.InstanceId}";
        var dc = new DragController(G);

        var map = JObject.Parse(dc.DragBegin(src, new[] { woodKey, stoneKey }));
        Assert.That(((string)map[woodKey]!["kind"]!, (string)map[woodKey]!["label"]!, (bool)map[woodKey]!["qty"]!), Is.EqualTo(("instant", "投入材料", true)));
        Assert.That(((bool)map[stoneKey]!["ok"]!, (string)map[stoneKey]!["kind"]!, (string)map[stoneKey]!["reason"]!), Is.EqualTo((false, "quiet", "")), "拖错格静默");

        var r = JObject.Parse(dc.DragDrop(src, woodKey, 0, false));
        Assert.That((bool)r["ok"]!, Is.True);
        Assert.That(G.PendingDrop, Is.Null, "普通松手不弹数量窗");
        Assert.That(MatLines(cut)[1], Is.EqualTo("木材 2/2"));
        Assert.That(Sum("wood", ItemInstance.Carried), Is.EqualTo(1));

        map = JObject.Parse(dc.DragBegin(src, new[] { woodKey }));
        Assert.That(((bool)map[woodKey]!["ok"]!, (string)map[woodKey]!["kind"]!), Is.EqualTo((false, "quiet")), "满槽静默");
        r = JObject.Parse(dc.DragDrop(src, woodKey, 0, false));
        Assert.That(((bool)r["ok"]!, (string)r["reason"]!), Is.EqualTo((false, "")), "松手无提示");
        Assert.That(Sum("wood", ItemInstance.Carried), Is.EqualTo(1), "被拒不扣");
    }

    /// <summary>
    /// S14 D26-03 Shift 与次要 ④ 按 A：按住 Shift 从 3 份木材拖到空的木材槽——开原数量窗「投入材料 · 木材」，初值填本次上限 2，选 1 确认只投 1，余量留原位。
    /// </summary>
    [Test]
    public void D26_03_ShiftRelease_QtyWindowStartsAtMax_ChooseOne()
    {
        AtField();
        var wood = E.CreateItems(S, "wood", 3, ItemInstance.Carried).Single();
        var site = Place("wild_fixed_fire");
        var q = Ctx.RenderComponent<DropQuantity>();
        var dc = new DragController(G);
        var src = $"card:{ItemInstance.Carried}|wood|{wood.InstanceId}";
        var key = GameEngine.SiteSlotDropKey(site, "wood");
        dc.DragBegin(src, new[] { key });
        Assert.That((bool)JObject.Parse(dc.DragDrop(src, key, 0, true))["ok"]!, Is.True);
        q.Render();
        Assert.That(q.Find(".dq-head").TextContent, Is.EqualTo("投入材料 · 木材"));
        Assert.That(q.Find("input").GetAttribute("value"), Is.EqualTo("2"), "初值＝本次上限");
        Assert.That(G.PendingDrop!.MaxQuantity, Is.EqualTo(2));
        q.Find("input").Input("1");
        q.Find("button.primary").Click();
        Assert.That(E.SiteViewHere(S, site)!.Materials[1].Line, Is.EqualTo("木材 1/2"));
        Assert.That(Sum("wood", ItemInstance.Carried), Is.EqualTo(2));
    }

    /// <summary>次要 ⑦ 按 A：同伴物品卡拖到材料槽静默拒绝；次要 ⑥：忙碌时不静默，原因沿 B57 原句。</summary>
    [Test]
    public void Minor7_CompanionCardQuiet_Minor6_BusyHasReason()
    {
        AtField();
        WithLin();
        var lin = E.CreateItems(S, "wood", 2, Bag).Single();
        var mine = E.CreateItems(S, "wood", 2, ItemInstance.Carried).Single();
        var site = Place("wild_fixed_fire");
        var key = GameEngine.SiteSlotDropKey(site, "wood");
        var dc = new DragController(G);
        var map = JObject.Parse(dc.DragBegin($"card:{Bag}|wood|{lin.InstanceId}", new[] { key }));
        Assert.That((string)map[key]!["kind"]!, Is.EqualTo("quiet"));
        Assert.That(E.Start(S, ActionRequest.Wait(30)).Ok, Is.True);
        map = JObject.Parse(dc.DragBegin($"card:{ItemInstance.Carried}|wood|{mine.InstanceId}", new[] { key }));
        Assert.That(((string)map[key]!["kind"]!, (string)map[key]!["reason"]!), Is.EqualTo(("no", "行动进行中，暂不能整理物品")));
    }
}
