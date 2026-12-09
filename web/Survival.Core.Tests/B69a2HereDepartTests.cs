using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B69a2 当前地点卡方位出发（内核）。规则：S02 §D4「在当前地点卡上为每条已揭示、已开通的实际相邻出边提供「{方向} · {地点名}」，沿区域地图现有的八方向和出边顺序……
/// 没有可用方位的路线显示「前往{地点名}」」；B69a Q1077 A（首战、途中身体危险、途中死亡、未能预估耗时、进入远征、入夜倍率变化任一出现先开原确认）；
/// B69a2 Q1242 C（入夜、低体力或合并的倍率变化提醒，以及仅「到达时已入夜」都先确认）、Q1243 A（尸变风险先确认；仅普通阈值提醒直接走、到线按原机制暂停）；
/// S14 D4-01…D4-04。方位名「上/右上/右/右下/下/左下/左/左上」沿 S14 §16；地名按 A08；camp→field 基础 15 分钟、field 在 camp 正右（A08／map-v3 网格）。
/// 时刻：白天 06:00—18:00（S01 昼夜）；体力提醒线 4（不含）、水分提醒线 20（含）（S12 阈值表）。
/// 起点用 Debug* 造（只造起点），之后走真实预估与开工。
/// </summary>
public class B69a2HereDepartTests : TestBase
{
    protected override bool NoEnemyApproach => true;

    private const string FieldName = "农野荒地";   // A08
    private const string HydrationAlert = "途中水分将越过提醒阈值，行动会暂停";   // R09 Q703 原句（Q1243 题面「途中某项数值将越过提醒线，行动会暂停」）

    private GameState At(int minute)
    {
        var s = New();
        s.GameMinute = minute;
        return s;
    }

    private HereDeparture Field(GameState s) => E.HereDepartures(s).Single(d => d.Target == "field");

    private HereDepartCheck Check(GameState s) { var d = Field(s); return E.CheckHereDeparture(s, d.From, d.EdgeId); }

    // ───────────── 按钮与文字（S02 §D4、D4-01） ─────────────

    /// <summary>D4：临时营地的已开通出边一条一枚按钮，农野荒地在正右——「右 · 农野荒地」，绑定 camp__field、基础 15 分钟。只读。</summary>
    [Test]
    public void Buttons_DirectionLabel_PerOpenEdge()
    {
        var s = New();
        var before = Survival.Core.Save.SaveSerializer.Serialize(s);
        var deps = E.HereDepartures(s);
        var open = E.AdjacentUnlocked(s).Select(x => x.Other("camp")).Distinct().ToList();
        Assert.That(deps.Count, Is.EqualTo(open.Count), "每个已开通相邻目的地一枚");
        Assert.That(deps.Select(d => d.Target), Is.EqualTo(open), "沿出边顺序");
        var f = Field(s);
        Assert.That((f.Label, f.EdgeId, f.BaseMinutes, f.From, f.Blocked), Is.EqualTo(("右 · " + FieldName, "camp__field", 15, "camp", (string?)null)));
        Assert.That(Survival.Core.Save.SaveSerializer.Serialize(s), Is.EqualTo(before), "列按钮只读");
    }

    /// <summary>D4：未开通路线不纳入（溪流浅滩已揭示未开通）；跨图层没有方位的写「前往{地点名}」（地穴→墓门缓冲，地牢局部坐标）。</summary>
    [Test]
    public void Buttons_LockedExcluded_NoDirectionUsesGoTo()
    {
        var s = New();
        E.DebugTeleport(s, "stream");
        E.DebugSetProgress(s, "stream", 100);
        E.DebugTeleport(s, "field");
        E.DebugSetProgress(s, "field", 10);
        Assert.That(E.AdjacentLocked(s).Select(x => x.Target), Does.Contain("stream"), "起点：溪流浅滩已揭示未开通");
        Assert.That(E.HereDepartures(s).Select(d => d.Target), Does.Not.Contain("stream"));
        Assert.That(E.HereDepartures(s).Select(d => d.Label), Does.Contain("左 · 临时营地"), "配对：开通的那条照列（营地在荒地正左）");

        var c = B21EntryTests.AtCrypt(E, 2111);
        var buf = E.HereDepartures(c).Single(d => d.Target == "d01_01");
        Assert.That(buf.Direction, Is.EqualTo(MapDirection.None));
        Assert.That(buf.Label, Is.EqualTo("前往" + E.LocName("d01_01")));
    }

    /// <summary>D4「受行动……限制的已开通边按现有原因禁用」：行动进行中按钮带移动开工校验的原句；配对空闲时为 null。</summary>
    [Test]
    public void Buttons_BlockedWhileBusy_WithValidateReason()
    {
        var s = New();
        Assert.That(Field(s).Blocked, Is.Null);
        Start(s, ActionRequest.Wait(30));
        var why = E.TravelLegBlocked(s, "field");
        Assert.That(why, Is.Not.Null.And.Not.Empty);
        Assert.That(Field(s).Blocked, Is.EqualTo(why), "与移动开工校验同一原句");
    }

    // ───────────── 直接出发（D4-01、Q1077 A） ─────────────

    /// <summary>D4-01：白天 08:00、满状态，无提醒也无强制确认——直接走一段：用原移动请求开始，到达农野荒地；同一请求号重复只生效一次。</summary>
    [Test]
    public void D4_01_NoWarning_DirectGo()
    {
        var s = New();
        var c = Check(s);
        Assert.That(c.Reasons, Is.Empty);
        Assert.That((c.Stale, c.Blocked, c.NeedsConfirm, c.DirectGo), Is.EqualTo((false, (string?)null, false, true)));
        Assert.That((c.Request!.Type, c.Request.TargetId), Is.EqualTo((ActionType.Travel, "field")));
        Assert.That(s.Main, Is.Null, "判断只读，不建行动");
        Assert.That(E.Start(s, c.Request.WithRequestId("d4-go")).Ok, Is.True);
        Assert.That(E.Start(s, c.Request.WithRequestId("d4-go")).Duplicate, Is.True, "同一请求号不重复出发");
        Run(s);
        Assert.That(s.CurrentLocation, Is.EqualTo("field"));
    }

    // ───────────── D4-03（Q1242 C） ─────────────

    /// <summary>D4-03 ①：17:55 出发，18:00 起入夜倍率变化（×1.5）——先确认（到达也已入夜）。</summary>
    [Test]
    public void D4_03_NightFactorChange_Confirm()
    {
        var s = At(17 * 60 + 55);
        var c = Check(s);
        Assert.That(c.Preview!.FactorChanges, Is.EqualTo(1));
        Assert.That(c.Preview.PlanWarnings, Has.Some.StartsWith("预计18:00起工作倍率变为×1.5"), "原提醒文案保留");
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.FactorChange, TravelConfirmReason.ArriveNight }));
        Assert.That(c.NeedsConfirm, Is.True);
        Assert.That(s.Main, Is.Null);
    }

    /// <summary>D4-03 ②：白天体力 4.1，途中跌破 4 引起低体力倍率变化（×1.25）——先确认；同时有体力阈值提醒也只算这一类需确认。</summary>
    [Test]
    public void D4_03_LowEnergyFactorChange_Confirm()
    {
        var s = New();
        SetStats(s, 20, 80, 80, 4.1, 90, 60);
        var c = Check(s);
        Assert.That(c.Preview!.FactorChanges, Is.EqualTo(1));
        Assert.That(c.Preview.PlanWarnings, Has.Some.Contains("工作倍率变为×1.25"));
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.FactorChange }));
        Assert.That(c.NeedsConfirm, Is.True);
    }

    /// <summary>D4-03 ③：22:00 已是夜间出发，全程×1.5 没有倍率变化提醒，只报到达时已入夜——仍先确认。</summary>
    [Test]
    public void D4_03_AlreadyNight_OnlyArriveNight_Confirm()
    {
        var s = At(22 * 60);
        var c = Check(s);
        Assert.That(c.Preview!.FactorChanges, Is.EqualTo(0), "起点核对：没有倍率变化提醒");
        Assert.That(c.Preview.FactorAtStart, Is.EqualTo(1.5), "夜间无照明 ×1.5（S01）");
        Assert.That(E.ArrivesAtNight(c.Preview), Is.True);
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.ArriveNight }));
        Assert.That(c.NeedsConfirm, Is.True);
    }

    /// <summary>ArriveNight 配对：16:00 出发白天到达——不算入夜。</summary>
    [Test]
    public void ArriveNight_DaytimeArrival_False()
    {
        var p = E.Preview(At(16 * 60), ActionRequest.Travel("field"));
        Assert.That(p.EstimatedEndMinute, Is.EqualTo(16 * 60 + 15));
        Assert.That(E.ArrivesAtNight(p), Is.False);
    }

    // ───────────── D4-04（Q1243 A） ─────────────

    /// <summary>
    /// D4-04 ①：白天、水分 20.5，途中跌到 20 提醒线——只有普通阈值提醒，直接开始移动；到线按原机制暂停（StatAlert），继续后到达。
    /// </summary>
    [Test]
    public void D4_04_ThresholdOnly_DirectGo_PausesAtLine()
    {
        var s = New();
        SetStats(s, 20, 80, 20.5, 18, 90, 60);
        var c = Check(s);
        Assert.That(c.Preview!.BodyAlerts, Is.EqualTo(new[] { HydrationAlert }), "起点核对：只有普通阈值提醒");
        Assert.That(c.Reasons, Is.Empty);
        Assert.That(c.DirectGo, Is.True);
        Assert.That(E.Start(s, c.Request!.WithRequestId("d4-th")).Ok, Is.True);
        Assert.That(Run(s, autoResume: false), Is.EqualTo(SegmentStatus.Paused));
        Assert.That((s.Main!.PauseReason, s.CurrentLocation), Is.EqualTo((PauseReason.StatAlert, "camp")), "到线按原机制暂停");
        E.Resume(s);
        Run(s);
        Assert.That(s.CurrentLocation, Is.EqualTo("field"));
    }

    /// <summary>D4-04 ②：主角尸变风险（病毒 99.9、免疫 0）——先确认。</summary>
    [Test]
    public void D4_04_VirusRisk_Confirm()
    {
        var s = New();
        E.DebugSetVirus(s, 99.9);
        s.Body.Immunity = 0;
        var c = Check(s);
        Assert.That(c.Preview!.VirusRisks, Has.Count.EqualTo(1));
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.VirusRisk }));
        Assert.That(c.NeedsConfirm, Is.True);
    }

    /// <summary>D4-04 ③：普通阈值提醒与尸变同时出现——只因尸变需确认（同一原确认窗，一条理由）；阈值提醒不另算。</summary>
    [Test]
    public void D4_04_ThresholdPlusVirus_OneConfirm()
    {
        var s = New();
        SetStats(s, 20, 80, 20.5, 18, 90, 60);
        E.DebugSetVirus(s, 99.9);
        s.Body.Immunity = 0;
        var c = Check(s);
        Assert.That(c.Preview!.BodyAlerts, Has.Member(HydrationAlert));
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.VirusRisk }));
    }

    /// <summary>D4-04 ④／B69a 验收：完整新局首次去农野荒地带首战提醒——先确认；同时有普通阈值提醒仍是这一个确认。</summary>
    [Test]
    public void D4_04_FirstBattlePlusThreshold_Confirm()
    {
        var s = NewStory();
        ReadDialogues(s);
        SetStats(s, 20, 80, 20.5, 18, 90, 60);
        var c = Check(s);
        Assert.That(c.Preview!.PlanWarnings, Has.Member("第一次到达农野荒地会遇到一只游荡尸（首战）"), "原提醒文案（R05 Q421 定稿短句）");
        Assert.That(c.Preview.FirstBattle, Is.True);
        Assert.That(c.Preview.BodyAlerts, Has.Member(HydrationAlert));
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.FirstBattle }));
        Assert.That(c.NeedsConfirm, Is.True);
    }

    // ───────────── Q1077 A 其余情形 ─────────────

    /// <summary>
    /// S02 §D4「远征进入或终止……先开原相邻移动确认」：远征进行中、人在墓门缓冲，走回地穴被原移动拒绝而原确认窗给「终止本次远征…」——
    /// 按钮不禁用、点了需确认（ExpeditionLeave）；配对：没有进行中的远征时同一条路可直接走。
    /// </summary>
    [Test]
    public void ExpeditionLeave_ButtonOpensConfirm()
    {
        var free = B21EntryTests.AtBuffer(E, 2136);
        var back = E.HereDepartures(free).Single(x => x.Target == "c03_crypt");
        Assert.That((back.Blocked, back.LeaveConfirm), Is.EqualTo(((string?)null, false)));
        Assert.That(E.CheckHereDeparture(free, back.From, back.EdgeId).DirectGo, Is.True, "配对：未开始远征原路离开不扣惩罚");

        var s = B21EntryTests.AtBuffer(E, 2135);
        s.Progress.Flags.Add("hub_registered");
        Start(s, ActionRequest.Travel("d01_02", true));
        Assert.That(Run(s), Is.EqualTo(SegmentStatus.Completed));
        Assert.That(s.Expedition, Is.Not.Null, "起点：远征已开始");
        E.DebugTeleport(s, "d01_01");
        Assert.That(E.TravelLegBlocked(s, "c03_crypt"), Is.Not.Null, "起点核对：原移动拒绝");
        Assert.That(E.CanAbortExpedition(s), Is.Null, "起点核对：此刻能终止");
        var d = E.HereDepartures(s).Single(x => x.Target == "c03_crypt");
        Assert.That((d.Blocked, d.LeaveConfirm), Is.EqualTo(((string?)null, true)));
        var c = E.CheckHereDeparture(s, d.From, d.EdgeId);
        Assert.That(c.Reasons, Is.EqualTo(new[] { TravelConfirmReason.ExpeditionLeave }));
        Assert.That((c.NeedsConfirm, c.DirectGo), Is.EqualTo((true, false)));
    }

    /// <summary>Q1077 A「途中身体进入危险」：饱食、水分为 0、健康 0.3，途中进入濒死——先确认。</summary>
    [Test]
    public void Q1077_BodyDanger_Confirm()
    {
        var s = New();
        SetStats(s, 0.3, 0, 0, 18, 90, 60);
        var c = Check(s);
        Assert.That(c.Preview!.BodyCut, Is.True, "起点核对：身体预估截止");
        Assert.That(c.Reasons, Does.Contain(TravelConfirmReason.BodyDanger));
        Assert.That(c.NeedsConfirm, Is.True);
    }

    /// <summary>Q1077 A「进入远征」：在墓门缓冲（01）走向危险房间——原「确认开始远征并前往」请求，先确认。</summary>
    [Test]
    public void Q1077_ExpeditionEntry_Confirm()
    {
        var s = B21EntryTests.AtBuffer(E, 2112);
        var d = E.HereDepartures(s).Single(x => x.Target == "d01_02");
        var c = E.CheckHereDeparture(s, d.From, d.EdgeId);
        Assert.That(c.Request!.ConfirmExpedition, Is.True, "与原确认窗同一请求");
        Assert.That(c.Reasons, Does.Contain(TravelConfirmReason.Expedition));
        Assert.That(c.NeedsConfirm, Is.True);
        Assert.That(s.Expedition, Is.Null, "判断不开始远征");
    }

    /// <summary>
    /// Q1077 A 的结构化分类（用构造的预估喂分类函数）：未能预估耗时、预计途中死亡、其他计划提示各自需确认；只有阈值提醒为空。
    /// </summary>
    [Test]
    public void Q1077_Classifier_PlanFailedWouldDieOther()
    {
        ActionPreview P() => new ActionPreview { Ok = true, EstimatedEndMinute = 9 * 60 };
        Assert.That(E.TravelConfirmReasons(new ActionPreview { Ok = true, EstimatedEndMinute = 9 * 60, BodyAlerts = { HydrationAlert } }, false), Is.Empty, "只有阈值提醒");
        var failed = P(); failed.PlanFailed = true;
        Assert.That(E.TravelConfirmReasons(failed, false), Is.EqualTo(new[] { TravelConfirmReason.PlanFailed }), "求不出完成时不判入夜");
        var die = P(); die.WouldDie = true;
        Assert.That(E.TravelConfirmReasons(die, false), Is.EqualTo(new[] { TravelConfirmReason.WouldDie }));
        var other = P(); other.PlanWarnings.Add("其他计划提示");
        Assert.That(E.TravelConfirmReasons(other, false), Is.EqualTo(new[] { TravelConfirmReason.OtherWarning }));
        var exp = P();
        Assert.That(E.TravelConfirmReasons(exp, true), Is.EqualTo(new[] { TravelConfirmReason.Expedition }));
        Assert.That(E.TravelConfirmReasons(new ActionPreview { Ok = false, PlanFailed = true }, true), Is.Empty, "被拒不分类（另按原因处理）");
    }

    // ───────────── 提交重验（D4 第二条） ─────────────

    /// <summary>D4「到提交时重验真实起点、该边」：起点已变或该边不是当前出边——过时，什么都不做；配对当前起点与该边照常判断。</summary>
    [Test]
    public void Stale_FromOrEdgeChanged_DoesNothing()
    {
        var s = New();
        var d = Field(s);
        Assert.That(E.CheckHereDeparture(s, d.From, d.EdgeId).Stale, Is.False, "配对");
        Assert.That(E.CheckHereDeparture(s, "field", d.EdgeId).Stale, Is.True, "起点不是真实当前地点");
        Assert.That(E.CheckHereDeparture(s, d.From, "field__stream").Stale, Is.True, "不是当前已开通出边");
        var t = E.CheckHereDeparture(s, "field", d.EdgeId);
        Assert.That((t.NeedsConfirm, t.DirectGo, t.Request), Is.EqualTo((false, false, (ActionRequest?)null)));
        Assert.That((s.Main, s.CurrentLocation), Is.EqualTo(((ActionState?)null, "camp")));
    }

    /// <summary>D4「期间若仅变为需确认则进入原确认，不能直走」：同一枚按钮，08:00 直走；时间到 17:55 后再点按此刻重算——变为需确认。</summary>
    [Test]
    public void Recheck_BecomesConfirm_NotDirect()
    {
        var s = New();
        var d = Field(s);
        Assert.That(E.CheckHereDeparture(s, d.From, d.EdgeId).DirectGo, Is.True);
        s.GameMinute = 17 * 60 + 55;
        var c = E.CheckHereDeparture(s, d.From, d.EdgeId);
        Assert.That((c.DirectGo, c.NeedsConfirm), Is.EqualTo((false, true)));
    }

    // ───────────── 变异测试补测（bb8c39e7..ffe70d30 存活／无覆盖） ─────────────

    /// <summary>
    /// D4「受行动……限制的已开通边按现有原因禁用」：行动进行中按钮的提交判断——有原因（Blocked）、带着原移动请求、没有需确认理由，
    /// 但既不能直接走也不开确认窗（变异 :70 DirectGo 的 &amp;&amp;→||）。配对：空闲时同一按钮 DirectGo。
    /// </summary>
    [Test]
    public void Busy_Check_BlockedNeitherGoNorConfirm()
    {
        var s = New();
        Assert.That(Check(s).DirectGo, Is.True, "配对：空闲直接走");
        Start(s, ActionRequest.Wait(30));
        var c = Check(s);
        Assert.That(c.Blocked, Is.EqualTo(E.TravelLegBlocked(s, "field")), "移动开工校验原句");
        Assert.That((c.Stale, c.Request != null, c.Reasons.Count), Is.EqualTo((false, true, 0)), "起点核对：不过时、带请求、无需确认理由");
        Assert.That((c.DirectGo, c.NeedsConfirm), Is.EqualTo((false, false)));
    }

    /// <summary>
    /// HereDepartCheck 两个结论的契约（变异 :68、:70）：过时或有原因时，不论有没有需确认理由、有没有请求，都既不直接走也不开确认窗；
    /// 三者都不成立时才按理由分（D4「失败保持在真实起点」「期间若仅变为需确认则进入原确认」）。用构造的结果对象逐个组合断确切值。
    /// </summary>
    [Test]
    public void CheckResult_StaleOrBlocked_Combinations()
    {
        var req = ActionRequest.Travel("field");
        HereDepartCheck C(bool stale, string? blocked, bool reason)
        {
            var c = new HereDepartCheck { Stale = stale, Blocked = blocked, Request = req };
            if (reason) c.Reasons.Add(TravelConfirmReason.ArriveNight);
            return c;
        }
        var rows = new (bool Stale, string? Blocked, bool Reason, bool Confirm, bool Go)[]
        {
            (false, null, true, true, false),
            (false, null, false, false, true),
            (true, null, true, false, false),
            (true, null, false, false, false),
            (false, "行动进行中", true, false, false),
            (false, "行动进行中", false, false, false),
            (true, "行动进行中", true, false, false),
        };
        Assert.That(rows.Length, Is.EqualTo(7));
        foreach (var r in rows)
        {
            var c = C(r.Stale, r.Blocked, r.Reason);
            Assert.That((c.NeedsConfirm, c.DirectGo), Is.EqualTo((r.Confirm, r.Go)), $"Stale={r.Stale} Blocked={r.Blocked ?? "null"} 有理由={r.Reason}");
        }
        Assert.That(new HereDepartCheck().DirectGo, Is.False, "没有请求不直接走");
    }

    /// <summary>
    /// S02 §D4「同方位有多个可走地点时各列一条，绑定各自真实路段」、开发假设 8（移动请求只认目的地，同一目的地只一枚，取出边顺序第一条）：
    /// 测试配置给营地→农野荒地再加一条已开通的边（camp__field_b，30 分钟）——两条出边、只出一枚按钮，绑第一条 camp__field（15 分钟）。
    /// </summary>
    [Test]
    public void TwoEdgesSameTarget_OneButton()
    {
        var cfg = LoadConfig();
        var orig = cfg.Edges.Single(x => x.Id == "camp__field");
        cfg.Edges.Add(new Survival.Core.Config.EdgeConfig { Id = "camp__field_b", A = "camp", B = "field", BaseMinutes = 30, InitiallyUnlocked = true, Bidirectional = true, Gate = orig.Gate, GateAlias = orig.GateAlias });
        var e = new GameEngine(cfg);
        var s = e.NewGame(12345);
        e.DebugLegacyStory(s);
        e.DebugUnlockEdge(s, "camp__field_b");
        Assert.That(e.AdjacentUnlocked(s).Where(x => x.Other("camp") == "field").Select(x => x.Id), Is.EqualTo(new[] { "camp__field", "camp__field_b" }), "起点：两条已开通出边通向农野荒地");
        var deps = e.HereDepartures(s).Where(d => d.Target == "field").ToList();
        Assert.That(deps.Count, Is.EqualTo(1));
        Assert.That((deps[0].EdgeId, deps[0].BaseMinutes, deps[0].Label), Is.EqualTo(("camp__field", 15, "右 · " + FieldName)));
    }

    /// <summary>
    /// 原确认窗「☾ 到达时已入夜」同源判断（B51b Q725「求不出可信完成时不判到达是否入夜」；变异 :110）：到达时刻在夜里（22:00）时，
    /// 可信完成为真；求不出完成（PlanFailed）为假；被拒（!Ok）为假。
    /// </summary>
    [Test]
    public void ArriveNight_OnlyWhenOkAndPlanReliable()
    {
        var night = 22 * 60;   // S01 白天 06:00—18:00
        Assert.That(E.ArrivesAtNight(new ActionPreview { Ok = true, EstimatedEndMinute = night }), Is.True, "配对：可信完成且到达在夜里");
        Assert.That(E.ArrivesAtNight(new ActionPreview { Ok = true, PlanFailed = true, EstimatedEndMinute = night }), Is.False, "求不出完成不判");
        Assert.That(E.ArrivesAtNight(new ActionPreview { Ok = false, EstimatedEndMinute = night }), Is.False, "被拒不判");
    }

    /// <summary>
    /// Q1077 A「途中身体进入危险」的四种原预估信号各自单独成立都算（开发假设 2；变异 :131）：身体预估截止（Q682）、截止内风险句（Q675）、
    /// 「各人风险」（Q702）、概率受伤限定句（Q687）。白天到达、其余全空，每种都只得一条 BodyDanger；四种都没有为空。
    /// </summary>
    [Test]
    public void BodyDanger_EachSignalAlone()
    {
        ActionPreview P() => new ActionPreview { Ok = true, EstimatedEndMinute = 9 * 60 };
        var cut = P(); cut.BodyCutoffMinutes = 10;
        var risk = P(); risk.BodyRisks.Add("风险句");
        var later = P(); later.LaterRisks.Add("约10分钟后：风险句");
        var prob = P(); prob.ProbabilityNote = GameEngine.ProbabilityOnlyNote;
        var cases = new[] { cut, risk, later, prob };
        Assert.That(cases.Length, Is.EqualTo(4));
        foreach (var p in cases)
            Assert.That(E.TravelConfirmReasons(p, false), Is.EqualTo(new[] { TravelConfirmReason.BodyDanger }));
        Assert.That(E.TravelConfirmReasons(P(), false), Is.Empty, "配对：都没有");
    }
}
