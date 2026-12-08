using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B41b 里程碑 1：敌踪接近时限、撤退保护、战后撤退离地保留与暂存工作的存档结构（存档 47；46→47 只补默认值；R05 Q416、Q425、Q472）。
/// </summary>
public class B41bMigrationTests : B41aTestBase
{
    /// <summary>把状态写成上一版（schema 46）旧档 JSON：版本号改回 46，去掉 47 才有的字段。</summary>
    protected static string AsSchema46(GameState s)
    {
        var o = JObject.Parse(SaveSerializer.Serialize(s));
        o["SchemaVersion"] = "46";
        ((JObject)o["EnemyCards"]!).Remove("Timers");
        o.Remove("StashedWork");
        foreach (var key in new[] { "Main", "Sub" })
            if (o[key] is JObject a)
                foreach (var f in new[] { "PauseNote", "StartZone", "StartGeneration", "RetreatKept", "RetreatMoveOpen", "ReserveSources" }) a.Remove(f);
        return o.ToString();
    }

    private static uint RngOf(GameState s) => s.Rng.State;

    [Test]
    public void Schema47_ConfigValuesFromR05()
    {
        Assert.That(GameState.CurrentSchema, Is.EqualTo("65"));   // B56 改期望：存档升 58（57→58 水每份100毫升份数×5，SaveMigrator.From57To58，M1083；S10 文首 B53a Q929）；B59b 改期望：存档升 59（58→59 晾制留位原料与烹饪中原料冻结保鲜，SaveMigrator.From58To59；S11 §Q769、§Q1036）：原 "58"；B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That(Cfg.Encounters.ApproachMinutes, Is.EqualTo(new[] { 20, 25, 30, 35, 40 }), "R05 Q416 五档");
        Assert.That(Cfg.Encounters.CardRetreatGuardMinutes, Is.EqualTo(60), "R05 Q416 同卡撤退保护 60 世界分钟");
    }

    [Test]
    public void Schema46To47_OnlyDefaults_Silent()
    {
        // 已采纳新版卡模型的 46 档（开关开着试玩时写下的）：升到 47 只补默认值
        var s = V2Field();
        E.DebugSpawnEnemy(s, "shambler", "field");
        s.Locations["field"].ClearCharges = Math.Max(1, s.Locations["field"].ClearCharges);
        Assert.That(E.Start(s, ActionRequest.Clear()).Ok, Is.True);
        E.Advance(s);
        var rng = RngOf(s);
        var log = s.Log.Count;
        var t = SaveSerializer.Deserialize(AsSchema46(s), CfgV2);
        Assert.That(t.SchemaVersion, Is.EqualTo("65"));   // B56 改期望：存档升 58（57→58 水每份100毫升份数×5，SaveMigrator.From57To58，M1083；S10 文首 B53a Q929）；B59b 改期望：存档升 59（58→59 晾制留位原料与烹饪中原料冻结保鲜，SaveMigrator.From58To59；S11 §Q769、§Q1036）：原 "58"；B57b 改期望：存档升 60（59→60 进行中建造迁成工地，SaveMigrator.From59To60；S09 文首 Q935 B）：原 "59"；B35a2a 改期望：存档升 61（60→61 设施燃料库存，SaveMigrator.From60To61；S14 Q799／Q906 B／Q992 A）：原 "60"；B58 改期望：存档升 62（61→62 有保质实例补写本批完整保鲜时长，SaveMigrator.From61To62；S06 Q1000）：原 "61"；B61a1 改期望：存档升 63（62→63 水装在容器里只升版本，SaveMigrator.From62To63；S10 D6／B61a）；B61a2b 改期望：存档升 64（63→64 散落水卡就地装成水瓶、净水片批次，SaveMigrator.From63To64；S10 B61a Q1053、Q1127）：原 "63"；B63b 改期望：存档升 65（64→65 地图书签，旧档各图九个空位，SaveMigrator.From64To65；S14 D9「旧档无书签就以各图九个空位开始」）：原 "64"
        Assert.That(t.EnemyCards.Timers, Is.Empty);
        Assert.That(t.StashedWork, Is.Null, "旧档无暂存记录即按无暂存处理");
        Assert.That(t.Main!.Type, Is.EqualTo(ActionType.Clear));
        Assert.That(t.Main.ElapsedMinutes, Is.EqualTo(5));
        Assert.That(t.Main.PauseNote, Is.Null);
        Assert.That(t.Main.RetreatKept, Is.False);
        Assert.That(t.Main.ReserveSources, Is.Null);
        Assert.That(t.Log.Count, Is.EqualTo(log), "静默");
        Assert.That(RngOf(t), Is.EqualTo(rng), "不抽随机");
        var once = SaveSerializer.Serialize(t);
        Assert.That(SaveSerializer.Serialize(SaveSerializer.Deserialize(once, CfgV2)), Is.EqualTo(once), "幂等");
    }

    [Test]
    public void NewFields_RoundTrip()
    {
        var s = V2Field();
        s.EnemyCards.Timers["we:3"] = new EnemyCardTimer { Left = 15, GuardUntil = 1234 };
        s.EnemyCards.Timers["group:1"] = new EnemyCardTimer { Left = 0, DueMinute = 999 };
        s.Main = new ActionState
        {
            ActionId = 7, Type = ActionType.Craft, Status = ActionStatus.Paused, PauseReason = PauseReason.EnemyApproach,
            PauseNote = "游荡尸主动接近", StartZone = GameState.ExteriorZone, StartGeneration = 2, RetreatKept = true, RetreatMoveOpen = true,
            ReserveSources = new Dictionary<int, string> { [11] = "p0", [12] = "field" },
        };
        s.StashedWork = s.Main.Clone();
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), CfgV2);
        Assert.That(t.EnemyCards.Timers["we:3"].Left, Is.EqualTo(15));
        Assert.That(t.EnemyCards.Timers["we:3"].GuardUntil, Is.EqualTo(1234));
        Assert.That(t.EnemyCards.Timers["group:1"].DueMinute, Is.EqualTo(999));
        Assert.That(t.Main!.PauseReason, Is.EqualTo(PauseReason.EnemyApproach));
        Assert.That(t.Main.PauseNote, Is.EqualTo("游荡尸主动接近"));
        Assert.That(t.Main.StartGeneration, Is.EqualTo(2));
        Assert.That(t.Main.RetreatKept && t.Main.RetreatMoveOpen, Is.True);
        Assert.That(t.Main.ReserveSources, Is.EqualTo(new Dictionary<int, string> { [11] = "p0", [12] = "field" }));
        Assert.That(t.StashedWork!.ActionId, Is.EqualTo(7));
        var c = s.Clone();
        c.EnemyCards.Timers["we:3"].Left = 5;
        c.StashedWork!.ReserveSources![11] = "x";
        Assert.That(s.EnemyCards.Timers["we:3"].Left, Is.EqualTo(15), "Clone 深拷贝");
        Assert.That(s.StashedWork.ReserveSources![11], Is.EqualTo("p0"));
    }
}
