using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B65b 对象检查层导航（内核部分）。
/// S10「2026-11-19 D15、D16」（D15 实际归属路径、D16 同一父层的「上一件」「下一件」）、S14 D15-01／D15-02／D16-02／D16-03、
/// R06「2026-11-20 D44」与 S14 D44-01；02 Q1073 A（检查层路径无「加工位」段）、Q1074 A（同类＝同一物品定义）、Q1075 A（尸体检查层三段）、
/// Q1119 A（地面、随身、同一火堆原范围）、Q1120 A（只给火堆、火堆内锅、锅内食材检查层加路径，地面／随身的锅沿原卡片操作）。
/// 期望里的名字：「火堆」「金属锅」「生肉」为 S10 D15 例句；「兽皮」R06 §3；狼尸体产物 3 份生肉、1 张兽皮为 R06 §2 主表；
/// 「石刀／厨房刀／简易斧」为 R06 §1【实现同步】所列工具；缺工具句「需要随身有效的…」与坏工具句「这件工具已损坏，请更换或维修。」为 R06 B51 节／Q726 原句。
/// </summary>
public class B65bInspectNavTests : TestBase
{
    private const string Carried = ItemInstance.Carried;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>营地，清掉开局的锅、水壶、水瓶、刀斧和尸体（起点由各测试自己放）。</summary>
    private GameState Camp()
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        s.SuppressEnemyApproach = true;
        s.Items.RemoveAll(i => i.ItemId is "pot" or "ration_canteen" or "water_bottle" or "stone_knife" or "kitchen_knife" or "hatchet" or "raw_meat"
            || i.ItemId.StartsWith("carcass_", StringComparison.Ordinal));
        s.Layout.Clear();
        return s;
    }

    /// <summary>只造起点：一口锅放上当前区（首座）火堆，锅里一份生肉。</summary>
    private (ItemInstance pot, ItemInstance meat) PotWithMeat(GameState s, string? fireId = null)
    {
        var pot = E.CreateItems(s, "pot", 1, s.Ground).Single();
        Ok(E.DoInstant(s, fireId == null ? InstantRequest.PutInFire(pot.InstanceId) : InstantRequest.PutInFire(pot.InstanceId).AtFire(fireId)));
        var raw = E.CreateItems(s, "raw_meat", 1, s.Ground).Single();
        Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(raw.InstanceId, pot.InstanceId, 1)));
        var meat = s.Items.Single(i => i.ItemId == "raw_meat" && i.Owner == ItemInstance.ContainerOwner(pot.InstanceId));
        return (pot, meat);
    }

    private ItemInstance Canteen(GameState s, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, "ration_canteen", 1, owner).Single();
        c.LiquidId = water;
        c.LiquidMl = ml;
        return c;
    }

    private static int[] Ids(IEnumerable<ItemInstance> list) => list.Select(i => i.InstanceId).ToArray();

    // ───────────── D15 ─────────────

    /// <summary>
    /// S10 D15「火堆 › 金属锅 › 生肉」、Q1073 A「不含加工位段」：锅内生肉的检查层路径三段依次为火堆、金属锅、生肉，锅段绑定这口锅的实例号；
    /// 锅页两段、锅里的水「火堆 › 金属锅 › 净水」；火堆本层只有「火堆」一段。任何一段都不是「加工位{序号}」。
    /// </summary>
    [Test]
    public void D15_PotFoodPath_NoSlotSegment()
    {
        var s = Camp();
        var (pot, meat) = PotWithMeat(s);
        var path = E.InspectPath(s, s.Ground, meat)!;
        Assert.That(path.Count, Is.EqualTo(3));
        Assert.That(path.Select(c => c.Label), Is.EqualTo(new[] { "火堆", "金属锅", "生肉" }));
        Assert.That(path.Select(c => c.Kind), Is.EqualTo(new[] { "fire", "pot", "content" }));
        Assert.That(path[1].InstanceId, Is.EqualTo(pot.InstanceId), "锅段绑定这口锅");
        Assert.That(path[2].InstanceId, Is.EqualTo(meat.InstanceId));
        Assert.That(E.InspectPath(s, s.Ground, pot)!.Select(c => c.Label), Is.EqualTo(new[] { "火堆", "金属锅" }));
        Assert.That(E.InspectPath(s, s.Ground, pot, "clean_water")!.Select(c => c.Label), Is.EqualTo(new[] { "火堆", "金属锅", "净水" }));
        Assert.That(E.InspectPath(s, s.Ground, null)!.Select(c => c.Label), Is.EqualTo(new[] { "火堆" }));
        // 对照：右栏原 Q339 路径仍带「加工位」段（Q1073 A 右栏不动）
        Assert.That(E.FireCrumbs(s, meat)!.Select(c => c.Kind), Is.EqualTo(new[] { "fire", "slot", "pot", "content" }));
    }

    /// <summary>S10 D15：直接放在火堆加工位上的直烤生肉，路径「火堆 › 生肉」（同样不含加工位段）。</summary>
    [Test]
    public void D15_DirectRoastPath()
    {
        var s = Camp();
        var raw = E.CreateItems(s, "raw_meat", 1, s.Ground).Single();
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(raw.InstanceId, 0, 1)));
        var inSlot = E.FireSlots(s, s.Ground)[0]!;
        Assert.That(inSlot.ItemId, Is.EqualTo("raw_meat"), "起点：生肉在加工位1");
        var path = E.InspectPath(s, s.Ground, inSlot)!;
        Assert.That(path.Select(c => c.Label), Is.EqualTo(new[] { "火堆", "生肉" }));
    }

    /// <summary>
    /// S14 D15-01「同名邻锅或邻炉不被选中」：同区两座火堆各一口金属锅。按第一座取第二座锅里的生肉没有路径（不存在的父层不加入，不改认另一座），
    /// 各按自己那一座才有路径，锅段各绑自己的锅。地面上的锅里的生肉也没有火堆路径（Q1120 A 地面的锅沿原卡片操作）。
    /// </summary>
    [Test]
    public void D15_01_TwoFires_SameNamePots_NotMixed()
    {
        var s = Camp();
        var fac = E.FacOf(s, s.Ground)!;
        fac.FacilityId = GameEngine.FireIdOf(s.Ground);
        fac.ExtraFires.Add(new FacilityState { FacilityId = GameEngine.FireIdOf(s.Ground) + "#7", FireBuilt = true });
        var fires = E.FiresIn(s, s.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(2), "起点：同区两座");
        var (pot1, meat1) = PotWithMeat(s, fires[0].Id);
        var (pot2, meat2) = PotWithMeat(s, fires[1].Id);
        Assert.That(E.InspectPath(s, fires[0].Key, meat2), Is.Null, "第二座的锅不进第一座的路径");
        Assert.That(E.InspectPath(s, fires[1].Key, meat1), Is.Null);
        Assert.That(E.InspectPath(s, fires[0].Key, meat1)![1].InstanceId, Is.EqualTo(pot1.InstanceId));
        Assert.That(E.InspectPath(s, fires[1].Key, meat2)![1].InstanceId, Is.EqualTo(pot2.InstanceId));
        Assert.That(E.InspectPath(s, fires[1].Key, meat2)![0].FireId, Is.EqualTo(fires[1].Id));

        var groundPot = E.CreateItems(s, "pot", 1, s.Ground).Single();
        var raw = E.CreateItems(s, "raw_meat", 1, s.Ground).Single();
        Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(raw.InstanceId, groundPot.InstanceId, 1)));
        var inGround = s.Items.Single(i => i.Owner == ItemInstance.ContainerOwner(groundPot.InstanceId));
        Assert.That(E.InspectPath(s, fires[0].Key, inGround), Is.Null, "地面锅里的东西没有火堆路径");
        Assert.That(E.InspectPath(s, fires[0].Key, groundPot), Is.Null);
    }

    // ───────────── 变异测试补测（B65b.8） ─────────────

    /// <summary>
    /// S10 D15「火堆 › 金属锅 › 生肉」的段类型：锅里的水「净水」是内容段（不是锅段）；直接放在加工位上的直烤生肉没有锅，路径两段为火堆段、内容段（不把生肉当锅段）。
    /// 锅里两份生肉时内容段写「生肉×2」——与右栏 Q339 原路径（FacilityViewRules.FireCrumbs）同一内容段写法，只少「加工位」段（Q1073 A）。
    /// </summary>
    [Test]
    public void D15_SegmentKinds_AndContentCount()
    {
        var s = Camp();
        var pot = E.CreateItems(s, "pot", 1, s.Ground).Single();
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        Assert.That(E.InspectPath(s, s.Ground, pot, "clean_water")!.Select(c => c.Kind), Is.EqualTo(new[] { "fire", "pot", "content" }), "锅里的水是内容段");

        // 现行放锅、放加工位都按一份一件；一叠两份只来自读入的旧存档，这里直接把锅里那份记成两份
        var raw2 = E.CreateItems(s, "raw_meat", 1, s.Ground).Single();
        Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(raw2.InstanceId, pot.InstanceId, 1)));
        var two = s.Items.Single(i => i.ItemId == "raw_meat" && i.Owner == ItemInstance.ContainerOwner(pot.InstanceId));
        two.Count = 2;
        Assert.That(E.InspectPath(s, s.Ground, two)!.Count, Is.EqualTo(3), "起点：仍在这口锅里");
        var path = E.InspectPath(s, s.Ground, two)!;
        Assert.That(path.Select(c => c.Label), Is.EqualTo(new[] { "火堆", "金属锅", "生肉×2" }));
        Assert.That(path[2].Label, Is.EqualTo(E.FireCrumbs(s, two)![3].Label), "与右栏原路径内容段同写法");

        var t = Camp();
        var raw = E.CreateItems(t, "raw_meat", 1, t.Ground).Single();
        Ok(E.DoInstant(t, InstantRequest.PutInFireSlot(raw.InstanceId, 0, 1)));
        var roast = E.FireSlots(t, t.Ground)[0]!;
        Assert.That(E.InspectPath(t, t.Ground, roast)!.Select(c => c.Kind), Is.EqualTo(new[] { "fire", "content" }), "直烤生肉是内容段，不是锅段");
        Assert.That(E.InspectPath(t, t.Ground, roast)![1].InstanceId, Is.EqualTo(roast.InstanceId));
    }

    /// <summary>S10 D15「不存在的父层不进路径」：菜单绑定的火堆键找不到这一座（例：已不存在）时没有路径，不改认别的火堆。</summary>
    [Test]
    public void D15_MissingFire_NoPath()
    {
        var s = Camp();
        var (_, meat) = PotWithMeat(s);
        Assert.That(E.InspectPath(s, GameEngine.FireIdOf(s.Ground) + "#99", meat), Is.Null);
        Assert.That(E.InspectPath(s, GameEngine.FireIdOf(s.Ground) + "#99", null), Is.Null);
        Assert.That(E.InspectPath(s, s.Ground, null), Is.Not.Null, "配对：这一座在就有路径");
    }

    /// <summary>
    /// Q1119 A「只在已有详情且确有候选时启用」、Q1120 A：本批卡下操作窗的切换只给储水容器；地面两把同名石刀、两份生肉不是可切换容器，候选为空（不出按钮）。
    /// 配对：同一地面两只分量水壶有两件候选。
    /// </summary>
    [Test]
    public void D16_NonContainers_NotSwitchable()
    {
        var s = Camp();
        var k1 = E.CreateItems(s, "stone_knife", 1, s.Ground).Single();
        E.CreateItems(s, "stone_knife", 1, s.Ground);
        Assert.That(E.PeerSwitchable(k1), Is.False);
        Assert.That(E.RowPeers(s, k1, ShelfSort.Manual), Is.Empty);
        var m1 = E.CreateItems(s, "raw_meat", 1, s.Ground).Single();
        Assert.That(E.PeerSwitchable(m1), Is.False);
        var c1 = Canteen(s, s.Ground);
        Canteen(s, s.Ground);
        Assert.That(E.RowPeers(s, c1, ShelfSort.Manual).Count, Is.EqualTo(2), "配对：两只分量水壶");
    }

    /// <summary>
    /// S10 D16「目标失效时……仍在有效的当前详情」与 PeerSteps 约定：当前件已不在候选里（离开了这一行）时两个方向都没有，不拿候选里的第一件或第二件顶上。
    /// 配对：在候选里时首件只有下一件。
    /// </summary>
    [Test]
    public void D16_CurrentNotInPeers_NoSteps()
    {
        var s = Camp();
        var c1 = Canteen(s, s.Ground);
        var c2 = Canteen(s, s.Ground);
        var c3 = Canteen(s, s.Ground);
        var peers = E.RowPeers(s, c1, ShelfSort.Manual);
        Assert.That(peers.Count, Is.EqualTo(3), "起点：三只");
        var gone = Canteen(s, Carried);
        GameEngine.PeerSteps(peers, gone.InstanceId, out var prev, out var next);
        Assert.That((prev, next), Is.EqualTo(((ItemInstance?)null, (ItemInstance?)null)));
        GameEngine.PeerSteps(new List<ItemInstance> { c2 }, gone.InstanceId, out var p1, out var n1);
        Assert.That((p1, n1), Is.EqualTo(((ItemInstance?)null, (ItemInstance?)null)), "只有一件且不是当前件");
        GameEngine.PeerSteps(peers, c1.InstanceId, out var p0, out var n0);
        Assert.That((p0, n0!.InstanceId), Is.EqualTo(((ItemInstance?)null, c2.InstanceId)), "配对：首件只有下一件");
        Assert.That(Ids(peers), Does.Contain(c3.InstanceId));
    }

    /// <summary>S10 D15 查看只读：取路径前后存档逐字相同。</summary>
    [Test]
    public void D15_ReadOnly()
    {
        var s = Camp();
        var (_, meat) = PotWithMeat(s);
        var before = SaveSerializer.Serialize(s);
        E.InspectPath(s, s.Ground, meat);
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before));
    }

    // ───────────── D16 ─────────────

    /// <summary>
    /// S14 D16-03（Q1119 A、Q1074 A）：当前地面两只分量水壶，候选正好这两只、按显示顺序（地面牌组顺序：无保质按实例先后）；
    /// 随身的分量水壶、地面的水瓶（不同定义）都不混入；第一只只有「下一件」、第二只只有「上一件」（S10 D16 首尾禁用、不循环）。
    /// 随身那只单独一件：两个方向都没有（仅有一件省略按钮）。
    /// </summary>
    [Test]
    public void D16_03_GroundTwoCanteens_OnlySameParentSameDef()
    {
        var s = Camp();
        var c1 = Canteen(s, s.Ground, "clean_water", 500);
        var c2 = Canteen(s, s.Ground, "dirty_water", 1200);
        var mine = Canteen(s, Carried);
        E.CreateItems(s, "water_bottle", 1, s.Ground);
        var peers = E.RowPeers(s, c1, ShelfSort.Manual);
        Assert.That(peers.Count, Is.EqualTo(2));
        Assert.That(Ids(peers), Is.EqualTo(new[] { c1.InstanceId, c2.InstanceId }));
        Assert.That(Ids(E.RowPeers(s, c2, ShelfSort.Manual)), Is.EqualTo(Ids(peers)), "两只看到的是同一张候选表");

        GameEngine.PeerSteps(peers, c1.InstanceId, out var p1, out var n1);
        Assert.That(p1, Is.Null, "首件没有上一件");
        Assert.That(n1!.InstanceId, Is.EqualTo(c2.InstanceId));
        GameEngine.PeerSteps(peers, c2.InstanceId, out var p2, out var n2);
        Assert.That(p2!.InstanceId, Is.EqualTo(c1.InstanceId));
        Assert.That(n2, Is.Null, "末件没有下一件，不循环回第一只");

        var minePeers = E.RowPeers(s, mine, ShelfSort.Manual);
        Assert.That(Ids(minePeers), Is.EqualTo(new[] { mine.InstanceId }), "随身只有自己");
        GameEngine.PeerSteps(minePeers, mine.InstanceId, out var p3, out var n3);
        Assert.That((p3, n3), Is.EqualTo(((ItemInstance?)null, (ItemInstance?)null)));
    }

    /// <summary>
    /// S10 D16「沿原显示顺序绑定真实实例」：随身三只水瓶，手排把第三只挪到最前后候选顺序跟着变；中间那只两个方向都有。
    /// 本行切到「按名称」时按该行显示顺序（S06 D19 拼音升序：「空水瓶」在「瓶装净水」之前）。
    /// </summary>
    [Test]
    public void D16_FollowsRowDisplayOrder()
    {
        var s = Camp();
        var b1 = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        b1.LiquidId = "clean_water";
        b1.LiquidMl = 500;
        var b2 = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        var b3 = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        Assert.That(Ids(E.RowPeers(s, b1, ShelfSort.Manual)), Is.EqualTo(new[] { b1.InstanceId, b2.InstanceId, b3.InstanceId }), "起点：按实例先后");
        Ok(E.DoInstant(s, InstantRequest.Reorder(Carried, E.CardKey(b3), 0)));
        var peers = E.RowPeers(s, b1, ShelfSort.Manual);
        Assert.That(Ids(peers), Is.EqualTo(new[] { b3.InstanceId, b1.InstanceId, b2.InstanceId }), "手排后跟着新顺序");
        GameEngine.PeerSteps(peers, b1.InstanceId, out var prev, out var next);
        Assert.That((prev!.InstanceId, next!.InstanceId), Is.EqualTo((b3.InstanceId, b2.InstanceId)), "中间一件两个方向都有");

        var byName = E.RowPeers(s, b1, ShelfSort.Name);
        Assert.That(byName.Count, Is.EqualTo(3));
        Assert.That(Ids(byName), Is.EqualTo(new[] { b3.InstanceId, b2.InstanceId, b1.InstanceId }), "按名称：两只空水瓶（沿手排）在瓶装净水前");
    }

    /// <summary>
    /// Q1120 A「地面、随身的锅沿原卡片操作」：地面两口金属锅不给切换（不是可切换容器、候选为空）；配对：分量水壶可切换。
    /// S14 D16-03「同一火堆只有一口可查看的锅时不显示切换」：火堆锅页的候选只有这一口（S09 火堆最多一口锅）。
    /// </summary>
    [Test]
    public void D16_PotsNotOnCardWindow_FireHasOnlyOnePot()
    {
        var s = Camp();
        var g1 = E.CreateItems(s, "pot", 1, s.Ground).Single();
        E.CreateItems(s, "pot", 1, s.Ground);
        Assert.That(E.PeerSwitchable(g1), Is.False);
        Assert.That(E.RowPeers(s, g1, ShelfSort.Manual), Is.Empty);
        var c = Canteen(s, s.Ground);
        Assert.That(E.PeerSwitchable(c), Is.True, "配对：分量水壶可切换");

        var (pot, _) = PotWithMeat(s);
        var firePeers = E.FirePotPeers(s, s.Ground, pot);
        Assert.That(Ids(firePeers), Is.EqualTo(new[] { pot.InstanceId }));
        GameEngine.PeerSteps(firePeers, pot.InstanceId, out var prev, out var next);
        Assert.That((prev, next), Is.EqualTo(((ItemInstance?)null, (ItemInstance?)null)), "只有一口锅：不出切换");
    }

    // ───────────── D44 ─────────────

    /// <summary>
    /// S14 D44-01、Q1075 A：当前地面一具狼尸体、随身一把石刀——「可用工具」就是这把石刀；「预计产物」为配置固定的生肉 3、兽皮 1（R06 §2 主表 carcass_wolf）。
    /// 查看前后存档逐字相同（不预留、不抽取、不推进时间、不触发遭遇）。
    /// </summary>
    [Test]
    public void D44_01_WolfCarcass_ToolAndOutputs_ReadOnly()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, Carried).Single();
        var wolf = E.CreateItems(s, "carcass_wolf", 1, s.Ground).Single();
        var before = SaveSerializer.Serialize(s);
        var ci = E.InspectCarcass(s, wolf)!;
        Assert.That(ci.Tool!.InstanceId, Is.EqualTo(knife.InstanceId));
        Assert.That(ci.ToolWhy, Is.Null);
        Assert.That(ci.Outputs.Count, Is.EqualTo(2));
        Assert.That(ci.Outputs.Select(o => (o.Key, o.Value)), Is.EqualTo(new[] { ("raw_meat", 3), ("hide", 1) }));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "查看只读");
        Assert.That(E.InspectCarcass(s, knife), Is.Null, "不是尸体没有尸体检查层");
    }

    /// <summary>
    /// Q1075 A「只列这次会用的那把」：随身两把石刀，成色低的那把不列；按检查层看到的工具开工，实际锁定的就是这一把；
    /// 完成后产物与「预计产物」一致（生肉 3、兽皮 1 落当前地面）、尸体整件消失只处理一次、这把刀成功磨损 1（R06 §2「成功磨损1」）。
    /// </summary>
    [Test]
    public void D44_ToolShownIsTheOneUsed_OutputsMatch()
    {
        var s = Camp();
        var worn = E.CreateItems(s, "stone_knife", 1, Carried).Single();
        var good = E.CreateItems(s, "stone_knife", 1, Carried).Single();
        worn.MaxDurability = 20;
        worn.Durability = 5;
        good.MaxDurability = 20;
        good.Durability = 18;
        var wolf = E.CreateItems(s, "carcass_wolf", 1, s.Ground).Single();
        var ci = E.InspectCarcass(s, wolf)!;
        Assert.That(ci.Tool!.InstanceId, Is.EqualTo(good.InstanceId), "成色高的那把");

        Start(s, ActionRequest.Butcher(wolf.InstanceId));
        Assert.That(s.Main!.ToolInstanceId, Is.EqualTo(ci.Tool.InstanceId), "开工用的就是检查层列出的那把");
        Run(s);
        Assert.That(s.Items.Any(i => i.InstanceId == wolf.InstanceId), Is.False, "尸体整件处理一次");
        Assert.That(Count(s, "raw_meat", s.Ground), Is.EqualTo(3));
        Assert.That(Count(s, "hide", s.Ground), Is.EqualTo(1));
        Assert.That(good.Durability, Is.EqualTo(17).Within(1e-9));
        Assert.That(worn.Durability, Is.EqualTo(5).Within(1e-9), "另一把不动");
    }

    /// <summary>
    /// S14 D44-01「缺工具时不能开始」、Q1075 A「没有时写原缺工具原因」：随身没有刀斧——没有工具，原因为原句「需要随身有效的石刀/厨房刀/简易斧」，
    /// 与开工拒绝同一句；配对：放一把石刀后有工具、可以开始。
    /// </summary>
    [Test]
    public void D44_NoTool_OriginalReason_CannotStart()
    {
        var s = Camp();
        var wolf = E.CreateItems(s, "carcass_wolf", 1, s.Ground).Single();
        var ci = E.InspectCarcass(s, wolf)!;
        Assert.That(ci.Tool, Is.Null);
        Assert.That(ci.ToolWhy, Is.EqualTo("需要随身有效的石刀/厨房刀/简易斧"));
        Assert.That(E.CanStart(s, ActionRequest.Butcher(wolf.InstanceId)), Is.EqualTo(ci.ToolWhy));

        E.CreateItems(s, "stone_knife", 1, Carried);
        Assert.That(E.InspectCarcass(s, wolf)!.Tool, Is.Not.Null);
        Assert.That(E.CanStart(s, ActionRequest.Butcher(wolf.InstanceId)), Is.Null, "配对：有刀可开始");
    }

    /// <summary>Q726-A02（R06 B51 节「全 0 损坏句同 R02」）：随身唯一的石刀真实耐久 0——没有可用工具，原因「这件工具已损坏，请更换或维修。」。</summary>
    [Test]
    public void D44_BrokenTool_BrokenReason()
    {
        var s = Camp();
        var knife = E.CreateItems(s, "stone_knife", 1, Carried).Single();
        knife.MaxDurability = 20;
        knife.Durability = 0;
        var wolf = E.CreateItems(s, "carcass_wolf", 1, s.Ground).Single();
        var ci = E.InspectCarcass(s, wolf)!;
        Assert.That(ci.Tool, Is.Null);
        Assert.That(ci.ToolWhy, Is.EqualTo("这件工具已损坏，请更换或维修。"));
    }
}
