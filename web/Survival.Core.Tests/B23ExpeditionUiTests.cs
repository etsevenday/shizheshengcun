using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 开发计划 v0.9 批次 B23 M481：远征供给提示与远征物资分栏（R72；A10-EXUI §5、§6、§7，S07 UI-X03；开发假设 B23-7、B23-9、B23-10）。
/// 验收 EXUI07（水的状态真实、封存不计、处理不免费）、EXUI08（封存水药弹不可直接使用、外带物不能封存、取出原子校验）、UI-X03（封存取出失败原账不变）、
/// EXUI09（四种离开分开的回归）。
/// </summary>
public class B23ExpeditionUiTests : BattleTestBase
{
    private void Go(GameState s, string to, bool confirm = false)
    {
        Start(s, ActionRequest.Travel(to, confirm));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
    }

    /// <summary>01→02（打赢）→04（安全点）的进行中远征（同 B22SealedTests.At04）。</summary>
    private GameState At04(uint seed = 2301)
    {
        var s = B21EntryTests.AtBuffer(E, seed);
        UnlockCapacity(s, 2);
        Go(s, "d01_02", true);
        E.DebugWinFixedHere(s);
        E.DebugSetProgress(s, "d01_02", 100);
        Go(s, "d01_04");
        E.DebugSetProgress(s, "d01_04", 100);
        return s;
    }

    private void FillCards(GameState s)
    {
        foreach (var it in Cfg.Items.Where(i => i.Kind == "material" && i.WeightGrams <= 100 && i.IsStackable && i.Id != "cloth" && i.Id != "leather"))
        {
            if (E.RootCardCount(s) >= E.MaxRootCards) break;
            if (s.Items.Any(x => x.IsCarried && x.ItemId == it.Id)) continue;
            E.CreateItems(s, it.Id, 1, ItemInstance.Carried);
        }
    }

    /// <summary>EXUI07：进入预告的饮水块——库存与估算、脏水处理块、处理用品、热源；地面的水不算随身（Q266 删旧净水、脏水两行）。</summary>
    [Test]
    public void EXUI07_PreviewWaterLines_CarriedOnly()
    {
        var s = New();
        s.Items.RemoveAll(i => i.IsCarried && Cfg.Items.Single(c => c.Id == i.ItemId).Kind == "water");
        // B56：每份100毫升，×5 保持原 1000／500／1500 毫升
        E.CreateItems(s, "clean_water", 10, ItemInstance.Carried);
        E.CreateItems(s, "dirty_water", 5, ItemInstance.Carried);
        E.CreateItems(s, "clean_water", 15, s.Ground);
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var lines = E.ExpeditionPreview(s, "d01").WaterLines;
        Assert.That(lines.Any(l => l.StartsWith("全队随身净水1000毫升")), Is.True);
        Assert.That(lines.Any(l => l.StartsWith("处理后才可饮用：随身脏水500毫升")), Is.True);
        Assert.That(lines.Any(l => l.StartsWith("随身净水") || l.StartsWith("需处理的脏水")), Is.False, "Q266 删旧净水、脏水两行");
        Assert.That(lines.Single(l => l.StartsWith("处理用品：")), Does.Contain("净水片×1"));
        Assert.That(lines.Count(l => l.StartsWith("热源：")), Is.EqualTo(1));
    }

    /// <summary>
    /// EXUI08：本次地牢里领到的净水封存后——预告的随身净水不计、写“封存中的水不计入”，不能直接喝；远征物资面板三栏分开，
    /// 封存栏写“封存中·本次不可直接使用”；外带物（打火器）不能封存。
    /// </summary>
    [Test]
    public void EXUI08_SealedWaterNotUsable_ThreeColumns()
    {
        var s = At04();
        s.Items.RemoveAll(i => i.ItemId is "clean_water" or "dirty_water");
        // B61a2b 改（S10 B61a Q1053 撤水卡）：领到的净水由 2 份净水卡改为装 200 毫升净水的水瓶（CreateBottles，同 2 份×100 毫升），封存的是这只水瓶；
        // 封存栏行文由「净水×2」改为「水瓶×1」（远征物资面板沿原「{物品名}×{数量}」）；「封存中的水不计入」只在封存物里有装水容器时出现。
        var water = E.CreateBottles(s, "clean_water", 2, s.Ground, s.Expedition!.InstanceId).Single();
        Assert.That(E.SealReward(s, water.InstanceId).Ok, Is.True);
        var lines = E.ExpeditionWaterLines(s, s.Expedition.DungeonId);
        Assert.That(E.ExpeditionWaterBudget(s, s.Expedition.DungeonId).StockMl, Is.EqualTo(0));
        Assert.That(lines, Does.Contain("封存中的水不计入（本次不可直接使用）"));
        Assert.That(E.CanStart(s, ActionRequest.UseItem("clean_water")), Is.Not.Null, "封存的水不能直接喝");
        var v = E.ExpeditionStores(s)!;
        Assert.That(v.Sealed.Single().Text, Does.Contain("水瓶×1").And.Contain("封存中·本次不可直接使用"));
        Assert.That(v.Usable.Any(r => r.InstanceId == water.InstanceId), Is.False);
        var lighter = s.Items.FirstOrDefault(i => i.IsCarried && i.ItemId == "lighter");
        if (lighter != null)
        {
            Assert.That(v.Usable.Single(r => r.InstanceId == lighter.InstanceId).CanSeal, Is.False, "外带物不能封存");
            Assert.That(E.SealBlocked(s, lighter.InstanceId), Is.Not.Null);
        }
    }

    /// <summary>
    /// B61a2b 变异补测（12-07 次要按 A：水只装在容器里，封存物里有装着水的容器才写「封存中的水不计入（本次不可直接使用）」）：
    /// 只封存布料、再封存一只空水瓶都不写；再封存一只装 200 毫升净水的水瓶后写（封存物里另有布料与空瓶也照写）。
    /// </summary>
    [Test]
    public void B61a2b_SealedLine_OnlyWhenSealedContainerHasWater()
    {
        var s = At04();
        s.Items.RemoveAll(i => i.ItemId is "clean_water" or "dirty_water");
        const string line = "封存中的水不计入（本次不可直接使用）";
        var cloth = E.CreateItems(s, "cloth", 1, s.Ground, rewardOrigin: s.Expedition!.InstanceId).Single();
        Assert.That(E.SealReward(s, cloth.InstanceId).Ok, Is.True);
        Assert.That(E.ExpeditionWaterLines(s, s.Expedition.DungeonId), Does.Not.Contain(line), "只有布料");
        var empty = E.CreateItems(s, "water_bottle", 1, s.Ground, rewardOrigin: s.Expedition.InstanceId).Single();
        Assert.That(E.SealReward(s, empty.InstanceId).Ok, Is.True);
        Assert.That(E.ExpeditionWaterLines(s, s.Expedition.DungeonId), Does.Not.Contain(line), "空水瓶");
        var water = E.CreateBottles(s, "clean_water", 2, s.Ground, s.Expedition.InstanceId).Single();
        Assert.That(E.SealReward(s, water.InstanceId).Ok, Is.True);
        Assert.That(E.ExpeditionWaterLines(s, s.Expedition.DungeonId), Does.Contain(line));
    }

    /// <summary>远征物资面板：战利品行标“战利品”可封存；别的房间地面的东西列在“仍在旧实例”；不在远征里为 null。</summary>
    [Test]
    public void Stores_GroundRewardsAndElsewhere()
    {
        var s = At04();
        var cloth = E.CreateItems(s, "cloth", 2, s.Ground, rewardOrigin: s.Expedition!.InstanceId).First();
        E.CreateItems(s, "wood", 1, "d01_02");
        var v = E.ExpeditionStores(s)!;
        var row = v.Ground.Single(r => r.InstanceId == cloth.InstanceId);
        Assert.That((row.Reward, row.CanSeal, row.Text.Contains("战利品")), Is.EqualTo((true, true, true)));
        Assert.That(v.Elsewhere, Has.Some.Contains("木材×1").And.Contains("地面"));
        Assert.That(v.Usable.Concat(v.Ground).Concat(v.Sealed).Any(r => r.Text.Contains("#")), Is.False, "试玩修复：不显示内部实例号");
        Assert.That(v.Elsewhere.Any(x => x.Contains("藏书密室")), Is.False, "当前节点地面不算“别处”");
        var t = New();
        Assert.That(E.ExpeditionStores(t), Is.Null);
    }

    /// <summary>UI-X03：封存物取到随身失败（五卡已满）——拒绝且原账完全不变（封存账、随身、地面都不动）。</summary>
    [Test]
    public void UI_X03_UnsealFail_LedgerUnchanged()
    {
        var s = At04();
        var cloth = E.CreateItems(s, "cloth", 2, s.Ground, rewardOrigin: s.Expedition!.InstanceId).First();
        Assert.That(E.SealReward(s, cloth.InstanceId).Ok, Is.True);
        FillCards(s);
        var json = SaveSerializer.Serialize(s);
        var r = E.UnsealReward(s, cloth.InstanceId, false);
        Assert.That(r.Ok, Is.False);
        Assert.That(r.Reason, Does.Contain("卡位已满"));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(json), "失败原账不变");
    }

    /// <summary>EXUI09 回归：战斗撤退不结束远征、终止远征扣包撤出、通关后离开免罚——三种离开写在各自入口，不混成一个“离开”。</summary>
    [Test]
    public void EXUI09_FourExits_Distinct()
    {
        var s = At04();
        var ab = E.AbortPreview(s);
        Assert.That(ab.Reason, Is.Null);
        Assert.That(ab.ParentName, Is.EqualTo("教堂墓园"));
        E.DebugInstanceFact(s, "d01", GameEngine.RecordClaimedFact);
        Assert.That(E.AbortPreview(s).Reason, Does.Contain("已通关"));
        var rc = E.ResetConditions(s, "d01");
        Assert.That(rc.Any(c => !c.Met), Is.True, "重置要另在父地点确认，条件逐条");
    }
}
