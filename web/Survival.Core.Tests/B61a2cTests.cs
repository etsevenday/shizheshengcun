using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a2c：固定净水台只剩成品格时的摘要（S11 文首「2026-12-07 B61a2a 净水台成品摘要与取出」Q1185 A），
/// 配方预留水在完成时的结算（S10 文首「2026-12-07 B61a2a 配方预留水的完成结算」Q1186 A；S08 文首同题）。
/// 期望值均为策划案字面：Q1185 验收「固定净水台 · 空闲 · 成品2」→「成品1」→「空闲」；Q1186 验收本人 300 毫升＋同伴 200 毫升、消毒液（净水5＝500 毫升）。
/// 净水台 ex_station_water 一批 2,000 毫升净水、30 分钟（S10 B61a）；水瓶 500 毫升、分量水壶 2,000 毫升（S06／S10 X4）。
/// </summary>
public class B61a2cTests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Station = "water_station";
    private const string StationRecipe = "ex_station_water";
    private const string Lin = "npc_lin_zhao";
    private const string Tang = "npc_tang_li";

    protected override bool NoEnemyApproach => true;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static string Bag(string actor) => ItemInstance.CarriedOwner(actor);

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    // ───────────── Q1185 净水台成品摘要（S11 B61a2a） ─────────────

    /// <summary>起点：营地建好陶窑与固定净水台（同 B61a2aTests.Workshop），拿走开局的瓶、壶、锅。</summary>
    private GameState Workshop()
    {
        var s = New();
        s.Skills["crafting"].Level = 3;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        foreach (var (id, n) in new[] { ("stone", 8), ("clay", 6), ("iron_plate", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("build_kiln", null, null, 1));
        Run(s);
        foreach (var (id, n) in new[] { ("ceramic_shell", 4), ("plank", 2), ("cloth", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("build_water_station", null, null, 1));
        Run(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or Dirty or "filter_media" or "ceramic_shell" or Clean);
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or "pot" || i.Owner.StartsWith("container:"));
        return s;
    }

    private List<StationBatch> Batches(GameState s) => E.FacOf(s, s.Ground)!.StationBatches.Where(b => b.StationId == Station).ToList();

    private int GridMl(GameState s, StationBatch b, string water) =>
        E.StationBatchInputs(s, s.Ground, b).Where(i => i.ItemId == water).Sum(i => i.Count) * 100;

    /// <summary>投一批：水来自地面 2,000 毫升脏水壶，滤材1在地面。</summary>
    private StationBatch OneBatch(GameState s, string req)
    {
        E.CreateItems(s, "filter_media", 1, s.Ground);
        Make(s, Canteen, s.Ground, Dirty, 2000);
        Ok(E.StartStationBatch(s, StationRecipe, req));
        return Batches(s).Last();
    }

    private ActionResult TakeWater(GameState s, StationBatch b, string water, ItemInstance c, string req) =>
        E.TakeStationWater(s, s.Ground, Station, b.BatchId, water, c.InstanceId, E.StationTakeStamp(s, s.Ground, Station, b.BatchId), req);

    /// <summary>工坊汇总行（StationSummary）与设施选择行（设施卡状态）两处摘要。</summary>
    private (string Summary, string Card) Summaries(GameState s) =>
        (E.StationSummary(s, s.Ground, Station), E.FacilityCardsHere(s).Single(c => c.StationId == Station).State);

    /// <summary>
    /// S11 Q1185 验收：两格各存 2,000 毫升成品净水且无其他在办或余料格时，两处摘要均显示「固定净水台 · 空闲 · 成品2」；
    /// 接空一格后显示「成品1」，都接空后显示原「空闲」。另验「部分接水但同格尚有成品时仍计一格」（S11 同节）。
    /// </summary>
    [Test]
    public void Q1185_TwoFinished_Cheng2_Then1_ThenIdle()
    {
        var s = Workshop();
        var top = OneBatch(s, "w1");
        var bottom = OneBatch(s, "w2");
        AdvanceTo(s, s.GameMinute + 30);
        Assert.That(Batches(s).Count, Is.EqualTo(2));
        Assert.That((top.Finished, bottom.Finished, GridMl(s, top, Clean), GridMl(s, bottom, Clean)), Is.EqualTo((true, true, 2000, 2000)), "起点：两格各 2,000 毫升成品");
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲 · 成品2", "固定净水台 · 空闲 · 成品2")));

        Ok(TakeWater(s, top, Clean, Make(s, Canteen, s.Ground), "t1"));
        Assert.That(Batches(s).Count, Is.EqualTo(1), "上格接空释放");
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲 · 成品1", "固定净水台 · 空闲 · 成品1")));

        Ok(TakeWater(s, bottom, Clean, Make(s, Bottle, s.Ground), "t2"));
        Assert.That(GridMl(s, bottom, Clean), Is.EqualTo(1500));
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲 · 成品1", "固定净水台 · 空闲 · 成品1")), "部分接水同格尚有成品仍计一格");

        Ok(TakeWater(s, bottom, Clean, Make(s, Canteen, s.Ground), "t3"));
        Assert.That(Batches(s), Is.Empty);
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲", "固定净水台 · 空闲")), "最后一格取完回到原「空闲」");
    }

    /// <summary>
    /// Q1185 只管「无加工中批次」：一格成品、一格还在加工时，摘要仍是 Q727 加工中句（「{设施名} · 加工中{批数}批 · 最近{日期时刻}完成」），不追加成品；
    /// 那一批也完工后才是「成品2」（与上一条正向用例配对）。
    /// </summary>
    [Test]
    public void Q1185_ProcessingPresent_SummaryUnchanged()
    {
        var s = Workshop();
        OneBatch(s, "w1");
        AdvanceTo(s, s.GameMinute + 30);
        var t0 = s.GameMinute;
        OneBatch(s, "w2");
        Assert.That(Batches(s).Select(b => b.Finished), Is.EqualTo(new[] { true, false }));
        var busy = $"固定净水台 · 加工中1批 · 最近{Clock.DayTime(t0 + 30)}完成";
        Assert.That(Summaries(s), Is.EqualTo((busy, busy)));
        AdvanceTo(s, t0 + 30);
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲 · 成品2", "固定净水台 · 空闲 · 成品2")));
    }

    /// <summary>
    /// 余料格与成品格同时存在：组合句策划案未写（开发记录 B61a2c 遗留 1，待确认），沿 02 Q1031 A「{设施名} · 空闲 · 余料{n}」，成品不追加。
    /// 对照：余料格接空后只剩成品格，变为「成品1」。
    /// </summary>
    [Test]
    public void Q1185_ResidualAndFinished_KeepsResidualSentence()
    {
        var s = Workshop();
        var done = OneBatch(s, "w1");
        AdvanceTo(s, s.GameMinute + 30);
        var res = OneBatch(s, "w2");
        Ok(TakeWater(s, res, Dirty, Make(s, Bottle, s.Ground), "t1"));
        Assert.That((done.Finished, res.Residual, GridMl(s, res, Dirty)), Is.EqualTo((true, true, 1500)), "起点：一格成品、一格余料");
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲 · 余料1", "固定净水台 · 空闲 · 余料1")));

        // 批次「取出」：滤材回地面、余下 1,500 毫升脏水接进空水壶，余料格取空释放
        var jug = Make(s, Canteen, s.Ground);
        Ok(E.TakeStationBatch(s, s.Ground, Station, res.BatchId, E.StationTakeStamp(s, s.Ground, Station, res.BatchId), "t2", jug.InstanceId));
        Assert.That(jug.LiquidMl, Is.EqualTo(1500));
        Assert.That(Batches(s).Select(b => b.BatchId), Is.EqualTo(new[] { done.BatchId }));
        Assert.That(Summaries(s), Is.EqualTo(("固定净水台 · 空闲 · 成品1", "固定净水台 · 空闲 · 成品1")));
    }

    // ───────────── Q1186 配方预留水的完成结算（S10／S08 B61a2a） ─────────────

    /// <summary>起点：医疗 5 级（消毒液）、两名同行（林昭、唐黎，编队顺序），没有任何瓶、壶、净水；地面实验室试剂1。</summary>
    private GameState Party()
    {
        var s = New();
        E.DebugBuildAllWorkshops(s);
        s.Skills["medicine"].Level = 5;
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        E.DebugRecruit(s, Tang);
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin, Tang }), "起点：两名同行、编队顺序");
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or "pot" or Clean or Dirty or "lab_reagent" || i.Owner.StartsWith("container:"));
        E.CreateItems(s, "lab_reagent", 1, s.Ground);
        return s;
    }

    /// <summary>
    /// 起点：本人随身瓶 300 毫升、林昭随身瓶 200 毫升、唐黎随身瓶 500 毫升；勾选同伴供料开工做消毒液（净水5＝500 毫升）——
    /// 预留本人 300、林昭 200（Q1177 队伍顺序），唐黎不动。返回（本人瓶, 林昭瓶, 唐黎瓶）。
    /// </summary>
    private (ItemInstance Mine, ItemInstance Lins, ItemInstance Tangs) StartDisinfectant(GameState s)
    {
        var mine = Make(s, Bottle, ItemInstance.Carried, Clean, 300);
        var lins = Make(s, Bottle, Bag(Lin), Clean, 200);
        var tangs = Make(s, Bottle, Bag(Tang), Clean, 500);
        var rc = E.Recipe("make_disinfectant");
        var q = E.CraftCompanionQuote(s, rc, 1, true);
        Assert.That(E.CraftWaterLines(s, rc, 1, q), Is.EqualTo(new[] { "瓶装净水（随身）取300毫升", "瓶装净水（林昭随身）取200毫升" }));
        var r = E.Start(s, new ActionRequest { Type = ActionType.Craft, TargetId = "make_disinfectant", UseCompanions = true, SupplyKey = q.Key });
        Assert.That(r.Ok, Is.True, r.Reason);
        Assert.That((E.ContainerHeldMl(s, mine), E.ContainerHeldMl(s, lins), E.ContainerHeldMl(s, tangs)), Is.EqualTo((300, 200, 0)), "起点：预留本人 300、同伴 200");
        E.Advance(s);
        Assert.That(s.Main?.Type, Is.EqualTo(ActionType.Craft), "起点：制作仍在进行");
        return (mine, lins, tangs);
    }

    /// <summary>
    /// S10 Q1186 验收：预留本人 300 毫升和同伴 200 毫升净水，制作过程中同伴带瓶离队（林昭离开同行、瓶仍在他身上），
    /// 完成时本人扣 300 毫升，离队同伴不扣，仍产出消毒液，其他容器（唐黎瓶、开工后放到地面的水壶）无额外扣水，本单水量预留解除。
    /// </summary>
    [Test]
    public void Q1186_CompanionLeavesWithBottle_OwnDeducted_CompanionNot_StillMade()
    {
        var s = Party();
        var (mine, lins, tangs) = StartDisinfectant(s);
        E.DebugToggleActive(s, Lin);
        Assert.That(s.Party.Contains(Lin), Is.False, "起点：林昭离队");
        Assert.That(lins.Owner, Is.EqualTo(Bag(Lin)), "起点：瓶随林昭");
        var jug = Make(s, Canteen, s.Ground, Clean, 1000);   // 开工后才出现的其他容器
        Run(s);
        Assert.That(s.Main, Is.Null, "制作已结束");
        Assert.That(Count(s, "disinfectant"), Is.EqualTo(1), "照常产出消毒液");
        Assert.That((mine.LiquidId, mine.LiquidMl), Is.EqualTo(((string?)null, 0)), "本人扣 300");
        Assert.That((lins.LiquidId, lins.LiquidMl), Is.EqualTo((Clean, 200)), "离队同伴不扣");
        Assert.That((tangs.LiquidMl, jug.LiquidMl), Is.EqualTo((500, 1000)), "缺的 200 不另找容器补扣");
        Assert.That((E.ContainerHeldMl(s, mine), E.ContainerHeldMl(s, lins)), Is.EqualTo((0, 0)), "本单预留解除");
        Assert.That(E.ContainerFreeMl(s, lins), Is.EqualTo(200));
    }

    /// <summary>
    /// Q1186「原容器……因其他原因失效」：制作过程中林昭死亡，瓶进遗物（不再是合格同行同伴的随身容器）——完成时同样不扣这只瓶、照出成品、预留解除。
    /// </summary>
    [Test]
    public void Q1186_CompanionDies_RemainsBottleNotDeducted()
    {
        var s = Party();
        var (mine, lins, tangs) = StartDisinfectant(s);
        E.DebugActor(s, Lin, "kill");
        Assert.That(lins.Owner, Is.EqualTo(ItemInstance.RemainsOwner(Lin)), "起点：瓶进遗物");
        Run(s);
        Assert.That(Count(s, "disinfectant"), Is.EqualTo(1));
        Assert.That((mine.LiquidMl, lins.LiquidMl, tangs.LiquidMl), Is.EqualTo((0, 200, 500)));
        Assert.That(E.ContainerHeldMl(s, lins), Is.EqualTo(0), "本单预留解除");
    }

    /// <summary>
    /// Q1186 配对（条件满足时确实扣）：同伴一直在队时，完成扣本人 300、林昭 200，唐黎不动（S10 Q1177 原规则）。
    /// </summary>
    [Test]
    public void Q1186_Control_CompanionStays_BothDeducted()
    {
        var s = Party();
        var (mine, lins, tangs) = StartDisinfectant(s);
        Run(s);
        Assert.That(Count(s, "disinfectant"), Is.EqualTo(1));
        Assert.That((mine.LiquidMl, lins.LiquidMl, tangs.LiquidMl), Is.EqualTo((0, 0, 500)));
        Assert.That((lins.Owner, E.ContainerHeldMl(s, lins)), Is.EqualTo((Bag(Lin), 0)), "容器留在同伴身上、预留解除");
    }

    /// <summary>
    /// S10 Q1186 验收「另验开工前缺 200 毫升时仍不能开工」：本人 300 毫升、同伴没有净水——
    /// 未勾选同伴供料拒「净水不足（300/500毫升）。」（S10 Q1108 不足句，02 Q1108 暂用）；勾选了也补不齐，拒「材料来源已变化，请重新确认。」（S08 Q596 原句）。
    /// 两次都什么都不预留、状态不变。对照：同伴有 200 毫升时可以开工（StartDisinfectant）。
    /// </summary>
    [Test]
    public void Q1186_StartShort200_Rejected()
    {
        var s = Party();
        Make(s, Bottle, ItemInstance.Carried, Clean, 300);
        var before = SaveSerializer.Serialize(s);
        var own = E.Start(s, ActionRequest.Craft("make_disinfectant"));
        Assert.That((own.Ok, own.Reason), Is.EqualTo((false, "净水不足（300/500毫升）。")));
        var q = E.CraftCompanionQuote(s, E.Recipe("make_disinfectant"), 1, true);
        var co = E.Start(s, new ActionRequest { Type = ActionType.Craft, TargetId = "make_disinfectant", UseCompanions = true, SupplyKey = q.Key });
        Assert.That((co.Ok, co.Reason), Is.EqualTo((false, "材料来源已变化，请重新确认。")));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "什么都不预留");
        Assert.That(s.Main, Is.Null);
    }
}
