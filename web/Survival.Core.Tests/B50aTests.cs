using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 批次 B50a「保质、腐败来源与晾制」（开发记录 B50a）：S06／S11／S14 文首「2026-11-15 BM5b2 Q666—Q671」与「2026-11-15 Q711—Q719」的 B50a 部分
/// （Q666、Q667、Q669、Q671、Q711—Q715；Q668 由 Q712 取代）。正式句见《重墨 V2 开工裁定与界面逐字稿》同两节；网页壳接线以源码检查。
/// 柜子数量操作（Q670、Q716—Q719）与地面／容器牌组（Q717）属 B50b，不在这里。
/// </summary>
public class B50aTests : TestBase
{
    protected override bool NoEnemyApproach => true;

    private const string Rot = GameEngine.SpoiledMatterId;

    private static string Web(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "Survival.Web" }.Concat(parts).ToArray()));

    private List<ItemInstance> Make(GameState s, string itemId, int count, string owner, int? expires = null)
    {
        var made = E.CreateItems(s, itemId, count, owner);
        if (expires.HasValue) foreach (var i in made) i.ExpiresAt = expires;
        return made;
    }

    /// <summary>空闲等待到指定分钟（按 5 分钟段推进）。</summary>
    private void WaitUntil(GameState s, int minute)
    {
        while (s.GameMinute < minute)
        {
            if (s.Main == null) Start(s, ActionRequest.Wait(30));
            E.Advance(s);
        }
        if (s.Main?.Type == ActionType.Wait) E.Cancel(s);
    }

    /// <summary>全局来源账：原物 ID → 全部腐败物上的已知份数合计。</summary>
    private static Dictionary<string, int> Ledger(GameState s) =>
        s.Items.Where(i => i.SpoiledOrigins != null).SelectMany(i => i.SpoiledOrigins!)
            .GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));

    private static void AssertLedgerValid(GameState s)
    {
        foreach (var i in s.Items.Where(i => i.SpoiledOrigins != null))
        {
            Assert.That(i.ItemId, Is.EqualTo(Rot), "只有腐败物带来源账");
            Assert.That(i.SpoiledOrigins!.Values.All(v => v > 0), Is.True, "账内份数为正");
            Assert.That(i.SpoiledOrigins!.Values.Sum(), Is.LessThanOrEqualTo(i.Count), $"#{i.InstanceId} 已知份数不超过总份数");
        }
    }

    private static InstantRequest Rq(InstantRequest r, string id) { r.RequestId = id; return r; }

    private static string AsSchema(GameState s, string version, Action<JObject>? edit = null)
    {
        var o = JObject.Parse(SaveSerializer.Serialize(s));
        o["SchemaVersion"] = version;
        edit?.Invoke(o);
        return o.ToString();
    }

    // ───────────── M946 存档 53 骨架 ─────────────

    [Test]
    public void M946_Schema53_CloneDeepCopiesLedger_StopReasonField()
    {
        Assert.That(GameState.CurrentSchema, Is.EqualTo("65"));   // B56 改期望：存档升 58（57→58 水卡与锅水每份100毫升、份数×5，SaveMigrator.From57To58；S10 文首 B53a Q929）：原 "57"；B59b 改期望：存档升 59（58→59 晾制留位原料与烹饪中原料冻结保鲜，SaveMigrator.From58To59；S11 §Q769、§Q1036）：原 "58"；B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        var i = new ItemInstance { ItemId = Rot, Count = 3, SpoiledOrigins = new Dictionary<string, int> { ["raw_meat"] = 1, ["cooked_meat"] = 2 } };
        var c = i.Clone();
        c.SpoiledOrigins!["raw_meat"] = 9;
        Assert.That(i.SpoiledOrigins!["raw_meat"], Is.EqualTo(1), "Clone 深拷来源账");
        var b = new DryingSlot { StopReason = DryingSlot.StopMissing };
        Assert.That(b.Clone().StopReason, Is.EqualTo("missing"));
    }

    /// <summary>Q711-A03／Q763（待定，按现状）：52 档的腐败物只有单一 SpoiledFrom，迁移不建来源账、不拆堆、不改重量；SpoiledFrom 原样保留。</summary>
    [Test]
    public void M946_Migrate52_OldSpoiledFromNotTrusted_Kept()
    {
        var s = New();
        Make(s, "raw_meat", 2, "camp", s.GameMinute + 5);
        WaitUntil(s, s.GameMinute + 5);
        var rot = s.Items.Single(i => i.ItemId == Rot && i.Owner == "camp");
        var json = AsSchema(s, "52", o =>
        {
            foreach (var it in o["Items"]!) ((JObject)it).Remove("SpoiledOrigins");
        });
        var t = SaveSerializer.Deserialize(json, Cfg);
        Assert.That(t.SchemaVersion, Is.EqualTo("65"));   // B56 改期望：存档升 58（57→58 水卡与锅水每份100毫升、份数×5，SaveMigrator.From57To58；S10 文首 B53a Q929）：原 "57"；B59b 改期望：存档升 59（58→59 晾制留位原料与烹饪中原料冻结保鲜，SaveMigrator.From58To59；S11 §Q769、§Q1036）：原 "58"；B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        var r = t.Items.Single(i => i.InstanceId == rot.InstanceId);
        Assert.That((r.SpoiledFrom, r.SpoiledOrigins, r.Count, r.SpoiledUnitGrams), Is.EqualTo(("raw_meat", (Dictionary<string, int>?)null, 2, rot.SpoiledUnitGrams)));
        Assert.That(t.Log.Count, Is.EqualTo(s.Log.Count), "静默迁移，不写说明（Q714）");
    }
    // ───────────── M947 来源账守恒（Q711-A01／A02） ─────────────

    /// <summary>Q711-A01：同克重／上限的生肉1、熟肉2腐败后合为腐败物3（不因原物分堆），来源账生肉1、熟肉2；重量与根卡不变。</summary>
    [Test]
    public void Q711_A01_MixedOriginsMergeIntoOneStack_LedgerPerOrigin()
    {
        var s = New();
        s.Items.RemoveAll(i => i.IsCarried);
        var due = s.GameMinute + 5;
        Make(s, "raw_meat", 1, ItemInstance.Carried, due);
        Make(s, "cooked_meat", 2, ItemInstance.Carried, due);
        var grams = E.CarriedGrams(s);
        Assert.That(E.RootCardCount(s), Is.EqualTo(2));
        WaitUntil(s, due);
        var rot = s.Items.Where(i => i.IsCarried && i.ItemId == Rot).ToList();
        Assert.That(rot, Has.Count.EqualTo(1), "同一真实堆");
        Assert.That(rot[0].Count, Is.EqualTo(3));
        Assert.That(rot[0].SpoiledOrigins, Is.EquivalentTo(new Dictionary<string, int> { ["raw_meat"] = 1, ["cooked_meat"] = 2 }));
        Assert.That(E.KnownOrigins(rot), Is.EqualTo(new List<(string, int)> { ("cooked_meat", 2), ("raw_meat", 1) }), "按原物 ID 升序");
        Assert.That(E.CarriedGrams(s), Is.EqualTo(grams), "每份克重不变");
        Assert.That(E.RootCardCount(s), Is.EqualTo(1), "合成一张根卡");
        AssertLedgerValid(s);
    }

    /// <summary>
    /// Q711-A02：混堆部分转移（拾取／放下）、满堆拆分、Normalize、柜子存取、移入锅后，来源账随实物分配，已知≤份数、全局守恒；
    /// 拆分按原物 ID 升序先分已知再分未知，不向子堆复制整表；重复请求不增物或来源。
    /// </summary>
    [Test]
    public void Q711_A02_LedgerConservedAcrossSplitMergeNormalizeCabinetPot()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == "camp" || i.IsCarried);
        var due = s.GameMinute + 5;
        Make(s, "raw_meat", 1, "camp", due);
        Make(s, "cooked_meat", 2, "camp", due);
        Make(s, "boiled_meat", 3, "camp", due);
        WaitUntil(s, due);
        var heap = s.Items.Single(i => i.Owner == "camp" && i.ItemId == Rot);
        Assert.That(heap.Count, Is.EqualTo(6));
        var before = Ledger(s);
        Assert.That(before, Is.EquivalentTo(new Dictionary<string, int> { ["raw_meat"] = 1, ["cooked_meat"] = 2, ["boiled_meat"] = 3 }));
        // 拾取 2 份：按原物 ID 升序先分已知（boiled_meat 在前）
        var r = E.DoInstant(s, Rq(InstantRequest.Pickup(heap.InstanceId, 2), "rq-pick"));
        Assert.That(r.Ok, Is.True, r.Reason);
        var picked = s.Items.Single(i => i.IsCarried && i.ItemId == Rot);
        Assert.That(picked.SpoiledOrigins, Is.EquivalentTo(new Dictionary<string, int> { ["boiled_meat"] = 2 }), "子堆只拿本次份额");
        Assert.That(E.DoInstant(s, Rq(InstantRequest.Pickup(heap.InstanceId, 2), "rq-pick")).Ok, Is.True, "重复请求");
        Assert.That(s.Items.Where(i => i.ItemId == Rot).Sum(i => i.Count), Is.EqualTo(6), "重复请求不增物");
        Assert.That(Ledger(s), Is.EquivalentTo(before));
        AssertLedgerValid(s);
        // 放回 1 份再合堆（Normalize 汇总、按堆序再分）
        Assert.That(E.DoInstant(s, InstantRequest.Drop(picked.InstanceId, 1)).Ok, Is.True);
        Assert.That(Ledger(s), Is.EquivalentTo(before));
        AssertLedgerValid(s);
        // 未知份：手工让一堆含 2 份未知，拆分时已知先分完才分未知
        var u = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = Rot, Count = 3, Owner = "camp", SpoiledFrom = "raw_meat", SpoiledUnitGrams = 300, SpoiledStackMax = 20, SpoiledOrigins = new Dictionary<string, int> { ["raw_meat"] = 1 } };
        s.Items.Add(u);
        E.CreateItems(s, "stone", 1, "camp");   // 触发当地 Normalize：同键合堆，账汇总
        var merged = s.Items.Where(i => i.Owner == "camp" && i.ItemId == Rot).ToList();
        Assert.That(merged.Sum(i => i.Count), Is.EqualTo(8));
        Assert.That(merged.Sum(GameEngine.KnownOriginCount), Is.EqualTo(6), "未知 2 份不显示也不补");
        AssertLedgerValid(s);
        var total = Ledger(s);
        // 满堆拆分：上限 20 的堆超额时 Normalize 拆成新堆，账按堆分、不复制
        var big = merged[0];
        big.Count += 15;   // 视作又并进了 15 份未知
        E.CreateItems(s, "stone", 1, "camp");
        var stacks = s.Items.Where(i => i.Owner == "camp" && i.ItemId == Rot).OrderBy(i => i.InstanceId).ToList();
        Assert.That(stacks.Select(i => i.Count), Is.EqualTo(new[] { 20, 3 }));
        Assert.That(Ledger(s), Is.EquivalentTo(total), "满堆拆分不倍增来源");
        Assert.That(GameEngine.KnownOriginCount(stacks[0]), Is.EqualTo(6), "按堆序先分已知");
        AssertLedgerValid(s);
    }

    /// <summary>Q711-A02：柜子存取（部分份数拆堆）、锅内食材腐败后取出合堆、SplitOff 与存档往返，全局来源守恒。</summary>
    [Test]
    public void Q711_A02_CabinetAndPotAndSplitOffConserve()
    {
        var s = New();
        s.Progress.Flags.Add("hub_registered");
        E.DebugSetProgress(s, "camp", 100);
        s.Skills["crafting"].Level = Math.Max(1, s.Skills["crafting"].Level);
        foreach (var (id, n) in new[] { ("wood", 8), ("fiber", 6), ("cloth", 2), ("stone", 4) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("safehouse_base", null, null, 1));
        Run(s);
        Assert.That(E.EnterSafehouse(s).Ok, Is.True);
        s.Items.RemoveAll(i => i.IsCarried);
        var heap = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = Rot, Count = 5, Owner = ItemInstance.Carried, SpoiledFrom = "berry", SpoiledUnitGrams = 200, SpoiledStackMax = 20, SpoiledOrigins = new Dictionary<string, int> { ["berry"] = 2, ["dried_meat"] = 2 } };
        s.Items.Add(heap);
        var before = Ledger(s);
        var part = E.SplitOff(s, heap, 3);
        Assert.That(part.SpoiledOrigins, Is.EquivalentTo(new Dictionary<string, int> { ["berry"] = 2, ["dried_meat"] = 1 }), "按原物 ID 升序先分已知");
        Assert.That(heap.SpoiledOrigins, Is.EquivalentTo(new Dictionary<string, int> { ["dried_meat"] = 1 }), "留堆减同量（另 1 份未知）");
        Assert.That(Ledger(s), Is.EquivalentTo(before));
        s.Items.Remove(part);
        heap.Count += 3;
        heap.SpoiledOrigins = new Dictionary<string, int> { ["berry"] = 2, ["dried_meat"] = 2 };
        // 柜子存 3 取 1
        Assert.That(E.DoInstant(s, InstantRequest.StoreCabinet(heap.InstanceId, 3)).Ok, Is.True);
        var cab = E.CabinetItems(s, "camp").Single(i => i.ItemId == Rot);
        Assert.That(cab.SpoiledOrigins, Is.EquivalentTo(new Dictionary<string, int> { ["berry"] = 2, ["dried_meat"] = 1 }));
        Assert.That(E.DoInstant(s, InstantRequest.TakeCabinet(cab.InstanceId, 1)).Ok, Is.True);
        Assert.That(Ledger(s), Is.EquivalentTo(before));
        AssertLedgerValid(s);
        // 存档往返保留来源账
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(Ledger(t), Is.EquivalentTo(before));
    }

    /// <summary>Q711-A02：锅内食材（逐份）到期转成腐败物×1 带账，取出到地面与地面已有腐败物合堆，账合计。</summary>
    [Test]
    public void Q711_A02_PotFoodSpoilsThenTakeOutMergesLedger()
    {
        var s = New();
        var pot = s.Items.First(i => i.ItemId == "pot");
        E.DebugGive(s, "clean_water", 10, "camp");   // B56：每份100毫升，×5 保持原 1000 毫升
        Assert.That(E.DoInstant(s, InstantRequest.FillPot(s.Items.First(i => i.ItemId == "clean_water" && i.Owner == "camp").InstanceId, pot.InstanceId, 10)).Ok, Is.True);
        Assert.That(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)).Ok, Is.True);
        var root = Make(s, "raw_root", 1, "camp").Single();
        Assert.That(E.DoInstant(s, InstantRequest.PutFoodInPot(root.InstanceId, pot.InstanceId, 1)).Ok, Is.True);
        var inPot = E.PotFood(s, pot.InstanceId).Single();
        inPot.ExpiresAt = s.GameMinute + 5;
        Make(s, "berry", 2, "camp", s.GameMinute + 5);
        WaitUntil(s, s.GameMinute + 5);
        var rotInPot = E.PotFood(s, pot.InstanceId).Single();
        Assert.That((rotInPot.ItemId, rotInPot.SpoiledOrigins!["raw_root"]), Is.EqualTo((Rot, 1)), "锅里未受热的食材到期，逐份转换带账");
        Assert.That(E.DoInstant(s, InstantRequest.TakeOut(rotInPot.InstanceId, "camp")).Ok, Is.True);
        var ground = s.Items.Where(i => i.Owner == "camp" && i.ItemId == Rot && i.SpoiledUnitGrams == 300).ToList();
        Assert.That(ground.Sum(i => i.Count), Is.EqualTo(1));
        Assert.That(Ledger(s), Is.EquivalentTo(new Dictionary<string, int> { ["raw_root"] = 1, ["berry"] = 2 }));
        AssertLedgerValid(s);
    }

    // ───────────── M948 来源与物理明细（Q711-A03、Q669-A01／A02） ─────────────

    private ItemInstance Rotten(GameState s, string owner, int count, int grams, int cap, Dictionary<string, int>? origins, string from = "raw_meat")
    {
        var i = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = Rot, Count = count, Owner = owner, SpoiledFrom = from, SpoiledUnitGrams = grams, SpoiledStackMax = cap, SpoiledOrigins = origins };
        s.Items.Add(i);
        return i;
    }

    /// <summary>Q711-A03：旧档无账的混堆不猜、不拆，与新已知来源合堆后只显示可信部分；完全无已知项不显示来源标题；总份数／克重仍真值。</summary>
    [Test]
    public void Q711_A03_UnknownHidden_PartialKnownOnly_NoTitleWhenNone()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == "camp" && !E.IsPot(i));
        var old = Rotten(s, "camp", 4, 300, 20, null);
        Assert.That(E.OriginListText(new[] { old }), Is.Null, "无已知项整段隐藏，不写未知、不写原物来源未记录");
        Assert.That(E.OriginEntries(new[] { old }), Is.Empty);
        Make(s, "cooked_meat", 1, "camp", s.GameMinute + 5);
        WaitUntil(s, s.GameMinute + 5);
        var heap = s.Items.Where(i => i.Owner == "camp" && i.ItemId == Rot).ToList();
        Assert.That(heap.Sum(i => i.Count), Is.EqualTo(5), "新旧合堆");
        Assert.That(E.OriginListText(heap), Is.EqualTo($"来源：{E.ItemName("cooked_meat")}×1"), "只列可信部分，不按比例补未知");
        Assert.That(heap.Sum(i => E.ItemGrams(s, i)), Is.EqualTo(1500), "原克重真值");
        Assert.That(heap.Single().SpoiledFrom, Is.EqualTo("raw_meat"), "业务字段照旧（SpoiledFrom 不被来源账替代）");
    }

    /// <summary>Q711：已知来源清单同原物合计、按原物 ID 升序、顿号连接；只算所指这组自身的账。</summary>
    [Test]
    public void Q711_OriginList_OrderedMergedScopedToGivenItems()
    {
        var s = New();
        var a = Rotten(s, "camp", 3, 300, 20, new Dictionary<string, int> { ["raw_meat"] = 1, ["cooked_meat"] = 2 });
        var b = Rotten(s, "w01", 2, 300, 20, new Dictionary<string, int> { ["raw_meat"] = 2 });
        Assert.That(E.OriginEntries(new[] { a }), Is.EqualTo(new[] { $"{E.ItemName("cooked_meat")}×2", $"{E.ItemName("raw_meat")}×1" }));
        Assert.That(E.OriginListText(new[] { a, b }), Is.EqualTo($"来源：{E.ItemName("cooked_meat")}×2、{E.ItemName("raw_meat")}×3"));
        Assert.That(E.OriginListText(new[] { b }), Is.EqualTo($"来源：{E.ItemName("raw_meat")}×2"), "不把邻卡来源算进来");
    }

    /// <summary>
    /// Q669-A01：不同原物腐败物视觉归一张卡，明细按「×{总份数} · 每份{重量}公斤」写，不再一处已腐败一处不会腐败；
    /// 同每份克重不同继承上限才附「每堆最多{上限}份」；真实分堆／重量／五卡不被配置占位 1 克／2 份影响。
    /// </summary>
    [Test]
    public void Q669_A01_PhysicalDetail_CapOnlyWhenNeeded_WeightFromInstance()
    {
        var s = New();
        s.Items.RemoveAll(i => i.IsCarried);
        Rotten(s, ItemInstance.Carried, 2, 250, 10, new Dictionary<string, int> { ["grain_cake"] = 2 }, "grain_cake");
        Rotten(s, ItemInstance.Carried, 3, 250, 20, new Dictionary<string, int> { ["expedition_bar"] = 3 }, "expedition_bar");
        Rotten(s, ItemInstance.Carried, 1, 300, 20, new Dictionary<string, int> { ["raw_meat"] = 1 });
        var batches = E.BatchesOf(s, ItemInstance.Carried, Rot);
        Assert.That(batches, Has.Count.EqualTo(3), "按每份克重与继承上限真实分批");
        var texts = batches.Select(b => E.SpoiledPhysicalText(b.Stacks, E.NeedsStackCapNote(batches, b))).ToList();
        Assert.That(texts, Is.EquivalentTo(new[] { "×2 · 每份0.25公斤 · 每堆最多10份", "×3 · 每份0.25公斤 · 每堆最多20份", "×1 · 每份0.30公斤" }));
        Assert.That(E.CarriedGrams(s), Is.EqualTo(2 * 250 + 3 * 250 + 300), "按实例每份克重");
        Assert.That(E.RootCardCount(s), Is.EqualTo(3), "不同克重／上限不真合堆");
        Assert.That(E.Item(Rot).WeightGrams, Is.EqualTo(1), "配置占位值仍在、不参与计算");
    }

    /// <summary>Q669-A02（来源兜底按 Q711 取代）：重开存档、转移后来源元数据保留，不恢复成原食品。</summary>
    [Test]
    public void Q669_A02_MetadataKeptThroughReloadAndTransfer_NotRestored()
    {
        var s = New();
        s.Items.RemoveAll(i => i.IsCarried);
        var r = Rotten(s, "camp", 2, 300, 20, new Dictionary<string, int> { ["raw_meat"] = 2 });
        Assert.That(E.DoInstant(s, InstantRequest.Pickup(r.InstanceId, 1)).Ok, Is.True);
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        var carried = t.Items.Single(i => i.IsCarried && i.ItemId == Rot);
        Assert.That((carried.SpoiledFrom, carried.SpoiledUnitGrams, carried.SpoiledStackMax, carried.SpoiledOrigins!["raw_meat"]), Is.EqualTo(("raw_meat", (int?)300, (int?)20, 1)));
        Assert.That(t.Items.Count(i => i.ItemId == "raw_meat" && (i.IsCarried || i.Owner == "camp")), Is.EqualTo(0), "不恢复成原食品");
        Assert.That(E.OriginListText(t.Items.Where(i => i.ItemId == Rot)), Is.EqualTo($"来源：{E.ItemName("raw_meat")}×2"));
    }

    /// <summary>来源账存档校验：已知合计超过总份数、非腐败物带账、非正份数的整张账作废（不显示、不补），实物不变。</summary>
    [Test]
    public void Q711_SaveCheck_InvalidLedgerDropped_ValidKept()
    {
        var s = New();
        var bad = Rotten(s, "camp", 2, 300, 20, new Dictionary<string, int> { ["raw_meat"] = 3 });
        var ok = Rotten(s, "w01", 2, 200, 20, new Dictionary<string, int> { ["berry"] = 1 }, "berry");
        var stone = E.CreateItems(s, "stone", 1, "w02").Single();
        stone.SpoiledOrigins = new Dictionary<string, int> { ["raw_meat"] = 1 };
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(t.Items.Single(i => i.InstanceId == bad.InstanceId).SpoiledOrigins, Is.Null);
        Assert.That(t.Items.Single(i => i.InstanceId == bad.InstanceId).Count, Is.EqualTo(2));
        Assert.That(t.Items.Single(i => i.InstanceId == ok.InstanceId).SpoiledOrigins!["berry"], Is.EqualTo(1));
        Assert.That(t.Items.Single(i => i.InstanceId == stone.InstanceId).SpoiledOrigins, Is.Null);
    }

    // ───────────── M949 全部晾制暂停保质（Q666-A01—A04、Q714-A01） ─────────────

    private GameState Rack()
    {
        var s = New();
        s.GameMinute = At(2, 8, 0);
        s.Skills["cooking"].Level = 5;
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.Owner == ItemInstance.Carried);
        E.CreateItems(s, "wood", 4, s.Ground);
        E.CreateItems(s, "rope", 2, s.Ground);
        Start(s, ActionRequest.Craft("build_drying_rack"));
        Run(s);
        Assert.That(E.DryingRackHere(s), Is.True);
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.Owner == ItemInstance.Carried);
        return s;
    }

    private static List<DryingSlot> DrySlots(GameState s) => s.Locations[s.Ground].Facility.DryingSlots;

    private long Xp(GameState s) => s.Skills["cooking"].Xp;

    /// <summary>Q666-A01：野果剩 30 分钟投料，晾 60 分钟后取消仍剩 30；退回后在外 10 分钟再投再取消，按剩 20 恢复，不刷新成完整保质。</summary>
    [Test]
    public void Q666_A01_BerryCancel_RestoresRemaining_ReStartUsesTrueRemaining()
    {
        var s = Rack();
        var t0 = s.GameMinute;
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 30);
        var x0 = Xp(s);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);
        Assert.That(s.Items.Where(i => i.ItemId == "berry").Select(i => (i.ShelfPausedMinutes, i.ExpiresAt)),
            Is.All.EqualTo(((int?)30, (int?)null)), "R＝E−S＝30，截止清空");
        Assert.That(DrySlots(s).Single().ShelfPaused, Is.True);
        AdvanceTo(s, t0 + 60);
        Assert.That(DrySlots(s).Single().Status, Is.EqualTo(DryingSlot.Drying), "越过原截止仍在晾");
        Assert.That(TakeDryingNow(s, 0).Ok, Is.True);   // B51c2a2（Q870 B）：原 CancelDrying(…, 到地面)
        var c1 = s.GameMinute;
        Assert.That(s.Items.Where(i => i.ItemId == "berry").Select(i => (i.Owner, i.ExpiresAt, i.ShelfPausedMinutes)),
            Is.All.EqualTo((s.Ground, (int?)(c1 + 30), (int?)null)), "新截止＝C＋R，仍剩 30");
        Assert.That(Xp(s), Is.EqualTo(x0), "取消不给经验");
        // B59a 改期望（S11 §Q1029 撤晾制取出常规播报）：原「已取出至{地点}地面：野果×2。」（B51c2a2）——不再写结果日志
        Assert.That(s.Log.Last().Text, Does.Not.StartWith("已取出至"));

        AdvanceTo(s, c1 + 10);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);
        Assert.That(s.Items.Where(i => i.ItemId == "berry").Select(i => i.ShelfPausedMinutes), Is.All.EqualTo(20), "按退回后的真实剩余 20 重新快照");
        AdvanceTo(s, c1 + 40);
        Assert.That(TakeDryingNow(s, 0).Ok, Is.True);
        Assert.That(s.Items.Where(i => i.ItemId == "berry").Select(i => i.ExpiresAt), Is.All.EqualTo(s.GameMinute + 20), "不刷新成完整保质");
    }

    /// <summary>Q666-A02：只剩 5 分钟的野果与生肉都能晾满（果干 120、肉干 180）；成品从完成时起按自身保质计时，留在架上照常到期。</summary>
    [Test]
    public void Q666_A02_NearExpiryInputsComplete_ProductExpiresFromFinish()
    {
        var s = Rack();
        var t0 = s.GameMinute;
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 5);
        Make(s, "raw_meat", 1, ItemInstance.Carried, t0 + 5);
        Make(s, "salt", 1, s.Ground);
        var x0 = Xp(s);
        Assert.That(E.DryingPreview(s, "dry_berries").Warnings, Is.Empty, "不写会在完成前腐败");
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);
        Assert.That(E.DryingPreview(s, "dry_meat").Warnings, Is.Empty);
        Assert.That(E.StartDrying(s, "dry_meat").Ok, Is.True);
        AdvanceTo(s, t0 + 120);
        var berrySlot = DrySlots(s).Single(b => b.RecipeId == "dry_berries");
        Assert.That(berrySlot.Status, Is.EqualTo(DryingSlot.Done), "果干 120 分钟完成");
        var db = s.Items.Single(i => i.ItemId == "dried_berries");
        Assert.That(db.ShelfPausedMinutes, Is.Null, "保护在转为成品时结束");
        Assert.That(db.ExpiresAt, Is.EqualTo(t0 + 120 + E.Item("dried_berries").ShelfLifeMinutes), "成品截止＝完成＋自身保质");
        AdvanceTo(s, t0 + 180);
        Assert.That(DrySlots(s).Single(b => b.RecipeId == "dry_meat").Status, Is.EqualTo(DryingSlot.Done), "肉干 180 分钟完成");
        var dm = s.Items.Single(i => i.ItemId == "dried_meat");
        Assert.That(dm.ExpiresAt, Is.EqualTo(t0 + 180 + E.Item("dried_meat").ShelfLifeMinutes));
        Assert.That(Xp(s), Is.GreaterThan(x0), "两批都照常给经验");
        Assert.That(s.Items.Count(i => i.ItemId == Rot), Is.EqualTo(0), "无腐败物");
        s.GameMinute = dm.ExpiresAt!.Value;
        Assert.That(E.IsSpoiled(s, dm), Is.True, "留在架上的成品也会到期");
    }

    /// <summary>Q666-A03：已到期原料不能投；取消目的地不合法整次拒绝，R 与归属不变；同请求号重复取消不重复退料。</summary>
    [Test]
    public void Q666_A03_ExpiredRejected_BlockedCancelKeepsSnapshot_Idempotent()
    {
        var s = Rack();
        var t0 = s.GameMinute;
        Make(s, "berry", 2, ItemInstance.Carried, t0);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.False, "已到期原料不投");
        Assert.That(DrySlots(s), Is.Empty);
        s.Items.RemoveAll(i => i.ItemId == "berry");

        var berries = Make(s, "berry", 2, ItemInstance.Carried, t0 + 40);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);
        AdvanceTo(s, t0 + 30);
        // B51c2a2 改段（S11 Q870 B：在制位「取出」只到设施所在区地面，原「随身满整次拒绝」随取消去向撤下）：改断计划变了整次拒绝、快照不变
        var stale = E.DryingTakeStamp(s, s.Ground, 0);
        E.CreateItems(s, "berry", 1, ItemInstance.DryingOwner(s.Ground, 0));   // 起点：渲染后位内物品变化
        Assert.That(E.TakeDryingSlot(s, 0, stale).Reason, Is.EqualTo("物品已变，请重选。"), "计划变了整次拒绝");
        Assert.That(berries.Select(i => (i.InDrying, i.ShelfPausedMinutes, i.ExpiresAt)), Is.All.EqualTo((true, (int?)40, (int?)null)), "不半退、快照不变");
        s.Items.RemoveAll(i => i.ItemId == "berry" && i.Count == 1 && i.InDrying && !berries.Contains(i));

        Assert.That(TakeDryingNow(s, 0, "rq-cancel").Ok, Is.True);
        var n = s.Items.Where(i => i.ItemId == "berry").Sum(i => i.Count);
        var logs = s.Log.Count;
        TakeDryingNow(s, 0, "rq-cancel");
        Assert.That(s.Items.Where(i => i.ItemId == "berry").Sum(i => i.Count), Is.EqualTo(n), "重复请求不重复退料");
        Assert.That(s.Log.Count, Is.EqualTo(logs), "重复请求不重复写日志");
        Assert.That(n, Is.EqualTo(2));
    }

    /// <summary>
    /// Q666-A04／Q714-A01：52 档在制果干位从升级分钟 U 起保护（R＝旧E−U），进度与经验快照不动；已有肉干快照的不重算；
    /// 已腐败停止的不复活（标旧档停止原因）；升级时已到期的不保护；反复读档不增加 R；迁移静默；预览、位行不再有腐败假警告。
    /// </summary>
    [Test]
    public void Q666_A04_Q714_A01_Migrate52_ProtectsFromUpgrade_TrustedKept_NoRevive()
    {
        var s = Rack();
        var u = s.GameMinute;
        var place = s.Ground;
        var fac = DrySlots(s);
        DryingSlot Slot(int k, string recipe, string status, int done, int req, bool paused = false)
        {
            var b = new DryingSlot { Slot = k, BatchId = 950 + k, RecipeId = recipe, Status = status, StartMinute = u - done, DoneMinutes = done, RequiredMinutes = req,
                                     InitiatorActorId = GameState.PlayerId, XpSnapshot = 12, ShelfPaused = paused };
            fac.Add(b);
            return b;
        }
        Slot(0, "dry_berries", DryingSlot.Drying, 40, 120);
        var fruit = Make(s, "berry", 2, ItemInstance.DryingOwner(place, 0), u + 45);
        Slot(1, "dry_meat", DryingSlot.Drying, 60, 180, true);
        var meat = Make(s, "raw_meat", 1, ItemInstance.DryingOwner(place, 1));
        meat[0].ShelfPausedMinutes = 30;
        meat[0].ExpiresAt = null;
        Make(s, "salt", 1, ItemInstance.DryingOwner(place, 1));
        Slot(2, "dry_berries", DryingSlot.Spoiled, 55, 120);
        Make(s, "berry", 2, ItemInstance.DryingOwner(place, 2), u - 30);
        Slot(3, "dry_berries", DryingSlot.Drying, 100, 120);
        Make(s, "berry", 2, ItemInstance.DryingOwner(place, 3), u);
        var logs = s.Log.Count;

        var t = SaveSerializer.Deserialize(AsSchema(s, "52"), Cfg);
        Assert.That(t.SchemaVersion, Is.EqualTo("65"));   // B56 改期望：存档升 58（57→58 水卡与锅水每份100毫升、份数×5，SaveMigrator.From57To58；S10 文首 B53a Q929）：原 "57"；B59b 改期望：存档升 59（58→59 晾制留位原料与烹饪中原料冻结保鲜，SaveMigrator.From58To59；S11 §Q769、§Q1036）：原 "58"；B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That(t.Log.Count, Is.EqualTo(logs), "52→53 静默，不写说明");
        var ts = DrySlots(t);
        var f0 = t.Items.Where(i => i.Owner == ItemInstance.DryingOwner(place, 0)).ToList();
        Assert.That(f0.Select(i => (i.ShelfPausedMinutes, i.ExpiresAt)), Is.All.EqualTo(((int?)45, (int?)null)), "R＝旧E−U，不倒推补偿");
        var b0 = ts.Single(b => b.Slot == 0);
        Assert.That((b0.ShelfPaused, b0.DoneMinutes, b0.XpSnapshot, b0.Status), Is.EqualTo((true, 40, 12, DryingSlot.Drying)), "进度与经验快照不动");
        Assert.That(t.Items.Single(i => i.InstanceId == meat[0].InstanceId).ShelfPausedMinutes, Is.EqualTo(30), "可信肉干快照不重算");
        var b2 = ts.Single(b => b.Slot == 2);
        // B53a 改期望：52→53 记的 legacy 在 55→56 按 Q764 选 A 判因（S11 文首 2026-11-15 §Q764）——位内野果×2 已过截止＝齐料且有腐败物→腐败
        Assert.That((b2.Status, b2.StopReason), Is.EqualTo((DryingSlot.Spoiled, DryingSlot.StopSpoiled)), "已腐败停止不复活，旧档停止原因按 Q764 判为腐败");
        Assert.That(ts.Single(b => b.Slot == 3).ShelfPaused, Is.False, "升级时已到期的不保护");

        var view = E.DryingSlotViews(t).Single(v => v.Slot == 0);
        Assert.That(view.Line, Does.Contain(GameEngine.DryingShelfPauseText).And.Not.Contain("会在完成前腐败"), "位行不再有腐败假警告");

        var r1 = SaveSerializer.Deserialize(SaveSerializer.Serialize(t), Cfg);
        AdvanceTo(r1, u + 60);
        var r2 = SaveSerializer.Deserialize(SaveSerializer.Serialize(r1), Cfg);
        Assert.That(r2.Items.Where(i => i.Owner == ItemInstance.DryingOwner(place, 0)).Select(i => i.ShelfPausedMinutes), Is.All.EqualTo(45), "反复读档不增加 R");
        AdvanceTo(r2, u + 80);
        Assert.That(DrySlots(r2).Single(b => b.Slot == 0).Status, Is.EqualTo(DryingSlot.Done), "越过旧截止照常晾好（40＋80＝120）");
        Assert.That(r2.Items.Count(i => i.ItemId == "dried_berries"), Is.EqualTo(1), "只出一份");
    }

    // ───────────── M950 晾制停止原因（Q713-A01、Q666-A05） ─────────────

    /// <summary>
    /// Q713-A01：缺料停止的状态／摘要／经验／取消拒绝／说明／清理悬停与成功句都按缺料，不假写腐败；剩料后来腐败原因仍是缺料；
    /// 真腐败与未知旧失败分开计；剩余辅料只返一次，缺失不补；无剩余物的失败位清理只写该位已空。
    /// </summary>
    [Test]
    public void Q713_A01_MissingStop_OwnTexts_SeparateFromSpoiledAndUnknown_ReturnOnce()
    {
        var s = Rack();
        var t0 = s.GameMinute;
        var place = s.Ground;
        var x0 = Xp(s);
        Make(s, "raw_meat", 1, ItemInstance.Carried, t0 + 600);
        Make(s, "salt", 1, s.Ground);
        Assert.That(E.StartDrying(s, "dry_meat").Ok, Is.True);                       // 工位1：之后生肉丢失，剩盐
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 600);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);                    // 工位2：之后原料全丢
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 600);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);                    // 工位3：之后标未知旧失败
        s.Items.RemoveAll(i => i.Owner == ItemInstance.DryingOwner(place, 0) && i.ItemId == "raw_meat");
        s.Items.RemoveAll(i => i.Owner == ItemInstance.DryingOwner(place, 1));
        var n0 = s.Log.Count;
        AdvanceTo(s, t0 + 5);
        var b0 = DrySlots(s).Single(b => b.Slot == 0);
        Assert.That((b0.Status, b0.StopReason), Is.EqualTo((DryingSlot.Spoiled, DryingSlot.StopMissing)));
        // B59a 改期望（S11 §Q1029「空的异常停止位自动恢复成普通空位，无须玩家操作」）：原断工位2 缺料停止位仍在（待「清空」）——原料全丢的这一位停止后即恢复空位
        Assert.That(DrySlots(s).Any(b => b.Slot == 1), Is.False);
        Assert.That(s.Log.Skip(n0).Select(l => l.Text), Has.None.Contains(GameEngine.SpoiledWorkClause).And.None.Contains("已腐败"), "缺料不写腐败");
        var b2 = DrySlots(s).Single(b => b.Slot == 2);
        b2.Status = DryingSlot.Spoiled;
        b2.StopReason = DryingSlot.StopUnknown;

        var v0 = E.DryingSlotViews(s)[0];
        Assert.That(v0.StopKind, Is.EqualTo(DryingSlot.StopMissing));
        // B51c2a2 改期望（S11／逐字稿 §Q880 映射表：「有余物的原清理说明／悬停 → 取出剩余物品。」「原“请清理剩余物品”拒绝提示 → 请取出剩余物品。」
        // 「设施满位 → 已满」；清理只用于地图）：原说明尾「清理可取回剩余物品。」、悬停「取出剩余物品，清空该位。」、取消拒绝「原料不全：请清理剩余物品。」、占位「原料不全，待清理」
        // B59a 改期望（S11 §Q1029 撤停止位「无成品／取出剩余物品」等说明与悬停）：原 Line「{配方}已因缺料停止，无成品；取出剩余物品。」、CleanupHint「取出剩余物品。」
        Assert.That(v0.Line, Is.EqualTo(""));
        Assert.That(v0.XpText, Is.EqualTo("原料不全，无成品和经验。"));
        Assert.That(v0.CleanupHint, Is.Null);
        Assert.That(E.DryingSlotTakeBlocked(s, 0), Is.EqualTo("请取出剩余物品。"));
        Assert.That(E.StartDrying(s, "dry_berries", 0).Reason, Is.EqualTo("已满"));
        var v2 = E.DryingSlotViews(s)[2];
        // B59a 改期望（S11 §Q1029）：原 Line「{配方}已停止，无成品；取出剩余物品。」、CleanupHint「取出剩余物品。」
        Assert.That((v2.Line, v2.XpText, v2.CleanupHint), Is.EqualTo(("", "本批已停止，无成品和经验。", (string?)null)));
        Assert.That(E.DryingSlotTakeBlocked(s, 2), Is.EqualTo("请取出剩余物品。"));
        Assert.That(E.StartDrying(s, "dry_berries", 2).Reason, Is.EqualTo("已满"));

        // 真腐败另计：工位4 放一批旧档未受保护的到期果干
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 600);
        // B59a 改调用（S11 §Q1029：工位2 已自动恢复空位，「第一个空位」不再是工位4）：原 StartDrying(s, "dry_berries") 不指定位
        Assert.That(E.StartDrying(s, "dry_berries", 3).Ok, Is.True);
        var b3 = DrySlots(s).Single(b => b.Slot == 3);
        b3.ShelfPaused = false;
        foreach (var i in s.Items.Where(i => i.Owner == ItemInstance.DryingOwner(place, 3))) { i.ShelfPausedMinutes = null; i.ExpiresAt = s.GameMinute + 5; }
        AdvanceTo(s, s.GameMinute + 10);
        Assert.That((b3.Status, b3.StopReason), Is.EqualTo((DryingSlot.Spoiled, DryingSlot.StopSpoiled)));
        // B59a 改期望（S11 §Q1029 空异常位自动恢复空位）：原「缺料2…空4」——工位2 已恢复空位
        // B59b 改期望（S11「2026-11-20」§Q769「不计「缺料{n}」」，取代 Q713 缺料摘要）：原「缺料1 · 停止1 · 腐败1 · 空5」
        Assert.That(E.DryingSummaryParts(s), Is.EqualTo(new[] { "停止1", "腐败1", "空5" }), "按原因分开计工位数，缺料不计");
        // B59a 改期望（S11 §Q1029 撤停止位悬停）：原「取出剩余物品。」
        Assert.That(E.DryingSlotViews(s)[3].CleanupHint, Is.Null);

        // 缺料后剩料再腐败：原因仍是缺料
        var salt = s.Items.Single(i => i.Owner == ItemInstance.DryingOwner(place, 0));
        Assert.That(salt.ItemId, Is.EqualTo("salt"));
        Assert.That(b0.StopReason, Is.EqualTo(DryingSlot.StopMissing));

        // 取出：剩盐只返一次、不补生肉
        // B59a 改期望（S11 §Q1029 撤余物取出重复日志与「清空」成功日志；空异常位已自动恢复）：原断「从…工位1取出盐×1到…，这一位空出。」「已清空。」「从…工位3取出野果×2…」
        Assert.That(E.TakeDrying(s, 0, false).Ok, Is.True);
        Assert.That(Count(s, "salt", place), Is.EqualTo(1), "剩盐回地面");
        Assert.That(E.TakeDrying(s, 0, false).Reason, Does.Contain("是空的"), "只返一次");
        Assert.That(s.Items.Count(i => i.ItemId == "raw_meat"), Is.EqualTo(0), "缺失不补");
        Assert.That(E.TakeDrying(s, 1, false).Reason, Does.Contain("是空的"), "空异常位已自动恢复，不造虚拟物品");
        Assert.That(E.TakeDrying(s, 2, false).Ok, Is.True);
        Assert.That(s.Log.Select(l => l.Text), Has.None.Contains("这一位空出").And.None.EqualTo("已清空。"));
        Assert.That(s.Items.Where(i => i.ItemId == "berry" && i.Owner == s.Ground).Select(i => i.ExpiresAt), Is.All.Not.Null, "受保护的剩料释放时按 C＋R 恢复截止");
        Assert.That(Xp(s), Is.EqualTo(x0), "停止不给经验");
    }

    /// <summary>缺料停止后剩料（旧档未受保护）真的过期：各物品按自身真实转换显示，停止原因仍是缺料，不改成腐败。</summary>
    [Test]
    public void Q713_MissingThenLeftoverExpires_ReasonStaysMissing()
    {
        var s = Rack();
        var t0 = s.GameMinute;
        var place = s.Ground;
        Make(s, "raw_meat", 1, ItemInstance.Carried, t0 + 600);
        Make(s, "salt", 1, s.Ground);
        Assert.That(E.StartDrying(s, "dry_meat").Ok, Is.True);
        s.Items.RemoveAll(i => i.Owner == ItemInstance.DryingOwner(place, 0) && i.ItemId == "salt");
        AdvanceTo(s, t0 + 5);
        var meat = s.Items.Single(i => i.Owner == ItemInstance.DryingOwner(place, 0));
        meat.ShelfPausedMinutes = null;
        meat.ExpiresAt = s.GameMinute + 10;
        AdvanceTo(s, s.GameMinute + 30);
        var b = DrySlots(s).Single();
        Assert.That(b.StopReason, Is.EqualTo(DryingSlot.StopMissing), "原停止原因仍缺料");
        Assert.That(E.DryingSlotViews(s)[0].XpText, Is.EqualTo("原料不全，无成品和经验。"));
        // B59b 改期望（S11「2026-11-20」§Q769「不计「缺料{n}」」）：原摘要首段「缺料1」——缺料停止位不再计数
        Assert.That(E.DryingSummaryParts(s), Is.EqualTo(new[] { "空7" }));
    }

    /// <summary>Q666-A05：受保护晾制越过原截止不生成假腐败结果；无保护的旧在制位真腐败时结果句接停工分句一次（另见 BM5b2 Q610_A05）。</summary>
    [Test]
    public void Q666_A05_ProtectedDryingNoFakeSpoil_LegacySpoilClauseOnce()
    {
        var s = Rack();
        var t0 = s.GameMinute;
        var place = s.Ground;
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 10);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);
        Make(s, "berry", 2, ItemInstance.Carried, t0 + 10);
        Assert.That(E.StartDrying(s, "dry_berries").Ok, Is.True);
        var legacy = DrySlots(s).Single(b => b.Slot == 1);
        legacy.ShelfPaused = false;
        foreach (var i in s.Items.Where(i => i.Owner == ItemInstance.DryingOwner(place, 1))) { i.ExpiresAt = t0 + i.ShelfPausedMinutes; i.ShelfPausedMinutes = null; }
        var n0 = s.Log.Count;
        AdvanceTo(s, t0 + 120);
        var log = s.Log.Skip(n0).Select(l => l.Text).ToList();
        Assert.That(DrySlots(s).Single(b => b.Slot == 0).Status, Is.EqualTo(DryingSlot.Done), "受保护位照常完成");
        Assert.That(log.Count(l => l.Contains("晾制架工位1") && l.Contains("腐败")), Is.EqualTo(0), "受保护位不生成假腐败结果");
        var stop = log.Single(l => l.Contains("晾制架工位2"));
        Assert.That(stop, Does.EndWith(GameEngine.SpoiledWorkClause), "无保护真腐败接停工分句");
        Assert.That(log.Count(l => l.Contains(GameEngine.SpoiledWorkClause)), Is.EqualTo(1), "只一次");
        Assert.That(log, Has.None.Contains("变为腐败物×"), "没有同事件普通腐败重复句");
    }

    // ───────────── M951 文字收敛（Q712-A01、Q715-A01、Q671-A01、Q667-A01） ─────────────

    /// <summary>Q712-A01：同名过期保护食材合计、多种按首次出现顺序一次列明，保护风险一次；未过期不误列；无过期项不生成；失败不解保护、不转换。</summary>
    private (GameState s, ItemInstance pot) PotWith(params string[] foods)
    {
        var s = New();
        var pot = s.Items.First(i => i.ItemId == "pot");
        Make(s, "clean_water", 10, "camp");   // B56：每份100毫升，×5 保持原 1000 毫升（满锅）
        Assert.That(E.DoInstant(s, InstantRequest.FillPot(s.Items.First(i => i.ItemId == "clean_water" && i.Owner == "camp").InstanceId, pot.InstanceId, 10)).Ok, Is.True);
        Assert.That(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)).Ok, Is.True);
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 180;
        foreach (var id in foods)
        {
            var f = Make(s, id, 1, "camp").Single();
            var r = E.DoInstant(s, InstantRequest.PutFoodInPot(f.InstanceId, pot.InstanceId, 1));
            Assert.That(r.Ok, Is.True, r.Reason);
        }
        return (s, pot);
    }

    /// <summary>
    /// B56：水煮每份耗水改 1000 毫升（S11 文首 B53a Q929；W100-Q929-08），1 升锅里新档同锅两份食材只第一份能预留受热，第二份等水、不受热保护。
    /// 同锅两份都在受热保护只出现在 57 旧档（每份 500 毫升时代）：57→58 清掉低于新耗水的旧预留、保护标记不动（SaveMigrator.From57To58）。
    /// 这里按该旧档起点造：投料后受热 5 分钟，把各份记成旧档当时的状态（预留 500 毫升、已受热保护），锅水按每份 500 毫升记份，再按 57 读档迁移。
    /// </summary>
    private (GameState s, ItemInstance pot) OldPotWith(params string[] foods)
    {
        var (s0, pot0) = PotWith(foods);
        WaitUntil(s0, s0.GameMinute + 5);
        var procs = E.AllProcesses(s0).Where(p => p.PotInstanceId == pot0.InstanceId && p.TargetInstanceId != pot0.InstanceId).ToList();
        Assert.That(procs, Has.Count.EqualTo(foods.Length), "起点：每份食材一条水煮记录");
        foreach (var p in procs) { p.ReservedWaterMl = 500; p.HeatProtected = true; }   // 57 旧档：每份水煮预留 500 毫升、都已受热保护
        foreach (var w in s0.Items.Where(i => i.Owner == ItemInstance.ContainerOwner(pot0.InstanceId) && i.ItemId == "clean_water")) w.Count /= 5;   // 57 旧档：锅水每份 500 毫升（1000 毫升＝2 份）
        var s = SaveSerializer.Deserialize(AsSchema(s0, "57"), Cfg);
        Assert.That(s.SchemaVersion, Is.EqualTo("65"));   // B59b 改期望：存档升 59（58→59 晾制留位原料与烹饪中原料冻结保鲜，SaveMigrator.From58To59；S11 §Q769、§Q1036）：原 "58"；B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        return (s, s.Items.Single(i => i.InstanceId == pot0.InstanceId));
    }

    [Test]
    public void Q712_A01_PastExpiryListAggregated_RiskOnce_UnexpiredNotListed()
    {
        // B56 改起点（S11 文首 B53a Q929：1 升锅新档两份水煮只能一份受热）：原 PotWith 新档同锅两份都受热保护，改为 57 旧档升级后的同锅两份受保护
        var (s, pot) = OldPotWith("raw_root", "raw_root");
        var c0 = E.TakeOutConsequenceOf(s, pot);
        Assert.That(c0.Spoils, Is.Empty);
        Assert.That(c0.Text, Does.Not.Contain("已过原保质期").And.Not.Contain(GameEngine.WillSpoilOnTakeoutText), "无过期项不生成");
        var foods = E.PotFood(s, pot.InstanceId);
        foreach (var f in foods.Where(f => f.ItemId == "raw_root")) { f.ExpiresAt = s.GameMinute + 5; f.ShelfPausedMinutes = null; }   // B59b 改起点：造旧档受热食材（S06 Q770 补正「旧期限兼容沿原办法处理」；B59b 迁移 58→59 时已越过原截止、没有正余量可冻结的旧档受热食材沿原 Q16 办法，见开发记录 B59b 遗留）
        WaitUntil(s, s.GameMinute + 5);
        var c = E.TakeOutConsequenceOf(s, pot);
        Assert.That(c.Spoils, Is.EqualTo(new[] { $"{E.ItemName("raw_root")}×2" }), "同名两份合计一项");
        // B58 改期望（S06／S14 Q1022：取出操作区写「取出后腐败」并保留真实食材清单，同一确认不重复「已过原保质期」或同义告警；拼法暂用，见开发记录 B58）：
        // 原「已过原保质期：生块根×2。取出后失去烹饪保护，过期食材将变为腐败物。」
        Assert.That(c.Text, Does.EndWith($"取出后腐败：{E.ItemName("raw_root")}×2。"));
        Assert.That(c.Text.Split("取出后腐败").Length - 1, Is.EqualTo(1), "后果句一次");
        Assert.That(c.Text, Does.Not.Contain("已过原保质期").And.Not.Contain("取出后失去烹饪保护"), "不重复旧句与同义告警（Q1022）");

        // 多种：生块根过期、生肉未过期 → 只列生块根；都过期 → 按首次出现顺序顿号连接
        var (m, mp) = OldPotWith("raw_root", "raw_meat");   // B56 改起点：同上
        foreach (var f in E.PotFood(m, mp.InstanceId).Where(f => f.ItemId == "raw_root")) { f.ExpiresAt = m.GameMinute + 5; f.ShelfPausedMinutes = null; }   // B59b 改起点：同上
        WaitUntil(m, m.GameMinute + 5);
        Assert.That(E.TakeOutConsequenceOf(m, mp).Spoils, Is.EqualTo(new[] { $"{E.ItemName("raw_root")}×1" }), "未过期生肉不误列");
        foreach (var f in E.PotFood(m, mp.InstanceId).Where(f => f.ItemId == "raw_meat")) { f.ExpiresAt = m.GameMinute + 5; f.ShelfPausedMinutes = null; }   // B59b 改起点：同上
        WaitUntil(m, m.GameMinute + 5);
        var c2 = E.TakeOutConsequenceOf(m, mp);
        Assert.That(c2.Text, Does.Contain($"取出后腐败：{E.ItemName("raw_root")}×1、{E.ItemName("raw_meat")}×1。"), "多种一次列明");   // B58 改期望：同上（Q1022）
        Assert.That(GameEngine.TakeOutSpoilText(new[] { "甲×1", "乙×2" }), Is.EqualTo("取出后腐败：甲×1、乙×2。"));   // B58 改期望：同上（Q1022「取出后腐败」＋暂用拼法）

        // 失败取出：随身超重 → 不解除保护、不转换
        var root = E.PotFood(s, pot.InstanceId).First(f => f.ItemId == "raw_root");
        var stone = Make(s, "stone", 1, ItemInstance.Carried).Single();
        stone.Count = Cfg.Carry.HardGrams / E.Item("stone").WeightGrams;
        Assert.That(E.DoInstant(s, InstantRequest.TakeOut(root.InstanceId, ItemInstance.Carried)).Ok, Is.False);
        Assert.That((root.ItemId, E.ProcessOf(s, root)!.HeatProtected), Is.EqualTo(("raw_root", true)), "失败不解保护、不转换");
    }

    /// <summary>Q715-A01：重置窗腐败物堆与其他未转换过期原物堆分开计（堆数，不是份数）、为 0 不出；清单里腐败物不接已腐败，过期原物仍标出。</summary>
    [Test]
    public void Q715_A01_ResetSpoiledLinesSplit_StacksNotUnits()
    {
        Assert.That(GameEngine.ResetSpoiledLines(2, 1), Is.EqualTo(new[] { "腐败物2堆（照常迁出，不可食用）。", "另有1堆物品已腐败（照常迁出，不可食用）。" }));
        Assert.That(GameEngine.ResetSpoiledLines(0, 1), Is.EqualTo(new[] { "另有1堆物品已腐败（照常迁出，不可食用）。" }));
        Assert.That(GameEngine.ResetSpoiledLines(3, 0), Is.EqualTo(new[] { "腐败物3堆（照常迁出，不可食用）。" }));
        Assert.That(GameEngine.ResetSpoiledLines(0, 0), Is.Empty);
        var s = New();
        var rot = Rotten(s, "camp", 5, 300, 20, null);
        var berry = Make(s, "berry", 2, "camp", s.GameMinute).Single();   // 已过期、尚未转换
        var fresh = Make(s, "berry", 1, "camp", s.GameMinute + 600).Single();
        Assert.That(E.SpoiledListSuffix(s, rot, "，已腐败"), Is.EqualTo(""), "腐败物名称已说明状态");
        Assert.That(E.SpoiledListSuffix(s, berry, "，已腐败"), Is.EqualTo("，已腐败"), "未转换的过期原物仍标出");
        Assert.That(E.SpoiledListSuffix(s, fresh, "，已腐败"), Is.EqualTo(""));
    }

    /// <summary>Q671-A01：远行清单腐败物去掉 · 已腐败，来源／数量／地点仍在；源码与重置窗接线。</summary>
    [Test]
    public void Q671_A01_ListsDropSuffix_KeepWhereAndCount_ShellWired()
    {
        var reset = Web("Components", "DungeonReset.razor");
        Assert.That(reset, Does.Contain("p.SpoiledLines").And.Not.Contain("堆已腐败（照样迁出，不能吃）"), "重置窗用 Q715 两句");
        var src = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "src", "Core", "Engine", "GameEngine.ExpeditionUi.cs"));
        Assert.That(src, Does.Not.Contain("(spoiled ? \" · 已腐败\" : \"\")").And.Not.Contain("(IsSpoiled(s, it) ? \" · 已腐败\" : \"\")"), "远行／封存清单走统一后缀规则");
        var sealedSrc = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "src", "Core", "Engine", "GameEngine.Sealed.cs"));
        Assert.That(sealedSrc, Does.Contain("SpoiledListSuffix(s, x.Item, \"，已腐败\")"));
    }

    /// <summary>Q667-A01：当前区同伴遗物与地牢封存物到期真实转换，但不写普通腐败日志；之后查看不补刷；数量／重量／归属不改。</summary>
    [Test]
    public void Q667_A01_RemainsAndSealedSpoilSilently_NoBackfill()
    {
        var s = New();
        var due = s.GameMinute + 5;
        s.Remains["c9"] = new RemainsState { Name = "某人", LocationId = s.CurrentLocation, Minute = s.GameMinute, Cause = "测试" };
        var relic = Make(s, "raw_meat", 2, ItemInstance.RemainsOwner("c9"), due).Single();
        var sealedItem = Make(s, "berry", 3, GameEngine.SealedOwner("x1"), due).Single();
        var g0 = (E.ItemGrams(s, relic), E.ItemGrams(s, sealedItem));
        var n0 = s.Log.Count;
        WaitUntil(s, due + 5);
        Assert.That(s.Log.Skip(n0).Select(l => l.Text), Has.None.Contains("已腐败"), "遗物／封存静默");
        var r = s.Items.Single(i => i.InstanceId == relic.InstanceId);
        var q = s.Items.Single(i => i.InstanceId == sealedItem.InstanceId);
        Assert.That((r.ItemId, r.Count, r.Owner, r.SpoiledFrom), Is.EqualTo((Rot, 2, ItemInstance.RemainsOwner("c9"), "raw_meat")), "真实转换，归属不改");
        Assert.That((q.ItemId, q.Count, q.Owner), Is.EqualTo((Rot, 3, GameEngine.SealedOwner("x1"))));
        Assert.That((E.ItemGrams(s, r), E.ItemGrams(s, q)), Is.EqualTo(g0), "重量不改");
        var n1 = s.Log.Count;
        E.RemainsHere(s);
        WaitUntil(s, s.GameMinute + 10);
        Assert.That(s.Log.Skip(n1).Select(l => l.Text), Has.None.Contains("已腐败"), "查看后不补刷");
    }

    // ───────────── M952 网页壳接线（Q715-A01、Q669-A01、Q711、Q713 清理悬停） ─────────────

    /// <summary>Q715-A01／Q669-A01：腐败物后层「第{序号}批×{数量}」、两处明细写物理明细与来源、详情拒绝句；不再写已腐败／不会腐败。</summary>
    [Test]
    public void Q715_Q669_Shell_LayerTag_PhysicalDetail_Origin_RejectText()
    {
        Assert.That(GameEngine.SpoiledLayerText(2, 3), Is.EqualTo("第2批×3"));
        // B53b：S06／S12／逐字稿文首 2026-11-17 §Q867 B 定稿（合同 b53-discard-copy-q862-q868.json copy.spoiled），取代逐字稿 Q715 原句「不可食用或用于配方，可放下丢弃。」
        Assert.That(GameEngine.SpoiledMatterDetailText, Is.EqualTo("不可食用或用于配方。可放下或永久丢弃。"));
        var s = New();
        var r = Rotten(s, "camp", 3, 250, 10, new Dictionary<string, int> { ["raw_meat"] = 1 });
        Assert.That(E.SpoiledUnitText(new[] { r }, true), Is.EqualTo("每份0.25公斤 · 每堆最多10份"));
        Assert.That(E.SpoiledPhysicalText(new[] { r }, false), Is.EqualTo("×3 · 每份0.25公斤"));

        var shelf = Web("Components", "ItemShelf.razor");
        Assert.That(shelf, Does.Contain("GameEngine.SpoiledLayerText(k + 1, b.Count)").And.Contain("e.SpoiledUnitText(b.Stacks, e.NeedsStackCapNote(allKb, b))").And.Contain("e.OriginListText(b.Stacks)"),
            "后层角标／悬停按 Q715，悬停保留重量／上限／预留／来源");
        var actions = Web("Components", "CardActions.razor");
        Assert.That(actions, Does.Contain("G.E.SpoiledPhysicalText(b.Stacks, G.E.NeedsStackCapNote(m.Batches, b))").And.Contain("RotBatchTitle"), "操作窗批次写物理明细");
        var detail = Web("Components", "ItemDetail.razor");
        Assert.That(detail, Does.Contain("GameEngine.SpoiledMatterDetailText").And.Contain("GameEngine.OriginTitle").And.Contain("e.SpoiledPhysicalText(b.Stacks, RotNeedsCap(b))"),
            "详情拒绝句、来源段、批次物理明细");
        // B51c2a2（测试规则第 9 条）：停止位按钮悬停读 v.CleanupHint 改由 bUnit 断渲染结果（Survival.Web.Tests B51c2a2TakeUiTests.StoppedSlot_RestButtons_AndClear，
        // 悬停「取出剩余物品。」，S11 Q880）；这里只留撤去果干临期红字的源码断言（去注释读源码）
        Assert.That(SourceText.Web("Components/DryingOverlay.razor"), Does.Not.Contain("会在完成前腐败"), "撤去果干临期红字判断");
    }
}
