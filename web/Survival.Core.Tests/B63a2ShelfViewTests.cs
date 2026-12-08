using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B63a2 卡行分类筛选与排序（内核只读视图）：S06 D10 八类表（2026-11-19 交互融合 D6、D10 节）、S06 D19、S14 D10／D19、S14 文首 Q1200；
/// 02 Q1061（名称排序按 A）、Q1212／Q1214／Q1215（本批次要缺口按 A）。期望写字面量并注明出处；起点用 CreateItems／SplitOff 造
/// （到期、完整保鲜时长、预留、手排顺序直接设上），结果都经 ShelfCategory／ShelfUnits／ShelfView／ShelfDropIndex 只读函数得到。
/// </summary>
public class B63a2ShelfViewTests : TestBase
{
    /// <summary>营地地面与随身清空。</summary>
    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.IsCarried);
        return s;
    }

    private static string Key(GameState s, string itemId) => $"{s.Ground}|{itemId}";

    /// <summary>起点：一堆 itemId，剩余 remaining 分钟／完整 full 分钟。</summary>
    private ItemInstance Fresh(GameState s, string itemId, int count, string owner, int remaining, int full)
    {
        var i = E.CreateItems(s, itemId, count, owner).Single();
        i.ExpiresAt = s.GameMinute + remaining;
        i.ShelfFullMinutes = full;
        return i;
    }

    // ───────────── S06 D10 八类表 ─────────────

    /// <summary>
    /// S06 D10 表：食物 food；水与容器 water、金属锅、分量水壶、D6 水瓶（容器优先，空容器也在这一类）；材料 material 去掉容器；工具 tool 去掉容器；装备 gear；
    /// 武器与弹药 weapon、ammo；医疗 medical；其他＝尸体、活性物质。腐败物 kind=material 归材料、随行医疗包 kind=weapon 归武器与弹药（按表字面）；
    /// 便携滤水器归水与容器（02 Q1215 A）。物品 ID 与类别读 data/config.v0.6.json。
    /// </summary>
    [TestCase("berry", "食物")]
    [TestCase("canned_food", "食物")]
    [TestCase("clean_water", "水与容器")]
    [TestCase("dirty_water", "水与容器")]
    [TestCase("pot", "水与容器")]
    [TestCase("ration_canteen", "水与容器")]
    [TestCase("water_bottle", "水与容器")]
    [TestCase("water_filter", "水与容器")]
    [TestCase("wood", "材料")]
    [TestCase("spoiled_matter", "材料")]
    [TestCase("filter_cartridge", "材料")]
    [TestCase("stone_knife", "工具")]
    [TestCase("lighter", "工具")]
    [TestCase("padded_vest", "装备")]
    [TestCase("machete", "武器与弹药")]
    [TestCase("arrow", "武器与弹药")]
    [TestCase("field_medkit", "武器与弹药")]
    [TestCase("herb", "医疗")]
    [TestCase("carcass_wolf", "其他")]
    [TestCase("active_substance_white_unidentified", "其他")]
    public void D10_Category_Table(string itemId, string expected) =>
        Assert.That(E.ShelfCategory(itemId), Is.EqualTo(expected));

    /// <summary>S06 D10「以下顺序和归类用项目物品类别和稳定 ID」：八类名称与顺序逐字；配置里每个物品恰落在其中一类。</summary>
    [Test]
    public void D10_EveryItem_InOneOfEight()
    {
        Assert.That(ShelfViewCopy.Categories, Is.EqualTo(new[] { "食物", "水与容器", "材料", "工具", "装备", "武器与弹药", "医疗", "其他" }));
        Assert.That(Cfg.Items.Count, Is.EqualTo(182), "data/config.v0.6.json 物品数（起点核对）");
        var bad = Cfg.Items.Where(i => !ShelfViewCopy.Categories.Contains(E.ShelfCategory(i.Id))).Select(i => i.Id).ToList();
        Assert.That(bad, Is.Empty);
        Assert.That(Cfg.Items.Count(i => E.ShelfCategory(i.Id) == "水与容器"), Is.EqualTo(6), "脏水、净水、金属锅、便携滤水器、分量水壶、水瓶");
    }

    // ───────────── Q1061 名称拼音 ─────────────

    /// <summary>每个公开名称（配置物品名、水瓶三态名、活性物质分卡标题）的每个汉字都有拼音键（Q1061 A，不留无键字）。</summary>
    [Test]
    public void Q1061_EveryName_HasPinyin()
    {
        var names = Cfg.Items.Select(i => i.Name).ToList();
        names.AddRange(new[] { "空水瓶", "瓶装脏水", "瓶装净水", "活性物质（白色·已鉴定）", "未鉴定的活性物质（首战教学）", "活性物质（白色·已鉴定·首战教学）" });
        Assert.That(names.Count, Is.EqualTo(188));
        var missing = names.Select(n => (n, m: ShelfPinyin.Missing(n))).Where(x => x.m.Count > 0).Select(x => $"{x.n}:{string.Join("", x.m)}").ToList();
        Assert.That(missing, Is.Empty);
        Assert.That(names.Where(n => ShelfPinyin.Key(n).Split('\u0001').Any(seg => seg.StartsWith("3"))).ToList(), Is.Empty, "没有落到「其他字符」段的字");
    }

    /// <summary>
    /// Q1061 A：数字开头最前，再字母，再汉字按拼音；多音字按词常用读音（行军 xíng、长效 cháng、重型 zhòng；弹簧 tán、分量 fèn）；括号里的字照样比较（白＜蓝＜绿）。
    /// </summary>
    [Test]
    public void Q1061_Order_DigitsLettersPinyin_Polyphones()
    {
        string[] Sorted(params string[] n) => n.OrderBy(ShelfPinyin.Key, StringComparer.Ordinal).ToArray();
        Assert.That(Sorted("野果", "9mm弹", "步枪", "abc"), Is.EqualTo(new[] { "9mm弹", "abc", "步枪", "野果" }));
        Assert.That(Sorted("野外修补包（绿）", "野外修补包（蓝）", "野外修补包（白）"), Is.EqualTo(new[] { "野外修补包（白）", "野外修补包（蓝）", "野外修补包（绿）" }));
        // 行 xing：在 闪 shan 之后、医 yi 之前；若读 hang 会排到 闪 之前
        Assert.That(Sorted("行军口粮", "闪光标记器", "医用纱布"), Is.EqualTo(new[] { "闪光标记器", "行军口粮", "医用纱布" }));
        // 长 chang＜池 chi；若读 zhang 会排到 战 zhan 之后
        Assert.That(Sorted("战术旗", "长效滤芯", "采集手套"), Is.EqualTo(new[] { "采集手套", "长效滤芯", "战术旗" }));
        // 重 zhong＞折 zhe；若读 chong 会排到 采 cai 之后、长 chang 之前
        Assert.That(Sorted("重型防护甲", "折叠柴炉", "采集手套"), Is.EqualTo(new[] { "采集手套", "折叠柴炉", "重型防护甲" }));
        // 弹簧 tan＞石 shi；若读 dan 会排到 导线 dao 之前
        Assert.That(Sorted("弹簧", "导线", "石块"), Is.EqualTo(new[] { "导线", "石块", "弹簧" }));
        // 分量 fen4＞分诊 fen1（同声母韵母按声调）
        Assert.That(Sorted("分量水壶", "分诊器材组"), Is.EqualTo(new[] { "分诊器材组", "分量水壶" }));
        // 短拼音先于以它开头的长拼音：金 jin＜精 jing
        Assert.That(Sorted("精密零件", "金属锅"), Is.EqualTo(new[] { "金属锅", "精密零件" }));
    }

    /// <summary>
    /// 拼音键的段格式（开发记录 B63a2 开发假设 H2：每字一段「类别＋内容＋\u0001」，0 数字、1 字母（小写）、2 汉字「拼音声调原字」、3 其他；括号与间隔号略去）。
    /// 边界字符 0、9、a、z、A、Z 各归原类；词内多音字（弹簧）整词替换后不重复计字；表外汉字列为缺字。
    /// </summary>
    [Test]
    public void Q1061_KeySegments_Exact()
    {
        Assert.That(ShelfPinyin.Key("09"), Is.EqualTo("00\u000109\u0001"));
        Assert.That(ShelfPinyin.Key("aAzZ"), Is.EqualTo("1a\u00011a\u00011z\u00011z\u0001"));
        Assert.That(ShelfPinyin.Key("9mm弹"), Is.EqualTo("09\u00011m\u00011m\u00012dan4弹\u0001"));
        Assert.That(ShelfPinyin.Key("弹簧"), Is.EqualTo("2tan2弹\u00012huang2簧\u0001"));
        Assert.That(ShelfPinyin.Key("野外修补包（白）"), Is.EqualTo("2ye3野\u00012wai4外\u00012xiu1修\u00012bu3补\u00012bao1包\u00012bai2白\u0001"));
        Assert.That(ShelfPinyin.Key("?"), Is.EqualTo("3?\u0001"));
        Assert.That(ShelfPinyin.Missing("野龘"), Is.EqualTo(new[] { '龘' }));
        Assert.That(ShelfPinyin.Missing("野果"), Is.Empty);
    }

    /// <summary>02 Q1210 A 暂用读屏名：「筛选，已选{n}类」「{行名}排序：{选项}」。</summary>
    [Test]
    public void Q1210_AriaTexts()
    {
        Assert.That(ShelfViewCopy.FilterAria(2), Is.EqualTo("筛选，已选2类"));
        Assert.That(ShelfViewCopy.SortAria("随身物品", ShelfSort.Fresh), Is.EqualTo("随身物品排序：按新鲜度"));
        Assert.That(ShelfViewCopy.SortAria("当前地面", ShelfSort.Name), Is.EqualTo("当前地面排序：按名称"));
        Assert.That(ShelfViewCopy.SortAria("当前地面", ShelfSort.Manual), Is.EqualTo("当前地面排序：原顺序"));
    }

    // ───────────── D19 排序 ─────────────

    /// <summary>
    /// 单卡单元的卡片键与占格：地面野果 22（同批超堆叠两堆）是一个单元、Keys 只有这张卡、地面不算占格（1）；同一批放随身占 2 格（Q1062 A）。
    /// </summary>
    [Test]
    public void Units_SingleCard_KeysAndSlots()
    {
        var s = Camp();
        E.CreateItems(s, "berry", 22, s.Ground);
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        var g = E.ShelfUnits(s, s.Ground);
        Assert.That(g.Select(u => (u.Lead, u.Keys.Count, u.Slots)), Is.EqualTo(new[] { (Key(s, "berry"), 1, 1), ($"{s.Ground}|stone_knife|{knife.InstanceId}", 1, 1) }));
        Assert.That(g.Select(u => u.Keys.Single()), Is.EqualTo(g.Select(u => u.Lead)));
        Assert.That(g.Select(u => u.DeckKey), Is.EqualTo(new string?[] { null, null }), "单成员不成有收展键的牌组");
    }

    /// <summary>
    /// 卡面正面批次（S06 D19「按卡面当前公开的整数百分比」；ItemShelf 地面正面＝按到期、实例号排序后第一份未预留未腐败的）：
    /// 野果早批 2 份（8%）被预留、晚批 3 份 1300／1440（90%）→ 地面牌组正面 90；全部预留时取最早一批 8。早批实例号较大（后造），排序按到期不按实例号。
    /// </summary>
    [Test]
    public void StackFresh_FrontSkipsReserved_OrderByExpiry()
    {
        var s = Camp();
        Fresh(s, "berry", 3, s.Ground, 1300, 1440);   // 起点：晚批先造（到期不同于默认，后造的早批不会并进来）
        var early = Fresh(s, "berry", 2, s.Ground, 120, 1440);
        Assert.That(s.Items.Count(i => i.Owner == s.Ground), Is.EqualTo(2), "起点：两堆");
        early.ReservedBy = 999;   // 起点：早批被预留
        Assert.That(E.ShelfUnits(s, s.Ground).Single().Fresh, Is.EqualTo(90), "1300/1440 向下取整");
        foreach (var i in s.Items.Where(i => i.Owner == s.Ground)) i.ReservedBy = 999;
        Assert.That(E.ShelfUnits(s, s.Ground).Single().Fresh, Is.EqualTo(8), "都预留取最早一批");
    }

    /// <summary>同一到期的两堆按实例号取先造的那堆（ItemShelf 正面同序）：先造的剩 360／1440（25%），后造的剩 360／720（50%）→ 25。</summary>
    [Test]
    public void StackFresh_SameExpiry_LowerInstanceFirst()
    {
        var s = Camp();
        Fresh(s, "berry", 1, s.Ground, 360, 1440);
        var b = E.CreateItems(s, "berry", 1, s.Ground).Single();   // 起点：另造一堆，再设成同一到期、不同完整时长
        b.ExpiresAt = s.GameMinute + 360;
        b.ShelfFullMinutes = 720;
        Assert.That(s.Items.Count(i => i.Owner == s.Ground && i.ItemId == "berry"), Is.EqualTo(2), "起点：两堆");
        Assert.That(E.ShelfUnits(s, s.Ground).Single().Fresh, Is.EqualTo(25));
    }

    /// <summary>
    /// 随身多批占多格时卡面是叠卡，第二行读最前一批：最前一批已腐败（未转换）时写「已腐败」→ 没有百分比；同样两批放地面（牌组正面跳过腐败份）读 50%。
    /// 全部腐败的可堆叠卡也没有百分比。
    /// </summary>
    [Test]
    public void StackFresh_CarriedStackedFrontSpoiled_vs_Ground()
    {
        foreach (var owner in new[] { ItemInstance.Carried, "ground" })
        {
            var s = Camp();
            var zone = owner == "ground" ? s.Ground : owner;
            var bad = Fresh(s, "berry", 2, zone, 60, 1440);
            Fresh(s, "berry", 3, zone, 720, 1440);
            bad.ExpiresAt = s.GameMinute - 1;   // 起点：早批已过期（世界结算前，仍是原物）
            Assert.That(E.IsSpoiled(s, bad), Is.True);
            var u = E.ShelfUnits(s, zone).Single();
            if (owner == ItemInstance.Carried)
            {
                Assert.That(E.RootCardsOf(s, s.Items.Where(i => i.IsCarried).Select(i => i.InstanceId)), Is.EqualTo(2), "起点：随身两批占两格（叠卡）");
                Assert.That(u.Fresh, Is.Null, "随身叠卡最前一批已腐败");
            }
            else Assert.That(u.Fresh, Is.EqualTo(50), "地面正面跳过腐败份");
            foreach (var i in s.Items.Where(i => i.Owner == zone)) i.ExpiresAt = s.GameMinute - 1;
            Assert.That(E.ShelfUnits(s, zone).Single().Fresh, Is.Null, "全部腐败没有百分比");
        }
    }

    /// <summary>水瓶牌组（独立件）读收叠正面那一件的卡面名：先造的空水瓶在前 → 单元名「空水瓶」，不是物品名「水瓶」（S10 D6）。</summary>
    [Test]
    public void DeckUnit_PieceDeck_FrontBottleName()
    {
        var s = Camp();
        E.CreateItems(s, "water_bottle", 1, s.Ground);
        var full = E.CreateItems(s, "water_bottle", 1, s.Ground).Single();
        full.LiquidId = "clean_water";
        full.LiquidMl = 500;
        var u = E.ShelfUnits(s, s.Ground).Single();
        Assert.That((u.Name, u.Keys.Count, u.Category), Is.EqualTo(("空水瓶", 2, "水与容器")));
    }

    /// <summary>
    /// S06 D19「名称读卡面公开名称，简体中文按拼音升序」：地面手排 野果、石刀、木材、9mm弹 → 按名称 9mm弹、木材、石刀、野果；
    /// 「原顺序」原样；排序只是视图——手排 Layout、实物归属与份数不变（S06 D19「不回写手排锚点、卡组成员、实例、批次或物品位置」）。
    /// </summary>
    [Test]
    public void D19_ByName_ViewOnly()
    {
        var s = Camp();
        E.CreateItems(s, "berry", 2, s.Ground);
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        E.CreateItems(s, "wood", 3, s.Ground);
        E.CreateItems(s, "ammo_9mm", 5, s.Ground);
        var knifeKey = $"{s.Ground}|stone_knife|{knife.InstanceId}";
        s.Layout[s.Ground] = new List<string> { Key(s, "berry"), knifeKey, Key(s, "wood"), Key(s, "ammo_9mm") };
        var layout = s.Layout[s.Ground].ToList();
        var owners = s.Items.Select(i => (i.InstanceId, i.Owner, i.Count)).ToList();

        var units = E.ShelfUnits(s, s.Ground);
        Assert.That(units.Select(u => u.Name), Is.EqualTo(new[] { "野果", "石刀", "木材", "9mm弹" }), "原顺序＝手排");
        Assert.That(GameEngine.ShelfView(units, null, ShelfSort.Name).Select(u => u.Name), Is.EqualTo(new[] { "9mm弹", "木材", "石刀", "野果" }));
        Assert.That(GameEngine.ShelfView(units, null, ShelfSort.Manual).Select(u => u.Lead), Is.EqualTo(layout));
        Assert.That(s.Layout[s.Ground], Is.EqualTo(layout), "不回写手排");
        Assert.That(s.Items.Select(i => (i.InstanceId, i.Owner, i.Count)), Is.EqualTo(owners), "不动实物");
    }

    /// <summary>S06 D19「同名或同值按原手排顺序稳定排列」：两把石刀（两张独立件卡，随身）同名，按名称后仍是手排里的先后。</summary>
    [Test]
    public void D19_ByName_SameName_KeepsManual()
    {
        var s = Camp();
        var k = E.CreateItems(s, "stone_knife", 2, ItemInstance.Carried);
        E.CreateItems(s, "wood", 1, ItemInstance.Carried);
        var a = $"{ItemInstance.Carried}|stone_knife|{k[0].InstanceId}";
        var b = $"{ItemInstance.Carried}|stone_knife|{k[1].InstanceId}";
        var w = $"{ItemInstance.Carried}|wood";
        s.Layout[ItemInstance.Carried] = new List<string> { b, w, a };
        var view = GameEngine.ShelfView(E.ShelfUnits(s, ItemInstance.Carried), null, ShelfSort.Name);
        Assert.That(view.Select(u => u.Lead), Is.EqualTo(new[] { w, b, a }), "木材 mu＜石刀 shi；两把石刀保持手排 b 在 a 前");
    }

    /// <summary>
    /// D19-02：新鲜度 25%、80%、无公开百分比的卡依次呈现（与手排无关）；两张同值时沿原手排。野果剩 360／1440（25%），生肉剩 1152／1440（80%），
    /// 烤肉剩 360／1440（同 25%，手排在野果之后），木材无保质。手排：木材、生肉、烤肉、野果。
    /// </summary>
    [Test]
    public void D19_02_ByFresh_LowFirst_NoneLast_TiesManual()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 2, s.Ground);
        Fresh(s, "raw_meat", 1, s.Ground, 1152, 1440);
        Fresh(s, "cooked_meat", 1, s.Ground, 360, 1440);
        Fresh(s, "berry", 3, s.Ground, 360, 1440);
        s.Layout[s.Ground] = new List<string> { Key(s, "wood"), Key(s, "raw_meat"), Key(s, "cooked_meat"), Key(s, "berry") };
        var units = E.ShelfUnits(s, s.Ground);
        Assert.That(units.Select(u => u.Fresh), Is.EqualTo(new int?[] { null, 80, 25, 25 }), "卡面整数百分比（Q1020 向下取整）");
        var view = GameEngine.ShelfView(units, null, ShelfSort.Fresh);
        Assert.That(view.Select(u => u.Name), Is.EqualTo(new[] { "烤肉", "野果", "生肉", "木材" }));
    }

    /// <summary>S06 D19「无可公开百分比的卡排在有值卡之后，保持这些卡原相对顺序」：木材、石块、石刀都没有百分比，排在野果之后且保持 石刀、木材、石块 的手排。</summary>
    [Test]
    public void D19_ByFresh_NoValue_KeepRelativeOrder()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        E.CreateItems(s, "wood", 1, s.Ground);
        E.CreateItems(s, "stone", 1, s.Ground);
        Fresh(s, "berry", 1, s.Ground, 720, 1440);
        var kk = $"{s.Ground}|stone_knife|{knife.InstanceId}";
        s.Layout[s.Ground] = new List<string> { kk, Key(s, "wood"), Key(s, "berry"), Key(s, "stone") };
        var view = GameEngine.ShelfView(E.ShelfUnits(s, s.Ground), null, ShelfSort.Fresh);
        Assert.That(view.Select(u => u.Lead), Is.EqualTo(new[] { Key(s, "berry"), kk, Key(s, "wood"), Key(s, "stone") }));
        Assert.That(view[0].Fresh, Is.EqualTo(50));
    }

    /// <summary>
    /// S06 D19「合组用原正面批次公开值」、02 Q1212 A（展开与否都整组一个单元）：地面野果两批（剩 120／1440＝8%、剩 1440／1440＝100%）成一个牌组，
    /// 单元值读正面（最早到期）批 8%；另放烤肉 50%。按新鲜度：野果组（8）在烤肉（50）前；单元只有一个、Keys 是这张卡。
    /// </summary>
    [Test]
    public void D19_Deck_UsesFrontBatch()
    {
        var s = Camp();
        Fresh(s, "berry", 3, s.Ground, 120, 1440);
        Fresh(s, "berry", 5, s.Ground, 1440, 1440);
        Fresh(s, "cooked_meat", 1, s.Ground, 720, 1440);
        s.Layout[s.Ground] = new List<string> { Key(s, "cooked_meat"), Key(s, "berry") };
        Assert.That(E.GroundDecks(s, s.Ground).Single(d => d.ItemId == "berry").Toggle, Is.True, "起点：野果两批成有收展键的牌组");
        var units = E.ShelfUnits(s, s.Ground);
        Assert.That(units.Count, Is.EqualTo(2));
        var berry = units.Single(u => u.ItemId == "berry");
        Assert.That((berry.Fresh, berry.DeckKey, berry.Keys.Count), Is.EqualTo(((int?)8, $"{s.Ground}|berry|", 1)));
        Assert.That(GameEngine.ShelfView(units, null, ShelfSort.Fresh).Select(u => u.ItemId), Is.EqualTo(new[] { "berry", "cooked_meat" }));
    }

    /// <summary>
    /// 独立件牌组（两把石刀同组）：整组一个单元，Keys 为两张卡、Lead 为手排里最靠前那张（S14 Q1200 锚点），按名称时整组连在一起（02 Q1212 A）。
    /// </summary>
    [Test]
    public void Q1212_PieceDeck_OneUnit()
    {
        var s = Camp();
        var k = E.CreateItems(s, "stone_knife", 2, s.Ground);
        E.CreateItems(s, "berry", 1, s.Ground);
        var a = $"{s.Ground}|stone_knife|{k[0].InstanceId}";
        var b = $"{s.Ground}|stone_knife|{k[1].InstanceId}";
        s.Layout[s.Ground] = new List<string> { b, Key(s, "berry"), a };
        var units = E.ShelfUnits(s, s.Ground);
        Assert.That(units.Count, Is.EqualTo(2));
        Assert.That(units[0].Keys, Is.EqualTo(new[] { b, a }));
        Assert.That(units[0].Lead, Is.EqualTo(b));
        Assert.That(GameEngine.ShelfView(units, null, ShelfSort.Name).Select(u => u.Name), Is.EqualTo(new[] { "石刀", "野果" }));
    }

    /// <summary>
    /// 02 Q1214 A：卡面写「含新鲜度暂停」（部分份数暂停保鲜）的卡按最前一批的百分比排序。随身草药两批：最前一批剩 1080／4320（25%）未暂停，
    /// 另一批暂停 R＝4320（100%）。单元值 25。配对：卡面确实写「含新鲜度暂停」（CardStates.PausedCardLine）。
    /// </summary>
    [Test]
    public void Q1214_PartlyPaused_UsesFrontBatch()
    {
        var s = Camp();
        var a = Fresh(s, "herb", 2, ItemInstance.Carried, 1080, 4320);
        var b = E.CreateItems(s, "herb", 2, ItemInstance.Carried).Single();
        b.ExpiresAt = null;
        b.ShelfFullMinutes = 4320;
        b.ShelfPausedMinutes = 4320;
        var list = s.Items.Where(i => i.IsCarried && i.ItemId == "herb").OrderBy(i => i.ExpiresAt ?? int.MaxValue).ThenBy(i => i.InstanceId).ToList();
        Assert.That(CardStates.PausedCardLine(E, s, list), Is.EqualTo("含新鲜度暂停"), "起点：卡面写含新鲜度暂停");
        Assert.That(E.ShelfUnits(s, ItemInstance.Carried).Single().Fresh, Is.EqualTo(25));
        Assert.That(a.Count, Is.EqualTo(2));
    }

    /// <summary>已腐败的独立件（尸体）、腐败物没有可公开百分比（卡面写「已腐败」或不写新鲜度，S06 Q715／B58 Q1026）；配对：未腐败的尸体有百分比。</summary>
    [Test]
    public void D19_Spoiled_NoPercent()
    {
        var s = Camp();
        var wolf = Fresh(s, "carcass_wolf", 1, s.Ground, 300, 600);
        E.CreateItems(s, "spoiled_matter", 2, s.Ground);
        var units = E.ShelfUnits(s, s.Ground);
        Assert.That(units.Single(u => u.ItemId == "carcass_wolf").Fresh, Is.EqualTo(50));
        Assert.That(units.Single(u => u.ItemId == "spoiled_matter").Fresh, Is.Null);
        wolf.ExpiresAt = s.GameMinute - 1;   // 起点：尸体已过期（不可堆叠物卡面写「已腐败」）
        Assert.That(E.IsSpoiled(s, wolf), Is.True);
        Assert.That(E.ShelfUnits(s, s.Ground).Single(u => u.ItemId == "carcass_wolf").Fresh, Is.Null);
    }

    /// <summary>水瓶按卡面三态名参与名称排序（S10 D6：空水瓶、瓶装脏水、瓶装净水）：空 kong＜瓶 ping；两只装水的同为水瓶物品但名称各读本件。</summary>
    [Test]
    public void D19_BottleNames()
    {
        var s = Camp();
        var empty = E.CreateItems(s, "water_bottle", 1, ItemInstance.Carried).Single();
        var full = E.CreateItems(s, "water_bottle", 1, ItemInstance.Carried).Single();
        full.LiquidId = "clean_water";
        full.LiquidMl = 500;
        s.Layout[ItemInstance.Carried] = new List<string> { $"carried|water_bottle|{full.InstanceId}", $"carried|water_bottle|{empty.InstanceId}" };
        var view = GameEngine.ShelfView(E.ShelfUnits(s, ItemInstance.Carried), null, ShelfSort.Name);
        Assert.That(view.Select(u => u.Name), Is.EqualTo(new[] { "空水瓶", "瓶装净水" }));
    }

    // ───────────── D10 筛选 ─────────────

    /// <summary>
    /// D10-01／S14 D10：选「食物」只剩食物；再加选「工具」命中任一；零类＝全部。筛选不改单元数据与随身占格（S06 D18「随身仍按五张真实根卡」）。
    /// </summary>
    [Test]
    public void D10_Filter_Food_Then_Tool_Then_All()
    {
        var s = Camp();
        E.CreateItems(s, "berry", 2, ItemInstance.Carried);
        E.CreateItems(s, "stone_knife", 1, ItemInstance.Carried);
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        E.CreateItems(s, "pot", 1, ItemInstance.Carried);
        var units = E.ShelfUnits(s, ItemInstance.Carried);
        Assert.That(units.Count, Is.EqualTo(4));
        Assert.That(GameEngine.ShelfView(units, new[] { "食物" }, ShelfSort.Manual).Select(u => u.ItemId), Is.EqualTo(new[] { "berry" }));
        Assert.That(GameEngine.ShelfView(units, new[] { "食物", "工具" }, ShelfSort.Manual).Select(u => u.ItemId), Is.EqualTo(new[] { "berry", "stone_knife" }));
        Assert.That(GameEngine.ShelfView(units, new[] { "水与容器" }, ShelfSort.Manual).Select(u => u.ItemId), Is.EqualTo(new[] { "pot" }), "锅在水与容器，不在工具");
        Assert.That(GameEngine.ShelfView(units, Array.Empty<string>(), ShelfSort.Manual).Count, Is.EqualTo(4), "零个类别视为全部");
        Assert.That(E.RootCardCount(s), Is.EqualTo(4), "随身根卡数按全部实物");
    }

    /// <summary>S06 D19「先应用 D10 的同一组筛选，各行再各自对剩余可见根卡或卡组排序」：筛「食物」后按名称只排剩下的 生肉、野果。</summary>
    [Test]
    public void D19_FilterThenSort()
    {
        var s = Camp();
        E.CreateItems(s, "berry", 2, s.Ground);
        E.CreateItems(s, "wood", 2, s.Ground);
        E.CreateItems(s, "raw_meat", 1, s.Ground);
        s.Layout[s.Ground] = new List<string> { Key(s, "berry"), Key(s, "wood"), Key(s, "raw_meat") };
        var view = GameEngine.ShelfView(E.ShelfUnits(s, s.Ground), new[] { "食物" }, ShelfSort.Name);
        Assert.That(view.Select(u => u.Name), Is.EqualTo(new[] { "生肉", "野果" }));
    }

    /// <summary>
    /// 随身占格（02 Q1062 A：被筛掉的卡占的位置画暗格）：野果两批各 20＋（超堆叠）占 2 格，石刀 1 格。
    /// </summary>
    [Test]
    public void Q1062_Slots_PerUnit()
    {
        var s = Camp();
        E.CreateItems(s, "berry", 22, ItemInstance.Carried);   // 同批 22 份按每堆 20（data/config berry.stackMax）占 2 格
        E.CreateItems(s, "stone_knife", 1, ItemInstance.Carried);
        var units = E.ShelfUnits(s, ItemInstance.Carried);
        Assert.That(units.Select(u => (u.ItemId, u.Slots)), Is.EqualTo(new[] { ("berry", 2), ("stone_knife", 1) }));
        Assert.That(units.Sum(u => u.Slots), Is.EqualTo(E.RootCardCount(s)));
    }

    // ───────────── 筛选中的手排落点 ─────────────

    /// <summary>
    /// S14 D10「筛选只改可见性，原摆放……继续按全部实际物资」：随身手排 A、h1、B、h2、C（h 被筛掉），拖 C 到可见第 0 位（A 前）→ 手排下标 0；
    /// 到可见第 1 位（B 前）→ 插在 B 前（h1 之后）；落在末尾 → 接在最后一张可见卡 B 之后（h2 前）。
    /// </summary>
    [Test]
    public void ShelfDropIndex_MapsVisibleToManual()
    {
        var layout = new[] { "A", "h1", "B", "h2", "C" };
        var visible = new[] { "A", "B", "C" };
        Assert.That(GameEngine.ShelfDropIndex(layout, "C", visible, 0), Is.EqualTo(0));
        Assert.That(GameEngine.ShelfDropIndex(layout, "C", visible, 1), Is.EqualTo(2), "rest＝A,h1,B,h2：B 在下标 2");
        Assert.That(GameEngine.ShelfDropIndex(layout, "C", visible, 2), Is.EqualTo(3), "接在 B 之后、h2 之前");
        Assert.That(GameEngine.ShelfDropIndex(layout, "A", visible, 2), Is.EqualTo(4), "拖 A 到末尾：rest＝h1,B,h2,C，接在 C 之后");
        Assert.That(GameEngine.ShelfDropIndex(layout, "C", visible, -1), Is.EqualTo(0), "负下标按最前");
        // 可见的只有被拖那张：插到最前或最后
        Assert.That(GameEngine.ShelfDropIndex(layout, "C", new[] { "C" }, 0), Is.EqualTo(0));
        Assert.That(GameEngine.ShelfDropIndex(layout, "C", new[] { "C" }, 1), Is.EqualTo(4));
    }
}
