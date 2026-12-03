using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B35a2b 同伴补料内核与火堆四类投料（S14 文首 2026-11-13 Q596、2026-11-15 Q794／Q800、2026-11-17 Q939 C／Q940 A、
/// 2026-11-18 Q991／Q993／Q994、2026-11-19 Q1016／Q1018／Q1019）验收。玩家可见原句能从合同取的一律读合同
/// （b35a2-primary-q938-q939.json copy／fireCompanionInputs、b35a2-q991-q992 directPlacement、b35a2-q993-q995 snippets、
/// b35a2-q1017-q1019 snippets、b35a2b-q1016 siteInput）；合同里没有的（Q596 失败句、“同伴可用{数量}”、Q800 小片）照 S14 正文写字面量并注出处。
/// 配方数值来自发布配置（绳索 植物纤维3；遮蔽棚 木材4 植物纤维4；陶壳 黏土2＋燃料木炭1；肉干 生肉1＋盐1；谷肉炖食 谷物1＋生肉1、净水1000毫升；煅烧 木材4）。
/// </summary>
[TestFixture]
public class B35a2bCompanionSupplyTests : TestBase
{
    private const string Lin = "npc_lin_zhao";
    private const string Tang = "npc_tang_li";
    private static string Bag(string actor) => ItemInstance.CarriedOwner(actor);

    private static readonly JObject Q939 = SourceText.Contract("b35a2-primary-q938-q939.json");
    private static readonly JObject Q991 = SourceText.Contract("b35a2-q991-q992-companion-source-public-forge.json");
    private static readonly JObject Q993 = SourceText.Contract("b35a2-q993-q995-companion-fuel-copy.json");
    private static readonly JObject Q1019 = SourceText.Contract("b35a2-q1017-q1019-fuel-companion-copy.json");
    private static readonly JObject Q1016 = SourceText.Contract("b35a2b-q1016-site-companion-supply.json");

    /// <summary>S14 Q596 原句（合同未收录）。</summary>
    private const string Changed = "材料来源已变化，请重新确认。";

    private static string Fill(string template, params (string Key, object Value)[] xs) =>
        xs.Aggregate(template, (t, x) => t.Replace("{" + x.Key + "}", x.Value.ToString()));

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static int Count(GameState s, string item, string owner) => s.Items.Where(i => i.ItemId == item && i.Owner == owner).Sum(i => i.Count);

    /// <summary>营地外部区、林昭与唐黎同行（编队顺序 主角、林昭、唐黎），清掉测试用到的物品。</summary>
    private GameState Party()
    {
        var s = New();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        E.DebugRecruit(s, Tang);
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin, Tang }), "起点：两名同行、编队顺序");
        s.Items.RemoveAll(i => i.ItemId is "fiber" or "wood" or "stone" or "clay" or "raw_meat" or "salt" or "grain" or "charcoal" or "clean_water" or "dirty_water"
                               || i.ItemId.StartsWith("field_patch"));
        return s;
    }

    private string Name(GameState s, string actor) => E.ActorDisplayName(s, actor);

    /// <summary>直接造一堆（不合堆，便于构造不同期限／状态的批次起点）。</summary>
    private static ItemInstance Pile(GameState s, string item, string owner, int? expires = null, int count = 1)
    {
        var i = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = item, Count = count, Owner = owner, ExpiresAt = expires };
        s.Items.Add(i);
        return i;
    }

    private static ActionRequest Rope(bool co = false, string? key = null) =>
        new ActionRequest { Type = ActionType.Craft, TargetId = "make_rope", UseCompanions = co, SupplyKey = key };

    // ───────────── 逐字稿 ─────────────

    /// <summary>复选框、分组标题、分配句、修补包提示与合同同句；Q596 失败句、同伴可用、Q800 小片照 S14 原文。</summary>
    [Test]
    public void Copy_FromContracts()
    {
        Assert.That(GameEngine.CompanionSupplyLabel, Is.EqualTo((string)Q939["copy"]!["checkbox"]!));
        Assert.That(GameEngine.CompanionSupplyLabel, Is.EqualTo((string)Q991["directPlacement"]!["checkbox"]!));
        Assert.That(GameEngine.CompanionSupplyLabel, Is.EqualTo((string)Q1016["siteInput"]!["consentLabel"]!));
        Assert.That(GameEngine.CompanionGroupTitle("林青"), Is.EqualTo(Fill((string)Q993["snippets"]!["companionGroup"]!, ("姓名", "林青"))));
        Assert.That(GameEngine.CompanionGroupTitle("林青"), Is.EqualTo(Fill((string)Q1019["snippets"]!["companionPatchKitLocation"]!, ("姓名", "林青"))));
        Assert.That(GameEngine.CompanionTakeText("林青", "木材", 1),
            Is.EqualTo(Fill((string)Q993["snippets"]!["companionSupply"]!, ("姓名", "林青"), ("材料名", "木材"), ("数量", 1))), "Q994 例“取用林青的木材×1”");
        Assert.That(GameEngine.PatchKitHintText, Is.EqualTo((string)Q1019["snippets"]!["selectPatchKitHint"]!));
        Assert.That(GameEngine.CompanionSupplyChangedText, Is.EqualTo(Changed), "S14 Q596");
        Assert.That(GameEngine.CompanionAvailText(2), Is.EqualTo("同伴可用2"), "S14 Q596“同伴可用{数量}”");
        Assert.That(GameEngine.CompanionBatchChip("林青", 1, "保质到第2日 06:00"), Is.EqualTo("林青×1 · 保质到第2日 06:00"), "S14 Q800“{姓名}×{n} · {保质}”");
        Assert.That(GameEngine.CompanionSupplyHelpText, Does.StartWith("在手工制作或设施工作区，若同伴材料能补齐缺口，可勾选‘允许使用同伴的材料’。"), "S14 Q596 系统说明新增句");
        // Q1018：预览省去中止去向提醒——内核不再有这句
        Assert.That(SourceText.Code(Path.Combine(SourceText.Root(), "src", "Core", "Engine", "GameEngine.CompanionSupply.cs")),
            Does.Not.Contain("中止后留在{地点}地面").And.Not.Contain((string)Q1019["snippets"]!["omitCompanionInterruptionNote"]!));
    }

    // ───────────── Q596 固定配方 ─────────────

    /// <summary>
    /// Q596-A01：本人＋地面仍缺、同伴合计能补齐全部缺口才显示；补不齐、或不缺都不显示；框隐藏时可选数不计同伴（开发假设 A3）。
    /// 绳索需植物纤维3（发布配置）。
    /// </summary>
    [Test]
    public void Q596_A01_ShowOnlyWhenCompanionsCoverAll()
    {
        var s = Party();
        var rc = E.Recipe("make_rope");
        E.CreateItems(s, "fiber", 1, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 2, Bag(Lin));
        var q = E.CraftCompanionQuote(s, rc, 1, false);
        Assert.That((q.Show, q.Active, q.Takes.Count), Is.EqualTo((true, false, 0)), "能补齐：显示；未勾选不分配");
        Assert.That(q.Selectable("fiber"), Is.EqualTo(1), "未勾选只计本人");
        var on = E.CraftCompanionQuote(s, rc, 1, true);
        Assert.That((on.Show, on.Active, on.Selectable("fiber")), Is.EqualTo((true, true, 3)));

        s.Items.First(i => i.Owner == Bag(Lin)).Count = 1;   // 同伴只有1，补不齐缺2
        var cant = E.CraftCompanionQuote(s, rc, 1, true);
        Assert.That((cant.Show, cant.Active, cant.Selectable("fiber")), Is.EqualTo((false, false, 1)), "补不齐不显示、不计同伴");

        E.CreateItems(s, "fiber", 2, ItemInstance.Carried);   // 本人够3
        var enough = E.CraftCompanionQuote(s, rc, 1, true);
        Assert.That((enough.Show, enough.Takes.Count), Is.EqualTo((false, 0)), "本人已足够不显示、不取同伴");
    }

    /// <summary>Q596：未授权只用本人与地面，原缺料原因，不动同伴物（配对 Q596_A03 授权后开工）。</summary>
    [Test]
    public void Q596_Unchecked_DoesNotTouchCompanion()
    {
        var s = Party();
        E.CreateItems(s, "fiber", 1, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 2, Bag(Lin));
        var res = E.Start(s, Rope());
        Assert.That((res.Ok, res.Reason), Is.EqualTo((false, "缺少植物纤维（1/3）")));
        Assert.That(Count(s, "fiber", Bag(Lin)), Is.EqualTo(2));
    }

    /// <summary>
    /// Q596-A03／A02：勾选只更新预估（预览不搬）；开工先用本人随身与当前地面，同伴只补缺口、按编队顺序（同为无期限），
    /// 同伴那份转到本次工作地点地面并按本行动预留，不进主角背包；供料者随身真实减少。
    /// </summary>
    [Test]
    public void Q596_A03_OwnFirst_CompanionShortfallToWorkGroundReserved()
    {
        var s = Party();
        E.CreateItems(s, "fiber", 1, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 1, s.Ground);
        E.CreateItems(s, "fiber", 2, Bag(Lin));
        E.CreateItems(s, "fiber", 2, Bag(Tang));
        var q = E.CraftCompanionQuote(s, E.Recipe("make_rope"), 1, true);
        Assert.That(q.TakeTexts, Is.EqualTo(new[] { GameEngine.CompanionTakeText(Name(s, Lin), "植物纤维", 1) }), "只补缺1、先编队前的林昭");
        var before = SaveSerializer.Serialize(s);
        var p = E.Preview(s, Rope(true, q.Key));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "预览不搬物、不预留");

        var t0 = s.GameMinute;
        var res = E.Start(s, Rope(true, q.Key));
        Assert.That(res.Ok, Is.True, res.Reason);
        Assert.That(s.GameMinute, Is.EqualTo(t0));
        var id = res.ActionId!.Value;
        Assert.That(Count(s, "fiber", Bag(Lin)), Is.EqualTo(1), "林昭只出1");
        Assert.That(Count(s, "fiber", Bag(Tang)), Is.EqualTo(2), "唐黎不动");
        Assert.That(s.Items.Where(i => i.ItemId == "fiber" && i.ReservedBy == id).Sum(i => i.Count), Is.EqualTo(3));
        Assert.That(s.Items.Where(i => i.ItemId == "fiber" && i.ReservedBy == id && i.Owner == s.Ground).Sum(i => i.Count), Is.EqualTo(2), "地面1＋同伴转来1在工作地面");
        Assert.That(s.Items.Where(i => i.ItemId == "fiber" && i.ReservedBy == id && i.IsCarried).Sum(i => i.Count), Is.EqualTo(1), "本人随身1");
    }

    /// <summary>Q596-A03：开工时同伴分配与所见不同（同伴物被拿走）整次拒“材料来源已变化，请重新确认。”，什么都不变；重复请求不双扣。</summary>
    [Test]
    public void Q596_A03_ChangedSource_RejectsWhole_NoDoubleTake()
    {
        var s = Party();
        E.CreateItems(s, "fiber", 1, ItemInstance.Carried);
        var lin = E.CreateItems(s, "fiber", 2, Bag(Lin)).Single();
        E.CreateItems(s, "fiber", 2, Bag(Tang));
        var key = E.CraftCompanionQuote(s, E.Recipe("make_rope"), 1, true).Key;
        lin.Owner = "field";   // 林昭那堆已不在（造起点）
        var before = SaveSerializer.Serialize(s);
        var res = E.Start(s, Rope(true, key));
        Assert.That((res.Ok, res.Reason), Is.EqualTo((false, Changed)));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "无部分转移、无预留");

        var key2 = E.CraftCompanionQuote(s, E.Recipe("make_rope"), 1, true).Key;
        var r1 = E.Start(s, Rope(true, key2).WithRequestId("rope-1"));
        Ok(r1);
        var r2 = E.Start(s, Rope(true, key2).WithRequestId("rope-1"));
        Assert.That(r2.Duplicate, Is.True);
        Assert.That(Count(s, "fiber", Bag(Tang)), Is.EqualTo(0), "唐黎补2，只扣一次");
    }

    /// <summary>Q596-A04：取消后未消耗的同伴材料留在原工作地点地面，不退回同伴、不进主角背包。</summary>
    [Test]
    public void Q596_A04_Cancel_CompanionPartStaysOnWorkGround()
    {
        var s = Party();
        E.CreateItems(s, "fiber", 1, ItemInstance.Carried);
        E.CreateItems(s, "fiber", 2, Bag(Lin));
        var key = E.CraftCompanionQuote(s, E.Recipe("make_rope"), 1, true).Key;
        Ok(E.Start(s, Rope(true, key)));
        Ok(E.Cancel(s));
        Assert.That(Count(s, "fiber", Bag(Lin)), Is.EqualTo(0), "不退回原同伴");
        Assert.That(s.Items.Where(i => i.ItemId == "fiber" && i.ReservedBy != null).Sum(i => i.Count), Is.EqualTo(0));
        Assert.That(Count(s, "fiber", s.Ground), Is.EqualTo(3), "制作中途退出：材料全部在当前（工作）地面");
    }

    /// <summary>Q596-A02：同伴批次顺序——到期升序（无期限最后）→ 同期限编队顺序 → 同人同期限实例号。</summary>
    [Test]
    public void Q596_A02_CompanionOrder_ExpiryPartyInstance()
    {
        var s = Party();
        var now = s.GameMinute;
        var tangSoon = Pile(s, "raw_meat", Bag(Tang), now + 100);
        var linLater = Pile(s, "raw_meat", Bag(Lin), now + 300);
        var linSoon = Pile(s, "raw_meat", Bag(Lin), now + 100);
        var order = E.CompanionBatches(s, "raw_meat").Select(i => i.InstanceId).ToList();
        Assert.That(order, Has.Count.EqualTo(3));
        Assert.That(order, Is.EqualTo(new[] { linSoon.InstanceId, tangSoon.InstanceId, linLater.InstanceId }), "同期限林昭（编队在前）先于唐黎，晚到期最后");

        var salt1 = Pile(s, "salt", Bag(Tang));
        var salt2 = Pile(s, "salt", Bag(Lin));
        Assert.That(E.CompanionBatches(s, "salt").Select(i => i.InstanceId), Is.EqualTo(new[] { salt2.InstanceId, salt1.InstanceId }), "都无期限：编队顺序");
    }

    /// <summary>Q596-A02：只取同行存活同伴的合格随身——预留、锁定、借用、腐败、锅里的内容、留守／离队与死亡同伴都不算（配对：合格的一份算）。</summary>
    [Test]
    public void Q596_A02_Eligibility()
    {
        var s = Party();
        Pile(s, "raw_meat", Bag(Lin), s.GameMinute + 600);   // 合格
        Pile(s, "raw_meat", Bag(Lin), s.GameMinute + 600).ReservedBy = 999;
        Pile(s, "raw_meat", Bag(Lin), s.GameMinute - 5);   // 已腐败
        var pot = E.CreateItems(s, "pot", 1, Bag(Lin)).Single();
        Pile(s, "raw_meat", ItemInstance.ContainerOwner(pot.InstanceId), s.GameMinute + 600);   // 锅里的内容
        Pile(s, "raw_meat", ItemInstance.EquipOwner(Lin, "main_hand"), s.GameMinute + 600);   // 穿戴位（不是随身根卡）
        Pile(s, "raw_meat", Bag(Tang), s.GameMinute + 600);
        Assert.That(E.CompanionCount(s, "raw_meat"), Is.EqualTo(2), "林昭合格1＋唐黎1");
        s.Party.Remove(Tang);   // 唐黎离开同行
        Assert.That(E.CompanionCount(s, "raw_meat"), Is.EqualTo(1));
        s.Roster.Single(r => r.ActorId == Lin).Dead = true;
        Assert.That(E.CompanionCount(s, "raw_meat"), Is.EqualTo(0), "死亡同伴不供料");
    }

    // ───────────── Q1016 工地 ─────────────

    private int Shelter(GameState s)
    {
        var r = E.PlaceSite(s, "shelter");
        Ok(r);
        return r.ActionId!.Value;
    }

    /// <summary>
    /// B35A2B-Q1016-01（按发布配置改编数字：遮蔽棚木材缺4，本人1、同伴2、地面0）：显示勾选框；未勾选上限1、已勾选上限3；投3后真实剩余需求1，
    /// 0 分钟、不开工（Q1016-04）。
    /// </summary>
    [Test]
    public void Q1016_01_CheckedRaisesMax_InvestCompanion()
    {
        var s = Party();
        var site = Shelter(s);
        E.CreateItems(s, "wood", 1, ItemInstance.Carried);
        E.CreateItems(s, "wood", 2, Bag(Lin));
        Assert.That(E.SiteCompanionShown(s, site), Is.True);
        Assert.That((E.SiteInvestMax(s, site, "wood", false), E.SiteInvestMax(s, site, "wood", true)), Is.EqualTo((1, 3)));
        Assert.That(E.InvestSite(s, site, "wood", 3).Reason, Is.EqualTo("数量无效"), "未勾选最多1");
        var t0 = s.GameMinute;
        Ok(E.InvestSite(s, site, "wood", 3, null, true));
        var v = E.SiteViewHere(s, site)!;
        Assert.That(v.Materials.Single(m => m.ItemId == "wood").Shortfall, Is.EqualTo(1));
        Assert.That((Count(s, "wood", Bag(Lin)), s.GameMinute, s.Main), Is.EqualTo((0, t0, (ActionState?)null)), "部分补料不启动施工");
    }

    /// <summary>B35A2B-Q1016-02：本人与地面都没有——未勾选“没有可用的木材”，勾选后可投；同伴没有相关材料时不显示框。</summary>
    [Test]
    public void Q1016_02_NoOwn_CheckedOnly_NotShownWithoutRelated()
    {
        var s = Party();
        var site = Shelter(s);
        E.CreateItems(s, "stone", 3, Bag(Lin));
        Assert.That(E.SiteCompanionShown(s, site), Is.False, "同伴只有石块（遮蔽棚不需要）");
        E.CreateItems(s, "wood", 2, Bag(Lin));
        Assert.That(E.SiteCompanionShown(s, site), Is.True);
        Assert.That(E.SiteInvestBlocked(s, site, "wood", false), Is.EqualTo(Fill((string)Q1016["siteInput"]!["noSourceWithoutConsent"]!, ("物名", "木材"))));
        Assert.That(E.SiteInvestBlocked(s, site, "wood", true), Is.Null);
        Ok(E.InvestSite(s, site, "wood", 2, null, true));
    }

    /// <summary>
    /// B35A2B-Q1016-03：按钮按 随身 → 地面 → 同伴，同伴真实最临期批次优先；拖卡只认被拖的本人／地面卡（同伴卡拖入按原拒绝）。
    /// </summary>
    [Test]
    public void Q1016_03_Order_CarriedGroundThenEarliestCompanion_DragOnlyOwn()
    {
        var s = Party();
        var site = Shelter(s);
        E.CreateItems(s, "wood", 1, ItemInstance.Carried);
        E.CreateItems(s, "wood", 1, s.Ground);
        var lin = E.CreateItems(s, "wood", 1, Bag(Lin)).Single();
        var tang = E.CreateItems(s, "wood", 1, Bag(Tang)).Single();
        tang.ExpiresAt = s.GameMinute + 600;   // 唐黎那份更临期（造起点）
        Ok(E.InvestSite(s, site, "wood", 3, null, true));
        Assert.That((Count(s, "wood", ItemInstance.Carried), Count(s, "wood", s.Ground), Count(s, "wood", Bag(Tang)), Count(s, "wood", Bag(Lin))),
            Is.EqualTo((0, 0, 0, 1)), "随身1、地面1、同伴最临期的唐黎1");
        var drag = E.DoInstant(s, InstantRequest.SiteInvest(lin.InstanceId, site, 1));
        Assert.That(drag.Ok, Is.False, "拖卡只认本人与地面");
        Assert.That(Count(s, "wood", Bag(Lin)), Is.EqualTo(1));
    }

    // ───────────── Q596／Q940 陶窑 ─────────────

    /// <summary>
    /// Q940 A／Q596：陶壳（黏土2＋本座燃料木炭1）本人黏土1、同伴1——显示供料（只看原料）；本座燃料0时“燃料不足，先添加木炭。”独立阻止，不取同伴；
    /// 添燃料后授权投料，同伴黏土直接进本批（配对：未授权按原缺料句）。
    /// </summary>
    [Test]
    public void Q940_Kiln_RawOnly_FuelSeparate_CompanionIntoBatch()
    {
        var s = Party();
        E.DebugBuildAllWorkshops(s);
        E.DebugLearnAllKnowledge(s);
        s.Skills["crafting"].Level = 3;
        var rc = E.Recipe("ex_ceramic_shell");
        E.CreateItems(s, "clay", 1, ItemInstance.Carried);
        var lin = E.CreateItems(s, "clay", 1, Bag(Lin)).Single();
        var q = E.StationCompanionQuote(s, rc, 1, true);
        Assert.That((q.Show, q.Active), Is.EqualTo((true, true)));
        Assert.That(E.StationBatchBlocked(s, rc, 1, true), Is.EqualTo("燃料不足，先添加木炭。"), "Q940：燃料另验");
        var before = SaveSerializer.Serialize(s);
        Assert.That(E.StartStationBatch(s, rc.Id, null, 1, true, q.Key).Ok, Is.False);
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "不先取同伴原料再因缺燃料失败");
        E.DebugStationFuel(s, "kiln", "charcoal", 1);
        Assert.That(E.StationBatchBlocked(s, rc, 1, false), Is.EqualTo("缺少黏土（1/2，只取随身与当前地面）"));
        var res = E.StartStationBatch(s, rc.Id, null, 1, true, E.StationCompanionQuote(s, rc, 1, true).Key);
        Ok(res);
        var batch = E.StationBatchesHere(s, "kiln").Single();
        Assert.That(E.StationBatchInputs(s, s.Ground, batch).Sum(i => i.Count), Is.EqualTo(2));
        Assert.That(E.StationBatchInputs(s, s.Ground, batch).Any(i => i.InstanceId == lin.InstanceId), Is.True, "同伴那份真实实例进本批");
        Assert.That(Count(s, "clay", Bag(Lin)), Is.EqualTo(0));
    }

    // ───────────── Q794／Q800 晾架 ─────────────

    /// <summary>
    /// B35-Q794-01／Q800-01：肉干（生肉1＋盐1）本人有盐、同伴有生肉——来源区显示供料；勾选后同伴批在本人之后“{姓名}×{n} · {保质}”，另有分配句；
    /// 确认后同伴生肉迁入晾制位（配对：未授权按原缺料句）。
    /// </summary>
    [Test]
    public void Q794_Drying_CompanionChip_AndLoad()
    {
        var s = Party();
        E.DebugBuildAllWorkshops(s);
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        E.CreateItems(s, "salt", 1, ItemInstance.Carried);
        var meat = E.CreateItems(s, "raw_meat", 1, Bag(Lin)).Single();
        var off = E.DryingPreview(s, "dry_meat", null, false);
        Assert.That((off.CompanionShown, off.Ok), Is.EqualTo((true, false)));
        Assert.That(off.Reason, Does.StartWith("缺少生肉"));
        var o = E.DryingPreview(s, "dry_meat", null, true);
        Assert.That(o.Ok, Is.True, o.Reason);
        Assert.That(o.Sources, Has.Count.EqualTo(2), "按配方材料顺序：生肉（只有同伴批）、盐（本人）");
        Assert.That(o.Sources[0], Is.EqualTo($"{Name(s, Lin)}×1 · 新鲜度100%"), "Q800：同伴批小片“{姓名}×{n} · {保质}”");   // B58 改期望（S06 Q1000／B53B-Q1000-01：刚生成的生肉新鲜度100%）：原 StartsWith「{姓名}×1 · 保质到」
        Assert.That(o.Sources[1], Does.StartWith("随身盐×1"));
        Assert.That(o.CompanionTexts, Is.EqualTo(new[] { GameEngine.CompanionTakeText(Name(s, Lin), "生肉", 1) }));
        Ok(E.StartDrying(s, "dry_meat", null, null, o.SourceKey, true));
        Assert.That(meat.Owner, Does.StartWith("drying:"), "同伴生肉迁入晾制位");
        Assert.That(Count(s, "raw_meat", Bag(Lin)), Is.EqualTo(0));
    }

    // ───────────── Q939 火堆／柴炉四类 ─────────────

    /// <summary>营地火堆燃烧、锅放进火堆并装净水 units 份（每份100毫升）；学会全部知识、烹饪5级。</summary>
    private (GameState s, ItemInstance pot) FirePot(int units)
    {
        var s = Party();
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        var pot = s.Items.First(i => i.ItemId == "pot");
        E.DebugGive(s, "clean_water", units, s.Ground);
        Ok(E.DoInstant(s, InstantRequest.FillPot(s.Items.First(i => i.ItemId == "clean_water" && i.Owner == s.Ground).InstanceId, pot.InstanceId, units)));
        if (pot.IsCarried) Ok(E.DoInstant(s, InstantRequest.Drop(pot.InstanceId, 1)));
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var f = s.Locations["camp"].Facility;
        f.FireLit = true;
        f.FuelMinutes = 240;
        return (s, pot);
    }

    /// <summary>
    /// B35A2-Q939-01／02／06、Q994-01：谷肉炖食（谷物1＋生肉1、本锅净水1000毫升）本人地面有谷物、同伴有生肉——勾选后同页分配“地面谷物×1、取用{姓名}的生肉×1”，
    /// 投料后生肉在锅里、同伴随身减少；锅水只按本锅预留（不从同伴补水）。配对：未授权沿原缺料句。
    /// </summary>
    [Test]
    public void Q939_PotRecipe_CompanionShortfall()
    {
        var (s, pot) = FirePot(10);
        E.CreateItems(s, "grain", 1, s.Ground);
        var meat = E.CreateItems(s, "raw_meat", 1, Bag(Lin)).Single();
        var off = E.PotRecipeOptions(s, pot, false).Single(o => o.ProcessId == "pot_stew");
        Assert.That((off.CompanionShown, off.Ok, off.Reason), Is.EqualTo((true, false, "缺少生肉（随身与当前地面0/1）")));
        var on = E.PotRecipeOptions(s, pot, true).Single(o => o.ProcessId == "pot_stew");
        Assert.That(on.Ok, Is.True, on.Reason);
        Assert.That(on.Sources, Is.EqualTo(new[] { "地面谷物×1", GameEngine.CompanionTakeText(Name(s, Lin), "生肉", 1) }), "Q994：本人／地面原格式，同伴取用句");
        var req = InstantRequest.LoadPotRecipe("pot_stew", pot.InstanceId);
        req.UseCompanions = true;
        req.SupplyKey = on.SupplyKey;
        Ok(E.DoInstant(s, req));
        Assert.That(meat.Owner, Is.EqualTo(ItemInstance.ContainerOwner(pot.InstanceId)));
        Assert.That(Count(s, "raw_meat", Bag(Lin)), Is.EqualTo(0));
        var proc = E.AllProcesses(s).Single(p => p.InputInstanceIds != null);
        Assert.That(proc.ReservedWaterMl, Is.EqualTo(1000), "Q939-06：本锅真实净水预留1000毫升（水煮1000保持）");
        Assert.That(E.PotUnits(s, pot.InstanceId), Is.EqualTo(10), "锅水未从别处补");
    }

    /// <summary>
    /// B35A2-Q939-01／06、Q994-01：煅烧木炭本人随身木材2、同伴2——勾选后将取“随身木材×2、取用{姓名}的木材×2”，确认后一批4份进加工位、同伴随身减少；
    /// 煅烧木材是原料，火堆燃料分钟不变。配对：未授权“木材不足”。
    /// </summary>
    [Test]
    public void Q939_Charcoal_CompanionWood_NotFuel()
    {
        var s = Party();
        var f = s.Locations["camp"].Facility;
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        E.CreateItems(s, "wood", 2, Bag(Lin));
        var off = E.CharcoalLoadPreview(s, null, false);
        Assert.That((off.Ok, off.CompanionShown), Is.EqualTo((false, true)));
        var info = E.CharcoalLoadPreview(s, null, true);
        Assert.That(info.Ok, Is.True, info.Reason);
        Assert.That(info.Sources, Is.EqualTo(new[] { "随身木材×2", GameEngine.CompanionTakeText(Name(s, Lin), "木材", 2) }));
        Assert.That(info.Plan.Picks.Select(p => p.Actor), Is.EqualTo(new string?[] { null, Lin }));
        var fuel = f.FuelMinutes;
        var req = InstantRequest.LoadCharcoal(info.Plan);
        req.UseCompanions = true;
        Ok(E.DoInstant(s, req));
        Assert.That(Count(s, "wood", Bag(Lin)), Is.EqualTo(0));
        Assert.That(s.Items.Where(i => i.ItemId == "wood" && i.InFacility).Sum(i => i.Count), Is.EqualTo(4));
        Assert.That(f.FuelMinutes, Is.EqualTo(fuel), "不把煅烧木材又算燃料");
    }

    /// <summary>
    /// B35A2-Q991-01／02、Q939-05／07：手动放物——未授权同伴生肉不能放（原句）；授权后即使本人也有生肉也能明确放同伴那份，只扣同伴；
    /// 同伴整锅连水一起放进另一加工位；取出到火堆所在区地面，不还同伴。
    /// </summary>
    [Test]
    public void Q991_DirectPlacement_CompanionFoodAndWholePot_TakeOutToGround()
    {
        var s = Party();
        var f = s.Locations["camp"].Facility;
        f.FireLit = true;
        f.FuelMinutes = 240;
        s.Items.RemoveAll(i => i.ItemId == "pot");
        E.CreateItems(s, "raw_meat", 1, ItemInstance.Carried);
        var meat = E.CreateItems(s, "raw_meat", 1, Bag(Lin)).Single();
        var no = E.DoInstant(s, InstantRequest.PutInFireSlot(meat.InstanceId, 0));
        Assert.That((no.Ok, no.Reason), Is.EqualTo((false, "只能放入随身或当前地面的物品")));
        var put = InstantRequest.PutInFireSlot(meat.InstanceId, 0);
        put.UseCompanions = true;
        Ok(E.DoInstant(s, put));
        Assert.That((Count(s, "raw_meat", Bag(Lin)), Count(s, "raw_meat", ItemInstance.Carried)), Is.EqualTo((0, 1)), "只扣所选同伴那份");
        Assert.That(E.FireSlots(s, s.Ground)[0]!.InstanceId, Is.EqualTo(meat.InstanceId));

        var pot = E.CreateItems(s, "pot", 1, Bag(Tang)).Single();
        var water = E.CreateItems(s, "clean_water", 3, ItemInstance.ContainerOwner(pot.InstanceId)).Single();
        var potReq = InstantRequest.PutInFireSlot(pot.InstanceId, 1);
        potReq.UseCompanions = true;
        Ok(E.DoInstant(s, potReq));
        Assert.That((pot.InFacility, water.Owner, water.Count), Is.EqualTo((true, ItemInstance.ContainerOwner(pot.InstanceId), 3)), "整锅连水迁入");

        Ok(E.DoInstant(s, InstantRequest.TakeOut(meat.InstanceId, s.Ground)));
        Assert.That(meat.Owner, Is.EqualTo(s.Ground), "Q939-07：取出到火堆所在区地面，不自动还同伴");
    }

    // ───────────── Q1019 现场修补 ─────────────

    /// <summary>
    /// B35A2-Q1019-01（开发假设 A2）：本人与地面没有可用修补包时才显示同伴的包；默认规则在同伴包里挑；开工只拆出这一包转到当前地面锁定，同伴随身少1。
    /// 配对：本人有包时不显示，明确选同伴包按 Q596 重验句拒。
    /// </summary>
    [Test]
    public void Q1019_CompanionPatch_OnlyWhenNoOwnPack()
    {
        var s = Party();
        E.DebugLearnAllKnowledge(s);
        var tool = E.CreateItems(s, "machete", 1, ItemInstance.Carried).Single();
        tool.Quality = "white";
        tool.Durability = tool.MaxDurability!.Value * 0.2;
        var linPacks = E.CreateItems(s, "field_patch", 2, Bag(Lin)).Single();
        Assert.That(E.CompanionPatchShown(s, tool.InstanceId), Is.True);
        Assert.That(E.FieldPatchBlocked(s, tool.InstanceId, null, false, out _, out _, out _), Is.EqualTo("没有可用的野外修补包（随身或当前地面）"));
        Assert.That(E.FieldPatchBlocked(s, tool.InstanceId, null, true, out _, out var pick, out _), Is.Null);
        Assert.That(pick!.InstanceId, Is.EqualTo(linPacks.InstanceId));
        var req = new ActionRequest { Type = ActionType.Craft, TargetId = GameEngine.FieldPatchRepairId, InstanceId = tool.InstanceId, UseCompanions = true };
        var res = E.Start(s, req);
        Ok(res);
        Assert.That(Count(s, "field_patch", Bag(Lin)), Is.EqualTo(1), "只拆一包");
        var used = E.FindItem(s, s.Main!.PatchInstanceId!.Value)!;
        Assert.That((used.Owner, used.Count, s.Main.LockedItemIds.Contains(used.InstanceId)), Is.EqualTo((s.Ground, 1, true)), "转到本次工作地点地面并锁定");

        var t = Party();
        E.DebugLearnAllKnowledge(t);
        var tool2 = E.CreateItems(t, "machete", 1, ItemInstance.Carried).Single();
        tool2.Quality = "white";
        tool2.Durability = tool2.MaxDurability!.Value * 0.2;
        E.CreateItems(t, "field_patch", 1, t.Ground);
        var mate = E.CreateItems(t, "field_patch", 1, Bag(Lin)).Single();
        Assert.That(E.CompanionPatchShown(t, tool2.InstanceId), Is.False, "本人／地面有可用包不显示");
        Assert.That(E.FieldPatchBlocked(t, tool2.InstanceId, mate.InstanceId, true, out _, out _, out _), Is.EqualTo(Changed));
    }
}
