using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B57b 持续工地网页壳（S09 文首 2026-11-17 Q935 B、2026-11-18 Q982—Q989、2026-11-19 Q1012—Q1015；S14 同批验收 B57-Q982-01…Q1015-01）。
/// 起点用内核 PlaceSite／CreateItems 造；之后点真实的灰工地卡、工地页按钮、数量窗、制作页「放置工地」与拖放控制器。
/// 期望文字一律从合同读：b35a1-secondary-q932-q937-construction.json copy、b57-q982-q990-construction-ui.json card／materialDisabledReasons、
/// b57-q1012-q1015-construction-names-entry-copy.json buildingDisplayNames／snippets。
/// </summary>
public class B57bSiteUiTests : WebTestBase
{
    private static string Q935(string path) => Contract.Text("b35a1-secondary-q932-q937-construction.json", path);
    private static string Q982(string path) => Contract.Text("b57-q982-q990-construction-ui.json", path);
    private static string Q1012(string path) => Contract.Text("b57-q1012-q1015-construction-names-entry-copy.json", path);

    private static string Copy(string key) => Q935("copy." + key);
    private static string Fill(string template, params (string Key, object Value)[] xs) =>
        xs.Aggregate(template, (t, x) => t.Replace("{" + x.Key + "}", x.Value.ToString()));

    private static string Own(IElement b) => string.Concat(b.ChildNodes.OfType<IText>().Select(t => t.Data)).Trim();

    /// <summary>营地外部区，清掉开局的木材、植物纤维与石块。</summary>
    private void CleanCamp()
    {
        S.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
        G.Notify();
    }

    /// <summary>荒野 field 外部区（野外火堆许可区），清掉当地敌人与开局石块木材。</summary>
    private void AtField()
    {
        E.DebugTeleport(S, "field");
        S.WorldEnemies.RemoveAll(w => w.LocationId == "field");
        S.Items.RemoveAll(i => i.ItemId is "stone" or "wood");
        G.Notify();
    }

    private int Place(string recipeId)
    {
        var r = E.PlaceSite(S, recipeId);
        Assert.That(r.Ok, Is.True, r.Reason);
        G.Notify();
        return r.ActionId!.Value;
    }

    private static IElement Card(IRenderedFragment cut, int site) => cut.Find($"[data-pt=site-card]#site-{site}");

    private static string[] MatLines(IRenderedFragment cut) => cut.FindAll("[data-pt=site-mat-line]").Select(x => x.TextContent).ToArray();

    // ───────────── Q982、Q1012、Q1014：灰工地卡 ─────────────

    /// <summary>
    /// B57-Q982-01、B57-Q1012-01、B57-Q1014-01：设施栏灰工地卡——卡名＝设施名（遮蔽棚）、角标“未完工”、副标“进度0%”、虚线；悬停列逐项“{材料名} {已投}/{需求}”；
    /// 卡面是 site:{ID} 落点；点卡进入这处工地页，标题“{设施名}工地”。未完工不出遮蔽棚设施卡。
    /// </summary>
    [Test]
    public void GreyCard_NameBadgeProgress_ClickOpensSitePage()
    {
        CleanCamp();
        var site = Place("shelter");
        var cut = Ctx.RenderComponent<GameScreen>();
        var card = Card(cut, site);
        Assert.That(card.QuerySelector(".k2-name")!.TextContent, Is.EqualTo(Q1012("buildingDisplayNames.shelter")));
        Assert.That(card.QuerySelector(".k2-tag")!.TextContent, Is.EqualTo(Q982("card.badges.0")));
        Assert.That(card.QuerySelector(".k2-sub")!.TextContent, Is.EqualTo(Fill(Q982("card.progress"), ("n", 0))));
        Assert.That(card.ClassList, Does.Contain("dashed"));
        Assert.That(card.GetAttribute("title"), Is.EqualTo("木材 0/4；植物纤维 0/4"), "悬停逐项材料（card.material）");
        Assert.That(card.GetAttribute("data-drop"), Is.EqualTo($"site:{site}"));
        Assert.That(cut.FindAll("#fac-shelter"), Is.Empty, "未完工不出遮蔽棚设施卡");

        card.Click();
        Assert.That((G.Panel, G.SiteAt), Is.EqualTo((GameSession.SitePanel, (int?)site)));
        Assert.That(cut.Find("[data-pt=site-title]").TextContent, Is.EqualTo(Fill(Q1012("snippets.siteTitle"), ("设施名", "遮蔽棚"))));
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 0/4", "植物纤维 0/4" }));
        Assert.That(cut.Find("[data-pt=site-rail-progress]").TextContent, Is.EqualTo("进度0%"), "右栏同一累计进度（Q982）");
        Assert.That(cut.FindAll("[data-pt=site-rail-mat]").Select(x => x.TextContent), Is.EqualTo(new[] { "木材 0/4", "植物纤维 0/4" }), "右栏逐项材料");
    }

    // ───────────── Q935-03、Q986：投入材料 ─────────────

    /// <summary>
    /// B35A1S-Q935-03：工地页木材行点“投入材料”——数量窗标题“投入材料 · 木材”、默认 1、上限 min(缺口4, 随身3)＝3；填 2 确认键写“确认2”，提交后行写“木材 2/4”，随身只减 2，不自动开工。
    /// </summary>
    [Test]
    public void InvestButton_QuantityWindow_Confirm2()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 3, ItemInstance.Carried);
        var site = Place("shelter");
        G.OpenSite(site);
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.Find("[data-pt=site-invest][data-item=wood]").Click();
        Assert.That(cut.Find("[data-pt=site-qty-title]").TextContent, Is.EqualTo(Fill(Copy("quantityTitle"), ("物名", "木材"))));
        Assert.That(cut.Find("[data-pt=site-qty-input]").GetAttribute("value"), Is.EqualTo("1"), "默认 1");
        Assert.That(cut.Find("[data-pt=site-qty-max]").TextContent, Is.EqualTo("最多3"));
        cut.Find("[data-pt=site-qty-input]").Input("2");
        var ok = cut.Find("[data-pt=site-qty-ok]");
        Assert.That(Own(ok), Is.EqualTo(Fill(Copy("quantityConfirm"), ("数量", 2))));
        ok.Click();
        Assert.That(cut.FindAll("[data-pt=site-qty]"), Is.Empty, "确认后收起");
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 2/4", "植物纤维 0/4" }));
        Assert.That(S.Items.Where(i => i.ItemId == "wood" && i.IsCarried).Sum(i => i.Count), Is.EqualTo(1));
        Assert.That(S.Main, Is.Null, "不自动开工");
    }

    /// <summary>
    /// B57-Q986-01：投入材料按钮置灰原因按实际——已投齐“已满”，有缺口没来源“没有可用的{物名}”；配对：有来源的行可点、不写原因。
    /// 开始键缺料时置灰并写实际缺料原因。
    /// </summary>
    [Test]
    public void InvestDisabledReasons_FullAndNoSource()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 4, ItemInstance.Carried);
        var site = Place("shelter");
        G.OpenSite(site);
        var cut = Ctx.RenderComponent<GameScreen>();
        Assert.That(cut.Find("[data-pt=site-invest][data-item=wood]").HasAttribute("disabled"), Is.False, "配对：有来源可点");
        Assert.That(cut.Find("[data-pt=site-mat][data-item=fiber] [data-pt=site-invest-why]").TextContent,
            Is.EqualTo(Fill(Q982("materialDisabledReasons.noSource"), ("物名", "植物纤维"))));
        Assert.That(cut.Find("[data-pt=site-invest][data-item=fiber]").HasAttribute("disabled"), Is.True);
        Assert.That(E.InvestSite(S, site, "wood", 4).Ok, Is.True, "起点：木材投齐");
        G.Notify();
        cut.Render();
        Assert.That(cut.Find("[data-pt=site-mat][data-item=wood] [data-pt=site-invest-why]").TextContent, Is.EqualTo(Q982("materialDisabledReasons.full")));
        Assert.That(cut.Find("[data-pt=site-start]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=site-why]").TextContent, Is.EqualTo("缺少植物纤维（0/4）"));
    }

    // ───────────── Q935-05／06、Q980-02：开始、继续、完工 ─────────────

    /// <summary>
    /// B35A1S-Q935-05／06、B57-Q980-02：齐料后点“开始建造”才开工（野外火堆 30 分钟）；完工一次核销、建成一座火堆，工地消失，工地页按原返回规则关闭。
    /// 配对：已有累计进度的工地按钮写“继续建造”。
    /// </summary>
    [Test]
    public async Task StartButton_BuildsOnce_PageClosesOnCompletion_ResumeLabel()
    {
        AtField();
        E.CreateItems(S, "stone", 8, S.Ground);
        E.CreateItems(S, "wood", 4, S.Ground);
        var a = Place("wild_fixed_fire");
        var b = Place("wild_fixed_fire");
        foreach (var (id, n) in new[] { ("stone", 4), ("wood", 2) })
        {
            Assert.That(E.InvestSite(S, a, id, n).Ok, Is.True);
            Assert.That(E.InvestSite(S, b, id, n).Ok, Is.True);
        }
        // b 先做一段再停：累计进度保留
        Assert.That(E.Start(S, ActionRequest.BuildSite("wild_fixed_fire", b)).Ok, Is.True);
        E.Advance(S);
        Assert.That(E.Cancel(S).Ok, Is.True);
        G.Notify();

        G.OpenSite(b);
        var cut = Ctx.RenderComponent<GameScreen>();
        // copy 表「开始建造／继续建造（时长沿原同源格式）」：能开工时“{动作名}（{实际预计时长}）”，时长取同一次内核预估
        string Dur(int site) => Clock.Duration(G.Preview(ActionRequest.BuildSite("wild_fixed_fire", site)).EstimatedMinutes);
        Assert.That(Own(cut.Find("[data-pt=site-start]")), Is.EqualTo($"{Copy("resume")}（{Dur(b)}）"), "已有累计进度写继续建造");
        G.OpenSite(a);
        cut.Render();
        var start = cut.Find("[data-pt=site-start]");
        Assert.That(Own(start), Is.EqualTo($"{Copy("start")}（{Dur(a)}）"));
        Assert.That(Dur(a), Is.EqualTo("30分钟"), "野外火堆 30 基础分钟、白天无倍率");
        Assert.That(S.Main, Is.Null, "齐料也要玩家点开始");
        await start.ClickAsync(new MouseEventArgs());
        await cut.InvokeAsync(() => cut.Render());
        Assert.That(E.FiresIn(S, "field").Count(), Is.EqualTo(1), "建成一座");
        Assert.That(E.SitesHere(S).Select(v => v.Id), Is.EqualTo(new[] { b }), "只移除这处工地");
        Assert.That(G.Panel, Is.Null, "工地消失，工地页按原返回规则关闭");
        Assert.That(cut.FindAll($"#site-{a}"), Is.Empty);
        Assert.That(cut.FindAll($"#site-{b}"), Has.Count.EqualTo(1), "另一处灰卡还在");
    }

    // ───────────── Q935-08：拆除 ─────────────

    /// <summary>B35A1S-Q935-08：工地页“拆除设施”——实际已投材料退回本区地面、结果句照合同，工地卡消失、工地页关闭。</summary>
    [Test]
    public void DemolishButton_ReturnsMaterials_ClosesPage()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        var site = Place("shelter");
        Assert.That(E.InvestSite(S, site, "wood", 2).Ok, Is.True);
        G.OpenSite(site);
        var cut = Ctx.RenderComponent<GameScreen>();
        var btn = cut.Find("[data-pt=site-demolish]");
        Assert.That(btn.TextContent, Is.EqualTo(Copy("demolish")));
        btn.Click();
        Assert.That(S.Items.Where(i => i.ItemId == "wood").Select(i => (i.Owner, i.Count)), Is.EqualTo(new[] { ("camp", 2) }));
        Assert.That(S.Log[^1].Text, Is.EqualTo(Fill(Copy("demolishedWithMaterials"), ("设施名", "遮蔽棚"), ("地点", E.ZoneName(S, "camp")), ("物品清单", "木材×2"))));
        Assert.That(G.Panel, Is.Null);
        Assert.That(cut.FindAll("[data-pt=site-card]"), Is.Empty);
    }

    // ───────────── Q1014、Q1015：设施建造“放置工地” ─────────────

    /// <summary>
    /// B57-Q1014-01、B57-Q1015-01①：手工制作“设施建造”里配方的本次制作区只有“放置工地”——点了新增一张灰卡（不跳入工地页）；
    /// 同类受限工地已存在时键置灰并写“这里已有{设施名}工地。”。配对：野外火堆已有一处时仍可再放（第二张灰卡）。
    /// </summary>
    [Test]
    public void CraftPlaceButton_AddsGreyCard_DuplicateBlocked_WildFireRepeatable()
    {
        CleanCamp();
        G.OpenHandCraft("shelter");
        var cut = Ctx.RenderComponent<GameScreen>();
        var place = cut.Find("[data-pt=site-place]");
        Assert.That(Own(place), Is.EqualTo(Copy("place")));
        Assert.That(cut.FindAll("[data-pt=craft-start]"), Is.Empty, "没有直接开工键（Q988 删旧说法同源）");
        place.Click();
        Assert.That(E.SitesHere(S).Select(v => v.RecipeId), Is.EqualTo(new[] { "shelter" }));
        Assert.That(G.Panel, Is.EqualTo("craft"), "不跳入工地页（Q1014）");
        cut.Render();
        Assert.That(cut.Find("[data-pt=site-place]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=site-place-go] [data-pt=craft-why]").TextContent, Is.EqualTo(Fill(Q1012("snippets.duplicateSite"), ("设施名", "遮蔽棚"))));

        G.OpenPanel(null);
        AtField();
        G.OpenHandCraft("wild_fixed_fire");
        cut.Render();
        cut.Find("[data-pt=site-place]").Click();
        cut.Render();
        Assert.That(cut.Find("[data-pt=site-place]").HasAttribute("disabled"), Is.False, "野外火堆已有一处仍可再放（Q981／Q1014）");
        cut.Find("[data-pt=site-place]").Click();
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=site-card]").Select(c => c.QuerySelector(".k2-name")!.TextContent), Is.EqualTo(new[] { "火堆", "火堆" }), "两张同名灰卡照列（Q1013）");
    }

    // ───────────── Q983：拖材料候选导航 ─────────────

    /// <summary>
    /// B57-Q983-01：拖材料候选里点现场建造配方——当前区只有一处该配方工地直接打开它；多处先列出由玩家选，点哪一行开哪一处；零处沿配方入口（选中配方，可放置工地）。
    /// </summary>
    [Test]
    public void CandidateRow_OneSiteDirect_MultiplePick_NoneRecipe()
    {
        AtField();
        G.OpenHandCraft("wild_fixed_fire");
        G.CraftCandidates = new List<RecipeCandidate> { new() { RecipeId = "wild_fixed_fire" } };
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.Find(".recipe-list [data-recipe=wild_fixed_fire]").Click();
        Assert.That((G.Panel, G.CraftRecipe), Is.EqualTo(("craft", "wild_fixed_fire")), "零处：沿配方入口");
        Assert.That(cut.FindAll("[data-pt=site-place]"), Has.Count.EqualTo(1));

        var a = Place("wild_fixed_fire");
        cut.Render();
        cut.Find(".recipe-list [data-recipe=wild_fixed_fire]").Click();
        Assert.That((G.Panel, G.SiteAt), Is.EqualTo((GameSession.SitePanel, (int?)a)), "一处：直接打开");

        G.OpenPanel(null);
        var b = Place("wild_fixed_fire");
        G.OpenHandCraft("wild_fixed_fire");
        G.CraftCandidates = new List<RecipeCandidate> { new() { RecipeId = "wild_fixed_fire" } };
        G.Notify();
        cut.Render();
        cut.Find(".recipe-list [data-recipe=wild_fixed_fire]").Click();
        Assert.That(G.Panel, Is.EqualTo("craft"), "多处：先选");
        var rows = cut.FindAll("[data-pt=site-pick-row]");
        Assert.That(rows.Select(r => r.GetAttribute("data-site")), Is.EqualTo(new[] { $"{a}", $"{b}" }));
        rows[1].Click();
        Assert.That((G.Panel, G.SiteAt), Is.EqualTo((GameSession.SitePanel, (int?)b)), "打开所选那一处");
    }

    // ───────────── M1227 试玩修复 ─────────────

    /// <summary>
    /// 试玩修复 1（M1226 报告；B57-Q983-01「多处先列出由玩家选」）：配方列表里原先选着别的配方、列表已滚开时，点多处工地的候选——
    /// 中间详情同时换成这条配方（不留旧选项），选择列表渲染后交给浏览器滚进视野（survival.revealQuery，选择器就是列表本身）。
    /// 配对：一处时直接开工地页，不触发列表定位。
    /// </summary>
    [Test]
    public void SitePick_SelectsRecipe_AndRevealsList()
    {
        AtField();
        var a = Place("wild_fixed_fire");
        var b = Place("wild_fixed_fire");
        G.OpenHandCraft("knife");
        G.CraftCandidates = new List<RecipeCandidate> { new() { RecipeId = "knife" }, new() { RecipeId = "wild_fixed_fire" } };
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();
        Assert.That(G.CraftRecipe, Is.EqualTo("knife"), "起点：中间详情是别的配方");
        Assert.That(Reveals(), Is.Empty, "起点：还没定位过");
        cut.Find(".recipe-list [data-recipe=wild_fixed_fire]").Click();
        Assert.That(G.Panel, Is.EqualTo("craft"), "多处：先选");
        Assert.That(G.CraftRecipe, Is.EqualTo("wild_fixed_fire"), "中间详情换成这条配方");
        Assert.That(cut.FindAll("[data-pt=site-pick-row]").Select(r => r.GetAttribute("data-site")), Is.EqualTo(new[] { $"{a}", $"{b}" }));
        Assert.That(Reveals(), Is.EqualTo(new[] { "[data-pt=site-pick]" }), "列表滚进视野（一次）");
        cut.Render();
        Assert.That(Reveals(), Has.Count.EqualTo(1), "之后的重绘不再抢滚动");
    }

    private List<string?> Reveals() =>
        Ctx.JSInterop.Invocations.Where(i => i.Identifier == "survival.revealQuery").Select(i => (string?)i.Arguments[0]).ToList();

    /// <summary>
    /// 试玩修复 2（M1226 报告；Esc 只关最上一层）：工地页开着数量窗时 Esc 归数量窗（EscOwner.SiteQty）——只收数量窗，工地页留着；再按 Esc 才关工地页。
    /// 取消键旁的 Esc 提示跟着归属走：数量窗开着时在“取消”上，不在“关闭”上。
    /// </summary>
    [Test]
    public void Esc_WithQtyOpen_ClosesQtyOnly()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 3, ItemInstance.Carried);
        var site = Place("shelter");
        G.OpenSite(site);
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.Find("[data-pt=site-invest][data-item=wood]").Click();
        Assert.That(G.EscOwner, Is.EqualTo(EscOwner.SiteQty));
        Assert.That(cut.FindAll("[data-pt=site-qty-cancel] .kc"), Has.Count.EqualTo(1), "Esc 提示在“取消”上");
        Assert.That(cut.FindAll("[data-pt=site-close] .kc"), Is.Empty);
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That(cut.FindAll("[data-pt=site-qty]"), Is.Empty, "数量窗收起");
        Assert.That((G.Panel, G.SiteAt), Is.EqualTo((GameSession.SitePanel, (int?)site)), "工地页还在");
        Assert.That(MatLines(cut), Is.EqualTo(new[] { "木材 0/4", "植物纤维 0/4" }), "取消不投");
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That(G.Panel, Is.Null, "再按才关工地页");
    }

    /// <summary>
    /// 试玩修复 3（M1226 报告；S14 Q660 情境表，同拖放数量框）：数量窗打开后焦点放进窗内（survival.focusQuery 指向数量窗，同一次打开只放一次），
    /// 不在输入框时空格／Enter 都确认——确认键 aria-keyshortcuts “Space Enter”、键帽「[空格]」；正在编辑数量时只 Enter（“Enter”），键帽隐藏；离开输入框恢复。
    /// </summary>
    [Test]
    public void QtyWindow_FocusInside_KeyHintMatchesKeys()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 3, ItemInstance.Carried);
        var site = Place("shelter");
        G.OpenSite(site);
        var cut = Ctx.RenderComponent<GameScreen>();
        int Focus() => Ctx.JSInterop.Invocations.Count(i => i.Identifier == "survival.focusQuery" && (string?)i.Arguments[0] == "[data-pt=site-qty]");
        Assert.That(Focus(), Is.EqualTo(0), "起点：数量窗没开");
        cut.Find("[data-pt=site-invest][data-item=wood]").Click();
        Assert.That(Focus(), Is.EqualTo(1), "打开即把焦点放进数量窗");
        var ok = cut.Find("[data-pt=site-qty-ok]");
        Assert.That(ok.GetAttribute("aria-keyshortcuts"), Is.EqualTo("Space Enter"));
        Assert.That(ok.QuerySelector(".kc-hint")!.TextContent, Is.EqualTo("[空格]"), "S14 Q705 可见提示「[空格]」");
        Assert.That(cut.Find("[data-pt=site-qty]").HasAttribute("data-enter-scope"), Is.True, "空格／Enter 走窗内唯一确认");
        cut.Find("[data-pt=site-qty-input]").Focus();
        ok = cut.Find("[data-pt=site-qty-ok]");
        Assert.That(ok.GetAttribute("aria-keyshortcuts"), Is.EqualTo("Enter"), "编辑数量时空格归输入框");
        Assert.That(ok.QuerySelectorAll(".kc-hint"), Is.Empty, "编辑中提示隐藏（Q705）");
        cut.Find("[data-pt=site-qty-input]").Blur();
        Assert.That(cut.Find("[data-pt=site-qty-ok]").GetAttribute("aria-keyshortcuts"), Is.EqualTo("Space Enter"));
        cut.Find("[data-pt=site-qty-input]").Input("2");
        Assert.That(Focus(), Is.EqualTo(1), "同一次打开不重复抢焦点");
    }

    // ───────────── Q987：拖放 ─────────────

    /// <summary>
    /// B57-Q987-01：拖卡到灰工地卡——配方不需要的物品是静默落点（不高亮、不提示），合法材料可投且可 Shift 选量；普通松手投 1 份。
    /// </summary>
    [Test]
    public void DragToSiteCard_QuietForUnneeded_DefaultOne()
    {
        CleanCamp();
        var wood = E.CreateItems(S, "wood", 3, ItemInstance.Carried).Single();
        var stone = E.CreateItems(S, "stone", 2, ItemInstance.Carried).Single();
        var site = Place("shelter");
        var dc = new DragController(G);
        var key = $"site:{site}";
        var map = JObject.Parse(dc.DragBegin($"card:{ItemInstance.Carried}|stone|{stone.InstanceId}", new[] { key }));
        Assert.That(((bool)map[key]!["ok"]!, (string)map[key]!["kind"]!), Is.EqualTo((false, "quiet")), "不需要的物品：静默");
        map = JObject.Parse(dc.DragBegin($"card:{ItemInstance.Carried}|wood|{wood.InstanceId}", new[] { key }));
        Assert.That(((bool)map[key]!["ok"]!, (bool)map[key]!["qty"]!), Is.EqualTo((true, true)), "合法材料：可投、Shift 可选量");
        var r = JObject.Parse(dc.DragDrop($"card:{ItemInstance.Carried}|wood|{wood.InstanceId}", key, 0, false));
        Assert.That((bool)r["ok"]!, Is.True);
        Assert.That(E.SiteViewHere(S, site)!.Materials[0].Line, Is.EqualTo("木材 1/4"), "普通松手 1 份");
        Assert.That(S.Items.Where(i => i.ItemId == "stone").Sum(i => i.Count), Is.EqualTo(2), "被拒不扣");

        // Shift 松手：数量窗标题“投入材料 · 木材”、上限 min(缺口3, 这张卡2)＝2、确认键“确认{数量}”
        var q = Ctx.RenderComponent<DropQuantity>();
        dc.DragBegin($"card:{ItemInstance.Carried}|wood|{wood.InstanceId}", new[] { key });   // 新一次拖拽（新请求号）
        r = JObject.Parse(dc.DragDrop($"card:{ItemInstance.Carried}|wood|{wood.InstanceId}", key, 0, true));
        Assert.That((bool)r["ok"]!, Is.True);
        q.Render();
        Assert.That(q.Find(".dq-head").TextContent, Is.EqualTo(Fill(Copy("quantityTitle"), ("物名", "木材"))));
        Assert.That(G.PendingDrop!.MaxQuantity, Is.EqualTo(2));
        Assert.That(q.Find(".small.muted").TextContent, Is.EqualTo("最多 2"), "M1227 顺手：小字不重复标题里的「投入材料」，只留上限");
        Assert.That(Own(q.Find("button.primary")), Is.EqualTo(Fill(Copy("quantityConfirm"), ("数量", 1))));
        q.Find("input").Input("2");
        q.Find("button.primary").Click();
        Assert.That(E.SiteViewHere(S, site)!.Materials[0].Line, Is.EqualTo("木材 3/4"));
    }

    // ───────────── Q935-11、Q989：未完工安全屋 ─────────────

    /// <summary>
    /// B35A1S-Q935-11、B57-Q989-01：未完工安全屋是灰工地卡“安全屋”（只开工地页），不出安全屋卡（无屋内、柜子）；进入仍拒原句“安全屋还在施工，完工后才能进入”。
    /// </summary>
    [Test]
    public void UnfinishedSafehouse_GreySiteOnly_DoorKeepsOriginalText()
    {
        E.DebugSafehouseSite(S);
        var site = Place("safehouse_base");
        var cut = Ctx.RenderComponent<GameScreen>();
        Assert.That(Card(cut, site).QuerySelector(".k2-name")!.TextContent, Is.EqualTo(Q1012("buildingDisplayNames.safehouse_base")));
        Assert.That(cut.FindAll(".sh-card"), Is.Empty, "不出安全屋卡");
        Assert.That(E.EnterSafehouse(S).Reason, Is.EqualTo("安全屋还在施工，完工后才能进入"));
        Card(cut, site).Click();
        Assert.That(G.Panel, Is.EqualTo(GameSession.SitePanel));
        Assert.That(cut.Find("[data-pt=site-title]").TextContent, Is.EqualTo("安全屋工地"));
    }

    // ───────────── Q984：暂停层不写施工退出预告 ─────────────

    /// <summary>
    /// B57-Q984-01：工地施工暂停时，暂停弹窗不写“退出：……”施工预告（退出只停工，工地、材料、进度保留）；配对：普通制作暂停仍写“退出：预留材料返还当前地面。”。
    /// 起点直接把在办行动标成暂停（同 B60aPauseResumeUiTests 起点写法）。
    /// </summary>
    [Test]
    public void PauseLayer_SiteBuild_NoExitHint_CraftKeepsIt()
    {
        CleanCamp();
        E.CreateItems(S, "wood", 4, ItemInstance.Carried);
        E.CreateItems(S, "fiber", 4, ItemInstance.Carried);
        var site = Place("shelter");
        Assert.That(E.InvestSite(S, site, "wood", 4).Ok && E.InvestSite(S, site, "fiber", 4).Ok, Is.True);
        Assert.That(E.Start(S, ActionRequest.BuildSite("shelter", site)).Ok, Is.True);
        E.Advance(S);
        S.Main!.Status = ActionStatus.Paused;
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();
        Assert.That(cut.Find("[data-pt=pause-dialog]").TextContent, Does.Not.Contain("退出："));

        Assert.That(E.Cancel(S).Ok, Is.True);
        E.CreateItems(S, "stone", 2, S.Ground);
        E.CreateItems(S, "fiber", 2, S.Ground);
        var knife = E.Start(S, ActionRequest.Craft("knife"));
        Assert.That(knife.Ok, Is.True, "配对：普通制作 " + knife.Reason);
        E.Advance(S);
        S.Main!.Status = ActionStatus.Paused;
        G.Notify();
        cut.Render();
        Assert.That(cut.Find("[data-pt=pause-dialog]").TextContent, Does.Contain("退出：预留材料返还当前地面。"));
    }

    // ───────────── Q988：系统说明 ─────────────

    /// <summary>
    /// B57-Q988-01：系统说明删去建造从配方直接开始的旧讲法（“制作和建造在‘本次制作’区”→“制作在‘本次制作’区”），退出返料句限定为制作；
    /// 同步撤 Q981 的“区域火源唯一”。
    /// </summary>
    [Test]
    public void Help_Q988_MinimalEdits()
    {
        var help = string.Join("|", new[] { ("camp", "craft"), ("camp", "build"), ("basics", "nearby") }
            .SelectMany(x => HelpCatalog.Entry(x.Item1, x.Item2)?.Paragraphs(E, S) ?? Array.Empty<string>()));
        Assert.That(help, Does.Contain("营地可以建遮蔽棚"), "起点核对：读到三条帮助");
        Assert.That(help, Does.Not.Contain("制作和建造在‘本次制作’区"));
        Assert.That(help, Does.Contain("制作在‘本次制作’区点对应开工按钮；"));
        Assert.That(help, Does.Contain("制作中途退出：材料全部返还当前地面"));
        Assert.That(help, Does.Not.Contain("区域火源唯一"));
    }
}
