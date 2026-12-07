using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B61a2b 净水片勾选、滤水器选择、处理中状态与「接出…」的网页壳（S10 B61a2 Q1107、Q1127、Q1128 B、Q1130 B、Q1131 A、Q1136 A、Q1137 A）。
/// 真实渲染手工制作工作区与物品详情，点真实控件，断玩家看到的文字与提交后的真实水量、批次。
/// 期望文字为 02 次要 A 暂用句（开发记录 B61a2b「暂用文案」）：「选择脏水容器」「{容器名}（{位置}） · 脏水{毫升}毫升」「已选{毫升}/{需}毫升」
/// 「用净水片（{分钟}分钟后变净水）」「脏水 {可凑}/{需}毫升」「（放片后{分钟}分钟，可做别的事）」「净水片处理中 · 还剩{分钟}分钟」「取消净化」
/// 「取消后水仍是脏水，净水片不退。」「选择滤水器」「滤水器：{名}（{位置}）」「脏水来源：{名}（{位置}） {毫升}毫升」「单只容器脏水{毫升}毫升」「空滤水器」
/// 「净水{毫升}毫升」「接出…」。数值来自发布配置：一批 2,000 毫升、20 分钟；水瓶 500 毫升、分量水壶 2,000 毫升。
/// </summary>
public class B61a2bWaterUiTests : WebTestBase
{
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";

    private void Fresh()
    {
        S.Items.RemoveAll(i => i.ItemId is "water_bottle" or "ration_canteen" or "pot" or "water_filter" or Clean or Dirty or "purification_tablet" or "filter_cartridge"
                               || i.Owner.StartsWith("pot:"));
        E.DebugLearnAllKnowledge(S);
        G.Notify();
    }

    private ItemInstance Make(string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(S, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private static Selection Tool(ItemInstance i) => new() { Kind = SelectionKind.Tool, Id = i.ItemId, Owner = i.Owner, InstanceId = i.InstanceId };

    private IRenderedComponent<CraftOverlay> Open(string recipe)
    {
        G.OpenHandCraft(recipe);
        Assert.That(G.CraftRecipe, Is.EqualTo(recipe), "起点：手工制作选中该配方");
        return Ctx.RenderComponent<CraftOverlay>();
    }

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<CraftOverlay> cut, ItemInstance c) => cut.Find($"[data-pt=tablet-row][data-container='{c.InstanceId}'] input");

    // ───────────── 净水片（Q1136 A） ─────────────

    /// <summary>
    /// Q1136 A：材料行「脏水 2000/2000毫升」，勾选层标题「选择脏水容器」、行「瓶装脏水（随身） · 脏水500毫升」（随身在前）；勾 3 只写「已选1500/2000毫升」、按钮置灰；
    /// 勾满 4 只「已选2000/2000毫升」、按钮「用净水片（20分钟后变净水）」可点，点了 0 分钟建批、耗 1 片、清掉勾选。
    /// </summary>
    [Test]
    public void Tablet_PickRows_ExactTotal_Confirm()
    {
        Fresh();
        E.CreateItems(S, "purification_tablet", 1, ItemInstance.Carried);
        var b = Enumerable.Range(0, 3).Select(_ => Make("water_bottle", ItemInstance.Carried, Dirty, 500)).ToList();
        b.Add(Make("water_bottle", S.Ground, Dirty, 500));
        var cut = Open("ex_tablet_water");
        Assert.That(cut.Find("[data-pt=tablet-mat] .ir-name").TextContent, Is.EqualTo("脏水 2000/2000毫升"));
        Assert.That(cut.Find("[data-pt=tablet-pick-title]").TextContent, Is.EqualTo("选择脏水容器"));
        var rows = cut.FindAll("[data-pt=tablet-row]");
        Assert.That(rows.Select(r => r.TextContent.Trim()), Is.EqualTo(new[] { "瓶装脏水（随身） · 脏水500毫升", "瓶装脏水（随身） · 脏水500毫升", "瓶装脏水（随身） · 脏水500毫升", "瓶装脏水（地面） · 脏水500毫升" }));
        foreach (var x in b.Take(3)) Row(cut, x).Change(true);
        Assert.That(cut.Find("[data-pt=tablet-picked]").TextContent, Is.EqualTo("已选1500/2000毫升"));
        Assert.That(cut.Find("[data-pt=tablet-confirm]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=craft-why]").TextContent, Is.EqualTo("所选脏水须正好2000毫升。"));
        Row(cut, b[3]).Change(true);
        Assert.That(cut.Find("[data-pt=tablet-picked]").TextContent, Is.EqualTo("已选2000/2000毫升"));
        var go = cut.Find("[data-pt=tablet-confirm]");
        Assert.That((go.FirstChild!.TextContent, go.HasAttribute("disabled")), Is.EqualTo(("用净水片（20分钟后变净水）", false)), "按钮文字（键帽另算）");
        var t0 = S.GameMinute;
        go.Click();
        Assert.That((S.GameMinute, S.PurifyBatches.Count, S.Items.Count(i => i.ItemId == "purification_tablet")), Is.EqualTo((t0, 1, 0)));
        Assert.That(S.PurifyBatches[0].ContainerIds, Is.EquivalentTo(b.Select(x => x.InstanceId)));
        Assert.That(cut.FindAll("[data-pt=tablet-row]"), Is.Empty, "处理中的容器不再可选");
    }

    /// <summary>Q1136 A：制作列表里净水片一行小字「（放片后20分钟，可做别的事）」；对照：滤芯一行仍写「20分钟」。</summary>
    [Test]
    public void Tablet_RecipeListLabel()
    {
        Fresh();
        var cut = Open("ex_tablet_water");
        Assert.That(cut.Find("[data-recipe=ex_tablet_water] small").TextContent, Does.StartWith("（放片后20分钟，可做别的事）"));
        Assert.That(cut.Find("[data-recipe=ex_cartridge_water] small").TextContent, Does.StartWith("20分钟"));
    }

    // ───────────── 处理中详情（Q1127） ─────────────

    /// <summary>
    /// Q1127：处理中的瓶详情写「净水片处理中 · 还剩20分钟」，有「取消净化」与说明「取消后水仍是脏水，净水片不退。」；点取消后批次撤下、状态行消失。
    /// 对照：没在处理的瓶没有这一块。
    /// </summary>
    [Test]
    public void Detail_PurifyStatus_Cancel()
    {
        Fresh();
        E.CreateItems(S, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make("ration_canteen", ItemInstance.Carried, Dirty, 2000);
        var other = Make("water_bottle", ItemInstance.Carried, Dirty, 300);
        G.Select(Tool(other));
        var cut0 = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut0.FindAll("[data-pt=purify-box]"), Is.Empty, "对照：没在处理");
        Assert.That(G.Instant(InstantRequest.UseTablet(new[] { jug.InstanceId })).Ok, Is.True);
        G.Select(Tool(jug));
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.Find("[data-pt=purify-status]").TextContent, Is.EqualTo("净水片处理中 · 还剩20分钟"));
        Assert.That(cut.Find("[data-pt=purify-cancel-hint]").TextContent, Is.EqualTo("取消后水仍是脏水，净水片不退。"));
        var cancel = cut.Find("[data-pt=purify-cancel]");
        Assert.That(cancel.TextContent, Is.EqualTo("取消净化"));
        cancel.Click();
        Assert.That(S.PurifyBatches, Is.Empty);
        Assert.That((jug.LiquidId, jug.LiquidMl), Is.EqualTo((Dirty, 2000)));
        Assert.That(cut.FindAll("[data-pt=purify-box]"), Is.Empty);
    }

    // ───────────── 滤水器（Q1107、Q1130 B、Q1137 A、Q1128 B、Q1131 A） ─────────────

    /// <summary>
    /// Q1137 A、Q1130 B：两只空滤水器时先出「选择滤水器」，行「滤水器：便携滤水器（随身）」；来源行「脏水来源：分量水壶（地面） 2000毫升」；
    /// 都选好后确认区写所选两行，按钮可点；开工后来源壶只预留、完成后净水进所选那只滤水器。材料行「单只容器脏水2000毫升」「空滤水器」。
    /// </summary>
    [Test]
    public void Filter_PickFilterAndSource_StartsIntoChosen()
    {
        Fresh();
        E.CreateItems(S, "filter_cartridge", 1, ItemInstance.Carried);
        var f1 = Make("water_filter", ItemInstance.Carried);
        var f2 = Make("water_filter", S.Ground);
        var jug = Make("ration_canteen", S.Ground, Dirty, 2000);
        var cut = Open("ex_cartridge_water");
        Assert.That(cut.Find("[data-pt=filter-mat-src] .ir-name").TextContent, Is.EqualTo("单只容器脏水2000毫升"));
        Assert.That(cut.Find("[data-pt=filter-mat-filter] .ir-name").TextContent, Does.StartWith("空滤水器"));
        Assert.That(cut.Find("[data-pt=filter-mat-filter] .ir-qty").TextContent, Is.EqualTo("催化工具"));
        Assert.That(cut.FindAll("[data-pt=filter-pick-row]").Select(r => r.TextContent.Trim()), Is.EqualTo(new[] { "滤水器：便携滤水器（随身）", "滤水器：便携滤水器（地面）" }));
        Assert.That(cut.Find("[data-pt=filter-src-row]").TextContent.Trim(), Is.EqualTo("脏水来源：分量水壶（地面） 2000毫升"));
        Assert.That(cut.Find("[data-pt=craft-start]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=craft-why]").TextContent, Is.EqualTo("选择滤水器"));
        cut.Find($"[data-pt=filter-pick-row][data-container='{f2.InstanceId}'] input").Change(true);
        Assert.That(cut.Find("[data-pt=craft-why]").TextContent, Is.EqualTo("选择容器"));
        cut.Find($"[data-pt=filter-src-row][data-container='{jug.InstanceId}'] input").Change(true);
        Assert.That(cut.FindAll("[data-pt=filter-confirm-line]").Select(x => x.TextContent), Is.EqualTo(new[] { "滤水器：便携滤水器（地面）", "脏水来源：分量水壶（地面） 2000毫升" }));
        cut.Find("[data-pt=craft-start]").Click();
        Assert.That(S.Main, Is.Not.Null);
        Assert.That(E.ContainerHeldMl(S, jug), Is.EqualTo(2000));
        for (var k = 0; k < 20 && S.Main != null; k++) E.Advance(S);   // 起点推进：内核按段推进到完成（20 分钟）
        Assert.That((f2.LiquidId, f2.LiquidMl, f1.LiquidMl, jug.LiquidMl), Is.EqualTo(((string?)Clean, 2000, 0, 0)));
    }

    // ───────────── 帮助与引导不再提水卡（Q1053） ─────────────

    /// <summary>
    /// S10 B61a Q1053（撤除水卡与装倒路径）：帮助全部条目、烧水引导步骤里都不再出现「水卡」（空锅详情说明在默认收起的说明组里，同样删去，未单测）；
    /// 对照：烧水引导第一步仍写「把水瓶、水壶拖到锅的水量条，每份100毫升」。
    /// </summary>
    [Test]
    public void Help_NoWaterCardWording()
    {
        Fresh();
        var paras = HelpCatalog.Topics.SelectMany(tp => tp.Entries).SelectMany(en => en.Paragraphs(E, S)).ToList();
        Assert.That(paras.Count, Is.GreaterThan(0), "起点：帮助有段落");
        // 例外：同伴食饮帮助第一句「饮水卡」是 B28 逐字合同句（Panel_CopyVerbatimAgainstContract），开发方不改写，另提 02 次要问题
        Assert.That(paras.Where(x => x.Contains("水卡") && x != FeedPanelCopy.HelpText[0]), Is.Empty);
        var boil = E.Config.Processes.Single(x => x.Id == "boil_water");
        var steps = ProcessGuide.Steps(E, boil).Select(x => x.note).ToList();
        Assert.That(steps[0], Is.EqualTo("1. 把水瓶、水壶拖到锅的水量条，每份100毫升"));
        Assert.That(steps.Where(x => x.Contains("水卡")), Is.Empty);
    }

    /// <summary>Q1128 B 卡面「净水{毫升}毫升」；Q1131 A 详情入口写「接出…」（同倒入的选去向与数量窗），接出 3 份进空瓶。</summary>
    [Test]
    public void Filter_CardLine_TakeOutLabel()
    {
        Fresh();
        var f = Make("water_filter", ItemInstance.Carried, Clean, 800);
        var bottle = Make("water_bottle", ItemInstance.Carried);
        var shelf = Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried));
        Assert.That(shelf.Find($"[data-card*='{f.InstanceId}'] .k2-l2").TextContent, Is.EqualTo("净水800毫升"));
        G.Select(Tool(f));
        var cut = Ctx.RenderComponent<ItemDetail>();
        var open = cut.Find("[data-pt=pour-open]");
        Assert.That(open.TextContent, Is.EqualTo("接出…"));
        open.Click();
        cut.Find("[data-pt=pour-input]").Input("3");
        cut.Find("[data-pt=pour-confirm]").Click();
        Assert.That((f.LiquidMl, bottle.LiquidId, bottle.LiquidMl), Is.EqualTo((500, Clean, 300)));
    }
}
