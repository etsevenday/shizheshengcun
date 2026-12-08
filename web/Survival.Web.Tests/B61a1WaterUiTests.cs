using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B61a1 水瓶与取水装进容器的网页壳（S05 D6、S07 D6／D13、S10 D6／B61a1、S14 D6-01／D13-01；Q1057 A、Q1058 A、Q1106 B、Q1114 A 暂用句）。
/// 真实渲染卡面、详情、卡下操作、资源卡按钮与选容器层、鉴定所换物、施济处救助，点真实按钮，断玩家看到的文字与提交后的真实水量。
/// 期望文字均为策划案字面句或 Q1057／Q1058 A 句：「选择容器」「{容器名} · 可装{毫升}毫升」「装入{容器名}：预计{毫升}毫升」「取水（{耗时}）」，
/// 水瓶三态名与「{毫升}毫升」，空瓶「好想用来装点什么。」。
/// </summary>
public class B61a1WaterUiTests : WebTestBase
{
    /// <summary>起点：开局随身的锅等容器放回营地（只留本例给的容器，候选行可确定）。</summary>
    private void NoCarriedContainers()
    {
        foreach (var c in S.Items.Where(i => i.IsCarried && E.IsWaterContainer(i)).ToList()) c.Owner = "camp";
    }

    private ItemInstance Make(string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(S, itemId, 1, owner).Single();
        if (water != null) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private void At(string node)
    {
        E.DebugMapTeleport(S, node);
        if (S.Locations[node].Progress < 100) E.DebugSetProgress(S, node, 100);
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        S.City.OverviewPending = null;   // 起点：首到营区的鸟瞰已看过（不自动打开地图）
        if (G.Panel != null) G.OpenPanel(null);   // 起点：已打开的面板先关掉（玩家关面板），回到地点主界面
        G.Notify();
    }

    private static Selection Tool(ItemInstance i) => new() { Kind = SelectionKind.Tool, Id = i.ItemId, Owner = i.Owner, InstanceId = i.InstanceId };

    // ───────────── 卡面、详情、卡下操作 ─────────────

    /// <summary>S14 D6-01／Q1058 A：营地地面两瓶，卡名「瓶装净水」、下一行「500毫升」；喝空的那瓶卡名「空水瓶」、不写毫升行。</summary>
    [Test]
    public void CardFace_ThreeStateName_MlLine()
    {
        var bottles = S.Items.Where(i => i.ItemId == "water_bottle" && i.Owner == "camp").OrderBy(i => i.InstanceId).ToList();
        Assert.That(bottles.Count, Is.EqualTo(2), "起点：开局两瓶在营地地面");
        var cut = Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, "camp"));
        // B50b2（S14 Q717「默认收叠」、Q759 独立件一实例一成员）：两瓶在地面默认收成一个牌组，先点「展开」再逐张看
        Assert.That(cut.FindAll("[data-pt=card-water_bottle]").Count, Is.EqualTo(1), "B50b2：默认收叠只露正面一张");
        cut.Find("[data-pt=ground-deck] [data-pt=deck-expand]").Click();
        var cards = cut.FindAll("[data-pt=card-water_bottle]");
        Assert.That(cards.Count, Is.EqualTo(2));
        foreach (var c in cards)
        {
            Assert.That(c.QuerySelector(".k2-name")!.TextContent, Is.EqualTo("瓶装净水"));
            Assert.That(c.QuerySelector(".k2-l2")!.TextContent, Is.EqualTo("500毫升"));
            Assert.That(c.GetAttribute("data-drag-title"), Is.EqualTo("瓶装净水"));
        }
        bottles[0].LiquidMl = 0;
        bottles[0].LiquidId = null;
        G.Notify();
        cut.Render();
        var empty = cut.Find($"[data-card='camp|water_bottle|{bottles[0].InstanceId}']");
        Assert.That(empty.QuerySelector(".k2-name")!.TextContent, Is.EqualTo("空水瓶"));
        Assert.That(empty.QuerySelector(".k2-l2"), Is.Null, "空瓶不写毫升行");
        var full = cut.Find($"[data-card='camp|water_bottle|{bottles[1].InstanceId}']");
        Assert.That(full.QuerySelector(".k2-l2")!.TextContent, Is.EqualTo("500毫升"), "另一瓶不变");
    }

    /// <summary>S14 D13-01：空水瓶详情只写「好想用来装点什么。」；名称「空水瓶」；水瓶与水壶一样在水量行末有「丢弃水」（B61a2a Q1133）。</summary>
    [Test]
    public void Detail_EmptyBottleHint_DiscardWaterLikeCanteen()
    {
        var b = Make("water_bottle", ItemInstance.Carried);
        G.Select(Tool(b));
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.Find("[data-pt=bottle-hint]").TextContent, Is.EqualTo("好想用来装点什么。"));
        Assert.That(cut.Markup, Does.Contain("空水瓶"));
        // B61a2a 改期望（S10 B61a2 Q1133：水瓶增加「丢弃水」，沿水壶专用窗口）：原 B61a1 断言水瓶详情没有 discard-water
        Assert.That(cut.FindAll("[data-pt=discard-water]").Count, Is.EqualTo(1));

        var jug = Make("ration_canteen", ItemInstance.Carried, "clean_water", 300);
        G.Select(Tool(jug));
        var cut2 = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut2.FindAll("[data-pt=discard-water]").Count, Is.EqualTo(1), "对照：水壶照旧有「丢弃水」");
    }

    /// <summary>有水的瓶详情写 S10 目录句（Q1058 A），不写空瓶短句。</summary>
    [Test]
    public void Detail_FilledBottle_CatalogSentence()
    {
        var b = S.Items.First(i => i.ItemId == "water_bottle" && i.LiquidMl == 500);
        G.Select(Tool(b));
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.Find("[data-pt=bottle-hint]").TextContent, Is.EqualTo("取水要用容器。脏水倒进锅烧成净水后，可以装回空水瓶。"));
        Assert.That(cut.Markup, Does.Not.Contain("好想用来装点什么。"));
    }

    /// <summary>
    /// S12 D6：水瓶卡下只有饮水入口，没有水壶的「装入」「倒出」；空瓶连饮水入口也没有。
    /// B61a2b 改（S10 B61a Q1053 撤水卡、B61a2a 遗留 1）：原对照「水壶照旧有『装入净水』」，现水壶的装入／倒出也撤下，只剩容量说明与饮水入口。
    /// </summary>
    [Test]
    public void CardActions_BottleDrinkOnly_EmptyNothing_CanteenNoFillEither()
    {
        E.CreateItems(S, "clean_water", 3, ItemInstance.Carried);
        var b = Make("water_bottle", ItemInstance.Carried, "clean_water", 300);
        var cut = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, Tool(b)));
        Assert.That(cut.FindAll("[data-drink-entry]").Count, Is.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=canteen-fill]"), Is.Empty);
        Assert.That(cut.FindAll("[data-pt=canteen-pour]"), Is.Empty);
        Assert.That(cut.FindAll("[data-canteen]"), Is.Empty);

        var e = Make("water_bottle", ItemInstance.Carried);
        var cut2 = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, Tool(e)));
        Assert.That(cut2.FindAll("[data-drink-entry]"), Is.Empty, "空瓶不能喝");

        var jug = Make("ration_canteen", ItemInstance.Carried, "clean_water", 300);
        var cut3 = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, Tool(jug)));
        Assert.That(cut3.FindAll("[data-canteen]").Count, Is.EqualTo(1), "水壶仍有容量说明");
        Assert.That(cut3.FindAll("[data-drink-entry]").Count, Is.EqualTo(1), "水壶仍可饮水");
        Assert.That(cut3.FindAll("[data-pt=canteen-fill]"), Is.Empty, "水壶不再有「装入」");
        Assert.That(cut3.FindAll("[data-pt=canteen-pour]"), Is.Empty, "水壶不再有「倒出到随身／地面」");
    }

    /// <summary>
    /// B61a1 试玩修复 B3（S10 D6）：卡片操作窗里这件水瓶的名字按真实状态三态写——标题与「拾取…到随身」「放下…到地面」按钮；只换名字，句式不变。
    /// 对照：别的物品（分量水壶）仍用物品名。
    /// </summary>
    [Test]
    public void CardActions_BottleThreeStateName_TitleAndMoveButton()
    {
        var cases = new[] { ("clean_water", 500, "瓶装净水"), ("dirty_water", 300, "瓶装脏水"), ((string?)null, 0, "空水瓶") };
        foreach (var (water, ml, name) in cases)
        {
            var g = Make("water_bottle", S.Ground, water, ml);
            G.Notify();
            var cut = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, Tool(g)));
            Assert.That(cut.Find("[data-pt=ca-title] b").TextContent, Is.EqualTo(name));
            Assert.That(cut.Find("[data-pt=ca-move]").TextContent.Trim(), Does.StartWith($"拾取{name}到随身"));
            Assert.That(cut.Markup, Does.Not.Contain("拾取水瓶"));
            var c = Make("water_bottle", ItemInstance.Carried, water, ml);
            G.Notify();
            var cut2 = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, Tool(c)));
            Assert.That(cut2.Find("[data-pt=ca-title] b").TextContent, Is.EqualTo(name));
            Assert.That(cut2.Find("[data-pt=ca-move]").TextContent.Trim(), Does.StartWith($"放下{name}到地面"));
        }
        var jug = Make("ration_canteen", S.Ground);
        G.Notify();
        var cj = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, Tool(jug)));
        Assert.That(cj.Find("[data-pt=ca-title] b").TextContent, Is.EqualTo("分量水壶"), "对照：非水瓶不变");
    }

    /// <summary>
    /// B61a1 试玩修复 B2（Q1057 A）：选容器层确认按钮的耗时与层里的耗时行同一实际预估；随身超过 20 公斤软上限变慢时两处一起变。
    /// </summary>
    [Test]
    public void DrawPicker_ConfirmDuration_MatchesTimeRow_WhenSlowed()
    {
        At("stream");
        NoCarriedContainers();
        Make("water_bottle", S.Ground);
        var f = E.CreateItems(S, "fiber", 1, ItemInstance.Carried).Single();
        f.Count = (E.Config.Carry.HardGrams - 1000 - E.CarriedGrams(S)) / 100;   // 起点：随身约 29 公斤（超过 20 公斤软上限）
        G.Notify();
        G.OpenDrawWater("water");
        var pops = Ctx.RenderComponent<ActionPops>();
        var time = pops.Find("[data-pt=water-pick-time]").TextContent.Replace("⏱", "").Trim();
        Assert.That(time, Is.EqualTo("15分钟"));   // 10 分钟 × 超重 1.25＝12.5 分钟，按 5 分钟段推到 15 分钟（配置 workFactors.overweight）
        Assert.That(pops.Find("[data-pt=water-pick-confirm]").TextContent, Does.StartWith($"取水（{time}）"));
    }

    // ───────────── 资源卡「取水」与选容器层（S05 D6、Q1057 A） ─────────────

    /// <summary>
    /// 溪流浅滩：卡面副标「持续 · 脏水」（不再写每次N）、按钮「取水」可点；点开选容器层，只列合格容器（随身在前），
    /// 默认第一行与估算行、确认「取水（10分钟）」；改选地面水壶后估算行跟着变，确认开工装进这只水壶（2000 毫升、10 分钟）。
    /// </summary>
    [Test]
    public async Task ResourceCard_OpensPicker_ConfirmFillsChosenContainer()
    {
        At("stream");
        NoCarriedContainers();
        var bottle = Make("water_bottle", ItemInstance.Carried);
        var jug = Make("ration_canteen", S.Ground);
        Make("water_bottle", ItemInstance.Carried, "clean_water", 500);   // 装着净水，不合格，不列
        G.Notify();
        var strip = Ctx.RenderComponent<LocationStrip>();
        var bulkLine = strip.Find("[data-pt=res-bulk-line]");
        Assert.That(bulkLine.GetAttribute("title"), Is.EqualTo("持续 · 脏水"));
        Assert.That(bulkLine.TextContent, Does.Not.Contain("每次"));
        var go = strip.Find("[data-pt=res-go][data-node=water]");
        Assert.That(go.QuerySelector("strong")!.TextContent, Is.EqualTo("取水"));
        Assert.That(go.HasAttribute("disabled"), Is.False);
        go.Click();
        Assert.That(G.Pop?.Kind, Is.EqualTo(GameSession.DrawWaterPop));
        Assert.That(S.Main, Is.Null, "点按钮只开选容器层，不开工");

        var pops = Ctx.RenderComponent<ActionPops>();
        Assert.That(pops.Markup, Does.Contain("选择容器"));
        var rows = pops.FindAll("[data-pt=water-pick-row]");
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows.Select(r => r.TextContent.Trim()), Is.EqualTo(new[] { "空水瓶 · 可装500毫升", "分量水壶 · 可装2000毫升" }));
        Assert.That(pops.Find("[data-pt=water-into-line]").TextContent, Is.EqualTo("装入空水瓶：预计500毫升"));
        Assert.That(pops.Find("[data-pt=water-pick-confirm]").TextContent, Does.StartWith("取水（10分钟）"));

        pops.Find($"[data-pt=water-pick-row][data-container='{jug.InstanceId}'] input").Change(true);
        Assert.That(pops.Find("[data-pt=water-into-line]").TextContent, Is.EqualTo("装入分量水壶：预计2000毫升"));
        var m0 = S.GameMinute;
        await pops.Find("[data-pt=water-pick-confirm]").ClickAsync(new MouseEventArgs());
        Assert.That(S.Main, Is.Null, "已结束");
        Assert.That(S.GameMinute - m0, Is.EqualTo(10));
        Assert.That((jug.LiquidId, jug.LiquidMl, bottle.LiquidMl), Is.EqualTo(("dirty_water", 2000, 0)));
    }

    /// <summary>营区净水配给处按钮「领取」（Q1054 A），确认「领取（10分钟）」。</summary>
    [Test]
    public void RationPoint_VerbClaim()
    {
        At("h02_square");
        NoCarriedContainers();
        Make("water_bottle", ItemInstance.Carried);
        G.Notify();
        var strip = Ctx.RenderComponent<LocationStrip>();
        var go = strip.Find("[data-pt=res-go][data-node=h02_square_water]");
        Assert.That(go.QuerySelector("strong")!.TextContent, Is.EqualTo("领取"));
        go.Click();
        var pops = Ctx.RenderComponent<ActionPops>();
        Assert.That(pops.Find("[data-pt=water-pick-confirm]").TextContent, Does.StartWith("领取（10分钟）"));
    }

    /// <summary>没有任何容器：按钮禁用，悬停与卡面写「需要可装水的容器。」，不开选容器层。</summary>
    [Test]
    public void ResourceCard_NoContainer_Disabled_WithReason()
    {
        At("stream");
        NoCarriedContainers();
        G.Notify();
        var strip = Ctx.RenderComponent<LocationStrip>();
        var go = strip.Find("[data-pt=res-go][data-node=water]");
        Assert.That(go.HasAttribute("disabled"), Is.True);
        Assert.That(go.GetAttribute("title"), Is.EqualTo("需要可装水的容器。"));
        Assert.That(strip.FindAll(".res-why").Select(x => x.TextContent), Does.Contain("需要可装水的容器。"));
    }

    /// <summary>非散水源（瓶装水点）卡面照旧「每次{N}{物品}」、按钮照旧（对照）。</summary>
    [Test]
    public void BottledPoint_KeepsPerLine()
    {
        At("w34_depot");
        var strip = Ctx.RenderComponent<LocationStrip>();
        Assert.That(strip.FindAll("[data-pt=res-bulk-line]"), Is.Empty);
        Assert.That(strip.Markup, Does.Contain("每次10净水"));
    }

    /// <summary>预览右栏：取水装进所选容器时写估算行「装入{容器名}：预计{毫升}毫升」。</summary>
    [Test]
    public void PreviewView_ShowsFillLine()
    {
        At("stream");
        NoCarriedContainers();
        var b = Make("water_bottle", ItemInstance.Carried);
        var cut = Ctx.RenderComponent<PreviewView>(p => p.Add(x => x.Request, ActionRequest.DrawWater("water", b.InstanceId)));
        Assert.That(cut.Find("[data-pt=water-fill-line]").TextContent, Is.EqualTo("装入空水瓶：预计500毫升"));
        var cut2 = Ctx.RenderComponent<PreviewView>(p => p.Add(x => x.Request, ActionRequest.Explore()));
        Assert.That(cut2.FindAll("[data-pt=water-fill-line]"), Is.Empty, "对照：别的行动没有这行");
    }

    /// <summary>
    /// B61a1 修复（取水预测负重行）：装进随身空瓶时「负重」写装入预计 500 毫升后的随身重量，沿原「{公斤}公斤」写法——
    /// 随身只有这只空瓶 30 克＋500 毫升 500 克＝0.53公斤（S06 D6b：空瓶 30 克、每 100 毫升 100 克）；同一瓶放在地面仍「采集后不自动增加」。
    /// </summary>
    [Test]
    public void PreviewView_WeightLine_CarriedAfterFill_GroundUnchanged()
    {
        At("stream");
        foreach (var i in S.Items.Where(i => i.IsCarried).ToList()) i.Owner = "camp";   // 起点：清空随身
        var b = Make("water_bottle", ItemInstance.Carried);
        Assert.That(E.CarriedGrams(S), Is.EqualTo(30), "起点：随身只有空瓶");
        var cut = Ctx.RenderComponent<PreviewView>(p => p.Add(x => x.Request, ActionRequest.DrawWater("water", b.InstanceId)));
        Assert.That(cut.Find("[data-pt=weight-line] b").TextContent, Is.EqualTo("0.53公斤"));
        b.Owner = S.Ground;   // 起点：同一瓶放到地面
        G.Notify();
        var cut2 = Ctx.RenderComponent<PreviewView>(p => p.Add(x => x.Request, ActionRequest.DrawWater("water", b.InstanceId)));
        Assert.That(cut2.Find("[data-pt=water-fill-line]").TextContent, Is.EqualTo("装入空水瓶：预计500毫升"), "地面瓶也能开始");
        Assert.That(cut2.Find("[data-pt=weight-line] b").TextContent, Is.EqualTo("采集后不自动增加"));
    }

    /// <summary>S07 D6（Q1114 A）：拖空瓶悬停在散水源上，右栏照原行动预测（标题「取水」、带这只瓶）；满瓶悬停静默、不出预测。</summary>
    [Test]
    public void DragHover_BottleOnSource_PreviewsDraw_FullIsQuiet()
    {
        At("stream");
        NoCarriedContainers();
        var b = Make("water_bottle", ItemInstance.Carried);
        var full = Make("water_bottle", ItemInstance.Carried, "dirty_water", 500);
        var dc = new DragController(G);
        Assert.That(G.HoverPreview, Is.Null, "起点：没有悬停预测");
        dc.DragHover($"card:carried|water_bottle|{full.InstanceId}", "res:water");
        Assert.That(G.HoverPreview, Is.Null, "满瓶静默，不出预测");
        dc.DragHover($"card:carried|water_bottle|{b.InstanceId}", "res:water");
        Assert.That((G.HoverPreview?.ContainerInstanceId, G.HoverTitle), Is.EqualTo(((int?)b.InstanceId, "取水")));
    }

    // ───────────── 城里兑换与救助（S10 B61a1、Q1106 B） ─────────────

    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    /// <summary>B61a1-01：报价 1000 毫升、所选水壶只能再装 500 毫升 → 选容器层与按钮写实际 500 毫升，换物后壶里加 500 毫升。</summary>
    [Test]
    public async Task Appraisal_WaterOffer_PicksContainer_GivesActualRoom()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        At("h05_appraisal");
        AckAll();
        NoCarriedContainers();
        E.CreateItems(S, "active_substance_white_unidentified", 1, ItemInstance.Carried, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b61a1-ui" });
        E.AppraisalPreview(S);
        S.City.Quotes.Single().Offers["white_for_water"] = 10;   // 起点：当日报价取上限 10 份（1 份＝100 毫升 → 1000 毫升）
        var jug = Make("ration_canteen", ItemInstance.Carried, "clean_water", 1500);
        G.Notify();
        var cut = Ctx.RenderComponent<AppraisalPanel>(p => p.Add(x => x.Title, "活性样本鉴定"));
        cut.FindAll(".ap-tabs button")[2].Click();
        var water = cut.FindAll(".ap-offers label").Single(l => l.TextContent.Contains("净水1000毫升"));
        water.QuerySelector("input")!.Change(true);
        var rows = cut.FindAll("[data-pt=water-pick-row]");
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].TextContent.Trim(), Is.EqualTo("分量水壶 · 可装500毫升"));
        Assert.That(cut.Find("[data-pt=water-into-line]").TextContent, Is.EqualTo("装入分量水壶：500毫升"));
        var go = cut.Find("[data-pt=appraisal-trade-go]");
        Assert.That(go.TextContent.Trim(), Is.EqualTo("交出1份并换取净水500毫升（5分钟）"));
        await go.ClickAsync(new MouseEventArgs());
        Assert.That(jug.LiquidMl, Is.EqualTo(2000));
    }

    /// <summary>Q1106 B：兑换净水一个合格容器都没有时，按钮受阻、原因「需要可装水的容器。」，选容器层写同一句。</summary>
    [Test]
    public void Appraisal_WaterOffer_NoContainer_Blocked()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        At("h05_appraisal");
        AckAll();
        NoCarriedContainers();
        E.CreateItems(S, "active_substance_white_unidentified", 1, ItemInstance.Carried, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b61a1-ui" });
        G.Notify();
        var cut = Ctx.RenderComponent<AppraisalPanel>(p => p.Add(x => x.Title, "活性样本鉴定"));
        cut.FindAll(".ap-tabs button")[2].Click();
        cut.FindAll(".ap-offers label").Single(l => l.TextContent.Contains("净水")).QuerySelector("input")!.Change(true);
        Assert.That(cut.Find("[data-pt=water-pick-blocked]").TextContent, Is.EqualTo("需要可装水的容器。"));
        var go = cut.Find("[data-pt=appraisal-trade-go]");
        Assert.That(go.GetAttribute("aria-disabled"), Is.EqualTo("true"));
        Assert.That(go.GetAttribute("title"), Is.EqualTo("需要可装水的容器。"));
        // 对照：布这一档不需要容器
        cut.FindAll(".ap-offers label").First(l => !l.TextContent.Contains("净水")).QuerySelector("input")!.Change(true);
        Assert.That(cut.FindAll("[data-pt=water-pick]"), Is.Empty);
    }

    /// <summary>B61a1-01：救助净水（原额 500 毫升）选瓶里已有 200 毫升的瓶 → 层里写「瓶装净水 · 可装300毫升」「装入瓶装净水：300毫升」，领后满 500。</summary>
    [Test]
    public async Task Relief_WaterChoice_PicksContainer()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        At("c04_alms");
        AckAll();
        NoCarriedContainers();
        S.Player.Stats.Hydration = 30;
        S.Player.Stats.Satiety = 30;
        var b = Make("water_bottle", ItemInstance.Carried, "clean_water", 200);
        G.OpenCityServices("npc_bai_ling");
        Assert.That(G.Panel, Is.EqualTo("city"), "起点：事项盘打开");
        var cut = Ctx.RenderComponent<CityServiceOverlay>();
        Assert.That(cut.FindAll("[data-pt=water-pick]"), Is.Empty, "没选净水时不出选容器层");
        cut.Find("[data-choice=relief_water]").Click();
        var rows = cut.FindAll("[data-pt=water-pick-row]");
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].TextContent.Trim(), Is.EqualTo("瓶装净水 · 可装300毫升"));
        Assert.That(cut.Find("[data-pt=water-into-line]").TextContent, Is.EqualTo("装入瓶装净水：300毫升"));
        var section = cut.FindAll("section.city-svc").Single(x => x.QuerySelector("[data-choice=relief_water]") != null);
        await section.QuerySelector("[data-pt=city-svc-go]")!.ClickAsync(new MouseEventArgs());
        Assert.That(b.LiquidMl, Is.EqualTo(500));
    }
}
