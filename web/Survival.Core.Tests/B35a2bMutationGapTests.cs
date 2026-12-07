using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B35a2b 变异测试补测（基线 b3309ccf..2fb75e33 第一次 69.9%，存活／无覆盖逐条处理见开发记录“变异测试”节）。
/// 期望值出处：S14 文首 2026-11-13 Q596（只补缺口、同伴顺序、显示条件、原子重验失败句）、2026-11-15 Q794／Q800、2026-11-17 Q939 C／Q940 A、
/// 2026-11-19 Q1016 A／Q1019 A；S11 Q113（煅烧明细重验）、Q214（晾制预览变了要求重新确认）、§Q924 B（余料补投）；
/// 开发假设 A2（修补包）、A4（木炭拒绝标签）、A5（锅食谱日志同伴部分）见开发记录“暂用文案与次要问题”。
/// 配方数值来自发布配置（绳索 植物纤维3；陶壳 黏土2＋燃料木炭1；净水台 脏水20＋滤材1；肉干 生肉1＋盐1；果干 野果2；压缩饼 谷物2＋辅料盐1；炖食 谷物1＋生肉1；煅烧 木材4；遮蔽棚 木材4 植物纤维4）。
/// </summary>
[TestFixture]
public class B35a2bMutationGapTests : TestBase
{
    private const string Lin = "npc_lin_zhao";
    private const string Tang = "npc_tang_li";
    private const string Changed = "材料来源已变化，请重新确认。";   // S14 Q596
    private static string Bag(string actor) => ItemInstance.CarriedOwner(actor);

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static int Count(GameState s, string item, string owner) => s.Items.Where(i => i.ItemId == item && i.Owner == owner).Sum(i => i.Count);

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
                               or "filter_media" or "berry" || i.ItemId.StartsWith("field_patch"));
        return s;
    }

    private string Name(GameState s, string actor) => E.ActorDisplayName(s, actor);

    private static ItemInstance Pile(GameState s, string item, string owner, int count = 1, int? expires = null)
    {
        // B58 改起点：有截止的造物同时记本批完整保鲜时长（＝截止−现在，同 CreateItems 生成时写入；S06 Q1000 百分比分母），免得界面因“基准不明不猜百分比”省去保质段
        var i = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = item, Count = count, Owner = owner, ExpiresAt = expires, ShelfFullMinutes = expires - s.GameMinute };
        s.Items.Add(i);
        return i;
    }

    private static ActionRequest Rope(bool co = false, string? key = null, int batch = 1) =>
        new ActionRequest { Type = ActionType.Craft, TargetId = "make_rope", UseCompanions = co, SupplyKey = key, BatchCount = batch };

    // ───────────── 供料者、来源、顺序（Q596） ─────────────

    /// <summary>Q596“当前同行、在场、存活”：在编队但已退役（不在场）的同伴不供料、他的随身不是供料来源；不在编队的也不是（配对：林昭是）。</summary>
    [Test]
    public void Suppliers_InPartyButNotPresent_Excluded_OwnerCheck()
    {
        var s = Party();
        Assert.That(E.IsCompanionSupplyOwner(s, Bag(Lin), out var a), Is.True);
        Assert.That(a, Is.EqualTo(Lin));
        s.Roster.Single(r => r.ActorId == Tang).Retired = true;   // 仍在 Party 里，但不在场
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin }));
        Assert.That(E.IsCompanionSupplyOwner(s, Bag(Tang), out _), Is.False);
        s.Roster.Single(r => r.ActorId == Tang).Retired = false;
        s.Party.Remove(Tang);
        Assert.That(E.IsCompanionSupplyOwner(s, Bag(Tang), out _), Is.False, "不在同行");
        Assert.That(E.IsCompanionSupplyOwner(s, ItemInstance.Carried, out _), Is.False, "主角随身不是同伴来源");
    }

    /// <summary>Q596 顺序“同人同期限按实例号”：林昭两堆无期限盐，实例号小的在前。</summary>
    [Test]
    public void Batches_SameActorSameExpiry_ByInstanceId()
    {
        var s = Party();
        var a = Pile(s, "salt", Bag(Lin));
        var b = Pile(s, "salt", Bag(Lin));
        Assert.That(E.CompanionBatches(s, "salt").Select(i => i.InstanceId), Is.EqualTo(new[] { a.InstanceId, b.InstanceId }));
    }

    // ───────────── 预估（Q596） ─────────────

    /// <summary>
    /// Q596“同伴合计能补齐全部缺口才显示”：两种材料一种同伴能补、另一种补不了——不显示；需求为 0 的材料不进预估；同材料两行合并计需求（锅食谱主料＋辅料同种时）。
    /// </summary>
    [Test]
    public void Quote_AllLinesMustBeCovered_ZeroNeedSkipped_SameItemMerged()
    {
        var s = Party();
        Pile(s, "fiber", Bag(Lin), 2);
        var q = E.QuoteCompanionSupply(s, new[] { ("fiber", 3, 1), ("wood", 2, 0) }, true);
        Assert.That(q.Lines, Has.Count.EqualTo(2));
        Assert.That((q.Show, q.Active, q.Takes.Count), Is.EqualTo((false, false, 0)), "木材同伴补不了");

        var z = E.QuoteCompanionSupply(s, new[] { ("wood", 0, 0), ("fiber", 3, 1) }, true);
        Assert.That(z.Lines.Select(l => l.ItemId), Is.EqualTo(new[] { "fiber" }), "需求 0 不列");
        Assert.That(z.Selectable("wood"), Is.EqualTo(0), "不在本单的材料可选 0");
        Assert.That(z.Selectable("fiber"), Is.EqualTo(3));

        var m = E.QuoteCompanionSupply(s, new[] { ("fiber", 1, 1), ("fiber", 2, 1) }, true);
        Assert.That(m.Lines.Single().Need, Is.EqualTo(3), "同材料合计需求");
        Assert.That(m.TakenFor("fiber"), Is.EqualTo(2));
    }

    /// <summary>Q596／Q994“取用{姓名}的{材料名}×{数量}”：同一同伴两堆合并成一句（数量相加）；两位同伴各一句，TakenFor 合计。</summary>
    [Test]
    public void Quote_TakeTexts_SamePersonSummed_TakenForTotals()
    {
        var s = Party();
        Pile(s, "fiber", Bag(Lin));
        Pile(s, "fiber", Bag(Lin));
        Pile(s, "fiber", Bag(Tang));
        var q = E.CraftCompanionQuote(s, E.Recipe("make_rope"), 1, true);
        Assert.That(q.Takes, Has.Count.EqualTo(3));
        Assert.That(q.TakeTexts, Is.EqualTo(new[]
        {
            GameEngine.CompanionTakeText(Name(s, Lin), "植物纤维", 2),
            GameEngine.CompanionTakeText(Name(s, Tang), "植物纤维", 1),
        }));
        Assert.That(q.TakenFor("fiber"), Is.EqualTo(3));
        Assert.That(q.TakenFor("wood"), Is.EqualTo(0));
    }

    // ───────────── 手工制作（Q596） ─────────────

    /// <summary>Q596 按所选份数：绳索2份需纤维6，本人1、林昭5——显示并分配林昭5；带签名开工后林昭0，同伴那堆整堆迁到工作地面（原实例、不留 0 份残堆）。</summary>
    [Test]
    public void Craft_TwoBatches_NeedTimesBatch_WholePileMoved()
    {
        var s = Party();
        var rc = E.Recipe("make_rope");
        E.CreateItems(s, "fiber", 1, ItemInstance.Carried);
        var lin = Pile(s, "fiber", Bag(Lin), 5);
        var q = E.CraftCompanionQuote(s, rc, 2, true);
        Assert.That((q.Show, q.TakenFor("fiber")), Is.EqualTo((true, 5)));
        Assert.That(E.CraftCompanionQuote(s, rc, 1, true).TakenFor("fiber"), Is.EqualTo(2), "配对：1份只需3，同伴补2");
        var res = E.Start(s, Rope(true, q.Key, 2));
        Ok(res);
        Assert.That((lin.Owner, lin.Count, lin.ReservedBy), Is.EqualTo((s.Ground, 5, res.ActionId)), "原实例整堆迁入工作地面并预留");
        Assert.That(s.Items.Any(i => i.Count <= 0), Is.False, "不留 0 份残堆");
    }

    /// <summary>Q596：已授权但本人与地面够——照常开工、不动同伴（配对：同伴补不齐、不带签名时整次拒失败句）。</summary>
    [Test]
    public void Craft_Authorized_OwnEnough_StartsWithoutCompanion_CannotCover_Rejects()
    {
        var s = Party();
        E.CreateItems(s, "fiber", 3, ItemInstance.Carried);
        Pile(s, "fiber", Bag(Lin), 2);
        Ok(E.Start(s, Rope(true)));
        Assert.That(Count(s, "fiber", Bag(Lin)), Is.EqualTo(2));

        var t = Party();
        E.CreateItems(t, "fiber", 1, ItemInstance.Carried);
        Pile(t, "fiber", Bag(Lin), 1);
        var r = E.Start(t, Rope(true));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, Changed)));
    }

    /// <summary>
    /// 陶窑／净水台走制作请求时（被动加工不由制作开工）按所选批数校验：陶壳2批需黏土4，本人2——写原缺料句而不是被动加工说明（B35a2a 原句，本批只加授权参数）。
    /// </summary>
    [Test]
    public void Craft_StationRecipe_ValidatesSelectedBatches()
    {
        var s = Kiln();
        E.CreateItems(s, "clay", 2, ItemInstance.Carried);
        E.DebugStationFuel(s, "kiln", "charcoal", 2);
        var p = E.Preview(s, new ActionRequest { Type = ActionType.Craft, TargetId = "ex_ceramic_shell", BatchCount = 2 });
        Assert.That(p.Reason, Is.EqualTo("缺少黏土（2/4，只取随身与当前地面）"));
    }

    // ───────────── 请求预估键 ─────────────

    /// <summary>Q596“切换只更新预估”：带不带同伴授权、授权下不同分配签名，预估键不同（网页按键缓存预估）；不授权时签名不进键。</summary>
    [Test]
    public void PreviewKey_IncludesAuthorizationAndKey()
    {
        var off = Rope();
        var offKeyed = Rope(false, "npc:1x1");
        var on1 = Rope(true, "npc:1x1");
        var on2 = Rope(true, "npc:2x1");
        Assert.That(off.PreviewKey, Is.EqualTo(offKeyed.PreviewKey), "未授权不看签名");
        Assert.That(on1.PreviewKey, Is.Not.EqualTo(off.PreviewKey));
        Assert.That(on1.PreviewKey, Is.Not.EqualTo(on2.PreviewKey));
        Assert.That(Rope(true).PreviewKey, Is.Not.EqualTo(off.PreviewKey), "现场修补只带授权不带签名，也要和未授权分开");
    }

    // ───────────── 木炭（Q939 C、Q113） ─────────────

    private (GameState s, CharcoalLoadInfo info, ItemInstance lin) CharcoalWithLin(string ownOwner)
    {
        var s = Party();
        var own = Pile(s, "wood", ownOwner == "ground" ? s.Ground : ItemInstance.Carried, 2);
        var lin = Pile(s, "wood", Bag(Lin), 2);
        var info = E.CharcoalLoadPreview(s, null, true);
        Assert.That(info.Ok, Is.True, info.Reason);
        Assert.That(own.Count, Is.EqualTo(2));
        return (s, info, lin);
    }

    /// <summary>Q939 C：本人与地面只够 2、林昭 2——不带偏好（旧入口）与未勾选都只列本人那堆、不可投；地面那堆写“地面木材×2”。</summary>
    [Test]
    public void Charcoal_Unauthorized_SourcesOwnOnly_GroundLabel()
    {
        var (s, info, _) = CharcoalWithLin("ground");
        Assert.That(info.Sources, Is.EqualTo(new[] { "地面木材×2", GameEngine.CompanionTakeText(Name(s, Lin), "木材", 2) }), "Q994：本人／地面原格式，同伴取用句");
        foreach (var off in new[] { E.CharcoalLoadPreview(s), E.CharcoalLoadPreview(s, null, false) })
        {
            Assert.That((off.Ok, off.CompanionShown), Is.EqualTo((false, true)));
            Assert.That(off.Sources, Is.EqualTo(new[] { "地面木材×2" }), "未授权不列同伴");
            Assert.That(off.Plan.Picks.Select(p => p.Actor), Is.EqualTo(new string?[] { null }));
        }
    }

    /// <summary>Q113 明细逐堆一致：同一堆的取用数、来源同伴不同都不算同一明细（两堆时其一不同也不算）。</summary>
    [Test]
    public void CharcoalPlan_SameAs_EveryPickEveryField()
    {
        CharcoalPlan P(params (int id, int take, bool carried, int had, string? actor)[] xs) => new CharcoalPlan
        {
            Location = "camp",
            Picks = xs.Select(x => new CharcoalPick { InstanceId = x.id, Take = x.take, Carried = x.carried, Had = x.had, Actor = x.actor }).ToList(),
        };
        var basePlan = P((1, 2, true, 2, null), (2, 2, false, 2, Lin));
        Assert.That(basePlan.SameAs(P((1, 2, true, 2, null), (2, 2, false, 2, Lin))), Is.True, "配对：完全一致");
        Assert.That(basePlan.SameAs(P((1, 2, true, 2, null), (2, 2, false, 2, Tang))), Is.False, "第二堆换了同伴");
        Assert.That(basePlan.SameAs(P((1, 1, true, 2, null), (2, 2, false, 2, Lin))), Is.False, "第一堆取用数不同");
    }

    /// <summary>
    /// Q113 确认重验＋开发假设 A4：预览后林昭那堆转到唐黎身上（同一实例）——整次拒“木材来源已变化（{林昭}的木材已不可用）……”，不改取唐黎的；
    /// 地面那堆数量变了写“地面木材由2份变为3份”。
    /// </summary>
    [Test]
    public void Charcoal_StaleCompanionPick_LabelAndPlace()
    {
        var (s, info, lin) = CharcoalWithLin("carried");
        lin.Owner = Bag(Tang);
        var req = InstantRequest.LoadCharcoal(info.Plan);
        req.UseCompanions = true;
        var r = E.DoInstant(s, req);
        Assert.That(r.Reason, Is.EqualTo($"木材来源已变化（{Name(s, Lin)}的木材已不可用），请重新查看明细后再确认；本次未投料"));
        Assert.That(Count(s, "wood", Bag(Tang)), Is.EqualTo(2));

        var (t, info2, _) = CharcoalWithLin("ground");
        t.Items.Single(i => i.ItemId == "wood" && i.Owner == t.Ground).Count = 3;
        var req2 = InstantRequest.LoadCharcoal(info2.Plan);
        req2.UseCompanions = true;
        Assert.That(E.DoInstant(t, req2).Reason, Is.EqualTo("木材来源已变化（地面木材由2份变为3份），请重新查看明细后再确认；本次未投料"));
    }

    // ───────────── 晾架（Q794／Q800、Q214、Q924） ─────────────

    private GameState Rack()
    {
        var s = Party();
        E.DebugBuildAllWorkshops(s);
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        return s;
    }

    /// <summary>Q794：盐在当前地面（本人来源含地面）、生肉只在林昭——显示并可投；旧入口与未授权仍缺生肉。</summary>
    [Test]
    public void Drying_GroundCountsAsOwn_DefaultOverloadsUnauthorized()
    {
        var s = Rack();
        Pile(s, "salt", s.Ground);
        Pile(s, "raw_meat", Bag(Lin), 1, s.GameMinute + 600);
        var rc = E.Recipe("dry_meat");
        var o = E.DryingPreview(s, "dry_meat", null, true);
        Assert.That((o.CompanionShown, o.Ok), Is.EqualTo((true, true)), o.Reason);
        Assert.That(E.DryingPreview(s, "dry_meat").Ok, Is.False);
        Assert.That(E.DryingBlocked(s, rc), Does.StartWith("缺少生肉"));
        Assert.That(E.DryingBlocked(s, rc, null, true), Is.Null, "配对：授权且同伴补齐");
    }

    /// <summary>§Q924 B＋Q794：果干余料位（野果余1）补投需2，本人0、林昭1——余料计入本人来源，缺1由林昭补齐；来源先列余料再列同伴小片。</summary>
    [Test]
    public void Drying_ResidualSlot_CountsAsOwn_CompanionFillsRest()
    {
        var s = Rack();
        var made = Pile(s, "berry", ItemInstance.Carried, 2, s.GameMinute + 30);
        Ok(E.StartDrying(s, "dry_berries"));
        var inSlot = s.Items.Single(i => i.Owner == ItemInstance.DryingOwner(s.Ground, 0));
        Ok(E.DoInstant(s, InstantRequest.FacilityTake(inSlot.InstanceId, 1, ItemInstance.Carried, E.FacilityItemStamp(s, inSlot))));
        s.Items.RemoveAll(i => i.ItemId == "berry" && i.IsCarried);
        Assert.That(E.DryingContents(s, s.Ground, 0).Sum(i => i.Count), Is.EqualTo(1), "起点：余料野果1");
        Pile(s, "berry", Bag(Lin), 1, s.GameMinute + 600);
        var o = E.DryingPreview(s, "dry_berries", 0, true);
        Assert.That((o.CompanionShown, o.Ok), Is.EqualTo((true, true)), o.Reason);
        Assert.That(o.Sources, Has.Count.EqualTo(2));
        Assert.That(o.Sources[0], Does.StartWith("余料野果×1"));
        Assert.That(o.Sources[1], Does.StartWith($"{Name(s, Lin)}×1 · "));
        Assert.That(made, Is.Not.Null);
    }

    /// <summary>Q596／Q794 确认重验：已授权但本人够——照常投（配对：盐本人有、生肉谁都没有→失败句，不报缺料）。</summary>
    [Test]
    public void Drying_Authorized_OwnEnough_Loads_CannotCover_Rejects()
    {
        var s = Rack();
        E.CreateItems(s, "salt", 1, ItemInstance.Carried);
        E.CreateItems(s, "raw_meat", 1, ItemInstance.Carried);
        Pile(s, "raw_meat", Bag(Lin), 1, s.GameMinute + 600);
        Ok(E.StartDrying(s, "dry_meat", null, null, null, true));
        Assert.That(Count(s, "raw_meat", Bag(Lin)), Is.EqualTo(1));

        var t = Rack();
        E.CreateItems(t, "salt", 1, ItemInstance.Carried);
        var r = E.StartDrying(t, "dry_meat", null, null, null, true);
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, Changed)));
    }

    /// <summary>
    /// Q214＋Q596：看过含同伴批的预览后同伴那份没了、本人补上了——来源变了，按同伴来源变化写失败句；
    /// 反过来看过只用本人的预览、本人那份没了改由同伴补——也写失败句（不是普通“预览已变化”）。
    /// </summary>
    [Test]
    public void Drying_KeyChanged_CompanionInvolved_ChangedText()
    {
        var s = Rack();
        E.CreateItems(s, "salt", 1, ItemInstance.Carried);
        var lin = Pile(s, "raw_meat", Bag(Lin), 1, s.GameMinute + 600);
        var key = E.DryingPreview(s, "dry_meat", null, true).SourceKey;
        s.Items.Remove(lin);
        E.CreateItems(s, "raw_meat", 1, ItemInstance.Carried);
        Assert.That(E.StartDrying(s, "dry_meat", null, null, key, true).Reason, Is.EqualTo(Changed));

        var t = Rack();
        E.CreateItems(t, "salt", 1, ItemInstance.Carried);
        var mine = E.CreateItems(t, "raw_meat", 1, ItemInstance.Carried).Single();
        var key2 = E.DryingPreview(t, "dry_meat", null, true).SourceKey;
        t.Items.Remove(mine);
        Pile(t, "raw_meat", Bag(Lin), 1, t.GameMinute + 600);
        Assert.That(E.StartDrying(t, "dry_meat", null, null, key2, true).Reason, Is.EqualTo(Changed));

        var u = Rack();   // 配对：与同伴无关的变化仍是原“预览已变化”句
        E.CreateItems(u, "salt", 1, ItemInstance.Carried);
        var m1 = E.CreateItems(u, "raw_meat", 1, ItemInstance.Carried).Single();
        var key3 = E.DryingPreview(u, "dry_meat", null, true).SourceKey;
        m1.Owner = u.Ground;
        Assert.That(E.StartDrying(u, "dry_meat", null, null, key3, true).Reason, Is.EqualTo(GameEngine.DryingPreviewChanged));
    }

    // ───────────── 现场修补（Q1019、开发假设 A2） ─────────────

    private ItemInstance Machete(GameState s)
    {
        E.DebugLearnAllKnowledge(s);
        var tool = E.CreateItems(s, "machete", 1, ItemInstance.Carried).Single();
        tool.Quality = "white";
        tool.Durability = tool.MaxDurability!.Value * 0.2;
        return tool;
    }

    /// <summary>
    /// 开发假设 A2：本人随身有包但这次用不了（B22b-1 随身卡位已满、用过的包会多出一张卡）——仍算“本人没有可用包”，出同伴包；未选目标时只看本人有没有可用包；
    /// 用完的同伴包、别处的包都不是同伴候选；谁都没有包不显示。旧入口（不带授权）不选同伴包。
    /// </summary>
    [Test]
    public void FieldPatch_CompanionShown_Conditions()
    {
        var s = Party();
        var tool = Machete(s);
        Assert.That(E.CompanionPatchShown(s, tool.InstanceId), Is.False, "谁都没有包");
        var empty = Pile(s, "field_patch", Bag(Lin));
        empty.MaxDurability = 100;
        empty.Durability = 0;
        Assert.That(E.CompanionPatchShown(s, tool.InstanceId), Is.False, "用完的同伴包不算");
        Pile(s, "field_patch", "field");   // 别处地面的包
        Assert.That(E.CompanionPatchPacks(s), Is.Empty, "别处的包不是同伴候选");

        var weak = Pile(s, "field_patch", ItemInstance.Carried, 2);   // 两包一叠：拆一包用后余包单独成卡
        foreach (var id in new[] { "stone", "wood", "fiber", "cloth", "rope", "plank", "scrap", "parts", "thread", "leather" })
            if (E.RootCardCount(s) < E.MaxRootCards) Pile(s, id, ItemInstance.Carried);
        Assert.That(E.RootCardCount(s), Is.EqualTo(E.MaxRootCards), "起点：随身卡位已满");
        Assert.That(E.FieldPatchPacks(s), Has.Count.EqualTo(1), "本人那包在列表里");
        var linPack = Pile(s, "field_patch", Bag(Lin));
        Assert.That(E.CompanionPatchShown(s, tool.InstanceId), Is.True, "本人那包这次用不了（会多出一张卡）");
        Assert.That(E.CompanionPatchShown(s, null), Is.False, "未选目标：本人有包就不出");
        s.Items.Remove(weak);
        Assert.That(E.CompanionPatchShown(s, null), Is.True, "未选目标：本人没包、同伴有");
        Assert.That(E.FieldPatchBlocked(s, tool.InstanceId, null, out _, out _, out _), Is.EqualTo("没有可用的野外修补包（随身或当前地面）"), "旧入口不带授权");
        Assert.That(linPack.Owner, Is.EqualTo(Bag(Lin)));
    }

    /// <summary>B22b 包列表顺序（品阶→本人先→实例号）沿用到同伴包，同品阶按 Q596 编队顺序、再实例号。</summary>
    [Test]
    public void FieldPatch_CompanionPacks_Order()
    {
        var s = Party();
        var blue = Pile(s, "field_patch_blue", Bag(Lin));
        var linW1 = Pile(s, "field_patch", Bag(Lin));
        var tangW = Pile(s, "field_patch", Bag(Tang));
        var linW2 = Pile(s, "field_patch", Bag(Lin));
        Assert.That(E.CompanionPatchPacks(s).Select(i => i.InstanceId),
            Is.EqualTo(new[] { linW1.InstanceId, linW2.InstanceId, tangW.InstanceId, blue.InstanceId }));
    }

    /// <summary>只能用本人随身、当前地面或（授权后）合格同伴的包：已离队的唐黎身上的包指定也不行。</summary>
    [Test]
    public void FieldPatch_ExplicitPack_NotSupplier_Rejected()
    {
        var s = Party();
        var tool = Machete(s);
        var pack = Pile(s, "field_patch", Bag(Tang));
        s.Party.Remove(Tang);
        Assert.That(E.FieldPatchBlocked(s, tool.InstanceId, pack.InstanceId, true, out _, out _, out _), Is.EqualTo("只能用本人随身或当前地面的修补包"));
    }

    // ───────────── 锅食谱（Q939 C、Q994、A5） ─────────────

    private (GameState s, ItemInstance pot) FirePot()
    {
        var s = Party();
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        var pot = s.Items.First(i => i.ItemId == "pot");
        E.DebugGive(s, "clean_water", 10, s.Ground);
        Ok(E.DoInstant(s, InstantRequest.FillPot(s.Items.First(i => i.ItemId == "clean_water" && i.Owner == s.Ground).InstanceId, pot.InstanceId, 10)));
        if (pot.IsCarried) Ok(E.DoInstant(s, InstantRequest.Drop(pot.InstanceId, 1)));
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var f = s.Locations["camp"].Facility;
        f.FireLit = true;
        f.FuelMinutes = 240;
        return (s, pot);
    }

    private ProcessConfig Proc(string id) => E.Config.Processes.Single(p => p.Id == id);

    /// <summary>
    /// Q939 C／Q994＋A5：压缩饼（谷物2＋辅料盐1），谷物随身1、地面1，盐只在林昭——辅料也走同伴补缺；来源“随身谷物×1、地面谷物×1、取用{林昭}的盐×1”；
    /// 投料日志同伴部分“取用{林昭}的盐×1（辅料）”；旧入口（不带偏好）不可做。
    /// </summary>
    [Test]
    public void PotRecipe_AuxFromCompanion_SourcesAndLog()
    {
        var (s, pot) = FirePot();
        Pile(s, "grain", ItemInstance.Carried);
        Pile(s, "grain", s.Ground);
        Pile(s, "salt", Bag(Lin));
        var pc = Proc("pot_hardtack");
        var o = E.PotRecipePreview(s, pc, pot, true);
        Assert.That((o.CompanionShown, o.Ok), Is.EqualTo((true, true)), o.Reason);
        var take = GameEngine.CompanionTakeText(Name(s, Lin), "盐", 1);
        Assert.That(o.Sources, Is.EqualTo(new[] { "随身谷物×1", "地面谷物×1", take }));
        Assert.That(E.PotRecipePreview(s, pc, pot).Ok, Is.False, "旧入口不带偏好");
        Assert.That(E.PotRecipeOptions(s, pot).Single(x => x.ProcessId == "pot_hardtack").Ok, Is.False);
        var req = InstantRequest.LoadPotRecipe("pot_hardtack", pot.InstanceId);
        req.UseCompanions = true;
        req.SupplyKey = o.SupplyKey;
        Ok(E.DoInstant(s, req));
        Assert.That(s.Log.Last().Text, Does.Contain($"投入随身谷物×1、地面谷物×1、{take}（辅料），"));
    }

    /// <summary>Q596／Q939：不带授权投锅食谱——按原缺料句、不动同伴；带授权但同伴补不齐（两种材料只缺一种）→失败句；本人够时授权也照常投。</summary>
    [Test]
    public void PotRecipe_Revalidation()
    {
        var (s, pot) = FirePot();
        Pile(s, "grain", s.Ground);
        var meat = Pile(s, "raw_meat", Bag(Lin), 1, s.GameMinute + 600);
        var plain = E.DoInstant(s, InstantRequest.LoadPotRecipe("pot_stew", pot.InstanceId));
        Assert.That(plain.Reason, Is.EqualTo("缺少生肉（随身与当前地面0/1）"));
        Assert.That(meat.Owner, Is.EqualTo(Bag(Lin)));

        s.Items.Remove(meat);
        var co = InstantRequest.LoadPotRecipe("pot_stew", pot.InstanceId);
        co.UseCompanions = true;
        Assert.That(E.DoInstant(s, co).Reason, Is.EqualTo(Changed));

        Pile(s, "raw_meat", s.Ground, 1, s.GameMinute + 600);
        Pile(s, "raw_meat", Bag(Lin), 1, s.GameMinute + 600);
        var co2 = InstantRequest.LoadPotRecipe("pot_stew", pot.InstanceId);
        co2.UseCompanions = true;
        Ok(E.DoInstant(s, co2));
        Assert.That(Count(s, "raw_meat", Bag(Lin)), Is.EqualTo(1), "本人够不动同伴");
    }

    /// <summary>Q596 原子重验“按同一分配”：签名与现在的分配不同→失败句；不授权时签名不起作用（照本人与地面投）。</summary>
    [Test]
    public void PotRecipe_SupplyKey()
    {
        var (s, pot) = FirePot();
        Pile(s, "grain", s.Ground);
        Pile(s, "raw_meat", Bag(Lin), 1, s.GameMinute + 600);
        var stale = InstantRequest.LoadPotRecipe("pot_stew", pot.InstanceId);
        stale.UseCompanions = true;
        stale.SupplyKey = "npc_tang_li:1x1";
        Assert.That(E.DoInstant(s, stale).Reason, Is.EqualTo(Changed));

        Pile(s, "raw_meat", s.Ground, 1, s.GameMinute + 600);
        var plain = InstantRequest.LoadPotRecipe("pot_stew", pot.InstanceId);
        plain.SupplyKey = "npc_tang_li:1x1";
        Ok(E.DoInstant(s, plain));
    }

    // ───────────── 工地（Q1016） ─────────────

    /// <summary>Q1016：已投满的材料即使同伴有也不显示复选框；旧入口（不带授权）只看本人；SiteCompanionAvail 只在授权且显示时计同伴。</summary>
    [Test]
    public void Site_FullMaterial_NoBox_DefaultOverload_Avail()
    {
        var s = Party();
        var r = E.PlaceSite(s, "shelter");
        Ok(r);
        var site = r.ActionId!.Value;
        Pile(s, "wood", Bag(Lin), 2);
        Assert.That(E.SiteInvestBlocked(s, site, "wood"), Is.EqualTo("没有可用的木材"), "旧入口不带授权");
        Assert.That((E.SiteCompanionAvail(s, site, "wood", true), E.SiteCompanionAvail(s, site, "wood", false)), Is.EqualTo((2, 0)));
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        Ok(E.InvestSite(s, site, "wood", 4));
        Assert.That(E.SiteCompanionShown(s, site), Is.False, "木材已满、纤维同伴没有");
        Assert.That(E.SiteCompanionAvail(s, site, "wood", true), Is.EqualTo(0));
    }

    /// <summary>
    /// B35a2b 试玩修复（S14 Q596“本次实际分配分句……不混称本人随身”、Q1016 buttonOrder 随身→地面→同伴最临期批次）：遮蔽棚木材缺4，随身1、林昭1、唐黎1（更临期）——
    /// 投1份不写同伴；投2份“取用{唐黎}的木材×1”；投3份唐黎、林昭各一句；未勾选或已不显示复选框时不写。
    /// </summary>
    [Test]
    public void Site_CompanionTakeTexts_ForCount()
    {
        var s = Party();
        var r = E.PlaceSite(s, "shelter");
        Ok(r);
        var site = r.ActionId!.Value;
        Pile(s, "wood", ItemInstance.Carried);
        Pile(s, "wood", Bag(Lin));
        Pile(s, "wood", Bag(Tang), 1, s.GameMinute + 600);
        string T(string a, int n) => GameEngine.CompanionTakeText(Name(s, a), "木材", n);
        Assert.That(E.SiteCompanionTakeTexts(s, site, "wood", 1, true), Is.Empty);
        Assert.That(E.SiteCompanionTakeTexts(s, site, "wood", 2, true), Is.EqualTo(new[] { T(Tang, 1) }));
        Assert.That(E.SiteCompanionTakeTexts(s, site, "wood", 3, true), Is.EqualTo(new[] { T(Tang, 1), T(Lin, 1) }));
        Assert.That(E.SiteCompanionTakeTexts(s, site, "wood", 3, false), Is.Empty, "未勾选");
        E.CreateItems(s, "wood", 3, s.Ground);
        Ok(E.InvestSite(s, site, "wood", 4));
        Assert.That(E.SiteCompanionTakeTexts(s, site, "wood", 3, true), Is.Empty, "木材已满、不显示复选框");
    }

    // ───────────── 陶窑／净水台（Q596、Q940） ─────────────

    private GameState Kiln()
    {
        var s = Party();
        E.DebugBuildAllWorkshops(s);
        E.DebugLearnAllKnowledge(s);
        s.Skills["crafting"].Level = 3;
        return s;
    }

    /// <summary>Q596 按所选批数：陶壳2批需黏土4，本人1、林昭3——2批的分配取林昭3；旧入口（不带授权）批数上限与原因不计同伴。</summary>
    [Test]
    public void Station_BatchesAndDefaultOverloads()
    {
        var s = Kiln();
        var rc = E.Recipe("ex_ceramic_shell");
        E.CreateItems(s, "clay", 1, ItemInstance.Carried);
        Pile(s, "clay", Bag(Lin), 3);
        E.DebugStationFuel(s, "kiln", "charcoal", 2);
        Assert.That(E.StationCompanionQuote(s, rc, 2, true).TakenFor("clay"), Is.EqualTo(3));
        Assert.That(E.StationBatchMaxNew(s, rc), Is.EqualTo(0));
        Assert.That(E.StationBatchMaxNew(s, rc, true), Is.EqualTo(2), "配对");
        Assert.That(E.StationBatchBlocked(s, rc), Is.EqualTo("缺少黏土（1/2，只取随身与当前地面）"));
    }

    /// <summary>
    /// Q596 跨批按同一分配依次用掉：陶壳2批，本人1、林昭1、唐黎4（分配林昭1、唐黎2）——第1批＝本人1＋林昭那堆，第2批＝从唐黎那堆拆2；唐黎剩2；不出 0 份堆。
    /// 另一局：本人1、唐黎4（分配3）——第1批只拆唐黎1，第2批拆2，唐黎剩1。
    /// </summary>
    [Test]
    public void Station_TwoBatches_TakesSplitAcrossBatches()
    {
        var s = Kiln();
        var rc = E.Recipe("ex_ceramic_shell");
        var own = Pile(s, "clay", ItemInstance.Carried);
        var lin = Pile(s, "clay", Bag(Lin));
        var tang = Pile(s, "clay", Bag(Tang), 4);
        E.DebugStationFuel(s, "kiln", "charcoal", 2);
        var q = E.StationCompanionQuote(s, rc, 2, true);
        Ok(E.StartStationBatch(s, rc.Id, null, 2, true, q.Key));
        var batches = E.StationBatchesHere(s, "kiln");
        Assert.That(batches, Has.Count.EqualTo(2));
        var b1 = E.StationBatchInputs(s, s.Ground, batches[0]);
        var b2 = E.StationBatchInputs(s, s.Ground, batches[1]);
        Assert.That(b1.Select(i => (i.InstanceId, i.Count)), Is.EquivalentTo(new[] { (own.InstanceId, 1), (lin.InstanceId, 1) }));
        Assert.That(b2.Select(i => i.Count), Is.EqualTo(new[] { 2 }));
        Assert.That(tang.Count, Is.EqualTo(2));
        Assert.That(s.Items.Any(i => i.Count <= 0), Is.False);

        var t = Kiln();
        Pile(t, "clay", ItemInstance.Carried);
        var tang2 = Pile(t, "clay", Bag(Tang), 4);
        E.DebugStationFuel(t, "kiln", "charcoal", 2);
        Ok(E.StartStationBatch(t, rc.Id, null, 2, true, E.StationCompanionQuote(t, rc, 2, true).Key));
        var tb = E.StationBatchesHere(t, "kiln");
        Assert.That(E.StationBatchInputs(t, t.Ground, tb[0]).Sum(i => i.Count), Is.EqualTo(2));
        Assert.That(E.StationBatchInputs(t, t.Ground, tb[1]).Sum(i => i.Count), Is.EqualTo(2));
        Assert.That(tang2.Count, Is.EqualTo(1));
    }

    /// <summary>Q596 确认重验：已授权本人够→照常投、不动同伴；同伴补不齐→失败句；签名不同→失败句；不授权时签名不起作用（照原缺料句）。</summary>
    [Test]
    public void Station_Revalidation()
    {
        var s = Kiln();
        var rc = E.Recipe("ex_ceramic_shell");
        E.DebugStationFuel(s, "kiln", "charcoal", 3);
        E.CreateItems(s, "clay", 1, ItemInstance.Carried);
        Assert.That(E.StartStationBatch(s, rc.Id, null, 1, true).Reason, Is.EqualTo(Changed), "同伴补不齐");
        Assert.That(E.StartStationBatch(s, rc.Id, null, 1, false, "npc_lin_zhao:1x1").Reason, Is.EqualTo("缺少黏土（1/2，只取随身与当前地面）"));
        Pile(s, "clay", Bag(Lin));
        Assert.That(E.StartStationBatch(s, rc.Id, null, 1, true, "npc_tang_li:9x1").Reason, Is.EqualTo(Changed), "签名不同");
        E.CreateItems(s, "clay", 1, ItemInstance.Carried);
        Ok(E.StartStationBatch(s, rc.Id, null, 1, true));
        Assert.That(Count(s, "clay", Bag(Lin)), Is.EqualTo(1), "本人够不动同伴");
    }

    /// <summary>
    /// Q596／Q940 两种原料（净水台：脏水20＋滤材1）：脏水本人够、滤材谁都没有→失败句；2批时脏水本人 4,000 毫升、滤材林昭2——
    /// 每批本人脏水20＋林昭滤材1；林昭随身瓶里的脏水不补（B61a2b：Q1110 只取本人随身与当前地面，原「第2批本人脏水5＋林昭脏水15」随水卡撤除改掉）。
    /// </summary>
    [Test]
    public void WaterStation_TwoInputs_PerItemTakes()
    {
        var s = Kiln();
        var rc = E.Recipe("ex_station_water");
        E.CreateBottles(s, "dirty_water", 20, s.Ground);
        Assert.That(E.StartStationBatch(s, rc.Id, null, 1, true).Reason, Is.EqualTo(Changed), "滤材缺且同伴补不了");

        // B61a2b 改（S10 B61a Q1053 撤水卡；Q1110「先本人随身再当前区地面」）：同伴不再有水卡可补，净水台的脏水只取本人随身与当前地面的容器。
        // 原起点本人脏水卡 25＋林昭 15（第2批用林昭 15），改为本人地面两只满脏水的水壶（4,000 毫升）＋林昭随身 1,500 毫升脏水的水瓶——林昭只补滤材，瓶里的水不动。
        var t = Kiln();
        WaterCanteens(t, "dirty_water", 40, t.Ground);
        var linBottles = E.CreateBottles(t, "dirty_water", 15, Bag(Lin));
        Pile(t, "filter_media", Bag(Lin), 2);
        var q = E.StationCompanionQuote(t, rc, 2, true);
        Assert.That(q.Show, Is.True);
        Assert.That(q.Takes.Select(x => (x.ItemId, x.Count)), Is.EqualTo(new[] { ("filter_media", 2) }), "同伴只补滤材");
        Ok(E.StartStationBatch(t, rc.Id, null, 2, true, q.Key));
        var bs = E.StationBatchesHere(t, "water_station");
        Assert.That(bs, Has.Count.EqualTo(2));
        IEnumerable<(string, int)> Sum(StationBatch b) => E.StationBatchInputs(t, t.Ground, b).GroupBy(i => i.ItemId).Select(g => (g.Key, g.Sum(i => i.Count))).OrderBy(x => x.Key);
        Assert.That(Sum(bs[0]), Is.EqualTo(new[] { ("dirty_water", 20), ("filter_media", 1) }));
        Assert.That(Sum(bs[1]), Is.EqualTo(new[] { ("dirty_water", 20), ("filter_media", 1) }));
        Assert.That(linBottles.Sum(b => b.LiquidMl), Is.EqualTo(1500), "同伴瓶里的脏水不供净水台");
        Assert.That(Count(t, "filter_media", Bag(Lin)), Is.EqualTo(0));
    }
}
