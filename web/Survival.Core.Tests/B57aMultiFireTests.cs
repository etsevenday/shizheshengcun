using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B57a 多火源实例化（S09 文首 2026-11-18 Q981，契约 assets/20261118/b57-q980-q981-construction-multiple-fires.json acceptance B57-Q981-01..04）：
/// 合法外部区内野外固定火堆与不同折叠柴炉可同区任意并存，各座有自己的设施 ID、燃料、加工位与内容；按具体实例办理，不改投同区另一座。
/// （B57-Q981 中「空火堆工地」部分归 B57b 工地测试。）
/// </summary>
[TestFixture]
public class B57aMultiFireTests : TestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static ActionRequest Fire() => ActionRequest.Craft("wild_fixed_fire", null, null, 1);

    /// <summary>临时露营许可点 w19_survey（B22e：柴炉只限临时露营许可点，野外火堆在许可外部区都能建），清掉当地敌人。</summary>
    private GameState Camp()
    {
        var s = New();
        E.DebugTeleport(s, "w19_survey");
        s.WorldEnemies.RemoveAll(w => w.LocationId == "w19_survey");
        return s;
    }

    private void BuildWildFire(GameState s)
    {
        // 野外火堆配方：石4、木2（b35a1 契约 buildRecipes wild_fixed_fire inputs）
        E.CreateItems(s, "stone", 4, s.Ground);
        E.CreateItems(s, "wood", 2, s.Ground);
        Start(s, Fire());
        Run(s);
    }

    private ItemInstance DeployStove(GameState s)
    {
        var stove = E.CreateItems(s, "folding_stove", 1, ItemInstance.Carried).Single();
        Start(s, GameEngine.Deploy(stove));
        Run(s);
        return stove;
    }

    [Test]
    public void Q981_01_TwoWildFiresAndTwoStovesCoexist()
    {
        var s = Camp();
        BuildWildFire(s);
        BuildWildFire(s);
        var st1 = DeployStove(s);
        var st2 = DeployStove(s);
        var fires = E.FiresIn(s, s.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(4), "两座野外火堆与两个不同柴炉同区并存");
        Assert.That(fires.Select(f => f.Id).Distinct().Count(), Is.EqualTo(4), "各座设施 ID 不同");
        Assert.That(fires[0].Id, Is.EqualTo("w19_survey:fire"), "首座沿旧 ID");
        Assert.That(fires[0].Primary, Is.True);
        Assert.That(fires.Skip(1).All(f => f.Id.StartsWith("w19_survey:fire#", StringComparison.Ordinal)), Is.True, "追加的一座 <地点>:fire#n");
        Assert.That(fires.Count(f => f.IsStove), Is.EqualTo(2));
        Assert.That(fires.Where(f => f.IsStove).Select(f => f.Fac.StoveInstanceId), Is.EquivalentTo(new int?[] { st1.InstanceId, st2.InstanceId }));
        // 反序：先柴炉后火堆也可
        var r = Camp();
        DeployStove(r);
        DeployStove(r);
        BuildWildFire(r);
        Assert.That(E.FiresIn(r, r.Ground).Count(), Is.EqualTo(3));
        Assert.That(E.FiresIn(r, r.Ground).Count(f => !f.IsStove), Is.EqualTo(1));
    }

    [Test]
    public void Q981_03_OperationsOnlyTouchTheChosenFire()
    {
        var s = Camp();
        BuildWildFire(s);
        var stove = DeployStove(s);
        var fires = E.FiresIn(s, s.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(2));
        var first = fires[0];
        var second = fires[1];
        Assert.That(second.IsStove, Is.True);
        // 投料：只加到第二座（每份木材 +BurnMinutesPerWood）
        E.CreateItems(s, "wood", 3, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.AddFuel(1).AtFire(second.Id)));
        Assert.That(second.Fac.FuelMinutes, Is.EqualTo(Cfg.Fire.BurnMinutesPerWood));
        Assert.That(first.Fac.FuelMinutes, Is.EqualTo(0), "首座燃料不变");
        // 不带键（旧调用）仍作用于当前区第一座
        Ok(E.DoInstant(s, InstantRequest.AddFuel(1)));
        Assert.That(first.Fac.FuelMinutes, Is.EqualTo(Cfg.Fire.BurnMinutesPerWood));
        Assert.That(second.Fac.FuelMinutes, Is.EqualTo(Cfg.Fire.BurnMinutesPerWood));
        // 点火：只点第二座
        var lighter = E.CreateItems(s, "lighter", 1, ItemInstance.Carried).Single();
        Start(s, ActionRequest.Ignite(lighter.InstanceId, second.Id));
        Run(s);
        Assert.That(second.Fac.FireLit, Is.True);
        Assert.That(first.Fac.FireLit, Is.False, "首座未被点燃");
        Assert.That(E.AnyFireLitAt(s, s.Ground), Is.True, "区内任一座燃烧即算有火源");
        // 放锅：进第二座的加工位，owner 为第二座的设施 ID
        var pot = E.CreateItems(s, "pot", 1, ItemInstance.Carried).Single();
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId).AtFire(second.Id)));
        Assert.That(pot.Owner, Is.EqualTo(ItemInstance.FacilityOwner(second.Id)));
        Assert.That(E.FireSlots(s, second.Id).Count(x => x != null), Is.EqualTo(1));
        Assert.That(E.FireSlots(s, first.Id).Count(x => x != null), Is.EqualTo(0), "首座加工位仍空");
        Assert.That(E.FireKeyOf(s, pot), Is.EqualTo(second.Id));
        // 熄灭：只熄第二座，燃料保留
        var fuel = second.Fac.FuelMinutes;
        Ok(E.DoInstant(s, InstantRequest.Extinguish().AtFire(second.Id)));
        Assert.That((second.Fac.FireLit, second.Fac.FuelMinutes), Is.EqualTo((false, fuel)));
        Assert.That(E.AnyFireLitAt(s, s.Ground), Is.False);
        // 取出：全部取出只取第二座
        var stamp = E.TakeAllStamp(s, second.Id, GameEngine.FireTakeAllId);
        Ok(E.TakeAll(s, second.Id, GameEngine.FireTakeAllId, stamp));
        Assert.That(pot.Owner, Is.EqualTo(s.Ground), "放到这一座所在区地面");
        // 收起：只移除这一座柴炉，首座野外火堆与燃料不变
        Start(s, GameEngine.Pack(stove, abandonFuel: true));
        Run(s);
        var left = E.FiresIn(s, s.Ground).ToList();
        Assert.That(left.Count, Is.EqualTo(1));
        Assert.That(left[0].Id, Is.EqualTo(first.Id));
        Assert.That(left[0].Fac.FuelMinutes, Is.EqualTo(Cfg.Fire.BurnMinutesPerWood));
        Assert.That(E.FireAt(s, second.Id), Is.Null, "按设施 ID 只认那一座，失效即没有、不改投另一座");
    }

    [Test]
    public void Q981_04_SameStoveTwiceStillRejected()
    {
        var s = Camp();
        var st1 = DeployStove(s);
        // 第二次部署同一件实物：沿原预留拒绝
        Assert.That(E.CanStart(s, GameEngine.Deploy(st1)), Is.EqualTo("该物品已被预留"));
        // 不同柴炉可以（正对照）
        var st2 = E.CreateItems(s, "folding_stove", 1, ItemInstance.Carried).Single();
        Assert.That(E.CanStart(s, GameEngine.Deploy(st2)), Is.Null);
    }

    [Test]
    public void Q981_ExtraFireBurnsAndSurvivesSave()
    {
        var s = Camp();
        BuildWildFire(s);
        BuildWildFire(s);
        var second = E.FiresIn(s, s.Ground).ToList()[1];
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.AddFuel(2).AtFire(second.Id)));
        var lighter = E.CreateItems(s, "lighter", 1, ItemInstance.Carried).Single();
        Start(s, ActionRequest.Ignite(lighter.InstanceId, second.Id));
        Run(s);
        var before = second.Fac.FuelMinutes;
        Assert.That(before, Is.GreaterThan(0));
        // 世界推进只烧这一座（首座无燃料未燃）
        Start(s, ActionRequest.Rest(60));
        Run(s);
        Assert.That(second.Fac.FuelMinutes, Is.LessThan(before), "追加的一座照常燃烧");
        // 存读档保留追加的一座
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s));
        var fires = E.FiresIn(t, t.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(2));
        Assert.That(fires[1].Id, Is.EqualTo(second.Id));
        Assert.That(fires[1].Fac.FuelMinutes, Is.EqualTo(second.Fac.FuelMinutes));
    }
}
