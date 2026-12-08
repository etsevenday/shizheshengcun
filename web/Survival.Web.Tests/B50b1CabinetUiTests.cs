using AngleSharp.Dom;
using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;

namespace Survival.Web.Tests;

/// <summary>
/// B50b1 安全屋柜子按组存取（网页壳）：S06 文首「2026-12-08 B50b1／B50b2」节 Q1195—Q1198，S06／S14 Q670、Q716—Q719、Q757—Q762、Q848—Q855 柜内部分，
/// B53b Q857（柜内行末「丢弃」）。期望文字都是逐字稿 B50b 键表／Q711—Q719 表／Q666—Q671 表的字面量（暂用文案按开发记录 B50b1「暂用文案」）。
/// 起点用内核 DebugBuildSafehouse、EnterSafehouse、CreateItems／SplitOff 造（预留标记直接设上）；之后都点面板里真实的按钮和输入框。
/// </summary>
public class B50b1CabinetUiTests : WebTestBase
{
    private string Cab = "";

    /// <summary>起点：营地建好安全屋并进屋，清空随身、穿戴、屋内地面（只留本条测试放进去的东西）。</summary>
    private void Inside()
    {
        S.Progress.Flags.Add("hub_registered");
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"), "起点核对：营地建屋");
        Assert.That(E.EnterSafehouse(S).Ok, Is.True, "起点核对：进屋");
        S.Items.RemoveAll(i => i.IsCarried || i.IsWorn || i.Owner == S.Ground);
        Cab = E.CabinetOwnerOf(S, S.CurrentLocation)!;
        G.OpenPanel("safehouse");   // 面板开着（柜内行末丢弃子区只在安全屋面板显示，DiscardRules.HostShown）
        Assert.That(G.Panel, Is.EqualTo("safehouse"));
    }

    private IRenderedComponent<SafehouseOverlay> Panel() => Ctx.RenderComponent<SafehouseOverlay>();

    private static IElement Col(IRenderedComponent<SafehouseOverlay> cut, string col) => cut.Find($"[data-pt=cab-col-{col}]");

    private static IElement Row(IRenderedComponent<SafehouseOverlay> cut, string col, string itemId) =>
        cut.Find($"[data-pt=cab-col-{col}] [data-pt=cab-group][data-item={itemId}]");

    private static string Text(IElement e) => e.TextContent.Trim();

    // ───────────── Q857：组行行末「丢弃」只在柜内 ─────────────

    /// <summary>
    /// B53-Q857-01（柜子部分，B50b1 改写自源码断言）：柜内组行行末有「丢弃」，随身与屋内地面组行没有（右栏已有）；点开在该组行下方画丢弃子区，
    /// 标题「丢弃 · 野外修补包（白）」、范围按柜子归组（Q1195：用过的包＋满包共 4 件）「总数4，可丢弃4」。
    /// </summary>
    [Test]
    public void Q857_CabinetGroupDiscard_RowEnd_OnlyInCabinet()
    {
        Inside();
        E.CreateItems(S, "field_patch", 1, Cab).Single().Durability = 30;
        E.CreateItems(S, "field_patch", 3, Cab);
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        E.CreateItems(S, "stone", 2, S.Ground);
        G.Notify();
        var cut = Panel();
        Assert.That(Col(cut, "cabinet").QuerySelectorAll("[data-pt=cab-group]"), Has.Length.EqualTo(1));
        Assert.That(Col(cut, "cabinet").QuerySelectorAll("[data-pt=cab-discard]"), Has.Length.EqualTo(1), "柜内组行行末有丢弃");
        Assert.That(Col(cut, "carried").QuerySelectorAll("[data-pt=cab-group]"), Has.Length.EqualTo(1), "配对：随身区确有组行");
        Assert.That(Col(cut, "floor").QuerySelectorAll("[data-pt=cab-group]"), Has.Length.EqualTo(1), "配对：地面区确有组行");
        Assert.That(Col(cut, "carried").QuerySelectorAll("[data-pt=cab-discard],[data-pt=piece-discard]"), Has.Length.EqualTo(0));
        Assert.That(Col(cut, "floor").QuerySelectorAll("[data-pt=cab-discard],[data-pt=piece-discard]"), Has.Length.EqualTo(0));

        cut.Find("[data-pt=cab-col-cabinet] [data-pt=cab-discard]").Click();
        var sub = Row(cut, "cabinet", "field_patch").QuerySelectorAll("[data-pt=discard-sub]");
        Assert.That(sub, Has.Length.EqualTo(1), "子区画在该组行下方");
        Assert.That(Text(sub[0].QuerySelector(".discard-title")!), Is.EqualTo("丢弃 · 野外修补包（白）"));
        Assert.That(Text(sub[0].QuerySelector(".discard-avail")!), Is.EqualTo("总数4，可丢弃4"));
        Assert.That(Col(cut, "cabinet").QuerySelectorAll("[data-pt=cab-discard]"), Has.Length.EqualTo(0), "开着时行末按钮收起（同 B53b 其他清单）");
    }

    // ───────────── Q670：数量框、本次、按钮原因 ─────────────

    /// <summary>
    /// Q670：数量默认 1、「本次：野果×1」；＋到上限 5 不再加、−到 1 不再减；输入 9 时两个去向按钮都禁用、原因「请输入1到5之间的整数。」、无「本次」；
    /// 输入 3 后「本次：野果×3」，点「取到屋内地面」屋内地面得 3 份、数量回默认 1。
    /// </summary>
    [Test]
    public void Q670_QuantityBox_Plan_InvalidReason_Take()
    {
        Inside();
        E.CreateItems(S, "berry", 5, Cab);
        G.Notify();
        var cut = Panel();
        IElement R() => Row(cut, "cabinet", "berry");
        string Qty() => R().QuerySelector("[data-pt=cab-qty]")!.GetAttribute("value")!;
        Assert.That(Qty(), Is.EqualTo("1"));
        Assert.That(Text(R().QuerySelector("[data-pt=cab-plan]")!), Is.EqualTo("本次：野果×1"));
        Assert.That(Text(R().QuerySelector(".ir-status")!), Is.EqualTo("×5 · 可移5 · 1.00公斤"), "野果每份 200 克（data/config）");
        for (var k = 0; k < 6; k++) R().QuerySelector("[data-pt=cab-plus]")!.Click();
        Assert.That(Qty(), Is.EqualTo("5"), "上限为可移数");
        for (var k = 0; k < 6; k++) R().QuerySelector("[data-pt=cab-minus]")!.Click();
        Assert.That(Qty(), Is.EqualTo("1"), "下限 1");

        R().QuerySelector("[data-pt=cab-qty]")!.Input("9");
        var go = R().QuerySelectorAll("[data-pt=cab-take-carried],[data-pt=cab-take-ground]");
        Assert.That(go, Has.Length.EqualTo(2));
        Assert.That(go.Select(b => (b.HasAttribute("disabled"), b.GetAttribute("title"))), Is.EqualTo(new[] { (true, "请输入1到5之间的整数。"), (true, "请输入1到5之间的整数。") }));
        Assert.That(R().QuerySelectorAll("[data-pt=cab-why]").Select(Text), Is.EqualTo(new[] { "请输入1到5之间的整数。" }), "同句只写一次");
        Assert.That(R().QuerySelectorAll("[data-pt=cab-plan]"), Has.Length.EqualTo(0));

        R().QuerySelector("[data-pt=cab-qty]")!.Input("3");
        Assert.That(Text(R().QuerySelector("[data-pt=cab-plan]")!), Is.EqualTo("本次：野果×3"));
        Assert.That(R().QuerySelectorAll("[data-pt=cab-why]"), Has.Length.EqualTo(0), "配对：合法数量无原因");
        R().QuerySelector("[data-pt=cab-take-ground]")!.Click();
        Assert.That(S.Items.Where(i => i.Owner == S.Ground && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(3));
        Assert.That(Qty(), Is.EqualTo("1"), "成功后数量回默认");
        Assert.That(Text(R().QuerySelector(".ir-status")!), Is.EqualTo("×2 · 可移2 · 0.40公斤"));
        Assert.That(Text(Row(cut, "floor", "berry").QuerySelector(".ir-status")!), Is.EqualTo("×3 · 可移3 · 0.60公斤"), "屋内地面出现同组");
    }

    /// <summary>Q719-A01：全预留的柜内组仍列出，两个去向按钮禁用、原因「该物品已被预留」，不写「本次」；配对：解除预留后可取。</summary>
    [Test]
    public void Q719_AllReserved_ReasonOnButtons()
    {
        Inside();
        var b = E.CreateItems(S, "berry", 3, Cab).Single();
        b.ReservedBy = 999;
        G.Notify();
        var cut = Panel();
        var r = Row(cut, "cabinet", "berry");
        Assert.That(Text(r.QuerySelector(".ir-qty")!), Is.EqualTo("×3（预留3）"));
        Assert.That(r.QuerySelectorAll("[data-pt=cab-take-carried],[data-pt=cab-take-ground]").Select(x => (x.HasAttribute("disabled"), x.GetAttribute("title"))),
            Is.EqualTo(new[] { (true, "该物品已被预留"), (true, "该物品已被预留") }));
        Assert.That(r.QuerySelectorAll("[data-pt=cab-plan]"), Has.Length.EqualTo(0));
        b.ReservedBy = null;
        G.Notify();
        cut.Render();
        Assert.That(Row(cut, "cabinet", "berry").QuerySelector("[data-pt=cab-take-ground]")!.HasAttribute("disabled"), Is.False);
    }

    /// <summary>
    /// Q853-A01（网页）：随身 29.5 公斤时柜内两把石刀数量 2，「取到随身」禁用、原因「携带后将超过30公斤，最多可取1件」；「取到屋内地面」仍可用（各去向分别算）。
    /// 废金属、铁片、木材每份 500 克（data/config）。
    /// </summary>
    [Test]
    public void Q853_TargetLimitReason_PerTarget()
    {
        Inside();
        E.CreateItems(S, "scrap", 20, ItemInstance.Carried);
        E.CreateItems(S, "iron_plate", 20, ItemInstance.Carried);
        E.CreateItems(S, "wood", 19, ItemInstance.Carried);
        E.CreateItems(S, "stone_knife", 2, Cab);
        G.Notify();
        var cut = Panel();
        Row(cut, "cabinet", "stone_knife").QuerySelector("[data-pt=cab-plus]")!.Click();
        var r = Row(cut, "cabinet", "stone_knife");
        var carried = r.QuerySelector("[data-pt=cab-take-carried]")!;
        Assert.That((carried.HasAttribute("disabled"), carried.GetAttribute("title")), Is.EqualTo((true, "携带后将超过30公斤，最多可取1件")));
        Assert.That(r.QuerySelector("[data-pt=cab-take-ground]")!.HasAttribute("disabled"), Is.False);
        Assert.That(r.QuerySelectorAll("[data-pt=cab-why]").Select(Text), Is.EqualTo(new[] { "携带后将超过30公斤，最多可取1件" }));
    }

    // ───────────── Q716／Q854：批次明细与存取明细 ─────────────

    /// <summary>
    /// Q716（明细默认收起）／Q761／Q854：「批次明细」点开后逐真实批次「×2 · 0.20公斤/份」＋「可用×2 · 新鲜度50%」，小标题「存取明细」列本次实选；
    /// 再点「收起明细」一并收起。野果完整保鲜 1440 分钟（data/config），早批剩 720 → 50%（暂用：新鲜度代替时长，Q1024）。最近到期取早批「最近到期：新鲜度50%」。
    /// </summary>
    [Test]
    public void Q716_Q854_BatchDetails_And_PlanDetails()
    {
        Inside();
        var late = E.CreateItems(S, "berry", 5, Cab).Single();
        E.SplitOff(S, late, 2).ExpiresAt = S.GameMinute + 720;
        G.Notify();
        var cut = Panel();
        IElement R() => Row(cut, "cabinet", "berry");
        Assert.That(Text(R().QuerySelector("[data-pt=cab-nearest]")!), Is.EqualTo("最近到期：新鲜度50%"));
        Assert.That(R().QuerySelectorAll("[data-pt=cab-details]"), Has.Length.EqualTo(0), "默认收起");
        var toggle = R().QuerySelector("[data-pt=cab-details-toggle]")!;
        Assert.That(Text(toggle), Is.EqualTo("批次明细"));
        R().QuerySelector("[data-pt=cab-qty]")!.Input("3");
        R().QuerySelector("[data-pt=cab-details-toggle]")!.Click();
        Assert.That(Text(R().QuerySelector("[data-pt=cab-details-toggle]")!), Is.EqualTo("收起明细"));
        var batches = R().QuerySelectorAll("[data-pt=cab-batch]");
        Assert.That(batches, Has.Length.EqualTo(2));
        Assert.That(batches[0].Children.Select(Text), Is.EqualTo(new[] { "×2 · 0.20公斤/份", "可用×2 · 新鲜度50%" }));
        Assert.That(batches[1].Children.Select(Text), Is.EqualTo(new[] { "×3 · 0.20公斤/份", "可用×3 · 新鲜度100%" }));
        Assert.That(Text(R().QuerySelector("[data-pt=cab-plan-head]")!), Is.EqualTo("存取明细"));
        Assert.That(R().QuerySelectorAll("[data-pt=cab-plan-line]").Select(Text), Is.EqualTo(new[] { "野果×2（新鲜度50%）", "野果×1（新鲜度100%）" }), "早批全取、晚批拆 1");
        R().QuerySelector("[data-pt=cab-details-toggle]")!.Click();
        Assert.That(R().QuerySelectorAll("[data-pt=cab-details],[data-pt=cab-plan-head]"), Has.Length.EqualTo(0), "存取明细随父区收起");
    }

    // ───────────── Q717／Q759：牌组展开／堆叠 ─────────────

    /// <summary>
    /// Q759-A01／S14 Q717：柜内野果两批是牌组「牌组 · 2张」、收展键「展开」（读屏「展开野果（2张）」）；点开逐成员「×2」「×3」、各有「堆叠」，焦点回同组「堆叠」；
    /// 点「堆叠」收回。随身同样两批没有收展键（Q848）。
    /// </summary>
    [Test]
    public void Q759_DeckExpandCollapse_CarriedHasNone()
    {
        Inside();
        var late = E.CreateItems(S, "berry", 5, Cab).Single();
        E.SplitOff(S, late, 2).ExpiresAt = S.GameMinute + 720;
        var mine = E.CreateItems(S, "berry", 4, ItemInstance.Carried).Single();
        E.SplitOff(S, mine, 1).ExpiresAt = S.GameMinute + 720;
        G.Notify();
        var cut = Panel();
        IElement R() => Row(cut, "cabinet", "berry");
        Assert.That(Text(R().QuerySelector("[data-pt=cab-deck]")!), Is.EqualTo("牌组 · 2张"));
        var expand = R().QuerySelector("[data-pt=deck-expand]")!;
        Assert.That((Text(expand), expand.GetAttribute("aria-label")), Is.EqualTo(("展开", "展开野果（2张）")));
        Assert.That(Row(cut, "carried", "berry").QuerySelectorAll("[data-pt=deck-expand],[data-pt=deck-collapse],[data-pt=cab-deck]"), Has.Length.EqualTo(0), "随身无收展键");
        Assert.That(Text(Row(cut, "carried", "berry").QuerySelector(".ir-qty")!), Is.EqualTo("×4"), "配对：随身组行在、同样两批");

        expand.Click();
        var members = R().QuerySelectorAll("[data-pt=deck-member]");
        Assert.That(members, Has.Length.EqualTo(2));
        Assert.That(members.Select(m => Text(m.QuerySelector(".ir-qty")!)), Is.EqualTo(new[] { "×2", "×3" }));
        Assert.That(R().QuerySelectorAll("[data-pt=deck-collapse]").Select(b => b.GetAttribute("aria-label")), Is.EqualTo(new[] { "堆叠同组野果（2张）", "堆叠同组野果（2张）" }));
        Assert.That(R().QuerySelectorAll("[data-pt=deck-expand]"), Has.Length.EqualTo(0));
        var focus = Ctx.JSInterop.Invocations["survival.focusQuery"];
        Assert.That(focus, Has.Count.EqualTo(1));
        Assert.That(focus[0].Arguments[0], Is.EqualTo($"[data-deck-key=\"{Cab}|berry|\"] [data-pt=deck-collapse]"));
        Assert.That(S.Items.Where(i => i.Owner == Cab && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(5), "只改视图");

        R().QuerySelector("[data-pt=deck-collapse]")!.Click();
        Assert.That(R().QuerySelectorAll("[data-pt=deck-member]"), Has.Length.EqualTo(0));
        Assert.That(R().QuerySelectorAll("[data-pt=deck-expand]"), Has.Length.EqualTo(1));
    }

    // ───────────── 试玩修复 M1323：行消失后的焦点（S06 Q670、Q719-A01；S14 Q717） ─────────────

    /// <summary>最近一次焦点调用的选择器（survival.focusQuery 的参数）。</summary>
    private string? LastFocus()
    {
        var calls = Ctx.JSInterop.Invocations["survival.focusQuery"];
        return calls.Count == 0 ? null : calls[^1].Arguments[0] as string;
    }

    /// <summary>
    /// S06 Q670「行消失按原合法焦点修复」、Q719-A01、S14 Q717「再无则原相邻合法卡／区域标题，只回焦不执行」：柜内野果、石刀、金属锅三组，石刀组取空后焦点到原顺序下一个组行（金属锅）；
    /// 再把最后的金属锅取空，下一个没有了回上一个（野果）；最后野果也取空，回「柜内（0组）」小标题。落点都是组行根／小标题（tabindex -1，不执行操作）。
    /// 配对：组还在时（野果取 1 份）不移焦点。
    /// </summary>
    [Test]
    public void Focus_GroupEmptied_NextThenPreviousThenTitle()
    {
        Inside();
        E.CreateItems(S, "berry", 2, Cab);
        E.CreateItems(S, "stone_knife", 1, Cab);
        E.CreateItems(S, "pot", 1, Cab);
        G.Notify();
        var cut = Panel();
        Assert.That(Col(cut, "cabinet").QuerySelectorAll("[data-pt=cab-group]").Select(g => g.GetAttribute("data-item")), Is.EqualTo(new[] { "berry", "stone_knife", "pot" }), "起点核对：配置表顺序");

        Row(cut, "cabinet", "berry").QuerySelector("[data-pt=cab-take-ground]")!.Click();
        Assert.That(LastFocus(), Is.Null, "配对：组还在，焦点留在原按钮");

        Row(cut, "cabinet", "stone_knife").QuerySelector("[data-pt=cab-take-ground]")!.Click();
        Assert.That(LastFocus(), Is.EqualTo($"[data-cab-key=\"Cabinet|{Cab}|pot|\"]"));
        var pot = cut.Find(LastFocus()!);
        Assert.That((pot.GetAttribute("data-item"), pot.GetAttribute("tabindex")), Is.EqualTo(("pot", "-1")));

        Row(cut, "cabinet", "pot").QuerySelector("[data-pt=cab-take-ground]")!.Click();
        Assert.That(LastFocus(), Is.EqualTo($"[data-cab-key=\"Cabinet|{Cab}|berry|\"]"), "没有下一个回上一个");

        Row(cut, "cabinet", "berry").QuerySelector("[data-pt=cab-take-ground]")!.Click();
        Assert.That(LastFocus(), Is.EqualTo("[data-pt=cab-col-cabinet] [data-pt=cab-title]"));
        var title = cut.Find(LastFocus()!);
        Assert.That((Text(title), title.GetAttribute("tabindex")), Is.EqualTo(("柜内（0组）", "-1")));
        Assert.That(S.Items.Count(i => i.Owner == Cab), Is.EqualTo(0), "起点核对：柜子空了");
    }

    /// <summary>
    /// S14 Q717／Q717-A05：柜内三只水瓶牌组展开，点第一件单件「取到屋内地面」后那一件移走，焦点回同组「堆叠」（还有 2 个成员）；
    /// 再点一件，只剩 1 个成员、收展键消失，焦点回同组正面（组行根）。每次只移被点那一件（Q757）。
    /// </summary>
    [Test]
    public void Focus_PieceTaken_ToCollapse_ThenGroupFront()
    {
        Inside();
        var empty = E.CreateItems(S, "water_bottle", 1, Cab).Single();
        var dirty = E.CreateBottles(S, "dirty_water", 5, Cab).Single();
        var clean = E.CreateBottles(S, "clean_water", 5, Cab).Single();
        G.Notify();
        var cut = Panel();
        Row(cut, "cabinet", "water_bottle").QuerySelector("[data-pt=deck-expand]")!.Click();
        var key = $"Cabinet|{Cab}|water_bottle|";
        cut.Find($"[data-pt=deck-member][data-inst='{empty.InstanceId}'] [data-pt=piece-take-ground]").Click();
        Assert.That((empty.Owner, dirty.Owner, clean.Owner), Is.EqualTo((S.Ground, Cab, Cab)));
        Assert.That(LastFocus(), Is.EqualTo($"[data-cab-key=\"{key}\"] [data-pt=deck-collapse]"));
        Assert.That(cut.FindAll(LastFocus()!), Has.Count.EqualTo(2), "落点存在（两个成员各一个「堆叠」，取第一个）");

        cut.Find($"[data-pt=deck-member][data-inst='{dirty.InstanceId}'] [data-pt=piece-take-ground]").Click();
        Assert.That((dirty.Owner, clean.Owner), Is.EqualTo((S.Ground, Cab)));
        Assert.That(Row(cut, "cabinet", "water_bottle").QuerySelectorAll("[data-pt=deck-collapse],[data-pt=deck-expand]"), Has.Length.EqualTo(0), "只剩 1 个成员，收展键消失");
        Assert.That(LastFocus(), Is.EqualTo($"[data-cab-key=\"{key}\"]"));
        Assert.That(cut.Find(LastFocus()!).GetAttribute("data-item"), Is.EqualTo("water_bottle"));
    }

    /// <summary>Q848／Q1198：随身平铺行「放进柜子」把随身最后一件简易斧放走后，随身区组行消失，焦点回下一个随身组行（木材）；配对：柜内出现简易斧组。</summary>
    [Test]
    public void Focus_CarriedFlatLastPiece_NextCarriedGroup()
    {
        Inside();
        E.CreateItems(S, "hatchet", 1, ItemInstance.Carried);
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        G.Notify();
        var cut = Panel();
        Assert.That(Col(cut, "carried").QuerySelectorAll("[data-pt=cab-group]").Select(g => g.GetAttribute("data-item")), Is.EqualTo(new[] { "wood", "hatchet" }), "起点核对：配置表顺序（木材第 7、简易斧第 16）");
        Row(cut, "carried", "hatchet").QuerySelector("[data-pt=piece-store]")!.Click();
        Assert.That(LastFocus(), Is.EqualTo($"[data-cab-key=\"Carried|{ItemInstance.Carried}|wood|\"]"), "下一个没有，回上一个随身组");
        Assert.That(Row(cut, "cabinet", "hatchet"), Is.Not.Null);
    }

    /// <summary>柜内组行「丢弃」→「全部丢弃」→「确认丢弃」删光该组后，焦点回相邻组行（Q670 行消失焦点修复）。</summary>
    [Test]
    public void Focus_CabinetGroupDiscarded_NextGroup()
    {
        Inside();
        E.CreateItems(S, "berry", 2, Cab);
        E.CreateItems(S, "wood", 1, Cab);
        G.Notify();
        var cut = Panel();
        Row(cut, "cabinet", "berry").QuerySelector("[data-pt=cab-discard]")!.Click();
        Row(cut, "cabinet", "berry").QuerySelector("[data-pt=discard-all]")!.Click();
        Row(cut, "cabinet", "berry").QuerySelector("[data-pt=discard-confirm]")!.Click();
        Assert.That(S.Items.Count(i => i.Owner == Cab && i.ItemId == "berry"), Is.EqualTo(0));
        Assert.That(LastFocus(), Is.EqualTo($"[data-cab-key=\"Cabinet|{Cab}|wood|\"]"));
    }

    /// <summary>试玩修复 4（纯样式）：去向按钮套面板现有按钮样式 secondary（可用时有主题框与底色，禁用时灰字），不再是无主题平灰底。</summary>
    [Test]
    public void GoButtons_UsePanelButtonStyle()
    {
        Inside();
        E.CreateItems(S, "berry", 2, Cab);
        E.CreateItems(S, "wood", 1, ItemInstance.Carried);
        G.Notify();
        var cut = Panel();
        var go = cut.FindAll(".cab-go");
        Assert.That(go, Has.Count.EqualTo(3), "柜内两个去向＋随身放进柜子");
        Assert.That(go.Select(b => b.ClassList.Contains("secondary")), Is.All.True);
    }

    // ───────────── Q757／Q848／Q1198：独立件 ─────────────

    /// <summary>
    /// Q757（展开指定单件只移该 ID）：柜内两把石刀展开后每件「取到随身」「取到屋内地面」「丢弃」与「当前：石刀 · 耐久…」；点第二件「取到屋内地面」只移那一把。
    /// </summary>
    [Test]
    public void Q757_ExpandedPieces_SingleButtonsMoveExactId()
    {
        Inside();
        var knives = E.CreateItems(S, "stone_knife", 2, Cab);
        foreach (var k in knives) k.MaxDurability = 40;
        knives[0].Durability = 40;
        knives[1].Durability = 16;
        G.Notify();
        var cut = Panel();
        IElement R() => Row(cut, "cabinet", "stone_knife");
        R().QuerySelector("[data-pt=deck-expand]")!.Click();
        var members = R().QuerySelectorAll("[data-pt=deck-member]");
        Assert.That(members, Has.Length.EqualTo(2));
        Assert.That(members.Select(m => m.QuerySelectorAll("[data-pt=piece-take-carried],[data-pt=piece-take-ground],[data-pt=piece-discard]").Length), Is.EqualTo(new[] { 3, 3 }));
        Assert.That(members.Select(m => Text(m.QuerySelector("[data-pt=cab-current]")!)), Is.EqualTo(new[] { "当前：石刀 · 耐久40.00/40.00", "当前：石刀 · 耐久16.00/40.00" }));
        cut.Find($"[data-pt=deck-member][data-inst='{knives[1].InstanceId}'] [data-pt=piece-take-ground]").Click();
        Assert.That((knives[0].Owner, knives[1].Owner), Is.EqualTo((Cab, S.Ground)));
    }

    /// <summary>
    /// Q1198 A／Q848 B：随身只有一把简易斧时组行与逐件平铺行同时显示，平铺行「放进柜子」与「当前：简易斧 · 耐久…」；随身组行没有收展键；点平铺行「放进柜子」只放这一把，柜内出现简易斧组。
    /// </summary>
    [Test]
    public void Q1198_SingleCarriedPiece_GroupRowAndFlatRow()
    {
        Inside();
        var axe = E.CreateItems(S, "hatchet", 1, ItemInstance.Carried).Single();
        axe.MaxDurability = 60;
        axe.Durability = 30;
        G.Notify();
        var cut = Panel();
        var r = Row(cut, "carried", "hatchet");
        Assert.That(Text(r.QuerySelector(".ir-status")!), Is.EqualTo("×1 · 可移1 · 1.50公斤"), "简易斧 1500 克（data/config）");
        var flat = r.QuerySelectorAll("[data-pt=cab-flat] [data-pt=cab-piece]");
        Assert.That(flat, Has.Length.EqualTo(1), "只有一件也平铺");
        Assert.That(Text(flat[0].QuerySelector("[data-pt=cab-current]")!), Is.EqualTo("当前：简易斧 · 耐久30.00/60.00"));
        Assert.That(r.QuerySelectorAll("[data-pt=deck-expand]"), Has.Length.EqualTo(0));
        Assert.That(r.QuerySelectorAll("[data-pt=cab-store]"), Has.Length.EqualTo(1), "组行仍有组级放进柜子");
        flat[0].QuerySelector("[data-pt=piece-store]")!.Click();
        Assert.That(axe.Owner, Is.EqualTo(Cab));
        Assert.That(Col(cut, "carried").QuerySelectorAll("[data-pt=cab-group]"), Has.Length.EqualTo(0));
        Assert.That(Text(Row(cut, "cabinet", "hatchet").QuerySelector(".ir-qty")!), Is.EqualTo("×1"));
        Assert.That(Text(cut.Find("[data-pt=cab-col-cabinet] [data-pt=cab-title]")), Is.EqualTo("柜内（1组）"));
    }
}
