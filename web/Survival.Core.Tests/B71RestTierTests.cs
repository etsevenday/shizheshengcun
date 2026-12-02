using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B71 内核：休息与睡眠按「当前区有没有可实际使用的床位」取两张档位表之一，开工校验同一处（S13「2026-11-20 D39 从床位检查休息和睡眠」、02 Q1043／Q1044）。
/// 期望全部是 S13 D39 档位表的字面量：
/// 有可用床位 休息 30／60／120、睡眠 120／240／480 分钟；无可用床位 休息 15／30／60、睡眠 60／120／240 分钟。
/// 床位按已建成、实际同区、原规则认定可用的真床／床垫；棚、天然室内、野营布不算床；背包里的、未完成、异地的不参与。
/// </summary>
public class B71RestTierTests : TestBase
{
    private static readonly int[] BedRest = { 30, 60, 120 };
    private static readonly int[] BedSleep = { 120, 240, 480 };
    private static readonly int[] NoBedRest = { 15, 30, 60 };
    private static readonly int[] NoBedSleep = { 60, 120, 240 };

    private static FacilityState Camp(GameState s) => s.Locations["camp"].Facility;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private void AssertTiers(GameState s, int[] rest, int[] sleep, string why)
    {
        Assert.That(E.RestTierMinutes(s, ActionType.Rest), Is.EqualTo(rest), why + "：休息档位");
        Assert.That(E.RestTierMinutes(s, ActionType.Sleep), Is.EqualTo(sleep), why + "：睡眠档位");
    }

    /// <summary>开工校验与档位表同源：表内每档都能开始，表外的另一张表专有档（无床时 120／480，有床时 15）被拒。</summary>
    private void AssertStartMatches(GameState s, bool bed)
    {
        foreach (var m in bed ? BedRest : NoBedRest) Assert.That(E.CanStart(s, ActionRequest.Rest(m)), Is.Null, $"休息{m}分钟可开始");
        foreach (var m in bed ? BedSleep : NoBedSleep) Assert.That(E.CanStart(s, ActionRequest.Sleep(m)), Is.Null, $"睡眠{m}分钟可开始");
        if (bed)
        {
            Assert.That(E.CanStart(s, ActionRequest.Rest(15)), Is.EqualTo("休息时长无效"));
            Assert.That(E.CanStart(s, ActionRequest.Sleep(60)), Is.EqualTo("睡眠时长无效"));
        }
        else
        {
            Assert.That(E.CanStart(s, ActionRequest.Rest(120)), Is.EqualTo("休息时长无效"));
            Assert.That(E.CanStart(s, ActionRequest.Sleep(480)), Is.EqualTo("睡眠时长无效"));
        }
    }

    /// <summary>发布配置的两张表与 S13 D39 档位表逐档一致。</summary>
    [Test]
    public void D39_ConfigTables_MatchDesign()
    {
        Assert.That(Cfg.Actions.RestMinutes, Is.EqualTo(BedRest));
        Assert.That(Cfg.Actions.SleepMinutes, Is.EqualTo(BedSleep));
        Assert.That(Cfg.Actions.RestMinutesNoBed, Is.EqualTo(NoBedRest));
        Assert.That(Cfg.Actions.SleepMinutesNoBed, Is.EqualTo(NoBedSleep));
    }

    /// <summary>配置校验：缺任一张无床表即报错（两张表都要有）；配对：发布配置校验通过。</summary>
    [Test]
    public void D39_ConfigValidation_RequiresBothTables()
    {
        var json = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "config.v0.6.json"));
        Assert.That(ConfigLoader.Validate(ConfigLoader.FromJson(json, validate: false)), Is.Empty, "配对：发布配置通过");
        var c = ConfigLoader.FromJson(json, validate: false);
        c.Actions.SleepMinutesNoBed.Clear();
        Assert.That(ConfigLoader.Validate(c), Has.Member("休息与睡眠须有有床、无床两张档位表"));
        var d = ConfigLoader.FromJson(json, validate: false);
        d.Actions.RestMinutesNoBed.Add(7);
        Assert.That(ConfigLoader.Validate(d), Has.Some.Contains("行动时长 7"), "无床表同样要按段长整除");
    }

    private static string ConfigJson() => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "config.v0.6.json"));

    /// <summary>改发布配置 actions 里的一张表后真正加载（FromJson 带校验）；返回加载报错清单，能加载为空。</summary>
    private static IReadOnlyList<string> LoadErrors(string key, Newtonsoft.Json.Linq.JArray value)
    {
        var j = Newtonsoft.Json.Linq.JObject.Parse(ConfigJson());
        j["actions"]![key] = value;
        try { ConfigLoader.FromJson(j.ToString()); return Array.Empty<string>(); }
        catch (ConfigException ex) { return ex.Errors; }
    }

    /// <summary>
    /// 变异补测（M1192，stryker-batch 42fc074f 存活 ConfigLoader:187 三处 Concat→Except）：五张时长表（等待、有床休息／睡眠、无床休息／睡眠）
    /// 各自单独含一个非法档（7 分钟，不是段长 5 的整数倍）都要报错；配对：五张表都合法（发布配置原值）能加载。
    /// </summary>
    [TestCase("waitMinutes")]
    [TestCase("restMinutes")]
    [TestCase("sleepMinutes")]
    [TestCase("restMinutesNoBed")]
    [TestCase("sleepMinutesNoBed")]
    public void ConfigLoad_IllegalTierInOnlyOneTable_Fails(string key)
    {
        var j = Newtonsoft.Json.Linq.JObject.Parse(ConfigJson());
        var original = (Newtonsoft.Json.Linq.JArray)j["actions"]![key]!;
        Assert.That(LoadErrors(key, original), Is.Empty, "配对：原表能加载");
        var bad = new Newtonsoft.Json.Linq.JArray(original.Select(x => (int)x).Append(7));
        Assert.That(LoadErrors(key, bad), Is.EqualTo(new[] { "行动时长 7 须为5的正倍数" }), $"只有 {key} 含非法档");
    }

    /// <summary>
    /// 变异补测（M1192，stryker-batch 42fc074f 存活 ConfigLoader:191 两处 || 逻辑变异）：四张休息／睡眠表（S13 D39 有床、无床各两张）任一张单独为空都要报错；
    /// 配对：四张都不空（发布配置原值）能加载。
    /// </summary>
    [TestCase("restMinutes")]
    [TestCase("sleepMinutes")]
    [TestCase("restMinutesNoBed")]
    [TestCase("sleepMinutesNoBed")]
    public void ConfigLoad_OnlyOneTierTableEmpty_Fails(string key)
    {
        var j = Newtonsoft.Json.Linq.JObject.Parse(ConfigJson());
        Assert.That(LoadErrors(key, (Newtonsoft.Json.Linq.JArray)j["actions"]![key]!), Is.Empty, "配对：原表能加载");
        Assert.That(LoadErrors(key, new Newtonsoft.Json.Linq.JArray()), Is.EqualTo(new[] { "休息与睡眠须有有床、无床两张档位表" }), $"只有 {key} 为空");
    }

    /// <summary>D39-01：营地已建成的床垫（同区、有遮蔽棚）→ 有床表；开工校验同表，8 小时可开始。</summary>
    [Test]
    public void D39_01_BuiltBedSameZone_BedTables()
    {
        var s = New();
        Camp(s).ShelterBuilt = true;
        Camp(s).BedBuilt = true;
        Assert.That(E.BedUsable(s), Is.True);
        AssertTiers(s, BedRest, BedSleep, "营地床垫");
        AssertStartMatches(s, bed: true);
    }

    /// <summary>
    /// D39-01「走原睡眠与实际床加成」：有床时开始睡眠 480 分钟，本段体力速率比同处同条件无床多床垫加成 +1/h（S13 2026-10-27【实现同步】v0.6 尺度床垫睡眠体力额外 +1/h）；
    /// D39-02「无床加成」：无床的遮蔽睡眠（天然室内）不带这 +1。
    /// </summary>
    [Test]
    public void D39_BedBonusOnlyWithRealBed()
    {
        var bed = New();
        Camp(bed).ShelterBuilt = true;
        Camp(bed).BedBuilt = true;
        SetStats(bed, 20, 80, 80, 5, 30, 60);
        Start(bed, ActionRequest.Sleep(480));
        Assert.That(bed.Main!.PlannedMinutes, Is.EqualTo(480));
        var withBed = E.ComputeSegment(bed, bed.Main, bed.Player).Rates.Energy;

        var shed = New();
        Camp(shed).ShelterBuilt = true;   // 同一处遮蔽棚、没有床垫
        SetStats(shed, 20, 80, 80, 5, 30, 60);
        Start(shed, ActionRequest.Sleep(240));
        var noBed = E.ComputeSegment(shed, shed.Main!, shed.Player).Rates.Energy;
        Assert.That(withBed - noBed, Is.EqualTo(1).Within(1e-9), "床垫睡眠体力额外 +1/h");

        var indoor = New();
        E.DebugTeleport(indoor, "hardware");
        SetStats(indoor, 20, 80, 80, 5, 30, 60);
        Start(indoor, ActionRequest.Sleep(240));
        Assert.That(E.ComputeSegment(indoor, indoor.Main!, indoor.Player).Rates.Energy, Is.EqualTo(noBed).Within(1e-9), "天然室内遮蔽睡眠：无床加成");
    }

    /// <summary>D39-02：露天无床（新局营地外部区）与天然室内（五金店，有遮蔽无床）→ 两处都是无床表；原遮蔽各自保持。</summary>
    [Test]
    public void D39_02_OutdoorAndNaturalIndoor_NoBedTables()
    {
        var s = New();
        Assert.That(E.IsSheltered(s, s.Ground), Is.False, "起点核对：营地露天");
        AssertTiers(s, NoBedRest, NoBedSleep, "露天无床");
        AssertStartMatches(s, bed: false);

        var t = New();
        E.DebugTeleport(t, "hardware");
        Assert.That(E.IsSheltered(t, t.Ground), Is.True, "起点核对：天然室内有遮蔽");
        AssertTiers(t, NoBedRest, NoBedSleep, "天然室内无床");
        AssertStartMatches(t, bed: false);
    }

    /// <summary>D39：只有遮蔽棚、或只铺了野营布（睡眠算遮蔽）都不算床——无床表。</summary>
    [Test]
    public void D39_ShedOrTarp_NotABed()
    {
        var s = New();
        Camp(s).ShelterBuilt = true;
        AssertTiers(s, NoBedRest, NoBedSleep, "只有遮蔽棚");

        var t = New();
        var tarp = E.CreateItems(t, "field_tarp", 1, t.Ground).Single();
        Camp(t).TarpInstanceId = tarp.InstanceId;   // 起点：已铺开
        Assert.That(E.SleepSheltered(t, t.Ground), Is.True, "起点核对：野营布让睡眠算遮蔽");
        AssertTiers(t, NoBedRest, NoBedSleep, "只铺野营布");
    }

    /// <summary>D39：背包里的铺垫物品、未完成（施工中）的床垫、异地（别的地点）的床垫都不参与——无床表。</summary>
    [Test]
    public void D39_CarriedUnfinishedOrElsewhere_NotUsable()
    {
        var pack = New();
        Camp(pack).ShelterBuilt = true;
        E.CreateItems(pack, "field_bedroll", 1, ItemInstance.Carried);
        AssertTiers(pack, NoBedRest, NoBedSleep, "背包里的铺垫");

        var building = New();
        Camp(building).ShelterBuilt = true;
        building.StashedWork = new ActionState { Type = ActionType.Build, TargetId = "bed", SourceLocation = "camp", Status = ActionStatus.Paused };
        Assert.That(E.FacilityCardsHere(building).Single(c => c.Kind == "bed").Stage, Is.EqualTo(FacilityStage.Building), "起点核对：床垫施工中");
        AssertTiers(building, NoBedRest, NoBedSleep, "未完成的床垫");

        var away = New();
        Camp(away).ShelterBuilt = true;
        Camp(away).BedBuilt = true;
        E.DebugTeleport(away, "hardware");
        AssertTiers(away, NoBedRest, NoBedSleep, "营地的床垫在异地");
        AssertStartMatches(away, bed: false);
    }

    /// <summary>
    /// 安全屋按区：屋内铺了床垫，人在屋内 → 有床表；出门到同地点的屋外（不同区）→ 无床表（D39-03：原 8 小时计划不得开工，重选合规档可开始）。
    /// </summary>
    [Test]
    public void D39_03_SafehouseInteriorBed_ByZone()
    {
        var s = New();
        Assert.That(E.DebugBuildSafehouse(s), Does.Contain("直接建成"), "起点：营地安全屋");
        s.Locations["camp"].Safehouse!.Interior.BedBuilt = true;
        AssertTiers(s, NoBedRest, NoBedSleep, "屋外：床垫在屋内区");
        Ok(E.EnterSafehouse(s));
        AssertTiers(s, BedRest, BedSleep, "屋内床垫");
        Assert.That(E.CanStart(s, ActionRequest.Sleep(480)), Is.Null);
        Ok(E.ExitSafehouse(s));
        Assert.That(E.CanStart(s, ActionRequest.Sleep(480)), Is.EqualTo("睡眠时长无效"), "床位失效后原 8 小时计划不得开工");
        Assert.That(E.CanStart(s, ActionRequest.Sleep(240)), Is.Null, "重选合规档可开始");
    }

    /// <summary>
    /// 移动途中暂停时人不在床位所在区（暂停里的休息按原规则露天）：营地有床也给无床表；配对：同一营地不在移动途中给有床表。
    /// </summary>
    [Test]
    public void TravelPause_NotAtBed()
    {
        var s = New();
        Camp(s).ShelterBuilt = true;
        Camp(s).BedBuilt = true;
        AssertTiers(s, BedRest, BedSleep, "配对：在营地");
        Start(s, ActionRequest.Travel("field"));
        s.Main!.Status = ActionStatus.Paused;   // 起点：移动途中暂停
        AssertTiers(s, NoBedRest, NoBedSleep, "移动途中");
        Assert.That(E.CanStart(s, ActionRequest.Rest(60)), Is.Null, "暂停里仍可休息无床档");
        Assert.That(E.CanStart(s, ActionRequest.Rest(120)), Is.EqualTo("休息时长无效"));
    }

    /// <summary>
    /// S13 D39「时长减半不额外对恢复率再乘一次折减」：无床休息 15 分钟按原休息速率逐段结算——体力 +6/h（R614：两小时休息提供 12）× 0.25 小时＝+1.5。
    /// </summary>
    [Test]
    public void D39_ShortTier_SameRate()
    {
        var s = New();
        SetStats(s, 20, 80, 80, 5, 90, 60);
        Start(s, ActionRequest.Rest(15));
        Assert.That(s.Main!.PlannedMinutes, Is.EqualTo(15));
        Run(s);
        Assert.That(s.Main, Is.Null);
        Assert.That(s.Stats.Energy, Is.EqualTo(6.5).Within(1e-9));
    }
}
