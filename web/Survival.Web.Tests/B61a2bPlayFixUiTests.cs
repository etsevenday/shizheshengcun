using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B61a2b 试玩修复（M1301 场景试玩报告 1、3、4、5、6）的网页壳：真实渲染制作工作区、右栏、物品详情，点真实控件，断玩家看到的文字与按钮状态。
/// 期望文字：净水台投料来源块标题「本次制作」（逐字稿 P06a）；净水片产物「所选容器内脏水2000毫升原位变为净水」（02 Q1113 暂用）、
/// 滤芯产物「净水2000毫升存入便携滤水器」（02 Q1129 暂用）；「选择容器」（Q1057 A 暂用）；「净水片处理中，不能加水、倒水或丢弃水。」（Q1127 暂用）；
/// 滤水器数量窗标题「接出」（02 Q1131 暂用，与入口「接出…」一致）、瓶壶仍「倒出」（Q978 A）。
/// 数值来自发布配置：一批脏水 2,000 毫升、20 分钟；净水台 脏水20＋滤材1、30 分钟；水瓶 500 毫升、分量水壶 2,000 毫升。
/// </summary>
public class B61a2bPlayFixUiTests : WebTestBase
{
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Station = "water_station";

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private void Fresh()
    {
        S.Items.RemoveAll(i => i.ItemId is "water_bottle" or "ration_canteen" or "pot" or "water_filter" or Clean or Dirty or "purification_tablet" or "filter_cartridge" or "filter_media"
                               || i.Owner.StartsWith("pot:") || i.Owner.StartsWith("container:"));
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

    // ───────────── 1 净水台选容器层不被投料来源块盖住 ─────────────

    /// <summary>
    /// 试玩修复 1：净水台有一批做好、地上还有能投一批的脏水时，卡顶「本次制作」来源块在；点「全部取出」、批次「取出」、格内水「取出」任一选容器层展开时这块让位不列，
    /// 收起后回来（选容器层各自仍在，不提交）。
    /// </summary>
    [Test]
    public void Fix1_StationSource_YieldsToPickLayers()
    {
        Fresh();
        E.DebugBuildAllWorkshops(S);
        S.Skills["crafting"].Level = 3;
        S.Progress.Flags.Add("h03_ceramic_notice_read");
        E.CreateItems(S, "filter_media", 1, S.Ground);
        var feed = Make("ration_canteen", S.Ground, Dirty, 2000);
        Ok(E.StartStationBatch(S, "ex_station_water", "w"));
        S.Items.Remove(feed);
        var end = S.GameMinute + 30;   // 起点：推进到这批做好
        while (S.GameMinute < end)
        {
            if (S.Main == null) Ok(E.Start(S, ActionRequest.Wait(30)));
            E.Advance(S);
        }
        if (S.Main?.Type == ActionType.Wait) E.Cancel(S);
        E.CreateItems(S, "filter_media", 1, S.Ground);
        Make("ration_canteen", S.Ground, Dirty, 2000);
        Make("water_bottle", ItemInstance.Carried);
        G.Notify();
        G.OpenWorkspace(E.WorkspaceForStationHere(S, Station)!, "ex_station_water");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        Assert.That(cut.FindAll("[data-pt=station-src]").Count, Is.EqualTo(1), "起点：来源块在");

        cut.Find("[data-station-take-all]").Click();
        Assert.That(cut.FindAll("[data-pt=station-takeall-picks]").Count, Is.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=station-src]"), Is.Empty, "全部取出选容器层展开：来源块让位");
        cut.Find("[data-pt=station-takeall-act]").Children[1].Click();
        Assert.That(cut.FindAll("[data-pt=station-src]").Count, Is.EqualTo(1), "收起后回来");

        cut.Find("[data-station-take]").Click();
        Assert.That(cut.FindAll("[data-pt=station-take-pick]").Count, Is.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=station-src]"), Is.Empty, "批次取出选容器层展开：让位");
        cut.Find("[data-station-take]").Click();
        Assert.That(cut.FindAll("[data-pt=station-src]").Count, Is.EqualTo(1));

        cut.Find("[data-pt=station-water-take]").Click();
        Assert.That(cut.FindAll("[data-pt=station-water-pick]").Count, Is.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=station-src]"), Is.Empty, "格内水取出选容器层展开：让位");
    }

    // ───────────── 3 净水片／滤芯产物整行 ─────────────

    /// <summary>
    /// 试玩修复 3：净水片配方卡产物行、右栏预估产物都写「所选容器内脏水2000毫升原位变为净水」，不再出现「净水×20」。
    /// </summary>
    [Test]
    public void Fix3_Tablet_OutputText_CardRunRail()
    {
        Fresh();
        E.CreateItems(S, "purification_tablet", 1, ItemInstance.Carried);
        var cut = Open("ex_tablet_water");
        const string Want = "所选容器内脏水2000毫升原位变为净水";
        Assert.That(cut.Find(".treat-out .ir-name").TextContent, Is.EqualTo(Want));
        Assert.That(cut.FindAll("[data-pt=craft-run-output]"), Is.Empty, "净水片走勾选层，没有「本次制作」产物行");
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(rail.Markup, Does.Contain(Want));
        Assert.That(cut.Markup + rail.Markup, Does.Not.Contain("净水×20"));
    }

    /// <summary>试玩修复 3：滤芯配方（一只滤水器）产物行与「本次制作」产物写「净水2000毫升存入便携滤水器」。</summary>
    [Test]
    public void Fix3_Filter_OutputText_CardRun()
    {
        Fresh();
        E.CreateItems(S, "filter_cartridge", 1, ItemInstance.Carried);
        Make("water_filter", ItemInstance.Carried);
        var cut = Open("ex_cartridge_water");
        const string Want = "净水2000毫升存入便携滤水器";
        Assert.That(cut.Find(".treat-out .ir-name").TextContent, Is.EqualTo(Want));
        Assert.That(cut.Find("[data-pt=craft-run-output] dd").TextContent, Is.EqualTo(Want));
        Assert.That(cut.Markup, Does.Not.Contain("净水×20"));
    }

    // ───────────── 4 右栏原因跟着中栏所选 ─────────────

    /// <summary>
    /// 试玩修复 4：滤芯配方一只滤水器、地上壶 2,000 脏水——中栏点选来源前右栏写「选择容器」；中栏点选来源后中栏、右栏都不再写「选择容器」，开工键可点。
    /// 根因：右栏的配方预估是另一份 CraftOverlay，所选来源原来存在中栏组件里，右栏读不到。
    /// </summary>
    [Test]
    public void Fix4_FilterSource_RailFollowsCenter()
    {
        Fresh();
        E.CreateItems(S, "filter_cartridge", 1, ItemInstance.Carried);
        Make("water_filter", ItemInstance.Carried);
        var jug = Make("ration_canteen", S.Ground, Dirty, 2000);
        var cut = Open("ex_cartridge_water");
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(cut.Find("[data-pt=craft-why]").TextContent, Is.EqualTo("选择容器"), "起点：中栏要选容器");
        Assert.That(rail.Markup, Does.Contain("选择容器"), "起点：右栏也写");
        cut.Find($"[data-pt=filter-src-row][data-container='{jug.InstanceId}'] input").Change(true);
        rail.Render();
        Assert.That(cut.FindAll("[data-pt=craft-why]"), Is.Empty);
        Assert.That(cut.Find("[data-pt=craft-start]").HasAttribute("disabled"), Is.False);
        Assert.That(rail.Markup, Does.Not.Contain("选择容器"), "右栏跟着中栏所选");
        Assert.That(rail.Markup, Does.Contain("净水2000毫升存入便携滤水器"), "试玩修复 3：右栏可开工预估的产物行");
        Assert.That(rail.Markup, Does.Not.Contain("净水×20"));
    }

    // ───────────── 5 处理中丢弃水 ─────────────

    /// <summary>
    /// 试玩修复 5：净水片处理中的瓶，详情「丢弃水」与「倒入…」一样置灰，悬停写「净水片处理中，不能加水、倒水或丢弃水。」；对照：没在处理的瓶「丢弃水」可点。
    /// </summary>
    [Test]
    public void Fix5_PurifyingBottle_DiscardWaterDisabled()
    {
        Fresh();
        E.CreateItems(S, "purification_tablet", 1, ItemInstance.Carried);
        var bs = Enumerable.Range(0, 5).Select(_ => Make("water_bottle", ItemInstance.Carried, Dirty, 500)).ToList();
        Ok(G.Instant(InstantRequest.UseTablet(bs.Take(4).Select(b => b.InstanceId).ToArray())));
        G.Select(Tool(bs[4]));
        var free = Ctx.RenderComponent<ItemDetail>();
        Assert.That(free.Find("[data-pt=discard-water]").HasAttribute("disabled"), Is.False, "对照：没在处理");
        G.Select(Tool(bs[0]));
        var cut = Ctx.RenderComponent<ItemDetail>();
        var btn = cut.Find("[data-pt=discard-water]");
        Assert.That((btn.HasAttribute("disabled"), btn.GetAttribute("title")), Is.EqualTo((true, "净水片处理中，不能加水、倒水或丢弃水。")));
        Assert.That(cut.Find("[data-pt=pour-open]").HasAttribute("disabled"), Is.True, "与倒入一样置灰");
    }

    // ───────────── 6 接出数量窗标题、选行后滚到可见 ─────────────

    /// <summary>
    /// 试玩修复 6：滤水器「接出…」数量窗标题与输入框读名写「接出」（与入口一致）；对照：瓶的「倒入…」仍写「倒出」。
    /// 点开滚一次（M1292），选另一只目标行后再滚一次，「确认n」标 data-reveal-last；改数量不滚。
    /// </summary>
    [Test]
    public void Fix6_TakeOut_QtyTitle_RevealOnChoose()
    {
        Fresh();
        var f = Make("water_filter", ItemInstance.Carried, Clean, 800);
        Make("water_bottle", ItemInstance.Carried);
        var b2 = Make("water_bottle", S.Ground);
        G.Select(Tool(f));
        var cut = Ctx.RenderComponent<ItemDetail>();
        int Reveals() => Ctx.JSInterop.Invocations.Count(i => i.Identifier == "survival.revealNearest");
        var before = Reveals();
        cut.Find("[data-pt=pour-open]").Click();
        Assert.That(Reveals(), Is.EqualTo(before + 1), "点开滚一次");
        Assert.That(cut.Find("[data-pt=pour-qty] .ca-drink-head b").TextContent, Is.EqualTo("接出"));
        Assert.That(cut.Find("[data-pt=pour-input]").GetAttribute("aria-label"), Is.EqualTo("接出"));
        cut.Find($"[data-pt=pour-target][data-container='{b2.InstanceId}'] input").Change(true);
        Assert.That(Reveals(), Is.EqualTo(before + 2), "选目标行后再滚一次");
        Assert.That(cut.Find("[data-pt=pour-confirm]").HasAttribute("data-reveal-last"), Is.True);
        cut.Find("[data-pt=pour-input]").Input("2");
        Assert.That(Reveals(), Is.EqualTo(before + 2), "改数量不滚");

        var bottle = Make("water_bottle", ItemInstance.Carried, Clean, 500);
        G.Select(Tool(bottle));
        var pour = Ctx.RenderComponent<ItemDetail>();
        pour.Find("[data-pt=pour-open]").Click();
        Assert.That(pour.Find("[data-pt=pour-qty] .ca-drink-head b").TextContent, Is.EqualTo("倒出"), "对照：瓶仍写倒出");
    }
}
