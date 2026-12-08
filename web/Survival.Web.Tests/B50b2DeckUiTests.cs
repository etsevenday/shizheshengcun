using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B50b2 地面与清单容器牌组（网页壳）：S14／S06 Q717、Q758、Q759、Q849、Q855、Q1199、Q1200、Q1201；B53b Q857 行末「丢弃」随箱栏改牌组的部分。
/// 文字取逐字稿 B50b Q757—Q762 键表（deck「牌组 · {张数}张」、expand「展开」、collapse「堆叠」、expandAria「展开{物名}（{张数}张）」、collapseAria「堆叠同组{物名}（{张数}张）」）、
/// Q848—Q855 表（frontWithReservation「×{总数}（预留{n}）」、memberQuantity「×{数量}」），丢弃子区字取 B53 逐字稿（「丢弃 · {物名}」「总数{n}，可丢弃{m}」）。
/// 起点用内核 CreateItems／SplitOff／DebugMapTeleport 造（到期时刻、预留标记、遗物箱登记直接设上）；之后都点组件里真实的按钮，或走会话 ExecuteDrop（拖放松手同一提交）。
/// </summary>
public class B50b2DeckUiTests : WebTestBase
{
    /// <summary>起点：营地地面与随身清空（开局两只水瓶在营地地面），身体饱食压低到能进食。</summary>
    private void Clear()
    {
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        S.Player.Stats.Set(StatId.Satiety, 30);
        G.Notify();
    }

    private IRenderedComponent<ItemShelf> Ground() => Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, S.Ground).Add(x => x.Title, "地面"));

    private static string Text(IElement e) => e.TextContent.Trim();

    private string? LastCall(string id)
    {
        var calls = Ctx.JSInterop.Invocations[id];
        return calls.Count == 0 ? null : calls[^1].Arguments[0] as string;
    }

    private string Deck(string itemId, string? side = null) => $"{S.Ground}|{itemId}|{side}";

    private (ItemInstance near, ItemInstance fresh) Berries(int near, int fresh)
    {
        var n = E.CreateItems(S, "berry", near, S.Ground).Single();
        n.ExpiresAt = S.GameMinute + 60;   // 起点：临期批
        var f = E.CreateItems(S, "berry", fresh, S.Ground).Single();
        f.ExpiresAt = S.GameMinute + 900;  // 起点：新鲜批
        G.Notify();
        return (n, f);
    }

    // ───────────── Q717／Q759：地面默认收叠、收展只改视图 ─────────────

    /// <summary>
    /// Q717-A01／A04：地面两把石刀默认收成一个牌组——只露正面一张，正面数量「×2」，后层卡边 1 层，「牌组 · 2张」，角位「展开」（读屏「展开石刀（2张）」、aria-expanded false）；
    /// 点「展开」两张都出来、各写「×1」、各带「堆叠」（读屏「堆叠同组石刀（2张）」），焦点回第一张的「堆叠」；点任一张「堆叠」收回，焦点回「展开」。
    /// 收展不选卡、不移动、不耗时。
    /// </summary>
    [Test]
    public void Q717_GroundDeck_DefaultCollapsed_ExpandCollapse_ViewOnly()
    {
        Clear();
        var knives = E.CreateItems(S, "stone_knife", 2, S.Ground);
        G.Notify();
        var minute = S.GameMinute;
        var cut = Ground();
        Assert.That(cut.FindAll("[data-pt=card-stone_knife]"), Has.Count.EqualTo(1), "默认收叠");
        var deck = cut.Find("[data-pt=ground-deck]");
        Assert.That(deck.GetAttribute("data-deck"), Is.EqualTo(Deck("stone_knife")));
        Assert.That(deck.QuerySelectorAll(".deck-edge"), Has.Length.EqualTo(1), "后层卡边");
        Assert.That(Text(deck.QuerySelector("[data-pt=deck-count]")!), Is.EqualTo("牌组 · 2张"));
        Assert.That(Text(deck.QuerySelector(".k2-sub")!), Is.EqualTo("×2"), "Q855：正面整组总数");
        var expand = deck.QuerySelector("[data-pt=deck-expand]")!;
        Assert.That((Text(expand), expand.GetAttribute("aria-label"), expand.GetAttribute("aria-expanded")), Is.EqualTo(("展开", "展开石刀（2张）", "false")));

        expand.Click();
        var cards = cut.FindAll("[data-pt=card-stone_knife]");
        Assert.That(cards, Has.Count.EqualTo(2), "展开列出全部原卡");
        Assert.That(cards.Select(c => Text(c.QuerySelector(".k2-sub")!)), Is.EqualTo(new[] { "×1", "×1" }), "Q855：成员只写自己的数量");
        var collapse = cut.FindAll("[data-pt=deck-collapse]");
        Assert.That(collapse, Has.Count.EqualTo(2), "每张都带堆叠");
        Assert.That(collapse.Select(b => (Text(b), b.GetAttribute("aria-label"), b.GetAttribute("aria-expanded"))),
            Is.All.EqualTo(("堆叠", "堆叠同组石刀（2张）", "true")));
        Assert.That(LastCall("survival.focusQuery"), Is.EqualTo($"[data-deck=\"{Deck("stone_knife")}\"] [data-pt=deck-collapse]"), "焦点回同组「堆叠」");

        collapse[1].Click();
        Assert.That(cut.FindAll("[data-pt=card-stone_knife]"), Has.Count.EqualTo(1), "任一张堆叠收回整组");
        Assert.That(LastCall("survival.focusQuery"), Is.EqualTo($"[data-deck=\"{Deck("stone_knife")}\"] [data-pt=deck-expand]"));
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "只点开关不选卡");
        Assert.That((knives.All(k => k.Owner == S.Ground), S.GameMinute), Is.EqualTo((true, minute)), "不移动、不耗时");
    }

    /// <summary>
    /// Q717-A03／Q758-A03：随身两把石刀照原样两张、没有收展开关；配对：同样两把放在地面就有「展开」。
    /// </summary>
    [Test]
    public void Q717_A03_Carried_NoToggle_GroundHas()
    {
        Clear();
        E.CreateItems(S, "stone_knife", 2, ItemInstance.Carried);
        G.Notify();
        var carried = Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried).Add(x => x.Title, "随身"));
        Assert.That(carried.FindAll("[data-pt=card-stone_knife]"), Has.Count.EqualTo(2));
        Assert.That(carried.FindAll("[data-pt=deck-expand],[data-pt=deck-collapse],[data-pt=ground-deck]"), Is.Empty, "随身无开关");

        E.CreateItems(S, "stone_knife", 2, S.Ground);
        G.Notify();
        Assert.That(Ground().FindAll("[data-pt=deck-expand]"), Has.Count.EqualTo(1), "配对：地面有");
    }

    /// <summary>Q759-A02：地面只有一把石刀时没有开关（原单卡）；配对：再放一把就出「展开」。</summary>
    [Test]
    public void Q759_A02_SingleMember_NoToggle_ThenTwo()
    {
        Clear();
        E.CreateItems(S, "stone_knife", 1, S.Ground);
        G.Notify();
        var cut = Ground();
        Assert.That(cut.FindAll("[data-pt=card-stone_knife]"), Has.Count.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=deck-expand],[data-pt=ground-deck]"), Is.Empty);
        E.CreateItems(S, "stone_knife", 1, S.Ground);
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=deck-expand]"), Has.Count.EqualTo(1), "配对：两件出开关");
    }

    /// <summary>
    /// Q759-A01／Q855-A01：地面野果原 5 份中 2 份预留、另一批 4 份 → 收叠正面「×9（预留2）」「牌组 · 3张」；展开三张按到期先后各报「×3」「×2（预留2）」「×4」。
    /// </summary>
    [Test]
    public void Q855_A01_StackDeck_FrontReserved_MembersOwn()
    {
        Clear();
        var a = E.CreateItems(S, "berry", 5, S.Ground).Single();
        a.ExpiresAt = S.GameMinute + 60;
        E.SplitOff(S, a, 2).ReservedBy = 999;   // 起点：其中 2 份被预留
        E.CreateItems(S, "berry", 4, S.Ground).Single().ExpiresAt = S.GameMinute + 900;
        G.Notify();
        var cut = Ground();
        var front = cut.Find("[data-pt=card-berry]");
        Assert.That(Text(front.QuerySelector(".k2-sub")!), Is.EqualTo("×9（预留2）"));
        Assert.That(Text(cut.Find("[data-pt=deck-count]")), Is.EqualTo("牌组 · 3张"));
        cut.Find("[data-pt=deck-expand]").Click();
        Assert.That(cut.FindAll("[data-pt=card-berry]").Select(c => Text(c.QuerySelector(".k2-sub")!)), Is.EqualTo(new[] { "×3", "×2（预留2）", "×4" }));
    }

    /// <summary>
    /// 收叠正面的悬停沿原地面整组卡（S06 Q1000「卡悬停写正面批次新鲜度＋批数」，场景 b58-freshness 第 12 步「生肉 ×7 · 新鲜度86% · 2批」的同一写法）：
    /// 野果 2 份（剩 720 分钟）＋3 份（剩 1440 分钟），保质 1440 分钟（data/config.v0.6.json berry.shelfLifeMinutes）→ 正面「野果 ×5 · 新鲜度50% · 2批」；
    /// 配对：展开后每批只写自己的「×{数量} · 新鲜度{p}%」，不接批数。
    /// </summary>
    [Test]
    public void Q1000_FrontTip_GroupTotalAndBatchCount_MembersOwn()
    {
        Clear();
        E.CreateItems(S, "berry", 2, S.Ground).Single().ExpiresAt = S.GameMinute + 720;
        E.CreateItems(S, "berry", 3, S.Ground).Single().ExpiresAt = S.GameMinute + 1440;
        G.Notify();
        var cut = Ground();
        Assert.That(cut.Find("[data-pt=card-berry]").GetAttribute("data-tip"), Is.EqualTo("野果 ×5 · 新鲜度50% · 2批"));
        cut.Find("[data-pt=deck-expand]").Click();
        var tips = cut.FindAll("[data-pt=card-berry]").Select(c => c.GetAttribute("data-tip")).ToList();
        Assert.That(tips, Has.Count.EqualTo(2));
        Assert.That(tips, Is.EqualTo(new[] { "野果 ×2 · 新鲜度50%", "野果 ×3 · 新鲜度100%" }));
    }

    // ───────────── Q1199：展开后点选批次只影响丢弃 ─────────────

    /// <summary>
    /// Q1199 验收：地面野果临期 2、新鲜 3，展开后点中新鲜批 → 右栏「丢弃」子区「总数3，可丢弃3」，「全部丢弃」确认后只删新鲜批 3 个，临期 2 个还在。
    /// </summary>
    [Test]
    public void Q1199_HandPickedBatch_DiscardOnlyThatBatch()
    {
        Clear();
        var (near, fresh) = Berries(2, 3);
        var cut = Ground();
        var rail = Ctx.RenderComponent<DetailPanel>();
        cut.Find("[data-pt=deck-expand]").Click();
        cut.FindAll("[data-pt=card-berry]")[1].Click();
        Assert.That(G.BatchHandPicked, Is.True, "点中新鲜批＝明确手选");
        Assert.That(cut.FindAll("[data-pt=card-berry]")[1].ClassList.Contains("selected"), Is.True, "被点那张亮");

        rail.Find("[data-pt=discard]").Click();
        Assert.That(Text(rail.Find(".discard-avail")), Is.EqualTo("总数3，可丢弃3"), "范围只在这一批");
        rail.Find("[data-pt=discard-all]").Click();
        rail.Find("[data-pt=discard-confirm]").Click();
        Assert.That(S.Items.Where(i => i.Owner == S.Ground && i.ItemId == "berry").Select(i => (i.InstanceId, i.Count)), Is.EqualTo(new[] { (near.InstanceId, 2) }), "只删新鲜批");
        Assert.That(S.Items.Contains(fresh), Is.False);
    }

    /// <summary>配对（Q1199「收起的组正面……按 Q858 原组级范围」）：同样起点点收叠正面 → 「总数5，可丢弃5」，全部丢弃删掉两批共 5 个。</summary>
    [Test]
    public void Q1199_Pair_FrontNotHandPicked_DiscardWholeGroup()
    {
        Clear();
        Berries(2, 3);
        var cut = Ground();
        var rail = Ctx.RenderComponent<DetailPanel>();
        cut.Find("[data-pt=card-berry]").Click();
        Assert.That(G.BatchHandPicked, Is.False);
        rail.Find("[data-pt=discard]").Click();
        Assert.That(Text(rail.Find(".discard-avail")), Is.EqualTo("总数5，可丢弃5"));
        rail.Find("[data-pt=discard-all]").Click();
        rail.Find("[data-pt=discard-confirm]").Click();
        Assert.That(S.Items.Count(i => i.Owner == S.Ground && i.ItemId == "berry"), Is.EqualTo(0));
    }

    /// <summary>
    /// Q1199 验收后半：同样点中新鲜批后，食用（卡下操作「食用1份」）、卡角箭头与拖到随身都仍从临期批取（Q606 整组先到期）；每一步前都重新点中新鲜批。
    /// </summary>
    [Test]
    public async Task Q1199_HandPicked_EatArrowDrag_StillEarliest()
    {
        Clear();
        var (near, fresh) = Berries(3, 3);
        var nearAt = near.ExpiresAt;
        var freshAt = fresh.ExpiresAt;
        (int, int) OnGround() => (S.Items.Where(i => i.Owner == S.Ground && i.ExpiresAt == nearAt).Sum(i => i.Count), S.Items.Where(i => i.Owner == S.Ground && i.ExpiresAt == freshAt).Sum(i => i.Count));
        var cut = Ground();
        cut.Find("[data-pt=deck-expand]").Click();
        void PickFresh()
        {
            cut.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(fresh)}\"]").Click();
            Assert.That(G.BatchHandPicked, Is.True, "起点核对：新鲜批已手选");
        }

        PickFresh();
        var acts = Ctx.RenderComponent<CardActions>(p => p.Add(x => x.Sel, G.Selected));
        await acts.Find(".ca-use").ClickAsync(new MouseEventArgs());
        Assert.That(OnGround(), Is.EqualTo((2, 3)), "食用取临期");

        cut.Render();
        PickFresh();
        cut.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(fresh)}\"] .card-arrow").Click(detail: 0);   // 键盘激活同一次转移（鼠标按下另有连续转移计时）
        Assert.That(OnGround(), Is.EqualTo((1, 3)), "卡角箭头取临期");

        cut.Render();
        PickFresh();
        var intent = E.ResolveDrop(S, DropSource.Parse($"card:{S.Ground}|berry")!, DropTarget.Parse($"zone:{ItemInstance.Carried}")!);
        Assert.That(G.ExecuteDrop(intent, 1, "b50b2-drag").Ok, Is.True);
        Assert.That(OnGround(), Is.EqualTo((0, 3)), "拖到随身取临期");
        Assert.That(S.Items.Where(i => i.IsCarried && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(2), "箭头与拖动共 2 份到随身");
    }

    // ───────────── Q1200：锚点与整组拖动 ─────────────

    /// <summary>
    /// Q1200 A：手排刀A、木材、刀B、石块 → 收叠牌组画在刀A的位置（木材前）；把收叠牌组拖到最后（插入线在「木材、石块」之后，下标 2），
    /// 整组两张卡一起移到石块后、组内顺序保持（若只挪刀A一张，刀B仍在石块前，牌组还会画在石块前）。
    /// </summary>
    [Test]
    public void Q1200_AnchorAtEarliest_DragMovesWholeDeck()
    {
        Clear();
        var knives = E.CreateItems(S, "stone_knife", 2, S.Ground);
        E.CreateItems(S, "wood", 2, S.Ground);
        E.CreateItems(S, "stone", 2, S.Ground);
        var kA = $"{S.Ground}|stone_knife|{knives[0].InstanceId}";
        var kB = $"{S.Ground}|stone_knife|{knives[1].InstanceId}";
        var wood = $"{S.Ground}|wood";
        var stone = $"{S.Ground}|stone";
        S.Layout[S.Ground] = new List<string> { kA, wood, kB, stone };   // 起点：手排把两把刀隔开
        G.Notify();
        var cut = Ground();
        string[] Order() => cut.FindAll("[data-pt=shelf-ground] [data-card]").Select(c => c.GetAttribute("data-card")!).ToArray();
        Assert.That(Order(), Is.EqualTo(new[] { kA, wood, stone }), "牌组在刀A位置，正面是刀A（同为无期限白色，按实例号）");

        var intent = E.ResolveDrop(S, DropSource.Parse($"card:{kA}")!, DropTarget.Parse($"zone:{S.Ground}", 2)!);
        Assert.That(G.ExecuteDrop(intent, 1, "b50b2-reorder").Ok, Is.True);
        Assert.That(S.Layout[S.Ground], Is.EqualTo(new[] { wood, stone, kA, kB }), "整组移动、组内顺序保持");
        cut.Render();
        Assert.That(Order(), Is.EqualTo(new[] { wood, stone, kA }));
    }

    // ───────────── Q717-A05：组减为 1／消失回焦 ─────────────

    /// <summary>
    /// Q717-A05：展开的两把石刀拾起一把（卡角箭头）后只剩一张、开关没了——焦点已丢时回同组正面卡（focusIfLost 首个候选是本组卡）；
    /// 配对：只是重画、组没变时不发 focusIfLost。
    /// </summary>
    [Test]
    public void Q717_A05_DeckShrinksToOne_FocusRepairCandidate()
    {
        Clear();
        var knives = E.CreateItems(S, "stone_knife", 2, S.Ground);
        G.Notify();
        var cut = Ground();
        cut.Find("[data-pt=deck-expand]").Click();
        cut.Render();
        Assert.That(Ctx.JSInterop.Invocations["survival.focusIfLost"], Is.Empty, "配对：组没变不修焦点");

        cut.FindAll("[data-pt=card-stone_knife] .card-arrow")[0].Click(detail: 0);   // 键盘激活同一次转移
        Assert.That(knives.Count(k => k.IsCarried), Is.EqualTo(1), "起点核对：拾起一把");
        cut.Render();
        var calls = Ctx.JSInterop.Invocations["survival.focusIfLost"];
        Assert.That(calls, Has.Count.GreaterThanOrEqualTo(1));
        var cands = (IEnumerable<string>)calls[^1].Arguments[0]!;
        Assert.That(cands.First(), Is.EqualTo($"[data-deck=\"{Deck("stone_knife")}\"] [tabindex=\"0\"]"), "回同组存活正面卡");
        Assert.That(cands.Last(), Is.EqualTo("[data-pt=shelf-ground] .row-tag"), "最后回区标题");
    }

    /// <summary>
    /// 试玩修复 M1333（S14 Q717-A05 只针对有收展键的牌组「组减为1／消失」；场景 bm12-minor 第 71 步：地上唯一的砍刀装备走后右栏仍看装备结果，焦点不被挪到别的卡）：
    /// 地面只有一把石刀（单卡，无开关）被拿走 → 不调回焦；配对：两把石刀的牌组整组拿走（组消失）→ 调回焦。
    /// </summary>
    [Test]
    public void Q717_A05_SingleCardGone_NoFocusRepair_DeckGone_Repairs()
    {
        Clear();
        var single = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        E.CreateItems(S, "wood", 2, S.Ground);
        G.Notify();
        var cut = Ground();
        single.Owner = ItemInstance.Carried;   // 起点直接设：唯一一把被拿走
        G.Notify();
        cut.Render();
        Assert.That(Ctx.JSInterop.Invocations["survival.focusIfLost"], Is.Empty, "单卡消失不回焦");

        var pair = E.CreateItems(S, "stone_knife", 2, S.Ground);
        G.Notify();
        cut.Render();
        foreach (var k in pair) k.Owner = ItemInstance.Carried;   // 起点直接设：两把的牌组整组拿走
        G.Notify();
        cut.Render();
        Assert.That(Ctx.JSInterop.Invocations["survival.focusIfLost"], Has.Count.EqualTo(1), "配对：牌组消失照常回焦");
    }

    /// <summary>
    /// 试玩修复 bug 1（S14 Q717-A05「组减为1／消失回合法焦点」只指同一地面；Q717「关闭重开可保留本会话同组状态」）：营地地面石刀牌组展开后换到别的地面（换地点）——
    /// 不调回焦、旧地面的展开状态保留；回到营地也不调。配对：回营地后同一地面里组减为 1，照常调回焦。
    /// </summary>
    [Test]
    public void Q717_A05_OwnerChange_NoFocusRepair_KeepsOpenState()
    {
        Clear();
        var camp = S.Ground;
        var knives = E.CreateItems(S, "stone_knife", 2, camp);
        G.Notify();
        var cut = Ground();
        cut.Find("[data-pt=deck-expand]").Click();
        cut.Render();
        Assert.That(G.DeckOpen(Deck("stone_knife")), Is.True, "起点：营地石刀组已展开");

        cut.SetParametersAndRender(p => p.Add(x => x.Owner, "d01_02"));   // 换到另一处地面（该处没有石刀组）
        cut.SetParametersAndRender(p => p.Add(x => x.Owner, camp));        // 再回营地
        Assert.That(Ctx.JSInterop.Invocations["survival.focusIfLost"], Is.Empty, "换地面不回焦");
        Assert.That(G.DeckOpen(Deck("stone_knife")), Is.True, "旧地面的展开状态保留");
        Assert.That(cut.FindAll("[data-pt=card-stone_knife]"), Has.Count.EqualTo(2), "回营地仍展开两张");

        knives[0].Owner = ItemInstance.Carried;   // 同一地面里组减为 1（起点直接设，等同拾起一把）
        G.Notify();
        cut.Render();
        Assert.That(Ctx.JSInterop.Invocations["survival.focusIfLost"], Has.Count.EqualTo(1), "配对：同一地面组减为 1 照常回焦");
    }

    // ───────────── Q356（改写自源码断言）：工具卡数量副标 ─────────────

    /// <summary>B32a Q356／B32c Q361（B50b2 由源码断言改为渲染断言）：独立工具卡副标「×1」；被预留时「×1（预留1）」。</summary>
    [Test]
    public void Q356_ToolCardQty_OwnAndReserved()
    {
        Clear();
        var knife = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        G.Notify();
        var cut = Ground();
        Assert.That(Text(cut.Find("[data-pt=card-stone_knife] .k2-sub")), Is.EqualTo("×1"));
        knife.ReservedBy = 999;   // 起点：被预留
        G.Notify();
        cut.Render();
        Assert.That(Text(cut.Find("[data-pt=card-stone_knife] .k2-sub")), Is.EqualTo("×1（预留1）"));
    }

    // ───────────── Q758／Q849：遗物箱 ─────────────

    private string Box()
    {
        const string key = "b50b2_box";
        S.Remains[key] = new RemainsState { Name = "试用者", LocationId = S.CurrentLocation, Minute = S.GameMinute, Cause = "开发试用" };   // 起点：当地一个遗物箱
        return key;
    }

    /// <summary>
    /// Q758-A01／Q849-A01：遗物箱里野果临期 3（一堆）与另一批 22（20＋2 两堆）→ 收叠只画正面一行「野果×25」「牌组 · 2张」「展开」（读屏「展开野果（2张）」）；
    /// 展开后第一批一行「野果×3」带「堆叠」，第二批批头「野果×22」带「堆叠」，其下「野果×20」「野果×2」两行各带原按钮；点「野果×2」那行的「取到随身」只取 2。
    /// 收起后正面行「取到随身」只取正面那一堆 3 份，不按整组 25 取。
    /// </summary>
    [Test]
    public void Q849_A01_RemainsDeck_FrontOnlyFrontStack_ExpandedEachStack()
    {
        Clear();
        var key = Box();
        var owner = ItemInstance.RemainsOwner(key);
        var near = E.CreateItems(S, "berry", 3, owner).Single();
        near.ExpiresAt = S.GameMinute + 60;
        E.CreateItems(S, "berry", 22, owner);   // 起点：另一批 22 份落成 20＋2
        Assert.That(S.Items.Where(i => i.Owner == owner).Select(i => i.Count), Is.EquivalentTo(new[] { 3, 20, 2 }), "起点核对");
        G.Notify();
        var cut = Ctx.RenderComponent<PartyPanel>();
        cut.Find("[data-pt=boxes-toggle]").Click();
        IElement BoxEl() => cut.Find($"[data-remains=\"{key}\"]");
        var rows = BoxEl().QuerySelectorAll(".remains-row");
        Assert.That(rows, Has.Length.EqualTo(1), "收叠只画正面一行");
        Assert.That(Text(rows[0].QuerySelector("span")!), Is.EqualTo("野果×25"));
        Assert.That(Text(rows[0].QuerySelector("[data-pt=deck-count]")!), Is.EqualTo("牌组 · 2张"));
        Assert.That(rows[0].QuerySelector("[data-pt=deck-expand]")!.GetAttribute("aria-label"), Is.EqualTo("展开野果（2张）"));

        rows[0].QuerySelector("[data-pt=deck-expand]")!.Click();
        rows = BoxEl().QuerySelectorAll(".remains-row");
        Assert.That(rows.Select(r => Text(r.QuerySelector("span")!)), Is.EqualTo(new[] { "野果×3", "野果×20", "野果×2" }));
        Assert.That(Text(BoxEl().QuerySelector("[data-pt=deck-member-head] span")!), Is.EqualTo("野果×22"), "一批多堆的批头写本批数量");
        Assert.That(BoxEl().QuerySelectorAll("[data-pt=deck-collapse]"), Has.Length.EqualTo(2), "每个成员一个堆叠");
        rows[2].QuerySelectorAll("button").First(b => Text(b) == "取到随身").Click();
        Assert.That(S.Items.Where(i => i.IsCarried && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(2), "只取这一堆 2 份");

        BoxEl().QuerySelector("[data-pt=deck-collapse]")!.Click();
        rows = BoxEl().QuerySelectorAll(".remains-row");
        Assert.That(Text(rows[0].QuerySelector("span")!), Is.EqualTo("野果×23"));
        rows[0].QuerySelectorAll("button").First(b => Text(b) == "取到随身").Click();
        Assert.That(S.Items.Where(i => i.IsCarried && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(5), "正面按钮只取正面那一堆 3 份");
        Assert.That(S.Items.Where(i => i.Owner == owner).Sum(i => i.Count), Is.EqualTo(20));
    }

    /// <summary>
    /// B53-Q857-01（遗物箱部分，B50b2 改写自源码断言）：箱行末有「丢弃」，点开在该行下方画丢弃子区，范围是这一行那一堆（Q849：正面 3 份「总数3，可丢弃3」，不是整组 8）。
    /// </summary>
    [Test]
    public void Q857_RemainsRows_DiscardAtRowEnd()
    {
        Clear();
        var key = Box();
        var owner = ItemInstance.RemainsOwner(key);
        E.CreateItems(S, "berry", 3, owner).Single().ExpiresAt = S.GameMinute + 60;
        E.CreateItems(S, "berry", 5, owner).Single().ExpiresAt = S.GameMinute + 900;
        G.Notify();
        var cut = Ctx.RenderComponent<PartyPanel>();
        cut.Find("[data-pt=boxes-toggle]").Click();
        var box = cut.Find($"[data-remains=\"{key}\"]");
        box.QuerySelector("[data-pt=row-discard]")!.Click();
        box = cut.Find($"[data-remains=\"{key}\"]");
        var sub = box.QuerySelectorAll("[data-pt=discard-sub]");
        Assert.That(sub, Has.Length.EqualTo(1), "子区画在这一行下方");
        Assert.That(Text(sub[0].QuerySelector(".discard-title")!), Is.EqualTo("丢弃 · 野果"));
        Assert.That(Text(sub[0].QuerySelector(".discard-avail")!), Is.EqualTo("总数3，可丢弃3"));
    }

    // ───────────── Q1201／Q849：远征物资窗 ─────────────

    /// <summary>起点：开发传送进 d01 危险房间（按已开始的远征处理），胜了本房固定战；随身与本房地面清空。</summary>
    private void InDungeon()
    {
        E.DebugMapTeleport(S, "d01_02");
        E.DebugWinFixedHere(S);
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        Assert.That(S.Expedition, Is.Not.Null, "起点核对：远征进行中");
        Clear();
    }

    /// <summary>
    /// Q1201 A／Q849-A01：远征物资窗「当前节点地面」两把石刀收成牌组（「石刀×2」「牌组 · 2张」「展开」）；「本次已封存战利品」两把封存石刀同样收叠，
    /// 正面「取到随身」只取正面那一把；「本人可用物资（全队随身）」两把随身石刀照原样两行、无开关（Q758-A03）。
    /// </summary>
    [Test]
    public void Q1201_SealWindow_GroundAndSealedDecks_CarriedFlat()
    {
        InDungeon();
        E.CreateItems(S, "stone_knife", 2, S.Ground);
        E.CreateItems(S, "stone_knife", 2, ItemInstance.Carried);
        var loot = E.CreateItems(S, "stone_knife", 2, S.Ground, rewardOrigin: S.Expedition!.InstanceId);
        foreach (var l in loot) Assert.That(E.SealReward(S, l.InstanceId).Ok, Is.True, "起点：封存两把战利品石刀");
        G.Notify();
        var cut = Ctx.RenderComponent<ExpeditionSeal>();
        var usable = cut.FindAll(".ov-list > .exp-row").Where(r => Text(r).StartsWith("石刀")).ToList();
        Assert.That(usable, Has.Count.EqualTo(2), "随身两行");
        var decks = cut.FindAll("[data-pt=list-deck]");
        Assert.That(decks, Has.Count.EqualTo(2), "地面一组、封存一组");
        Assert.That(Text(decks[0].QuerySelector(".remains-row span")!), Is.EqualTo("石刀×2"));
        Assert.That(Text(decks[0].QuerySelector("[data-pt=deck-count]")!), Is.EqualTo("牌组 · 2张"));
        Assert.That(Text(decks[1].QuerySelector(".remains-row span")!), Is.EqualTo("石刀×2 · 封存中·本次不可直接使用"));
        Assert.That(cut.FindAll("[data-pt=deck-expand]"), Has.Count.EqualTo(2), "只有地面与封存两处有开关");

        decks[1].QuerySelectorAll("button").First(b => Text(b) == "取到随身").Click();
        Assert.That(loot.Count(l => l.IsCarried), Is.EqualTo(1), "正面按钮只取正面那一把");
    }

    /// <summary>
    /// B53-Q857-01（封存栏部分，B50b2 改写自源码断言）：封存行（收叠正面）行末有「丢弃」，前两栏（随身、当前节点地面）行没有；配对：展开后每把封存石刀行各有「丢弃」。
    /// </summary>
    [Test]
    public void Q857_SealedRows_DiscardAtRowEnd_GroundRowsNone()
    {
        InDungeon();
        E.CreateItems(S, "stone_knife", 1, S.Ground);
        E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried);
        foreach (var l in E.CreateItems(S, "stone_knife", 2, S.Ground, rewardOrigin: S.Expedition!.InstanceId)) E.SealReward(S, l.InstanceId);
        G.Notify();
        var cut = Ctx.RenderComponent<ExpeditionSeal>();
        Assert.That(cut.FindAll("[data-sealed] [data-discard-row]"), Has.Count.EqualTo(1), "收叠正面一行有丢弃");
        Assert.That(cut.FindAll("[data-seal] [data-discard-row], .exp-row:not([data-sealed]) [data-discard-row]"), Is.Empty, "前两栏不加");
        cut.Find("[data-sealed] [data-pt=deck-expand]").Click();
        Assert.That(cut.FindAll("[data-sealed] [data-discard-row]"), Has.Count.EqualTo(2), "展开后各行各有");
    }
}
