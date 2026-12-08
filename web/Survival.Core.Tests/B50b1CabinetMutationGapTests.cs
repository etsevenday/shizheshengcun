using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B50b1 变异测试补测（stryker-batch.py 9151ee2e..55e822de 存活／无覆盖清单）：柜子正式文字、组键与排序、去向上限各分支、提交校验与日志、丢弃范围名与件注。
/// 期望写字面量并注出处（逐字稿 B50b 键表／Q711—Q719 表、S06 Q670／Q716／Q757／Q853、data/config）。起点只用 CreateItems／SplitOff／DebugBuildSafehouse 造。
/// </summary>
public class B50b1CabinetMutationGapTests : TestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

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

    /// <summary>逐字稿 B50b 键表 cabinet／deck／batchPhysical／batchPhysicalPiece／batchAvailable／batchReserved／batchOccupied／expandAria／collapseAria，Q711—Q719 表「最近到期」（暂用新鲜度，Q1024）。</summary>
    [Test]
    public void Copy_Formatters_Verbatim()
    {
        Assert.That(CabinetCopy.CabinetTitle(3), Is.EqualTo("柜内（3组）"));
        Assert.That(CabinetCopy.Deck(2), Is.EqualTo("牌组 · 2张"));
        Assert.That(CabinetCopy.BatchPhysical(2, 200), Is.EqualTo("×2 · 0.20公斤/份"));
        Assert.That(CabinetCopy.BatchPhysicalPiece(1, 1500), Is.EqualTo("×1 · 1.50公斤/件"));
        Assert.That(CabinetCopy.BatchAvailable(4), Is.EqualTo("可用×4"));
        Assert.That(CabinetCopy.BatchReserved(2), Is.EqualTo("预留×2"));
        Assert.That(CabinetCopy.BatchOccupied(1), Is.EqualTo("占用×1"));
        Assert.That(CabinetCopy.Nearest(50), Is.EqualTo("最近到期：新鲜度50%"));
        Assert.That(CabinetCopy.ExpandAria("野果", 2), Is.EqualTo("展开野果（2张）"));
        Assert.That(CabinetCopy.CollapseAria("野果", 2), Is.EqualTo("堆叠同组野果（2张）"));
    }

    /// <summary>
    /// 组键与牌组成员（S14 Q717 会话态按 owner＋物品＋卡侧记）：Key＝来源|owner|物品|卡侧、DeckKey＝owner|物品|卡侧；同批跨两实例的成员数量是两堆之和（Q759「同批跨满堆合成一个成员」）；
    /// 恰好 2 个成员显示收展键（Q759-A02 只有一个成员才隐藏）；独立件成员 Single、按份物成员不是。
    /// </summary>
    [Test]
    public void Keys_MemberCount_ToggleAtTwo_Single()
    {
        var (s, cab) = Inside();
        var six = E.CreateItems(s, "berry", 6, cab).Single();
        E.SplitOff(s, six, 2);   // 同批两实例
        var g = Group(s, CabinetSource.Cabinet, "berry");
        Assert.That((g.Key, g.DeckKey), Is.EqualTo(($"Cabinet|{cab}|berry|", $"{cab}|berry|")));
        Assert.That(g.Members, Has.Count.EqualTo(1));
        Assert.That((g.Members[0].Count, g.Members[0].Single), Is.EqualTo((6, false)));
        var knives = E.CreateItems(s, "stone_knife", 2, cab);
        var k = Group(s, CabinetSource.Cabinet, "stone_knife");
        Assert.That(k.Members.Select(m => (m.Single, m.Key)), Is.EqualTo(new[] { (true, "#" + knives[0].InstanceId), (true, "#" + knives[1].InstanceId) }));
        Assert.That(GameEngine.DeckToggleShown(k.Members), Is.True, "恰好 2 个成员也显示");
    }

    /// <summary>组顺序按物品配置表顺序（开发假设：策划案没定组序；data/config items 里 berry 第 3、wood 第 7、stone 第 9）；没有的组返回 null。</summary>
    [Test]
    public void GroupOrder_ConfigOrder_MissingIsNull()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "stone", 1, cab);
        E.CreateItems(s, "berry", 1, cab);
        E.CreateItems(s, "wood", 1, cab);
        Assert.That(E.CabinetGroups(s, CabinetSource.Cabinet).Select(g => g.ItemId), Is.EqualTo(new[] { "berry", "wood", "stone" }));
        Assert.That(E.CabinetGroupOf(s, CabinetSource.Cabinet, "hatchet", null), Is.Null);
    }

    /// <summary>
    /// 卡侧（S06 Q670「原卡侧／原分卡类别」不混）：用过的地牢奖励修补包与普通用过的包分两组（Q1195 只合同品阶同侧的包）；
    /// 屋外时「屋内地面」区没有组（S06 Q670「地面目的地只能本屋屋内」），即使外面地面有东西。
    /// </summary>
    [Test]
    public void Sides_RewardPatchSeparate_FloorOnlyInside()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "field_patch", 1, cab).Single().Durability = 40;
        var reward = E.CreateItems(s, "field_patch", 1, cab).Single();
        reward.Durability = 50;
        reward.RewardOrigin = "d_test";   // 起点：地牢奖励来源
        var groups = E.CabinetGroups(s, CabinetSource.Cabinet).Where(g => g.ItemId == "field_patch").ToList();
        Assert.That(groups, Has.Count.EqualTo(2));
        Assert.That(groups.Select(g => g.Side), Is.EquivalentTo(new string?[] { null, GameEngine.RewardCardSuffix }));

        Ok(E.ExitSafehouse(s));
        E.CreateItems(s, "wood", 2, s.Ground);
        Assert.That(E.CabinetGroups(s, CabinetSource.Floor), Is.Empty);
    }

    /// <summary>Q716「预留与占用统计互斥以免双计」：被预留又被行动锁着的一堆只算预留，不算占用；原因是全预留句。</summary>
    [Test]
    public void ReservedAndLocked_CountedOnceAsReserved()
    {
        var (s, cab) = Inside();
        var b = E.CreateItems(s, "berry", 3, cab).Single();
        b.ReservedBy = 999;
        s.StashedWork = new ActionState { LockedItemIds = { b.InstanceId } };
        var g = Group(s, CabinetSource.Cabinet, "berry");
        Assert.That((g.Reserved, g.Occupied, g.Held), Is.EqualTo((3, 0, (string?)"该物品已被预留")));
    }

    /// <summary>
    /// CabinetPlan 只接 1..可移数（Q670 数量下限 1、上限可移数）；按份物存取明细逐批「{物名}×{n}（新鲜度{p}%）」（暂用，见开发记录 B50b1.4）。
    /// 野果完整保鲜 1440 分钟（data/config），早批剩 720 → 50%。
    /// </summary>
    [Test]
    public void Plan_Bounds_PortionDetails()
    {
        var (s, cab) = Inside();
        var late = E.CreateItems(s, "berry", 5, cab).Single();
        E.SplitOff(s, late, 2).ExpiresAt = s.GameMinute + 720;
        var g = Group(s, CabinetSource.Cabinet, "berry");
        Assert.That(E.CabinetPlan(s, g, 0), Is.Null);
        Assert.That(E.CabinetPlan(s, g, 6), Is.Null);
        Assert.That(E.CabinetPlan(s, g, 5), Is.Not.Null, "配对：上限本身合法");
        Assert.That(E.CabinetPlan(s, g, 3)!.Details, Is.EqualTo(new[] { "野果×2（新鲜度50%）", "野果×1（新鲜度100%）" }));
        Assert.That(E.CabinetPlan(s, g, 3)!.Stamp, Is.Null, "按份物不带快照（开发假设 3）");
    }

    /// <summary>Q757-A04：快照含锅内容与弹仓——确认后锅里多了食材、或某件弹仓数变了，带原快照提交都拒「物品已变，请重选。」。</summary>
    [Test]
    public void Stamp_PotContentsAndAmmo()
    {
        var (s, cab) = Inside();
        var pot = E.CreateItems(s, "pot", 1, cab).Single();
        var stamp = E.CabinetPlan(s, Group(s, CabinetSource.Cabinet, "pot"), 1)!.Stamp;
        E.CreateItems(s, "raw_meat", 1, ItemInstance.ContainerOwner(pot.InstanceId));
        var r = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "pot", null, 1, s.Ground, stamp));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "物品已变，请重选。")));

        var spear = E.CreateItems(s, "wooden_spear", 1, cab).Single();
        var st2 = E.CabinetPlan(s, Group(s, CabinetSource.Cabinet, "wooden_spear"), 1)!.Stamp;
        spear.LoadedAmmo += 1;   // 起点：弹仓数变化
        var r2 = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wooden_spear", null, 1, s.Ground, st2));
        Assert.That((r2.Ok, r2.Reason), Is.EqualTo((false, "物品已变，请重选。")));
        Assert.That((pot.Owner, spear.Owner), Is.EqualTo((cab, cab)));
    }

    /// <summary>
    /// Q853 取到随身的各分支：
    /// ① 想取数等于最大数时无原因；② 卡位够 2 张、重量只够 1 件时报重量句（S06 Q853「原满卡／超重具体原因照旧」），不报卡位；
    /// ③ 随身 4 张卡取 2 件，「随身卡位已满（4/5张）：会多出一张新卡，请先放下或用掉一张；最多可取1件」；④ 5 张卡满只写原卡位句；⑤ 一件都拿不动「携带后将超过30公斤，拿不动了」。
    /// 废金属、铁片、木材每份 500 克，野果 200 克，石刀 500 克（data/config）。
    /// </summary>
    [Test]
    public void TakeCarried_Limits_AllBranches()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "scrap", 20, ItemInstance.Carried);
        E.CreateItems(s, "iron_plate", 20, ItemInstance.Carried);
        E.CreateItems(s, "wood", 19, ItemInstance.Carried);   // 3 张卡、29.5 公斤
        E.CreateItems(s, "stone_knife", 3, cab);
        var g = Group(s, CabinetSource.Cabinet, "stone_knife");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.TakeCarried, 1), Is.EqualTo((1, (string?)null)), "① 等于最大数");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.TakeCarried, 2), Is.EqualTo((1, (string?)"携带后将超过30公斤，最多可取1件")), "② 卡位够、重量不够");

        s.Items.RemoveAll(i => i.IsCarried);
        foreach (var id in new[] { "wood", "fiber", "cloth", "berry" }) E.CreateItems(s, id, 1, ItemInstance.Carried);
        g = Group(s, CabinetSource.Cabinet, "stone_knife");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.TakeCarried, 2),
            Is.EqualTo((1, (string?)"随身卡位已满（4/5张）：会多出一张新卡，请先放下或用掉一张；最多可取1件")), "③");
        E.CreateItems(s, "scrap", 1, ItemInstance.Carried);
        g = Group(s, CabinetSource.Cabinet, "stone_knife");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.TakeCarried, 1),
            Is.EqualTo((0, (string?)"随身卡位已满（5/5张）：会多出一张新卡，请先放下或用掉一张")), "④");

        s.Items.RemoveAll(i => i.IsCarried);
        E.CreateItems(s, "scrap", 20, ItemInstance.Carried);
        E.CreateItems(s, "iron_plate", 20, ItemInstance.Carried);
        E.CreateItems(s, "wood", 19, ItemInstance.Carried);
        E.CreateItems(s, "berry", 2, ItemInstance.Carried);   // 29.9 公斤、4 张卡（同 B17 SH05）
        g = Group(s, CabinetSource.Cabinet, "stone_knife");
        Assert.That(E.CabinetTargetLimit(s, g, CabinetTarget.TakeCarried, 1), Is.EqualTo((0, (string?)"携带后将超过30公斤，拿不动了")), "⑤");
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "stone_knife", null, 1, s.Ground)));
        Assert.That(s.Items.Count(i => i.Owner == s.Ground && i.ItemId == "stone_knife"), Is.EqualTo(1), "取到屋内地面不受随身限制");
    }

    /// <summary>Q670 数量框：「1」合法（下限 1），空串与 null 都写「请输入1到{最大值}之间的整数。」。</summary>
    [Test]
    public void Quantity_One_Valid_NullInvalid()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "berry", 3, cab);
        var g = Group(s, CabinetSource.Cabinet, "berry");
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, "1"), Is.Null);
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, null!), Is.EqualTo("请输入1到3之间的整数。"));
        Assert.That(E.CabinetButtonBlocked(s, g, CabinetTarget.TakeFloor, " 2 "), Is.Null, "前后空格不算错");
    }

    /// <summary>
    /// 组级提交的来源／去向校验（沿原单件柜子路径的原句）：不是随身或屋内地面的物品不能放、不是这间柜子的物品不能取、去向只能随身或屋内地面；
    /// 去向为空按随身；物品号为空报「当前没有可转移的数量。」；每次失败都不动。
    /// </summary>
    [Test]
    public void Submit_OwnerZoneValidation()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "wood", 3, cab);
        var bad = E.DoInstant(s, InstantRequest.StoreCabinetGroup(cab, "wood", null, 1));
        Assert.That((bad.Ok, bad.Reason), Is.EqualTo((false, "只能把随身或屋内地面的物品放进柜子")));
        var noOwner = E.DoInstant(s, new InstantRequest { Kind = InstantKind.StoreCabinet, Count = 1, Group = true, GroupItemId = "wood" });
        Assert.That((noOwner.Ok, noOwner.Reason), Is.EqualTo((false, "只能把随身或屋内地面的物品放进柜子")));
        var notCab = E.DoInstant(s, InstantRequest.TakeCabinetGroup(s.Ground, "wood", null, 1, ItemInstance.Carried));
        Assert.That((notCab.Ok, notCab.Reason), Is.EqualTo((false, "不是这间安全屋柜子里的物品")));
        var zone = E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wood", null, 1, "elsewhere"));
        Assert.That((zone.Ok, zone.Reason), Is.EqualTo((false, "只能取到随身或屋内地面")));
        var noItem = E.DoInstant(s, new InstantRequest { Kind = InstantKind.TakeCabinet, Count = 1, Group = true, GroupOwner = cab });
        Assert.That((noItem.Ok, noItem.Reason), Is.EqualTo((false, "当前没有可转移的数量。")));
        Assert.That(s.Items.Where(i => i.Owner == cab && i.ItemId == "wood").Sum(i => i.Count), Is.EqualTo(3), "失败都不动");

        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wood", null, 1, null)));
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wood", null, 1, "")));
        Assert.That(s.Items.Where(i => i.IsCarried && i.ItemId == "wood").Sum(i => i.Count), Is.EqualTo(2), "去向为空按随身");
    }

    /// <summary>
    /// Q670「先按真实到期与保护规则处理过期物，再实时重配」：提交前早批已到期未转换，取 3 份取晚批 3，早批当场在柜里转为腐败物（S06 Q610）；
    /// 成功后柜子「上次记录」立即更新（S09 X2.6 远处只读上次记录）。
    /// </summary>
    [Test]
    public void Submit_ConvertsDueFirst_RecordsCabinet()
    {
        var (s, cab) = Inside();
        var late = E.CreateItems(s, "berry", 5, cab).Single();
        E.SplitOff(s, late, 2).ExpiresAt = s.GameMinute;   // 起点：早批此刻到期、尚未转换
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "berry", null, 3, s.Ground)));
        Assert.That(s.Items.Where(i => i.Owner == s.Ground && i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(3));
        Assert.That(s.Items.Where(i => i.Owner == cab).Select(i => (i.ItemId, i.Count)), Is.EqualTo(new[] { (GameEngine.SpoiledMatterId, 2) }), "早批已在柜里转换");
        var (lines, _) = E.CabinetRecord(s, s.CurrentLocation);
        Assert.That(lines.Select(l => (l.ItemId, l.Count)), Is.EqualTo(new[] { (GameEngine.SpoiledMatterId, 2) }));
    }

    /// <summary>Q670 成功句的来源／去向：从随身放进写「把随身的…」，取到随身写「…到随身。」。</summary>
    [Test]
    public void Logs_CarriedWording()
    {
        var (s, cab) = Inside();
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        var name = E.SafehouseName(s, s.CurrentLocation);
        var n = s.Log.Count;
        Ok(E.DoInstant(s, InstantRequest.StoreCabinetGroup(ItemInstance.Carried, "wood", null, 2)));
        Ok(E.DoInstant(s, InstantRequest.TakeCabinetGroup(cab, "wood", null, 1, ItemInstance.Carried)));
        Assert.That(s.Log.Skip(n).Select(l => l.Text), Is.EqualTo(new[]
        {
            $"把随身的木材×2放进{name}的柜子（柜内1.00公斤/200.00公斤）。",
            $"从{name}的柜子取出木材×1到随身。",
        }));
    }

    /// <summary>
    /// 柜内组行「丢弃」（Q857、Q1197）：目标键与卡片侧整组不同（两处子区不串）；三态水瓶组的丢弃子区标题物名用组名「水瓶」，卡片侧整组用首件名；
    /// 永久丢弃清单件注摘要为空时不加括号（空水瓶「空水瓶×1」）。
    /// </summary>
    [Test]
    public void Discard_CabinetGroupKeyAndName_EmptyNote()
    {
        var (s, cab) = Inside();
        var empty = E.CreateItems(s, "water_bottle", 1, cab).Single();
        E.CreateBottles(s, "clean_water", 5, cab);
        var cabT = DiscardTarget.CabinetGroup(cab, "water_bottle", null);
        var cardT = DiscardTarget.Group(cab, "water_bottle", null);
        Assert.That(cabT.Key, Is.Not.EqualTo(cardT.Key));
        Assert.That(E.DiscardViewOf(s, cabT).Name, Is.EqualTo("水瓶"));
        Assert.That(E.DiscardViewOf(s, cardT).Name, Is.Not.EqualTo("水瓶"), "配对：卡片侧整组沿原写法");
        Assert.That(E.DiscardItemLabel(s, empty, 1), Is.EqualTo("空水瓶×1"));
    }
}
