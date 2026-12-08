using AngleSharp.Dom;
using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B63a2 卡行分类筛选与排序（网页壳）：S14 D10（共享「筛选」、八类多选、零类＝全部、「重置筛选」、无匹配原句、切地图／读档回全部、遮罩期间不接收）、
/// S14 D19（每行「排序」：「原顺序」「按名称」「按新鲜度」，只重排本行）、S07 D10／D19（筛掉选中卡收尾、排序中同区纯手排不可用）、
/// 验收 D10-01／02、D19-01／02／03；02 Q1062 A（随身暗格）、Q1210—Q1216 A。D18、D20、D21、D23、D24 回归见 B63a2RegressionUiTests。
/// 起点用内核 CreateItems／Debug* 造，之后点真实的按钮、勾选框，或走拖放控制器 DragController；断玩家看到的文字、属性与状态。
/// </summary>
public class B63a2ShelfViewUiTests : WebTestBase
{
    /// <summary>营地地面与随身清空（开局两只水瓶在营地地面）。</summary>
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

    /// <summary>行里画出的卡名（从左到右）。</summary>
    private static List<string> Names(IRenderedComponent<ItemShelf> cut) =>
        cut.FindAll(".row-scroll .k2-name").Select(e => e.TextContent.Trim()).ToList();

    /// <summary>打开地面行的「筛选」并勾选／取消一个类别。</summary>
    private static void Cat(IRenderedComponent<ItemShelf> ground, string category)
    {
        if (ground.FindAll("[data-pt=shelf-filter-pop]").Count == 0) ground.Find("[data-pt=shelf-filter]").Click();
        ground.Find($"[data-pt='shelf-cat-{category}'] input").Change(true);
    }

    /// <summary>本行「排序」选一项。</summary>
    private static void Sort(IRenderedComponent<ItemShelf> row, ShelfSort sort)
    {
        row.Find("[data-pt=shelf-sort]").Click();
        row.Find($"[data-pt=shelf-sort-{sort}]").Click();
    }

    private ItemInstance Fresh(string itemId, int count, string owner, int remaining, int full)
    {
        var i = E.CreateItems(S, itemId, count, owner).Single();
        i.ExpiresAt = S.GameMinute + remaining;
        i.ShelfFullMinutes = full;
        return i;
    }

    // ───────────── D10 共享筛选 ─────────────

    /// <summary>
    /// D10-01：选「食物」时地面与随身同时只显示食物；切换到「工具」后两行同时更新；卡位、重量和来源不变（随身行首说明里的公斤数与「n/5张卡」不变），
    /// 各行排序仍能分别设置。配对：选之前两行都有非食物卡。
    /// </summary>
    [Test]
    public void D10_01_FoodThenTool_BothRows()
    {
        Clean();
        E.CreateItems(S, "berry", 2, S.Ground);
        E.CreateItems(S, "wood", 2, S.Ground);
        E.CreateItems(S, "stone_knife", 1, S.Ground);
        E.CreateItems(S, "cooked_meat", 1, ItemInstance.Carried);
        var lighter = E.CreateItems(S, "lighter", 1, ItemInstance.Carried).Single();
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        S.Layout[ItemInstance.Carried] = new List<string> { "carried|cooked_meat", $"carried|lighter|{lighter.InstanceId}", "carried|stone" };   // 起点：随身手排
        G.Notify();
        var g = Ground();
        var c = Carried();
        Assert.That(Names(g), Is.EqualTo(new[] { "野果", "木材", "石刀" }), "地面无手排时按配置顺序（先堆叠物后工具，GameEngine.NaturalCards）");
        Assert.That(Names(c), Is.EqualTo(new[] { "烤肉", "打火器", "石块" }));
        var carriedTag = c.Find(".row-tag").GetAttribute("aria-label");
        Assert.That(carriedTag, Does.Contain("3/5张卡"), "起点：随身 3 张根卡（S06 §8 五张）");

        Cat(g, "食物");
        c.Render();
        Assert.That(Names(g), Is.EqualTo(new[] { "野果" }));
        Assert.That(Names(c), Is.EqualTo(new[] { "烤肉" }));
        Assert.That(c.Find(".row-tag").GetAttribute("aria-label"), Is.EqualTo(carriedTag), "重量与卡位按全部实物（S14 D10）");

        Cat(g, "食物");
        Cat(g, "工具");
        c.Render();
        Assert.That(Names(g), Is.EqualTo(new[] { "石刀" }));
        Assert.That(Names(c), Is.EqualTo(new[] { "打火器" }));

        Sort(g, ShelfSort.Name);
        c.Render();
        Assert.That(G.ShelfSortOf(S.Ground), Is.EqualTo(ShelfSort.Name));
        Assert.That(G.ShelfSortOf(ItemInstance.Carried), Is.EqualTo(ShelfSort.Manual), "排序各行分开");
        Assert.That(S.Items.Count(i => i.IsCarried), Is.EqualTo(3), "筛选不动实物");
    }

    /// <summary>
    /// D10-02：无匹配显示「没有符合筛选的物品。」；「重置筛选」返回全部；真正无物时沿原空态（地面「这里暂时没有散落物品」，随身只有空位）。
    /// 随身无匹配时同一句在卡位上方（02 Q1062 A）。
    /// </summary>
    [Test]
    public void D10_02_NoMatch_Reset_RealEmpty()
    {
        Clean();
        E.CreateItems(S, "wood", 2, S.Ground);
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        G.Notify();
        var g = Ground();
        var c = Carried();
        Assert.That(g.FindAll("[data-pt=shelf-nomatch]"), Is.Empty, "配对：没筛时没有这句");
        Cat(g, "食物");
        c.Render();
        Assert.That(g.Find("[data-pt=shelf-nomatch]").TextContent.Trim(), Is.EqualTo("没有符合筛选的物品。"));
        Assert.That(c.Find("[data-pt=shelf-nomatch]").TextContent.Trim(), Is.EqualTo("没有符合筛选的物品。"));
        Assert.That(g.Markup, Does.Not.Contain("这里暂时没有散落物品"), "有物被筛掉不是原空态");

        g.Find("[data-pt=shelf-filter-reset]").Click();
        c.Render();
        Assert.That(G.ShelfFilter, Is.Empty);
        Assert.That(Names(g), Is.EqualTo(new[] { "木材" }));
        Assert.That(Names(c), Is.EqualTo(new[] { "石块" }));
        Assert.That(g.FindAll("[data-pt=shelf-nomatch]").Count + c.FindAll("[data-pt=shelf-nomatch]").Count, Is.EqualTo(0));

        // 真正无物：筛选中仍是原空态
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        Cat(g, "食物");
        c.Render();
        Assert.That(g.Markup, Does.Contain("这里暂时没有散落物品"));
        Assert.That(g.FindAll("[data-pt=shelf-nomatch]"), Is.Empty);
        Assert.That(c.FindAll("[data-pt=shelf-nomatch]"), Is.Empty);
        Assert.That(c.FindAll(".slot-free"), Has.Count.EqualTo(5), "随身原五个空位");
    }

    /// <summary>
    /// D10-02／D19-03：切到其他地图（换地点、进屋）共享筛选回「全部」、两行排序回「原顺序」；回标题再开新局（与读档同一套界面重置）也一样。
    /// 配对：同一地图里重画、开关面板后仍保留。
    /// </summary>
    [Test]
    public void D10_02_D19_03_MapChange_AndNewSession_Reset()
    {
        Clean();
        E.CreateItems(S, "berry", 1, S.Ground);
        G.Notify();
        var g = Ground();
        Cat(g, "食物");
        Sort(g, ShelfSort.Name);
        Sort(Carried(), ShelfSort.Fresh);
        G.OpenPanel("log");
        G.OpenPanel(null);
        g.Render();
        Assert.That((G.ShelfFilter.Count, G.ShelfSortOf(S.Ground), G.ShelfSortOf(ItemInstance.Carried)), Is.EqualTo((1, ShelfSort.Name, ShelfSort.Fresh)), "同一地图保留");

        var home = S.CurrentLocation;
        E.DebugMapTeleport(S, "w11_orchard");
        G.Notify();
        Assert.That((G.ShelfFilter.Count, G.ShelfSortOf(S.Ground), G.ShelfSortOf(ItemInstance.Carried)), Is.EqualTo((0, ShelfSort.Manual, ShelfSort.Manual)), "换地点回全部、原顺序");

        g = Ground();
        Cat(g, "食物");
        E.DebugMapTeleport(S, home);
        G.Notify();
        Assert.That(G.ShelfFilter, Is.Empty, "回到原地点也是全部（不按旧地图记）");

        Cat(Ground(), "工具");
        Sort(Ground(), ShelfSort.Name);
        G.BackToTitle();
        G.NewGame();
        Assert.That((G.ShelfFilter.Count, G.ShelfSortOf(S.Ground)), Is.EqualTo((0, ShelfSort.Manual)), "新会话（读档／新局）回全部、原顺序");
    }

    /// <summary>进出屋内算切地图（当前地面 owner 换成屋内地面）：筛选回全部。</summary>
    [Test]
    public void D10_02_EnterSafehouse_Resets()
    {
        S.Progress.Flags.Add("hub_registered");
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"), "起点核对：营地建屋");
        Clean();
        var g = Ground();
        Cat(g, "材料");
        Assert.That(G.ShelfFilter.Count, Is.EqualTo(1));
        G.EngineDo(() => E.EnterSafehouse(S));
        Assert.That(S.CurrentZone, Is.EqualTo(GameState.SafehouseZone));
        Assert.That(G.ShelfFilter, Is.Empty);
    }

    // ───────────── Q1062 随身暗格 ─────────────

    /// <summary>
    /// 02 Q1062 A：随身野果 22（同批超堆叠占 2 格）、烤肉、打火器共 4 格；筛「工具」后命中的打火器靠前，后面画 3 个无字暗格（被筛掉的 2＋1 格），
    /// 再按真实空余画 1 个「空位」；暗格无悬停、读屏忽略（Q1210 A）。配对：不筛时没有暗格。
    /// </summary>
    [Test]
    public void Q1062_CarriedHiddenSlots_DarkCells()
    {
        Clean();
        E.CreateItems(S, "berry", 22, ItemInstance.Carried);
        E.CreateItems(S, "cooked_meat", 1, ItemInstance.Carried);
        E.CreateItems(S, "lighter", 1, ItemInstance.Carried);
        G.Notify();
        var c = Carried();
        Assert.That(c.FindAll("[data-pt=slot-hidden]"), Is.Empty);
        Assert.That(c.FindAll(".slot-free"), Has.Count.EqualTo(1), "起点：4 格已用，空 1 格");
        Cat(Ground(), "工具");
        c.Render();
        Assert.That(Names(c), Is.EqualTo(new[] { "打火器" }));
        var dark = c.FindAll("[data-pt=slot-hidden]");
        Assert.That(dark, Has.Count.EqualTo(3));
        Assert.That(dark.All(d => d.GetAttribute("aria-hidden") == "true" && d.GetAttribute("title") == null && d.TextContent.Length == 0), Is.True);
        Assert.That(c.FindAll(".slot-free"), Has.Count.EqualTo(1), "空位只按真实空余");
        var kids = c.Find(".row-scroll").Children.Select(k => k.ClassList.Contains("slot-hidden") ? "暗" : k.ClassList.Contains("slot-free") ? "空" : "卡").ToList();
        Assert.That(kids, Is.EqualTo(new[] { "卡", "暗", "暗", "暗", "空" }), "命中的卡靠前连排");
    }

    // ───────────── Q1210 读屏名与高亮 ─────────────

    /// <summary>
    /// 02 Q1210 A：按钮只写「筛选」「排序」（不加字），启用时高亮；读屏名「筛选，已选{n}类」「{行名}排序：{选项}」。菜单里八类逐字按 S06 D10 表、
    /// 三个选项「原顺序」「按名称」「按新鲜度」（S14 D19）。随身行只有「排序」，「筛选」是地面与随身共用的一个入口（S14 D10）。
    /// </summary>
    [Test]
    public void Q1210_Labels_Aria_Highlight()
    {
        Clean();
        var g = Ground();
        var c = Carried();
        var f = g.Find("[data-pt=shelf-filter]");
        Assert.That((f.TextContent.Trim(), f.GetAttribute("aria-label"), f.ClassList.Contains("on")), Is.EqualTo(("筛选", "筛选，已选0类", false)));
        Assert.That(c.FindAll("[data-pt=shelf-filter]"), Is.Empty, "随身行没有第二个筛选入口");
        f.Click();
        Assert.That(g.FindAll("[data-pt=shelf-filter-pop] label").Select(l => l.TextContent.Trim()),
            Is.EqualTo(new[] { "食物", "水与容器", "材料", "工具", "装备", "武器与弹药", "医疗", "其他" }));
        Assert.That(g.Find("[data-pt=shelf-filter-reset]").TextContent.Trim(), Is.EqualTo("重置筛选"));
        Cat(g, "食物");
        Cat(g, "医疗");
        f = g.Find("[data-pt=shelf-filter]");
        Assert.That((f.TextContent.Trim(), f.GetAttribute("aria-label"), f.ClassList.Contains("on")), Is.EqualTo(("筛选", "筛选，已选2类", true)));

        var s = c.Find("[data-pt=shelf-sort]");
        Assert.That((s.TextContent.Trim(), s.GetAttribute("aria-label"), s.ClassList.Contains("on")), Is.EqualTo(("排序", "随身物品排序：原顺序", false)));
        s.Click();
        Assert.That(c.FindAll("[data-pt=shelf-sort-pop] [role=menuitemradio]").Select(b => b.TextContent.Trim()), Is.EqualTo(new[] { "原顺序", "按名称", "按新鲜度" }));
        c.Find("[data-pt=shelf-sort-Fresh]").Click();
        s = c.Find("[data-pt=shelf-sort]");
        Assert.That((s.TextContent.Trim(), s.GetAttribute("aria-label"), s.ClassList.Contains("on")), Is.EqualTo(("排序", "随身物品排序：按新鲜度", true)));
        Assert.That(c.FindAll("[data-pt=shelf-sort-pop]"), Is.Empty, "选好即收起");
        Assert.That(g.Find("[data-pt=shelf-sort]").GetAttribute("aria-label"), Is.EqualTo("当前地面排序：原顺序"), "地面不受影响");
    }

    // ───────────── D19 每行排序 ─────────────

    /// <summary>
    /// D19-01：地面按名称只重排当前可见项；切随身按新鲜度，地面保持名称排序；把地面切回「原顺序」恢复自己的手排（手排 Layout 一直没变）。
    /// 地面手排 野果、石刀、木材、9mm弹 → 按名称 9mm弹、木材、石刀、野果（Q1061 A）；随身 烤肉 50%、野果 25% → 按新鲜度 野果、烤肉。
    /// </summary>
    [Test]
    public void D19_01_RowsIndependent_BackToManual()
    {
        Clean();
        E.CreateItems(S, "berry", 2, S.Ground);
        var knife = E.CreateItems(S, "stone_knife", 1, S.Ground).Single();
        E.CreateItems(S, "wood", 2, S.Ground);
        E.CreateItems(S, "ammo_9mm", 3, S.Ground);
        S.Layout[S.Ground] = new List<string> { $"{S.Ground}|berry", $"{S.Ground}|stone_knife|{knife.InstanceId}", $"{S.Ground}|wood", $"{S.Ground}|ammo_9mm" };
        Fresh("cooked_meat", 1, ItemInstance.Carried, 720, 1440);
        Fresh("berry", 1, ItemInstance.Carried, 360, 1440);
        G.Notify();
        var layout = S.Layout[S.Ground].ToList();
        var g = Ground();
        var c = Carried();
        Assert.That(Names(g), Is.EqualTo(new[] { "野果", "石刀", "木材", "9mm弹" }));
        Sort(g, ShelfSort.Name);
        Assert.That(Names(g), Is.EqualTo(new[] { "9mm弹", "木材", "石刀", "野果" }));
        Sort(c, ShelfSort.Fresh);
        g.Render();
        Assert.That(Names(c), Is.EqualTo(new[] { "野果", "烤肉" }));
        Assert.That(Names(g), Is.EqualTo(new[] { "9mm弹", "木材", "石刀", "野果" }), "地面保持名称排序");
        Sort(g, ShelfSort.Manual);
        Assert.That(Names(g), Is.EqualTo(new[] { "野果", "石刀", "木材", "9mm弹" }), "切回原顺序恢复手排");
        Assert.That(S.Layout[S.Ground], Is.EqualTo(layout), "排序不回写手排");
    }

    /// <summary>
    /// D19-02：新鲜度 25%、80%、无公开百分比的卡依次呈现；两张同值沿原手排；合组（地面野果两批牌组）只读正面批次 25%（02 Q1212 A 整组一个单元）。
    /// 地面手排：木材、生肉（80%）、野果牌组（正面 25%＋另一批 100%）、烤肉（25%）。
    /// </summary>
    [Test]
    public void D19_02_ByFresh_Order_DeckFront()
    {
        Clean();
        E.CreateItems(S, "wood", 1, S.Ground);
        Fresh("raw_meat", 1, S.Ground, 1152, 1440);
        Fresh("berry", 2, S.Ground, 360, 1440);
        Fresh("berry", 3, S.Ground, 1440, 1440);
        Fresh("cooked_meat", 1, S.Ground, 360, 1440);
        S.Layout[S.Ground] = new List<string> { $"{S.Ground}|wood", $"{S.Ground}|raw_meat", $"{S.Ground}|berry", $"{S.Ground}|cooked_meat" };
        G.Notify();
        var g = Ground();
        Assert.That(g.FindAll("[data-pt=ground-deck]"), Has.Count.EqualTo(1), "起点：野果两批成牌组");
        Sort(g, ShelfSort.Fresh);
        Assert.That(Names(g), Is.EqualTo(new[] { "野果", "烤肉", "生肉", "木材" }));
        // 展开牌组：成员在组内连排，整组仍在原位（Q1212 A）
        g.Find("[data-pt=deck-expand]").Click();
        Assert.That(Names(g), Is.EqualTo(new[] { "野果", "野果", "烤肉", "生肉", "木材" }));
        Assert.That(g.FindAll(".row-scroll .k2-l2").Select(e => e.TextContent.Trim()).Take(3), Is.EqualTo(new[] { "新鲜度25%", "新鲜度100%", "新鲜度25%" }));
    }

    /// <summary>
    /// D19-03（S07 D19）：非原顺序时同区纯手排插入线不可用——起拖时本行插入线落点是静默拒绝（不高亮、不提示），松手不改手排；合法跨区移动仍有效，
    /// 排序中的目标行不画插入线、只亮整行（02 Q1216 A），物品照原规则接在手排末尾。配对：原顺序时同区是「调整顺序」、松手确实改手排。
    /// </summary>
    [Test]
    public void D19_03_SortedRow_NoReorder_CrossZoneOk()
    {
        Clean();
        E.CreateItems(S, "wood", 2, S.Ground);
        E.CreateItems(S, "berry", 2, S.Ground);
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        var lighter = E.CreateItems(S, "lighter", 1, ItemInstance.Carried).Single();
        S.Layout[S.Ground] = new List<string> { $"{S.Ground}|wood", $"{S.Ground}|berry" };
        S.Layout[ItemInstance.Carried] = new List<string> { "carried|stone", $"carried|lighter|{lighter.InstanceId}" };   // 起点：随身已有手排
        G.Notify();
        var drag = new DragController(G);
        var zg = $"zone:{S.Ground}";
        var src = $"card:{S.Ground}|berry";

        var m0 = JObject.Parse(drag.DragBegin(src, new[] { zg, "zone:carried" }));
        Assert.That((string?)m0[zg]!["kind"], Is.EqualTo("reorder"), "配对：原顺序时同区可调整顺序");
        Assert.That((bool)m0[zg]!["line"]!, Is.True);
        Assert.That((bool)JObject.Parse(drag.DragDrop(src, zg, 0, false))["ok"]!, Is.True);
        Assert.That(E.OrderedCards(S, S.Ground), Is.EqualTo(new[] { $"{S.Ground}|berry", $"{S.Ground}|wood" }), "配对：松手确实改了手排");

        Sort(Ground(), ShelfSort.Name);
        var m1 = JObject.Parse(drag.DragBegin(src, new[] { zg, "zone:carried" }));
        Assert.That(((bool)m1[zg]!["ok"]!, (string?)m1[zg]!["kind"], (string?)m1[zg]!["reason"]), Is.EqualTo((false, "quiet", "")));
        var r = JObject.Parse(drag.DragDrop(src, zg, 1, false));
        Assert.That(((bool)r["ok"]!, (string?)r["reason"]), Is.EqualTo((false, "")), "松手静默");
        Assert.That(E.OrderedCards(S, S.Ground), Is.EqualTo(new[] { $"{S.Ground}|berry", $"{S.Ground}|wood" }), "手排没变");
        Assert.That(((bool)m1["zone:carried"]!["ok"]!, (bool)m1["zone:carried"]!["line"]!), Is.EqualTo((true, true)), "随身仍是原顺序：跨区有插入线");

        Sort(Carried(), ShelfSort.Name);
        var m2 = JObject.Parse(drag.DragBegin(src, new[] { "zone:carried" }));
        Assert.That(((bool)m2["zone:carried"]!["ok"]!, (bool)m2["zone:carried"]!["line"]!), Is.EqualTo((true, false)), "排序中的目标行只亮整行");
        Assert.That((bool)JObject.Parse(drag.DragDrop(src, "zone:carried", 0, false))["ok"]!, Is.True, "跨区拾取仍有效");
        Assert.That(E.OrderedCards(S, ItemInstance.Carried).Last(), Is.EqualTo("carried|berry"), "新卡接在随身手排末尾");
        Assert.That(S.Items.Where(i => i.IsCarried && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(1));
    }

    /// <summary>
    /// 筛选中「原顺序」的随身同区插入线（S14 D10 筛选不改原摆放）：手排 石块、打火器、石刀，筛「工具」只见 打火器、石刀；把石刀拖到可见第 0 位（打火器前），
    /// 手排变成 石块、石刀、打火器（被筛掉的石块原位不动）。
    /// </summary>
    [Test]
    public void D10_FilteredManualReorder_KeepsHiddenInPlace()
    {
        Clean();
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        var lighter = E.CreateItems(S, "lighter", 1, ItemInstance.Carried).Single();
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        var kl = $"carried|lighter|{lighter.InstanceId}";
        var kk = $"carried|stone_knife|{knife.InstanceId}";
        S.Layout[ItemInstance.Carried] = new List<string> { "carried|stone", kl, kk };
        G.Notify();
        Cat(Ground(), "工具");
        var drag = new DragController(G);
        Assert.That((bool)JObject.Parse(drag.DragDrop($"card:{kk}", "zone:carried", 0, false))["ok"]!, Is.True);
        Assert.That(E.OrderedCards(S, ItemInstance.Carried), Is.EqualTo(new[] { "carried|stone", kk, kl }));
    }

    /// <summary>
    /// 同上，地面行（按牌组整组换算，S14 Q1200）：手排 木材、野果、生肉，筛「食物」只见 野果、生肉；把生肉拖到可见第 0 位（野果前），
    /// 手排变成 木材、生肉、野果（被筛掉的木材原位不动）。
    /// </summary>
    [Test]
    public void D10_FilteredManualReorder_Ground()
    {
        Clean();
        E.CreateItems(S, "wood", 1, S.Ground);
        E.CreateItems(S, "berry", 1, S.Ground);
        E.CreateItems(S, "raw_meat", 1, S.Ground);
        S.Layout[S.Ground] = new List<string> { $"{S.Ground}|wood", $"{S.Ground}|berry", $"{S.Ground}|raw_meat" };
        G.Notify();
        Cat(Ground(), "食物");
        var drag = new DragController(G);
        Assert.That((bool)JObject.Parse(drag.DragDrop($"card:{S.Ground}|raw_meat", $"zone:{S.Ground}", 0, false))["ok"]!, Is.True);
        Assert.That(E.OrderedCards(S, S.Ground), Is.EqualTo(new[] { $"{S.Ground}|wood", $"{S.Ground}|raw_meat", $"{S.Ground}|berry" }));
    }

    // ───────────── Q1211 被筛掉的选中卡 ─────────────

    /// <summary>
    /// 02 Q1211 A（S07 D10「筛选中如当前选中卡被主动隐藏，结束该卡的临时候选或预览并回归合法焦点」）：选中地面野果后筛「工具」，
    /// 卡下操作条收起、选中清掉、右栏回人物页；配对：选中随身打火器时筛「工具」，选中保留。
    /// </summary>
    [Test]
    public void Q1211_HiddenSelectedCard_Cleared_VisibleKept()
    {
        Clean();
        E.CreateItems(S, "berry", 2, S.Ground);
        var lighter = E.CreateItems(S, "lighter", 1, ItemInstance.Carried).Single();
        G.Notify();
        var g = Ground();
        g.Find("[data-pt=card-berry]").Click();
        Assert.That((G.Selected.Kind, G.DetailTab), Is.EqualTo((SelectionKind.ItemGroup, DetailTab.Object)), "起点：选中野果");
        Assert.That(g.FindAll(".card-col.open"), Has.Count.EqualTo(1));
        Cat(g, "工具");
        Assert.That((G.Selected.Kind, G.DetailTab, G.SelectedBatchKey), Is.EqualTo((SelectionKind.None, DetailTab.Character, (string?)null)));
        Assert.That(g.FindAll(".card-col.open"), Is.Empty);
        Assert.That(g.FindAll("[data-pt=shelf-filter-pop]"), Has.Count.EqualTo(1), "筛选菜单还开着（焦点留在筛选控件）");

        g.Find("[data-pt=shelf-filter-reset]").Click();
        var c = Carried();
        c.Find("[data-pt=card-lighter]").Click();
        Assert.That((G.Selected.Kind, G.Selected.InstanceId), Is.EqualTo((SelectionKind.Tool, (int?)lighter.InstanceId)));
        Cat(g, "工具");
        Assert.That((G.Selected.Kind, G.Selected.InstanceId), Is.EqualTo((SelectionKind.Tool, (int?)lighter.InstanceId)), "命中的选中卡不动");
    }

    /// <summary>
    /// M1341 试玩修复 S1（S07 D10「结束该卡的临时候选或预览」，与 02 Q1211 A 同一收尾）：点地面野果、× 关掉操作窗后指针停在野果上（右栏临时预览野果），
    /// 再筛「工具」——野果被隐藏，临时预览结束，右栏不再是野果、回默认页。
    /// </summary>
    [Test]
    public void S1_HiddenPeekCard_PreviewEnds()
    {
        Clean();
        E.CreateItems(S, "berry", 2, S.Ground);
        E.CreateItems(S, "lighter", 1, ItemInstance.Carried);
        G.Notify();
        var g = Ground();
        var rail = Ctx.RenderComponent<DetailPanel>();
        g.Find("[data-pt=card-berry]").Click();
        G.ClosePop();
        G.ClearSelection();
        var key = g.Find("[data-pt=card-berry]").GetAttribute("data-peek");
        G.PeekEnter(key);
        rail.Render();
        Assert.That((G.PeekKeyNow, RailTitle(rail)), Is.EqualTo((key, "野果 ×2")), "起点：右栏临时预览野果（标题带总数）");
        Cat(g, "工具");
        rail.Render();
        Assert.That(G.PeekKeyNow, Is.Null, "被筛掉的卡的预览结束");
        Assert.That(RailTitles(rail).Where(t => t.StartsWith("野果")), Is.Empty, "右栏不再停在野果");
        Assert.That(G.DetailTab, Is.EqualTo(DetailTab.Character), "回默认页（人物）");
    }

    /// <summary>配对（S1 反向）：预览的是随身打火器（工具），筛「工具」后打火器仍可见，预览保留、右栏仍是打火器。</summary>
    [Test]
    public void S1_Pair_VisiblePeekCard_PreviewKept()
    {
        Clean();
        E.CreateItems(S, "berry", 2, S.Ground);
        E.CreateItems(S, "lighter", 1, ItemInstance.Carried);
        G.Notify();
        var g = Ground();
        var c = Carried();
        var rail = Ctx.RenderComponent<DetailPanel>();
        var key = c.Find("[data-pt=card-lighter]").GetAttribute("data-peek");
        G.PeekEnter(key);
        rail.Render();
        Assert.That((G.PeekKeyNow, RailTitle(rail)), Is.EqualTo((key, "打火器")), "起点：右栏临时预览打火器");
        Cat(g, "工具");
        rail.Render();
        Assert.That((G.PeekKeyNow, RailTitle(rail)), Is.EqualTo((key, "打火器")), "仍可见的卡预览不动");
    }

    private static string RailTitle(IRenderedComponent<DetailPanel> rail) => rail.Find(".rail-page .rail-head h2").TextContent.Trim();
    private static List<string> RailTitles(IRenderedComponent<DetailPanel> rail) => rail.FindAll(".rail-page .rail-head h2").Select(h => h.TextContent.Trim()).ToList();

    // ───────────── Q1213 被筛掉的牌组 ─────────────

    /// <summary>
    /// 02 Q1213 A：筛选隐藏牌组不算「组消失」——地面两把石刀展开后筛「食物」再重置，牌组仍是展开的（两张成员卡、角位「堆叠」），本会话收展键没被清。
    /// 配对：起点确实展开。
    /// </summary>
    [Test]
    public void Q1213_HiddenDeck_KeepsOpenState()
    {
        Clean();
        E.CreateItems(S, "stone_knife", 2, S.Ground);
        E.CreateItems(S, "berry", 1, S.Ground);
        G.Notify();
        var g = Ground();
        g.Find("[data-pt=deck-expand]").Click();
        var key = $"{S.Ground}|stone_knife|";
        Assert.That(G.DeckOpen(key), Is.True, "起点：展开");
        Assert.That(g.FindAll("[data-pt=deck-collapse]"), Has.Count.EqualTo(2));
        Cat(g, "食物");
        Assert.That(g.FindAll("[data-pt=ground-deck]"), Is.Empty, "组被筛掉");
        g.Render();
        Assert.That(G.DeckOpen(key), Is.True, "隐藏不清展开键");
        g.Find("[data-pt=shelf-filter-reset]").Click();
        g.Render();
        Assert.That(g.FindAll("[data-pt=deck-collapse]"), Has.Count.EqualTo(2), "恢复后仍展开");
    }

    // ───────────── 遮罩 ─────────────

    /// <summary>D10-02「拖拽或遮罩时不能通过筛选让背景接单」：对白锁或中央进度遮罩时两行 inert（筛选、排序按钮随行不接收）；配对：常态没有 inert。</summary>
    [Test]
    public void D10_02_MaskedRow_Inert()
    {
        Clean();
        var g = Ground();
        Assert.That(g.Find("[data-pt=shelf-ground]").HasAttribute("inert"), Is.False);
        Assert.That(g.Find("[data-pt=shelf-ground] [data-pt=shelf-filter]"), Is.Not.Null, "筛选入口在地面行里（随行 inert）");
        Assert.That(E.Start(S, ActionRequest.Wait(30)).Ok, Is.True);
        G.Notify();
        g.Render();
        Assert.That(G.ProgressBgInert, Is.True, "起点：进度遮罩");
        Assert.That(g.Find("[data-pt=shelf-ground]").HasAttribute("inert"), Is.True);
    }
}
