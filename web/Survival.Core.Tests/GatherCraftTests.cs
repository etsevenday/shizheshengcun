using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>物资搜集案 07 验收用例 G01–G08。</summary>
public class GatherCraftTests : TestBase
{
    /// <summary>与敌踪无关的旧系统用例：冻结到期敌踪主动开战（见 TestBase.NoEnemyApproach）。</summary>
    protected override bool NoEnemyApproach => true;

    private GameState AtWoods(uint seed = 7)
    {
        var s = New(seed);
        E.DebugTeleport(s, "woods");
        E.DebugSetProgress(s, "woods", 75);
        return s;
    }

    [Test]
    public void G01_HatchetWithOneWoodLeft()
    {
        var s = AtWoods();
        E.DebugGive(s, "hatchet", 1);
        var d0 = First(s, "hatchet").Durability!.Value;
        s.Resources["wood"].Available = 1;
        var p = E.Preview(s, ActionRequest.Gather("wood"));
        Assert.That(p.Outputs.Single().Count, Is.EqualTo(1), "预览与实际都显示1");
        Start(s, ActionRequest.Gather("wood"));
        s.Main!.HazardHit = false;
        Run(s);
        Assert.That(s.GameMinute, Is.EqualTo(480 + 30), "耗时不变");
        Assert.That(Count(s, "wood", "woods"), Is.EqualTo(1));
        Assert.That(s.Resources["wood"].Available, Is.EqualTo(0));
        Assert.That(First(s, "hatchet").Durability, Is.EqualTo(d0 - 1).Within(1e-9), "成功采集磨损1");
    }

    [Test]
    public void G01b_HatchetDoublesWood_KnifeHalvesFiberTime()
    {
        var s = AtWoods();
        E.DebugGive(s, "hatchet", 1);
        E.DebugGive(s, "stone_knife", 1);
        var k0 = First(s, "stone_knife").Durability!.Value;
        Start(s, ActionRequest.Gather("wood"));
        s.Main!.HazardHit = false;
        Run(s);
        Assert.That(Count(s, "wood", "woods"), Is.EqualTo(2));
        Assert.That(s.Resources["wood"].Available, Is.EqualTo(8), "工具加产也须多扣库存");
        var t0 = s.GameMinute;
        Start(s, ActionRequest.Gather("woods_fiber"));
        Run(s);
        Assert.That(s.GameMinute - t0, Is.EqualTo(10));
        Assert.That(First(s, "stone_knife").Durability, Is.EqualTo(k0 - 1).Within(1e-9));
    }

    [Test]
    public void G02_CacheSearchedOnce_NoResetAcrossDays()
    {
        var s = New();
        E.DebugTeleport(s, "village");
        E.DebugSetProgress(s, "village", 25);
        Start(s, ActionRequest.Gather("supply_box"));
        Run(s);
        Assert.That(Count(s, "canned_food", "village"), Is.EqualTo(2));
        // B61a1 改期望（S10 B61a「物资箱…原本发水卡的，改发同水种、同总毫升数的实物水瓶」）：原净水卡 5 份（500 毫升）→ 一瓶 500 毫升瓶装净水；原 Count(clean_water)=5
        Assert.That(Count(s, "clean_water", "village"), Is.EqualTo(0));
        Assert.That(s.Items.Where(i => i.ItemId == "water_bottle" && i.Owner == "village").Select(i => (i.LiquidId, i.LiquidMl)), Is.EqualTo(new[] { ("clean_water", 500) }));
        var r = E.Start(s, ActionRequest.Gather("supply_box"));
        Assert.That(r.Ok, Is.False);
        Assert.That(r.Reason, Is.EqualTo("该容器已搜空，不再补充"));
        s.GameMinute = At(3, 23, 55);
        Start(s, ActionRequest.Wait(30));
        Run(s);
        Assert.That(s.Resources["supply_box"].Available, Is.EqualTo(0));
    }

    [Test]
    public void G03_PickupBeyond30kgRejected()
    {
        var s = New();
        E.DebugGive(s, "stone", 56);  // 28kg
        E.DebugGive(s, "fiber", 7);   // 0.7kg
        E.DebugGive(s, "wood", 2, "camp");
        // 随身：锅1kg + 打火器0.1kg + 28 + 0.7 = 29.8kg
        Assert.That(E.CarriedGrams(s), Is.EqualTo(29800));
        var wood = First(s, "wood", "camp");
        var r = E.DoInstant(s, InstantRequest.Pickup(wood.InstanceId, 1));
        Assert.That(r.Ok, Is.False);
        Assert.That(r.MaxCount, Is.EqualTo(0));
        Assert.That(E.CarriedGrams(s), Is.EqualTo(29800));
        Assert.That(s.GameMinute, Is.EqualTo(480));

        E.DoInstant(s, InstantRequest.Drop(First(s, "fiber", "carried").InstanceId, 2));
        Assert.That(E.CarriedGrams(s), Is.EqualTo(29600));
        Assert.That(E.DoInstant(s, InstantRequest.Pickup(First(s, "fiber", "camp").InstanceId, 2)).Ok, Is.True, "恰好不超过30公斤可拾取");
    }

    [Test]
    public void G04_FactorsAffectTimeNotYield()
    {
        var s = New();
        E.DebugTeleport(s, "field");
        s.GameMinute = At(1, 21, 0);
        SetStats(s, 20, 80, 80, 3.9, 90, 60);
        Start(s, ActionRequest.Gather("roots"));
        Run(s);
        Assert.That(s.GameMinute - At(1, 21, 0), Is.EqualTo(60), "30÷(5÷1.875)=11.25→12段");
        Assert.That(Count(s, "raw_root", "field"), Is.EqualTo(2));
    }

    [Test]
    public void G05_ReservedAcrossMidnightThenCancel()
    {
        var s = New();
        E.DebugTeleport(s, "field");
        s.Resources["roots"].Available = 3;
        s.GameMinute = At(1, 23, 50);
        Start(s, ActionRequest.Gather("roots"));
        Assert.That(s.Resources["roots"].Available, Is.EqualTo(1));
        Assert.That(s.Resources["roots"].Reserved, Is.EqualTo(2));
        Steps(s, 3);
        Assert.That(s.Resources["roots"].Available, Is.EqualTo(4), "min(6−2, 1+3)");
        E.Cancel(s);
        Assert.That(s.Resources["roots"].Available, Is.EqualTo(6));
        Assert.That(s.Resources["roots"].Reserved, Is.EqualTo(0));
        Assert.That(Count(s, "raw_root"), Is.EqualTo(0));
        Start(s, ActionRequest.Wait(60));
        Run(s);
        Assert.That(s.Resources["roots"].Available, Is.EqualTo(6), "无重复补充");
    }

    [Test]
    public void G05b_ReservedAcrossMidnightThenComplete()
    {
        var s = New();
        E.DebugTeleport(s, "field");
        s.Resources["roots"].Available = 3;
        s.GameMinute = At(1, 23, 50);
        Start(s, ActionRequest.Gather("roots"));
        Run(s);
        Assert.That(s.Resources["roots"].Available, Is.EqualTo(4), "完成不再次扣减");
        Assert.That(Count(s, "raw_root", "field"), Is.EqualTo(2));
    }

    [Test]
    public void G06a_RoastPausesWhenFireOut_RefuelIgnite_ResumesItself()
    {
        // v0.4：烤制是火堆自动进程；熄火保留受热分钟，复燃后自动续行，不占也不暂停角色行动
        var s = New();
        var f = s.Locations["camp"].Facility;
        E.DebugGive(s, "raw_root", 1, "camp");
        Assert.That(E.DoInstant(s, InstantRequest.PutInFire(First(s, "raw_root", "camp").InstanceId)).Ok, Is.True);
        var root = s.Items.Single(i => i.Owner == "facility:camp:fire");
        f.FireLit = true;
        f.FuelMinutes = 10;
        Start(s, ActionRequest.Wait(30));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed), "火堆熄灭不打断等待");
        Assert.That(f.FireLit, Is.False);
        Assert.That(E.ProcessOf(s, root)!.HeatDoneMinutes, Is.EqualTo(10), "熄火保留受热");
        Assert.That(E.ContentStatus(s, root), Does.StartWith("火堆未燃烧"));

        Assert.That(E.DoInstant(s, InstantRequest.AddFuel()).Ok, Is.True);
        Assert.That(f.FuelMinutes, Is.EqualTo(60));
        Start(s, ActionRequest.Ignite(First(s, "lighter").InstanceId));
        Run(s);
        Assert.That(f.FuelMinutes, Is.EqualTo(55));
        Assert.That(E.ProcessOf(s, root)!.HeatDoneMinutes, Is.EqualTo(10), "点火这5分钟不算受热");
        Start(s, ActionRequest.Wait(30));
        Run(s);
        Assert.That(root.ItemId, Is.EqualTo("cooked_root"), "复燃后自动续行到完成");
        Assert.That(root.Owner, Is.EqualTo("facility:camp:fire"), "成品留在原加工位");
        Assert.That(Count(s, "raw_root"), Is.EqualTo(0));
    }

    [Test]
    public void G06b_IngredientExpiresAtCompletion_ProtectedCooks()
    {
        var s = New();
        var f = s.Locations["camp"].Facility;
        f.FireLit = true;
        f.FuelMinutes = 120;
        E.DebugGive(s, "raw_root", 1, "camp");
        First(s, "raw_root").ExpiresAt = 480 + 30; // 恰好在完成时刻到期
        Assert.That(E.DoInstant(s, InstantRequest.PutInFire(First(s, "raw_root").InstanceId)).Ok, Is.True);
        Start(s, ActionRequest.Wait(30));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        // Q16（S11 §10）：开工时新鲜、实际受热后受保护，完成时恰好到期也熟成（取代旧“到期优先于完成”）
        Assert.That(Count(s, "cooked_root"), Is.EqualTo(1), "受保护食材熟成");
        var cooked = First(s, "cooked_root");
        Assert.That(cooked.Owner, Is.EqualTo("facility:camp:fire"), "成品留在原位");
        Assert.That(E.IsSpoiled(s, cooked), Is.False);
    }

    [Test]
    public void G07_DoubleSubmitAndReload_SingleGrant()
    {
        var s = AtWoods(seed: 99);
        E.DebugGive(s, "hatchet", 1);
        var d0 = First(s, "hatchet").Durability!.Value;
        Start(s, ActionRequest.Gather("wood"));
        Assert.That(E.Start(s, ActionRequest.Gather("wood")).Ok, Is.False, "重复点击被拒绝");
        Steps(s, 2);
        var hazard = s.Main!.HazardHit;
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s));
        t.SuppressEnemyApproach = true;   // 读档不带不存档的测试开关（见 TestBase.NoEnemyApproach）
        Assert.That(t.Main!.HazardHit, Is.EqualTo(hazard), "读档不重掷");
        Run(s);
        Run(t);
        Assert.That(SaveSerializer.Serialize(t), Is.EqualTo(SaveSerializer.Serialize(s)));
        Assert.That(First(t, "hatchet").Durability, Is.EqualTo(d0 - 1).Within(1e-9), "只磨损一次");
        Assert.That(Count(t, "wood", "woods"), Is.EqualTo(2));
    }

    [Test]
    public void G08_BuildTwiceRejected()
    {
        var s = New();
        E.DebugGive(s, "wood", 4);
        E.DebugGive(s, "fiber", 4);
        Start(s, ActionRequest.Craft("shelter"));
        Run(s);
        Assert.That(s.Locations["camp"].Facility.ShelterBuilt, Is.True);
        var minute = s.GameMinute;
        var wood = Count(s, "wood");
        var r = StartAny(s, ActionRequest.Craft("shelter"));
        Assert.That(r.Ok, Is.False);
        Assert.That(r.Reason, Is.EqualTo("已建造"));
        Assert.That(s.GameMinute, Is.EqualTo(minute));
        Assert.That(Count(s, "wood"), Is.EqualTo(wood));
    }

    [Test]
    public void Craft_CancelReturnsMaterialsToGround()
    {
        var s = New();
        Start(s, ActionRequest.Craft("knife"));
        Steps(s, 2);
        E.Cancel(s);
        Assert.That(Count(s, "stone", "camp"), Is.EqualTo(2));
        Assert.That(Count(s, "fiber", "camp"), Is.EqualTo(2));
        Assert.That(s.Items.Count(i => i.ItemId == "stone"), Is.EqualTo(1), "返还后重新合堆");
        Assert.That(s.Items.All(i => i.ReservedBy == null));
    }

    [Test]
    public void Fire_IgniteConsumesWood_AddFuelCapRejects()
    {
        var s = New();
        Start(s, ActionRequest.Ignite(First(s, "lighter").InstanceId));
        Run(s);
        var f = s.Locations["camp"].Facility;
        Assert.That(f.FireLit, Is.True);
        Assert.That(f.FuelMinutes, Is.EqualTo(55));
        Assert.That(Count(s, "wood"), Is.EqualTo(1));
        E.DebugGive(s, "wood", 5, "camp");
        for (var i = 0; i < 3; i++) Assert.That(E.DoInstant(s, InstantRequest.AddFuel()).Ok, Is.True);
        Assert.That(f.FuelMinutes, Is.EqualTo(235));
        var woodBefore = Count(s, "wood");
        var r = E.DoInstant(s, InstantRequest.AddFuel());
        Assert.That(r.Ok, Is.False, "235+60>240 拒绝");
        Assert.That(Count(s, "wood"), Is.EqualTo(woodBefore), "拒绝时不扣木材");
        Assert.That(E.DoInstant(s, InstantRequest.Extinguish()).Ok, Is.True);
        Assert.That(f.FuelMinutes, Is.EqualTo(235), "熄火保留燃料");
    }

    [Test]
    public void Preview_BuildAtNight_ListsFireOutAsFactorChange()
    {
        // 夜间 03:40，火堆还剩 55 分钟：建棚开始按 ×1 算，火堆燃尽后转为夜间无照明 ×1.5。
        // UI 案 06 要求列出导致耗时增加的原因，地图案 07 要求预计时间随之更新。
        var s = New();
        s.GameMinute = At(2, 3, 40);
        E.DebugGive(s, "wood", 4, "camp");
        E.DebugGive(s, "fiber", 4, "camp");
        var f = s.Locations["camp"].Facility;
        f.FireLit = true;
        f.FuelMinutes = 55;

        // B57b 改起点（S09 文首 2026-11-17 Q935 B：建造从工地开工）：先放工地、投料，预估请求带工地；期望不变
        var site = E.PlaceSite(s, "shelter").ActionId!.Value;
        InvestAll(s, site);
        var p = E.Preview(s, ActionRequest.BuildSite("shelter", site));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.FactorAtStart, Is.EqualTo(1).Within(1e-9), "有照明时开工倍率为 1");
        Assert.That(p.EstimatedMinutes, Is.GreaterThan(120), "火堆燃尽后剩余工作按 ×1.5 计时");
        var w = p.Warnings.FirstOrDefault(x => x.Contains("火堆燃尽"));
        Assert.That(w, Is.Not.Null, string.Join(" | ", p.Warnings));
        Assert.That(w, Does.Contain("04:35").And.Contain("×1.5").And.Contain("夜间无照明"));

        // 火堆足够烧完全程时不应出现倍率变化提示
        f.FuelMinutes = 240;
        var p2 = E.Preview(s, ActionRequest.Craft("shelter"));
        Assert.That(p2.EstimatedMinutes, Is.EqualTo(120));
        Assert.That(p2.Warnings.Any(x => x.Contains("倍率变为")), Is.False, string.Join(" | ", p2.Warnings));
    }
}
