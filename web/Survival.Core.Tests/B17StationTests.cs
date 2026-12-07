using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 开发计划 v0.9 B17（R56）：陶窑与固定净水台（A07 X1.4、S11 X4）——只建在 camp 外部或已完工安全屋屋内、每区每类一座；
/// 被动批次投料 0 分钟、离开继续、读档不重复、取消退料时间不退；陶窑每批另耗木炭1。验收 ES05、SUP07。
/// </summary>
public class B17StationTests : TestBase
{
    /// <summary>与敌踪无关的旧系统用例：冻结到期敌踪主动开战（见 TestBase.NoEnemyApproach）。</summary>
    protected override bool NoEnemyApproach => true;

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static ActionRequest Craft(string id) => ActionRequest.Craft(id, null, null, 1);

    private static int Sum(GameState s, string itemId, string? owner = null) =>
        s.Items.Where(i => i.ItemId == itemId && (owner == null || i.Owner == owner)).Sum(i => i.Count);

    private GameState Potter()
    {
        var s = New();
        s.Skills["crafting"].Level = 3;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        return s;
    }

    private void BuildKiln(GameState s)
    {
        foreach (var (id, n) in new[] { ("stone", 8), ("clay", 6), ("iron_plate", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, Craft("build_kiln"));
        Run(s);
        Assert.That(E.WorkshopBuilt(s, s.Ground, "kiln"), Is.True);
    }

    [Test]
    public void ES05_Kiln_BuildCampOnly_BatchConsumesCharcoal_LeavesAndCompletesOnce()
    {
        var s = Potter();
        var rc = Cfg.Recipes.Single(r => r.Id == "build_kiln");
        Assert.That((rc.BaseMinutes, rc.MinSkills["crafting"], rc.Knowledge), Is.EqualTo((180, 3, "ceramic_methods")));
        // 普通野外外部区不能建
        var w = Potter();
        E.DebugTeleport(w, "w13_mill");
        Assert.That(BuildWhy(w, "build_kiln"), Is.EqualTo(GameEngine.WorkshopBuildOnly));

        BuildKiln(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or "ceramic_shell");
        E.CreateItems(s, "clay", 2, ItemInstance.Carried);
        Assert.That(E.StationBatchBlocked(s, Cfg.Recipes.Single(r => r.Id == "ex_ceramic_shell")), Does.Contain("木炭"), "每批另耗木炭1");
        E.DebugStationFuel(s, "kiln", "charcoal", 1);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        var t0 = s.GameMinute;
        Ok(E.StartStationBatch(s, "ex_ceramic_shell"));
        Assert.That(s.GameMinute, Is.EqualTo(t0), "投料 0 分钟");
        Assert.That(s.Main, Is.Null, "不占行动");
        // B51c2a1 改期望（S11 Q872 选 B：原料真实归属本设施该批；Q921：燃料库存未做前仍地面预留）：原为黏土与木炭都在营地地面且预留
        var kb = s.Locations["camp"].Facility.StationBatches.Single().BatchId;
        Assert.That((s.Items.Where(i => i.ItemId == "clay" && i.Owner == ItemInstance.StationOwner("camp", kb) && i.ReservedBy == null).Sum(i => i.Count), Sum(s, "clay")), Is.EqualTo((2, 2)), "黏土2全在陶窑该批内");
        // B35a2a 改期望（S14 Q799／Q921：燃料在陶窑本座库存按本批预留）：原为「木炭1仍在营地地面按本批预留」
        Assert.That((E.StationFuelTotal(s, "camp", "kiln", "charcoal"), E.StationFuelReserved(s, "camp", "kiln", "charcoal"), Sum(s, "charcoal")), Is.EqualTo((1, 1, 0)), "陶窑库存木炭1按本批预留，地面无木炭");
        // B32e（Q380）：取代「每次只能一批」——工位忙时可加入队尾，这里只因原料已全部预留而拒绝
        Assert.That(E.StartStationBatch(s, "ex_ceramic_shell").Reason, Does.Contain("缺少黏土"));

        // 离开营地：同一世界时钟继续；读档后只出一次
        var next = E.AdjacentUnlocked(s).First().Other("camp");
        Start(s, ActionRequest.Travel(next));
        Run(s);
        var json = SaveSerializer.Serialize(s);
        var t = SaveSerializer.Deserialize(json, Cfg);
        t.SuppressEnemyApproach = true;   // 读档不带不存档的测试开关（见 TestBase.NoEnemyApproach）
        AdvanceTo(t, t0 + 60);
        Assert.That(Sum(t, "ceramic_shell", "camp"), Is.EqualTo(2), "产物落在陶窑所在区地面");
        Assert.That(Sum(t, "clay") + Sum(t, "charcoal") + E.StationFuelTotal(t, "camp", "kiln", "charcoal"), Is.EqualTo(0), "黏土2与燃料木炭1（陶窑库存）一次核销");
        Assert.That(t.Locations["camp"].Facility.StationBatches, Is.Empty);
        AdvanceTo(t, t0 + 120);
        Assert.That(Sum(t, "ceramic_shell"), Is.EqualTo(2), "不重复出");
    }

    [Test]
    public void ES05_Cancel_ReleasesInputs_NoRemote()
    {
        var s = Potter();
        BuildKiln(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal");
        E.CreateItems(s, "clay", 2, ItemInstance.Carried);
        E.DebugStationFuel(s, "kiln", "charcoal", 1);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        Ok(E.StartStationBatch(s, "ex_ceramic_shell"));
        AdvanceTo(s, s.GameMinute + 30);
        var next = E.AdjacentUnlocked(s).First().Other("camp");
        Start(s, ActionRequest.Travel(next));
        Run(s);
        var bid = s.Locations["camp"].Facility.StationBatches.Single().BatchId;
        // B51c2a1 改调用（S11 Q870 B／Q778：撤「取消本批」，改每批「取出」）：原 CancelStationBatch；期望不变——不能远程、当地取出后原料回营地地面、木炭解锁留营地（Q921）
        Assert.That(E.TakeStationBatch(s, "camp", "kiln", bid, E.StationTakeStamp(s, "camp", "kiln", bid)).Ok, Is.False, "不能远程取出");
        E.DebugTeleport(s, "camp");
        Ok(E.TakeStationBatch(s, "camp", "kiln", bid, E.StationTakeStamp(s, "camp", "kiln", bid)));
        // B35a2a 改期望（S14 Q906 B／Q921：取出只解锁燃料、留在本座，不回地面）：原为木炭1解锁留营地地面 (2, 1, 0)
        Assert.That((Sum(s, "clay", "camp"), Sum(s, "charcoal", "camp"), Sum(s, "ceramic_shell")), Is.EqualTo((2, 0, 0)));
        Assert.That((E.StationFuelTotal(s, "camp", "kiln", "charcoal"), E.StationFuelReserved(s, "camp", "kiln", "charcoal")), Is.EqualTo((1, 0)), "木炭1留在陶窑库存、已解锁");
        Assert.That(s.Items.Any(i => i.ReservedBy != null), Is.False);
    }

    [Test]
    public void ES05_WaterStation_InsideSafehouse_FourDirtyToFourClean()
    {
        var s = Potter();
        E.DebugSetProgress(s, "camp", 100);
        s.Progress.Flags.Add("hub_registered");
        foreach (var (id, n) in new[] { ("wood", 8), ("fiber", 6), ("cloth", 2), ("stone", 4) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, Craft("safehouse_base"));
        Run(s);
        Ok(E.EnterSafehouse(s));
        foreach (var (id, n) in new[] { ("ceramic_shell", 4), ("plank", 2), ("cloth", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, Craft("build_water_station"));
        Run(s);
        Assert.That(s.Locations["camp"].Safehouse!.Interior.Workshops, Does.Contain("water_station"));
        Assert.That(s.Locations["camp"].Facility.Workshops, Does.Not.Contain("water_station"), "建在屋内区，不在外部");
        s.Items.RemoveAll(i => i.ItemId is "dirty_water" or "clean_water" or "filter_media");
        WaterCanteens(s, "dirty_water", 20, s.Ground);   // B56：ex_station_water 脏水 4→20（W100-Q929-11），×5 保持原 2000 毫升
        E.CreateItems(s, "filter_media", 1, ItemInstance.Carried);
        var t0 = s.GameMinute;
        Ok(E.StartStationBatch(s, "ex_station_water"));
        // 屋外看不到/不能用屋内净水台
        Ok(E.ExitSafehouse(s));
        Assert.That(E.StationBatchesHere(s, "water_station"), Is.Empty);
        AdvanceTo(s, t0 + 30);
        // B61a2a 改期望（S10 B61a「完成后净水留在该批的成品槽，占原批位置」、B61a-01）：原断言屋内地面净水卡×20；现留在本批成品格 2000 毫升、地面没有
        Assert.That(Sum(s, "clean_water", "safehouseFloor:sh_camp"), Is.EqualTo(0));
        Assert.That(E.StationWaterMl(s, "safehouseFloor:sh_camp", "water_station", "clean_water"), Is.EqualTo(2000));
        Assert.That(Sum(s, "dirty_water") + Sum(s, "filter_media"), Is.EqualTo(0));
    }
}
