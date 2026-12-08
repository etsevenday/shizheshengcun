using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B50b1 安全屋柜子按组存取（S06 文首「2026-12-08 B50b1／B50b2」节 Q1195—Q1198；S06／S09／S14 Q670、Q716—Q719、Q757—Q762、Q848—Q855 柜内部分；
/// 逐字稿 B50b 键表、Q711—Q719 表、Q666—Q671 表、Q848—Q855 表）。期望写字面量并在注释写出处；数值来自 data/config（每份重量、保质、食材槽）时注明。
/// 只用 CreateItems／SplitOff／DebugBuildSafehouse 造起点（预留、行动锁、耐久改动等起点状态直接设上），结果都经 DoInstant 或只读视图函数得到。
/// </summary>
public class B50b1CabinetTests : TestBase
{
    private const string Berry = "berry";

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>人在本地已建安全屋屋内，随身、穿戴与屋内地面清空（重量、卡位从 0 起算）。</summary>
    private (GameState s, string cab) Inside()
    {
        var s = New();
        s.Progress.Flags.Add("hub_registered");
        E.DebugBuildSafehouse(s);
        Ok(E.EnterSafehouse(s));
        s.Items.RemoveAll(i => i.IsCarried || i.IsWorn || i.Owner == s.Ground);
        return (s, E.CabinetOwnerOf(s, s.CurrentLocation)!);
    }

    private CabinetGroupView Group(GameState s, CabinetSource src, string itemId, string? side = null) =>
        E.CabinetGroupOf(s, src, itemId, side) ?? throw new AssertionException($"没有 {src} {itemId} 组");

    private static int Sum(GameState s, string owner, string itemId) => s.Items.Where(i => i.Owner == owner && i.ItemId == itemId).Sum(i => i.Count);

    // ───────────── Q670：同组早到期优先、末批只拆缺额、一次一条日志 ─────────────

    /// <summary>
    /// Q670-A01：柜中同组早到期 2、晚到期 3，组级取 3 只取早 2＋晚 1（末批只拆缺额），0 世界分钟、只一条日志「从{安全屋名}的柜子取出野果×3到屋内地面。」。
    /// </summary>
    [Test]
    public void Q670_A01_EarlyFirst_LastBatchSplit_OneLog()
    {
        var (s, cab) = Inside();
        var late = E.CreateItems(s, Berry, 5, cab).Single();
        var early = E.SplitOff(s, late, 2);
        early.ExpiresAt = s.GameMinute + 120;
        var lateExp = late.ExpiresAt;
        var g = Group(s, CabinetSource.Cabinet, Berry);
        Assert.That((g.Total, g.Movable, g.Members.Count, g.Pieces), Is.EqualTo((5, 5, 2, false)), "一组两批，按份");
        var minute = s.GameMinute;
        var logs = s.Log.Count;
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, Berry, null, 3, s.Ground)));
        var ground = s.Items.Where(i => i.Owner == s.Ground && i.ItemId == Berry).ToList();
        Assert.That(ground.Sum(i => i.Count), Is.EqualTo(3));
        Assert.That(ground.Where(i => i.ExpiresAt == s.GameMinute + 120).Sum(i => i.Count), Is.EqualTo(2), "早到期两份全部先取");
        Assert.That(ground.Where(i => i.ExpiresAt == lateExp).Sum(i => i.Count), Is.EqualTo(1), "晚批只拆缺额 1 份");
        Assert.That(s.Items.Where(i => i.Owner == cab && i.ItemId == Berry).Select(i => (i.ExpiresAt, i.Count)), Is.EqualTo(new[] { (lateExp, 2) }), "柜里只剩晚批 2");
        Assert.That(s.GameMinute, Is.EqualTo(minute), "0 世界分钟（Q670）");
        Assert.That(s.Log.Skip(logs).Select(l => l.Text), Is.EqualTo(new[] { $"从{E.SafehouseName(s, s.CurrentLocation)}的柜子取出野果×3到屋内地面。" }), "跨两批只一条日志");
    }

    /// <summary>
    /// Q670 数量：按钮在数量非法时写「请输入1到{最大值}之间的整数。」（最大值＝可移数）；合法时无原因（配对）。提交超过实时可移数「该来源组可用数量不足，请重新选择数量。」，什么都不动。
    /// </summary>
    [Test]
    public void Q670_Quantity_Invalid_And_GroupShort()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, Berry, 5, cab);
        var g = Group(s, CabinetSource.Cabinet, Berry);
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, "0"), Is.EqualTo("请输入1到5之间的整数。"));
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, "6"), Is.EqualTo("请输入1到5之间的整数。"));
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, ""), Is.EqualTo("请输入1到5之间的整数。"));
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, "5"), Is.Null, "配对：合法数量可用");
        var r = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, Berry, null, 6, s.Ground));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "该来源组可用数量不足，请重新选择数量。")));
        Assert.That(Sum(s, cab, Berry), Is.EqualTo(5), "整次不动");
    }

    /// <summary>Q670-A03：出了屋门组级存取被原门槛拒「只有在安全屋屋内才能存取柜子」，按钮同句；进屋可取（配对）。</summary>
    [Test]
    public void Q670_A03_OutsideBlocked()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, Berry, 2, cab);
        Ok(E.ExitSafehouse(s));
        var r = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, Berry, null, 1, ItemInstance.Carried));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "只有在安全屋屋内才能存取柜子")));
        Ok(E.EnterSafehouse(s));
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, Berry, null, 1, ItemInstance.Carried)));
        Assert.That(Sum(s, ItemInstance.Carried, Berry), Is.EqualTo(1));
    }

    // ───────────── Q757：独立件前 N、展开单件只移该 ID ─────────────

    /// <summary>
    /// Q757-A01：工具／装备组级数量按既定顺序取前 N 件（无期限时品质白→绿→蓝，再实例 ID）；展开指定件只移该 ID 一件（Q848「直接点具体件是这件、数量1」）。
    /// </summary>
    [Test]
    public void Q757_A01_PiecesFirstN_QualityThenId_SingleExactId()
    {
        var (s, cab) = Inside();
        var spears = E.CreateItems(s, "wooden_spear", 3, cab);
        var (a, b, c) = (spears[0], spears[1], spears[2]);
        a.Quality = "green";
        var g = Group(s, CabinetSource.Cabinet, "wooden_spear");
        Assert.That((g.Pieces, g.Total, g.Members.Count), Is.EqualTo((true, 3, 3)), "独立件每件一个成员，按件");
        Assert.That(E.CabinetPlan(s, g, 2)!.Picks.Select(x => x.inst), Is.EqualTo(new[] { b, c }), "白先于绿，同品质按实例 ID");
        Ok(E.DoInstant(s, InstantRequest.TakeCabinet(c.InstanceId, 1, s.Ground)));
        Assert.That((a.Owner, b.Owner, c.Owner), Is.EqualTo((cab, cab, s.Ground)), "单件只移点中的那一件");
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wooden_spear", null, 1, s.Ground)));
        Assert.That((a.Owner, b.Owner), Is.EqualTo((cab, s.Ground)), "组级 1 件取余下最前（白色 b）");
    }

    /// <summary>
    /// Q757-A04：组级计划算出后，实选某件状态变化（耐久变了）时带原快照提交整次拒绝「物品已变，请重选。」，不偷换；按新计划重提交才成功（配对）；
    /// 同请求号重发不双移、只一条日志。
    /// </summary>
    [Test]
    public void Q757_A04_ChangedRejects_ThenFreshOk_Idempotent()
    {
        var (s, cab) = Inside();
        var spears = E.CreateItems(s, "wooden_spear", 2, cab);
        var g = Group(s, CabinetSource.Cabinet, "wooden_spear");
        var stamp = E.CabinetPlan(s, g, 2)!.Stamp;
        Assert.That(stamp, Is.Not.Null.And.Not.Empty, "独立件计划带快照");
        spears[1].Durability = (spears[1].Durability ?? 10) - 1;   // 起点：确认后这一件耐久变了
        var r = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wooden_spear", null, 2, s.Ground, stamp));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "物品已变，请重选。")));
        Assert.That(spears.Select(i => i.Owner), Is.EqualTo(new[] { cab, cab }), "整次不搬");
        var fresh = E.CabinetPlan(s, Group(s, CabinetSource.Cabinet, "wooden_spear"), 2)!.Stamp;
        var logs = s.Log.Count;
        var req = InstantRequest.TakeCabinetGroup(cab, "wooden_spear", null, 2, s.Ground, fresh).WithRequestId("cab-1");
        Ok(E.DoInstant(s, req));
        Assert.That(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wooden_spear", null, 2, s.Ground, fresh).WithRequestId("cab-1")).Duplicate, Is.True);
        Assert.That(spears.Select(i => i.Owner), Is.EqualTo(new[] { s.Ground, s.Ground }));
        Assert.That(s.Log.Count - logs, Is.EqualTo(1), "重发不再写日志");
    }

    // ───────────── Q1195：修补包按剩余耐久低到高 ─────────────

    /// <summary>
    /// Q1195 验收：柜内同品阶修补包有 30、65 耐久的用过包和一堆 3 个 100 耐久满包——同一组、每包计 1 件（共 5 件、3 个成员）；组级取 2 件先取 30 和 65，
    /// 取 3 件再从满包堆拆出 1 件（满包堆只拆所需）；单独指定 65 耐久包时只取该包。
    /// </summary>
    [Test]
    public void Q1195_PatchesLowDurabilityFirst_FullStackSplitsNeeded_SingleExact()
    {
        var (s, cab) = Inside();
        var used65 = E.CreateItems(s, "field_patch", 1, cab).Single();
        used65.Durability = 65;   // 先建 65：证明顺序按耐久而不是实例号
        var used30 = E.CreateItems(s, "field_patch", 1, cab).Single();
        used30.Durability = 30;
        var full = E.CreateItems(s, "field_patch", 3, cab).Single();
        var groups = E.CabinetGroups(s, CabinetSource.Cabinet).Where(x => x.ItemId == "field_patch").ToList();
        Assert.That(groups, Has.Count.EqualTo(1), "满包与用过的包同一组级行");
        var g = groups[0];
        Assert.That((g.Total, g.Pieces, g.Members.Count, g.Name), Is.EqualTo((5, true, 3, "野外修补包（白）")), "按包计数、每包 1 件；满包堆一个成员");
        Assert.That(E.CabinetPlan(s, g, 2)!.Picks, Is.EqualTo(new[] { (used30, 1), (used65, 1) }));
        Assert.That(E.CabinetPlan(s, g, 3)!.Picks, Is.EqualTo(new[] { (used30, 1), (used65, 1), (full, 1) }), "第 3 件从满包堆拆 1");
        Assert.That(E.CabinetPlan(s, g, 2)!.Details, Is.EqualTo(new[] { "当前：野外修补包（白） · 耐久30.00/100.00", "当前：野外修补包（白） · 耐久65.00/100.00" }), "存取明细逐包（Q762 当前摘要）");
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "field_patch", null, 3, ItemInstance.Carried)));
        Assert.That((used30.Owner, used65.Owner), Is.EqualTo((ItemInstance.Carried, ItemInstance.Carried)));
        Assert.That(s.Items.Where(i => i.Owner == cab && i.ItemId == "field_patch").Select(i => (i.Count, i.Durability)), Is.EqualTo(new[] { (2, (double?)100) }), "满包堆只拆 1，余 2");
        Assert.That(s.Items.Where(i => i.IsCarried && i.ItemId == "field_patch").Sum(i => i.Count), Is.EqualTo(3));
    }

    /// <summary>Q1195：同耐久沿原稳定实例次序（实例号小的先）；单独指定某包只取该包（配对：组级取 1 取的是另一包）。</summary>
    [Test]
    public void Q1195_SameDurability_StableOrder_SingleExact()
    {
        var (s, cab) = Inside();
        var x = E.CreateItems(s, "field_patch", 1, cab).Single();
        x.Durability = 50;
        var y = E.CreateItems(s, "field_patch", 1, cab).Single();
        y.Durability = 50;
        Assert.That(E.CabinetPlan(s, Group(s, CabinetSource.Cabinet, "field_patch"), 1)!.Picks.Single().inst, Is.SameAs(x));
        Ok(E.DoInstant(s, InstantRequest.TakeCabinet(y.InstanceId, 1, ItemInstance.Carried)));
        Assert.That((x.Owner, y.Owner), Is.EqualTo((cab, ItemInstance.Carried)), "指定 y 只取 y");
    }

    /// <summary>Q1195／Q858：柜子组行「丢弃」整组按柜子归组（满包＋用过的包 5 件）；配对：卡片侧整组（Group）只算满包 3。</summary>
    [Test]
    public void Q1195_CabinetGroupDiscard_CoversUsedPatches()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "field_patch", 1, cab).Single().Durability = 30;
        E.CreateItems(s, "field_patch", 1, cab).Single().Durability = 65;
        E.CreateItems(s, "field_patch", 3, cab);
        Assert.That(E.DiscardViewOf(s, DiscardTarget.CabinetGroup(cab, "field_patch", null)).Total, Is.EqualTo(5));
        Assert.That(E.DiscardViewOf(s, DiscardTarget.Group(cab, "field_patch", null)).Total, Is.EqualTo(3), "配对：原卡片侧整组不含用过的包");
    }

    /// <summary>
    /// 试玩修复 M1323（S06 永久丢弃「不用第一件代表全组」、Q1195「使用过的包仍为独立实例」、Q1196 丢弃清单复用同一摘要）：柜内修补包组「全部丢弃」
    /// 确认清单与成功日志按真实状态列——用过的包逐包「野外修补包（白）×1（耐久30.00/100.00）」，满包堆同批合并「×3（耐久100.00/100.00）」（每包耐久 100，data/config field_patch.fieldPatch.maxDurability）；
    /// 两包同为 50 耐久的用过的包仍各列一项（配对：不按写法合并独立实例）。
    /// </summary>
    [Test]
    public void Q1195_PatchDiscardList_PerPackState()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "field_patch", 1, cab).Single().Durability = 30;
        E.CreateItems(s, "field_patch", 1, cab).Single().Durability = 65;
        E.CreateItems(s, "field_patch", 3, cab);
        var t = DiscardTarget.CabinetGroup(cab, "field_patch", null);
        var p = E.DiscardPreview(s, t, 0, true, out _)!;
        const string list = "野外修补包（白）×1（耐久30.00/100.00）、野外修补包（白）×1（耐久65.00/100.00）、野外修补包（白）×3（耐久100.00/100.00）";
        Assert.That(p.Lines, Is.EqualTo(new[] { $"永久丢弃：{list}。", "丢弃后无法找回。" }));
        Ok(E.Discard(s, new DiscardRequest { Target = t, All = true, Stamp = p.Stamp }));
        Assert.That(s.Log.Last().Text, Is.EqualTo($"已永久丢弃：{list}。"));

        var (u, cab2) = Inside();
        E.CreateItems(u, "field_patch", 1, cab2).Single().Durability = 50;
        E.CreateItems(u, "field_patch", 1, cab2).Single().Durability = 50;
        var q = E.DiscardPreview(u, DiscardTarget.CabinetGroup(cab2, "field_patch", null), 0, true, out _)!;
        Assert.That(q.Lines[0], Is.EqualTo("永久丢弃：野外修补包（白）×1（耐久50.00/100.00）、野外修补包（白）×1（耐久50.00/100.00）。"));
    }

    /// <summary>
    /// 试玩修复 M1323（S14 Q717-A05「原草稿目标ID…前卡重排不偷换工具」、Q848「列表重排不换另一把刀」）：展开成员与随身平铺行按真实键 @key，
    /// 一件移走后不把同位置按钮复用给下一件（浏览器里焦点会留在复用按钮上再按就移走另一件）。bUnit 看不出 DOM 复用，这里读组件源码（去注释）。
    /// </summary>
    [Test]
    public void Web_MemberRows_KeyedByRealId()
    {
        var row = SourceText.Web(Path.Combine("Components", "CabinetGroupRow.razor"));
        Assert.That(row, Does.Contain("<div class=\"cab-member\" data-pt=\"deck-member\" data-inst=\"@m.Head.InstanceId\" @key=\"m.Key\">"));
        Assert.That(row, Does.Contain("<div class=\"cab-member\" data-pt=\"cab-piece\" data-inst=\"@it.InstanceId\" @key=\"it.InstanceId\">"));
    }

    // ───────────── Q716／Q719：总数、可移、最近到期、具体原因 ─────────────

    /// <summary>
    /// Q716-A01：一组总 5、可移 3、另 2 预留——主行如实显示总 5、可移 3；最近到期只取可移者（预留那批更早到期也不算）。
    /// 配对：同样数据不预留时最近到期取更早那批。野果完整保鲜 1440 分钟（data/config berry.shelfLifeMinutes），早批剩 720 → 新鲜度 50%。
    /// </summary>
    [Test]
    public void Q716_A01_TotalMovable_NearestFromMovableOnly()
    {
        var (s, cab) = Inside();
        var late = E.CreateItems(s, Berry, 5, cab).Single();
        var early = E.SplitOff(s, late, 2);
        early.ExpiresAt = s.GameMinute + 720;
        var g = Group(s, CabinetSource.Cabinet, Berry);
        Assert.That(g.NearestFreshness, Is.EqualTo(50), "配对：早批可移时最近到期是它");
        early.ReservedBy = 999;   // 起点：早批被预留
        g = Group(s, CabinetSource.Cabinet, Berry);
        Assert.That((g.Total, g.Movable, g.Reserved, g.Held), Is.EqualTo((5, 3, 2, (string?)null)));
        Assert.That(g.NearestFreshness, Is.EqualTo(100), "只取可移的晚批");
        Assert.That(CabinetCopy.GroupRow(g.Total, g.Movable, g.Grams), Is.EqualTo("×5 · 可移3 · 1.00公斤"), "野果每份 200 克（data/config）×5");
    }

    /// <summary>
    /// Q719-A01：全预留「该物品已被预留」、全行动占用「行动占用：该物品正被当前行动使用」、混合「该组物品均被预留或占用。」，组仍列出；
    /// 按钮先报这些具体原因，不被「当前没有可转移的数量。」覆盖；提交同句拒绝。配对：有可移时无原因。
    /// </summary>
    [Test]
    public void Q719_A01_HeldReasons()
    {
        var (s, cab) = Inside();
        var berries = E.CreateItems(s, Berry, 3, cab).Single();
        berries.ReservedBy = 999;
        var wood = E.CreateItems(s, "wood", 2, cab).Single();
        s.StashedWork = new ActionState { LockedItemIds = { wood.InstanceId } };   // 起点：暂存工作锁着这堆木材（IsLocked）
        var stone = E.CreateItems(s, "stone", 4, cab).Single();
        var held = E.SplitOff(s, stone, 2);
        held.ReservedBy = 999;
        s.StashedWork.LockedItemIds.Add(stone.InstanceId);
        var groups = E.CabinetGroups(s, CabinetSource.Cabinet);
        Assert.That(groups.Select(x => x.ItemId), Is.EquivalentTo(new[] { Berry, "wood", "stone" }), "全占用的组也列出");
        Assert.That(Group(s, CabinetSource.Cabinet, Berry).Held, Is.EqualTo("该物品已被预留"));
        Assert.That(Group(s, CabinetSource.Cabinet, "wood").Held, Is.EqualTo("行动占用：该物品正被当前行动使用"));
        Assert.That(Group(s, CabinetSource.Cabinet, "stone").Held, Is.EqualTo("该组物品均被预留或占用。"));
        Assert.That(E.CabinetButtonBlocked(s, Group(s, CabinetSource.Cabinet, "stone"), CabinetTarget.TakeFloor, "1"), Is.EqualTo("该组物品均被预留或占用。"));
        var r = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, Berry, null, 1, s.Ground));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "该物品已被预留")));
        s.StashedWork = null;
        Assert.That(Group(s, CabinetSource.Cabinet, "wood").Held, Is.Null, "配对：解锁后有可移、无原因");
    }

    // ───────────── Q718／Q853：去向容量与单位 ─────────────

    /// <summary>
    /// Q718-A01：柜内 399 份石块（199.50 公斤，石块每份 500 克 data/config），屋内地面石块组放 2 份——最大 1：「最多还能放1份石块（柜子容量200.00公斤）。」，整次不放；
    /// 放 1 份成功后再放 1 份：「柜子放不下石块（200.00/200.00公斤）。」。
    /// </summary>
    [Test]
    public void Q718_A01_SomeRoom_ThenNoRoom()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "stone", 399, cab);
        E.CreateItems(s, "stone", 3, s.Ground);
        var g = Group(s, CabinetSource.Floor, "stone");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.Store, 2), Is.EqualTo((1, (string?)"最多还能放1份石块（柜子容量200.00公斤）。")));
        var r = E.DoInstant(s, InstantRequest.StoreCabinetGroup(s.Ground, "stone", null, 2));
        Assert.That((r.Ok, r.Reason, r.MaxCount), Is.EqualTo((false, "最多还能放1份石块（柜子容量200.00公斤）。", (int?)1)));
        Assert.That(Sum(s, s.Ground, "stone"), Is.EqualTo(3), "不缩量、不部分放");
        Ok(E.DoInstant(s, InstantRequest.StoreCabinetGroup(s.Ground, "stone", null, 1)));
        g = Group(s, CabinetSource.Floor, "stone");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.Store, 1), Is.EqualTo((0, (string?)"柜子放不下石块（200.00/200.00公斤）。")));
    }

    /// <summary>
    /// Q718 独立件「最多还能放{最大值}件{物名}」（逐字稿 someRoomPieces）：柜内 396 份石块（198 公斤），屋内地面三口空金属锅（每口 1000 克 data/config），放 3 口最多 2 口。
    /// </summary>
    [Test]
    public void Q718_SomeRoomPieces()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "stone", 396, cab);
        E.CreateItems(s, "pot", 3, s.Ground);
        var g = Group(s, CabinetSource.Floor, "pot");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.Store, 3), Is.EqualTo((2, (string?)"最多还能放2件金属锅（柜子容量200.00公斤）。")));
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.Store, 2).why, Is.Null, "配对：2 口放得下");
    }

    /// <summary>
    /// Q853-A01：随身 29.5 公斤（废金属 20、铁片 20、木材 19，每份 500 克 data/config），柜内两把石刀（各 500 克）取 2 件到随身——
    /// 「携带后将超过30公斤，最多可取1件」，整次不取；普通按份物（石块两份）同情况「…最多可取1份」（配对）。
    /// </summary>
    [Test]
    public void Q853_A01_PiecesVsPortionsUnit()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "scrap", 20, ItemInstance.Carried);
        E.CreateItems(s, "iron_plate", 20, ItemInstance.Carried);
        E.CreateItems(s, "wood", 19, ItemInstance.Carried);
        Assert.That(E.CarriedGrams(s), Is.EqualTo(29500), "前提");
        E.CreateItems(s, "stone_knife", 2, cab);
        E.CreateItems(s, "stone", 2, cab);
        var knives = Group(s, CabinetSource.Cabinet, "stone_knife");
        Assert.That(E.CabinetTargetLimit(s, knives, CabinetTarget.TakeCarried, 2), Is.EqualTo((1, (string?)"携带后将超过30公斤，最多可取1件")));
        var r = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "stone_knife", null, 2, ItemInstance.Carried));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "携带后将超过30公斤，最多可取1件")));
        Assert.That(Sum(s, cab, "stone_knife"), Is.EqualTo(2), "整次不取");
        var stones = Group(s, CabinetSource.Cabinet, "stone");
        Assert.That(E.CabinetTargetLimit(s, stones, CabinetTarget.TakeCarried, 2), Is.EqualTo((1, (string?)"携带后将超过30公斤，最多可取1份")));
        Assert.That(E.CabinetTargetLimit(s, knives, CabinetTarget.TakeFloor, 2), Is.EqualTo((2, (string?)null)), "取到屋内地面不受随身限制（各去向分别算）");
    }

    // ───────────── Q760：来源区分开 ─────────────

    /// <summary>
    /// Q760-A01：随身木材 2、屋内地面木材 3 是两个组，不混取；屋内地面组放 3 份只动地面，日志「把屋内地面的木材×3放进{安全屋名}的柜子（柜内1.50公斤/200.00公斤）。」。
    /// </summary>
    [Test]
    public void Q760_A01_SourcesSeparate_StoreLog()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        E.CreateItems(s, "wood", 3, s.Ground);
        Assert.That(Group(s, CabinetSource.Carried, "wood").Total, Is.EqualTo(2));
        Assert.That(Group(s, CabinetSource.Floor, "wood").Total, Is.EqualTo(3));
        var logs = s.Log.Count;
        Ok(E.DoInstant(s, InstantRequest.StoreCabinetGroup(s.Ground, "wood", null, 3)));
        Assert.That((Sum(s, ItemInstance.Carried, "wood"), Sum(s, s.Ground, "wood"), Sum(s, cab, "wood")), Is.EqualTo((2, 0, 3)));
        Assert.That(s.Log.Skip(logs).Select(l => l.Text), Is.EqualTo(new[] { $"把屋内地面的木材×3放进{E.SafehouseName(s, s.CurrentLocation)}的柜子（柜内1.50公斤/200.00公斤）。" }));
    }

    // ───────────── Q759／Q855：牌组成员与正面数量 ─────────────

    /// <summary>
    /// Q759-A01／Q855-A01：5 份中 2 份预留再加另一批 4 份，形成 3 个真实批次——3 个成员、正面「×9（预留2）」、可移 7；同批跨堆合成一个成员、单成员隐藏收展键（Q759-A02）。
    /// </summary>
    [Test]
    public void Q759_A01_Q855_MembersFrontQty()
    {
        var (s, cab) = Inside();
        var five = E.CreateItems(s, Berry, 9, cab).Single();
        var four = E.SplitOff(s, five, 4);   // 起点：另一批 4 份（晚 60 分钟到期）
        four.ExpiresAt = five.ExpiresAt + 60;
        E.SplitOff(s, five, 2).ReservedBy = 999;
        var g = Group(s, CabinetSource.Cabinet, Berry);
        Assert.That(g.Members, Has.Count.EqualTo(3));
        Assert.That(g.Members.Select(m => (m.Count, m.Reserved)), Is.EquivalentTo(new[] { (3, 0), (2, 2), (4, 0) }), "各成员报自己的数量");
        Assert.That(GameEngine.DeckFrontQty(g.Items), Is.EqualTo("×9（预留2）"));
        Assert.That(g.Movable, Is.EqualTo(7));
        Assert.That(GameEngine.DeckToggleShown(g.Members), Is.True);

        var (t, cab2) = Inside();
        var one = E.CreateItems(t, Berry, 6, cab2).Single();
        E.SplitOff(t, one, 3);   // 同到期、同批：跨两个实例
        var single = Group(t, CabinetSource.Cabinet, Berry);
        Assert.That(single.Members, Has.Count.EqualTo(1), "同批跨实例只一个成员");
        Assert.That(GameEngine.DeckToggleShown(single.Members), Is.False, "单成员隐藏收展键");
        Assert.That(GameEngine.DeckFrontQty(single.Items), Is.EqualTo("×6"), "无预留不括注");
    }

    // ───────────── Q762／Q1196／Q1197：摘要与组名 ─────────────

    /// <summary>
    /// Q1196 验收（金属锅版）：装净水 300 毫升、占 2 槽食材的金属锅「当前：金属锅 · 净水300毫升 · 食材2/2」（金属锅食材槽 2，data/config containers.pot），
    /// 永久丢弃清单同一实例同一摘要「金属锅×1（净水300毫升 · 食材2/2）」；空锅「当前：金属锅 · 空锅 · 食材0/2」；水壶沿原水况「当前：分量水壶 · 净水 750/2000毫升」。
    /// </summary>
    [Test]
    public void Q1196_PotAndCanteenSummary_DiscardSame()
    {
        var (s, cab) = Inside();
        var pot = E.CreateItems(s, "pot", 1, cab).Single();
        E.CreateItems(s, "clean_water", 3, ItemInstance.ContainerOwner(pot.InstanceId));
        E.CreateItems(s, "raw_meat", 1, ItemInstance.ContainerOwner(pot.InstanceId));
        E.CreateItems(s, "raw_root", 1, ItemInstance.ContainerOwner(pot.InstanceId));
        Assert.That(E.CurrentLine(s, pot), Is.EqualTo("当前：金属锅 · 净水300毫升 · 食材2/2"));
        Assert.That(E.DiscardItemLabel(s, pot, 1), Is.EqualTo("金属锅×1（净水300毫升 · 食材2/2）"), "丢弃清单复用同一摘要");
        var empty = E.CreateItems(s, "pot", 1, cab).Single();
        Assert.That(E.CurrentLine(s, empty), Is.EqualTo("当前：金属锅 · 空锅 · 食材0/2"));
        var canteen = E.CreateItems(s, "ration_canteen", 1, cab).Single();
        canteen.LiquidId = "clean_water";
        canteen.LiquidMl = 750;
        Assert.That(E.CurrentLine(s, canteen), Is.EqualTo("当前：分量水壶 · 净水 750/2000毫升"));
    }

    /// <summary>Q762-A01：非白品质公开名＋耐久（白色省略）；切件不残留前件值。</summary>
    [Test]
    public void Q762_A01_QualityAndDurability_WhiteOmitted()
    {
        var (s, cab) = Inside();
        var spears = E.CreateItems(s, "wooden_spear", 2, cab);
        spears[0].Quality = "green";
        spears[0].MaxDurability = 30;
        spears[0].Durability = 12.5;
        spears[1].Quality = "white";
        spears[1].MaxDurability = 30;
        spears[1].Durability = 30;
        Assert.That(E.CurrentLine(s, spears[0]), Is.EqualTo("当前：木矛 · 绿 · 耐久12.50/30.00"));
        Assert.That(E.CurrentLine(s, spears[1]), Is.EqualTo("当前：木矛 · 耐久30.00/30.00"));
    }

    /// <summary>
    /// Q1197 验收：同一柜内组含空瓶、脏水瓶、净水瓶时组名「水瓶」、「本次：水瓶×2」，逐件仍三态名与毫升（「当前：瓶装净水 · 500毫升」、空瓶「当前：空水瓶」）；
    /// 取出日志用组名。
    /// </summary>
    [Test]
    public void Q1197_BottlesGroupName()
    {
        var (s, cab) = Inside();
        var empty = E.CreateItems(s, "water_bottle", 1, cab).Single();
        var dirty = E.CreateBottles(s, "dirty_water", 5, cab).Single();
        var clean = E.CreateBottles(s, "clean_water", 5, cab).Single();
        var groups = E.CabinetGroups(s, CabinetSource.Cabinet);
        Assert.That(groups, Has.Count.EqualTo(1), "三态水瓶同一组");
        var g = groups[0];
        Assert.That((g.Name, g.Total, g.Pieces), Is.EqualTo(("水瓶", 3, true)));
        Assert.That(g.Members.Select(m => E.InstanceName(m.Head)), Is.EquivalentTo(new[] { "空水瓶", "瓶装脏水", "瓶装净水" }));
        Assert.That(E.CabinetPlan(s, g, 2)!.PlanText, Is.EqualTo("本次：水瓶×2"));
        Assert.That(E.CurrentLine(s, clean), Is.EqualTo("当前：瓶装净水 · 500毫升"));
        Assert.That(E.CurrentLine(s, empty), Is.EqualTo("当前：空水瓶"), "缺项省略，不留悬空分隔符");
        var logs = s.Log.Count;
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "water_bottle", null, 3, s.Ground)));
        Assert.That(s.Log.Skip(logs).Single().Text, Is.EqualTo($"从{E.SafehouseName(s, s.CurrentLocation)}的柜子取出水瓶×3到屋内地面。"));
        Assert.That((dirty.LiquidId, dirty.LiquidMl), Is.EqualTo(("dirty_water", 500)), "每件状态原样携带");
    }

    /// <summary>
    /// Q757-A02：两口内容不同的锅组级放进柜子后各自 ID、水与食材不串；锅连内容整件计重、只算一次（柜内克重＝两口锅各自连内容之和）。
    /// </summary>
    [Test]
    public void Q757_A02_PotsKeepContents_WeightOnce()
    {
        var (s, cab) = Inside();
        var a = E.CreateItems(s, "pot", 1, ItemInstance.Carried).Single();
        var b = E.CreateItems(s, "pot", 1, ItemInstance.Carried).Single();
        E.CreateItems(s, "clean_water", 3, ItemInstance.ContainerOwner(a.InstanceId));
        E.CreateItems(s, "raw_meat", 1, ItemInstance.ContainerOwner(b.InstanceId));
        var before = E.CabinetGrams(s, s.CurrentLocation);
        var both = E.ItemGrams(s, a) + E.ItemGrams(s, b);
        Ok(E.DoInstant(s, InstantRequest.StoreCabinetGroup(ItemInstance.Carried, "pot", null, 2)));
        Assert.That((a.Owner, b.Owner), Is.EqualTo((cab, cab)));
        Assert.That(E.CabinetGrams(s, s.CurrentLocation) - before, Is.EqualTo(both));
        Assert.That(E.CurrentLine(s, a), Is.EqualTo("当前：金属锅 · 净水300毫升 · 食材0/2"));
        Assert.That(E.CurrentLine(s, b), Is.EqualTo("当前：金属锅 · 空锅 · 食材1/2"));
    }

    // ───────────── Q1198 与开发试用组 ─────────────

    /// <summary>Q1198 验收前提：随身只有一把简易斧时柜子随身区仍有它的组（按件，可移 1）；平铺行与组行同时显示由 bUnit B50b1CabinetUiTests 断言。</summary>
    [Test]
    public void Q1198_SingleCarriedPiece_HasGroup()
    {
        var (s, _) = Inside();
        var axe = E.CreateItems(s, "hatchet", 1, ItemInstance.Carried).Single();
        var g = Group(s, CabinetSource.Carried, "hatchet");
        Assert.That((g.Pieces, g.Total, g.Movable, g.Items.Single()), Is.EqualTo((true, 1, 1, axe)));
    }

    /// <summary>开发试用组只在已建安全屋屋内放（只造起点）：柜内修补包一组 5 件、水瓶一组 3 件、野果两批；屋外拒绝且不放。</summary>
    [Test]
    public void DebugCabinetKit_Contents()
    {
        var (s, cab) = Inside();
        E.DebugCabinetKit(s);
        Assert.That(Group(s, CabinetSource.Cabinet, "field_patch").Total, Is.EqualTo(5));
        Assert.That(Group(s, CabinetSource.Cabinet, "water_bottle").Total, Is.EqualTo(3));
        Assert.That(Group(s, CabinetSource.Cabinet, Berry).Members, Has.Count.EqualTo(2));
        Assert.That(Group(s, CabinetSource.Carried, "hatchet").Total, Is.EqualTo(1));
        Ok(E.ExitSafehouse(s));
        var n = s.Items.Count;
        Assert.That(E.DebugCabinetKit(s), Does.StartWith("开发：先在已建安全屋屋内"));
        Assert.That(s.Items.Count, Is.EqualTo(n));
    }
}
