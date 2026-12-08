using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B57b 持续工地与分次投料建造（S09 文首 2026-11-17 Q935 B、2026-11-18 Q980／Q982—Q990、2026-11-19 Q1012—Q1015）内核验收。
/// 玩家可见原句一律从合同读（SourceText.Contract）：b35a1-secondary-q932-q937-construction.json copy、b57-q980-q981 failedConstruction、
/// b57-q982-q990-construction-ui.json card／materialDisabledReasons／missingProjectReason、b57-q1012-q1015 buildingDisplayNames／snippets。
/// 配方数值来自发布配置（遮蔽棚 木材4 纤维4、120 分钟；野外火堆 石块4 木材2、30 分钟，Q935-03 与 b35a1 合同 buildRecipes 同值）。
/// </summary>
[TestFixture]
public class B57bSiteTests : TestBase
{
    private static readonly JObject Q935 = SourceText.Contract("b35a1-secondary-q932-q937-construction.json");
    private static readonly JObject Q980 = SourceText.Contract("b57-q980-q981-construction-multiple-fires.json");
    private static readonly JObject Q982 = SourceText.Contract("b57-q982-q990-construction-ui.json");
    private static readonly JObject Q1012 = SourceText.Contract("b57-q1012-q1015-construction-names-entry-copy.json");

    private static string Copy(string key) => (string)Q935["copy"]![key]!;
    private static string Snip(string key) => (string)Q1012["snippets"]![key]!;
    private static string Fill(string template, params (string Key, object Value)[] xs) =>
        xs.Aggregate(template, (t, x) => t.Replace("{" + x.Key + "}", x.Value.ToString()));

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static int Sum(GameState s, string itemId, string? owner = null) =>
        s.Items.Where(i => i.ItemId == itemId && (owner == null || i.Owner == owner)).Sum(i => i.Count);

    /// <summary>营地外部区，清掉开局的木材、植物纤维与石块（便于数实物）。</summary>
    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
        return s;
    }

    /// <summary>荒野 field 外部区（野外火堆许可区），清掉当地敌人与开局石块木材。</summary>
    private GameState Field()
    {
        var s = New();
        E.DebugTeleport(s, "field");
        s.WorldEnemies.RemoveAll(w => w.LocationId == "field");
        s.Items.RemoveAll(i => i.ItemId is "stone" or "wood");
        return s;
    }

    private int Place(GameState s, string recipeId)
    {
        var r = E.PlaceSite(s, recipeId);
        Ok(r);
        return r.ActionId!.Value;
    }

    private SiteView View(GameState s, int site) => E.SiteViewHere(s, site)!;

    private static string[] Lines(SiteView v) => v.Materials.Select(m => m.Line).ToArray();

    // ───────────── Q935-01／02：放置 ─────────────

    /// <summary>
    /// B35A1S-Q935-01：合法现场建造可 0 材料、0 分钟放独立工地（不扣物、不开工、无经验），结果“已放置{设施名}工地。”；工地角标“未完工”、进度 0；
    /// 未完工不出已建成设施卡、不给已建成能力。配对：非建造配方（小刀）与公共既有设施不走工地。
    /// </summary>
    [Test]
    public void Q935_01_PlaceZeroCost_GreySite_NoBuiltBenefit()
    {
        var s = Camp();
        var (t0, items0, xp0) = (s.GameMinute, s.Items.Sum(i => i.Count), s.Skills["crafting"].Xp);
        var site = Place(s, "shelter");
        Assert.That(s.GameMinute, Is.EqualTo(t0), "放置 0 分钟（合同 construction.placeMinutes 0）");
        Assert.That(s.Items.Sum(i => i.Count), Is.EqualTo(items0), "0 材料、不扣物");
        Assert.That(s.Skills["crafting"].Xp, Is.EqualTo(xp0), "放置无经验（Q935-09）");
        Assert.That(s.Main, Is.Null, "不开工（construction.autoBuild false）");
        Assert.That(s.Log[^1].Text, Is.EqualTo(Fill(Copy("placed"), ("设施名", "遮蔽棚"))));
        var v = View(s, site);
        Assert.That((v.Badge, v.Percent, v.ProgressText, v.Title), Is.EqualTo((
            (string)Q935["construction"]!["stageLabels"]!["pendingOrStopped"]!, 0, Fill((string)Q982["card"]!["progress"]!, ("n", 0)),
            Fill(Snip("siteTitle"), ("设施名", "遮蔽棚")))));
        Assert.That(Lines(v), Is.EqualTo(new[] { "木材 0/4", "植物纤维 0/4" }), "card.material “{材料名} {已投}/{需求}”，遮蔽棚木材4纤维4");
        Assert.That(s.Locations["camp"].Facility.ShelterBuilt, Is.False);
        Assert.That(E.FacilityCardsHere(s).Where(c => c.Kind == "shelter"), Is.Empty, "未完工不出已建成设施卡");
        Assert.That(E.PlaceSite(s, "bed").Reason, Is.EqualTo("需要先建成遮蔽棚"), "Q935-02：未完工不提供建成能力（床垫前置）");

        Assert.That(GameEngine.IsSiteRecipe(Cfg.Recipes.Single(r => r.Id == "knife")), Is.False, "配对：普通制造不走工地");
        Assert.That(E.PlaceSite(s, "knife").Reason, Is.EqualTo("配方不存在"));
    }

    /// <summary>
    /// B35A1S-Q935-02、B57-Q1015-01①：原地点、已建成与每区每类唯一限额照验；同类受限工地已存在报“这里已有{设施名}工地。”，不新增。
    /// 配对：野外火堆不受同类工地限额（Q981／Q1014“已有一处或多处时再添独立灰卡”）。
    /// </summary>
    [Test]
    public void Q935_02_Q1015_DuplicateSite_Rejected_WildFireUnlimited()
    {
        var s = Camp();
        Place(s, "shelter");
        var log = s.Log.Count;
        var dup = E.PlaceSite(s, "shelter");
        Assert.That(dup.Reason, Is.EqualTo(Fill(Snip("duplicateSite"), ("设施名", "遮蔽棚"))));
        Assert.That(E.SitesHere(s), Has.Count.EqualTo(1), "不新增");
        Assert.That(s.Log.Count, Is.EqualTo(log), "被拒不写日志");

        var f = Field();
        Place(f, "wild_fixed_fire");
        Place(f, "wild_fixed_fire");
        Assert.That(E.SitesHere(f).Select(v => v.Name), Is.EqualTo(new[] { "火堆", "火堆" }), "Q1013：同区两处火堆工地同名照列");
        Assert.That(E.SitesHere(f).Select(v => v.Id).Distinct().Count(), Is.EqualTo(2), "各自独立 ID");
    }

    /// <summary>Q935-02 配对：地点许可照验——遮蔽棚只限营地（field 放置被拒，原因同原建造地点原因，不放工地）。</summary>
    [Test]
    public void Q935_02_LocationGuard_SameAsOriginalBuild()
    {
        var s = Field();
        var why = E.PlaceSite(s, "shelter").Reason;
        Assert.That(why, Is.Not.Null.And.Not.Empty);
        Assert.That(E.SitesHere(s), Is.Empty, "被拒不放工地");
        Assert.That(SiteFlow.Why(E, s, "shelter"), Is.EqualTo(why), "开工入口同一原因");
    }

    // ───────────── Q935-03／04、Q986、Q1015：投料 ─────────────

    /// <summary>
    /// B35A1S-Q935-03：遮蔽棚先投木材 2（0 分钟，来源只减实际 2），工地显示“木材 2/4”“植物纤维 0/4”，不自动开工；结果“已投入木材×2。”；存档读档后工地与材料原样。
    /// </summary>
    [Test]
    public void Q935_03_PartialInvest_Shows2Of4_NoAutoStart_SurvivesSave()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 3, ItemInstance.Carried);
        var site = Place(s, "shelter");
        var (t0, xp0) = (s.GameMinute, s.Skills["crafting"].Xp);
        Ok(E.InvestSite(s, site, "wood", 2));
        Assert.That(s.GameMinute, Is.EqualTo(t0), "投料 0 分钟（construction.inputMinutes 0）");
        Assert.That(s.Skills["crafting"].Xp, Is.EqualTo(xp0), "投料无经验");
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(1), "来源只减实际 2");
        Assert.That(Sum(s, "wood", ItemInstance.SiteOwner("camp", site)), Is.EqualTo(2), "材料实物在这处工地");
        Assert.That(Lines(View(s, site)), Is.EqualTo(new[] { "木材 2/4", "植物纤维 0/4" }));
        Assert.That(s.Main, Is.Null, "不自动开工");
        Assert.That(s.Log[^1].Text, Is.EqualTo(Fill(Copy("invested"), ("物品清单", "木材×2"))));

        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(Lines(E.SiteViewHere(t, site)!), Is.EqualTo(new[] { "木材 2/4", "植物纤维 0/4" }), "正常保存继续保留工地");
        Assert.That(t.NextSiteId, Is.EqualTo(s.NextSiteId));
    }

    /// <summary>
    /// B57-Q1015-01②③、B35A1S-Q935-04：剩 1 份收到投 2 份报“最多可投1份。”且此笔不投；已投齐报“已满”；不需要的物品被拒；
    /// 工地不在当前区或已不存在报“设施不存在”。失败不部分搬入。
    /// </summary>
    [Test]
    public void Q1015_TooMany_Full_Missing_NoPartialMove()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 6, ItemInstance.Carried);
        E.CreateItems(s, "stone", 1, ItemInstance.Carried);
        var site = Place(s, "shelter");
        Ok(E.InvestSite(s, site, "wood", 3));
        var r = E.InvestSite(s, site, "wood", 2);
        Assert.That(r.Reason, Is.EqualTo(Fill(Snip("tooMany"), ("n", 1))), "剩 1 份收到 2 份整笔拒");
        Assert.That(Sum(s, "wood", ItemInstance.SiteOwner("camp", site)), Is.EqualTo(3), "此笔不投");
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(3));
        Ok(E.InvestSite(s, site, "wood", 1));
        Assert.That(E.InvestSite(s, site, "wood", 1).Reason, Is.EqualTo(Snip("full")), "已投齐报已满");
        Assert.That(E.InvestSite(s, site, "stone", 1).Ok, Is.False, "不收无关物（Q935-04）");
        Assert.That(Sum(s, "stone", ItemInstance.Carried), Is.EqualTo(1));
        Assert.That(E.InvestSite(s, 999, "wood", 1).Reason, Is.EqualTo(Snip("missingOrOutOfZone")), "工地不存在");

        E.DebugTeleport(s, "field");
        Assert.That(E.InvestSite(s, site, "fiber", 1).Reason, Is.EqualTo(Snip("missingOrOutOfZone")), "离开当前区");
        Assert.That(E.DemolishSite(s, site).Reason, Is.EqualTo(Snip("missingOrOutOfZone")), "不能远程拆除退料（Q935-11）");
    }

    /// <summary>
    /// B57-Q986-01：投入材料不能点的原因按实际：已投齐“已满”；有缺口没来源“没有可用的{物名}”；行动进行中“行动进行中，暂不能整理物品”。
    /// 配对：有来源、空闲时可点（null），数量窗上限＝min(缺口, 可投)。
    /// </summary>
    [Test]
    public void Q986_DisabledReasons_ByActualCause()
    {
        var reasons = Q982["materialDisabledReasons"]!;
        var s = Camp();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 3, s.Ground);
        var site = Place(s, "shelter");
        Assert.That(E.SiteInvestBlocked(s, site, "fiber"), Is.Null, "配对：有来源、空闲可点");
        Assert.That(E.SiteInvestMax(s, site, "fiber"), Is.EqualTo(3), "上限＝min(缺口4, 地面3)");
        Ok(E.InvestSite(s, site, "wood", 4));
        Assert.That(E.SiteInvestBlocked(s, site, "wood"), Is.EqualTo((string)reasons["full"]!));
        Ok(E.InvestSite(s, site, "fiber", 3));
        Assert.That(E.SiteInvestBlocked(s, site, "fiber"), Is.EqualTo(Fill((string)reasons["noSource"]!, ("物名", "植物纤维"))));
        E.CreateItems(s, "fiber", 1, s.Ground);
        Start(s, ActionRequest.Wait(30));
        Assert.That(E.SiteInvestBlocked(s, site, "fiber"), Is.EqualTo((string)reasons["busy"]!));
        Assert.That(E.InvestSite(s, site, "fiber", 1).Reason, Is.EqualTo((string)reasons["busy"]!), "提交时同样拒");
        Assert.That(E.DemolishSite(s, site).Reason, Is.EqualTo((string)reasons["busy"]!), "拆除也要完全空闲（Q935-07）");
    }

    // ───────────── Q987：拖放 ─────────────

    /// <summary>
    /// B57-Q987-01：配方不需要的物品、已投齐的材料拖进工地卡——不高亮、松手不提示（静默拒绝），物品不扣。
    /// 配对：仍有缺口的合法材料可投，普通松手默认 1、Shift 上限＝min(缺口, 这张卡数量)。
    /// </summary>
    [Test]
    public void Q987_InvalidDrop_Silent_ValidDrop_CappedByShortfall()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 6, s.Ground);
        E.CreateItems(s, "stone", 2, s.Ground);
        var site = Place(s, "shelter");
        var to = DropTarget.Parse($"site:{site}")!;

        var stone = E.ResolveDrop(s, DropSource.Parse("card:camp|stone")!, to);
        Assert.That((stone.Ok, stone.Silent, stone.Reason), Is.EqualTo((false, true, "")), "不需要的物品：静默");
        var wood = E.ResolveDrop(s, DropSource.Parse("card:camp|wood")!, to);
        Assert.That((wood.Ok, wood.Verb, wood.MaxQuantity, wood.Label), Is.EqualTo((true, DropVerb.InvestSite, 4, Fill(Copy("quantityTitle"), ("物名", "木材")))),
            "合法材料：上限＝min(缺口4, 这张卡6)；数量窗标题 copy.quantityTitle");
        Assert.That(wood.Instant!.Count, Is.EqualTo(1), "普通松手默认 1 份（S07 Q935“原默认1／Shift数量”）");
        Ok(E.DoInstant(s, wood.Instant));
        Assert.That(Lines(View(s, site))[0], Is.EqualTo("木材 1/4"));

        Ok(E.DoInstant(s, InstantRequest.SiteInvest(First(s, "wood", "camp").InstanceId, site, 3)));
        Assert.That(Lines(View(s, site))[0], Is.EqualTo("木材 4/4"));
        var full = E.ResolveDrop(s, DropSource.Parse("card:camp|wood")!, to);
        Assert.That((full.Ok, full.Silent), Is.EqualTo((false, true)), "已投齐：静默");
        Assert.That(Sum(s, "wood", "camp"), Is.EqualTo(2), "被拒不扣");
        Assert.That(Sum(s, "stone", "camp"), Is.EqualTo(2));
    }

    // ───────────── Q935-05／06、Q984、Q985：开工、停工、续建 ─────────────

    /// <summary>
    /// B35A1S-Q935-05／06、B57-Q984-01：齐料仍要玩家点开始（单人原速度）；施工一半主动退出——工地、材料、已做基础工作量保留，不出停止提示；
    /// 其他行动期间进度不涨；回来“继续建造”只做剩余工作量，完工一次核销本工地材料、建成、移除工地。
    /// </summary>
    [Test]
    public void Q935_05_06_Q984_StopKeepsEverything_ResumeRemaining()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 4, ItemInstance.Carried);
        var site = Place(s, "shelter");
        InvestAll(s, site);
        Assert.That(View(s, site).Complete, Is.True, "起点核对：齐料");
        Assert.That(s.Main, Is.Null, "齐料也不自动开工");

        Ok(E.Start(s, ActionRequest.BuildSite("shelter", site)));
        Assert.That((View(s, site).Badge, View(s, site).Working), Is.EqualTo(((string)Q935["construction"]!["stageLabels"]!["working"]!, true)));
        Steps(s, 6);   // 30 分钟（6 段 × 5 分钟）
        var done = s.Locations["camp"].Facility.Sites.Single().DoneWork;
        Assert.That(done, Is.GreaterThan(0).And.LessThan(120), "起点核对：施工一半");
        var log = s.Log.Count;
        Ok(E.Cancel(s));
        Assert.That(s.Log.Count, Is.EqualTo(log), "Q984：主动退出不出停止提示（constructionExit.resultMessage null）");
        Assert.That(s.Main, Is.Null);
        var v = View(s, site);
        Assert.That((v.Badge, v.Started, v.Complete), Is.EqualTo(((string)Q935["construction"]!["stageLabels"]!["pendingOrStopped"]!, true, true)), "回未完工，材料与进度保留");
        Assert.That(s.Locations["camp"].Facility.Sites.Single().DoneWork, Is.EqualTo(done), "进度保留");
        Assert.That(s.Items.Where(i => i.Owner == ItemInstance.SiteOwner("camp", site)).All(i => i.ReservedBy == null), Is.True, "停工解开预留");

        Start(s, ActionRequest.Wait(60));
        Run(s);
        Assert.That(s.Locations["camp"].Facility.Sites.Single().DoneWork, Is.EqualTo(done), "做别的事时工程进度不自动涨（Q935-05）");

        var t1 = s.GameMinute;
        Ok(E.Start(s, ActionRequest.BuildSite("shelter", site)));
        Run(s);
        Assert.That(s.Locations["camp"].Facility.ShelterBuilt, Is.True, "续建完工");
        Assert.That(s.Locations["camp"].Facility.Sites, Is.Empty, "完工移除工地");
        Assert.That((Sum(s, "wood"), Sum(s, "fiber")), Is.EqualTo((0, 0)), "只核销一次本工地材料（不重扣料）");
        Assert.That(s.GameMinute - t1, Is.LessThan(120), "只做剩余工作量（不重做整份）");
        Assert.That(s.GameMinute - t1 + 30, Is.GreaterThanOrEqualTo(120), "也不折成免费余量：前后共做满一份");
    }

    /// <summary>
    /// B57-Q985-01、B35A1S-Q935-07：阈值自动暂停而主施工没退出时，工地仍写“施工中”；暂停中投料、拆除被拒（先合法退出）；退出后角标“未完工”，累计进度保留。
    /// </summary>
    [Test]
    public void Q985_AutoPaused_StillWorking_ExitThenIdle()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 4, ItemInstance.Carried);
        var site = Place(s, "shelter");
        InvestAll(s, site);
        SetStats(s, 100, 80, 20.3, 90, 90, 60);
        Ok(E.Start(s, ActionRequest.BuildSite("shelter", site)));
        Assert.That(Run(s, autoResume: false), Is.EqualTo(SegmentStatus.Paused), "起点核对：水分越 20 阈值自动暂停");
        Assert.That(s.Main!.Status, Is.EqualTo(ActionStatus.Paused));
        Assert.That(View(s, site).Badge, Is.EqualTo((string)Q982["card"]!["runningAndAutoPausedUnexited"]!), "自动暂停仍施工中");
        Assert.That(E.InvestSite(s, site, "wood", 1).Ok, Is.False, "暂停中不能 0 分钟投料绕过");
        Assert.That(E.DemolishSite(s, site).Ok, Is.False, "暂停中不能拆");
        var done = s.Locations["camp"].Facility.Sites.Single().DoneWork;
        Ok(E.Cancel(s));
        Assert.That(View(s, site).Badge, Is.EqualTo((string)Q982["card"]!["badges"]![0]!), "退出后未完工");
        Assert.That(s.Locations["camp"].Facility.Sites.Single().DoneWork, Is.EqualTo(done), "累计进度保留");
    }

    // ───────────── Q982：进度 ─────────────

    /// <summary>
    /// B57-Q982-01：进度百分数向下取整（累计 40.8% 写“进度40%”）；续建时中央行动条显示整座工程累计进度（不是本次占比）。
    /// 起点直接写工地已做基础工作量 49 分钟（120 分钟的 40.83%），只为造出 40.8% 这一档。
    /// </summary>
    [Test]
    public void Q982_PercentFloor_CentralShowsCumulative()
    {
        Assert.That(GameEngine.SitePercent(0.408), Is.EqualTo(40));
        Assert.That(GameEngine.SitePercent(0.999), Is.EqualTo(99), "不进位到 100");
        var s = Camp();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 4, ItemInstance.Carried);
        var site = Place(s, "shelter");
        InvestAll(s, site);
        s.Locations["camp"].Facility.Sites.Single().DoneWork = 49;
        Assert.That(View(s, site).ProgressText, Is.EqualTo(Fill((string)Q982["card"]!["progress"]!, ("n", 40))));
        Assert.That(View(s, site).Started, Is.True, "按钮写继续建造");
        Ok(E.Start(s, ActionRequest.BuildSite("shelter", site)));
        Assert.That(s.Main!.BaseWorkMinutes, Is.EqualTo(71).Within(1e-9), "剩余基础工作量 120−49（照装备倍率 ×1）");
        Assert.That(E.SiteProgressOf(s, s.Main)!.Value, Is.EqualTo(49.0 / 120).Within(1e-9), "中央条显示累计进度");
        E.Advance(s);
        Assert.That(E.SiteProgressOf(s, s.Main)!.Value, Is.GreaterThan(49.0 / 120), "推进后累计进度上涨");
    }

    // ───────────── Q935-08／09：拆除 ─────────────

    /// <summary>
    /// B35A1S-Q935-08／09：未完工拆除 0 分钟，本工地实际已投材料原实物退回工程所在区地面（保留期限），清进度与工地；结果句照合同。
    /// 空工地拆除只移除、写“已拆除{设施名}。”，不造材料。放置、投料、停止、拆除都无经验。
    /// </summary>
    [Test]
    public void Q935_08_09_Demolish_ReturnsActualToGround_NoXp()
    {
        var s = Camp();
        var woods = E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        foreach (var w in woods) w.ExpiresAt = s.GameMinute + 500;
        var site = Place(s, "shelter");
        var xp0 = s.Skills["crafting"].Xp;
        Ok(E.InvestSite(s, site, "wood", 2));
        var t0 = s.GameMinute;
        Ok(E.DemolishSite(s, site));
        Assert.That(s.GameMinute, Is.EqualTo(t0), "0 分钟");
        Assert.That(s.Locations["camp"].Facility.Sites, Is.Empty, "工地与进度清除");
        var back = s.Items.Where(i => i.ItemId == "wood").ToList();
        Assert.That(back.Select(i => (i.Owner, i.Count, i.ExpiresAt)), Is.EqualTo(new[] { ("camp", 2, (int?)(t0 + 500)) }), "原实物退回本区地面，期限不变");
        Assert.That(s.Log[^1].Text, Is.EqualTo(Fill(Copy("demolishedWithMaterials"), ("设施名", "遮蔽棚"), ("地点", E.ZoneName(s, "camp")), ("物品清单", "木材×2"))));
        Assert.That(s.Skills["crafting"].Xp, Is.EqualTo(xp0), "无经验");

        var empty = Place(s, "shelter");
        var items = s.Items.Sum(i => i.Count);
        Ok(E.DemolishSite(s, empty));
        Assert.That(s.Log[^1].Text, Is.EqualTo(Fill(Copy("demolishedEmpty"), ("设施名", "遮蔽棚"))));
        Assert.That(s.Items.Sum(i => i.Count), Is.EqualTo(items), "空工地不造材料");
    }

    // ───────────── Q980：校验失败保留工地 ─────────────

    /// <summary>
    /// B57-Q980-01：开工校验没通过（场地变得不合法：未实际到访）——拒绝写“{配方名}未完成：{实际原因}。无经验。”，工地、材料原样，不开工、不扣料；
    /// 完工校验没通过同样保留工地、材料与累计进度。配对 B57-Q980-02：条件恢复后同一工地完工只核销本工地材料、生成一座、发一次经验（野外火堆制造经验 3，B22e 同值）。
    /// </summary>
    [Test]
    public void Q980_ValidationFailureKeepsSite_ThenCompletesOnce()
    {
        var s = Field();
        E.CreateItems(s, "stone", 8, s.Ground);
        E.CreateItems(s, "wood", 4, s.Ground);
        var a = Place(s, "wild_fixed_fire");
        var b = Place(s, "wild_fixed_fire");
        InvestAll(s, a);
        InvestAll(s, b);
        var rc = Cfg.Recipes.Single(r => r.Id == "wild_fixed_fire");
        var failText = (string)Q980["failedConstruction"]!["failureText"]!;

        s.Locations["field"].Visited = false;
        var why = E.WildFireSiteReasons(s).Single();
        var t0 = s.GameMinute;
        var r = E.Start(s, ActionRequest.BuildSite("wild_fixed_fire", a));
        Assert.That(r.Reason, Is.EqualTo(Fill(failText, ("配方名", rc.Name), ("实际原因", why))));
        Assert.That((s.Main, s.GameMinute), Is.EqualTo(((ActionState?)null, t0)), "不开工、不耗时");
        Assert.That(Lines(View(s, a)), Is.EqualTo(new[] { "石块 4/4", "木材 2/2" }), "材料保留");

        s.Locations["field"].Visited = true;
        Ok(E.Start(s, ActionRequest.BuildSite("wild_fixed_fire", a)));
        Steps(s, 3);
        s.Locations["field"].Visited = false;
        var xp0 = s.Skills["crafting"].Xp;
        Run(s);
        Assert.That(s.Log.Last(l => l.Kind == nameof(GameEventKind.ActionAborted)).Text, Is.EqualTo(Fill(failText, ("配方名", rc.Name), ("实际原因", why))), "完工校验失败句");
        Assert.That(E.SitesHere(s).Select(v => v.Id), Is.EqualTo(new[] { a, b }), "工地保留");
        Assert.That(Lines(View(s, a)), Is.EqualTo(new[] { "石块 4/4", "木材 2/2" }), "材料保留");
        Assert.That(View(s, a).Started, Is.True, "累计进度保留");
        Assert.That(s.Skills["crafting"].Xp, Is.EqualTo(xp0), "无经验");
        Assert.That(E.FiresIn(s, "field"), Is.Empty);

        s.Locations["field"].Visited = true;
        Ok(E.Start(s, ActionRequest.BuildSite("wild_fixed_fire", a)));
        var lv0 = s.Skills["crafting"].Level;
        Run(s);
        Assert.That(E.FiresIn(s, "field").Count(), Is.EqualTo(1), "生成一座");
        Assert.That(E.SitesHere(s).Select(v => v.Id), Is.EqualTo(new[] { b }), "只移除这处工地");
        Assert.That(Lines(View(s, b)), Is.EqualTo(new[] { "石块 4/4", "木材 2/2" }), "另一处工地材料不动");
        Assert.That((Sum(s, "stone"), Sum(s, "wood")), Is.EqualTo((4, 2)), "只核销本工地材料");
        if (s.Skills["crafting"].Level == lv0) Assert.That(s.Skills["crafting"].Xp - xp0, Is.EqualTo(3), "一次经验");

        Ok(E.Start(s, ActionRequest.BuildSite("wild_fixed_fire", b)));
        Run(s);
        Assert.That(E.FiresIn(s, "field").Count(), Is.EqualTo(2), "B57-Q981-01：两处工地各建成一座");
        Assert.That(E.SitesHere(s), Is.Empty);
    }

    // ───────────── Q990：没有工地的旧开工请求 ─────────────

    /// <summary>B57-Q990-01：无工地时提交旧开工请求被拒“先放置工地并投齐材料。”，材料与游戏时间不变；配对：带齐料工地可开工。</summary>
    [Test]
    public void Q990_OldStartWithoutSite_Rejected_NoChange()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 4, ItemInstance.Carried);
        var t0 = s.GameMinute;
        var r = E.Start(s, ActionRequest.Craft("shelter"));
        Assert.That(r.Reason, Is.EqualTo((string)Q982["missingProjectReason"]!));
        Assert.That((s.GameMinute, Sum(s, "wood", ItemInstance.Carried), Sum(s, "fiber", ItemInstance.Carried), s.Main), Is.EqualTo((t0, 4, 4, (ActionState?)null)));
        Assert.That(E.SitesHere(s), Is.Empty, "不替玩家放工地");

        var site = Place(s, "shelter");
        Assert.That(E.Start(s, ActionRequest.BuildSite("shelter", site)).Reason, Is.EqualTo("缺少木材（0/4）"), "没投齐不能开工（不从背包直接扣料绕过工地）");
        InvestAll(s, site);
        Ok(E.Start(s, ActionRequest.BuildSite("shelter", site)));
    }

    // ───────────── Q1012：设施名 ─────────────

    /// <summary>B57-Q1012-01：14 条建造配方的设施名与合同 buildingDisplayNames 逐条一致，且这 14 条正是发布配置里全部走工地的配方。</summary>
    [Test]
    public void Q1012_DisplayNames_MatchContract_14Recipes()
    {
        var table = ((JObject)Q1012["buildingDisplayNames"]!).Properties().ToDictionary(p => p.Name, p => (string)p.Value!);
        Assert.That(table, Has.Count.EqualTo(14));
        var siteRecipes = Cfg.Recipes.Where(GameEngine.IsSiteRecipe).Select(r => r.Id).OrderBy(x => x).ToList();
        Assert.That(siteRecipes, Is.EqualTo(table.Keys.OrderBy(x => x).ToList()), "走工地的配方＝合同 14 条");
        foreach (var rc in Cfg.Recipes.Where(GameEngine.IsSiteRecipe))
            Assert.That(GameEngine.SiteFacilityName(rc), Is.EqualTo(table[rc.Id]), rc.Id);
    }

    // ───────────── 旧档迁移 59→60 ─────────────

    /// <summary>
    /// 59→60（开发假设，见开发记录 B57b）：旧档里进行中的建造迁成一处工地——已做基础工作量＝配方基础×已做占比，预留材料移进工地，行动绑定工地照常继续；
    /// 读档后继续推进完工，移除工地、核销材料。没有在办建造时只改版本号。
    /// </summary>
    [Test]
    public void Migrate59To60_InProgressBuild_BecomesSite_AndCompletes()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 4, ItemInstance.Carried);
        var site = Place(s, "shelter");
        InvestAll(s, site);
        Ok(E.Start(s, ActionRequest.BuildSite("shelter", site)));
        Steps(s, 6);
        // 造旧档：工地材料退成“camp 地面＋行动预留”的旧形态，拆掉工地与绑定，版本号改回 59
        var a = s.Main!;
        foreach (var it in s.Items.Where(i => i.Owner == ItemInstance.SiteOwner("camp", site))) it.Owner = "camp";
        s.Locations["camp"].Facility.Sites.Clear();
        a.SiteId = null;
        a.SiteWorkFrom = 0;
        var frac = a.WorkDone / a.BaseWorkMinutes;
        var o = JObject.Parse(SaveSerializer.Serialize(s));
        o["SchemaVersion"] = "59";

        var m = SaveSerializer.Deserialize(o.ToString(), Cfg);
        Assert.That(m.SchemaVersion, Is.EqualTo("65"));   // B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        var ms = m.Locations["camp"].Facility.Sites.Single();
        Assert.That((ms.RecipeId, ms.DoneWork), Is.EqualTo(("shelter", 120 * frac)));
        Assert.That(m.Main!.SiteId, Is.EqualTo(ms.Id));
        Assert.That(m.Items.Where(i => i.ItemId is "wood" or "fiber").Select(i => i.Owner).Distinct(), Is.EqualTo(new[] { ItemInstance.SiteOwner("camp", ms.Id) }), "预留材料移进工地");
        Assert.That(m.Items.Where(i => i.ItemId is "wood" or "fiber").All(i => i.ReservedBy == m.Main.ActionId), Is.True, "预留标记不变");
        var again = SaveSerializer.Serialize(SaveSerializer.Deserialize(SaveSerializer.Serialize(m), Cfg));
        Assert.That(again, Is.EqualTo(SaveSerializer.Serialize(m)), "幂等");

        m.SuppressEnemyApproach = true;
        Run(m);
        Assert.That(m.Locations["camp"].Facility.ShelterBuilt, Is.True);
        Assert.That(m.Locations["camp"].Facility.Sites, Is.Empty);
        Assert.That(m.Items.Count(i => i.ItemId is "wood" or "fiber"), Is.EqualTo(0));

        var n = Camp();
        var o2 = JObject.Parse(SaveSerializer.Serialize(n));
        o2["SchemaVersion"] = "59";
        var m2 = SaveSerializer.Deserialize(o2.ToString(), Cfg);
        Assert.That((m2.SchemaVersion, m2.Locations.Values.Sum(l => l.Facility.Sites.Count)), Is.EqualTo(("65", 0)), "没有在办建造只改版本号");   // B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
    }
}
