using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B62 工地自动填充与来源概况内核验收（S09 文首 2026-11-19 D2、2026-11-20 D45、2026-11-24 D26；S14 D2-01—04、D26-01—03、D45-01／02；
/// 02 Q1050 暂用 A 句、Q1051 A、Q1052 A、Q1115 A、Q1134；B62 次要 ③⑤⑥⑦ 按 A）。
/// D2／D26／D45 没有合同 json，玩家可见原句写字面量并注明出处；“已投入{物品清单}。”沿 B57 合同 b35a1-secondary copy.invested。
/// 配方数值来自发布配置（遮蔽棚 木材4 植物纤维4；野外火堆 石块4 木材2；屋内火堆 石块4 木材2）。
/// </summary>
[TestFixture]
public class B62SiteFillTests : TestBase
{
    private const string Lin = "npc_lin_zhao";
    private static string Bag => ItemInstance.CarriedOwner(Lin);
    private static readonly JObject Q935 = SourceText.Contract("b35a1-secondary-q932-q937-construction.json");
    private static readonly JObject Q982 = SourceText.Contract("b57-q982-q990-construction-ui.json");

    /// <summary>S09 D2 原句。</summary>
    private const string Full = "已投齐。";
    private const string None = "没有可投材料。";
    private const string Changed = "物品已变，请重选。";
    /// <summary>S09 D45 原句。</summary>
    private const string CoHint = "可使用当前同伴的材料。";

    private static string Invested(string list) => ((string)Q935["copy"]!["invested"]!).Replace("{物品清单}", list);
    private static string Busy => (string)Q982["materialDisabledReasons"]!["busy"]!;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static int Sum(GameState s, string itemId, string owner) => s.Items.Where(i => i.ItemId == itemId && i.Owner == owner).Sum(i => i.Count);

    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
        return s;
    }

    private GameState Field()
    {
        var s = New();
        E.DebugTeleport(s, "field");
        s.WorldEnemies.RemoveAll(w => w.LocationId == "field");
        s.Items.RemoveAll(i => i.ItemId is "stone" or "wood");
        return s;
    }

    /// <summary>林昭同行（招募前置同 B35a2b 样板）。</summary>
    private void WithLin(GameState s)
    {
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin }), "起点：林昭同行");
        s.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
    }

    private int Place(GameState s, string recipeId)
    {
        var r = E.PlaceSite(s, recipeId);
        Ok(r);
        return r.ActionId!.Value;
    }

    private string[] Lines(GameState s, int site) => E.SiteViewHere(s, site)!.Materials.Select(m => m.Line).ToArray();

    private static ItemInstance Pile(GameState s, string item, string owner, int count, int? expires = null)
    {
        var i = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = item, Count = count, Owner = owner, ExpiresAt = expires };
        s.Items.Add(i);
        return i;
    }

    // ───────────── D2 自动填充 ─────────────

    /// <summary>
    /// S14 D2-01 部分填充（例子按遮蔽棚换算：木材缺4、植物纤维缺4，本人随身2木、当前地面1木和2纤维）：点一次，无二次确认，
    /// 工地显示「木材 3/4」「植物纤维 2/4」，0 分钟、无经验、不开工；结果只报一次「已投入木材×3、植物纤维×2。」；来源只扣实际投入量。
    /// 配对：再点一次时没有来源——「没有可投材料。」且不写日志。
    /// </summary>
    [Test]
    public void D2_01_PartialFill_OneClick_ZeroMinutes_NoStart()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        E.CreateItems(s, "wood", 1, s.Ground);
        E.CreateItems(s, "fiber", 2, s.Ground);
        var site = Place(s, "shelter");
        var (t0, xp0) = (s.GameMinute, s.Skills["crafting"].Xp);
        Assert.That(E.SiteAutoFillBlocked(s, site), Is.Null, "有缺口、有来源、空闲可点");

        Ok(E.AutoFillSite(s, site));
        Assert.That(Lines(s, site), Is.EqualTo(new[] { "木材 3/4", "植物纤维 2/4" }));
        Assert.That((s.GameMinute, s.Skills["crafting"].Xp), Is.EqualTo((t0, xp0)), "0 世界分钟、无经验（D2；非战斗无 AP）");
        Assert.That(s.Main, Is.Null, "不自动开工（D2「即使齐料，仍要玩家另点开始／继续建造」）");
        Assert.That(s.Log[^1].Text, Is.EqualTo(Invested("木材×3、植物纤维×2")), "只报一次真实清单，按配方材料顺序");
        Assert.That((Sum(s, "wood", ItemInstance.Carried), Sum(s, "wood", s.Ground), Sum(s, "fiber", s.Ground)), Is.EqualTo((0, 0, 0)));
        Assert.That(Sum(s, "wood", ItemInstance.SiteOwner("camp", site)), Is.EqualTo(3), "实物进本工地");

        var log = s.Log.Count;
        Assert.That(E.SiteAutoFillBlocked(s, site), Is.EqualTo(None), "有缺口但当前合法材料为零");
        Assert.That(E.AutoFillSite(s, site).Reason, Is.EqualTo(None));
        Assert.That(s.Log.Count, Is.EqualTo(log), "被拒不写日志");
    }

    /// <summary>
    /// D2 来源顺序：每项先本人随身、再当前区地面（同组最早到期在前），只补缺口。木材缺4：随身3（两批，晚到期那批 2 份）、地面3——
    /// 取随身3、地面1，地面余2且原批次不动。
    /// </summary>
    [Test]
    public void D2_Order_CarriedThenGround_CappedAtShortfall_RemainderStays()
    {
        var s = Camp();
        var late = Pile(s, "wood", ItemInstance.Carried, 2, expires: 9000);
        Pile(s, "wood", ItemInstance.Carried, 1, expires: 5000);
        var ground = Pile(s, "wood", s.Ground, 3);
        var site = Place(s, "shelter");
        var plan = E.SiteAutoFillPlan(s, site);
        Assert.That(plan.Count, Is.EqualTo(3));
        Assert.That(plan.Select(t => (t.Group, t.Count)), Is.EqualTo(new[] { (SiteFillGroup.Carried, 1), (SiteFillGroup.Carried, 2), (SiteFillGroup.Ground, 1) }),
            "随身最早到期那批在前，地面最后且只取缺口余下的 1");
        Assert.That(plan[1].InstanceId, Is.EqualTo(late.InstanceId));
        Ok(E.AutoFillSite(s, site));
        Assert.That(Lines(s, site)[0], Is.EqualTo("木材 4/4"));
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(0));
        Assert.That(s.Items.Single(i => i.ItemId == "wood" && i.Owner == s.Ground).InstanceId, Is.EqualTo(ground.InstanceId), "余料留原位原批次");
        Assert.That(Sum(s, "wood", s.Ground), Is.EqualTo(2));
    }

    /// <summary>
    /// S14 D45-01（例子按遮蔽棚换算）：本人随身1木、地面1纤维、林昭随身2木1纤维，工地缺 8 份——不勾任何复选框直接点「自动填充」，
    /// 放入 本人2＋同伴3＝5 份（木材 3/4、植物纤维 2/4），仍缺 3；同伴最后补；主结果只列物品与数量；工地不开工。
    /// </summary>
    [Test]
    public void D45_01_CompanionUsedWithoutConsent_AfterOwnAndGround()
    {
        var s = Camp();
        WithLin(s);
        E.CreateItems(s, "wood", 1, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 1, s.Ground);
        E.CreateItems(s, "wood", 2, Bag);
        E.CreateItems(s, "fiber", 1, Bag);
        var site = Place(s, "shelter");
        Assert.That(E.SiteAutoFillPlan(s, site).Select(t => t.Group), Is.EqualTo(new[] { SiteFillGroup.Carried, SiteFillGroup.Companion, SiteFillGroup.Ground, SiteFillGroup.Companion }),
            "每项先本人随身、再当前地面、最后同伴（D2）");

        Ok(E.AutoFillSite(s, site));
        Assert.That(Lines(s, site), Is.EqualTo(new[] { "木材 3/4", "植物纤维 2/4" }));
        Assert.That((Sum(s, "wood", Bag), Sum(s, "fiber", Bag)), Is.EqualTo((0, 0)), "林昭的材料直接进工地");
        Assert.That(s.Log[^1].Text, Is.EqualTo(Invested("木材×3、植物纤维×2")), "不逐人列名");
        Assert.That(s.Main, Is.Null);
    }

    /// <summary>
    /// S14 D45-02：同伴已预留的材料不纳入；登记后有效候选离场（这里那堆被拿走），旧请求整笔不扣料「物品已变，请重选。」。
    /// 配对：按当时计划签名提交时成功。
    /// </summary>
    [Test]
    public void D45_02_ReservedExcluded_StaleKeyRejectedWhole()
    {
        var s = Camp();
        WithLin(s);
        var reserved = Pile(s, "wood", Bag, 2);
        reserved.ReservedBy = 999;
        var free = Pile(s, "wood", Bag, 1);
        E.CreateItems(s, "fiber", 1, s.Ground);
        var site = Place(s, "shelter");
        var plan = E.SiteAutoFillPlan(s, site);
        Assert.That(plan.Select(t => (t.InstanceId, t.Count)), Has.No.Member((reserved.InstanceId, 1)).And.No.Member((reserved.InstanceId, 2)), "预留的不参与");
        Assert.That(plan.Where(t => t.ItemId == "wood").Sum(t => t.Count), Is.EqualTo(1));

        var key = E.SiteAutoFillKeyNow(s, site);
        s.Items.Remove(free);
        var log = s.Log.Count;
        Assert.That(E.AutoFillSite(s, site, key).Reason, Is.EqualTo(Changed), "计划失效整笔拒");
        Assert.That(Lines(s, site), Is.EqualTo(new[] { "木材 0/4", "植物纤维 0/4" }), "无部分搬入（地面纤维也没进）");
        Assert.That(Sum(s, "fiber", s.Ground), Is.EqualTo(1));
        Assert.That(s.Log.Count, Is.EqualTo(log));

        Ok(E.AutoFillSite(s, site, E.SiteAutoFillKeyNow(s, site)));
        Assert.That(Lines(s, site), Is.EqualTo(new[] { "木材 0/4", "植物纤维 1/4" }), "配对：签名一致时照投");
    }

    /// <summary>S14 D2-03：重放已成功请求（同一 requestId）无第二笔消费。</summary>
    [Test]
    public void D2_03_SameRequestId_NoSecondConsumption()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 6, s.Ground);
        var site = Place(s, "shelter");
        Ok(E.AutoFillSite(s, site, null, "r1"));
        Assert.That(Lines(s, site)[0], Is.EqualTo("木材 4/4"));
        // 拆除退回后再用同一 requestId：不再投
        Ok(E.DemolishSite(s, site));
        var site2 = Place(s, "shelter");
        var again = E.AutoFillSite(s, site2, null, "r1");
        Assert.That(again.Duplicate, Is.True);
        Assert.That(Lines(s, site2)[0], Is.EqualTo("木材 0/4"));
        Assert.That(Sum(s, "wood", s.Ground), Is.EqualTo(6));
    }

    /// <summary>S14 D2-02：同区两座同名工地，点其中一座只补这一座，另一座的材料不动；工地不在当前区「设施不存在」。</summary>
    [Test]
    public void D2_02_TwoSameNameSites_OnlyClickedOne()
    {
        var s = Field();
        E.CreateItems(s, "wood", 4, s.Ground);
        E.CreateItems(s, "stone", 2, s.Ground);
        var a = Place(s, "wild_fixed_fire");
        var b = Place(s, "wild_fixed_fire");
        Ok(E.AutoFillSite(s, b));
        Assert.That(Lines(s, b), Is.EqualTo(new[] { "石块 2/4", "木材 2/2" }));
        Assert.That(Lines(s, a), Is.EqualTo(new[] { "石块 0/4", "木材 0/2" }), "另一座不动");
        Assert.That(E.AutoFillSite(s, 9999).Reason, Is.EqualTo(GameEngine.SiteMissingText));
        Assert.That(E.SiteAutoFillBlocked(s, 9999), Is.EqualTo(GameEngine.SiteMissingText));
    }

    /// <summary>
    /// S14 D2-04：齐料「已投齐。」，无材料「没有可投材料。」；忙碌「行动进行中，暂不能整理物品」，多原因按 忙碌→已投齐→没有可投材料 只给一条（次要 ⑤ 按 A）。
    /// 自动填充后读档，材料仍在；不推进世界。
    /// </summary>
    [Test]
    public void D2_04_DisabledReasons_Order_AndSurvivesSave()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 4, s.Ground);
        E.CreateItems(s, "fiber", 4, s.Ground);
        var site = Place(s, "shelter");
        Ok(E.AutoFillSite(s, site));
        Assert.That(E.SiteAutoFillBlocked(s, site), Is.EqualTo(Full));
        Assert.That(E.AutoFillSite(s, site).Reason, Is.EqualTo(Full));

        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(Lines(t, site), Is.EqualTo(new[] { "木材 4/4", "植物纤维 4/4" }), "读档后同一工地材料仍在");
        Assert.That(t.Main, Is.Null);

        Start(s, ActionRequest.Wait(30));
        Assert.That(E.SiteAutoFillBlocked(s, site), Is.EqualTo(Busy), "忙碌优先于已投齐");
        Assert.That(E.AutoFillSite(s, site).Reason, Is.EqualTo(Busy));
    }

    /// <summary>无材料时置灰「没有可投材料。」（有缺口但当前合法材料为零）；忙碌优先于没有可投材料。</summary>
    [Test]
    public void D2_04_NoMaterial_ThenBusyFirst()
    {
        var s = Camp();
        var site = Place(s, "shelter");
        Assert.That(E.SiteAutoFillBlocked(s, site), Is.EqualTo(None));
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.SiteAutoFillBlocked(s, site), Is.EqualTo(Busy));
    }

    // ───────────── D45 短说明（Q1052 A） ─────────────

    /// <summary>
    /// Q1052 A：「可使用当前同伴的材料。」只在本工地还有缺口、且至少一份合格同伴材料能补某项缺口时显示。
    /// 林昭有木材、木材缺 → 显示；木材已满（林昭只有木材）→ 不显示；林昭什么都没有 → 不显示。
    /// </summary>
    [Test]
    public void Q1052_CompanionHint_OnlyWhenCompanionCanFillAGap()
    {
        var s = Camp();
        WithLin(s);
        var site = Place(s, "shelter");
        Assert.That(E.SiteAutoFillCompanionShown(s, site), Is.False, "林昭没有材料");
        E.CreateItems(s, "wood", 1, Bag);
        Assert.That(E.SiteAutoFillCompanionShown(s, site), Is.True, "木材缺、林昭有木材");
        E.CreateItems(s, "wood", 4, s.Ground);
        Ok(E.InvestSite(s, site, "wood", 4));
        Assert.That(E.SiteAutoFillCompanionShown(s, site), Is.False, "木材已满，林昭只有木材");
        Assert.That(GameEngine.SiteAutoFillCompanionHint, Is.EqualTo(CoHint));
    }

    // ───────────── D26 材料来源 ─────────────

    /// <summary>
    /// S09 D26 例：火堆缺木材两份，当前地面有一份可用——「木材 0/2」，展开见「还缺2」「当前可补1」「当前地面×1」；仅浏览不投料、不改时钟。
    /// 已投满的槽没有来源概况。
    /// </summary>
    [Test]
    public void D26_Example_FireShort2_Ground1()
    {
        var s = Field();
        E.CreateItems(s, "wood", 1, s.Ground);
        var site = Place(s, "wild_fixed_fire");
        var t0 = s.GameMinute;
        var v = E.SiteSourceOf(s, site, "wood")!;
        Assert.That((v.ShortText, v.FillableText), Is.EqualTo(("还缺2", "当前可补1")));
        Assert.That(v.Groups.Select(g => g.Label), Is.EqualTo(new[] { "当前地面×1" }));
        Assert.That(Lines(s, site)[1], Is.EqualTo("木材 0/2"));
        Assert.That((Sum(s, "wood", s.Ground), s.GameMinute), Is.EqualTo((1, t0)), "仅浏览不投料、不改时钟");

        E.CreateItems(s, "wood", 1, s.Ground);
        Ok(E.InvestSite(s, site, "wood", 2));
        Assert.That(E.SiteSourceOf(s, site, "wood"), Is.Null, "投满没有来源概况");
    }

    /// <summary>
    /// Q1051 A：按自动填充真实会取的顺序分（随身→地面→同伴），分到 0 的组不显示，各组相加等于「当前可补」。
    /// 缺 2：随身3、地面1 → 只有「随身×2」；随身0、地面1、林昭3 → 「当前地面×1」「同伴×1」（Q1050 暂用 A 句：同伴不列名、合成一行）。
    /// </summary>
    [Test]
    public void Q1051_Groups_FollowAutoFillOrder_ZeroGroupsHidden()
    {
        var s = Field();
        WithLin(s);
        E.CreateItems(s, "wood", 3, ItemInstance.Carried);
        E.CreateItems(s, "wood", 1, s.Ground);
        var site = Place(s, "wild_fixed_fire");
        var v = E.SiteSourceOf(s, site, "wood")!;
        Assert.That(v.Groups.Select(g => g.Label), Is.EqualTo(new[] { "随身×2" }));
        Assert.That(v.FillableText, Is.EqualTo("当前可补2"));

        s.Items.RemoveAll(i => i.ItemId == "wood" && i.IsCarried);
        E.CreateItems(s, "wood", 3, Bag);
        v = E.SiteSourceOf(s, site, "wood")!;
        Assert.That(v.Groups.Select(g => g.Label), Is.EqualTo(new[] { "当前地面×1", "同伴×1" }), "D45：自动填充口径不看复选框");
        Assert.That((v.Short, v.Fillable), Is.EqualTo((2, 2)));
    }

    /// <summary>S09 D26「无合法可补数量时可显示『当前可补0』」：没有任何来源时不列组、写「当前可补0」。</summary>
    [Test]
    public void D26_NothingFillable_ShowsZero_NoGroups()
    {
        var s = Camp();
        var site = Place(s, "shelter");
        var v = E.SiteSourceOf(s, site, "fiber")!;
        Assert.That((v.ShortText, v.FillableText, v.Groups.Count), Is.EqualTo(("还缺4", "当前可补0", 0)));
    }

    /// <summary>B62 次要 ③ 按 A：屋内工地的地面组写「屋内地面×{n}」（屋内火堆石块缺4，屋内地面1块）；外部区地面组仍写「当前地面×{n}」。</summary>
    [Test]
    public void Minor3_IndoorGroundLabel()
    {
        var s = New();
        E.DebugSetProgress(s, "camp", 100);
        s.Progress.Flags.Add("hub_registered");
        s.Skills["crafting"].Level = Math.Max(1, s.Skills["crafting"].Level);
        s.WorldEnemies.RemoveAll(w => w.LocationId == "camp");
        foreach (var (id, n) in new[] { ("wood", 8), ("fiber", 6), ("cloth", 2), ("stone", 4) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("safehouse_base", null, null, 1));
        Run(s);
        Ok(E.EnterSafehouse(s));
        s.Items.RemoveAll(i => i.ItemId is "stone" or "wood");
        E.CreateItems(s, "stone", 1, s.Ground);
        var site = Place(s, "safehouse_fire");
        Assert.That(E.SiteSourceOf(s, site, "stone")!.Groups.Select(g => g.Label), Is.EqualTo(new[] { "屋内地面×1" }));
        Assert.That(GameEngine.SiteSourceGroupText(SiteFillGroup.Ground, 1, false), Is.EqualTo("当前地面×1"));
    }

    // ───────────── Q1115 A／Q1134：拖到材料槽 ─────────────

    private static DropSource Card(string owner, string item) => DropSource.Parse($"card:{owner}|{item}")!;
    private static DropTarget Slot(int site, string item) => DropTarget.Parse(GameEngine.SiteSlotDropKey(site, item))!;

    /// <summary>
    /// S14 D26-03：随身木材×3 拖到「木材 0/2」，普通松手直接投 2（默认份数＝min(缺口2, 这张卡3)，无数量窗），槽 2/2、随身原批次余 1；
    /// 另一座 0/2 拖当前地面木材×1 直接投 1（1/2），其他来源不动；结果「已投入木材×2。」；短动作「投入材料」（S07 D11）。投齐仍不开工。
    /// </summary>
    [Test]
    public void D26_03_NormalRelease_FillsMinShortfallAndSource()
    {
        var s = Field();
        var carried = Pile(s, "wood", ItemInstance.Carried, 3);
        E.CreateItems(s, "wood", 1, s.Ground);
        var a = Place(s, "wild_fixed_fire");
        var b = Place(s, "wild_fixed_fire");

        var i = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(a, "wood"));
        Assert.That((i.Ok, i.Verb, i.Label, i.DefaultQuantity, i.MaxQuantity, i.Quantifiable), Is.EqualTo((true, DropVerb.InvestSite, "投入材料", 2, 2, true)));
        Ok(E.DoInstant(s, i.Instant!));   // 普通松手：DragController 按 DefaultQuantity 提交
        Assert.That(Lines(s, a)[1], Is.EqualTo("木材 2/2"));
        Assert.That(s.Items.Where(x => x.ItemId == "wood" && x.IsCarried).Select(x => (x.InstanceId, x.Count)), Is.EqualTo(new[] { (carried.InstanceId, 1) }), "余 1 留原位原批次");
        Assert.That(s.Log[^1].Text, Is.EqualTo(Invested("木材×2")), "次要 ⑥：成功报「已投入{物品清单}。」");
        Assert.That(s.Main, Is.Null, "投齐仍待玩家点开始");

        var g = E.ResolveDrop(s, Card(s.Ground, "wood"), Slot(b, "wood"));
        Assert.That((g.Ok, g.DefaultQuantity), Is.EqualTo((true, 1)));
        Ok(E.DoInstant(s, g.Instant!));
        Assert.That(Lines(s, b)[1], Is.EqualTo("木材 1/2"));
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(1), "其他来源保持原样");
    }

    /// <summary>S14 D26-03 Shift：从有 3 份木材的来源拖入空格，数量上限为 2，选 1 确认只投 1，余量留在原位原批次。</summary>
    [Test]
    public void D26_03_ShiftRelease_ChooseFewer()
    {
        var s = Field();
        E.CreateItems(s, "wood", 3, ItemInstance.Carried);
        var a = Place(s, "wild_fixed_fire");
        var i = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(a, "wood"));
        Assert.That(i.MaxQuantity, Is.EqualTo(2));
        i.Instant!.Count = 1;   // 数量窗选 1（GameSession.ExecuteDrop 写入所选份数）
        Ok(E.DoInstant(s, i.Instant));
        Assert.That(Lines(s, a)[1], Is.EqualTo("木材 1/2"));
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(2));
    }

    /// <summary>
    /// S14 D26-03 末句与次要 ⑦：拖到错槽、满槽、同伴物品卡——无转移、无提示（静默）。次要 ⑥：忙碌不静默，沿 B57 原句「行动进行中，暂不能整理物品」。
    /// 配对：同一张卡拖到对的空槽是合法的（见上）。
    /// </summary>
    [Test]
    public void D26_03_WrongFullCompanion_Silent_BusyNotSilent()
    {
        var s = Field();
        WithLin(s);
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "wood", 2, Bag);
        var a = Place(s, "wild_fixed_fire");

        var wrong = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(a, "stone"));
        Assert.That((wrong.Ok, wrong.Silent, wrong.Reason), Is.EqualTo((false, true, "")), "拖错格静默");
        var co = E.ResolveDrop(s, Card(Bag, "wood"), Slot(a, "wood"));
        Assert.That((co.Ok, co.Silent, co.Reason), Is.EqualTo((false, true, "")), "同伴物品卡静默");
        var ok = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(a, "wood"));
        Assert.That(ok.Ok, Is.True, "配对：本人随身拖到对的空槽合法");
        Ok(E.DoInstant(s, ok.Instant!));
        var full = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(a, "wood"));
        Assert.That((full.Ok, full.Silent, full.Reason), Is.EqualTo((false, true, "")), "满槽静默");
        Assert.That((Sum(s, "wood", ItemInstance.Carried), Sum(s, "wood", Bag)), Is.EqualTo((2, 2)), "被拒不扣");

        var b = Place(s, "wild_fixed_fire");
        Start(s, ActionRequest.Wait(30));
        var busy = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(b, "wood"));
        Assert.That((busy.Ok, busy.Silent, busy.Reason), Is.EqualTo((false, false, Busy)), "忙碌沿 B57 原句");
    }

    /// <summary>
    /// 提交时重验（D26「两种方式都绑定实际工地、材料槽和被拖的真实物资，提交时重验」）：Shift 窗确认前槽已被补满——静默拒（原因为空），不扣；
    /// 请求绑定的槽材料与被拖物不符——静默拒。配对：仍有缺口时照投。
    /// </summary>
    [Test]
    public void SlotDrop_RevalidatedOnSubmit_FullOrMismatchQuiet()
    {
        var s = Field();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        var a = Place(s, "wild_fixed_fire");
        var i = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(a, "wood"));
        Ok(E.InvestSite(s, a, "wood", 2));
        var late = E.DoInstant(s, i.Instant!);
        Assert.That((late.Ok, late.Reason), Is.EqualTo((false, "")), "提交时已满：静默");
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(2));

        var b = Place(s, "wild_fixed_fire");
        var j = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(b, "wood"));
        j.Instant!.ExpectItemId = "stone";
        var mis = E.DoInstant(s, j.Instant);
        Assert.That((mis.Ok, mis.Reason), Is.EqualTo((false, "")), "绑定的槽不是这种材料：静默");
        j.Instant.ExpectItemId = "wood";
        Ok(E.DoInstant(s, j.Instant));
        Assert.That(Lines(s, b)[1], Is.EqualTo("木材 2/2"), "配对");
    }

    /// <summary>落点键解析：sitemat:{工地}:{物品}。</summary>
    [Test]
    public void SlotKey_Parse()
    {
        var d = DropTarget.Parse("sitemat:12:wood")!;
        Assert.That((d.Kind, d.Id, d.ItemId), Is.EqualTo((DropTargetKind.SiteSlot, "12", "wood")));
        Assert.That(DropTarget.Parse("sitemat:12"), Is.Null);
        Assert.That(GameEngine.SiteSlotDropKey(3, "stone"), Is.EqualTo("sitemat:3:stone"));
    }
}
