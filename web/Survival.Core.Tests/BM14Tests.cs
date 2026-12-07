using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 批次 BM14「次要问题合并」内核部分：02 Q1031 A（2026-11-24 用户定：次要问题设计按 A、文案先用 A 句）——
/// 陶窑／固定净水台没有加工批、只剩余料条目时，设施卡摘要在「空闲」后加余料条目计数「{设施名} · 空闲 · 余料{n}」（例「陶窑 · 空闲 · 余料1」）。
/// 有真实加工批时仍沿 Q727 汇总句；完全没有条目时仍「{设施名} · 空闲」。
/// 期望字面量出处：02 Q1031（A 句）、Q727 汇总句（逐字稿 B51 表 workshopSummary）；设施名「陶窑」「固定净水台」见 config.v0.6 stations。
/// 起点只用开发入口／内核投料造，余料都经真实取出（FacilityTake）产生。
/// </summary>
public class BM14Tests : TestBase
{
    private const string Kiln = "ex_ceramic_shell";   // 配置：黏土2 → 陶壳2，60 分钟，燃料木炭1

    protected override bool NoEnemyApproach => true;

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private ActionResult Take(GameState s, ItemInstance i, int count, string zone) =>
        E.DoInstant(s, InstantRequest.FacilityTake(i.InstanceId, count, zone, E.FacilityItemStamp(s, i)));

    /// <summary>临时营地建好陶窑与固定净水台（开发入口不扣料），清掉相关原料与产物。</summary>
    private GameState Workshop()
    {
        var s = New();
        s.Skills["crafting"].Level = 3;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        E.DebugBuildAllWorkshops(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or "ceramic_shell" or "dirty_water" or "filter_media");
        return s;
    }

    private List<StationBatch> Batches(GameState s, string stationId) =>
        E.FacOf(s, s.Ground)!.StationBatches.Where(b => b.StationId == stationId).ToList();

    private string Card(GameState s, string stationId) => E.FacilityCardsHere(s).Single(c => c.StationId == stationId).State;

    /// <summary>陶窑投 n 批陶壳（每批黏土2＋木炭1）。</summary>
    private void KilnBatches(GameState s, int n)
    {
        E.CreateItems(s, "clay", 2 * n, s.Ground);
        E.DebugStationFuel(s, "kiln", "charcoal", n);   // B35a2a 改起点（S14 Q799：陶窑燃料先投入本座库存，不从随身／地面取）：原把木炭放到随身或地面
        Ok(E.StartStationBatch(s, Kiln, "k", n));
        Assert.That(Batches(s, "kiln"), Has.Count.EqualTo(n), "起点：陶窑 n 批在办");
    }

    /// <summary>
    /// Q1031 A：陶窑唯一一批取走 1 份黏土后只剩余料条目——设施卡摘要「陶窑 · 空闲 · 余料1」（02 Q1031 例句原文），StationSummary 同句。
    /// </summary>
    [Test]
    public void Q1031_Kiln_OnlyResidual_SummaryIdleWithCount()
    {
        var s = Workshop();
        KilnBatches(s, 1);
        Ok(Take(s, E.StationBatchInputs(s, s.Ground, Batches(s, "kiln")[0]).Single(), 1, ItemInstance.Carried));

        var list = Batches(s, "kiln");
        Assert.That(list, Has.Count.EqualTo(1));
        Assert.That(list[0].Residual, Is.True, "起点：唯一一条成余料条目");
        Assert.That(Card(s, "kiln"), Is.EqualTo("陶窑 · 空闲 · 余料1"), "02 Q1031 A 例句");
        Assert.That(E.StationSummary(s, s.Ground, "kiln"), Is.EqualTo("陶窑 · 空闲 · 余料1"));
    }

    /// <summary>Q1031 A：两条余料条目都在、没有加工批——计数是余料条目数「余料2」（不是余料份数）。</summary>
    [Test]
    public void Q1031_Kiln_TwoResidualEntries_CountsEntries()
    {
        var s = Workshop();
        KilnBatches(s, 2);
        foreach (var b in Batches(s, "kiln")) Ok(Take(s, E.StationBatchInputs(s, s.Ground, b).Single(), 1, s.Ground));

        var list = Batches(s, "kiln");
        Assert.That(list, Has.Count.EqualTo(2));
        Assert.That(list.Select(b => b.Residual), Is.EqualTo(new[] { true, true }));
        Assert.That(Card(s, "kiln"), Is.EqualTo("陶窑 · 空闲 · 余料2"), "02 Q1031 A「余料{n}」按条目计");
    }

    /// <summary>
    /// 配对（Q1031 只管“只剩余料条目”）：同座还有一批真实加工中时，摘要仍是 Q727 汇总句、不接「余料」；
    /// 余料取净后完全没有条目时回到「陶窑 · 空闲」。
    /// </summary>
    [Test]
    public void Q1031_Kiln_ProcessingOrEmpty_NoResidualSuffix()
    {
        var s = Workshop();
        var t0 = s.GameMinute;
        KilnBatches(s, 2);
        var first = Batches(s, "kiln")[0];
        Ok(Take(s, E.StationBatchInputs(s, s.Ground, first).Single(), 1, s.Ground));
        Assert.That(Batches(s, "kiln").Select(b => b.Residual), Is.EqualTo(new[] { true, false }), "起点：一条余料、一批加工中");
        // Q727 汇总句（逐字稿 B51 表 workshopSummary）；陶壳 60 分钟（config.v0.6）
        Assert.That(Card(s, "kiln"), Is.EqualTo($"陶窑 · 加工中1批 · 最近{Clock.DayTime(t0 + 60)}完成"));

        var w = Workshop();
        KilnBatches(w, 1);
        var b = Batches(w, "kiln")[0];
        Ok(Take(w, E.StationBatchInputs(w, w.Ground, b).Single(), 2, w.Ground));
        Assert.That(Batches(w, "kiln"), Is.Empty, "起点：取净即删条目");
        Assert.That(Card(w, "kiln"), Is.EqualTo("陶窑 · 空闲"), "Q727 workshopIdle");
    }

    /// <summary>Q1031 A：固定净水台同样——取走滤材后只剩脏水余料条目，摘要「固定净水台 · 空闲 · 余料1」。</summary>
    [Test]
    public void Q1031_WaterStation_OnlyResidual_SummaryIdleWithCount()
    {
        var s = Workshop();
        WaterCanteens(s, "dirty_water", 20, s.Ground);   // ex_station_water：脏水×20＋滤材×1（config.v0.6）；B61a2b：2,000 毫升脏水改装在水壶里（S10 B61a Q1053、Q1110 只从容器取水）
        E.CreateItems(s, "filter_media", 1, s.Ground);
        Ok(E.StartStationBatch(s, "ex_station_water", "w"));
        var b = Batches(s, "water_station").Single();
        var filter = E.StationBatchInputs(s, s.Ground, b).Single(i => i.ItemId == "filter_media");
        Assert.That(Card(s, "water_station"), Does.StartWith("固定净水台 · 加工中1批"), "起点：加工中");

        Ok(Take(s, filter, 1, s.Ground));

        Assert.That(Batches(s, "water_station").Select(x => x.Residual), Is.EqualTo(new[] { true }));
        Assert.That(Card(s, "water_station"), Is.EqualTo("固定净水台 · 空闲 · 余料1"), "02 Q1031 A");
    }
}
