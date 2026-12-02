using AngleSharp.Dom;
using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B35a2a「设施燃料库存」网页壳（S14 Q799、Q905 B、Q938 B、Q941 A、Q942 B、Q945 A、Q995 A、Q1017 A）：工作区左侧燃料行与“添加燃料”、按钮／拖卡同一数量窗、
/// 材料表不列燃料、设施卡接收燃料卡。
/// </summary>
public class B35a2aStationFuelUiTests : WebTestBase
{
    private static string Own(IElement b) => string.Concat(b.ChildNodes.OfType<IText>().Select(t => t.Data)).Trim();

    private void Workshops()
    {
        E.DebugBuildAllWorkshops(S);
        E.DebugLearnAllKnowledge(S);
        S.Skills["crafting"].Level = 10;
        S.Progress.Flags.Add("h03_ceramic_notice_read");
        S.Items.RemoveAll(i => i.ItemId is "charcoal" or "iron_ore" or "steel" or "clay");
        G.Notify();
    }

    private IRenderedComponent<CraftOverlay> Open(string station, string? recipe)
    {
        G.OpenWorkspace(E.WorkspaceForStationHere(S, station)!, recipe);
        return Ctx.RenderComponent<CraftOverlay>();
    }

    /// <summary>
    /// B35A2S-Q945-01、B35A2-Q1017-01、B35A2S-Q941-01、B35A2S-Q942-01：锻炉工作区左侧「燃料：木炭×0」；没有合法木炭时「添加燃料」置灰写「无木炭。」；
    /// 有随身木炭3后点按钮开数量窗：标题「添加燃料 · 木炭」、默认1、「最多 3」、确认键「确认1」；改 2 确认后库存2、左侧行同步「燃料：木炭×2」。
    /// </summary>
    [Test]
    public void Q941_ButtonOpensQuantityWindow_ConfirmAddsStock()
    {
        Workshops();
        var cut = Open("forge", "make_steel");
        Assert.That(cut.Find("[data-pt=station-fuel-line]").TextContent, Is.EqualTo("燃料：木炭×0"));
        var add = cut.Find("[data-pt=station-fuel-add]");
        Assert.That((add.TextContent, add.HasAttribute("disabled")), Is.EqualTo(("添加燃料", true)));
        Assert.That(cut.Find("[data-pt=station-fuel-why]").TextContent, Is.EqualTo("无木炭。"));

        E.CreateItems(S, "charcoal", 3, ItemInstance.Carried);
        cut.Render();
        cut.Find("[data-pt=station-fuel-add]").Click();
        Assert.That(G.PendingDrop, Is.Not.Null, "先开数量窗，不快投");
        Assert.That(E.StationFuelTotal(S, S.Ground, "forge", "charcoal"), Is.EqualTo(0), "开窗不扣不加");
        var q = Ctx.RenderComponent<DropQuantity>();
        Assert.That(q.Find(".dq-head").TextContent, Is.EqualTo("添加燃料 · 木炭"));
        Assert.That(q.Find(".small.muted").TextContent, Is.EqualTo("最多 3"));
        Assert.That(q.Find("input").GetAttribute("value"), Is.EqualTo("1"), "默认1");
        Assert.That(Own(q.Find("button.primary")), Is.EqualTo("确认1"));
        q.Find("input").Input("2");
        Assert.That(Own(q.Find("button.primary")), Is.EqualTo("确认2"));
        q.Find("button.primary").Click();
        Assert.That(G.PendingDrop, Is.Null);
        Assert.That((E.StationFuelTotal(S, S.Ground, "forge", "charcoal"), S.Items.Where(i => i.ItemId == "charcoal").Sum(i => i.Count)), Is.EqualTo((2, 1)));
        cut.Render();
        Assert.That(cut.Find("[data-pt=station-fuel-line]").TextContent, Is.EqualTo("燃料：木炭×2"));
    }

    /// <summary>B35A2-Q938-03：主行动进行中「添加燃料」置灰写「行动进行中，暂不能整理物品」，点不开窗。对照：空闲时可点（上一条）。</summary>
    [Test]
    public void Q938_Busy_ButtonDisabledWithReason()
    {
        Workshops();
        E.CreateItems(S, "charcoal", 2, ItemInstance.Carried);
        Assert.That(E.Start(S, ActionRequest.Wait(30)).Ok, Is.True);
        var cut = Open("forge", "make_steel");
        Assert.That(cut.Find("[data-pt=station-fuel-add]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.Find("[data-pt=station-fuel-why]").TextContent, Is.EqualTo("行动进行中，暂不能整理物品"));
        G.AskStationFuel("forge", "charcoal");
        Assert.That(G.PendingDrop, Is.Null, "忙碌时不开窗");
    }

    /// <summary>
    /// B35X-Q905-01：材料表只列配方原料——钢材两行（铁矿料、原料木炭），弹簧一行（钢材）；没有燃料行、没有「份数／成品／原料炭／燃料炭／总炭／现有」混算分账条与「连同原料共需」；
    /// 燃料不足时开工原因「燃料不足，先添加木炭。」（Q905 B 不足短句）。无燃料需求的工作台不出燃料块（Q799）。
    /// </summary>
    [Test]
    public void Q905_MaterialTable_NoFuelRowNoSplitBar()
    {
        Workshops();
        E.CreateItems(S, "iron_ore", 3, S.Ground);
        E.CreateItems(S, "charcoal", 1, S.Ground);
        var cut = Open("forge", "make_steel");
        Assert.That(cut.FindAll(".mat-grid .mat-row"), Has.Count.EqualTo(2), "铁矿料、木炭（原料）");
        var coalRow = cut.FindAll(".mat-grid .mat-row").Single(r => r.TextContent.Contains("木炭"));
        Assert.That(coalRow.InnerHtml, Does.Contain("可选1，需要1"), "木炭行只算配方原料1，不并入燃料1");
        Assert.That(cut.FindAll("[data-forge-fuel]"), Is.Empty, "无混算分账条");
        Assert.That(cut.Markup, Does.Not.Contain("连同原料共需").And.Not.Contain("燃料炭"));
        Assert.That(cut.Find("[data-pt=craft-run] [data-pt=craft-why]").TextContent, Is.EqualTo("燃料不足，先添加木炭。"));
        G.SelectCraftRecipe("make_spring");
        cut.Render();
        Assert.That(cut.FindAll(".mat-grid .mat-row"), Has.Count.EqualTo(1), "弹簧只列钢材");

        var wb = Open("workbench", null);
        Assert.That(wb.FindAll("[data-pt=station-fuel]"), Is.Empty, "工作台无燃料需求，不伪造燃料0");
    }

    /// <summary>
    /// B35A2-Q995-01、B35A2S-Q941-01：拖木炭到锻炉卡——落点提示「添加燃料 · 木炭」；普通松手（不按 Shift）也先开同名数量窗，不直接投；确认才进这座锻炉。
    /// 锻炉、陶窑设施卡带燃料落点，工作台卡没有（Q945 A 卡面不加库存行）。
    /// </summary>
    [Test]
    public void Q995_DragToForgeCard_HintThenQuantityWindow()
    {
        Workshops();
        var coal = E.CreateItems(S, "charcoal", 2, ItemInstance.Carried).First();
        var dc = new DragController(G);
        var src = $"card:{ItemInstance.Carried}|charcoal|{coal.InstanceId}";
        var map = JObject.Parse(dc.DragBegin(src, new[] { "fac:forge" }));
        Assert.That(((bool)map["fac:forge"]!["ok"]!, (string)map["fac:forge"]!["label"]!), Is.EqualTo((true, "添加燃料 · 木炭")));
        // 试玩修复（B35A2-Q995-01）：燃料落点不让拖影追加“按住 Shift 松手可选数量”与「选数量 Shift」键帽（drag.js 只在 qty 为真时追加）；对照：拖到地面放下的多份落点仍为真
        Assert.That((bool)map["fac:forge"]!["qty"]!, Is.False, "燃料落点无 Shift 提示");
        var ground = JObject.Parse(dc.DragBegin(src, new[] { $"zone:{S.Ground}" }));
        Assert.That(ground.Properties().Select(p => (bool)p.Value["qty"]!), Is.EqualTo(new[] { true }), "对照：放到地面仍可 Shift 选数量");
        var r = JObject.Parse(dc.DragDrop(src, "fac:forge", 0, false));
        Assert.That((bool)r["ok"]!, Is.True);
        Assert.That(G.PendingDrop, Is.Not.Null, "普通松手也开数量窗");
        Assert.That(E.StationFuelTotal(S, S.Ground, "forge", "charcoal"), Is.EqualTo(0), "松手不直接投");
        var q = Ctx.RenderComponent<DropQuantity>();
        Assert.That(q.Find(".dq-head").TextContent, Is.EqualTo("添加燃料 · 木炭"));
        q.Find("button.primary").Click();
        Assert.That(E.StationFuelTotal(S, S.Ground, "forge", "charcoal"), Is.EqualTo(1));

        var cards = E.FacilityCardsHere(S);
        string? Drop(string station) => Ctx.RenderComponent<FacilityCard>(p => p.Add(x => x.View, cards.Single(c => c.StationId == station)))
            .FindAll("[data-drop]").FirstOrDefault()?.GetAttribute("data-drop");
        Assert.That(Drop("forge"), Is.EqualTo("fac:forge"));
        Assert.That(Drop("kiln"), Is.EqualTo("fac:kiln"));
        Assert.That(Drop("workbench"), Is.Null);
    }
}
