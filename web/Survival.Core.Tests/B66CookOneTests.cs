using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B66 火源工位（需求 R334、R355、R356、R405）：S11 D7「只等这一项」（S13／S01 D7，验收 S14 D7-01／02／03，Q1046 原 C、Q1048 A）、
/// S11 D30 成品沿原工位取出（D30-01 回归）、S11 D31 受热进度旁显示真实关联热源（D31-01／02）。
/// 玩家文字期望写字面量并注明出处（逐字稿 2026-11-19「交互融合 D4—D10 逐字稿」、2026-11-20「D25–D31 制作、建造与加工逐字稿」），另有一条对逐字稿原文核对。
/// </summary>
public class B66CookOneTests : BattleTestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>营地火堆上放锅（可选装水），点燃并给燃料（同 V10CookWaitTests 起点）。</summary>
    private (GameState s, ItemInstance pot) PotOnFire(string? water, int units, int fuel = 180)
    {
        var s = New();
        var pot = First(s, "pot");
        if (water != null && units > 0)
        {
            E.DebugGive(s, water, units, "camp");
            Ok(E.DoInstant(s, InstantRequest.FillPot(First(s, water, "camp").InstanceId, pot.InstanceId, units)));
        }
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId)));
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = fuel;
        return (s, pot);
    }

    private void RootsInPot(GameState s, ItemInstance pot, int n)
    {
        E.DebugGive(s, "raw_root", n, "camp");
        Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(First(s, "raw_root", "camp").InstanceId, pot.InstanceId, n)));
    }

    private ItemInstance RootInSlot(GameState s)
    {
        E.DebugGive(s, "raw_root", 1, "camp");
        Ok(E.DoInstant(s, InstantRequest.PutInFire(First(s, "raw_root", "camp").InstanceId, 1)));
        return E.FireContents(s, "camp").Last(i => !E.IsPot(i));
    }

    private string LastLog(GameState s, string kind) => s.Log.Last(l => l.Kind == kind).Text;

    /// <summary>S11-A10 同款起点：火堆加工位直烤生块根余 10 分钟、锅里水煮生块根余 25 分钟。</summary>
    private (GameState s, ItemInstance roast, ItemInstance boil) Parallel()
    {
        var (s, pot) = PotOnFire("clean_water", 10);
        RootsInPot(s, pot, 1);
        var roast = RootInSlot(s);
        var boil = E.PotFood(s, pot.InstanceId).Single();
        E.ProcessOf(s, roast)!.HeatDoneMinutes = 20;
        E.ProcessOf(s, boil)!.HeatDoneMinutes = 5;
        return (s, roast, boil);
    }

    // ───────────── D7 单项等待 ─────────────

    /// <summary>
    /// D7-01：同火源两项并行，点先完成项（直烤余 10 分钟）的「等这一项」——它实际完成便停（10 分钟），另一项按已过时间正常增长（5→15）；
    /// 行动名「等待{物品名}加工」，完成句「等待加工结束：{物品名}已完成，成品留在原位（{已耗时}）。」（逐字稿 D4—D10「单项等待入口／行动名」「单项失效／结束」）。
    /// 设施级入口仍等全部（预计 25 分钟、两项）。
    /// </summary>
    [Test]
    public void D7_01_WaitOne_StopsWhenItsTargetDone_OtherKeepsGrowing()
    {
        var (s, roast, boil) = Parallel();
        var all = E.PreviewCookWait(s);
        Assert.That((all.Targets.Count, all.EstimatedMinutes), Is.EqualTo((2, (int?)25)), "设施级「等待加工」仍等本火源全部（S11 D7）");

        var opts = E.CookOneOptions(s, roast);
        Assert.That(opts, Has.Count.EqualTo(1), "加工位里的直烤食材唯一指向自己的加工");
        var o = opts[0];
        Assert.That((o.Name, o.Step), Is.EqualTo(("生块根", "烤制")));
        var one = E.PreviewCookWait(s, null, o.ProcessId);
        Assert.That(one.Ok, Is.True, one.Reason);
        Assert.That(one.Targets.Select(t => t.TargetInstanceId), Is.EqualTo(new[] { roast.InstanceId }), "开始前只预估所选实际目标（S11 D7）");
        Assert.That(one.EstimatedMinutes, Is.EqualTo(10));
        Assert.That(one.Excluded, Is.Empty, "单项预估不列同火源其他内容");

        var m0 = s.GameMinute;
        Start(s, ActionRequest.WaitCookOne(null, o.ProcessId));
        Assert.That(s.Main!.Type, Is.EqualTo(ActionType.WaitCook), "同一类等待加工主行动（S01 D7）");
        Assert.That(s.Main.Label, Is.EqualTo("等待生块根加工"), "逐字稿「单项等待入口／行动名」：等待{物品名}加工");
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(s.GameMinute - m0, Is.EqualTo(10), "到该目标真实完成时停止，不多走一段（S01 D7）");
        Assert.That(roast.ItemId, Is.EqualTo("cooked_root"), "成品留在原位");
        Assert.That(roast.InFacility, Is.True);
        Assert.That(boil.ItemId, Is.EqualTo("raw_root"));
        Assert.That(E.ProcessOf(s, boil)!.HeatDoneMinutes, Is.EqualTo(15), "另一项按已过时间正常增长（D7-01）");
        Assert.That(LastLog(s, "ActionCompleted"), Is.EqualTo("等待加工结束：生块根已完成，成品留在原位（10分钟）。"), "逐字稿「单项失效／结束」");
    }

    /// <summary>配对：设施级「等待加工」起点相同仍等全部 25 分钟，完成句沿原「…2项加工全部完成…」（不受单项改动影响）。</summary>
    [Test]
    public void D7_01_Pair_FacilityWait_StillWaitsAll()
    {
        var (s, roast, boil) = Parallel();
        var m0 = s.GameMinute;
        Start(s, ActionRequest.WaitCook());
        Assert.That(s.Main!.Label, Is.EqualTo("等待加工"));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(s.GameMinute - m0, Is.EqualTo(25));
        Assert.That(boil.ItemId, Is.EqualTo("boiled_root"));
        Assert.That(LastLog(s, "ActionCompleted"), Does.Contain("2项加工全部完成"));
    }

    /// <summary>
    /// D7-02：燃料耗尽按原停止口径——只够一段（5 分钟）时等生块根（还需 30 分钟）：一段后火堆熄灭即停，写原停止句，不发成品（停火不会发成品）。
    /// </summary>
    [Test]
    public void D7_02_FuelOut_StopsWithOriginalReason_NoProduct()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 5;
        var root = RootInSlot(s);
        var o = E.CookOneOptions(s, root).Single();
        Start(s, ActionRequest.WaitCookOne(null, o.ProcessId));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Aborted));
        Assert.That(s.Main, Is.Null);
        Assert.That(root.ItemId, Is.EqualTo("raw_root"), "停火不会发成品（D7-02）");
        Assert.That(LastLog(s, "ActionAborted"), Does.StartWith("等待加工停止：火堆燃料耗尽、已熄灭。"), "按原失效／停止口径（S11 D7）");
    }

    /// <summary>D7-02：目标被移除——按原停止句结束，不把消失当完成，也不自动改等同名的另一份（另一份照常只增长、不被当作目标）。</summary>
    [Test]
    public void D7_02_TargetGone_StopsNoAutoSwitchToSameName()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 180;
        var a = RootInSlot(s);
        var b = RootInSlot(s);
        Assert.That(a.InstanceId, Is.Not.EqualTo(b.InstanceId), "起点：两份同名生块根各占一位");
        var o = E.CookOneOptions(s, a).Single();
        Start(s, ActionRequest.WaitCookOne(null, o.ProcessId));
        Steps(s, 1);
        Assert.That(s.Main, Is.Not.Null, "起点核对：一段后仍在等");
        s.Items.Remove(a);   // 只造起点：目标在等待期间消失
        E.SyncFacilities(s);
        E.Advance(s);
        Assert.That(s.Main, Is.Null);
        Assert.That(LastLog(s, "ActionAborted"), Does.StartWith("等待加工停止：有目标已不在火堆里。"));
        Assert.That(s.Log.Any(l => l.Kind == "ActionCompleted" && l.Text.StartsWith("等待加工结束")), Is.False, "消失不当成完成");
        Assert.That(b.ItemId, Is.EqualTo("raw_root"), "不自动改等同名对象");
    }

    /// <summary>D7-02 重载：已开始的单项等待存并恢复真实目标与回执——读档后仍只等这一项、完成写单项完成句。</summary>
    [Test]
    public void D7_02_SaveLoad_RestoresSingleTargetAndReceipt()
    {
        var (s, roast, _) = Parallel();
        var o = E.CookOneOptions(s, roast).Single();
        Start(s, ActionRequest.WaitCookOne(null, o.ProcessId));
        Steps(s, 1);
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That(t.Main!.CookTargets, Is.EqualTo(new[] { o.ProcessId }));
        Assert.That(t.Main.CookSingle, Is.EqualTo("生块根"));
        Assert.That(t.Main.Label, Is.EqualTo("等待生块根加工"));
        Assert.That(Run(t), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(LastLog(t, "ActionCompleted"), Is.EqualTo("等待加工结束：生块根已完成，成品留在原位（10分钟）。"));
    }

    /// <summary>配对（S11 D7「加载旧全部等待继续按原全部绑定」）：设施级等待的存档不带单项字段，读档后仍等全部、写原全部完成句。</summary>
    [Test]
    public void D7_02_Pair_OldFullWait_LoadsAsFull()
    {
        var (s, _, _) = Parallel();
        Start(s, ActionRequest.WaitCook());
        Steps(s, 1);
        var json = SaveSerializer.Serialize(s);
        Assert.That(json, Does.Not.Contain("CookSingle"), "旧档形态：全部等待没有单项字段");
        var t = SaveSerializer.Deserialize(json, Cfg);
        Assert.That(t.Main!.CookSingle, Is.Null);
        Assert.That(t.Main.CookTargets, Has.Count.EqualTo(2));
        Assert.That(Run(t), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(LastLog(t, "ActionCompleted"), Does.Contain("2项加工全部完成"));
    }

    /// <summary>
    /// D7-03（Q1046 原 C）：锅里只有脏水时无纯烧水单项入口——锅卡与锅里的水都不出「等这一项」，硬指烧水进程也拒「这一项已不可等待。」；仍从火源「等待加工」启动。
    /// </summary>
    [Test]
    public void D7_03_Q1046_PureWaterPot_NoSingleEntry_FacilityWaitStillWorks()
    {
        var (s, pot) = PotOnFire("dirty_water", 10);
        Assert.That(E.CookOneOptions(s, pot), Is.Empty, "纯烧水无单项入口（Q1046）");
        foreach (var w in E.PotLiquids(s, pot.InstanceId)) Assert.That(E.CookOneOptions(s, w), Is.Empty);
        var batch = E.ProcessOf(s, pot)!;
        var why = E.PreviewCookWait(s, null, batch.ProcessId).Reason;
        Assert.That(why, Is.EqualTo("这一项已不可等待。"), "逐字稿「单项失效」");
        Assert.That(E.PreviewCookWait(s).Ok, Is.True, "仍从火源「等待加工」启动（D7-03）");
    }

    /// <summary>
    /// D7-03：锅里有一份可等的食材——锅这一格只命中一个，直接绑定（与食材卡同一进程）；净水前置随实际受热推进（脏水先烧，S11 D7）。
    /// </summary>
    [Test]
    public void D7_03_PotOneFood_DirectBind_WaterPrereqAdvances()
    {
        var (s, pot) = PotOnFire("dirty_water", 10);
        RootsInPot(s, pot, 1);
        var food = E.PotFood(s, pot.InstanceId).Single();
        var byPot = E.CookOneOptions(s, pot);
        var byFood = E.CookOneOptions(s, food);
        Assert.That(byPot, Has.Count.EqualTo(1), "只能命中一个时直接绑定（D7-03）");
        Assert.That(byPot[0].ProcessId, Is.EqualTo(byFood.Single().ProcessId));
        Assert.That(byPot[0].Label, Is.EqualTo("生块根 · 水煮"), "Q1048 A 行「{物品名} · {工序}」");
        var m0 = s.GameMinute;
        Start(s, ActionRequest.WaitCookOne(null, byPot[0].ProcessId));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(s.GameMinute - m0, Is.EqualTo(45), "烧水 15 + 水煮 30（S11-A09 同链）");
        Assert.That(food.ItemId, Is.EqualTo("boiled_root"));
    }

    /// <summary>
    /// D7-03（Q1048 A）：锅里两份同名同工序——锅这一格不能唯一绑定，列两条「生块根 · 水煮」，分别对应真实实例，无内部编号。
    /// </summary>
    [Test]
    public void D7_03_Q1048_TwoSameNameCandidates_ListedSeparately_NoNumbers()
    {
        var (s, pot) = PotOnFire("clean_water", 10);
        RootsInPot(s, pot, 2);
        var foods = E.PotFood(s, pot.InstanceId);
        Assert.That(foods, Has.Count.EqualTo(2), "起点：锅里两份生块根");
        var opts = E.CookOneOptions(s, pot);
        Assert.That(opts, Has.Count.EqualTo(2));
        Assert.That(opts.Select(o => o.Label), Is.EqualTo(new[] { "生块根 · 水煮", "生块根 · 水煮" }), "同名同工序逐条列（Q1048 A）");
        Assert.That(opts.Select(o => o.ProcessId).Distinct().Count(), Is.EqualTo(2), "分别对应真实实例");
        Assert.That(opts.Select(o => E.CookOneOptions(s, foods.Single(f => E.ProcessOf(s, f)!.ProcessId == o.ProcessId)).Single().ProcessId),
            Is.EqualTo(opts.Select(o => o.ProcessId)), "每行与该份食材卡自己的入口是同一目标");
        Assert.That(opts.Any(o => o.Label.Contains('#')), Is.False, "无内部编号");
    }

    /// <summary>
    /// D7（锅食谱，Q1158 暂用 A）：远行硬饼的每张食材卡都指向这一份食谱，{物品名} 为成品名；单项等待完成写「远行硬饼已完成」。
    /// </summary>
    [Test]
    public void D7_PotRecipe_EachInputCard_SameTarget_ProductName()
    {
        var (s, pot) = PotOnFire("clean_water", 10);
        E.DebugLearnAllKnowledge(s);   // 只造起点：锅食谱需已学会做法与烹饪等级（同 B16PotRecipeTests）
        s.Skills["cooking"].Level = 5;
        E.DebugPotRecipeKit(s);
        Ok(E.DoInstant(s, InstantRequest.LoadPotRecipe("pot_hardtack", pot.InstanceId)));
        var grains = E.PotFood(s, pot.InstanceId).Where(f => f.ItemId == "grain").ToList();
        Assert.That(grains, Has.Count.EqualTo(2), "起点：锅里两份谷物");
        var a = E.CookOneOptions(s, grains[0]).Single();
        var b = E.CookOneOptions(s, grains[1]).Single();
        Assert.That(b.ProcessId, Is.EqualTo(a.ProcessId));
        Assert.That(a.Name, Is.EqualTo("远行硬饼"));
        Assert.That(E.CookOneOptions(s, pot), Has.Count.EqualTo(1), "锅这一格也只有这一项");
        var m0 = s.GameMinute;
        Start(s, ActionRequest.WaitCookOne(null, a.ProcessId));
        Assert.That(s.Main!.Label, Is.EqualTo("等待远行硬饼加工"));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(s.GameMinute - m0, Is.EqualTo(60), "远行硬饼需 60 有效受热分钟（A07 X1.5）");
        Assert.That(LastLog(s, "ActionCompleted"), Is.EqualTo("等待加工结束：远行硬饼已完成，成品留在原位（1小时）。"));
    }

    /// <summary>唯一目标不再适用：进程已不在（被取出）或目标已腐败时，开工被拒「这一项已不可等待。」；成品、只存放卡不出入口。</summary>
    [Test]
    public void D7_TargetNoLongerValid_Gone_NoEntryForProducts()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 180;
        var root = RootInSlot(s);
        var pid = E.CookOneOptions(s, root).Single().ProcessId;
        Ok(E.DoInstant(s, InstantRequest.TakeOut(root.InstanceId, ItemInstance.Carried)));
        var why = E.Start(s, ActionRequest.WaitCookOne(null, pid));
        Assert.That((why.Ok, why.Reason), Is.EqualTo((false, "这一项已不可等待。")));
        Assert.That(s.Main, Is.Null, "不开工");

        var done = RootInSlot(s);
        done.ItemId = "cooked_root";   // 只造起点：加工位里已是成品
        E.SyncFacilities(s);
        Assert.That(E.CookOneOptions(s, done), Is.Empty, "成品不出「等这一项」");
    }

    /// <summary>配对：本火源未燃烧时入口仍在，但按原等待入口的开工条件拒绝（原句），不是「这一项已不可等待。」。</summary>
    [Test]
    public void D7_FireUnlit_OriginalReason()
    {
        var s = New();
        var root = RootInSlot(s);
        var o = E.CookOneOptions(s, root).Single();
        Assert.That(E.PreviewCookWait(s, null, o.ProcessId).Reason, Is.EqualTo("火堆未燃烧：请先点火（等待加工不会自动点火）"));
    }

    // ───────────── D30 成品沿原工位取出（回归） ─────────────

    /// <summary>D30-01：同一火堆两份同名成品分别从各自原槽取出——取第二槽只动第二槽，第一槽的那份仍在原位；之后再取第一槽。</summary>
    [Test]
    public void D30_01_TwoSameNameProducts_TakeEachFromOwnSlot()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 180;
        var a = RootInSlot(s);
        var b = RootInSlot(s);
        Start(s, ActionRequest.WaitCook());
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That((a.ItemId, b.ItemId), Is.EqualTo(("cooked_root", "cooked_root")), "起点：两槽都是烤熟块根");
        var slots = E.FireSlots(s, "camp");
        Assert.That(slots.Select(x => x?.InstanceId), Is.EqualTo(new int?[] { a.InstanceId, b.InstanceId }));

        Ok(E.DoInstant(s, InstantRequest.TakeOut(b.InstanceId, ItemInstance.Carried)));
        slots = E.FireSlots(s, "camp");
        Assert.That(slots.Select(x => x?.InstanceId), Is.EqualTo(new int?[] { a.InstanceId, null }), "只从第二槽取，第一槽那份留原位");
        Assert.That(b.IsCarried, Is.True);

        Ok(E.DoInstant(s, InstantRequest.TakeOut(a.InstanceId, ItemInstance.Carried)));
        Assert.That(E.FireSlots(s, "camp").All(x => x == null), Is.True);
        Assert.That(Count(s, "cooked_root", ItemInstance.Carried), Is.EqualTo(2));
    }

    // ───────────── D31 受热进度旁的热源 ─────────────

    /// <summary>
    /// D31-01：锅里水煮还需有效受热 30 分钟，本座燃料只够约 20 分钟——显示「热源：火堆」「还需受热30分钟」「当前热源约可维持20分钟」与「燃料不足」；
    /// 同炉另一项直烤同时显示同一份热源时间（不按并行工位重复扣）；向同一火堆合法补木材后立即重算、不再燃料不足。
    /// </summary>
    [Test]
    public void D31_01_NeedVsSustain_FuelShort_RefreshAfterAddFuel_SharedFuel()
    {
        var (s, pot) = PotOnFire("clean_water", 10, fuel: 20);
        RootsInPot(s, pot, 1);
        var boil = E.PotFood(s, pot.InstanceId).Single();
        var roast = RootInSlot(s);
        E.ProcessOf(s, roast)!.HeatDoneMinutes = 20;

        var h = E.HeatSourceOf(s, boil)!;
        Assert.That((h.Source, h.NeedMinutes, h.SustainMinutes, h.Note), Is.EqualTo(("火堆", (int?)30, (int?)20, "燃料不足")));
        Assert.That(h.Text, Is.EqualTo("热源：火堆 · 还需受热30分钟 · 当前热源约可维持20分钟 · 燃料不足"), "逐字稿 D25–D31「热源：{实际设施名}」「还需受热{时长}」「当前热源约可维持{时长}」");
        var r = E.HeatSourceOf(s, roast)!;
        Assert.That((r.NeedMinutes, r.SustainMinutes, r.Note), Is.EqualTo(((int?)10, (int?)20, (string?)null)), "同炉并行物共用同一份热源时间");

        E.DebugGive(s, "wood", 1, "camp");
        Ok(E.DoInstant(s, InstantRequest.AddFuel()));
        h = E.HeatSourceOf(s, boil)!;
        Assert.That((h.SustainMinutes, h.Note), Is.EqualTo(((int?)80, (string?)null)), "补一份木材（+60）后同一次刷新重算");

        Start(s, ActionRequest.Wait(30));
        Steps(s, 1);
        Assert.That(s.Locations["camp"].Facility.FuelMinutes, Is.EqualTo(75), "两项并行一段只扣一份 5 分钟燃料");
        Assert.That(E.HeatSourceOf(s, boil)!.Text, Is.EqualTo("热源：火堆 · 还需受热25分钟 · 当前热源约可维持1小时15分"));
    }

    /// <summary>约可维持按本座实际能供热的完整 5 分钟段：燃料 22 分钟只够 4 段＝20 分钟。</summary>
    [Test]
    public void D31_Sustain_CountsWholeSegments()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 22;
        var root = RootInSlot(s);
        Assert.That(E.HeatSourceOf(s, root)!.SustainMinutes, Is.EqualTo(20));
    }

    /// <summary>
    /// D31-02：锅缺水（食材在空锅里）时不保证按燃料时长完成——只显示热源，不给还需受热、约可维持，不用燃料估计盖过真实原因（状态仍写原缺水句）。
    /// </summary>
    [Test]
    public void D31_02_NoWater_OnlySourceShown()
    {
        var (s, pot) = PotOnFire(null, 0);
        RootsInPot(s, pot, 1);
        var food = E.PotFood(s, pot.InstanceId).Single();
        Assert.That(E.ProcessOf(s, food), Is.Not.Null, "起点：有加工记录但缺水");
        var h = E.HeatSourceOf(s, food)!;
        Assert.That((h.NeedMinutes, h.SustainMinutes, h.Note), Is.EqualTo(((int?)null, (int?)null, (string?)null)));
        Assert.That(h.Text, Is.EqualTo("热源：火堆"));
        Assert.That(E.ContentStatus(s, food), Is.EqualTo("缺水，未加工"), "真实原因照原状态句");
    }

    /// <summary>D31：燃料实际耗尽（熄灭）后只显示事实——沿原燃烧状态「熄灭」，不显示约可维持；点燃但不足一段沿「燃料不足」。</summary>
    [Test]
    public void D31_Exhausted_FactsOnly()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 5;
        var root = RootInSlot(s);
        Start(s, ActionRequest.Wait(30));
        Steps(s, 1);
        Assert.That((fac.FireLit, fac.WentOut), Is.EqualTo((false, true)), "起点核对：燃料耗尽熄灭");
        var h = E.HeatSourceOf(s, root)!;
        Assert.That(h.Text, Is.EqualTo("热源：火堆 · 还需受热25分钟 · 熄灭"));
        Assert.That(h.SustainMinutes, Is.Null);

        fac.FireLit = true;
        fac.FuelMinutes = 3;
        Assert.That(E.HeatSourceOf(s, root)!.Note, Is.EqualTo("燃料不足"));
    }

    /// <summary>D31-02：未受热的存放卡不显示受热进度——加工位里的成品、锅不在火上时锅里的食材都没有热源行；配对：火上正在加工的有。</summary>
    [Test]
    public void D31_02_StoredOrProduct_NoHeatSource()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 60;
        var root = RootInSlot(s);
        Assert.That(E.HeatSourceOf(s, root), Is.Not.Null, "配对：正在加工的有热源行");
        root.ItemId = "cooked_root";   // 只造起点：已是成品
        E.SyncFacilities(s);
        Assert.That(E.HeatSourceOf(s, root), Is.Null);

        var pot = First(s, "pot");
        E.DebugGive(s, "clean_water", 10, "camp");
        Ok(E.DoInstant(s, InstantRequest.FillPot(First(s, "clean_water", "camp").InstanceId, pot.InstanceId, 10)));
        RootsInPot(s, pot, 1);
        Assert.That(E.HeatSourceOf(s, E.PotFood(s, pot.InstanceId).Single()), Is.Null, "锅不在火上：未绑定热源");
    }

    /// <summary>柴炉上的加工写实际设施名「柴炉」。</summary>
    [Test]
    public void D31_StoveName()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 60;
        var root = RootInSlot(s);
        fac.StoveInstanceId = 999;   // 只造起点：这一座是柴炉
        Assert.That(E.HeatSourceOf(s, root)!.Source, Is.EqualTo("柴炉"));
    }

    // ───────────── 变异测试补测（MT_） ─────────────

    /// <summary>
    /// MT（D7、Q1048「按真实候选逐条列」）：锅格候选按放进锅的先后排——生肉先放（实例号大）、生块根后放，列表先生肉后生块根，不按实例号。
    /// </summary>
    [Test]
    public void MT_PotCandidates_OrderByPlacement()
    {
        var (s, pot) = PotOnFire("clean_water", 10);
        var root = E.CreateItems(s, "raw_root", 1, "camp").Single();
        var meat = E.CreateItems(s, "raw_meat", 1, "camp").Single();
        Assert.That(root.InstanceId, Is.LessThan(meat.InstanceId), "起点：生块根实例号较小");
        Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(meat.InstanceId, pot.InstanceId, 1)));
        Ok(E.DoInstant(s, InstantRequest.PutFoodInPot(root.InstanceId, pot.InstanceId, 1)));
        Assert.That(E.CookOneOptions(s, pot).Select(o => o.Label), Is.EqualTo(new[] { "生肉 · 水煮", "生块根 · 水煮" }));
    }

    /// <summary>MT（D7、D31-02）：已过保质期、还没受热保护的食材不出「等这一项」、没有热源行；配对：没过期的有。全部等待预演里它的原因沿原「已腐败，不再加工」。</summary>
    [Test]
    public void MT_ExpiredUnprotected_NoEntryNoHeat_PairFresh()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 60;
        var root = RootInSlot(s);
        Assert.That((E.CookOneOptions(s, root).Count, E.HeatSourceOf(s, root) != null), Is.EqualTo((1, true)), "配对：新鲜的有入口与热源行");
        root.ExpiresAt = s.GameMinute;   // 只造起点：此刻到期、未受热保护
        Assert.That(E.IsSpoiled(s, root), Is.True, "起点核对");
        Assert.That(E.CookOneOptions(s, root), Is.Empty);
        Assert.That(E.HeatSourceOf(s, root), Is.Null);
        Assert.That(E.PreviewCookWait(s).Excluded.Single(x => x.InstanceId == root.InstanceId).Reason, Is.EqualTo("已腐败，不再加工"));
    }

    /// <summary>MT（D31「能确定本座燃烧段不足、此项还不能完成时」才写燃料不足）：还需 30、约可维持正好 30 时够用，不写「燃料不足」。</summary>
    [Test]
    public void MT_SustainEqualsNeed_NotShort()
    {
        var s = New();
        var fac = s.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 30;
        var root = RootInSlot(s);
        Assert.That(E.HeatSourceOf(s, root)!.Text, Is.EqualTo("热源：火堆 · 还需受热30分钟 · 当前热源约可维持30分钟"));
    }

    /// <summary>
    /// MT（D7「开始前右栏只预估所选实际目标」、Q1158 暂用 A）：锅食谱单项预演行用「{成品名} · {工序}」；设施级预演行沿原「{原料名} · {工序}」。开工后绑定目标物品为第一份主食材。
    /// </summary>
    [Test]
    public void MT_PreviewLabels_SingleUsesProductName_FullKeepsOriginal()
    {
        var (s, pot) = PotOnFire("clean_water", 10);
        E.DebugLearnAllKnowledge(s);
        s.Skills["cooking"].Level = 5;
        E.DebugPotRecipeKit(s);
        Ok(E.DoInstant(s, InstantRequest.LoadPotRecipe("pot_hardtack", pot.InstanceId)));
        var p = E.AllProcesses(s).Single(x => x.InputInstanceIds != null);
        Assert.That(E.PreviewCookWait(s, null, p.ProcessId).Targets.Single().Label, Is.EqualTo("远行硬饼 · 烘制"));
        Assert.That(E.PreviewCookWait(s).Targets.Single(t => t.ProcessId == p.ProcessId).Label, Is.EqualTo("谷物 · 烘制"));
        Start(s, ActionRequest.WaitCookOne(null, p.ProcessId));
        Assert.That(s.Main!.CookTargetItems, Is.EqualTo(new[] { p.TargetInstanceId }), "存档里的绑定目标物品与进程同序");
    }

    /// <summary>
    /// B66 试玩修复 3（样式规则源码断言，去注释）：热源行用卡面正文墨色 var(--ink)（浅色纸面上可读），不用 var(--muted)；字号为辅助字号 var(--fs-aux)（14px，不低于 12px 下限）；末尾事实加粗。
    /// </summary>
    [Test]
    public void PlayFix_HeatSrcCss_InkColor_AuxSize()
    {
        var css = SourceText.Web("wwwroot/css/cards.css");
        var rule = css.Split('\n').Single(l => l.StartsWith(".heat-src, .pc-status.heat-src {"));
        Assert.That(rule, Does.Contain("color: var(--ink)").And.Contain("font-size: var(--fs-aux)").And.Not.Contain("--muted"));
        Assert.That(css, Does.Contain(".heat-src .heat-note { font-weight: 700; }"));
        Assert.That(SourceText.Web("wwwroot/css/app.css"), Does.Contain("--fs-aux: 14px;"));
        Assert.That(SourceText.Web("Components/FoodCard.razor"), Does.Contain("<div class=\"heat-src\" data-pt=\"heat-src\">"), "不再叠 tiny 小字类");
    }

    // ───────────── 文案对逐字稿 ─────────────

    /// <summary>R405：本批玩家文字与逐字稿原文一致（逐字稿 2026-11-19 D4—D10、2026-11-20 D25–D31）。</summary>
    [Test]
    public void Copy_MatchesVerbatim()
    {
        var v = File.ReadAllText(Path.Combine(SourceText.Root(), "doc", "策划案", "重墨像素风界面与卡片 v0.9", "重墨 V2 开工裁定与界面逐字稿.md"));
        Assert.That(v, Does.Contain($"| 单项等待入口／行动名 | {GameEngine.CookOneLabel}／{GameEngine.CookOneActionLabel("{物品名}")} |"));
        Assert.That(v, Does.Contain($"| 单项等待目标不唯一（Q1048） | {GameEngine.CookPickTitle}／{GameEngine.CookPickRow("{物品名}", "{工序}")}。"));
        Assert.That(v, Does.Contain($"| 单项失效／结束 | {GameEngine.CookOneGone}／等待加工结束：{{物品名}}已完成，成品留在原位（{{已耗时}}）。 |"));
        Assert.That(GameEngine.CookOneDoneText("{物品名}", 10).Replace("10分钟", "{已耗时}"), Is.EqualTo("等待加工结束：{物品名}已完成，成品留在原位（{已耗时}）。"));
        Assert.That(v, Does.Contain($"「{GameEngine.HeatSourceLine("{实际设施名}")}」「{GameEngine.HeatNeedLine(0).Replace("0分钟", "{时长}")}」「{GameEngine.HeatSustainLine(0).Replace("0分钟", "{时长}")}」"));
    }
}
