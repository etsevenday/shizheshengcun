using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B50b2 地面与清单容器牌组（内核只读视图与整组手排）：S14／S06 Q717、Q758、Q759、Q855、Q1200、Q1201，S06 Q849。
/// 期望写字面量并注明出处；起点用 CreateItems／SplitOff／DebugTeleport 造（到期时刻、预留标记、手排顺序直接设上），结果都经 GroundDecks／ListDecks／DeckDropIndex 只读函数或 DoInstant 得到。
/// </summary>
public class B50b2DeckTests : BattleTestBase
{
    /// <summary>营地地面清空（开局两只水瓶在营地地面，这里不要它们）。</summary>
    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == s.Ground);
        return s;
    }

    private static string Key(GameState s, string itemId) => $"{s.Ground}|{itemId}";
    private static string ToolKey(GameState s, ItemInstance i) => $"{s.Ground}|{i.ItemId}|{i.InstanceId}";

    // ───────────── Q717／Q759：地面分组与成员 ─────────────

    /// <summary>
    /// Q717-A01：同地面同物品同卡侧的两把石刀成一组（两个成员各一件），本实例战利品石刀（卡侧 dr）另成一组不混；只有一件的组不出开关（Q759-A02）。
    /// </summary>
    [Test]
    public void Q717_A01_ToolsGroupBySide_RewardSeparate()
    {
        var s = Camp();
        var knives = E.CreateItems(s, "stone_knife", 2, s.Ground);
        var loot = E.CreateItems(s, "stone_knife", 1, s.Ground, rewardOrigin: "test:d01:g1").Single();
        var decks = E.GroundDecks(s, s.Ground);
        Assert.That(decks.Count, Is.EqualTo(2));
        var plain = decks.Single(d => d.Side == null);
        Assert.That(plain.Members.Count, Is.EqualTo(2), "两把普通石刀两张");
        Assert.That(plain.Members.All(m => m.Single && m.Stacks.Count == 1), Is.True, "独立件一实例一成员（Q759）");
        Assert.That(plain.Keys, Is.EqualTo(knives.Select(k => ToolKey(s, k)).ToList()), "组内两张原卡的卡片键");
        Assert.That(plain.Toggle, Is.True);
        Assert.That(plain.DeckKey, Is.EqualTo($"{s.Ground}|stone_knife|"), "会话键 owner|itemId|卡侧");
        var reward = decks.Single(d => d.Side == GameEngine.RewardCardSuffix);
        Assert.That(reward.Items.Single(), Is.SameAs(loot));
        Assert.That(reward.Toggle, Is.False, "只有一件不出开关（Q759-A02）");
    }

    /// <summary>
    /// Q759-A01／Q855-A01：野果原 5 份中 2 份预留（拆成另一真实批次），另一批 4 份 → 3 个成员，正面「×9（预留2）」；张数＝成员数 3，不是份数；
    /// 同批跨满堆两个实例（20＋2）合计一个成员（Q759-A02）。
    /// </summary>
    [Test]
    public void Q759_A01_RealBatches_FrontTotalWithReserve()
    {
        var s = Camp();
        var a = E.CreateItems(s, "berry", 5, s.Ground).Single();
        a.ExpiresAt = s.GameMinute + 60;
        var held = E.SplitOff(s, a, 2);
        held.ReservedBy = 999;   // 起点：这 2 份被预留
        var b = E.CreateItems(s, "berry", 4, s.Ground).Single();
        b.ExpiresAt = s.GameMinute + 600;
        var d = E.GroundDecks(s, s.Ground).Single();
        Assert.That(d.Members.Count, Is.EqualTo(3), "Q759-A01：3 张");
        Assert.That(d.FrontQty, Is.EqualTo("×9（预留2）"), "Q855-A01：正面总 9、预留 2");
        Assert.That(d.Members.Select(m => GameEngine.DeckFrontQty(m.Stacks)), Is.EquivalentTo(new[] { "×3", "×2（预留2）", "×4" }), "展开各成员只报自身量");
        Assert.That(d.Keys, Is.EqualTo(new[] { Key(s, "berry") }), "可堆叠物沿原一张卡的卡片键");

        var s2 = Camp();
        E.CreateItems(s2, "berry", 22, s2.Ground);   // 起点：同一批 22 份按每堆 20（data/config berry.stackMax）落成 20＋2 两个实例
        Assert.That(s2.Items.Where(i => i.Owner == s2.Ground).Select(i => i.Count), Is.EquivalentTo(new[] { 20, 2 }), "起点核对");
        var one = E.GroundDecks(s2, s2.Ground).Single();
        Assert.That(one.Members.Count, Is.EqualTo(1), "同批跨满堆合计一个成员（Q759-A02）");
        Assert.That(one.Toggle, Is.False, "单成员隐藏开关");
    }

    /// <summary>Q717-A02：组内到期近→远、无期限在后；同到期品质白→绿→蓝再实例号（DeckOrder）。正面取顺序第一件。</summary>
    [Test]
    public void Q717_A02_FrontIsEarliest()
    {
        var s = Camp();
        var late = E.CreateItems(s, "berry", 2, s.Ground).Single();
        late.ExpiresAt = s.GameMinute + 900;
        var early = E.CreateItems(s, "berry", 3, s.Ground).Single();
        early.ExpiresAt = s.GameMinute + 30;
        var d = E.GroundDecks(s, s.Ground).Single();
        Assert.That(d.Front, Is.SameAs(early), "最早到期在最前");
        Assert.That(d.Members.Select(m => m.Head), Is.EqualTo(new[] { early, late }));
    }

    // ───────────── Q1200：锚点与整组手排 ─────────────

    /// <summary>
    /// Q1200 A：手排把两把石刀隔开（刀A、木材、刀B），收叠牌组排在刀A的位置（组按各组最靠前成员的手排位置排）。
    /// </summary>
    [Test]
    public void Q1200_AnchorAtEarliestMember()
    {
        var s = Camp();
        var knives = E.CreateItems(s, "stone_knife", 2, s.Ground);
        E.CreateItems(s, "wood", 2, s.Ground);
        s.Layout[s.Ground] = new List<string> { ToolKey(s, knives[1]), Key(s, "wood"), ToolKey(s, knives[0]) };
        var decks = E.GroundDecks(s, s.Ground);
        Assert.That(decks.Select(d => d.ItemId), Is.EqualTo(new[] { "stone_knife", "wood" }), "刀组在木材前");
        Assert.That(decks[0].Keys, Is.EqualTo(new[] { ToolKey(s, knives[1]), ToolKey(s, knives[0]) }), "组的卡片键按手排顺序，第一个是锚点");

        s.Layout[s.Ground] = new List<string> { Key(s, "wood"), ToolKey(s, knives[0]), ToolKey(s, knives[1]) };
        Assert.That(E.GroundDecks(s, s.Ground).Select(d => d.ItemId), Is.EqualTo(new[] { "wood", "stone_knife" }), "对照：刀都在木材后时组在后");
    }

    /// <summary>
    /// Q1200 A：拖收叠的刀组到木材后面（插入线在「除被拖那张外」的第 1 张卡之后）→ 整组两张卡一起移到木材后、组内原相对顺序不变；其余组相对位置不变。
    /// 走真实请求（DoInstant Reorder 带本组全部卡片键）。
    /// </summary>
    [Test]
    public void Q1200_DragCollapsedDeck_MovesWholeGroup()
    {
        var s = Camp();
        var knives = E.CreateItems(s, "stone_knife", 2, s.Ground);
        E.CreateItems(s, "wood", 2, s.Ground);
        E.CreateItems(s, "stone", 2, s.Ground);
        var kA = ToolKey(s, knives[0]);
        var kB = ToolKey(s, knives[1]);
        s.Layout[s.Ground] = new List<string> { kA, Key(s, "wood"), kB, Key(s, "stone") };
        var decks = E.GroundDecks(s, s.Ground);
        var units = decks.Select(d => (d.DeckKey, (IReadOnlyList<string>)d.Keys, 1)).ToList();
        // 画出的卡：[刀组, 木材, 石头]，去掉被拖的刀组后 [木材, 石头]；插入线在木材之后＝下标 1
        var index = GameEngine.DeckDropIndex(units, decks[0].DeckKey, 1, E.OrderedCards(s, s.Ground));
        Assert.That(index, Is.EqualTo(1), "去掉刀组两键后的手排 [木材, 石头] 里插到 1");
        var r = E.DoInstant(s, InstantRequest.ReorderDeck(s.Ground, decks[0].Keys, index));
        Assert.That(r.Ok, Is.True, r.Reason);
        Assert.That(s.Layout[s.Ground], Is.EqualTo(new[] { Key(s, "wood"), kA, kB, Key(s, "stone") }));
        Assert.That(E.GroundDecks(s, s.Ground).Select(d => d.ItemId), Is.EqualTo(new[] { "wood", "stone_knife", "stone" }));
    }

    /// <summary>
    /// Q1200：插入线换算——展开的别组中间按该组之后；落在本组（展开时本组其余成员）前算原位；拖到最前为 0、拖到最后为列表长度。
    /// </summary>
    [Test]
    public void Q1200_DeckDropIndex_Cases()
    {
        // 手排：a1 | b1 | a2 | c1 ；组 A＝{a1,a2}（锚点 a1），组 B＝{b1}，组 C＝{c1}
        var layout = new List<string> { "a1", "b1", "a2", "c1" };
        IReadOnlyList<string> A = new[] { "a1", "a2" }, B = new[] { "b1" }, C = new[] { "c1" };
        // 组 A 展开（画 2 张）、拖 B：画出的可拖卡除 B 外是 [A, A, C]
        var units = new List<(string, IReadOnlyList<string>, int)> { ("A", A, 2), ("B", B, 1), ("C", C, 1) };
        Assert.That(GameEngine.DeckDropIndex(units, "B", 0, layout), Is.EqualTo(0), "插到 A 前＝最前");
        Assert.That(GameEngine.DeckDropIndex(units, "B", 1, layout), Is.EqualTo(2), "插在展开的 A 两张中间＝A 之后（去掉 b1 的 [a1,a2,c1] 中 c1 的位置）");
        Assert.That(GameEngine.DeckDropIndex(units, "B", 2, layout), Is.EqualTo(2), "插到 C 前");
        Assert.That(GameEngine.DeckDropIndex(units, "B", 3, layout), Is.EqualTo(3), "插到最后＝列表长度");
        // 拖展开的 A 的一张：除被拖那张外 [A, B, C]；插到 A 剩下那张前＝原位（在 B 前，去掉 A 两键后 [b1, c1] 中 b1 的位置 0）
        Assert.That(GameEngine.DeckDropIndex(units, "A", 0, layout), Is.EqualTo(0), "落在本组自身前算原位");
        Assert.That(GameEngine.DeckDropIndex(units, "A", 2, layout), Is.EqualTo(1), "插到 C 前");
        Assert.That(GameEngine.DeckDropIndex(units, "A", 9, layout), Is.EqualTo(2), "超出按最后");
        Assert.That(GameEngine.DeckDropIndex(units, "A", -1, layout), Is.EqualTo(0), "负数按最前");
    }

    /// <summary>整组排序有卡片键已不在该区时整次拒「这张卡已不在该区域」，手排不变（配对：键都在时成功见上一条）。</summary>
    [Test]
    public void Q1200_ReorderDeck_MissingKeyRejected()
    {
        var s = Camp();
        var knives = E.CreateItems(s, "stone_knife", 2, s.Ground);
        E.CreateItems(s, "wood", 2, s.Ground);
        var before = E.OrderedCards(s, s.Ground).ToList();
        var r = E.DoInstant(s, InstantRequest.ReorderDeck(s.Ground, new[] { ToolKey(s, knives[0]), $"{s.Ground}|stone_knife|999999" }, 0));
        Assert.That(r.Ok, Is.False);
        Assert.That(r.Reason, Is.EqualTo("这张卡已不在该区域"));
        Assert.That(E.OrderedCards(s, s.Ground), Is.EqualTo(before));
    }

    /// <summary>
    /// Q717／Q759（变异补测）：地面按份物的卡片键只收同物品同卡侧的实物——野果两批（2＋3）一组、木材 4 一组，各组只含自己的物品；
    /// 组总数＝成员份数之和（Q759「×{总数}」：野果 5、木材 4）。
    /// </summary>
    [Test]
    public void Q759_GroundStackDeck_OnlyOwnItem_Total()
    {
        var s = Camp();
        E.CreateItems(s, "berry", 2, s.Ground).Single().ExpiresAt = s.GameMinute + 60;   // 起点：临期批
        E.CreateItems(s, "berry", 3, s.Ground).Single().ExpiresAt = s.GameMinute + 900;  // 起点：新鲜批
        E.CreateItems(s, "wood", 4, s.Ground);
        s.Layout[s.Ground] = new List<string> { Key(s, "berry"), Key(s, "wood") };
        var decks = E.GroundDecks(s, s.Ground);
        Assert.That(decks.Count, Is.EqualTo(2));
        Assert.That(decks.Select(d => (d.ItemId, d.Items.Count, d.Members.Count, d.Total, d.Toggle)),
            Is.EqualTo(new[] { ("berry", 2, 2, 5, true), ("wood", 1, 1, 4, false) }));
        Assert.That(decks[0].Items.Select(i => i.ItemId).Distinct(), Is.EqualTo(new[] { "berry" }), "野果组不混入木材");
    }

    // ───────────── Q758／Q1201：清单容器 ─────────────

    /// <summary>
    /// Q758-A01：清单容器按真实 owner＋物品＋卡侧分组，两个箱不串组；组按原顺序里最靠前成员排（组间沿原排列）。
    /// </summary>
    [Test]
    public void Q758_A01_ListDecks_PerOwner_FirstAppearanceOrder()
    {
        var s = Camp();
        var boxA = ItemInstance.RemainsOwner("box_a");
        var boxB = ItemInstance.RemainsOwner("box_b");
        var w1 = E.CreateItems(s, "wood", 2, boxA).Single();
        var k1 = E.CreateItems(s, "stone_knife", 1, boxA).Single();
        var k2 = E.CreateItems(s, "stone_knife", 1, boxA).Single();
        var k3 = E.CreateItems(s, "stone_knife", 1, boxB).Single();
        var decks = E.ListDecks(s, new[] { k1, w1, k2, k3 });
        Assert.That(decks.Count, Is.EqualTo(3));
        Assert.That(decks.Select(d => (d.Owner, d.ItemId, d.Items.Count)), Is.EqualTo(new[] { (boxA, "stone_knife", 2), (boxA, "wood", 1), (boxB, "stone_knife", 1) }));
        Assert.That(decks[0].Toggle, Is.True);
        Assert.That(decks[2].Toggle, Is.False, "另一箱的刀不并进来");
        Assert.That(decks[0].Keys, Is.Empty, "清单容器不涉及地面卡片键");
    }

    /// <summary>Q1201／Q849：远征物资窗行文字拆成「{物名}」＋数量＋「{其余}」，原 Text＝Name＋×Count＋Tail 不变（牌组正面、成员换数量用）。</summary>
    [Test]
    public void Q1201_StoreRowParts()
    {
        var s = B21EntryTests.AtBuffer(E, 5021);
        UnlockCapacity(s, 2);
        Start(s, ActionRequest.Travel("d01_02", true));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        E.DebugWinFixedHere(s);
        Assert.That(s.Expedition, Is.Not.Null, "前提：本次远征进行中");
        var cloth = E.CreateItems(s, "cloth", 2, s.Ground, rewardOrigin: s.Expedition!.InstanceId).Single();
        Assert.That(E.SealReward(s, cloth.InstanceId).Ok, Is.True);
        var wood = E.CreateItems(s, "wood", 3, s.Ground).Single();
        var mine = E.CreateItems(s, "wood", 1, ItemInstance.Carried).Single();
        var v = E.ExpeditionStores(s)!;
        // 可直接使用（随身）行沿原写法「{物名}×{数}（你）」（B23 M481 远征物资三栏原行文字），拆开后尾注是「（你）」
        var u = v.Usable.Single(r => r.InstanceId == mine.InstanceId);
        Assert.That((u.Name, u.Tail, u.Text), Is.EqualTo(("木材", "（你）", "木材×1（你）")));
        var g = v.Ground.Single(r => r.InstanceId == wood.InstanceId);
        Assert.That((g.Name, g.Tail, g.Text), Is.EqualTo(("木材", "", "木材×3")));
        var sealedRow = v.Sealed.Single(r => r.InstanceId == cloth.InstanceId);
        Assert.That((sealedRow.Name, sealedRow.Tail, sealedRow.Text), Is.EqualTo(("布料", " · 封存中·本次不可直接使用", "布料×2 · 封存中·本次不可直接使用")));
    }
}
