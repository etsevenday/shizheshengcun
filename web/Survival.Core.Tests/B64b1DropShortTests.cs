using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B64b1 拖动卡面短动作与空槽用途门槛（内核部分）。
/// 期望字面量出处：S07 D11（2026-11-24 补充）「投入加工」「添燃料」「投入材料」「取水」「移动」「调整位置」「合堆」「选择操作」；
/// S14 D11-02（生肉→合法加工位「投入加工」、满位两处无新提示）、D11-03（木材「添燃料」）；02 Q1068 暂用 A 句（点火、装水、放入食材、移入锅、取出、
/// 查看采集、查看可制作的配方、指定材料、比较装备）及后来补充的「放上火堆」「倒水」「领取」；Q1070 A（多候选「选择操作」）；S11 D5 空槽门槛。
/// </summary>
public class B64b1DropShortTests : TestBase
{
    private const string Camp = "camp";

    private static DropSource Card(string owner, string item, int? inst = null) =>
        DropSource.Parse(inst is int n ? $"card:{owner}|{item}|{n}" : $"card:{owner}|{item}")!;

    private DropIntent Drop(GameState s, DropSource src, string target) => E.ResolveDrop(s, src, DropTarget.Parse(target)!);

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    // ───────────── D11 动作词（逐个落点） ─────────────

    /// <summary>
    /// S14 D11-02：生肉拖到火堆空加工位（明确位 fslot 与整张火堆卡）拖动卡面「投入加工」；原落点整句 Label 不变（02 Q1069 A 移到右栏）。
    /// 配对（D11-02 后半、S07 D11「满槽……既无高亮也无动作字样」）：两个加工位都占满后同一拖动静默拒绝、短动作为空。
    /// </summary>
    [Test]
    public void D11_02_RawMeatToFireSlot_PutInFire_ThenFullIsSilentAndEmpty()
    {
        var s = New();
        E.CreateItems(s, "raw_meat", 3, Camp);
        var slot =Drop(s, Card(Camp, "raw_meat"), $"fslot:0:{Camp}");
        Assert.That(slot.Ok, Is.True, slot.Reason);
        Assert.That(slot.Short, Is.EqualTo("投入加工"));
        Assert.That(slot.Label, Does.StartWith("放1份生肉进火堆加工位直接"), "原整句不变（Q1069 A：移到右栏）");
        Assert.That(Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}").Short, Is.EqualTo("投入加工"), "整张火堆卡同");

        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 0)));
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 1)));
        var full = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((full.Ok, full.Silent, full.Short), Is.EqualTo((false, true, "")), "满位：静默、无动作字样");
    }

    /// <summary>S14 D11-03：木材拖到火堆卡「添燃料」（原接收判定不变：仍是加燃料动词）。</summary>
    [Test]
    public void D11_03_WoodToFire_AddFuel()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "wood");
        E.CreateItems(s, "wood", 2, Camp);
        var d = Drop(s, Card(Camp, "wood"), $"fire:{Camp}");
        Assert.That(d.Ok, Is.True, d.Reason);
        Assert.That((d.Verb, d.Short), Is.EqualTo((DropVerb.AddFuel, "添燃料")));
    }

    /// <summary>
    /// S07 D11「普通移动、整理、合堆分别用「移动」「调整位置」「合堆」」：地面石块拖到随身区「移动」，拖到同区插入线「调整位置」，
    /// 拖到随身已有的石块卡「合堆」；配对：拖到随身区（不是落在同类卡上）仍是「移动」。
    /// </summary>
    [Test]
    public void D11_MoveReorderMerge()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "stone");
        E.CreateItems(s, "stone", 3, Camp);
        Assert.That(Drop(s, Card(Camp, "stone"), "zone:carried").Short, Is.EqualTo("移动"));
        Assert.That(Drop(s, Card(Camp, "stone"), $"zone:{Camp}").Short, Is.EqualTo("调整位置"));
        E.CreateItems(s, "stone", 1, ItemInstance.Carried);
        var merge = Drop(s, Card(Camp, "stone"), "card:carried|stone");
        Assert.That(merge.Ok, Is.True, merge.Reason);
        Assert.That((merge.Verb, merge.Short), Is.EqualTo((DropVerb.Transfer, "合堆")));
        Assert.That(Drop(s, Card(Camp, "stone"), "zone:carried").Short, Is.EqualTo("移动"), "配对：落在区上仍是移动");
    }

    /// <summary>
    /// Q1068 A 与后来补充：锅拖到火堆空加工位「放上火堆」；生块根拖到锅食材区「放入食材」；火堆加工位里的生肉拖到随身「取出」。
    /// 配对：同一火堆空加工位，可直烤食材是「投入加工」，不是「放上火堆」。
    /// </summary>
    [Test]
    public void Q1068_PotOnFire_PutFood_TakeOut()
    {
        var s = New();
        var pot = s.Items.First(i => i.ItemId == "pot");
        Assert.That(Drop(s, Card(pot.Owner, "pot", pot.InstanceId), $"fslot:0:{Camp}").Short, Is.EqualTo("放上火堆"));
        E.CreateItems(s, "raw_meat", 1, Camp);
        Assert.That(Drop(s, Card(Camp, "raw_meat"), $"fslot:0:{Camp}").Short, Is.EqualTo("投入加工"), "配对：食材进加工位");

        E.DebugGive(s, "raw_root", 1, Camp);
        var food = Drop(s, Card(Camp, "raw_root"), $"potfood:{pot.InstanceId}");
        Assert.That(food.Ok, Is.True, food.Reason);
        Assert.That(food.Short, Is.EqualTo("放入食材"));

        var meat = s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp);
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(meat.InstanceId, 1)));
        var inFire = s.Items.First(i => i.ItemId == "raw_meat" && i.InFacility);
        var take = Drop(s, Card(inFire.Owner, "raw_meat", inFire.InstanceId), "zone:carried");
        Assert.That(take.Ok, Is.True, take.Reason);
        Assert.That((take.Verb, take.Short), Is.EqualTo((DropVerb.TakeOut, "取出")));
    }

    /// <summary>
    /// Q1070 A：材料拖到材料卡，候选两条及以上时拖动卡面「选择操作」，只有一条时「查看可制作的配方」（Q1068 A「只有一个候选时同此」）；
    /// 两种情况松手都还是原候选预览（PreviewRecipe），不另开一层。
    /// </summary>
    [Test]
    public void Q1070_MaterialOnMaterial_ChooseVsSingle()
    {
        var s = New();
        var mats = Cfg.Items.Select(i => i.Id).Where(E.IsRecipeMaterial).ToList();
        (string a, string b)? many = null, one = null;
        foreach (var a in mats)
            foreach (var b in mats)
            {
                if (a == b) continue;
                var n = E.DropRecipeCandidates(s, new[] { a, b }, false).Count;
                if (n >= 2 && many == null) many = (a, b);
                if (n == 1 && one == null) one = (a, b);
            }
        Assert.That(many, Is.Not.Null, "起点：配置里有两条以上候选的材料对");
        Assert.That(one, Is.Not.Null, "起点：配置里有唯一候选的材料对");

        foreach (var (pair, expect) in new[] { (many!.Value, "选择操作"), (one!.Value, "查看可制作的配方") })
        {
            s.Items.RemoveAll(i => i.ItemId == pair.a || i.ItemId == pair.b);
            E.CreateItems(s, pair.a, 1, ItemInstance.Carried);
            var target = E.CreateItems(s, pair.b, 1, Camp)[0];
            var d = Drop(s, Card(ItemInstance.Carried, pair.a), $"card:{E.CardKey(target)}");
            Assert.That(d.Ok, Is.True, $"{pair}：{d.Reason}");
            Assert.That((d.Verb, d.Short), Is.EqualTo((DropVerb.PreviewRecipe, expect)), pair.ToString());
        }
    }

    /// <summary>
    /// 动词到短动作的对照（S07 D11 逐字、Q1068 A 表及补充）：难以在真实局面一一造出的落点（指定工具采集、装水、移入锅、倒水等）也按动词给出同一短名；
    /// 晾制位与取水／领取沿原落点句（B59a 暂用「投入{物名}×{n}」、S05 D6「取水」／Q1054 A「领取」）；构造时已给的短动作不被覆盖；不合法一律空串。
    /// </summary>
    [Test]
    public void DropShortOf_VerbTable()
    {
        var table = new (DropVerb verb, string expect)[]
        {
            (DropVerb.Reorder, "调整位置"), (DropVerb.Transfer, "移动"), (DropVerb.AddFuel, "添燃料"), (DropVerb.AddStationFuel, "添燃料"),
            (DropVerb.Ignite, "点火"), (DropVerb.FillPot, "装水"), (DropVerb.PutInFire, "投入加工"), (DropVerb.PutFood, "放入食材"),
            (DropVerb.MoveToPot, "移入锅"), (DropVerb.TakeOut, "取出"), (DropVerb.PreviewGatherTool, "查看采集"),
            (DropVerb.PreviewRecipe, "查看可制作的配方"), (DropVerb.InvestSite, "投入材料"), (DropVerb.Pour, "倒水"),
        };
        Assert.That(table, Has.Length.EqualTo(14));
        foreach (var (verb, expect) in table)
            Assert.That(GameEngine.DropShortOf(new DropIntent { Ok = true, Verb = verb, Label = "原整句" }), Is.EqualTo(expect), verb.ToString());

        Assert.That(GameEngine.DropShortOf(new DropIntent { Ok = true, Verb = DropVerb.LoadDrying, Label = "投入野果×2" }), Is.EqualTo("投入野果×2"));
        Assert.That(GameEngine.DropShortOf(new DropIntent { Ok = true, Verb = DropVerb.DrawWater, Label = "领取" }), Is.EqualTo("领取"));
        Assert.That(GameEngine.DropShortOf(new DropIntent { Ok = true, Verb = DropVerb.Transfer, Short = "合堆" }), Is.EqualTo("合堆"), "构造时给的保留");
        Assert.That(GameEngine.DropShortOf(new DropIntent { Ok = false, Verb = DropVerb.Transfer, Short = "合堆" }), Is.EqualTo(""), "不合法为空");
        Assert.That(GameEngine.DropShortOf(new DropIntent { Ok = true, Verb = DropVerb.None }), Is.EqualTo(""));
    }

    /// <summary>
    /// 行动进行中拖到随身（有原因的拒绝，Busy）：短动作为空、原因照旧——动作字样只给合法落点（S07 D11）。配对：空闲时同一拖动是「移动」。
    /// </summary>
    [Test]
    public void D11_RejectedHasNoShort_PairIdleHasMove()
    {
        var s = New();
        E.CreateItems(s, "stone", 1, Camp);
        Assert.That(Drop(s, Card(Camp, "stone"), "zone:carried").Short, Is.EqualTo("移动"), "配对：空闲时合法");
        Start(s, ActionRequest.Wait(30));
        var d = Drop(s, Card(Camp, "stone"), "zone:carried");
        Assert.That((d.Ok, d.Reason, d.Short), Is.EqualTo((false, "行动进行中，只能整理卡片顺序", "")));
    }

    // ───────────── M1362 变异测试补测 ─────────────

    /// <summary>
    /// S07 D11「有多种候选动作时，拖动卡写「选择操作」」、Q1070 A：正好两条候选也算「多种」——写「选择操作」，不是「查看可制作的配方」（Q1068 A 只给唯一候选）。
    /// </summary>
    [Test]
    public void Q1070_ExactlyTwoCandidates_Choose()
    {
        var s = New();
        var mats = Cfg.Items.Select(i => i.Id).Where(E.IsRecipeMaterial).ToList();
        (string a, string b)? two = null;
        foreach (var a in mats)
        {
            foreach (var b in mats)
                if (a != b && E.DropRecipeCandidates(s, new[] { a, b }, false).Count == 2) { two = (a, b); break; }
            if (two != null) break;
        }
        Assert.That(two, Is.Not.Null, "起点：配置里有正好两条候选的材料对");
        var (x, y) = two!.Value;
        s.Items.RemoveAll(i => i.ItemId == x || i.ItemId == y);
        E.CreateItems(s, x, 1, ItemInstance.Carried);
        var target = E.CreateItems(s, y, 1, Camp)[0];
        var d = Drop(s, Card(ItemInstance.Carried, x), $"card:{E.CardKey(target)}");
        Assert.That(d.Ok, Is.True, d.Reason);
        Assert.That(d.Candidates, Has.Count.EqualTo(2));
        Assert.That(d.Short, Is.EqualTo("选择操作"));
    }

    /// <summary>
    /// Q1068 A「设施物品卡拖到随身／地面＝「取出」」：火堆加工位里的生肉拖到随身已有的生肉卡上——走的是取出（不是普通移动），短动作「取出」，不写「合堆」
    /// （S07 D11「合堆」只给普通移动的同类合堆）。配对：地面生肉拖到同一张随身生肉卡是「合堆」。
    /// </summary>
    [Test]
    public void Q1068_FacilityItemOntoSameCard_TakeOutNotMerge()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "raw_meat");
        E.CreateItems(s, "raw_meat", 2, Camp);
        E.CreateItems(s, "raw_meat", 1, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 0)));
        var inFire = s.Items.First(i => i.ItemId == "raw_meat" && i.InFacility);
        var take = Drop(s, Card(inFire.Owner, "raw_meat", inFire.InstanceId), "card:carried|raw_meat");
        Assert.That(take.Ok, Is.True, take.Reason);
        Assert.That((take.Verb, take.Short), Is.EqualTo((DropVerb.TakeOut, "取出")));
        var merge = Drop(s, Card(Camp, "raw_meat"), "card:carried|raw_meat");
        Assert.That((merge.Verb, merge.Short), Is.EqualTo((DropVerb.Transfer, "合堆")), "配对");
    }

    /// <summary>
    /// 02 Q1069 A「原整句在右栏原样显示」：锅拖到火堆空加工位的原落点整句保留（空锅无附句）「把金属锅放进火堆加工位」（金属锅名见 S10 B56 表），拖动卡面另写「放上火堆」。
    /// </summary>
    [Test]
    public void Q1069_PotOnFire_KeepsOriginalSentence()
    {
        var s = New();
        var pot = s.Items.First(i => i.ItemId == "pot");
        Assert.That(E.PotUnits(s, pot.InstanceId) == 0 && E.PotFood(s, pot.InstanceId).Count == 0, Is.True, "起点：空锅");
        var d = Drop(s, Card(pot.Owner, "pot", pot.InstanceId), $"fslot:0:{Camp}");
        Assert.That((d.Label, d.Short), Is.EqualTo(("把金属锅放进火堆加工位", "放上火堆")));
    }

    /// <summary>
    /// S11 D5「已占位、已满、未开放、异常或被上层遮罩的槽不出现可投指引」：不存在的槽（火堆第 -1、2 位；晾制架第 8 位，八位晾架 0—7，Q170）不给指引；空闲时判定，不靠行动中短路。
    /// </summary>
    [Test]
    public void D5_OutOfRangeSlots_NoHint_WhileIdle()
    {
        var s = New();
        E.DebugBuildAllWorkshops(s);
        Assert.That(E.FireSlotHintOpen(s, Camp, 1), Is.True, "配对：空闲时真实空位有");
        Assert.That(E.FireSlotHintOpen(s, Camp, 2), Is.False);
        Assert.That(E.FireSlotHintOpen(s, Camp, -1), Is.False);
        Assert.That(E.DryingSlotHintOpen(s, 7), Is.True, "配对：第 8 位（序号 7）有");
        Assert.That(E.DryingSlotHintOpen(s, 8), Is.False);
        Assert.That(E.DryingSlotHintOpen(s, -1), Is.False);
    }

    /// <summary>
    /// S14 D5-02「条件不合法……不显示可投指引」：战斗中火堆空加工位、锅空食材位都不给指引（战斗中没有进行中的行动，靠战斗这一条挡住）。配对：开战前都有。
    /// </summary>
    [Test]
    public void D5_InBattle_NoFireOrPotHint_PairBefore()
    {
        var s = New();
        var pot = s.Items.First(i => i.ItemId == "pot");
        Assert.That((E.FireSlotHintOpen(s, Camp, 0), E.PotFoodHintOpen(s, pot)), Is.EqualTo((true, true)), "配对：开战前有");
        var w = E.DebugSpawnEnemy(s, "shambler", Camp);
        Assert.That(E.DebugStartBattle(s, new[] { w.Id }, GameEngine.FearEncounter), Is.True, "起点：进入战斗");
        Assert.That((s.Battle != null, s.Main == null), Is.EqualTo((true, true)), "起点：战斗中、没有行动");
        Assert.That((E.FireSlotHintOpen(s, Camp, 0), E.PotFoodHintOpen(s, pot)), Is.EqualTo((false, false)));
    }

    /// <summary>
    /// S14 D5-02（对白算条件不合法，S14 Q1030 对白锁）：完整新局开场对白锁着时锅空食材位不给指引；配对：去掉开场剧情（对白解除）后同一口锅给指引。
    /// </summary>
    [Test]
    public void D5_DialogueLocked_NoPotHint_PairAfter()
    {
        var s = NewStory();
        Assert.That(E.DialogueLocked(s), Is.True, "起点：开场对白锁着");
        Assert.That(s.Main, Is.Null, "起点：没有行动");
        var pot = s.Items.First(i => i.ItemId == "pot");
        Assert.That(E.PotFoodHintOpen(s, pot), Is.False);
        E.DebugLegacyStory(s);
        Assert.That(E.DialogueLocked(s), Is.False, "起点：对白解除");
        Assert.That(E.PotFoodHintOpen(s, pot), Is.True, "配对");
    }

    // ───────────── S11 D5 空槽门槛（槽本身能否接收；遮罩在网页壳另判） ─────────────

    /// <summary>
    /// S11 D5「能作为相应合法投料目标……已占位……不出现可投指引」：空闲时火堆两个空加工位都可出指引；放进一份生肉后只有另一位；
    /// 行动进行中两位都不出（S14 D5-02「条件不合法……不显示可投指引」）。
    /// </summary>
    [Test]
    public void D5_FireSlotHintOpen_EmptyIdleOnly()
    {
        var s = New();
        Assert.That(new[] { E.FireSlotHintOpen(s, Camp, 0), E.FireSlotHintOpen(s, Camp, 1) }, Is.EqualTo(new[] { true, true }));
        var meat = E.CreateItems(s, "raw_meat", 1, Camp)[0];
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(meat.InstanceId, 0)));
        Assert.That(new[] { E.FireSlotHintOpen(s, Camp, 0), E.FireSlotHintOpen(s, Camp, 1) }, Is.EqualTo(new[] { false, true }), "已占位不出");
        Start(s, ActionRequest.Wait(30));
        Assert.That(new[] { E.FireSlotHintOpen(s, Camp, 0), E.FireSlotHintOpen(s, Camp, 1) }, Is.EqualTo(new[] { false, false }), "行动进行中不出");
        Assert.That(E.FireSlotHintOpen(s, Camp, 2), Is.False, "越界位没有");
    }

    /// <summary>S11 D5 锅食材位：空锅可出；两个食材位放满后不出；配对：取出一份后又出；行动进行中不出。</summary>
    [Test]
    public void D5_PotFoodHintOpen_FreeSlotIdleOnly()
    {
        var s = New();
        var pot = s.Items.First(i => i.ItemId == "pot");
        Assert.That(E.PotFoodHintOpen(s, pot), Is.True);
        E.DebugGive(s, "raw_root", 2, Camp);
        for (var j = 0; j < 2; j++)   // 金属锅食材槽 2 位（S10 B56 表）
            Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(s.Items.First(i => i.ItemId == "raw_root" && i.Owner == Camp).InstanceId, pot.InstanceId)));
        Assert.That(E.PotFoodHintOpen(s, pot), Is.False, "已满不出");
        Ok(E.DoInstant(s, InstantRequest.TakeOut(E.PotFood(s, pot.InstanceId).First().InstanceId, Camp)));
        Assert.That(E.PotFoodHintOpen(s, pot), Is.True, "配对：空出一位又出");
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.PotFoodHintOpen(s, pot), Is.False, "行动进行中不出");
    }

    /// <summary>S11 D5 晾制位：晾制架上真正空闲的位可出；在制位不出；行动进行中都不出。</summary>
    [Test]
    public void D5_DryingSlotHintOpen_IdleSlotOnly()
    {
        var s = New();
        E.DebugBuildAllWorkshops(s);
        s.Skills["cooking"].Level = 5;
        Assert.That(E.DryingSlotHintOpen(s, 0), Is.True);
        E.CreateItems(s, "berry", 2, ItemInstance.Carried);
        Ok(E.StartDrying(s, "dry_berries"));
        Assert.That(new[] { E.DryingSlotHintOpen(s, 0), E.DryingSlotHintOpen(s, 1) }, Is.EqualTo(new[] { false, true }), "在制位不出");
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.DryingSlotHintOpen(s, 1), Is.False, "行动进行中不出");
    }
}
