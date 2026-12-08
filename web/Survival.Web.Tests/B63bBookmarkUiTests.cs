using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B63b 地图书签（网页壳）：S14「D9 每张地图独立的 1—9 书签」（右栏「设为书签」再点数字、显式覆盖同号或「移除书签」；数字键与书签按钮定位：滚到可见并选中、只查看；
/// 空位「书签{n}未设置。」、失效「书签{n}的对象当前无法定位。」；过滤遮住目标先清共享筛选；最高输入层优先；读屏「书签{n}，{对象名}」；帮助句）、
/// 「B63b Q1063、Q1064 裁定」与「B63b 验收」、验收表 D9-01／D9-02；02 Q1065 A（一卡一号、数字层只列 1—9、已占号键写对象名、已设写「书签{n}」）、Q1066 A（任一中央浮层开着不触发）；
/// 本批次要问题 A（定位不弹卡下操作窗、灰卡上「移除书签」、灰卡不受筛选且排序时在行尾、书签按钮放底栏、灰卡对应实物放回原地恢复指向实物）。
/// 起点用内核 CreateItems／SetBookmark／DebugTeleport 造，之后点真实按钮或走 GameScreen.OnKey；断玩家看到的文字、属性与状态。
/// </summary>
public class B63bBookmarkUiTests : WebTestBase
{
    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>营地地面与随身清空（开局两只水瓶在营地地面）。</summary>
    private void Clean()
    {
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        S.Layout.Clear();
        G.Notify();
    }

    private static Selection Tool(ItemInstance i) => new() { Kind = SelectionKind.Tool, Id = i.ItemId, Owner = i.Owner, InstanceId = i.InstanceId };

    private IRenderedComponent<ItemShelf> Ground() =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, S.Ground).Add(x => x.Title, "当前地面"));

    private IRenderedComponent<ItemShelf> Carried() =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried).Add(x => x.Title, "随身物品"));

    private static void Key(IRenderedComponent<GameScreen> cut, string key) => cut.InvokeAsync(() => cut.Instance.OnKey(key));

    private bool Revealed(string selector) =>
        Ctx.JSInterop.Invocations.Any(i => i.Identifier == "survival.revealBookmark" && i.Arguments.Count == 1 && (string?)i.Arguments[0] == selector);

    // ───────────── 设置入口（S14 D9、Q1065 A） ─────────────

    /// <summary>
    /// S14 D9：在可精确绑定的卡片详情选「设为书签」再点数字。数字层只列 1—9（Q1065 A，不加标题）；点 2 后详情写「书签2」（Q1065 暂用 A 句）并出「移除书签」，书签写进本图 2 号；
    /// 点「移除书签」后详情回到只有「设为书签」，书签表空。
    /// </summary>
    [Test]
    public void Detail_SetThenRemove()
    {
        Clean();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        G.Select(Tool(axe));
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.Find("[data-pt=bookmark-set]").TextContent.Trim(), Is.EqualTo("设为书签"));
        Assert.That(cut.FindAll("[data-pt=bookmark-tag]"), Is.Empty);
        Assert.That(cut.FindAll("[data-pt=bookmark-pick]"), Is.Empty, "点之前没有数字层");

        cut.Find("[data-pt=bookmark-set]").Click();
        var keys = cut.FindAll("[data-pt=bookmark-pick-key]");
        Assert.That(keys.Count, Is.EqualTo(9), "Q1065 A：只列 1—9 键");
        Assert.That(keys.Select(k => k.GetAttribute("data-n")), Is.EqualTo(new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9" }));
        Assert.That(keys.Select(k => k.QuerySelector("kbd")!.TextContent), Is.EqualTo(new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9" }), "号键键帽");
        cut.Find("[data-pt=bookmark-pick-key][data-n=\"2\"]").Click();

        Assert.That(cut.FindAll("[data-pt=bookmark-pick]"), Is.Empty, "选号后收起数字层");
        Assert.That(cut.Find("[data-pt=bookmark-tag]").TextContent, Is.EqualTo("书签2"));
        Assert.That(cut.Find("[data-pt=bookmark-remove]").TextContent.Trim(), Is.EqualTo("移除书签"));
        Assert.That(S.Bookmarks.Select(b => (b.Map, b.Slot, b.InstanceId)), Is.EqualTo(new[] { (S.Ground, 2, (int?)axe.InstanceId) }));

        cut.Find("[data-pt=bookmark-remove]").Click();
        Assert.That(cut.FindAll("[data-pt=bookmark-tag]"), Is.Empty);
        Assert.That(cut.FindAll("[data-pt=bookmark-remove]"), Is.Empty);
        Assert.That(S.Bookmarks, Is.Empty);
    }

    /// <summary>
    /// Q1065 A：已占的号键上写对象名（读屏「书签{n}，{对象名}」，S14 D9），点它即覆盖；一张卡只占一个号，设新号时旧号移走。
    /// </summary>
    [Test]
    public void NumberLayer_TakenKeyName_Overwrite_OneCardOneSlot()
    {
        Clean();
        var knife = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        Ok(E.SetBookmark(S, 2, BookmarkTarget.Piece(knife)));   // 起点：石刀占 2 号
        G.Select(Tool(axe));
        var cut = Ctx.RenderComponent<ItemDetail>();
        cut.Find("[data-pt=bookmark-set]").Click();
        var two = cut.Find("[data-pt=bookmark-pick-key][data-n=\"2\"]");
        Assert.That((two.GetAttribute("aria-label"), two.QuerySelector(".bm-name")?.TextContent), Is.EqualTo(("书签2，石刀", "石刀")));
        Assert.That(cut.Find("[data-pt=bookmark-pick-key][data-n=\"3\"]").QuerySelector(".bm-name"), Is.Null, "空号不写名");
        two.Click();
        Assert.That(E.BookmarkSlotOf(S, BookmarkTarget.Piece(axe)), Is.EqualTo(2), "覆盖：2 号改指斧");
        Assert.That(E.BookmarkSlotOf(S, BookmarkTarget.Piece(knife)), Is.Null);

        cut.Find("[data-pt=bookmark-set]").Click();
        cut.Find("[data-pt=bookmark-pick-key][data-n=\"5\"]").Click();
        Assert.That(E.BookmarksHere(S).Select(b => b.Slot), Is.EqualTo(new[] { 5 }), "Q1065 A：斧换到 5 号，2 号空出");
        Assert.That(cut.Find("[data-pt=bookmark-tag]").TextContent, Is.EqualTo("书签5"));
    }

    /// <summary>
    /// B63b Q1063 B：入口只对地面／随身合法物品与已建成设施开放——悬停只读、锅里的食材没有入口；地面多批合组收叠时「设为书签」不可用并写原因（S14 D9「可枚举多批的合组先选择具体实卡」，暂用句），
    /// 展开后点选其中一批即可设，绑这一批。
    /// </summary>
    [Test]
    public void Q1063_EntryScope_AndMultiBatchNeedsPick()
    {
        Clean();
        var pot = E.CreateItems(S, "pot", 1, S.Ground).Single();
        var root = E.CreateItems(S, "raw_root", 1, ItemInstance.ContainerOwner(pot.InstanceId)).Single();
        G.Select(Tool(root));
        var inPot = Ctx.RenderComponent<ItemDetail>();
        Assert.That(inPot.FindAll("[data-pt=bookmark-tools]"), Is.Empty, "锅里的东西不在地面／随身卡行");
        G.Select(Tool(pot));
        var peek = Ctx.RenderComponent<ItemDetail>(p => p.Add(x => x.Sel, Tool(pot)).Add(x => x.ReadOnly, true));
        Assert.That(peek.FindAll("[data-pt=bookmark-tools]"), Is.Empty, "同一只锅的悬停只读详情不放入口");
        var potDetail = Ctx.RenderComponent<ItemDetail>();
        Assert.That(potDetail.FindAll("[data-pt=bookmark-set]"), Has.Count.EqualTo(1), "配对：地面的锅（单件）有入口");

        var early = E.CreateItems(S, "berry", 3, S.Ground).Single();
        early.ExpiresAt = S.GameMinute + 360;
        early.ShelfFullMinutes = 1440;
        E.CreateItems(S, "berry", 5, S.Ground);
        G.Notify();
        G.Select(new Selection { Kind = SelectionKind.ItemGroup, Id = "berry", Owner = S.Ground });
        var group = Ctx.RenderComponent<ItemDetail>();
        Assert.That(group.Find("[data-pt=bookmark-set]").HasAttribute("disabled"), Is.True, "收叠的两批合组");
        Assert.That(group.Find("[data-pt=bookmark-blocked]").TextContent, Is.EqualTo("先展开这一组，点选其中一批再设书签。"));

        G.PickDeckBatch(S.Ground, "berry", GameEngine.BatchKeyOf(early));
        group.Render();
        Assert.That(group.Find("[data-pt=bookmark-set]").HasAttribute("disabled"), Is.False, "点选具体一批后可设");
        group.Find("[data-pt=bookmark-set]").Click();
        group.Find("[data-pt=bookmark-pick-key][data-n=\"4\"]").Click();
        Assert.That(S.Bookmarks.Single().Batch, Is.EqualTo(GameEngine.BookmarkBatchOf(early)), "绑的是点选的那一批（早批）");
    }

    /// <summary>B63b 验收「点开已建成火堆可设置书签」：营地火堆详情有「设为书签」，设 1 号；悬停只读的火堆详情没有入口。</summary>
    [Test]
    public void FireDetail_SetBookmark_PeekHasNone()
    {
        var fireId = E.FiresIn(S, S.Ground).First().Id;
        G.Select(new Selection { Kind = SelectionKind.Facility, Id = fireId });
        var cut = Ctx.RenderComponent<FireDetail>(p => p.Add(x => x.FireId, fireId));
        cut.Find("[data-pt=bookmark-set]").Click();
        cut.Find("[data-pt=bookmark-pick-key][data-n=\"1\"]").Click();
        Assert.That(S.Bookmarks.Single().FireId, Is.EqualTo(fireId));
        Assert.That(cut.Find("[data-pt=bookmark-tag]").TextContent, Is.EqualTo("书签1"));
        var peek = Ctx.RenderComponent<FireDetail>(p => p.Add(x => x.FireId, fireId).Add(x => x.ReadOnly, true));
        Assert.That(peek.FindAll("[data-pt=bookmark-tools]"), Is.Empty);
    }

    // ───────────── 数字键与书签按钮定位（S14 D9、D9-01、D9-02） ─────────────

    /// <summary>
    /// S14 D9：普通主界面按 2，在本图选中书签卡并滚到可见；动作只查看——0 分钟、不移物，02 本批次要问题 A：不弹卡下操作窗（右栏显示它的详情）。
    /// </summary>
    [Test]
    public void Key_Locates_SelectsWithoutPopup_ZeroMinutes()
    {
        Clean();
        E.CreateItems(S, "wood", 2, S.Ground);
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        Ok(E.SetBookmark(S, 2, BookmarkTarget.Piece(axe)));
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "2");
        Assert.That((G.Selected.Kind, G.Selected.InstanceId), Is.EqualTo((SelectionKind.Tool, (int?)axe.InstanceId)));
        Assert.That(G.CardPopShown, Is.False, "只选中、不弹卡下操作窗");
        Assert.That(cut.FindAll(".tbar.cact"), Is.Empty);
        Assert.That(G.DetailTab, Is.EqualTo(DetailTab.Object), "右栏显示它的详情");
        Assert.That(cut.Find("#card-sel").GetAttribute("data-card"), Is.EqualTo($"{S.Ground}|hatchet|{axe.InstanceId}"), "选中的就是这把斧");
        Assert.That(Revealed("#card-sel"), Is.True, "滚到可见并给焦点");
        Assert.That((S.GameMinute, axe.Owner), Is.EqualTo((minute, S.Ground)), "0 分钟、无移动");
    }

    /// <summary>
    /// S14 D9 空位与失效的原句：3 号空位「书签3未设置。」；随身石刀设 4 号后放到地面（跨区）按 4 写「书签4的对象当前无法定位。」，不选中地面同名石刀。
    /// 配对：同一张石刀拿回随身后按 4 选中它。
    /// </summary>
    [Test]
    public void Key_EmptyAndLost_Feedback()
    {
        Clean();
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        E.CreateItems(S, "stone_knife", 1, S.Ground);
        Ok(E.SetBookmark(S, 4, BookmarkTarget.Piece(knife)));
        Ok(G.Instant(InstantRequest.Drop(knife.InstanceId, 1)));
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "3");
        Assert.That(cut.Find(".toast span").TextContent, Is.EqualTo("书签3未设置。"));
        Key(cut, "4");
        Assert.That(cut.Find(".toast span").TextContent, Is.EqualTo("书签4的对象当前无法定位。"));
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "不跳到同名新卡");

        Ok(G.Instant(InstantRequest.Pickup(knife.InstanceId, 1)));
        cut.InvokeAsync(G.ClearSelection);
        Key(cut, "4");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(knife.InstanceId));
    }

    /// <summary>
    /// D9-02「被过滤的有效书签清共享筛选后定位」：筛「食物」时地面斧被隐藏，按 2 先清掉地面与随身共用的筛选、再选中斧。
    /// 配对：筛「工具」（斧可见）时按 2 不动筛选。
    /// </summary>
    [Test]
    public void D9_02_FilteredTarget_ClearsSharedFilterThenLocates()
    {
        Clean();
        E.CreateItems(S, "berry", 2, S.Ground);
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        Ok(E.SetBookmark(S, 2, BookmarkTarget.Piece(axe)));
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.ToggleShelfCategory(ShelfViewCopy.Tool));
        Key(cut, "2");
        Assert.That(G.ShelfFilter, Is.EquivalentTo(new[] { "工具" }), "配对：斧没被遮住，筛选不动");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(axe.InstanceId));

        cut.InvokeAsync(G.ClearSelection);
        cut.InvokeAsync(() => G.ResetShelfFilter());
        cut.InvokeAsync(() => G.ToggleShelfCategory(ShelfViewCopy.Food));
        Assert.That(cut.FindAll($"[data-card=\"{S.Ground}|hatchet|{axe.InstanceId}\"]"), Is.Empty, "起点：斧被「食物」筛掉");
        Key(cut, "2");
        Assert.That(G.ShelfFilter, Is.Empty, "实际定位前清除共享筛选");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(axe.InstanceId));
        Assert.That(cut.Find("#card-sel").GetAttribute("data-card"), Is.EqualTo($"{S.Ground}|hatchet|{axe.InstanceId}"), "斧显示出来并选中");
    }

    /// <summary>S14 D9「可枚举多批的合组先选择具体实卡」：按书签定位到收叠牌组里的那一批时展开牌组并选中那一批（亮的是那一批的成员卡）。</summary>
    [Test]
    public void Key_StackInCollapsedDeck_ExpandsAndPicksBatch()
    {
        Clean();
        var early = E.CreateItems(S, "berry", 3, S.Ground).Single();
        early.ExpiresAt = S.GameMinute + 360;
        early.ShelfFullMinutes = 1440;
        var late = E.CreateItems(S, "berry", 5, S.Ground).Single();
        Ok(E.SetBookmark(S, 6, BookmarkTarget.Stack(S.Ground, "berry", null, GameEngine.BookmarkBatchOf(late))));
        var cut = Ctx.RenderComponent<GameScreen>();
        Assert.That(cut.FindAll("[data-pt=deck-expand]"), Has.Count.EqualTo(1), "起点：两批收叠成一组");
        Key(cut, "6");
        Assert.That(cut.FindAll("[data-pt=deck-collapse]").Count, Is.EqualTo(2), "展开了这一组（两张成员卡）");
        Assert.That(G.SelectedBatchKey, Is.EqualTo(GameEngine.BatchKeyOf(late)));
        Assert.That(cut.Find("#card-sel").GetAttribute("data-member"), Is.EqualTo(GameEngine.BatchKeyOf(late)), "亮的是晚批那张");
    }

    /// <summary>D9-01「相邻两座同名火堆不接管对方书签」的界面面：按 1 选中营地火堆并滚到火堆卡（只看，不开加工菜单）。</summary>
    [Test]
    public void Key_Fire_SelectsFireCard_NoMenu()
    {
        var fireId = E.FiresIn(S, S.Ground).First().Id;
        Ok(E.SetBookmark(S, 1, BookmarkTarget.Fire(fireId)));
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "1");
        Assert.That((G.Selected.Kind, G.Selected.Id), Is.EqualTo((SelectionKind.Facility, fireId)));
        Assert.That(G.Panel, Is.Null, "不开设施（加工菜单）");
        Assert.That(Revealed("#" + GameSession.FireCardDomId(fireId)), Is.True);
    }

    /// <summary>
    /// 02 Q1066 A：顶栏面板开着、卡下操作窗（居中局部盘）开着时数字键不触发书签（S14 D9「其他遮罩先处理，书签只在普通主界面且无这些接管时接受」）。
    /// 配对：关掉后同一个键定位。
    /// </summary>
    [Test]
    public void Q1066_PanelOrCardPopOpen_NoBookmark()
    {
        Clean();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        var wood = E.CreateItems(S, "wood", 2, S.Ground).Single();
        Ok(E.SetBookmark(S, 2, BookmarkTarget.Piece(axe)));
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "L");
        Assert.That(G.Panel, Is.EqualTo("log"), "起点：行动日志开着");
        Key(cut, "2");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "面板开着不定位");
        Key(cut, "L");
        Assert.That(G.Panel, Is.Null);

        cut.InvokeAsync(() => G.Select(new Selection { Kind = SelectionKind.ItemGroup, Id = "wood", Owner = S.Ground }));
        Assert.That(G.CardPopShown, Is.True, "起点：点木材打开卡下操作窗");
        Key(cut, "2");
        Assert.That(G.Selected.Id, Is.EqualTo("wood"), "操作窗开着不定位（数字归它的数量框）");

        Key(cut, "Escape");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None));
        Key(cut, "2");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(axe.InstanceId), "配对：普通主界面按 2 定位");
        Assert.That(wood.Owner, Is.EqualTo(S.Ground));
    }

    /// <summary>
    /// S14 D9「数字键采用现有最高输入层优先……菜单……先处理」：游戏菜单开着时按 2 不定位；关菜单后按 2 定位（配对）。
    /// </summary>
    [Test]
    public void D9_02_MenuOpen_DigitNotBookmark()
    {
        Clean();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        Ok(E.SetBookmark(S, 2, BookmarkTarget.Piece(axe)));
        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "Escape");
        Assert.That(G.MenuOpen, Is.True, "起点：Esc 打开游戏菜单");
        Key(cut, "2");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "菜单开着不定位");
        Key(cut, "Escape");
        Assert.That(G.MenuOpen, Is.False);
        Key(cut, "2");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(axe.InstanceId));
    }

    /// <summary>
    /// 数字层是最近打开的一层（02 Q1065 A、本批开发记录）：卡下操作窗开着时在右栏打开数字层，按 7 选号；再打开时 Esc 先收数字层，操作窗留着，下一次 Esc 才收操作窗。
    /// </summary>
    [Test]
    public void NumberLayer_DigitPicks_EscClosesItFirst()
    {
        Clean();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.Select(Tool(axe)));
        Assert.That(G.CardPopShown, Is.True, "起点：点斧打开操作窗");
        cut.Find("[data-pt=bookmark-set]").Click();
        Assert.That(cut.FindAll("[data-pt=bookmark-pick]"), Has.Count.EqualTo(1));
        Key(cut, "7");
        Assert.That(E.BookmarkSlotOf(S, BookmarkTarget.Piece(axe)), Is.EqualTo(7), "数字键在数字层里选号");
        Assert.That(cut.FindAll("[data-pt=bookmark-pick]"), Is.Empty);

        cut.Find("[data-pt=bookmark-set]").Click();
        Assert.That(G.EscOwner, Is.EqualTo(EscOwner.BookmarkPick));
        Key(cut, "Escape");
        Assert.That(cut.FindAll("[data-pt=bookmark-pick]"), Is.Empty, "第一次 Esc 收数字层");
        Assert.That(G.CardPopShown, Is.True, "操作窗留着");
        Assert.That(E.BookmarkSlotOf(S, BookmarkTarget.Piece(axe)), Is.EqualTo(7), "收起不改书签");
        Key(cut, "Escape");
        Assert.That(G.CardPopShown, Is.False, "下一次 Esc 才收操作窗");
    }

    /// <summary>
    /// D9-01：营地与溪流各设 1 号，底栏书签按钮只列当前地图的号（读屏「书签1，{对象名}」、键帽 1），点按与数字键同一定位；回营地按 1 选中营地的卡。
    /// 打开地图浏览不换书签组（面板开着时按钮禁用，Q1066 A）。
    /// </summary>
    [Test]
    public void D9_01_PerMapGroups_FooterButtons()
    {
        Clean();
        var camp = S.Ground;
        var knife = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        Ok(E.SetBookmark(S, 1, BookmarkTarget.Piece(knife)));
        E.DebugTeleport(S, "stream");
        S.WorldEnemies.RemoveAll(w => w.LocationId == "stream");
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        Ok(E.SetBookmark(S, 1, BookmarkTarget.Piece(axe)));
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();
        var go = cut.FindAll("[data-pt=bookmark-go]");
        Assert.That(go.Count, Is.EqualTo(1), "只列本图的号");
        Assert.That((go[0].GetAttribute("aria-label"), go[0].QuerySelector("kbd")!.TextContent), Is.EqualTo(("书签1，简易斧", "1")));
        Key(cut, "M");
        Assert.That(cut.Find("[data-pt=bookmark-go]").HasAttribute("disabled"), Is.True, "地图面板开着时禁用");
        Assert.That(cut.Find("[data-pt=bookmark-go]").GetAttribute("aria-label"), Is.EqualTo("书签1，简易斧"), "浏览地图不换书签组");
        Key(cut, "M");
        cut.Find("[data-pt=bookmark-go]").Click();
        Assert.That(G.Selected.InstanceId, Is.EqualTo(axe.InstanceId));

        cut.InvokeAsync(() => { G.ClearSelection(); E.DebugTeleport(S, camp); G.Notify(); });
        Assert.That(cut.Find("[data-pt=bookmark-go]").GetAttribute("aria-label"), Is.EqualTo("书签1，石刀"));
        Key(cut, "1");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(knife.InstanceId), "回营地按 1 选中营地石刀");
    }

    // ───────────── 原位灰卡（B63b Q1064 裁定与验收） ─────────────

    /// <summary>
    /// B63b 验收：给地面的一把斧头设 2 号，把斧头捡进随身。地面原位（石刀与木材之间）出现斧的灰卡（读屏「书签2，简易斧」、写「书签2」），随身只有实际捡起的一把；
    /// 同一地点按 2 定位到灰卡（高亮、滚到可见，不选中随身那把）；灰卡上「移除书签」后灰卡消失、书签表空。
    /// </summary>
    [Test]
    public void Acceptance_GhostAtOriginalSpot_LocateAndRemove()
    {
        Clean();
        var knife = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        E.CreateItems(S, "wood", 2, S.Ground);
        S.Layout[S.Ground] = new List<string> { $"{S.Ground}|stone_knife|{knife.InstanceId}", $"{S.Ground}|hatchet|{axe.InstanceId}", $"{S.Ground}|wood" };
        Ok(E.SetBookmark(S, 2, BookmarkTarget.Piece(axe)));
        Ok(G.Instant(InstantRequest.Pickup(axe.InstanceId, 1)));

        var ground = Ground();
        var names = ground.FindAll(".row-scroll .k2-name").Select(e => e.TextContent.Trim()).ToList();
        Assert.That(names, Is.EqualTo(new[] { "石刀", "简易斧", "木材" }), "灰卡在原位");
        var ghost = ground.Find("[data-pt=bookmark-ghost]");
        Assert.That((ghost.GetAttribute("data-bm"), ghost.GetAttribute("aria-label"), ghost.QuerySelector("[data-pt=bookmark-ghost-tag]")!.TextContent),
            Is.EqualTo(("2", "书签2，简易斧", "书签2")));
        Assert.That(ghost.HasAttribute("data-drag") || ghost.HasAttribute("data-card") || ghost.HasAttribute("data-drop"), Is.False, "灰卡无拾取、拖动或使用");
        var carried = Carried();
        Assert.That(carried.FindAll(".row-scroll .k2-name").Count(e => e.TextContent.Trim() == "简易斧"), Is.EqualTo(1), "随身只有实际捡起的一把");

        var cut = Ctx.RenderComponent<GameScreen>();
        Key(cut, "2");
        Assert.That(G.BookmarkGhostLocated, Is.EqualTo(2));
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "不选中随身实物");
        Assert.That(cut.Find("[data-pt=bookmark-ghost]").ClassList.Contains("bm-located"), Is.True);
        Assert.That(Revealed(GameSession.BookmarkGhostSelector(2)), Is.True);

        cut.Find("[data-pt=bookmark-ghost-remove]").Click();
        Assert.That(cut.FindAll("[data-pt=bookmark-ghost]"), Is.Empty, "移除 2 号后灰卡消失");
        Assert.That(S.Bookmarks, Is.Empty);
    }

    /// <summary>02 本批次要问题 A：灰卡不是物品，筛选不隐藏它；行排序（按名称）时排在行尾。配对：原顺序时在原位。</summary>
    [Test]
    public void Ghost_NotFiltered_SortedToRowEnd()
    {
        Clean();
        var axe = E.CreateItems(S, "hatchet", 1, S.Ground).Single();
        E.CreateItems(S, "wood", 2, S.Ground);
        E.CreateItems(S, "berry", 2, S.Ground);
        S.Layout[S.Ground] = new List<string> { $"{S.Ground}|hatchet|{axe.InstanceId}", $"{S.Ground}|wood", $"{S.Ground}|berry" };
        Ok(E.SetBookmark(S, 3, BookmarkTarget.Piece(axe)));
        Ok(G.Instant(InstantRequest.Pickup(axe.InstanceId, 1)));
        var ground = Ground();
        List<string> Names() => ground.FindAll(".row-scroll .k2-name").Select(e => e.TextContent.Trim()).ToList();
        Assert.That(Names(), Is.EqualTo(new[] { "简易斧", "木材", "野果" }), "原顺序：原位（第一张）");
        G.SetShelfSort(S.Ground, ShelfSort.Name);
        ground.Render();
        Assert.That(Names(), Is.EqualTo(new[] { "木材", "野果", "简易斧" }), "按名称：灰卡在行尾（木 mu < 野 ye）");
        G.SetShelfSort(S.Ground, ShelfSort.Manual);
        G.ToggleShelfCategory(ShelfViewCopy.Food);
        ground.Render();
        Assert.That(Names(), Is.EqualTo(new[] { "简易斧", "野果" }), "筛「食物」：木材隐藏，灰卡照常显示");
    }

    // ───────────── 帮助 ─────────────

    /// <summary>S14 D9「帮助『在当前地图按 1—9，可选中对应书签里的卡片。』同次交付」：系统说明「卡片、选择与转移」条目里有这句。</summary>
    [Test]
    public void Help_Line()
    {
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenHelp("basics", "cards"));
        Assert.That(cut.Find(".help-article").TextContent, Does.Contain("在当前地图按 1—9，可选中对应书签里的卡片。"));
    }
}
