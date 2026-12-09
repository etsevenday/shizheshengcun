using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B65a 试玩修复（内核部分）。
/// 2）S12 Q1117「按原自用药品的确认步骤」：给同行者用药的预估带自用那条溢出提示「接近上限：…，溢出部分浪费。」（ActionPreview.OverflowText 原句），
///    原判定（OverflowLines：即时效果超过上限的部分），按患者数值算；绷带回血量按主角医疗等级 1×(1+0.02×L)（同 StartMedicineOn 实际结算）。
/// 4）开发入口「B65a 用于…试用」不再让随身超过 5 张根卡（开局锅、打火器放当前区地面，kit 打火器放地面）。
/// </summary>
public class B65aPlaytestFixTests : TestBase
{
    private const string Lin = "npc_lin_zhao";
    private const string Carried = ItemInstance.Carried;

    private GameState CampWithLin()
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        s.Items.RemoveAll(i => i.ItemId is "bandage" or "oral_rehydration");
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        E.DebugRecruit(s, Lin);
        foreach (var a in s.Actors.Values) { a.Stats.Satiety = 50; a.Stats.Hydration = 50; a.Stats.Morale = 50; }
        return s;
    }

    /// <summary>
    /// 口服补液（配置水分 +35）给水分 80 的林昭：预估写「接近上限：水分溢出15.00，溢出部分浪费。」（80+35−100＝15，Fmt.N 两位小数，原句 Requests.cs OverflowText）。
    /// 配对：主角自己水分 50（按主角算不溢出），林昭水分 50 时也没有这一行。预估只读：林昭水分不变。
    /// </summary>
    [Test]
    public void Q1117_Overflow_ByPatientStats()
    {
        var s = CampWithLin();
        var lin = s.Actors[Lin];
        var ors = E.CreateItems(s, "oral_rehydration", 1, Carried).Single();
        var req = ActionRequest.UseOn(ors.InstanceId, Lin);
        Assert.That(E.Preview(s, req).OverflowText, Is.Null, "配对：林昭水分 50，不溢出");
        lin.Stats.Hydration = 80;
        var p = E.Preview(s, req);
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.OverflowText, Is.EqualTo("接近上限：水分溢出15.00，溢出部分浪费。"));
        Assert.That(s.Stats.Hydration, Is.EqualTo(50), "主角水分 50：若按主角算就不会出这一行");
        Assert.That(lin.Stats.Hydration, Is.EqualTo(80), "预估不改患者");
    }

    /// <summary>
    /// 草药绷带给出血的林昭，林昭健康差 0.5 到上限：主角医疗 L5、林昭 L1——回血按主角 1×(1+0.02×5)＝1.10，溢出 1.10−0.5＝0.60（不是按林昭 L1 的 0.52）。
    /// </summary>
    [Test]
    public void Q1117_Overflow_BandageByHealerLevel()
    {
        var s = CampWithLin();
        var me = s.Actors[GameState.PlayerId];
        var lin = s.Actors[Lin];
        lin.Body.BleedTriggers = 3;
        lin.Body.BleedDamage = 0.4;
        me.Skills["medicine"] = new SkillState { Level = 5 };
        lin.Skills["medicine"] = new SkillState { Level = 1 };
        lin.Stats.Health = lin.Stats.HealthMax - 0.5;
        var band = E.CreateItems(s, "bandage", 1, Carried).Single();
        var p = E.Preview(s, ActionRequest.UseOn(band.InstanceId, Lin));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.OverflowText, Is.EqualTo("接近上限：健康溢出0.60，溢出部分浪费。"));
    }

    /// <summary>
    /// 开发入口：新局随身锅＋打火器（2 张根卡），kit 后随身正好 5 张（绷带、烤肉、木材、净水瓶、空水瓶），不超上限 5（Config.Carry.MaxRootCards），
    /// 锅与打火器到当前区地面；随身没有打火器。
    /// </summary>
    [Test]
    public void DevKit_FitsCarryLimit()
    {
        var s = New();
        var potId = s.Items.Single(i => i.ItemId == "pot" && i.Owner == Carried).InstanceId;
        E.DebugUseForKit(s);
        Assert.That(E.RootCardCount(s), Is.EqualTo(5));
        Assert.That(s.Items.Where(i => i.Owner == Carried).Select(i => i.ItemId).Distinct().OrderBy(x => x),
            Is.EqualTo(new[] { "bandage", "cooked_meat", "water_bottle", "wood" }));
        Assert.That(s.Items.Single(i => i.InstanceId == potId).Owner, Is.EqualTo(s.Ground), "开局锅放当前区地面");
        Assert.That(s.Items.Where(i => i.ItemId == "lighter" && i.Owner == s.Ground).Sum(i => i.Count), Is.GreaterThanOrEqualTo(1), "打火器在地面");
    }
}
