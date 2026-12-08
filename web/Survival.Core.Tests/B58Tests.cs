using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 批次 B58「物品保质显示改新鲜度百分比」（R314 Q1000、R322 Q1020—Q1027、R378 Q1039）内核侧：
/// S06／S14 文首「2026-11-18 B53b试玩原批Q999—Q1000」§Q1000（验收 B53B-Q1000-01—04）、「2026-11-19 B58新鲜度原批Q1020—Q1027」（验收 B58-Q1020-01—B58-Q1027-01）；
/// 02 Q1000、Q1020—Q1027、Q1036、Q1039、Q770 的策划答复；合同 assets/20261118/b53b-q999-q1000-discard-and-freshness.json、assets/20261119/b58-q1020-q1027-freshness-display.json。
/// 期望百分比按「剩余量 ÷ 本批完整保鲜时长，向下取整、正余量保底 1%、满量 100%、耗尽 0%」用字面量写出，完整保鲜时长取 data/config.v0.6.json 的物品配置值
/// （野果 1440、生肉 720、野犬尸体 720、草药 4320 分钟），不从引擎读；起点只用 CreateItems／直接改截止，时间只经等待行动推进。
/// </summary>
public class B58Tests : TestBase
{
    protected override bool NoEnemyApproach => true;

    private const string Here = "camp";

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static JObject B58 => SourceText.Contract("b58-q1020-q1027-freshness-display.json");

    private static string Snip(string key) => B58["snippets"]![key]!.ToString();

    private ItemInstance Make(GameState s, string itemId, int count, string owner, int? expires = null)
    {
        var made = E.CreateItems(s, itemId, count, owner);
        Assert.That(made, Has.Count.EqualTo(1));
        if (expires.HasValue) made[0].ExpiresAt = expires;
        return made[0];
    }

    private static string AsSchema(GameState s, string version)
    {
        var o = JObject.Parse(SaveSerializer.Serialize(s));
        o["SchemaVersion"] = version;
        return o.ToString();
    }

    // ───────────── Q1020 取整 ─────────────

    /// <summary>B58-Q1020-01：实际剩余 99.9% 显示 99%、0.1% 显示 1%，真实满与耗尽分别 100%、0%；剩余比例向下取整（合同 rounding＝floor_remaining_ratio_positive_min_1）。</summary>
    [Test]
    public void Q1020_01_FloorRemainingRatio_PositiveMin1_FullAndEmpty()
    {
        Assert.That(B58["freshness"]!["rounding"]!.ToString(), Is.EqualTo("floor_remaining_ratio_positive_min_1"));
        Assert.That(GameEngine.FreshnessPercentOf(999, 1000), Is.EqualTo(99), "99.9%→99%");
        Assert.That(GameEngine.FreshnessPercentOf(1, 1000), Is.EqualTo(1), "0.1%→1%");
        Assert.That(GameEngine.FreshnessPercentOf(1000, 1000), Is.EqualTo(100), "真实满 100%");
        Assert.That(GameEngine.FreshnessPercentOf(0, 1000), Is.EqualTo(0), "耗尽 0%");
        Assert.That(GameEngine.FreshnessPercentOf(-5, 1000), Is.EqualTo(0), "限制在 0%～100%");
        Assert.That(GameEngine.FreshnessPercentOf(1500, 1000), Is.EqualTo(100), "限制在 0%～100%");
        Assert.That(GameEngine.FreshnessPercentOf(1439, 1440), Is.EqualTo(99), "仅完整保鲜量显示 100%");
        Assert.That(GameEngine.FreshnessText(75), Is.EqualTo(Snip("freshness").Replace("{n}", "75")));
    }

    // ───────────── Q1000 新批次 100%、按原完整时长同比下降 ─────────────

    /// <summary>
    /// B53B-Q1000-01：新增有期限批次显示新鲜度100%，按该批完整保鲜时长同比下降（推进 5 分钟 1435/1440→99%；推进 360 分钟 1080/1440→75%）；
    /// 无期限物品（木材）无新鲜度行。
    /// </summary>
    [Test]
    public void Q1000_01_NewBatch100_DropsProportionally_NonPerishableNone()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "berry" or "wood");
        var t0 = s.GameMinute;
        var berry = Make(s, "berry", 3, ItemInstance.Carried);
        Assert.That(berry.ShelfFullMinutes, Is.EqualTo(1440), "记本批实际分配的完整保鲜时长（data/config berry 1440）");
        Assert.That(GameEngine.FreshnessLine(s, berry), Is.EqualTo("新鲜度100%"));

        AdvanceTo(s, t0 + 5);
        Assert.That(GameEngine.FreshnessLine(s, berry), Is.EqualTo("新鲜度99%"), "1435/1440＝99.65%");
        AdvanceTo(s, t0 + 360);
        Assert.That(GameEngine.FreshnessLine(s, berry), Is.EqualTo("新鲜度75%"), "1080/1440");

        var wood = Make(s, "wood", 2, ItemInstance.Carried);
        Assert.That((wood.ShelfFullMinutes, GameEngine.FreshnessLine(s, wood)), Is.EqualTo(((int?)null, (string?)null)), "无保质机制不加新鲜度行");
    }

    /// <summary>B53B-Q1000-04：移物和拆分后保留批次原百分比——75% 的野果放下 1 份到地面，地面那份与随身余下都是 75%，完整时长随实例保留。</summary>
    [Test]
    public void Q1000_04_SplitAndMove_KeepBatchPercent()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "berry");
        var t0 = s.GameMinute;
        var berry = Make(s, "berry", 4, ItemInstance.Carried);
        AdvanceTo(s, t0 + 360);
        Ok(E.DoInstant(s, InstantRequest.Drop(berry.InstanceId, 1)));
        var ground = s.Items.Single(i => i.ItemId == "berry" && i.Owner == s.Ground);
        var carried = s.Items.Single(i => i.ItemId == "berry" && i.IsCarried);
        Assert.That((ground.Count, carried.Count), Is.EqualTo((1, 3)), "起点：拆出 1 份");
        Assert.That((ground.ShelfFullMinutes, GameEngine.FreshnessLine(s, ground)), Is.EqualTo(((int?)1440, "新鲜度75%")));
        Assert.That(GameEngine.FreshnessLine(s, carried), Is.EqualTo("新鲜度75%"));
    }

    /// <summary>
    /// B53B-Q1000-04（S06 Q1000「同百分比不同真实批次仍按原精度分开」「记录本次真正丢弃时可知的新鲜度，后续查看日志不随世界时间重新计算」）：
    /// 两批野果剩 1080、1083 分钟都显示 75%，确认清单与成功日志仍分两项；丢弃后推进时间，日志原句不变。
    /// 配对：同一真实批次（同截止）两堆合成一项。
    /// </summary>
    [Test]
    public void Q1000_04_Discard_SamePercentDifferentBatches_SeparateItems_LogFixed()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "berry");
        var t0 = s.GameMinute;
        var a = Make(s, "berry", 5, s.Ground, t0 + 1080);
        var b = E.SplitOff(s, a, 2);   // 起点：同组拆成两批（不经合堆）
        b.ExpiresAt = t0 + 1083;
        var tb = DiscardTarget.Group(s.Ground, "berry", null);
        var p = E.DiscardPreview(s, tb, 0, true, out _)!;
        Assert.That(p.Lines[0], Is.EqualTo("永久丢弃：野果×3（新鲜度75%）、野果×2（新鲜度75%）。"));
        Ok(E.Discard(s, new DiscardRequest { Target = tb, All = true, Stamp = p.Stamp }));
        var log = s.Log.Last();
        Assert.That(log.Text, Is.EqualTo("已永久丢弃：野果×3（新鲜度75%）、野果×2（新鲜度75%）。"));
        AdvanceTo(s, t0 + 600);
        Assert.That(log.Text, Is.EqualTo("已永久丢弃：野果×3（新鲜度75%）、野果×2（新鲜度75%）。"), "日志不随时间重算");

        var c = Make(s, "berry", 5, s.Ground, s.GameMinute + 720);
        var d = E.SplitOff(s, c, 2);   // 同截止的同一真实批次
        Assert.That(d.ExpiresAt, Is.EqualTo(c.ExpiresAt));
        Assert.That(E.DiscardPreview(s, tb, 0, true, out _)!.Lines[0], Is.EqualTo("永久丢弃：野果×5（新鲜度50%）。"), "配对：同批合成一项（720/1440）");
    }

    // ───────────── Q1021 整批冻结只报百分比 ─────────────

    /// <summary>
    /// B58-Q1021-01：晾制位里的野果（剩 720／1440＝50%）冻结后，推进 60 分钟仍 50%；整卡全冻结的副标只写「新鲜度50%」，没有「暂停」字样或批数摘要。
    /// 配对：同一组里一份冻结、一份未冻结时写合同 snippets.partialPaused「含新鲜度暂停」。
    /// </summary>
    [Test]
    public void Q1021_01_DryingFrozen_HoldsPercent_WholeCardPercentOnly_PartlyPausedTag()
    {
        var s = New();
        s.Skills["cooking"].Level = 5;
        s.Items.RemoveAll(i => i.ItemId is "berry" or "dried_berries");
        E.DebugBuildAllWorkshops(s);
        var t0 = s.GameMinute;
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 720);
        Ok(E.StartDrying(s, "dry_berries"));
        var inSlot = E.DryingContents(s, s.Ground, 0);
        Assert.That(inSlot.Select(i => i.ShelfPausedMinutes), Is.EqualTo(new int?[] { 720 }), "起点：投入即冻结");
        AdvanceTo(s, t0 + 60);
        Assert.That(GameEngine.FreshnessLine(s, inSlot[0]), Is.EqualTo("新鲜度50%"), "冻结期间不下降");
        Assert.That(CardStates.PausedCardLine(E, s, inSlot), Is.EqualTo("新鲜度50%"));

        var herbsFree = Make(s, "herb", 1, ItemInstance.Carried, s.GameMinute + 600);
        var herbsPaused = Make(s, "herb", 1, ItemInstance.Carried, s.GameMinute + 600);
        herbsPaused.ShelfPausedMinutes = 600;   // 起点：一份受生产保护（同 B51a 开工冻结结果），一份未保护
        Assert.That(CardStates.PausedCardLine(E, s, new[] { herbsFree, herbsPaused }), Is.EqualTo(Snip("partialPaused")));
    }

    // ───────────── Q1022／Q1039 烹饪冻结只写百分比、取出后从冻结值继续 ─────────────

    /// <summary>
    /// B58-Q1022-01（按 Q1036／Q1037／Q1039 更新）：直烤生肉剩 540／720＝75%，首次有效受热冻结——推进 10 分钟仍 75%，加工状态不标「受热保护中」「烹饪保护」；
    /// 取到地面后从冻结值恢复计时，再推进 180 分钟为 (540−180)/720＝50%。
    /// </summary>
    [Test]
    public void Q1022_Q1039_CookingFrozen_PercentOnly_TakeOutResumesFromFrozen()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "raw_meat");
        var t0 = s.GameMinute;
        var meat = Make(s, "raw_meat", 1, s.Ground, t0 + 540);
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(meat.InstanceId, 0, 1)));
        var f = s.Locations[Here].Facility;
        f.FireLit = true;
        f.FuelMinutes = 240;
        AdvanceTo(s, t0 + 10);
        Assert.That(E.ProcessOf(s, meat)!.HeatProtected, Is.True, "起点：已开始烹饪");
        Assert.That(GameEngine.FreshnessLine(s, meat), Is.EqualTo("新鲜度75%"));
        var status = E.ContentStatus(s, meat);
        Assert.That(status, Does.Contain("受热10/").And.Not.Contain("受热保护").And.Not.Contain("烹饪保护"), "Q1039：工位状态只写进度");

        Ok(E.DoInstant(s, InstantRequest.TakeOut(meat.InstanceId, Here)));
        Assert.That(GameEngine.FreshnessLine(s, meat), Is.EqualTo("新鲜度75%"), "取出时从冻结值恢复");
        var c = s.GameMinute;
        AdvanceTo(s, c + 180);
        Assert.That(GameEngine.FreshnessLine(s, meat), Is.EqualTo("新鲜度50%"), "取出后继续下降");
    }

    // ───────────── Q1023 新成品预估与完成 ─────────────

    /// <summary>
    /// B58-Q1023-01：晾制与锅食谱的成品预估写合同 snippets.newOutputPreview「（完成时新鲜度100%）」，不写「完成起保质{时长}」；
    /// 直烤成品实际生成时为 100%（完整时长取成品配置，熟肉 1440）。
    /// </summary>
    [Test]
    public void Q1023_01_OutputPreview_And_NewProduct100()
    {
        var s = New();
        s.Skills["cooking"].Level = 5;
        E.DebugBuildAllWorkshops(s);
        var dry = E.DryingPreview(s, "dry_berries");
        Assert.That(dry.OutputText, Does.EndWith(Snip("newOutputPreview")).And.Not.Contain("完成起保质"));

        E.DebugLearnAllKnowledge(s);
        var pot = First(s, "pot");
        var potOpts = E.PotRecipeOptions(s, pot);
        Assert.That(potOpts, Is.Not.Empty, "起点：有锅食谱");
        Assert.That(potOpts.Select(o => o.OutputText), Has.All.EndWith(Snip("newOutputPreview")), "锅食谱成品都有保质机制");
        Assert.That(potOpts.Select(o => o.OutputText), Has.None.Contains("完成起保质"));

        s.Items.RemoveAll(i => i.ItemId is "raw_meat" or "cooked_meat");
        var t0 = s.GameMinute;
        var meat = Make(s, "raw_meat", 1, s.Ground, t0 + 600);
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(meat.InstanceId, 0, 1)));
        var f = s.Locations[Here].Facility;
        f.FireLit = true;
        f.FuelMinutes = 600;
        for (var k = 0; k < 40 && meat.ItemId == "raw_meat"; k++) AdvanceTo(s, s.GameMinute + 5);   // 逐段推进，停在烤熟的那一段
        Assert.That(meat.ItemId, Is.EqualTo("cooked_meat"), "起点：烤熟（原位转化）");
        Assert.That(meat.ShelfFullMinutes, Is.EqualTo(1440), "成品完整时长取成品配置（data/config cooked_meat 1440）");
        Assert.That(GameEngine.FreshnessLine(s, meat), Is.EqualTo("新鲜度100%"), "实际成功生成时为 100%");
    }

    // ───────────── Q1026 无期限省去、实际到期转腐败物 ─────────────

    /// <summary>
    /// B58-Q1026-01：野果剩 5 分钟，推进 5 分钟即在当次转为腐败物——腐败物没有新鲜度（Q1000「已转换的腐败物沿原样式」），完整时长清空；
    /// 无保质机制的木材丢弃清单不带括注。
    /// </summary>
    [Test]
    public void Q1026_01_ActualSpoil_ConvertsNoFreshness_NonPerishableNoSuffix()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "berry" or "wood");
        var t0 = s.GameMinute;
        var berry = Make(s, "berry", 2, s.Ground, t0 + 5);
        Assert.That(GameEngine.FreshnessLine(s, berry), Is.EqualTo("新鲜度1%"), "起点：正余量保底 1%（5/1440）");
        AdvanceTo(s, t0 + 5);
        Assert.That(berry.ItemId, Is.EqualTo(GameEngine.SpoiledMatterId), "当次转为腐败物");
        Assert.That((berry.ShelfFullMinutes, GameEngine.FreshnessLine(s, berry)), Is.EqualTo(((int?)null, (string?)null)));

        Make(s, "wood", 3, s.Ground);
        Assert.That(E.DiscardPreview(s, DiscardTarget.Group(s.Ground, "wood", null), 0, true, out _)!.Lines[0], Is.EqualTo("永久丢弃：木材×3。"));
    }

    // ───────────── Q1027 标签式行 ─────────────

    /// <summary>B58-Q1027-01：野犬尸体生成后推进 180 分钟（540/720＝75%），处理尸体预估写合同 snippets.corpseFreshness「尸体新鲜度75%」，不写剩余时长。</summary>
    [Test]
    public void Q1027_01_ButcherPreview_CorpseFreshness75()
    {
        var s = New();
        var t0 = s.GameMinute;
        var carcass = Make(s, "carcass_feral_dog", 1, s.Ground);
        E.CreateItems(s, "stone_knife", 1, ItemInstance.Carried);
        AdvanceTo(s, t0 + 180);
        var p = E.Preview(s, ActionRequest.Butcher(carcass.InstanceId));
        Assert.That(p.Notes, Does.Contain(Snip("corpseFreshness").Replace("{n}", "75")));
        Assert.That(p.Notes.Any(n => n.Contains("剩余保质") || n.Contains("小时")), Is.False, "不展示剩余时长");
    }

    // ───────────── Q1024 配置文字 ─────────────

    /// <summary>
    /// B58-Q1024-01（S06／S14 Q1024：系统说明、物品或配置说明、引导提示里的原保质时长文案换成暂用稿；配置的实际时间数值继续用于原结算）：
    /// 物品说明与提示里不再有「{n}小时腐败」「{n}小时后腐败」；尸体与熟食的实际保质分钟数不变（野犬尸体 720、水煮块根 1440，data/config 原值）。
    /// </summary>
    [Test]
    public void Q1024_01_ConfigTexts_NoShelfHours_ValuesUnchanged()
    {
        var shelfHours = new System.Text.RegularExpressions.Regex(@"\d+小时(后)?腐败");
        Assert.That(Cfg.Items.Where(i => shelfHours.IsMatch(i.Desc ?? "")).Select(i => i.Id), Is.Empty);
        Assert.That(Cfg.Progress.Tips.Where(t => shelfHours.IsMatch(t)), Is.Empty);
        Assert.That(Cfg.Items.Single(i => i.Id == "carcass_feral_dog").Desc, Does.EndWith("得生肉与兽皮；会腐败"), "暂用稿（开发记录 B58 暂用文案）");
        Assert.That((Cfg.Items.Single(i => i.Id == "carcass_feral_dog").ShelfLifeMinutes, Cfg.Items.Single(i => i.Id == "boiled_root").ShelfLifeMinutes), Is.EqualTo(((int?)720, (int?)1440)));
    }

    // ───────────── 存档 61 → 62 ─────────────

    /// <summary>
    /// 61→62（B58 存档迁移，开发记录 B58.5）：旧档有截止或冻结 R 的实例补写完整保鲜时长＝该物品配置保质（野果 1440、晾制位冻结草药 4320），
    /// 无保质机制、腐败物不补；配置没有保质的有截止物（木材硬改截止）不补、不猜百分比。再存再读不变。
    /// </summary>
    [Test]
    public void Migrate61To62_FillsShelfFullFromConfig_SkipsUnknown_Idempotent()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "berry" or "herb" or "wood");
        var t0 = s.GameMinute;
        var berry = Make(s, "berry", 2, ItemInstance.Carried, t0 + 1080);
        var wood = Make(s, "wood", 1, s.Ground);
        wood.ExpiresAt = t0 + 100;        // 起点：配置无保质的物品带截止（基准不明）
        var rot = Make(s, "berry", 1, s.Ground, t0 + 5);
        AdvanceTo(s, t0 + 5);
        Assert.That(rot.ItemId, Is.EqualTo(GameEngine.SpoiledMatterId), "起点：一份已转腐败物");
        var herb = Make(s, "herb", 1, s.Ground);
        herb.ExpiresAt = null;
        herb.ShelfPausedMinutes = 2160;   // 起点：截止暂空、只有冻结 R（晾制位口径；读档链尾无归属保护按 C＋R 恢复，余量不变）
        foreach (var i in s.Items) i.ShelfFullMinutes = null;   // 起点：62 前的旧档没有这一字段

        var m = SaveSerializer.Deserialize(AsSchema(s, "61"), Cfg);
        Assert.That(m.SchemaVersion, Is.EqualTo("65"));   // B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        int? Full(GameState g, ItemInstance i) => g.Items.Single(x => x.InstanceId == i.InstanceId).ShelfFullMinutes;
        Assert.That((Full(m, berry), Full(m, herb), Full(m, wood), Full(m, rot)), Is.EqualTo(((int?)1440, (int?)4320, (int?)null, (int?)null)));
        Assert.That(GameEngine.FreshnessLine(m, m.Items.Single(x => x.InstanceId == berry.InstanceId)), Is.EqualTo("新鲜度74%"), "(1080−5)/1440＝74.6%");
        Assert.That(GameEngine.FreshnessLine(m, m.Items.Single(x => x.InstanceId == herb.InstanceId)), Is.EqualTo("新鲜度50%"), "2160/4320");
        Assert.That(GameEngine.FreshnessLine(m, m.Items.Single(x => x.InstanceId == wood.InstanceId)), Is.Null, "基准不明不猜百分比");

        var again = SaveSerializer.Deserialize(SaveSerializer.Serialize(m), Cfg);
        Assert.That(again.Items.Select(i => (i.InstanceId, i.ShelfFullMinutes)), Is.EqualTo(m.Items.Select(i => (i.InstanceId, i.ShelfFullMinutes))), "再存再读不变");
    }
}
