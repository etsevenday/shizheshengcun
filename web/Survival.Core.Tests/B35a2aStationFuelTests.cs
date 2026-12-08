using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B35a2a「设施燃料库存」：S14／S08／S09／S11 2026-11-16 Q799、2026-11-17 Q905 B／Q906 B、Q938 B、Q940—Q945、2026-11-18 Q992 A／Q995 A、2026-11-19 Q1017 A；
/// 合同 assets/20261117 b35a2-primary-q938-q939.json（facilityFuel）、b35a2-secondary-q940-q945-fuel-ui.json、assets/20261118 b35a2-q991-q992-companion-source-public-forge.json（publicForgeFuel）、
/// b35a2-q993-q995-companion-fuel-copy.json（fuelDropHint）、assets/20261119 b35a2-q1017-q1019-fuel-companion-copy.json。
/// </summary>
public class B35a2aStationFuelTests : TestBase
{
    private const string Forge = "forge";
    private const string Kiln = "kiln";
    private const string Public = "public:h03_workshop:forge";

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);
    private static ActionRequest Craft(string id, int batch = 1) => ActionRequest.Craft(id, null, null, batch);

    private static JObject Secondary => SourceText.Contract("b35a2-secondary-q940-q945-fuel-ui.json");
    private static string Copy(string key) => (string)Secondary["copy"]![key]!;

    /// <summary>营地建成全部工坊、学会全部配方、制造10级；清掉开局木炭等。</summary>
    private GameState Camp()
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        E.DebugBuildAllWorkshops(s);
        s.Skills["crafting"].Level = 10;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        s.Items.RemoveAll(i => i.ItemId is "charcoal" or "iron_ore" or "steel" or "clay");
        return s;
    }

    private int Total(GameState s, string key = Forge) => E.StationFuelTotal(s, s.Ground, key, "charcoal");
    private int Held(GameState s, string key = Forge) => E.StationFuelReserved(s, s.Ground, key, "charcoal");

    private DropIntent DropOn(GameState s, ItemInstance i, string key) =>
        E.ResolveDrop(s, DropSource.Parse($"card:{i.Owner}|{i.ItemId}|{i.InstanceId}")!, DropTarget.Parse($"fac:{key}")!);

    // ───────────── 逐字稿与合同 ─────────────

    /// <summary>Q942 B／Q943 C／Q945／Q1017／Q941／Q995：内核逐字稿与合同原句一致。</summary>
    [Test]
    public void Copy_FromContracts()
    {
        Assert.That(GameEngine.StationFuelNoneText("{燃料名}"), Is.EqualTo(Copy("noFuel")));
        Assert.That(GameEngine.StationFuelShortText("{燃料名}"), Is.EqualTo(Copy("insufficientSourceFuel")));
        Assert.That(GameEngine.StationFuelBadSource, Is.EqualTo(Copy("invalidSource")));
        Assert.That(GameEngine.StationFuelLackText("{燃料名}"), Is.EqualTo(Copy("insufficientStationFuel")));
        Assert.That(GameEngine.StationFuelHelp, Is.EqualTo(Copy("fuelHelp")));
        var q799 = SourceText.Contract("workshop-adjudications.json")["q793ToQ805"]!["fixedRecipeFuel"]!["copy"]!;   // Q799 用户批准的库存／不足／成功短句
        Assert.That(GameEngine.StationFuelAddedText("{设施名}", "{燃料名}", 9).Replace("9", "{数量}"), Is.EqualTo((string)q799["success"]!));
        Assert.That(GameEngine.StationFuelLackText("{燃料名}"), Is.EqualTo((string)q799["insufficient"]!));
        Assert.That(GameEngine.StationFuelLine("{燃料名}", 9, 0).Replace("9", "{数量}"), Is.EqualTo((string)q799["stock"]!));
        Assert.That(DiscardCopy.Changed, Is.EqualTo(Copy("changed")));
        Assert.That(GameEngine.StationFuelTitle("{燃料名}"), Is.EqualTo((string)Secondary["fuelQuantity"]!["title"]!));
        Assert.That(GameEngine.StationFuelConfirm(3), Is.EqualTo(((string)Secondary["fuelQuantity"]!["confirm"]!).Replace("{数量}", "3")));
        var q995 = SourceText.Contract("b35a2-q993-q995-companion-fuel-copy.json");
        Assert.That(GameEngine.StationFuelTitle("{燃料名}"), Is.EqualTo((string)q995["snippets"]!["fuelDropHint"]!));
        var q1017 = SourceText.Contract("b35a2-q1017-q1019-fuel-companion-copy.json");
        Assert.That(GameEngine.StationFuelLine("{燃料名}", 9, 0).Replace("9", "{数量}"), Is.EqualTo((string)q1017["snippets"]!["fuelZero"]!));
        Assert.That(GameEngine.StationFuelLine("{燃料名}", 9, 2).Replace("9", "{数量}").Replace("2", "{n}"), Is.EqualTo((string)q1017["snippets"]!["fuelReserved"]!));
    }

    // ───────────── Q938 B／Q941 A：添加燃料 ─────────────

    /// <summary>
    /// B35A2-Q938-02、B35A2S-Q941-01／02：完全空闲时按钮路径添加 N 份——先随身后地面扣来源，本座库存加一次；0 世界分钟、无经验；
    /// 日志「已向{设施名}添加{燃料名}×{数量}。」（Q799）。按钮意图默认 1、上限＝合法余量、标题「添加燃料 · 木炭」、要先开数量窗。
    /// </summary>
    [Test]
    public void Q938_02_ButtonAdd_ZeroMinutes_NoXp_StockOnce()
    {
        var s = Camp();
        E.CreateItems(s, "charcoal", 2, ItemInstance.Carried);
        E.CreateItems(s, "charcoal", 3, s.Ground);
        var intent = E.StationFuelButtonIntent(s, Forge, "charcoal")!;
        Assert.That((intent.Label, intent.MaxQuantity, intent.AskQuantity, intent.Instant!.Count), Is.EqualTo(("添加燃料 · 木炭", 5, true, 1)));
        var (t0, xp) = (s.GameMinute, s.Skills.Sum(k => k.Value.Xp));
        var r = intent.Instant!;
        r.Count = 3;
        r.RequestId = "f1";
        Ok(E.DoInstant(s, r));
        Assert.That((s.GameMinute, s.Skills.Sum(k => k.Value.Xp), s.Main), Is.EqualTo((t0, xp, (ActionState?)null)), "0 分钟、无经验、不开行动");
        Assert.That((Total(s), Held(s)), Is.EqualTo((3, 0)));
        Assert.That((Count(s, "charcoal", ItemInstance.Carried), Count(s, "charcoal", s.Ground)), Is.EqualTo((0, 2)), "先随身2、再地面1");
        Assert.That(s.Log.Last().Text, Is.EqualTo("已向锻炉添加木炭×3。"));
        Assert.That(E.DoInstant(s, r).Duplicate, Is.True, "同一请求重放");
        Assert.That(Total(s), Is.EqualTo(3), "重放不双加");
    }

    /// <summary>
    /// B35A2-Q938-03、B35A2S-Q941-03：主行动进行中、暂停中、移动途中，按钮与拖卡都拒「行动进行中，暂不能整理物品」，不扣源、不加库存；
    /// 对照：空闲时同一请求成功（见上一条）。
    /// </summary>
    [Test]
    public void Q938_03_Busy_RunningPausedTravel_Rejected()
    {
        var s = Camp();
        var coal = E.CreateItems(s, "charcoal", 2, ItemInstance.Carried).First();
        var busy = (string)SourceText.Contract("b35a2-primary-q938-q939.json")["facilityFuel"]!["busyText"]!;
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.DoInstant(s, InstantRequest.StationFuel(Forge, "charcoal", 1)).Reason, Is.EqualTo(busy), "主行动进行中");
        Assert.That((DropOn(s, coal, Forge).Ok, DropOn(s, coal, Forge).Reason), Is.EqualTo((false, busy)), "拖卡同一判定");
        Assert.That(E.StationFuelAddBlocked(s, Forge, "charcoal"), Is.EqualTo(busy), "按钮置灰原因");
        s.Main!.Status = ActionStatus.Paused;   // 起点：主行动暂停（身体提醒等自动暂停也不算空闲，Q938 补问 A）
        Assert.That(E.DoInstant(s, InstantRequest.StationFuel(Forge, "charcoal", 1)).Reason, Is.EqualTo(busy), "主行动暂停");
        E.Cancel(s);
        Assert.That(s.Main, Is.Null);
        Start(s, ActionRequest.Travel(E.AdjacentUnlocked(s).First().Other("camp")));
        Assert.That(E.DoInstant(s, InstantRequest.StationFuel(Forge, "charcoal", 1)).Reason, Is.EqualTo(busy), "移动途中");
        Assert.That((Count(s, "charcoal"), E.StationFuelTotal(s, "camp", Forge, "charcoal")), Is.EqualTo((2, 0)), "不扣源、不加库存");
    }

    /// <summary>B35A2-Q938-04：先打开数量窗（意图），再开始其他行动，确认时按真实状态重验拒绝，不能绕过空闲限制。</summary>
    [Test]
    public void Q938_04_OpenWindowThenAct_ConfirmRevalidated()
    {
        var s = Camp();
        E.CreateItems(s, "charcoal", 2, ItemInstance.Carried);
        var r = E.StationFuelButtonIntent(s, Forge, "charcoal")!.Instant!;
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.DoInstant(s, r).Reason, Is.EqualTo("行动进行中，暂不能整理物品"));
        Assert.That((Total(s), Count(s, "charcoal")), Is.EqualTo((0, 2)));
    }

    /// <summary>
    /// B35A2S-Q942-01／02：没有合法来源「无木炭。」、超量「木炭不足。」、拖的那张卡不合资格「来源不可用。」、打开后来源余量变了「物品已变，请重选。」；都不改状态。
    /// </summary>
    [Test]
    public void Q942_RefusalTexts_NoneShortBadSourceChanged()
    {
        var s = Camp();
        Assert.That(E.StationFuelAddBlocked(s, Forge, "charcoal"), Is.EqualTo("无木炭。"));
        Assert.That(E.DoInstant(s, InstantRequest.StationFuel(Forge, "charcoal", 1)).Reason, Is.EqualTo("无木炭。"));
        Assert.That(E.StationFuelButtonIntent(s, Forge, "charcoal"), Is.Null, "不能添时不开窗");
        E.CreateItems(s, "charcoal", 2, ItemInstance.Carried);
        Assert.That(E.DoInstant(s, InstantRequest.StationFuel(Forge, "charcoal", 3)).Reason, Is.EqualTo("木炭不足。"));
        var opened = E.StationFuelButtonIntent(s, Forge, "charcoal")!.Instant!;   // 快照余量 2
        E.CreateItems(s, "charcoal", 1, s.Ground);
        Assert.That(E.DoInstant(s, opened).Reason, Is.EqualTo("物品已变，请重选。"), "余量变了整次拒，不换源不缩量");
        var u = Camp();
        var loaned = E.CreateItems(u, "charcoal", 1, ItemInstance.Carried).First();
        loaned.LoanSlot = "weapon";   // 起点：借来的物品（非本人可处置来源）
        Assert.That(DropOn(u, loaned, Forge).Reason, Is.EqualTo("来源不可用。"));
        Assert.That(E.DoInstant(u, InstantRequest.StationFuel(Forge, "charcoal", 1, loaned.InstanceId)).Reason, Is.EqualTo("来源不可用。"));
        Assert.That((Total(s), Total(u)), Is.EqualTo((0, 0)));
    }

    // ───────────── Q995 A：拖燃料到设施卡 ─────────────

    /// <summary>
    /// B35A2-Q995-01、B35A2S-Q941-01：合法木炭拖到锻炉／陶窑卡提示「添加燃料 · 木炭」，普通松手也先开数量窗（AskQuantity），上限＝这张卡；
    /// 确认才添到所选那座。不是燃料的物品（黏土）拖上去不高亮、不提示；没有燃料需求的工作台不收（卡上无落点）。
    /// </summary>
    [Test]
    public void Q995_DragFuelToStationCard_HintAndQuantityWindow()
    {
        var s = Camp();
        var coal = E.CreateItems(s, "charcoal", 4, ItemInstance.Carried).First();
        E.CreateItems(s, "charcoal", 2, s.Ground);
        var clay = E.CreateItems(s, "clay", 1, ItemInstance.Carried).First();
        var d = DropOn(s, coal, Kiln);
        Assert.That((d.Ok, d.Verb, d.Label, d.AskQuantity, d.Quantifiable, d.MaxQuantity), Is.EqualTo((true, DropVerb.AddStationFuel, "添加燃料 · 木炭", true, true, 4)), "只取这张卡");
        var c = DropOn(s, clay, Kiln);
        Assert.That((c.Ok, c.Silent), Is.EqualTo((false, true)), "非燃料静默");
        Assert.That(E.StationFuelItems("workbench"), Is.Empty, "工作台无燃料需求");
        var r = d.Instant!;
        r.Count = 3;
        Ok(E.DoInstant(s, r));
        Assert.That((Total(s, Kiln), Total(s, Forge)), Is.EqualTo((3, 0)), "只进所选陶窑，不串锻炉");
        Assert.That((Count(s, "charcoal", ItemInstance.Carried), Count(s, "charcoal", s.Ground)), Is.EqualTo((1, 2)), "只扣拖的那张卡");
        Assert.That(s.Log.Last().Text, Is.EqualTo("已向陶窑添加木炭×3。"));
    }

    // ───────────── Q799／Q906 B／Q1017 A：库存、预留、核销 ─────────────

    /// <summary>
    /// B35A2-Q1017-01、B35A2S-Q945-01：本座木炭3、预留0只写「燃料：木炭×3」；陶窑投1批预留1写「燃料：木炭×3（预留1）」，可用2；
    /// 取出这一批只解锁、留在本座（Q906 B），完成核销一次（Q799）。设施卡状态行不加燃料行（Q945 A）。
    /// </summary>
    [Test]
    public void Q1017_FuelLine_Reserved_TakeUnlocks_DoneConsumesOnce()
    {
        var s = Camp();
        E.CreateItems(s, "charcoal", 3, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.StationFuel(Kiln, "charcoal", 3)));
        Assert.That(E.StationFuelLines(s, Kiln).Single().Text, Is.EqualTo("燃料：木炭×3"));
        E.CreateItems(s, "clay", 4, s.Ground);
        Ok(E.StartStationBatch(s, "ex_ceramic_shell", "k1"));
        Assert.That(E.StationFuelLines(s, Kiln).Single().Text, Is.EqualTo("燃料：木炭×3（预留1）"));
        Assert.That(E.StationFuelFree(s, s.Ground, Kiln, "charcoal"), Is.EqualTo(2));
        Assert.That(E.FacilityCardsHere(s).Single(c => c.StationId == Kiln).State, Does.Not.Contain("燃料"), "场景卡不加库存行");
        var b = E.StationBatchesHere(s, Kiln).Single();
        Ok(E.TakeStationBatch(s, s.Ground, Kiln, b.BatchId, E.StationTakeStamp(s, s.Ground, Kiln, b.BatchId)));
        Assert.That((Total(s, Kiln), Held(s, Kiln)), Is.EqualTo((3, 0)), "取出只解锁，燃料不回地面");
        Assert.That(s.Log.Last().Text, Does.Not.Contain("木炭"), "取出清单不含燃料");
        var t0 = s.GameMinute;
        Ok(E.StartStationBatch(s, "ex_ceramic_shell", "k2"));
        AdvanceTo(s, t0 + 60);
        Assert.That((Total(s, Kiln), Held(s, Kiln), Count(s, "ceramic_shell")), Is.EqualTo((2, 0, 2)), "完成核销本座1份");
        Assert.That(E.StationFuelLines(s, Forge).Single().Text, Is.EqualTo("燃料：木炭×0"), "锻炉库存不受陶窑影响");
    }

    /// <summary>B35A2S-Q940-01／02、Q942：陶窑燃料不足独立拦投料「燃料不足，先添加木炭。」，不先搬原料；补够库存后可投。</summary>
    [Test]
    public void Q940_KilnFuelBlocksLoad_NoInputsMoved()
    {
        var s = Camp();
        E.CreateItems(s, "clay", 2, s.Ground);
        E.CreateItems(s, "charcoal", 1, s.Ground);
        var rc = Cfg.Recipes.Single(r => r.Id == "ex_ceramic_shell");
        Assert.That(E.StationBatchBlocked(s, rc), Is.EqualTo("燃料不足，先添加木炭。"), "地面木炭不算陶窑燃料");
        Assert.That(E.StartStationBatch(s, rc.Id).Ok, Is.False);
        Assert.That((Count(s, "clay", s.Ground), E.StationBatchesHere(s, Kiln).Count), Is.EqualTo((2, 0)), "失败不搬原料");
        Ok(E.DoInstant(s, InstantRequest.StationFuel(Kiln, "charcoal", 1)));
        Assert.That(E.StationBatchBlocked(s, rc), Is.Null);
    }

    // ───────────── Q992 A：营区公共锻炉 ─────────────

    /// <summary>
    /// B35A2-Q992-01／02：h03 营区工坊公共锻炉按本座存库存（与营地锻炉分开），添加0分钟、确认日志用公共卡名；离开再来与读档都读这座余量；
    /// 包地木炭不自动开工；做一份钢材原料炭从地面、燃料炭1从本座库存。
    /// </summary>
    [Test]
    public void Q992_PublicForge_OwnStock_PersistsAcrossLeaveAndLoad()
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        s.Skills["crafting"].Level = 10;
        E.DebugMapTeleport(s, "h03_workshop");
        s.Progress.Flags.UnionWith(new[] { "hub_registered", "FA02_record_credit" });
        s.Items.RemoveAll(i => i.ItemId is "charcoal" or "iron_ore" or "steel");
        Assert.That(E.FuelStationKey(s, Forge), Is.EqualTo(Public));
        E.CreateItems(s, "charcoal", 3, s.Ground);
        E.CreateItems(s, "iron_ore", 3, s.Ground);
        Assert.That(E.CanStart(s, Craft("make_steel")), Is.EqualTo("燃料不足，先添加木炭。"));
        var t0 = s.GameMinute;
        Ok(E.DoInstant(s, InstantRequest.StationFuel(Public, "charcoal", 2)));
        Assert.That(s.GameMinute, Is.EqualTo(t0));
        Assert.That(s.Log.Select(l => l.Text), Has.Some.EqualTo("已向营区工坊锻炉添加木炭×2。"));
        var back = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(E.StationFuelTotal(back, "h03_workshop", Public, "charcoal"), Is.EqualTo(2), "读档按本座余量");
        E.DebugMapTeleport(s, "camp");
        Assert.That(E.FuelStationKey(s, Forge), Is.Null, "营地没建锻炉，不借公共锻炉库存");
        E.DebugMapTeleport(s, "h03_workshop");
        Assert.That(Total(s, Public), Is.EqualTo(2), "离开再来仍是这座余量");
        Start(s, Craft("make_steel"));
        Run(s);
        Assert.That((Count(s, "steel"), Count(s, "charcoal"), Total(s, Public)), Is.EqualTo((2, 0, 1)), "原料炭1（地面）＋燃料炭1（本座）");
    }

    // ───────────── Q944 A：来源侧页与配方状态 ─────────────

    /// <summary>
    /// B35A2S-Q944-01／02：钢材来源行原料只列铁矿料×3、木炭×1，另接「锻炉每份配方另需木炭1」；配方状态的燃料缺口只在这座设施的工作区按本座可用库存列
    /// 「燃料不足，先添加木炭。」，不在工作区不列；库存够了不列。
    /// </summary>
    [Test]
    public void Q944_SourceRow_And_RecipeStatusFuelOnlyInWorkspace()
    {
        var s = Camp();
        var src = E.ItemSources(s, "steel").Single(v => v.Kind == "recipe" && v.Title.Contains("钢材"));
        Assert.That(src.Detail, Is.EqualTo("每份×2 · 原料铁矿料×3、木炭×1 · 锻炉每份配方另需木炭1 · 基础60分钟"));
        var rc = Cfg.Recipes.Single(r => r.Id == "make_steel");
        E.CreateItems(s, "charcoal", 5, s.Ground);   // 包地有炭也不算
        Assert.That(E.RecipeStatus(s, rc, 1, Forge), Has.Some.EqualTo(("工具/燃料不足", "燃料不足，先添加木炭。", (string?)"charcoal")));
        Assert.That(E.RecipeStatus(s, rc, 1).Any(x => x.Text.Contains("燃料")), Is.False, "不在工作区不列燃料缺口");
        E.DebugStationFuel(s, Forge, "charcoal", 1);
        Assert.That(E.RecipeStatus(s, rc, 1, Forge).Any(x => x.Text.Contains("燃料")), Is.False, "本座够一份");
        Assert.That(E.RecipeStatus(s, rc, 2, Forge), Has.Some.EqualTo(("工具/燃料不足", "燃料不足，先添加木炭。", (string?)"charcoal")), "两份差1");
    }

    // ───────────── 存档 60→61 ─────────────

    /// <summary>
    /// B35a2a 试玩修复（1280×720 陶窑有批次时左侧设施块被挤：「制作设施」折行、「陶窑」竖排、状态截断；原因小字 11.67px）：
    /// 页签行有设施块时换行排、三块不被压缩不折字；燃料原因小字用辅助字号令牌（14px，≥12px）、单占第二行。布局在样式里，这里只守住规则（网页壳实测见试玩场景 b35a2a-fuel-stock）。
    /// </summary>
    [Test]
    public void PlayFix_FuelBlockCss_NoSqueeze_Why12px()
    {
        var css = SourceText.Web("wwwroot/css/cards.css");
        Assert.That(css, Does.Contain(".craft-tabs:has(.craft-site) { flex-wrap: wrap; overflow-x: visible; align-items: center; }"));
        Assert.That(css, Does.Contain(".craft-tabs > .craft-site-cap, .craft-tabs > .craft-site, .craft-tabs > .craft-site-fuel { flex: 0 0 auto; max-width: 100%; }"));
        Assert.That(css, Does.Contain(".craft-tabs > .craft-site-cap, .craft-tabs .craft-site b, .craft-tabs .craft-site-fuel > span { white-space: nowrap; }"));
        Assert.That(css, Does.Contain(".craft-tabs .craft-site-fuel small { grid-column: 1 / -1; font-size: var(--fs-aux); }"), "辅助字号令牌 14px（≥12px）");
    }

    /// <summary>
    /// 60→61（开发假设 B35a2a-A6）：进行中的锻炉制作，旧档把燃料炭与原料炭一起按本行动预留在地面——读档后燃料份额（燃料×份数）移进营地锻炉库存并按本行动预留，
    /// 原料炭仍按本行动预留；完成一次核销两边。重复读档不变。
    /// </summary>
    [Test]
    public void Migrate60To61_InProgressForgeCraft_FuelIntoStock()
    {
        var s = Camp();
        E.CreateItems(s, "iron_ore", 3, s.Ground);
        E.CreateItems(s, "charcoal", 1, s.Ground);
        E.DebugStationFuel(s, Forge, "charcoal", 1);
        Start(s, Craft("make_steel"));
        var a = s.Main!;
        // 起点：改回 61 前模型——燃料不在库存，而是地面一份木炭按本行动预留
        var fac = s.Locations["camp"].Facility;
        fac.FuelStocks.Clear();
        var legacy = E.CreateItems(s, "charcoal", 1, "camp").First();
        legacy.ReservedBy = a.ActionId;
        a.ReservedItemIds.Add(legacy.InstanceId);
        var obj = JObject.Parse(SaveSerializer.Serialize(s));
        obj["SchemaVersion"] = "60";
        var m = SaveSerializer.Deserialize(obj.ToString(), Cfg);
        Assert.That(m.SchemaVersion, Is.EqualTo("65"));   // B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That((E.StationFuelTotal(m, "camp", Forge, "charcoal"), E.StationFuelReserved(m, "camp", Forge, "charcoal")), Is.EqualTo((1, 1)));
        Assert.That(m.Items.Where(i => i.ItemId == "charcoal" && i.ReservedBy == m.Main!.ActionId).Sum(i => i.Count), Is.EqualTo(1), "原料炭1仍按本行动预留");
        var again = SaveSerializer.Deserialize(SaveSerializer.Serialize(m), Cfg);
        Assert.That(E.StationFuelTotal(again, "camp", Forge, "charcoal"), Is.EqualTo(1), "重复读档不再加");
        Run(m);
        Assert.That((Count(m, "steel"), Count(m, "charcoal"), E.StationFuelTotal(m, "camp", Forge, "charcoal")), Is.EqualTo((2, 0, 0)));
    }
}
