using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B35a2b 同伴补料网页壳（S14 文首 2026-11-13 Q596、2026-11-15 Q794／Q800、2026-11-17 Q939 C、2026-11-18 Q991／Q993／Q994、
/// 2026-11-19 Q1016／Q1019）。起点用内核 DebugRecruit／CreateItems 造（林昭同行、东西放在她随身）；之后点真实复选框、开工／投料／放入按钮。
/// 复选框与分组标题、分配句、修补包提示从合同读（b35a2-primary-q938-q939 copy.checkbox、b35a2-q993-q995 snippets、b35a2-q1017-q1019 snippets、
/// b35a2b-q1016 siteInput.consentLabel）；“同伴可用{数量}”合同未收录，照 S14 Q596 正文写字面量。配方数值来自发布配置（绳索 植物纤维3；遮蔽棚 木材4 植物纤维4；肉干 生肉1＋盐1）。
/// </summary>
public class B35a2bCompanionSupplyUiTests : WebTestBase
{
    private const string Lin = "npc_lin_zhao";
    private static string Bag => ItemInstance.CarriedOwner(Lin);

    private static string Q939(string path) => Contract.Text("b35a2-primary-q938-q939.json", path);
    private static string Q993(string path) => Contract.Text("b35a2-q993-q995-companion-fuel-copy.json", path);
    private static string Q1019(string path) => Contract.Text("b35a2-q1017-q1019-fuel-companion-copy.json", path);
    private static string Q1016(string path) => Contract.Text("b35a2b-q1016-site-companion-supply.json", path);

    private static string Fill(string template, params (string Key, object Value)[] xs) =>
        xs.Aggregate(template, (t, x) => t.Replace("{" + x.Key + "}", x.Value.ToString()));

    private string LinName => E.ActorDisplayName(S, Lin);

    private int Count(string item, string owner) => S.Items.Where(i => i.ItemId == item && i.Owner == owner).Sum(i => i.Count);

    /// <summary>林昭入队同行（招募前置旗标同 B56 样板），清掉测试用到的物品。</summary>
    private void WithLin()
    {
        S.Progress.Flags.Add("hub_registered");
        S.Progress.Flags.Add("church_route_record");
        S.Progress.Flags.Add("academy_safety_record");
        E.DebugRecruit(S, Lin);
        Assert.That(E.CompanionSuppliers(S), Is.EqualTo(new[] { Lin }), "起点：林昭同行");
        S.Items.RemoveAll(i => i.ItemId is "fiber" or "wood" or "raw_meat" or "salt" || i.ItemId.StartsWith("field_patch"));
        G.Notify();
    }

    private static IElement Box(IRenderedFragment cut) => cut.Find("[data-pt=co-supply]");
    private static IElement Check(IRenderedFragment cut) => cut.Find("[data-pt=co-supply-check]");
    private static bool Checked(IRenderedFragment cut) => Check(cut).HasAttribute("checked");

    private bool PrefWritten(string value) =>
        Ctx.JSInterop.Invocations.Any(i => i.Identifier == "survival.prefSet" && (string?)i.Arguments[0] == GameSession.CompanionSupplyPrefKey && (string?)i.Arguments[1] == value);

    private IRenderedComponent<CraftOverlay> OpenRope()
    {
        G.OpenHandCraft("make_rope");
        Assert.That(G.CraftRecipe, Is.EqualTo("make_rope"));
        return Ctx.RenderComponent<CraftOverlay>();
    }

    private static IElement FiberRow(IRenderedFragment cut) => cut.Find(".mat-row");

    // ───────────── Q596 手工配方 ─────────────

    /// <summary>
    /// Q596-A01／A03（网页壳）：绳索需植物纤维3，随身1、林昭2——材料表标题“所需材料”下方、材料格上方出复选框，文字同合同；首次未勾选：
    /// 主数量“1/3”、无“同伴可用”、无分配句、开工置灰。勾选：写本机偏好“1”，主数量“3/3”、现有行补“同伴可用2”、分配句“取用{林昭}的植物纤维×2”、可开工；
    /// 只更新预估不转物（林昭仍有2）。点开工：同伴那份被用掉（林昭随身0）。配对：取消勾选回“1/3”、分配句消失、写偏好“0”。
    /// </summary>
    [Test]
    public async Task Craft_CheckboxAboveMats_ToggleUpdatesPreview_StartUsesCompanionShortfall()
    {
        WithLin();
        E.CreateItems(S, "fiber", 1, ItemInstance.Carried);
        E.CreateItems(S, "fiber", 2, Bag);
        var cut = OpenRope();

        var box = Box(cut);
        Assert.That(box.TextContent.Trim(), Is.EqualTo(Q939("copy.checkbox")));
        Assert.That(cut.Find("[data-pt=craft-mats-head]").NextElementSibling!.GetAttribute("data-pt"), Is.EqualTo("co-supply"), "复选框紧接“所需材料”、在材料格上方");
        Assert.That(Checked(cut), Is.False, "首次无本机偏好默认不勾选");
        Assert.That(FiberRow(cut).QuerySelector(".ir-qty")!.TextContent, Is.EqualTo("1/3"));
        Assert.That(FiberRow(cut).QuerySelector(".ir-status")!.TextContent, Does.Not.Contain("同伴可用"));
        Assert.That(cut.FindAll("[data-pt=craft-co-take]"), Is.Empty);
        Assert.That(cut.Find("[data-pt=craft-start]").HasAttribute("disabled"), Is.True, "未勾选缺料不能开工");

        Check(cut).Change(true);
        Assert.That(PrefWritten("1"), Is.True, "勾选写本机长期偏好");
        Assert.That(Checked(cut), Is.True);
        Assert.That(FiberRow(cut).QuerySelector(".ir-qty")!.TextContent, Is.EqualTo("3/3"), "可选数加同伴可用");
        Assert.That(FiberRow(cut).QuerySelector(".ir-status")!.TextContent, Does.EndWith(" · 同伴可用2"), "S14 Q596“同伴可用{数量}”");
        Assert.That(cut.FindAll("[data-pt=craft-co-take]").Select(x => x.TextContent),
            Is.EqualTo(new[] { Fill(Q993("snippets.companionSupply"), ("姓名", LinName), ("材料名", "植物纤维"), ("数量", 2)) }));
        Assert.That(Count("fiber", Bag), Is.EqualTo(2), "勾选只更新预估，不转物");
        var start = cut.Find("[data-pt=craft-start]");
        Assert.That(start.HasAttribute("disabled"), Is.False, "同伴补齐后可开工");

        Check(cut).Change(false);
        Assert.That(PrefWritten("0"), Is.True, "取消也写偏好");
        Assert.That(FiberRow(cut).QuerySelector(".ir-qty")!.TextContent, Is.EqualTo("1/3"), "配对：取消后不计同伴");
        Assert.That(cut.FindAll("[data-pt=craft-co-take]"), Is.Empty);
        Assert.That(cut.Find("[data-pt=craft-start]").HasAttribute("disabled"), Is.True);

        Check(cut).Change(true);
        await cut.InvokeAsync(() => cut.Find("[data-pt=craft-start]").ClickAsync(new MouseEventArgs()));
        Assert.That(Count("fiber", Bag), Is.EqualTo(0), "开工按所见分配取林昭的2");
        Assert.That(S.Items.Where(i => i.ItemId == "fiber" && i.IsCarried).Sum(i => i.Count), Is.EqualTo(0), "本人那份先用");
    }

    /// <summary>
    /// Q596-A01（网页壳）：同伴补不齐全部缺口（林昭只有1、缺2）不出复选框；配对：林昭再多1份（补得齐）就出现。
    /// </summary>
    [Test]
    public void Craft_NoCheckbox_WhenCompanionsCannotCoverAll()
    {
        WithLin();
        E.CreateItems(S, "fiber", 1, ItemInstance.Carried);
        var lin = E.CreateItems(S, "fiber", 1, Bag).Single();
        var cut = OpenRope();
        Assert.That(cut.FindAll("[data-pt=co-supply]"), Is.Empty, "补不齐不显示");

        lin.Count = 2;
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=co-supply]"), Has.Count.EqualTo(1), "配对：补得齐就显示");
    }

    /// <summary>
    /// Q596“用户主动勾选／取消后作为本机长期UI偏好保存，重开窗口……仍沿用……所有相关工作区共用此偏好”：本机存储里已是“1”时，
    /// 打开制作页复选框直接是勾选、分配句直接列出（不用再点）；同一偏好在工地页复选框也是勾选。
    /// </summary>
    [Test]
    public void Pref_RestoredFromLocalStore_SharedByEntries()
    {
        Ctx.JSInterop.Setup<string?>("survival.prefGet", GameSession.CompanionSupplyPrefKey).SetResult("1");
        WithLin();
        E.CreateItems(S, "fiber", 1, ItemInstance.Carried);
        E.CreateItems(S, "fiber", 2, Bag);
        var cut = OpenRope();
        Assert.That(Checked(cut), Is.True, "沿用本机偏好");
        Assert.That(cut.FindAll("[data-pt=craft-co-take]"), Has.Count.EqualTo(1));
        cut.Dispose();

        E.CreateItems(S, "wood", 1, Bag);
        var site = E.PlaceSite(S, "shelter");
        Assert.That(site.Ok, Is.True, site.Reason);
        G.OpenSite(site.ActionId!.Value);
        var screen = Ctx.RenderComponent<GameScreen>();
        Assert.That(Checked(screen), Is.True, "工地页共用同一偏好");
    }

    // ───────────── Q1019 现场修补 ─────────────

    /// <summary>
    /// Q1019 A（网页壳）：选包区提示换合同逐字稿；本人与地面没有可用修补包、林昭有——出复选框，未勾选不列林昭的包；
    /// 勾选后林昭的包排在后面，位置小字“{林昭}的随身物品”（合同 companionPatchKitLocation）。
    /// 配对：地面放一包本人可用的，复选框与林昭的包都不出。
    /// </summary>
    [Test]
    public void FieldPatch_CompanionPacks_OnlyWhenNoOwnPack()
    {
        WithLin();
        E.DebugLearnAllKnowledge(S);
        var tool = E.CreateItems(S, "machete", 1, ItemInstance.Carried).Single();
        tool.Quality = "white";
        tool.Durability = tool.MaxDurability!.Value * 0.2;
        E.CreateItems(S, "field_patch", 2, Bag);
        G.OpenHandCraft(GameEngine.FieldPatchRepairId);
        G.CraftTarget = tool.InstanceId;
        var cut = Ctx.RenderComponent<CraftOverlay>();

        Assert.That(cut.Find("[data-pt=patch-hint]").TextContent, Is.EqualTo(Q1019("snippets.selectPatchKitHint")));
        Assert.That(Box(cut).TextContent.Trim(), Is.EqualTo(Q939("copy.checkbox")));
        Assert.That(cut.FindAll("[data-pt=patch-where]"), Is.Empty, "未勾选不列同伴的包");

        Check(cut).Change(true);
        Assert.That(cut.FindAll("[data-pt=patch-where]").Select(x => x.TextContent),
            Has.One.StartsWith(Fill(Q1019("snippets.companionPatchKitLocation"), ("姓名", LinName)) + " · "));

        E.CreateItems(S, "field_patch", 1, S.Ground);
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=co-supply]"), Is.Empty, "配对：本人／地面有可用包不出复选框");
        Assert.That(cut.FindAll("[data-pt=patch-where]").Select(x => x.TextContent), Has.None.Contains(LinName), "也不列同伴的包");
    }

    // ───────────── Q1016 工地 ─────────────

    /// <summary>
    /// Q1016-01（网页壳）：遮蔽棚木材缺4，随身1、林昭2——工地材料列表上方出复选框（文字同合同 consentLabel）；未勾选投入上限“最多1”，
    /// 勾选后材料行补“同伴可用2”、“最多3”，填3时数量窗写“取用{林昭}的木材×2”（填1不写）；确认：林昭随身0、行写“木材 3/4”。
    /// </summary>
    [Test]
    public void Site_CheckboxAboveMaterials_RaisesMax_InvestTakesCompanion()
    {
        WithLin();
        E.CreateItems(S, "wood", 1, ItemInstance.Carried);
        E.CreateItems(S, "wood", 2, Bag);
        var site = E.PlaceSite(S, "shelter");
        Assert.That(site.Ok, Is.True, site.Reason);
        G.OpenSite(site.ActionId!.Value);
        var cut = Ctx.RenderComponent<GameScreen>();

        var box = Box(cut);
        Assert.That(box.TextContent.Trim(), Is.EqualTo(Q1016("siteInput.consentLabel")));
        Assert.That(box.NextElementSibling!.ClassList, Does.Contain("site-mats"), "在工地材料列表上方");
        Assert.That(cut.FindAll("[data-pt=site-mat-co]"), Is.Empty, "未勾选材料行不补同伴可用");
        cut.Find("[data-pt=site-invest][data-item=wood]").Click();
        Assert.That(cut.Find("[data-pt=site-qty-max]").TextContent, Is.EqualTo("最多1"), "未勾选只计本人");
        Assert.That(cut.FindAll("[data-pt=site-qty-co-take]"), Is.Empty);

        Check(cut).Change(true);
        // B35a2b 试玩修复（S14 Q596“勾选时材料行补充‘同伴可用{数量}’，本次实际分配分句‘取用{姓名}的{材料名}×{数量}’……不混称本人随身”；Q1016 按 Q596）
        Assert.That(cut.FindAll("[data-pt=site-mat][data-item=wood] [data-pt=site-mat-co]").Select(x => x.TextContent), Is.EqualTo(new[] { "同伴可用2" }));
        Assert.That(cut.FindAll("[data-pt=site-mat][data-item=fiber] [data-pt=site-mat-co]"), Is.Empty, "林昭没有纤维");
        Assert.That(cut.Find("[data-pt=site-qty-max]").TextContent, Is.EqualTo("最多3"), "勾选后加同伴");
        Assert.That(cut.FindAll("[data-pt=site-qty-co-take]"), Is.Empty, "投1份只用本人随身");
        cut.Find("[data-pt=site-qty-input]").Input("3");
        Assert.That(cut.FindAll("[data-pt=site-qty-co-take]").Select(x => x.TextContent),
            Is.EqualTo(new[] { Fill(Q993("snippets.companionSupply"), ("姓名", LinName), ("材料名", "木材"), ("数量", 2)) }), "同伴补的2份");
        cut.Find("[data-pt=site-qty-ok]").Click();
        Assert.That(cut.FindAll("[data-pt=site-mat-line]").Select(x => x.TextContent), Has.Member("木材 3/4"));
        Assert.That(Count("wood", Bag), Is.EqualTo(0));
    }

    /// <summary>
    /// B35a2b 试玩修复（S14 Q596“勾选时材料行补充‘同伴可用{数量}’”，Q1016 只看尚缺材料）：木材已投满、林昭还有木材1与纤维1——
    /// 勾选后只有尚缺的纤维行写“同伴可用1”，已满的木材行不写。
    /// </summary>
    [Test]
    public void Site_CompanionAvail_OnlyOnShortRows()
    {
        WithLin();
        E.CreateItems(S, "wood", 4, ItemInstance.Carried);
        E.CreateItems(S, "wood", 1, Bag);
        E.CreateItems(S, "fiber", 1, Bag);
        var site = E.PlaceSite(S, "shelter");
        Assert.That(site.Ok, Is.True, site.Reason);
        Assert.That(E.InvestSite(S, site.ActionId!.Value, "wood", 4).Ok, Is.True);
        G.OpenSite(site.ActionId!.Value);
        var cut = Ctx.RenderComponent<GameScreen>();
        Check(cut).Change(true);
        Assert.That(cut.FindAll("[data-pt=site-mat][data-item=wood] [data-pt=site-mat-co]"), Is.Empty, "木材已满");
        Assert.That(cut.FindAll("[data-pt=site-mat][data-item=fiber] [data-pt=site-mat-co]").Select(x => x.TextContent), Is.EqualTo(new[] { "同伴可用1" }));
    }

    // ───────────── Q794／Q800 晾架 ─────────────

    /// <summary>
    /// Q794／Q800（网页壳）：肉干需生肉1＋盐1，盐在随身、生肉只在林昭——肉干行出复选框，未勾选写缺料、无分配句；
    /// 勾选：来源小片含“{林昭}×1 · 保质到…”、下列“取用{林昭}的生肉×1”；点“投料…”→“确认投料”：林昭的生肉迁入晾制位。
    /// </summary>
    [Test]
    public void Drying_CompanionChip_TakeText_Load()
    {
        WithLin();
        E.DebugBuildAllWorkshops(S);
        E.DebugLearnAllKnowledge(S);
        S.Skills["cooking"].Level = 5;
        E.CreateItems(S, "salt", 1, ItemInstance.Carried);
        var meat = E.CreateItems(S, "raw_meat", 1, Bag).Single();
        var cut = Ctx.RenderComponent<DryingOverlay>();

        IElement Row() => cut.Find("[data-dry-recipe=dry_meat]");
        Assert.That(Row().QuerySelector("[data-pt=co-supply]"), Is.Not.Null, "肉干行出复选框");
        Assert.That(Row().QuerySelector(".warn-text")!.TextContent, Does.StartWith("缺少生肉"));
        Assert.That(Row().QuerySelectorAll("[data-pt=dry-co-take]"), Is.Empty);

        Check(cut).Change(true);
        Assert.That(Row().QuerySelectorAll(".dry-src").Select(x => x.TextContent), Has.One.EqualTo($"{LinName}×1 · 新鲜度100%"), "S14 Q800 同伴批小片");   // B58 改期望（S06 Q1000／B53B-Q1000-01：新增有期限批次显示新鲜度100%；刚生成的生肉）：原 StartsWith「{姓名}×1 · 保质到」
        Assert.That(Row().QuerySelectorAll("[data-pt=dry-co-take]").Select(x => x.TextContent),
            Is.EqualTo(new[] { Fill(Q993("snippets.companionSupply"), ("姓名", LinName), ("材料名", "生肉"), ("数量", 1)) }));
        Row().QuerySelectorAll(".dry-btns button").Single(b => b.TextContent.StartsWith("投料")).Click();
        Row().QuerySelectorAll(".dry-btns button").Single(b => b.TextContent.StartsWith("确认投料")).Click();
        Assert.That(meat.Owner, Does.StartWith("drying:"), "同伴生肉迁入晾制位");
        Assert.That(Count("raw_meat", Bag), Is.EqualTo(0));
    }

    // ───────────── Q991／Q993 火堆直接放物 ─────────────

    /// <summary>
    /// Q991 A／Q993 A（网页壳，火堆加工菜单）：空加工位为目标、本人没有生肉、林昭有1——来源区上方出复选框；未勾选不列林昭分组；
    /// 勾选后在随身、地面之后出分组“{林昭}的随身物品”，那一行不可拖（无 data-drag）；点选后“放入”：林昭的生肉进加工位。
    /// </summary>
    [Test]
    public void FireMenu_CompanionGroup_PickAndPut()
    {
        WithLin();
        var fac = E.FacOf(S, S.Ground)!;
        fac.FireLit = true;
        fac.FuelMinutes = 240;
        var meat = E.CreateItems(S, "raw_meat", 1, Bag).Single();
        G.OpenFireMenu();
        G.FireMenuPickSlot(0);
        var cut = Ctx.RenderComponent<FireMenu>();

        Assert.That(cut.Find(".fm-src").QuerySelector("[data-pt=co-supply]"), Is.Not.Null, "来源区出复选框");
        Assert.That(cut.FindAll("[data-pt=fm-co-row]"), Is.Empty, "未勾选不列同伴");

        Check(cut).Change(true);
        var groupTitle = Fill(Q993("snippets.companionGroup"), ("姓名", LinName));
        var labels = cut.FindAll(".fm-src-label").Select(x => x.TextContent).ToList();
        Assert.That(labels.Last(), Is.EqualTo(groupTitle), "同伴分组排在随身、地面之后");
        var row = cut.Find("[data-pt=fm-co-row]");
        Assert.That(row.HasAttribute("data-drag"), Is.False, "同伴行不可拖（拖放仍只认本人／地面）");
        row.Click();
        var put = cut.Find(".fm-foot button.tbar-go");
        Assert.That(put.HasAttribute("disabled"), Is.False, put.GetAttribute("title"));
        put.Click();
        Assert.That(E.FireSlots(S, S.Ground)[0]?.InstanceId, Is.EqualTo(meat.InstanceId), "林昭的生肉进加工位1");
        Assert.That(Count("raw_meat", Bag), Is.EqualTo(0));
    }

    // ───────────── Q939 锅食谱 ─────────────

    /// <summary>
    /// Q939 C／Q994（网页壳，火堆加工菜单锅这一层；开发假设 A1）：锅里净水10份、地面谷物1、生肉只在林昭——锅页锅食谱上方出复选框，
    /// 未勾选“做{谷肉炖食}”置灰、无同伴分配行；勾选后可点，同页写“{食谱}：地面谷物×1、取用{林昭}的生肉×1”；点了林昭的生肉进锅。
    /// 配对：同一口锅在火堆菜单外（选卡浮窗的锅卡，不带复选框）即使偏好已勾选也不让同伴补缺。
    /// </summary>
    [Test]
    public void FireMenu_PotLayer_RecipeUsesCompanionShortfall()
    {
        WithLin();
        E.DebugLearnAllKnowledge(S);
        S.Skills["cooking"].Level = 5;
        S.Items.RemoveAll(i => i.ItemId is "grain" or "clean_water");
        var pot = S.Items.First(i => i.ItemId == "pot");
        E.DebugGive(S, "clean_water", 10, S.Ground);
        Assert.That(E.DoInstant(S, InstantRequest.FillPot(S.Items.First(i => i.ItemId == "clean_water" && i.Owner == S.Ground).InstanceId, pot.InstanceId, 10)).Ok, Is.True);
        if (pot.IsCarried) Assert.That(E.DoInstant(S, InstantRequest.Drop(pot.InstanceId, 1)).Ok, Is.True);
        Assert.That(E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId)).Ok, Is.True);
        var fac = E.FacOf(S, S.Ground)!;
        fac.FireLit = true;
        fac.FuelMinutes = 240;
        E.CreateItems(S, "grain", 1, S.Ground);
        var meat = E.CreateItems(S, "raw_meat", 1, Bag).Single();
        var stewName = E.PotRecipeOptions(S, pot, false).Single(o => o.ProcessId == "pot_stew").Name;
        G.OpenFireMenu();
        G.FireMenuPickSlot(E.FireSlots(S, S.Ground).ToList().FindIndex(x => x?.InstanceId == pot.InstanceId));
        Assert.That(G.FireMenuTarget(out _, out var target), Is.True);
        Assert.That(target?.InstanceId, Is.EqualTo(pot.InstanceId), "起点：目标是火堆里的锅");
        var cut = Ctx.RenderComponent<FireMenu>();

        IElement Stew() => cut.FindAll("[data-pot-recipes] button").Single(b => b.TextContent == "做" + stewName);
        Assert.That(cut.FindAll("[data-pt=co-supply]"), Has.Count.EqualTo(1), "锅页只一个复选框");
        Assert.That(Stew().HasAttribute("disabled"), Is.True, "未勾选缺生肉");
        Assert.That(cut.FindAll("[data-pt=pot-co-take]"), Is.Empty);

        Check(cut).Change(true);
        var take = Fill(Q993("snippets.companionSupply"), ("姓名", LinName), ("材料名", "生肉"), ("数量", 1));
        Assert.That(cut.FindAll("[data-pt=pot-co-take]").Select(x => x.TextContent), Is.EqualTo(new[] { $"{stewName}：地面谷物×1、{take}" }));
        Assert.That(Stew().HasAttribute("disabled"), Is.False);

        var card = Ctx.RenderComponent<PotCard>(p => p.Add(x => x.Pot, pot).Add(x => x.Expanded, true));
        Assert.That(card.FindAll("[data-pt=pot-co-take]"), Is.Empty, "配对：火堆菜单外的锅卡不让同伴补缺");
        Assert.That(card.FindAll("[data-pot-recipes] button").Single(b => b.TextContent == "做" + stewName).HasAttribute("disabled"), Is.True);
        card.Dispose();

        Stew().Click();
        Assert.That(meat.Owner, Is.EqualTo(ItemInstance.ContainerOwner(pot.InstanceId)), "林昭的生肉进锅");
        Assert.That(Count("raw_meat", Bag), Is.EqualTo(0));
    }

    // ───────────── Q939 木炭 ─────────────

    /// <summary>
    /// Q939 C（网页壳，木炭投料弹层）：一批需木材4，随身2、林昭2——弹层出复选框；勾选后“将取”逐条有“取用{林昭}的木材×2”。
    /// </summary>
    [Test]
    public void Charcoal_Pop_Checkbox_TakeLine()
    {
        WithLin();
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        E.CreateItems(S, "wood", 2, Bag);
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenFireMenu());
        cut.InvokeAsync(() => G.OpenPop("charcoal", S.Ground, "fc-charcoal"));
        Assert.That(G.Pop?.Kind, Is.EqualTo("charcoal"), "起点：投料盘开着");
        IElement Pop() => cut.Find(".apop.charcoal");
        Assert.That(Pop().QuerySelector("[data-pt=co-supply]")!.TextContent.Trim(), Is.EqualTo(Q939("copy.checkbox")));
        var take = Fill(Q993("snippets.companionSupply"), ("姓名", LinName), ("材料名", "木材"), ("数量", 2));
        Assert.That(Pop().TextContent, Does.Not.Contain(take), "未勾选不列同伴分配");

        Pop().QuerySelector("[data-pt=co-supply-check]")!.Change(true);
        Assert.That(Pop().TextContent, Does.Contain(take));
        Assert.That(Count("wood", Bag), Is.EqualTo(2), "勾选只更新预估");
    }

    // ───────────── 系统说明 ─────────────

    /// <summary>S14 Q596“系统说明新增”：制作说明条目末尾加这一段（Q1018 预览省提醒，系统说明仍写实际规则）。</summary>
    [Test]
    public void Help_CraftEntry_HasCompanionParagraph()
    {
        var paras = HelpCatalog.Topics.SelectMany(t => t.Entries).Select(x => x.Paragraphs(E, S).ToList()).Single(p => p.Contains(GameEngine.CompanionSupplyHelpText));
        Assert.That(paras.Last(), Does.StartWith("在手工制作或设施工作区，若同伴材料能补齐缺口，可勾选‘允许使用同伴的材料’。"));
    }
}
