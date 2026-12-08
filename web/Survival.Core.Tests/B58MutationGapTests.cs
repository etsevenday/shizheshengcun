using Newtonsoft.Json.Linq;
using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B58「物品保质显示改新鲜度百分比」变异测试补测（基线 6cb3eb89..e1170719 第一次 75.8%、存活 25；逐条处理见开发记录 B58.6a）。
/// 期望值出处：S06／S14 文首「2026-11-18 B53b试玩原批」§Q1000（「分母可信且还未耗尽时」才按比例显示、「无保质机制的物品不加新鲜度行，已转换的腐败物沿原样式」）、
/// 「2026-11-19 B58新鲜度原批」Q1020—Q1027、Q1039 的策划答复；合同 assets/20261119/b58-q1020-q1027-freshness-display.json；S14 Q800 同伴小片「{姓名}×{n} · {保质}」；
/// 存档迁移按开发记录 B58.5。百分比按「剩余 ÷ 本批完整保鲜时长，向下取整、正余量至少 1%」用字面量写出，
/// 完整保鲜时长取 data/config.v0.6.json 的物品配置值（生肉 720、草药 4320、野果 1440 分钟），配方数值同发布配置（肉干 生肉1＋盐1、果干 野果2→果干1、远行硬饼 谷物2＋辅料盐1→2 份、60 受热分钟）。
/// </summary>
public class B58MutationGapTests : TestBase
{
    protected override bool NoEnemyApproach => true;

    private const string Here = "camp";
    private const string Lin = "npc_lin_zhao";

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static string NewOut => SourceText.Contract("b58-q1020-q1027-freshness-display.json")["snippets"]!["newOutputPreview"]!.ToString();

    private static string AsSchema(GameState s, string version)
    {
        var o = JObject.Parse(SaveSerializer.Serialize(s));
        o["SchemaVersion"] = version;
        return o.ToString();
    }

    /// <summary>直接造一份实例（不经合堆），用于摆起点。</summary>
    private static ItemInstance Put(GameState s, string item, string owner, int count = 1)
    {
        var i = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = item, Count = count, Owner = owner };
        s.Items.Add(i);
        return i;
    }

    private GameState Rack()
    {
        var s = New();
        E.DebugBuildAllWorkshops(s);
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        s.Items.RemoveAll(i => i.ItemId is "berry" or "raw_meat" or "salt" or "dried_berries" or "dried_meat");
        return s;
    }

    // ───────────── Q1021 整卡冻结：多批同卡副标沿原正面批次 ─────────────

    /// <summary>
    /// S06／S14 Q1021「整个材料批次或整张卡均处于…保鲜冻结时，副标…写“新鲜度{n}%”…多批同卡副标沿原正面批次显示」：
    /// 原正面批次＝卡上第一份未预留的批次（ItemShelf 原 head 取法）。5 份草药被包扎生产预留并冻结（R 600／4320＝13%），
    /// 另一份未预留的冻结草药（R 2160／4320＝50%）排在后面——副标写未预留那批的「新鲜度50%」，不写预留批的 13%。
    /// </summary>
    [Test]
    public void Q1021_WholeFrozenCard_FrontIsFirstUnreservedBatch()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "cloth" or "herb" or "bandage");
        E.DebugGive(s, "cloth", 5);
        foreach (var i in E.CreateItems(s, "herb", 5, ItemInstance.Carried)) i.ExpiresAt = s.GameMinute + 600;
        Start(s, ActionRequest.Craft("bandage", batchCount: 5));
        var reserved = s.Items.Where(i => i.Owner == ItemInstance.Carried && i.ItemId == "herb").ToList();
        Assert.That(reserved.Select(i => (i.ReservedBy != null, i.ShelfPausedMinutes)), Is.All.EqualTo((true, (int?)600)), "起点：5 份全被生产预留并冻结");
        var free = Put(s, "herb", ItemInstance.Carried);
        free.ShelfPausedMinutes = 2160;   // 起点：一份未预留的冻结批（晾制位口径：截止暂空、只有 R）
        free.ShelfFullMinutes = 4320;
        var card = reserved.Concat(new[] { free }).ToList();
        Assert.That(card, Has.Count.EqualTo(2), "起点：预留批在前、未预留批在后");
        Assert.That(CardStates.PausedCardLine(E, s, card), Is.EqualTo("新鲜度50%"));
    }

    // ───────────── Q1026 无保质机制省去保质段（同伴小片、喂食来源行） ─────────────

    /// <summary>
    /// S14 Q800 同伴小片「{姓名}×{n} · {保质}」＋S06／S14 Q1026「无保质机制的物品省去新鲜度」：肉干预览里盐只在林昭身上，同伴小片只写「林昭×1」、不留「 · 」；
    /// 配对：地面生肉（剩 360／720）写「地面生肉×1（新鲜度50%）」。
    /// </summary>
    [Test]
    public void Q1026_DryingCompanionChip_NonPerishableOmitsSegment()
    {
        var s = Rack();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        Assert.That(E.CompanionSuppliers(s), Does.Contain(Lin), "起点：林昭同行");
        s.Items.RemoveAll(i => i.ItemId is "raw_meat" or "salt");
        var meat = E.CreateItems(s, "raw_meat", 1, s.Ground).Single();
        meat.ExpiresAt = s.GameMinute + 360;
        Put(s, "salt", ItemInstance.CarriedOwner(Lin));
        var o = E.DryingPreview(s, "dry_meat", null, true);
        Assert.That((o.CompanionShown, o.Ok), Is.EqualTo((true, true)), o.Reason);
        Assert.That(o.Sources, Has.Count.EqualTo(2));
        Assert.That(o.Sources, Is.EquivalentTo(new[] { "地面生肉×1（新鲜度50%）", $"{E.ActorDisplayName(s, Lin)}×1" }));
    }

    /// <summary>
    /// S06／S14 Q1027（合同 feeding sourceRows.food「…批次#{实例号}{截止段}」、b58 snippets.freshness）＋Q1026：无保质机制的罐头来源行省去截止段，
    /// 选中行为「你的随身物品 · 罐头×1」；配对（有保质时接「 · 新鲜度75%」）见 B29FeedTests.A08_FullPreview_LabelsAndStats_FoodWithExpiry。
    /// </summary>
    [Test]
    public void Q1026_FeedRow_NonPerishableFood_NoExpirySegment()
    {
        var s = New();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        s.GameMinute = At(1, 10, 0);
        E.DebugRecruit(s, Lin);
        s.Actors[Lin].Stats.Satiety = 40;
        s.Items.RemoveAll(i => i.ItemId == "canned_food");
        var can = E.CreateItems(s, "canned_food", 1, ItemInstance.Carried).Single();
        var d = FeedDraft.From(E.FeedEntry(s, can.InstanceId)!);
        d.TargetActorId = Lin;
        d.SourceCleared = false;
        var v = E.FeedPanel(s, d);
        Assert.That(v.Selected!.Text, Is.EqualTo("你的随身物品 · 罐头×1"));
    }

    // ───────────── 晾制位内容、预估、完成日志 ─────────────

    /// <summary>
    /// S06 Q1000／Q1026「已转换的腐败物沿原样式」（Q767、Q868 处理结果：晾制工位原料行「腐败物×1（已腐败）」括注未改）：旧档未受保护的生肉在晾制位里到期，
    /// 当次转为腐败物，位内内容写「腐败物×1（已腐败）」；同位的盐无保质机制，只写「盐×1」（Q1026）。
    /// </summary>
    [Test]
    public void Q1026_DryingSlotContents_SpoiledMatterKeepsOldTag_SaltNoSuffix()
    {
        var s = Rack();
        var meat = E.CreateItems(s, "raw_meat", 1, ItemInstance.Carried).Single();
        meat.ExpiresAt = s.GameMinute + 600;
        E.CreateItems(s, "salt", 1, s.Ground);
        Ok(E.StartDrying(s, "dry_meat"));
        var inSlot = E.DryingContents(s, s.Ground, 0).Single(i => i.ItemId == "raw_meat");
        inSlot.ShelfPausedMinutes = null;   // 起点：旧档未受保护的在制原料（同 B50aTests.Q713 旧档造法）
        inSlot.ExpiresAt = s.GameMinute + 10;
        AdvanceTo(s, s.GameMinute + 30);
        var items = E.DryingContents(s, s.Ground, 0);
        Assert.That(items.Select(i => i.ItemId), Is.EquivalentTo(new[] { GameEngine.SpoiledMatterId, "salt" }), "起点：生肉当次转为腐败物，留在这一位");
        var contents = E.DryingSlotViews(s)[0].Contents;
        Assert.That(contents, Has.Count.EqualTo(2));
        Assert.That(contents, Is.EquivalentTo(new[] { "腐败物×1（已腐败）", "盐×1" }));
    }

    /// <summary>
    /// S06／S14 Q1023 选 B（合同 snippets.newOutputPreview）：果干预估写「果干×1（完成时新鲜度100%）」；
    /// 晾好后的完成日志按真实成品写「果干×1（新鲜度100%）晾好了」（Q1023「真实成功生成的成品…即100%」、Q1000 括注）。
    /// </summary>
    [Test]
    public void Q1023_DryingPreviewExact_And_DoneLogNewProduct100()
    {
        var s = Rack();
        Assert.That(E.DryingPreview(s, "dry_berries").OutputText, Is.EqualTo("果干×1" + NewOut));
        E.CreateItems(s, "berry", 2, ItemInstance.Carried);
        Ok(E.StartDrying(s, "dry_berries"));
        var n0 = s.Log.Count;
        AdvanceTo(s, s.GameMinute + 120);
        var done = s.Log.Skip(n0).Select(l => l.Text).Where(t => t.Contains("晾好了")).ToList();
        Assert.That(done, Has.Count.EqualTo(1), "起点：晾好一次");
        Assert.That(done[0], Does.Contain("晾制架工位1：果干×1（新鲜度100%）晾好了，留在这一位"));
    }

    /// <summary>
    /// S06／S14 Q1023（「确会生成新的有保质机制成品时」才写「（完成时新鲜度100%）」）＋Q1026（无保质机制省去）：
    /// 改配置让果干、远行硬饼没有保质，晾制与锅食谱预估只写「果干×1」「远行硬饼×2」；配对：发布配置下锅食谱写「远行硬饼×2（完成时新鲜度100%）」。
    /// </summary>
    [Test]
    public void Q1023_Q1026_OutputPreview_NonPerishableOutput_NoNote()
    {
        var s = Rack();
        var pot = First(s, "pot");
        Assert.That(E.PotRecipeOptions(s, pot).Single(o => o.ProcessId == "pot_hardtack").OutputText, Is.EqualTo("远行硬饼×2" + NewOut));

        var cfg = LoadConfig();
        cfg.Items.Single(i => i.Id == "dried_berries").ShelfLifeMinutes = null;
        cfg.Items.Single(i => i.Id == "hardtack").ShelfLifeMinutes = null;
        E = new GameEngine(cfg);
        var t = Rack();
        Assert.That(E.DryingPreview(t, "dry_berries").OutputText, Is.EqualTo("果干×1"));
        Assert.That(E.PotRecipeOptions(t, First(t, "pot")).Single(o => o.ProcessId == "pot_hardtack").OutputText, Is.EqualTo("远行硬饼×2"));
    }

    /// <summary>
    /// S06／S14 Q1023「制作…确会生成新的有保质机制成品时…改用“（完成时新鲜度100%）”」：改配置让远征口粮棒配方另出一份木材（无保质），
    /// 仍确会生成有保质的口粮棒，预估照写一次；配对：口粮棒也改成无保质后不写。
    /// </summary>
    [Test]
    public void Q1023_SupplyPreview_AnyPerishableOutput_WritesNoteOnce()
    {
        var cfg = LoadConfig();
        cfg.Recipes.Single(r => r.Id == "ex_expedition_bar").Outputs["wood"] = 1;
        E = new GameEngine(cfg);
        var s = SupplyFor("dried_meat", "dried_berries");
        Assert.That(E.Preview(s, ActionRequest.Craft("ex_expedition_bar")).Notes, Has.Exactly(1).EqualTo(NewOut));

        var cfg2 = LoadConfig();
        cfg2.Recipes.Single(r => r.Id == "ex_expedition_bar").Outputs["wood"] = 1;
        cfg2.Items.Single(i => i.Id == "expedition_bar").ShelfLifeMinutes = null;
        E = new GameEngine(cfg2);
        var t = SupplyFor("dried_meat", "dried_berries");
        Assert.That(E.Preview(t, ActionRequest.Craft("ex_expedition_bar")).Notes, Has.None.EqualTo(NewOut));
    }

    private GameState SupplyFor(params string[] ids)
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        E.DebugBuildAllWorkshops(s);
        foreach (var k in new[] { "crafting", "medicine", "cooking" }) s.Skills[k].Level = 5;
        s.Items.RemoveAll(i => ids.Contains(i.ItemId));
        foreach (var id in ids) E.CreateItems(s, id, 1, s.Ground);
        return s;
    }

    // ───────────── Q1039 锅食谱熄火状态 ─────────────

    /// <summary>
    /// S11／S14 Q1039 选 B（撤「 · 受热保护中」，烹饪中、暂停与进度由工位状态表达）：远行硬饼受热 30 分钟后火堆熄灭，
    /// 锅内食材状态为「火堆未燃烧 · 远行硬饼烘制暂停 30/60分钟」（B16 原句式，需 60 有效受热分钟），不接受热保护标记。
    /// </summary>
    [Test]
    public void Q1039_PotRecipe_FireOut_StatusPausedWithoutProtectTag()
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        s.Items.RemoveAll(i => i.ItemId is "grain" or "salt" or "raw_meat" or "clean_water" or "dirty_water");
        var pot = s.Items.First(i => i.ItemId == "pot");
        E.DebugGive(s, "clean_water", 10, Here);
        Ok(E.DoInstant(s, InstantRequest.FillPot(First(s, "clean_water", Here).InstanceId, pot.InstanceId, 10)));
        if (pot.IsCarried) Ok(E.DoInstant(s, InstantRequest.Drop(pot.InstanceId, 1)));
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var f = s.Locations[Here].Facility;
        f.FireLit = true;
        f.FuelMinutes = 240;
        E.CreateItems(s, "grain", 2, Here);
        E.CreateItems(s, "salt", 1, Here);
        Ok(E.DoInstant(s, InstantRequest.LoadPotRecipe("pot_hardtack", pot.InstanceId)));
        var grain = E.PotFood(s, pot.InstanceId).First();
        AdvanceTo(s, s.GameMinute + 30);
        Assert.That(E.ContentStatus(s, grain), Is.EqualTo("远行硬饼烘制中 受热30/60分钟"), "起点：燃烧中受热 30 分钟");
        f.FireLit = false;
        Assert.That(E.ContentStatus(s, grain), Is.EqualTo("火堆未燃烧 · 远行硬饼烘制暂停 30/60分钟"));
    }

    // ───────────── Q1000 分母可信 ─────────────

    /// <summary>
    /// S06 Q1000「分母可信且还未耗尽时，已下降的比例…」：完整保鲜时长为 0 不是可信分母，不显示百分比（开发记录 B58.4 偏差 2「基准不明不显示」）；
    /// 配对：同一份野果完整时长 1440 时剩 1080 写「新鲜度75%」。
    /// </summary>
    [Test]
    public void Q1000_ZeroFullShelf_NoPercent()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "berry");
        var berry = E.CreateItems(s, "berry", 1, ItemInstance.Carried).Single();
        berry.ExpiresAt = s.GameMinute + 1080;
        Assert.That(GameEngine.FreshnessLine(s, berry), Is.EqualTo("新鲜度75%"), "配对：可信分母 1440");
        berry.ShelfFullMinutes = 0;   // 起点：不可信的完整时长（坏数据）
        Assert.That(GameEngine.FreshnessLine(s, berry), Is.Null);
    }

    // ───────────── 存档 61 → 62 ─────────────

    /// <summary>
    /// 开发记录 B58.5 第 1 条「已有 ShelfFullMinutes 的…既无 E 又无 R 的实例跳过」：已有完整时长 1200 的野果不按配置 1440 改写（剩 1080 → 1080／1200＝90%）；
    /// 既无截止又无冻结 R 的野果不补完整时长。配对：同档里只有截止、没有完整时长的野果补成配置 1440（剩 1080 → 75%）。
    /// </summary>
    [Test]
    public void Migrate61To62_KeepsExistingFull_SkipsNoExpiryNoPause()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "berry");
        var t0 = s.GameMinute;
        var kept = Put(s, "berry", ItemInstance.Carried, 2);
        kept.ExpiresAt = t0 + 1080;
        kept.ShelfFullMinutes = 1200;   // 起点：已有完整时长（与配置不同）
        var filled = Put(s, "berry", s.Ground, 1);
        filled.ExpiresAt = t0 + 1080;   // 起点：只有截止
        var bare = Put(s, "berry", s.Ground, 3);   // 起点：既无截止又无冻结的野果（截止不同，不与上一份合堆）

        var m = SaveSerializer.Deserialize(AsSchema(s, "61"), Cfg);
        ItemInstance Of(ItemInstance i) => m.Items.Single(x => x.InstanceId == i.InstanceId);
        Assert.That(m.SchemaVersion, Is.EqualTo("65"));   // B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That((Of(kept).ShelfFullMinutes, GameEngine.FreshnessLine(m, Of(kept))), Is.EqualTo(((int?)1200, "新鲜度90%")));
        Assert.That((Of(filled).ShelfFullMinutes, GameEngine.FreshnessLine(m, Of(filled))), Is.EqualTo(((int?)1440, "新鲜度75%")));
        Assert.That(Of(bare).ShelfFullMinutes, Is.Null);
    }
}
