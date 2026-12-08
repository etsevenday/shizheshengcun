using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a2b 净水片、滤水器、计数与地牢预告、全面撤水卡（S10 B61a Q1053—Q1056；S10 B61a2 Q1107、Q1113、Q1127—Q1132、Q1136—Q1140、Q1176、Q1179）。
/// 期望值均为策划案字面数字或发布配置：水瓶 500 毫升（S06 D6b）、分量水壶 2,000 毫升（S10 X4）；净水片／滤芯一批脏水 2,000 毫升、20 分钟、出净水 2,000 毫升
/// （配置 ex_tablet_water／ex_cartridge_water：脏水20、净水20，每份 100 毫升，W100-Q929-11）；净化经验每 500 毫升烹饪 +1（Q166 选 B）、净化日额 4；
/// 随身硬上限 30 公斤。玩家可见句为 02 次要按 A 的暂用句（开发记录 B61a2b「暂用文案」），Q1140 主句为 S10 原句。
/// </summary>
public class B61a2bTests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Filter = "water_filter";
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Lin = "npc_lin_zhao";

    protected override bool NoEnemyApproach => true;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>起点：学会全部知识；拿走开局的瓶、壶、锅、滤水器、净水片、滤芯与水，只留测试自己给的。</summary>
    private GameState Fresh()
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or Filter or "pot" or Clean or Dirty or "purification_tablet" or "filter_cartridge" || i.Owner.StartsWith("pot:"));
        return s;
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private List<ItemInstance> Bottles(GameState s, string owner, string water, params int[] mls) => mls.Select(ml => Make(s, Bottle, owner, water, ml)).ToList();

    private static int[] Ids(IEnumerable<ItemInstance> cs) => cs.Select(c => c.InstanceId).ToArray();

    // ───────────── 净水片（Q1136 A、Q1127、Q1113、Q1138、Q1179） ─────────────

    /// <summary>
    /// Q1136 A 可勾选范围：本人随身在前、当前地面在后，同处按实例号；只装脏水、整只未预留的瓶、壶、离火锅；不含净水容器、滤水器、空容器。
    /// 行文暂用「{容器名}（{位置}） · 脏水{毫升}毫升」。
    /// </summary>
    [Test]
    public void Tablet_Candidates_CarriedFirst_DirtyOnly_NoFilter()
    {
        var s = Fresh();
        var g = Make(s, Canteen, s.Ground, Dirty, 1500);
        var c = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Make(s, Bottle, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried);
        var rows = E.TabletCandidates(s);
        Assert.That(rows.Select(r => r.InstanceId), Is.EqualTo(new[] { c.InstanceId, g.InstanceId }));
        Assert.That(rows.Select(r => r.Text), Is.EqualTo(new[] { "瓶装脏水（随身） · 脏水500毫升", "分量水壶（地面） · 脏水1500毫升" }));
        Assert.That(E.TabletDirtyAvailableMl(s), Is.EqualTo(2000));
    }

    /// <summary>Q1136 A：所选容器的脏水合计须正好 2,000 毫升——1,500、2,500、没选都拒「所选脏水须正好2000毫升。」且零扣；正好 2,000（四瓶各 500）通过。</summary>
    [Test]
    public void Tablet_ExactBatch_RejectsOthers_ZeroCost()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var b = Bottles(s, ItemInstance.Carried, Dirty, 500, 500, 500, 500, 500);
        var before = SaveSerializer.Serialize(s);
        foreach (var pick in new[] { b.Take(3), b.Take(5), Enumerable.Empty<ItemInstance>() })
            Assert.That(E.DoInstant(s, InstantRequest.UseTablet(Ids(pick))).Reason, Is.EqualTo("所选脏水须正好2000毫升。"));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "零扣");
        Assert.That(E.TabletBlocked(s, Ids(b.Take(4)), false, null, out _), Is.Null);
    }

    /// <summary>
    /// Q1136 A：用净水片 0 分钟、不占行动、耗 1 片；从现在起 20 分钟；日志暂用「放入净水片：{容器名}等{n}件，共{毫升}毫升脏水，{分钟}分钟后变为净水。」。
    /// 到点（Q1113）四瓶原位变净水，经验按实际 2,000 毫升给烹饪 +4，完成句暂用。
    /// </summary>
    [Test]
    public void Tablet_Use_ZeroMinutes_Timer20_ConvertsInPlace_Xp4()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 2, ItemInstance.Carried);
        var b = Bottles(s, ItemInstance.Carried, Dirty, 500, 500, 500, 500);
        var t0 = s.GameMinute;
        var cook0 = s.Skills["cooking"].Xp;
        UseTablet(s, b.ToArray());
        Assert.That((s.GameMinute, s.Main), Is.EqualTo((t0, (ActionState?)null)));
        Assert.That(Count(s, "purification_tablet"), Is.EqualTo(1));
        Assert.That(s.PurifyBatches.Single().DoneMinute, Is.EqualTo(t0 + 20));
        Assert.That(s.Log.Last().Text, Is.EqualTo("放入净水片：瓶装脏水等4件，共2000毫升脏水，20分钟后变为净水。"));
        Assert.That(E.PurifyStatus(s, b[0]), Is.EqualTo("净水片处理中 · 还剩20分钟"));
        PassMinutes(s, 15);
        Assert.That(b.All(x => x.LiquidId == Dirty), Is.True, "未到点仍是脏水");
        Assert.That(E.PurifyStatus(s, b[0]), Is.EqualTo("净水片处理中 · 还剩5分钟"));
        PassMinutes(s, 5);
        Assert.That(b.Select(x => (x.LiquidId, x.LiquidMl)), Is.EqualTo(Enumerable.Repeat((Clean, 500), 4)));
        Assert.That(s.PurifyBatches, Is.Empty);
        Assert.That(s.Skills["cooking"].Xp - cook0, Is.EqualTo(4));
        Assert.That(s.Log.Last(l => l.Kind == "FacilityDone").Text, Is.EqualTo("净水片处理完成：瓶装脏水等4件，2000毫升脏水变为净水。烹饪经验+4。"));
    }

    /// <summary>
    /// Q1127：处理中的容器不能加水、倒水、弃水、放火堆，也不能再参与净水片（不在候选里），原因暂用「净水片处理中，不能加水、倒水或丢弃水。」；
    /// 对照（Q1127）仍可饮用（喝到的是脏水）。
    /// </summary>
    [Test]
    public void Tablet_Processing_LocksWaterOps_DrinkStillAllowed()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        var other = Make(s, Bottle, ItemInstance.Carried, Dirty, 300);
        Assert.That(E.PourMaxMl(s, other, jug, out _), Is.EqualTo(0), "对照前：壶满不能倒入");
        Assert.That(E.PourMaxMl(s, jug, Make(s, Bottle, ItemInstance.Carried), out var before), Is.EqualTo(500), "对照：处理前可倒出");
        Assert.That(before, Is.Null);
        UseTablet(s, jug);
        const string Locked = "净水片处理中，不能加水、倒水或丢弃水。";
        Assert.That(E.PourContainerBlocked(s, jug), Is.EqualTo(Locked));
        Assert.That(E.PourTargets(s, other).Select(r => r.InstanceId), Does.Not.Contain(jug.InstanceId));
        Assert.That(E.DiscardViewOf(s, DiscardTarget.CanteenWater(jug.InstanceId)).Blocked, Is.EqualTo(Locked));
        Assert.That(E.TabletCandidates(s).Select(r => r.InstanceId), Does.Not.Contain(jug.InstanceId));
        Assert.That(E.CanStart(s, ActionRequest.UseInstance(jug.InstanceId, 1)), Is.Null, "仍可饮用");
    }

    /// <summary>
    /// Q1179／Q1138：计时跟着容器走——处理中把一瓶放到地面、一瓶交给林昭，到点各在原处变净水；喝掉一瓶后到点只转化剩下的，
    /// 经验按实际 1,500 毫升给 3（每 500 毫升 1）。
    /// </summary>
    [Test]
    public void Tablet_TimerFollowsContainer_ConvertsOnlyRemaining_XpByActualMl()
    {
        var s = Fresh();
        s.Progress.Flags.Add("hub_registered");
        E.DebugRecruit(s, Lin);
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var b = Bottles(s, ItemInstance.Carried, Dirty, 500, 500, 500, 500);
        var cook0 = s.Skills["cooking"].Xp;
        UseTablet(s, b.ToArray());
        Ok(E.DoInstant(s, InstantRequest.Drop(b[1].InstanceId, 1)));
        Ok(E.Give(s, GameState.PlayerId, Lin, b[2].InstanceId, 1, "give-b2"));
        b[3].LiquidId = null;   // 起点：这一瓶已在处理中喝空
        b[3].LiquidMl = 0;
        PassMinutes(s, 20);
        Assert.That(b.Select(x => (x.Owner, x.LiquidId, x.LiquidMl)), Is.EqualTo(new[]
        {
            (ItemInstance.Carried, (string?)Clean, 500), (s.Ground, Clean, 500), (ItemInstance.CarriedOwner(Lin), Clean, 500), (ItemInstance.Carried, null, 0),
        }));
        Assert.That(s.Skills["cooking"].Xp - cook0, Is.EqualTo(3));
        Assert.That(s.Log.Last(l => l.Kind == "FacilityDone").Text, Does.StartWith("净水片处理完成：瓶装脏水等3件，1500毫升脏水变为净水。"));
    }

    /// <summary>Q1127：取消净化——批次撤下、净水片不退、水仍是脏水、到点不转化不给经验；日志暂用「已取消净水片处理，水仍是脏水。」。</summary>
    [Test]
    public void Tablet_Cancel_NoRefund_StaysDirty_NoXp()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        var cook0 = s.Skills["cooking"].Xp;
        UseTablet(s, jug);
        Ok(E.DoInstant(s, InstantRequest.CancelTablet(jug.InstanceId)));
        Assert.That(s.Log.Last().Text, Is.EqualTo("已取消净水片处理，水仍是脏水。"));
        Assert.That((s.PurifyBatches.Count, Count(s, "purification_tablet")), Is.EqualTo((0, 0)));
        PassMinutes(s, 25);
        Assert.That((jug.LiquidId, jug.LiquidMl), Is.EqualTo((Dirty, 2000)));
        Assert.That(s.Skills["cooking"].Xp, Is.EqualTo(cook0));
        Assert.That(E.DoInstant(s, InstantRequest.CancelTablet(jug.InstanceId)).Reason, Is.EqualTo("容器已变，请重选。"), "不在处理中再取消");
    }

    /// <summary>Q1138：到点时容器都已不在（被丢弃）——批次结束、不出完成句、不给经验。存读档保留批次与原完成时刻。</summary>
    [Test]
    public void Tablet_ContainersGone_NoLine_SaveKeepsBatch()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        UseTablet(s, jug);
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(t.PurifyBatches.Select(b => (b.DoneMinute, b.ContainerIds.Single())), Is.EqualTo(new[] { (s.GameMinute + 20, jug.InstanceId) }));
        t.Items.RemoveAll(i => i.InstanceId == jug.InstanceId);
        var cook0 = t.Skills["cooking"].Xp;
        var logs = t.Log.Count;
        PassMinutes(t, 20);
        Assert.That(t.PurifyBatches, Is.Empty);
        Assert.That(t.Log.Skip(logs).Any(l => l.Text.StartsWith("净水片处理完成")), Is.False);
        Assert.That(t.Skills["cooking"].Xp, Is.EqualTo(cook0));
    }

    /// <summary>Q1136 A：净水片只取本人随身与当前地面，可经授权由同伴补；没有、同伴也补不了时沿原「缺少净水片（0/1）」。</summary>
    [Test]
    public void Tablet_Missing_OriginalShortSentence()
    {
        var s = Fresh();
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        Assert.That(E.TabletBlocked(s, new[] { jug.InstanceId }, false, null, out _), Is.EqualTo("缺少净水片（0/1）"));
    }

    // ───────────── 滤水器（Q1107、Q1128—Q1132、Q1137、Q1139） ─────────────

    /// <summary>
    /// Q1137 A、Q1107：开工校验顺序——没有滤水器沿原缺工具句；只有带水的「滤水器里还有净水，取空后才能再用。」；两只空的没选「选择滤水器」；
    /// 没有能独自供足 2,000 毫升的单只容器「缺少单只容器脏水2000毫升」（四瓶各 500 不算）；有来源没选「选择容器」。
    /// </summary>
    [Test]
    public void Filter_Validate_Order()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Bottles(s, ItemInstance.Carried, Dirty, 500, 500, 500, 500);
        var req = ActionRequest.Craft("ex_cartridge_water");
        Assert.That(E.CanStart(s, req), Is.EqualTo("缺少便携滤水器（需随身或在当前地面）"));
        var wet = Make(s, Filter, ItemInstance.Carried, Clean, 500);
        Assert.That(E.CanStart(s, req), Is.EqualTo("滤水器里还有净水，取空后才能再用。"));
        var f1 = Make(s, Filter, ItemInstance.Carried);
        Assert.That(E.CanStart(s, req), Is.EqualTo("缺少单只容器脏水2000毫升"), "只有一只空的直接用它");
        Make(s, Filter, s.Ground);
        Assert.That(E.CanStart(s, req), Is.EqualTo("选择滤水器"));
        req.ToolInstanceId = wet.InstanceId;
        Assert.That(E.CanStart(s, req), Is.EqualTo("滤水器里还有净水，取空后才能再用。"));
        req.ToolInstanceId = f1.InstanceId;
        Assert.That(E.CanStart(s, req), Is.EqualTo("缺少单只容器脏水2000毫升"));
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Assert.That(E.CanStart(s, req), Is.EqualTo("选择容器"));
        Assert.That(E.FilterSources(s).Select(c => c.InstanceId), Is.EqualTo(new[] { jug.InstanceId }));
        Assert.That(E.CanStart(s, ActionRequest.FilterWater(jug.InstanceId, f1.InstanceId)), Is.Null);
    }

    /// <summary>
    /// Q1107、Q1129 B：开工只按毫升预留来源 2,000 毫升；20 分钟后来源扣 2,000、耗 1 滤芯，净水 2,000 毫升全量存进所选滤水器；
    /// 预览写「滤水器：{名}（{位置}）」「脏水来源：{名}（{位置}） 2000毫升」，完成句含「净水2000毫升存入便携滤水器」（暂用）。
    /// </summary>
    [Test]
    public void Filter_Complete_IntoFilter_SourceDeducted()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        var req = ActionRequest.FilterWater(jug.InstanceId);
        var pv = E.Preview(s, req);
        Assert.That(pv.Notes, Has.Some.EqualTo("滤水器：便携滤水器（随身）").And.Some.EqualTo("脏水来源：分量水壶（地面） 2000毫升"));
        var t0 = s.GameMinute;
        Start(s, req);
        Assert.That((E.ContainerHeldMl(s, jug), jug.LiquidMl), Is.EqualTo((2000, 2000)), "开工只预留");
        Run(s);
        Assert.That(s.GameMinute - t0, Is.EqualTo(20));
        Assert.That((f.LiquidId, f.LiquidMl, jug.LiquidMl, Count(s, "filter_cartridge")), Is.EqualTo(((string?)Clean, 2000, 0, 0)));
        Assert.That(s.Log.Last(l => l.Kind == "ActionCompleted").Text, Does.Contain("净水2000毫升存入便携滤水器"));
        Assert.That(E.FilterCardLine(f), Is.EqualTo("净水2000毫升"));
        Assert.That(E.CanStart(s, ActionRequest.FilterWater(Make(s, Canteen, s.Ground, Dirty, 2000).InstanceId)), Is.EqualTo("滤水器里还有净水，取空后才能再用。"), "有余水不能开下一批");
    }

    /// <summary>Q1129 B：完成时即使随身超过 30 公斤也把 2,000 毫升完整存进随身滤水器。</summary>
    [Test]
    public void Filter_Complete_Overweight_StillFull()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        var fiber = E.CreateItems(s, "fiber", 1, ItemInstance.Carried).Single();
        fiber.Count = (Cfg.Carry.HardGrams - E.CarriedGrams(s)) / 100;   // 起点：随身几乎到 30 公斤
        Start(s, ActionRequest.FilterWater(jug.InstanceId));
        Run(s);
        Assert.That(f.LiquidMl, Is.EqualTo(2000));
        Assert.That(E.CarriedGrams(s), Is.GreaterThan(Cfg.Carry.HardGrams));
    }

    /// <summary>
    /// Q1128 B、Q1131 A、Q1132 A、Q1142：滤水器的存水可直接喝、可作倒水源倒进瓶，但不作倒水目标（瓶的目标行里没有它）；
    /// Q1139 A：详情可「丢弃水」只扣液体、滤水器保留。
    /// </summary>
    [Test]
    public void Filter_Water_Drink_PourOut_NotTarget_DiscardWater()
    {
        var s = Fresh();
        var f = Make(s, Filter, ItemInstance.Carried, Clean, 500);
        var b = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(E.CanStart(s, ActionRequest.UseInstance(f.InstanceId, 5)), Is.Null, "可直接喝");
        Assert.That(E.PourTargets(s, f).Select(r => r.InstanceId), Is.EqualTo(new[] { b.InstanceId }));
        Ok(E.DoInstant(s, InstantRequest.PourWater(f.InstanceId, b.InstanceId, 200)));
        Assert.That((f.LiquidMl, b.LiquidMl), Is.EqualTo((300, 200)));
        Assert.That(E.PourTargets(s, b).Select(r => r.InstanceId), Does.Not.Contain(f.InstanceId), "不作目标");
        var v = E.DiscardViewOf(s, DiscardTarget.CanteenWater(f.InstanceId));
        Assert.That((v.Available, v.Blocked), Is.EqualTo((300, (string?)null)));
    }

    /// <summary>Q1139 A：滤水器 500 毫升净水——消毒液／盐水剂类配方自动取水把它算进来源（预览逐件「便携滤水器（随身）取500毫升」），第 3 天计数计 5 份。</summary>
    [Test]
    public void Filter_CraftSource_And_Counts()
    {
        var s = Fresh();
        var f = Make(s, Filter, ItemInstance.Carried, Clean, 500);
        E.CreateItems(s, "salt", 1, s.Ground);
        Assert.That(E.CraftWaterLines(s, E.Recipe("make_saline"), 1, null), Is.EqualTo(new[] { "便携滤水器（随身）取500毫升" }));
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(5));
        Assert.That(E.CleanWaterPortionsIn(s, p => p == ItemInstance.Carried), Is.EqualTo(5));
        Assert.That(f.LiquidMl, Is.EqualTo(500));
    }

    // ───────────── 地牢预告（Q1140、Q1176） ─────────────

    private GameState Budget()
    {
        var s = Fresh();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        return s;
    }

    /// <summary>Q1140 验收一：四小瓶各 500 毫升、只有滤芯和空滤水器——没有单只容器供足一批，可处理 0；主句为 S10 Q1140 原句。</summary>
    [Test]
    public void Q1140_FourBottles_CartridgeOnly_Zero()
    {
        var s = Budget();
        Bottles(s, ItemInstance.Carried, Dirty, 500, 500, 500, 500);
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried);
        var b = E.ExpeditionWaterBudget(s, "d01");
        Assert.That((b.DirtyMl, b.TreatableMl, b.FilterBatches, b.TabletBatches), Is.EqualTo((2000, 0, 0, 0)));
        Assert.That(E.ExpeditionWaterLines(s, "d01"), Does.Contain("处理后才可饮用：随身脏水2000毫升；按现有净水片/滤芯，最多可处理0毫升（每批2000毫升）。"));
    }

    /// <summary>Q1140 验收二：仅一壶 2,000 毫升而净水片、滤芯、空滤水器齐全——同一份脏水不重复计，合计 2,000。对照：四瓶＋净水片可凑一批 2,000。</summary>
    [Test]
    public void Q1140_OneCanteen_BothMaterials_Only2000()
    {
        var s = Budget();
        Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried);
        Assert.That(E.ExpeditionWaterBudget(s, "d01").TreatableMl, Is.EqualTo(2000));

        var t = Budget();
        Bottles(t, ItemInstance.Carried, Dirty, 500, 500, 500, 500);
        E.CreateItems(t, "purification_tablet", 2, ItemInstance.Carried);
        var bt = E.ExpeditionWaterBudget(t, "d01");
        Assert.That((bt.TabletBatches, bt.TreatableMl), Is.EqualTo((1, 2000)));
    }

    /// <summary>Q1140 验收三：带 500 毫升净水的滤水器计入已有净水，不计作空滤水器——只有它时滤芯不成批。</summary>
    [Test]
    public void Q1140_WetFilter_StockNotEmptyFilter()
    {
        var s = Budget();
        Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried, Clean, 500);
        var b = E.ExpeditionWaterBudget(s, "d01");
        Assert.That((b.StockMl, b.HasFilter, b.TreatableMl), Is.EqualTo((500, false, 0)));
    }

    /// <summary>Q1140：正在用净水片的脏水不进可用脏水，也不算现有净水。</summary>
    [Test]
    public void Q1140_PurifyingWater_NotCounted()
    {
        var s = Budget();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        UseTablet(s, jug);
        var b = E.ExpeditionWaterBudget(s, "d01");
        Assert.That((b.DirtyMl, b.StockMl), Is.EqualTo((500, 0)));
    }

    /// <summary>Q1176 验收：本人有净水片，同行林昭随身一壶 2,000 毫升脏水——预告可处理 2,000；预告只读，不转移物资。</summary>
    [Test]
    public void Q1176_CompanionCanteen_WithMyTablet_2000()
    {
        var s = Budget();
        E.DebugRecruit(s, Lin);
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.CarriedOwner(Lin), Dirty, 2000);
        var before = SaveSerializer.Serialize(s);
        Assert.That(E.ExpeditionWaterBudget(s, "d01").TreatableMl, Is.EqualTo(2000));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "只读");
        Assert.That(E.TabletCandidates(s).Select(r => r.InstanceId), Does.Not.Contain(jug.InstanceId), "开工仍只选本人随身与当前地面");
    }

    // ───────────── 撤水卡与旧档（Q1053—Q1056；00 总则 04） ─────────────

    /// <summary>
    /// 存档 63→64：散落水卡在原处按同水种同总毫升装成水瓶（每瓶 500 毫升，最后一瓶按余量）；锅里的水不动；
    /// 被在办行动预留的那几张改成该行动对新水瓶的毫升预留；读档一次后再读不变。
    /// </summary>
    [Test]
    public void Migrate63To64_LooseCardsBottled_ReservedBecomeHolds_Idempotent()
    {
        var s = Fresh();
        E.CreateItems(s, Dirty, 7, ItemInstance.Carried);
        var held = E.CreateItems(s, Clean, 5, s.Ground).Single();
        var pot = E.CreateItems(s, "pot", 1, ItemInstance.Carried).Single();
        E.CreateItems(s, Clean, 3, ItemInstance.ContainerOwner(pot.InstanceId));
        Start(s, ActionRequest.Wait(30));
        held.ReservedBy = s.Main!.ActionId;
        s.Main.ReservedItemIds.Add(held.InstanceId);
        var json = JObject.Parse(SaveSerializer.Serialize(s));
        json["SchemaVersion"] = "63";
        var t = SaveSerializer.Deserialize(json.ToString(), Cfg);
        Assert.That(t.SchemaVersion, Is.EqualTo("65"));   // B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That(t.Items.Any(i => i.ItemId is Clean or Dirty && !i.InContainer), Is.False, "不再有散落水卡");
        Assert.That(t.Items.Where(i => i.ItemId == Bottle && i.IsCarried).Select(i => (i.LiquidId, i.LiquidMl)), Is.EqualTo(new[] { ((string?)Dirty, 500), (Dirty, 200) }));
        var g = t.Items.Single(i => i.ItemId == Bottle && i.Owner == t.Ground);
        Assert.That((g.LiquidId, g.LiquidMl, g.ReservedBy), Is.EqualTo(((string?)Clean, 500, (int?)null)));
        Assert.That(t.Main!.WaterHolds.Select(h => (h.ContainerId, h.Ml)), Is.EqualTo(new[] { (g.InstanceId, 500) }));
        Assert.That(t.Main.ReservedItemIds, Does.Not.Contain(held.InstanceId));
        Assert.That(E.PotUnits(t, pot.InstanceId), Is.EqualTo(3), "锅里的水不动");
        var again = SaveSerializer.Serialize(t);
        Assert.That(SaveSerializer.Serialize(SaveSerializer.Deserialize(again, Cfg)), Is.EqualTo(again), "再读不变");
    }

    /// <summary>Q1053：手工配方与净水台不再把散落水卡算作原料（份数、来源都只看瓶、壶、滤水器）。</summary>
    [Test]
    public void Q1053_LooseCards_NotCounted_ForRecipes()
    {
        var s = Fresh();
        E.CreateItems(s, Clean, 10, ItemInstance.Carried);
        E.CreateItems(s, "salt", 1, s.Ground);
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(0));
        Assert.That(E.CanStart(s, ActionRequest.Craft("make_saline")), Is.Not.Null);
        Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Assert.That(E.CraftOwnCount(s, Clean), Is.EqualTo(5));
    }
}
