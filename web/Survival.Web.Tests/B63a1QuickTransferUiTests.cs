using AngleSharp.Dom;
using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B63a1 右键与卡缘长按快速转移（网页壳）：S07「2026-11-19 交互融合 D1 右键与卡缘长按」、文首「2026-12-08 B63a1 收起牌组与展开批次的快捷转移」（02 Q1208 B、Q1209 B）；
/// S06「交互融合 D1 地面与随身快捷转移」；S14「交互融合 D1—D3 界面与验收」D1-01—04 与文首「2026-12-08 B63a1、B63b」节 Q1208／Q1209 验收；02 Q1059 A、Q1060 A。
/// 手势本身（右键事件、卡缘 400／100 毫秒节奏、起拖与松手）在 drag.js，bUnit 看不到，靠试玩；这里断卡面上给手势用的绑定键（data-quick），
/// 再按 drag.js 的同一入口（DragController.QuickOne／QuickHoldBegin／QuickHoldStep）走会话，断实物去向、数量、世界时间与反馈。
/// 起点用内核 CreateItems／UpdateFlags 造；期望为字面量并注明出处。
/// </summary>
public class B63a1QuickTransferUiTests : WebTestBase
{
    private DragController Drag => new(G);

    /// <summary>营地地面与随身清空（开局营地地面有两只水瓶，需要时另造）。</summary>
    private void Clean()
    {
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        S.Layout.Clear();
        G.Notify();
    }

    private IRenderedComponent<ItemShelf> Ground() =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, S.Ground).Add(x => x.Title, "当前地面"));

    private IRenderedComponent<ItemShelf> Carried() =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried).Add(x => x.Title, "随身物品"));

    private static string Quick(IElement card) => card.GetAttribute("data-quick") ?? throw new AssertionException("卡上没有 data-quick");

    private int On(string owner, string itemId) => S.Items.Where(i => i.Owner == owner && i.ItemId == itemId).Sum(i => i.Count);

    /// <summary>Q1209 验收起点：地面野果左批新鲜度 8%×3（临期）、右批 100%×5。</summary>
    private (ItemInstance early, ItemInstance late) Berries()
    {
        var early = E.CreateItems(S, "berry", 3, S.Ground).Single();
        early.ShelfFullMinutes = 1440;
        early.ExpiresAt = S.GameMinute + 116;   // 116／1440 → 8%（Q1020 向下取整）
        var late = E.CreateItems(S, "berry", 5, S.Ground).Single();
        E.UpdateFlags(S);
        G.Notify();
        return (early, late);
    }

    /// <summary>按住直到本次长按停下，返回成功转了几份（drag.js 每到点调一次 QuickHoldStep，回 false 即停）。</summary>
    private int HoldUntilStop(int token)
    {
        var n = 0;
        for (var seq = 1; seq <= 40; seq++)
        {
            if (!Drag.QuickHoldStep(token, seq)) return n;
            n++;
        }
        Assert.Fail("长按 40 步仍未停");
        return n;
    }

    // ───────────── D1-01 右键单次 ─────────────

    /// <summary>
    /// S14 D1-01：当前区地面木材×3，随身能放下。右键一次得到地面×2、随身×1，世界时间不动，选中与数量盘无变化；从随身右键则回当前区地面。
    /// </summary>
    [Test]
    public void D1_01_RightClick_GroundToCarried_AndBack()
    {
        Clean();
        E.CreateItems(S, "wood", 3, S.Ground);
        G.Notify();
        var minute = S.GameMinute;
        var key = Quick(Ground().Find("[data-pt=card-wood]"));
        Assert.That(key, Is.EqualTo($"g|{S.Ground}|wood|"), "地面木材卡本体带整组快速转移键");
        Drag.QuickOne(key);
        Assert.That((On(S.Ground, "wood"), On(ItemInstance.Carried, "wood")), Is.EqualTo((2, 1)), "D1-01：地面×2、随身×1");
        Assert.That(S.GameMinute, Is.EqualTo(minute), "D1-01：世界时间不动（0 分钟）");
        Assert.That((G.Selected.Kind, G.PendingDrop, G.CardPopShown), Is.EqualTo((SelectionKind.None, (DropIntent?)null, false)), "D1-01：不选卡、不开数量盘");

        Drag.QuickOne(Quick(Carried().Find("[data-pt=card-wood]")));
        Assert.That((On(S.Ground, "wood"), On(ItemInstance.Carried, "wood")), Is.EqualTo((3, 0)), "D1-01：从随身右键回当前区地面");
        Assert.That(S.GameMinute, Is.EqualTo(minute));
    }

    /// <summary>S07 D1「独立装备或整件容器走实际实例」：随身的锅右键整口放回当前地面（连同锅里的水），标题行带这件的键；水量条、食材区（子控件）不带。</summary>
    [Test]
    public void D1_RightClick_PotWholeInstance()
    {
        Clean();
        var pot = E.CreateItems(S, "pot", 1, ItemInstance.Carried).Single();
        E.CreateItems(S, "clean_water", 3, ItemInstance.ContainerOwner(pot.InstanceId));
        G.Notify();
        var card = Carried().Find("[data-pt=card-pot]");
        Assert.That(Quick(card.QuerySelector(".pc-head")!), Is.EqualTo($"p|{pot.InstanceId}"));
        Assert.That(card.QuerySelectorAll(".pot-fill[data-quick], .pc-sum[data-quick]"), Is.Empty, "水量条、食材区走各自原输入");
        Drag.QuickOne($"p|{pot.InstanceId}");
        Assert.That(pot.Owner, Is.EqualTo(S.Ground), "整口锅到当前地面");
        Assert.That(E.ContainerMl(S, pot), Is.EqualTo(300), "锅里的水随锅（3 份×100 毫升，S10 B56 每份 100 毫升）");
    }

    /// <summary>
    /// Q356（B32aCardTests 原源码断言「复合锅卡仍走锅卡」改 bUnit，测试规则第 8 条）：地面行里的锅画成锅卡——水量条与食材区都在，不画成普通物品卡。
    /// </summary>
    [Test]
    public void Q356_PotOnShelf_StillPotCard()
    {
        Clean();
        var pot = E.CreateItems(S, "pot", 1, S.Ground).Single();
        G.Notify();
        var shelf = Ground();
        var card = shelf.Find($"[data-pt=card-pot][data-card=\"{S.Ground}|pot|{pot.InstanceId}\"]");
        Assert.That((card.QuerySelectorAll(".pot-fill").Length, card.QuerySelectorAll(".pc-sum").Length), Is.EqualTo((1, 1)), "水量条、食材区");
        Assert.That(shelf.FindAll($".card.item[data-card=\"{S.Ground}|pot|{pot.InstanceId}\"]"), Is.Empty, "不是普通物品卡");
    }

    // ───────────── Q1209 展开的可堆叠物牌组 ─────────────

    /// <summary>
    /// Q1209 验收（B）：展开左 8%×3、右 100%×5，在右侧卡右键——扣左批一份（Q606 整组先到期），右批仍 5；两张成员卡与随身叠卡后层带同一整组键（Q1059 A）。
    /// </summary>
    [Test]
    public void Q1209_RightClickOnNewerMember_TakesEarliest()
    {
        Clean();
        var (early, late) = Berries();
        var shelf = Ground();
        shelf.Find("[data-pt=deck-expand]").Click();
        var right = shelf.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(late)}\"]");
        var left = shelf.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(early)}\"]");
        Assert.That((Quick(left), Quick(right)), Is.EqualTo(($"g|{S.Ground}|berry|", $"g|{S.Ground}|berry|")), "两张成员卡同一整组键");
        Drag.QuickOne(Quick(right));
        Assert.That((early.Count, late.Count), Is.EqualTo((2, 5)), "Q1209 B：右键扣左批一份，右批仍为五份");
        Assert.That(S.Items.Single(i => i.IsCarried && i.ItemId == "berry").ExpiresAt, Is.EqualTo(early.ExpiresAt), "到随身的是临期那份");
    }

    /// <summary>
    /// Q1209 验收（B）：同一起点在右侧卡缘长按——持续按住扣完左批三份即停，右批仍为五份；按在较新批的卡上也按整组顺序，当次不转入别的批次。
    /// </summary>
    [Test]
    public void Q1209_HoldOnNewerMember_LocksEarliestBatch_StopsAtThree()
    {
        Clean();
        var (early, late) = Berries();
        var earlyAt = early.ExpiresAt;
        var shelf = Ground();
        shelf.Find("[data-pt=deck-expand]").Click();
        var token = Drag.QuickHoldBegin(Quick(shelf.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(late)}\"]")));
        Assert.That(token, Is.GreaterThan(0), "左批 3 份 ≥ 2，接管长按（S07 D1、Q1209 B）");
        Assert.That(HoldUntilStop(token), Is.EqualTo(3), "Q1209 B：扣完左批三份即停");
        Assert.That(S.Items.Where(i => i.Owner == S.Ground && i.ExpiresAt == earlyAt).Sum(i => i.Count), Is.EqualTo(0), "左批在地面用尽");
        Assert.That(S.Items.Where(i => i.IsCarried && i.ItemId == "berry").Select(i => (i.ExpiresAt, i.Count)), Is.EqualTo(new[] { (earlyAt, 3) }), "到随身的三份都是左批");
        Assert.That((late.Owner, late.Count), Is.EqualTo((S.Ground, 5)), "右批仍为五份");
        Assert.That(On(ItemInstance.Carried, "berry"), Is.EqualTo(3));
        Assert.That(Drag.QuickHoldStep(token, 99), Is.False, "停下后同一手势不再提交");
        Assert.That(late.Count, Is.EqualTo(5));
    }

    /// <summary>
    /// Q1209 B「Q1199 从明确选中的批次开「丢弃」仍只涉及该批」：先点中右批（明确手选），再在右侧卡右键——转走的是左批一份，右栏「丢弃」仍只算右批（总数5，可丢弃5）。
    /// </summary>
    [Test]
    public void Q1209_HandPickedRight_RightClickEarliest_DiscardStillRight()
    {
        Clean();
        var (early, late) = Berries();
        var shelf = Ground();
        var rail = Ctx.RenderComponent<DetailPanel>();
        shelf.Find("[data-pt=deck-expand]").Click();
        var right = shelf.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(late)}\"]");
        right.Click();
        Assert.That(G.BatchHandPicked, Is.True, "起点核对：右批已手选");
        G.ClearSelection();
        right = shelf.Find($"[data-pt=card-berry][data-member=\"{GameEngine.BatchKeyOf(late)}\"]");
        right.Click();
        G.CoverCardPop();   // 起点：卡下操作窗收起（四行接收输入），选中与手选保留
        Drag.QuickOne(Quick(right));
        Assert.That((early.Count, late.Count), Is.EqualTo((2, 5)), "右键仍扣左批");
        Assert.That(G.BatchHandPicked, Is.True, "右键不改手选批");
        rail.Render();
        rail.Find("[data-pt=discard]").Click();
        Assert.That(rail.Find(".discard-avail").TextContent.Trim(), Is.EqualTo("总数5，可丢弃5"), "丢弃仍只涉及右批（Q1199）");
    }

    /// <summary>
    /// S07 D1「卡缘长按用于当时有至少两份可转份额的真实物品堆，单份卡的快速操作走右键或原箭头」、Q1059 A「至少两份按这一批算」：
    /// 先到期批只剩 1 份时不接管（另一批再多也不算），单件工具不接管；配对：该批 2 份时接管。
    /// </summary>
    [Test]
    public void D1_Hold_NeedsTwoInFirstBatch_SinglePieceNever()
    {
        Clean();
        var one = E.CreateItems(S, "berry", 1, S.Ground).Single();
        one.ShelfFullMinutes = 1440;
        one.ExpiresAt = S.GameMinute + 300;
        E.CreateItems(S, "berry", 5, S.Ground);
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        E.CreateItems(S, "wood", 2, S.Ground);
        E.UpdateFlags(S);
        G.Notify();
        var shelf = Ground();
        Assert.That(Drag.QuickHoldBegin(Quick(shelf.Find("[data-pt=card-berry]"))), Is.EqualTo(0), "先到期批只有 1 份：不接管");
        Assert.That(Quick(shelf.Find("[data-pt=card-hatchet]")), Is.EqualTo($"p|{axe.InstanceId}"));
        Assert.That(Drag.QuickHoldBegin($"p|{axe.InstanceId}"), Is.EqualTo(0), "单件不接管");
        Assert.That(Drag.QuickHoldBegin(Quick(shelf.Find("[data-pt=card-wood]"))), Is.GreaterThan(0), "配对：木材一批 2 份接管");
        Assert.That(S.Items.Count(i => i.IsCarried), Is.EqualTo(0), "按下只绑定，不移物（满 400 毫秒才首转）");
    }

    // ───────────── Q1208 收起的独立件牌组 ─────────────

    private (ItemInstance front, ItemInstance back) TwoBottles()
    {
        var a = E.CreateItems(S, "water_bottle", 1, S.Ground).Single();
        a.LiquidId = "clean_water"; a.LiquidMl = 500;
        var b = E.CreateItems(S, "water_bottle", 1, S.Ground).Single();
        b.LiquidId = "clean_water"; b.LiquidMl = 300;
        E.UpdateFlags(S);
        G.Notify();
        var deck = E.GroundDecks(S, S.Ground).Single(d => d.ItemId == "water_bottle");
        Assert.That(deck.Items.Select(i => i.InstanceId), Is.EqualTo(new[] { a.InstanceId, b.InstanceId }), "起点核对：牌组顺序");
        return (a, b);
    }

    /// <summary>Q1208 B「右键明确只取正面一件」：收起的两只水瓶「牌组 · 2张」，正面卡带牌组键；右键只转正面那只（500 毫升），另一只留在地面。</summary>
    [Test]
    public void Q1208_RightClick_FrontOnly()
    {
        Clean();
        var (front, back) = TwoBottles();
        var card = Ground().Find("[data-pt=card-water_bottle]");
        Assert.That(Quick(card), Is.EqualTo($"d|{front.InstanceId}"));
        Drag.QuickOne(Quick(card));
        Assert.That((front.Owner, back.Owner), Is.EqualTo((ItemInstance.Carried, S.Ground)));
        Assert.That(front.LiquidMl, Is.EqualTo(500), "整件连同实际内容");
    }

    /// <summary>
    /// Q1208 验收（B）：随身有空间时持续按住上边缘，先取正面瓶，组变成一只后再取最后一只；各瓶仍保有原水量（500、300 毫升）。展开后的成员卡各按自己那一件（单件不接管长按）。
    /// </summary>
    [Test]
    public void Q1208_Hold_FrontThenLast_KeepsWater()
    {
        Clean();
        var (front, back) = TwoBottles();
        var shelf = Ground();
        var token = Drag.QuickHoldBegin(Quick(shelf.Find("[data-pt=card-water_bottle]")));
        Assert.That(token, Is.GreaterThan(0));
        Assert.That(Drag.QuickHoldStep(token, 1), Is.True);
        Assert.That((front.Owner, back.Owner), Is.EqualTo((ItemInstance.Carried, S.Ground)), "先取正面瓶");
        Assert.That(Drag.QuickHoldStep(token, 2), Is.True, "组只剩一件时同一手势继续");
        Assert.That(back.Owner, Is.EqualTo(ItemInstance.Carried), "再取最后一只");
        Assert.That(Drag.QuickHoldStep(token, 3), Is.False, "原组成员取完即停");
        Assert.That((front.LiquidMl, back.LiquidMl), Is.EqualTo((500, 300)), "各瓶仍保有原水量");

        // 展开后指定独立件仍操作该实际单件（Q1208 B）
        Clean();
        var (f2, b2) = TwoBottles();
        shelf = Ground();
        shelf.Find("[data-pt=deck-expand]").Click();
        var member = shelf.Find($"[data-pt=card-water_bottle][data-member=\"#{b2.InstanceId}\"]");
        Assert.That(Quick(member), Is.EqualTo($"p|{b2.InstanceId}"));
        Drag.QuickOne(Quick(member));
        Assert.That((f2.Owner, b2.Owner), Is.EqualTo((S.Ground, ItemInstance.Carried)), "展开后右键第二张只转它自己");
    }

    /// <summary>
    /// Q1208 验收「仅够一只时第一只保留已取结果、第二只原地不动」：随身已占 4 张卡，长按取到第一只后第二只因卡位满失败即停，沿原失败反馈（S06 §8 五张根卡原句）。
    /// </summary>
    [Test]
    public void Q1208_Hold_OnlyOneFits_FirstKept_SecondStays()
    {
        Clean();
        foreach (var id in new[] { "hatchet", "stone_knife", "lighter", "machete" }) E.CreateItems(S, id, 1, ItemInstance.Carried);
        var (front, back) = TwoBottles();
        Assert.That(E.RootCardCount(S), Is.EqualTo(4), "起点核对：随身 4/5 张");
        var token = Drag.QuickHoldBegin($"d|{front.InstanceId}");
        Assert.That(HoldUntilStop(token), Is.EqualTo(1), "只成功一只");
        Assert.That((front.Owner, back.Owner), Is.EqualTo((ItemInstance.Carried, S.Ground)), "第一只保留已取结果、第二只原地不动");
        Assert.That(G.Notice, Is.EqualTo("随身卡位已满（5/5张）：会多出一张新卡，请先放下或用掉一张"), "原拾取失败句（S06 §8 五张根卡）");
    }

    /// <summary>
    /// S14 D1-03「按住期间换序或原卡耗尽后重用卡位，下一卡不被移动」、Q1208 B「新入组或占到旧位置的同名实例不接着转」：长按中地面新来一只同名水瓶，
    /// 原两只取完即停，新来的那只留在地面。
    /// </summary>
    [Test]
    public void D1_03_NewSameNameDuringHold_NotMoved()
    {
        Clean();
        var (front, back) = TwoBottles();
        var token = Drag.QuickHoldBegin($"d|{front.InstanceId}");
        Assert.That(Drag.QuickHoldStep(token, 1), Is.True);
        var newcomer = E.CreateItems(S, "water_bottle", 1, S.Ground).Single();
        E.UpdateFlags(S);
        Assert.That(Drag.QuickHoldStep(token, 2), Is.True);
        Assert.That(Drag.QuickHoldStep(token, 3), Is.False);
        Assert.That((front.Owner, back.Owner, newcomer.Owner), Is.EqualTo((ItemInstance.Carried, ItemInstance.Carried, S.Ground)));
    }

    // ───────────── D1-03／D1-04 输入层、重放 ─────────────

    /// <summary>
    /// S14 D1-03「按钮所在层失效立即停」、D1／Q1030「遮罩退出后需要新的明确输入，不能继续此前按住的动作」：长按转了 1 份后卡下操作窗（居中局部盘）打开——下一步不转并停下；
    /// 收起后同一手势也不再提交。右键在局部盘开着时也不移物；配对：收起后右键照常转。
    /// </summary>
    [Test]
    public void D1_03_LayerOpens_HoldStops_NoResume_RightClickIgnored()
    {
        Clean();
        E.CreateItems(S, "wood", 5, S.Ground);
        G.Notify();
        var key = Quick(Ground().Find("[data-pt=card-wood]"));
        var token = Drag.QuickHoldBegin(key);
        Assert.That(Drag.QuickHoldStep(token, 1), Is.True);
        var knife = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = knife.ItemId, Owner = knife.Owner, InstanceId = knife.InstanceId });
        Assert.That(G.CardPopShown, Is.True, "起点核对：卡下操作窗开着");
        Assert.That(Drag.QuickHoldStep(token, 2), Is.False, "上层打开即停");
        Drag.QuickOne(key);
        Assert.That(On(ItemInstance.Carried, "wood"), Is.EqualTo(1), "局部盘开着时右键不移物");
        G.ClearSelection();
        Assert.That(Drag.QuickHoldStep(token, 3), Is.False, "收起后同一手势不再提交");
        Assert.That(On(ItemInstance.Carried, "wood"), Is.EqualTo(1));
        Drag.QuickOne(key);
        Assert.That(On(ItemInstance.Carried, "wood"), Is.EqualTo(2), "配对：新的明确右键照常转");
    }

    /// <summary>S07 D1「业务请求重放不能重复移动同一份」：同一步号重放两次只移一份；S14 D1—D3「两者输入仍受当前最高层约束」：游戏菜单开着时右键与长按都不接，收起后照常。</summary>
    [Test]
    public void D1_04_ReplaySameStep_MovesOnce_MenuBlocks()
    {
        Clean();
        E.CreateItems(S, "wood", 5, S.Ground);
        G.Notify();
        var key = $"g|{S.Ground}|wood|";
        var token = Drag.QuickHoldBegin(key);
        Assert.That(Drag.QuickHoldStep(token, 1), Is.True);
        Assert.That(Drag.QuickHoldStep(token, 1), Is.True, "重放同一步");
        Assert.That(On(ItemInstance.Carried, "wood"), Is.EqualTo(1), "只移一份");
        Drag.QuickHoldEnd(token);
        Assert.That(Drag.QuickHoldStep(token, 2), Is.False, "松手后不再提交");

        G.SetMenu(true);
        Drag.QuickOne(key);
        Assert.That(On(ItemInstance.Carried, "wood"), Is.EqualTo(1), "游戏菜单（更上层）开着时右键不移物");
        Assert.That(Drag.QuickHoldBegin(key), Is.EqualTo(0), "也不接管长按");
        G.SetMenu(false);
        Drag.QuickOne(key);
        Assert.That(On(ItemInstance.Carried, "wood"), Is.EqualTo(2), "配对：菜单收起后右键照常转");
    }

    // ───────────── 系统说明（S07 D1 末段、02 Q1060 A） ─────────────

    /// <summary>02 Q1060 A：顶栏「说明」物品卡转移条目里，三角箭头那段之后紧接逐字「右键转移一份。按住卡片上边或下边，可连续转移同一堆。」（S07 D1）；行首悬停说明不动。</summary>
    [Test]
    public void Q1060_HelpSentence_AfterArrowParagraph()
    {
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenHelp("basics", "cards"));
        var paras = cut.FindAll(".help-article p").Select(p => p.TextContent.Trim()).ToList();
        var arrow = paras.FindIndex(p => p.StartsWith("物品卡右下角的三角箭头是“转移1份”"));
        Assert.That(arrow, Is.GreaterThanOrEqualTo(0), "起点核对：三角箭头那段");
        Assert.That(paras[arrow + 1], Is.EqualTo("右键转移一份。按住卡片上边或下边，可连续转移同一堆。"));
        Assert.That(Ground().Find("[data-pt=shelf-ground] .row-tag").GetAttribute("title"), Does.Not.Contain("右键"), "行首悬停说明不动");
    }
}
