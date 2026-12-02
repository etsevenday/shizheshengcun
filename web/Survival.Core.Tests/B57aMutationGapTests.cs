using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B57a 变异测试补测（b08669db..a1df435b 存活／无覆盖项）：同区第二座火堆上的煅烧、等待加工、右栏路径、柴炉收起与请求火堆键。
/// 出处同 B57aMultiFireTests：S09 文首 2026-11-18 Q981（各工地、火堆、柴炉按具体实例办理，已选目标失效时按真实原因拒绝，不能改投同区另一座）。
/// </summary>
[TestFixture]
public class B57aMutationGapTests : TestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private GameState Camp()
    {
        var s = New();
        E.DebugTeleport(s, "w19_survey");
        s.WorldEnemies.RemoveAll(w => w.LocationId == "w19_survey");
        return s;
    }

    private void BuildWildFire(GameState s)
    {
        // 野外火堆：石4、木2（b35a1 契约 buildRecipes wild_fixed_fire）
        E.CreateItems(s, "stone", 4, s.Ground);
        E.CreateItems(s, "wood", 2, s.Ground);
        Start(s, ActionRequest.Craft("wild_fixed_fire", null, null, 1));
        Run(s);
    }

    /// <summary>两座野外火堆：首座未燃、第二座加木并点燃。</summary>
    private (FireRef First, FireRef Second) TwoFiresSecondLit(GameState s)
    {
        BuildWildFire(s);
        BuildWildFire(s);
        var fires = E.FiresIn(s, s.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(2));
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.AddFuel(4).AtFire(fires[1].Id)));
        var lighter = E.CreateItems(s, "lighter", 1, ItemInstance.Carried).Single();
        Start(s, ActionRequest.Ignite(lighter.InstanceId, fires[1].Id));
        Run(s);
        Assert.That((fires[0].Fac.FireLit, fires[1].Fac.FireLit), Is.EqualTo((false, true)));
        return (fires[0], fires[1]);
    }

    [Test]
    public void ExtraFireIds_FollowNextSiteId()
    {
        var s = Camp();
        Assert.That(s.NextSiteId, Is.EqualTo(1), "新档自增号从 1 起");
        BuildWildFire(s);
        BuildWildFire(s);
        BuildWildFire(s);
        // B57b 改期望（B57 开发假设 1“追加火堆 n 取 GameState.NextSiteId，与工地编号共用一个自增号”；S09 Q935 B 建造先放工地）：
        // 原期望 fire#1、fire#2、NextSiteId 3；现在每次建造先放一张工地占一号（工地 1→首座、工地 2→fire#3、工地 4→fire#5），NextSiteId 6
        Assert.That(E.FiresIn(s, s.Ground).Select(f => f.Id), Is.EqualTo(new[] { "w19_survey:fire", "w19_survey:fire#3", "w19_survey:fire#5" }));
        Assert.That(s.NextSiteId, Is.EqualTo(6));
    }

    [Test]
    public void NullIfPlace_OnlyKeepsFireIds()
    {
        Assert.That(GameEngine.NullIfPlace(null), Is.Null);
        Assert.That(GameEngine.NullIfPlace("camp"), Is.Null, "区 place 写 null（首座／第一座，旧口径）");
        Assert.That(GameEngine.NullIfPlace("camp:fire"), Is.EqualTo("camp:fire"));
        Assert.That(GameEngine.NullIfPlace("w19_survey:fire#3"), Is.EqualTo("w19_survey:fire#3"));
    }

    [Test]
    public void CharcoalOnSecondFire_LoadsIntoThatFireOnly()
    {
        var s = Camp();
        var (first, second) = TwoFiresSecondLit(s);
        E.CreateItems(s, "wood", 12, ItemInstance.Carried);
        var info = E.CharcoalLoadPreview(s, second.Id);
        Assert.That(info.Ok, Is.True, info.Reason);
        Assert.That(info.FuelMinutes, Is.EqualTo(second.Fac.FuelMinutes), "预览读这一座的燃料");
        Ok(E.DoInstant(s, InstantRequest.LoadCharcoal(info.Plan).AtFire(second.Id)));
        Assert.That(E.FireContents(s, second.Id).Count, Is.EqualTo(1), "批次进第二座");
        Assert.That(E.FireContents(s, first.Id).Count, Is.EqualTo(0), "首座不变");
        Assert.That(second.Fac.ProcessingSlots[0], Is.EqualTo(E.FireContents(s, second.Id)[0].InstanceId), "占第二座加工位1");
        // 煅烧完成日志写这一座的加工位1（工位号从 1 起）
        Start(s, ActionRequest.WaitCook(second.Id));
        Run(s);
        Assert.That(s.Log.Any(l => l.Text.Contains("加工位1")), Is.True);
        // 别区火堆键：预览按真实原因拒绝
        var away = E.CharcoalLoadPreview(s, "camp:fire");
        Assert.That((away.Ok, away.Reason), Is.EqualTo((false, "异地不能操作火堆")));
        var none = E.CharcoalLoadPreview(s, "w19_survey:fire#99");
        Assert.That((none.Ok, none.Reason), Is.EqualTo((false, "这里没有火堆")));
    }

    [Test]
    public void CookWaitOnSecondFire_BindsThatFire()
    {
        var s = Camp();
        var (first, second) = TwoFiresSecondLit(s);
        E.CreateItems(s, "wood", 12, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.LoadCharcoal(E.CharcoalLoadPreview(s, second.Id).Plan).AtFire(second.Id)));
        var p2 = E.PreviewCookWait(s, second.Id);
        Assert.That(p2.Ok, Is.True, p2.Reason);
        var p1 = E.PreviewCookWait(s, first.Id);
        Assert.That(p1.Ok, Is.False, "首座没有内容、未燃");
        Assert.That(E.PreviewCookWait(s, "camp:fire").Reason, Is.EqualTo("这里没有火堆"), "别区那一座不算");
        Assert.That(E.CanStart(s, ActionRequest.WaitCook("camp:fire")), Is.EqualTo("这里没有火堆"));
        Start(s, ActionRequest.WaitCook(second.Id));
        Assert.That(s.Main!.TargetId, Is.EqualTo(second.Id), "行动绑定第二座");
        var fuel0 = second.Fac.FuelMinutes;
        Steps(s, 1);
        Assert.That(second.Fac.FuelMinutes, Is.LessThan(fuel0));
        Assert.That(first.Fac.FuelMinutes, Is.EqualTo(0));
    }

    [Test]
    public void FireCrumbs_RootIsTheContainingFire()
    {
        var s = Camp();
        var (_, second) = TwoFiresSecondLit(s);
        var pot = E.CreateItems(s, "pot", 1, ItemInstance.Carried).Single();
        Ok(E.DoInstant(s, InstantRequest.PutInFire(pot.InstanceId).AtFire(second.Id)));
        var crumbs = E.FireCrumbs(s, pot)!;
        Assert.That(crumbs[0].FireId, Is.EqualTo(second.Id), "路径根是锅所在那一座");
        Assert.That(crumbs.Select(c => c.Kind), Is.EqualTo(new[] { "fire", "slot", "pot" }));
        Assert.That(E.FireCrumbs(s, null)![0].FireId, Is.EqualTo("w19_survey:fire"), "无目标为当前区第一座");
        Assert.That(E.FireCrumbs(s, null, null, second.Id)![0].FireId, Is.EqualTo(second.Id));
        Assert.That(E.FireCrumbs(s, null, null, "camp:fire"), Is.Null, "别区那一座不给路径");
    }

    [Test]
    public void PackExtraStove_RemovesOnlyItsEntry_AndUndeployedIsRejected()
    {
        var s = Camp();
        BuildWildFire(s);
        var stove = E.CreateItems(s, "folding_stove", 1, ItemInstance.Carried).Single();
        Assert.That(E.StoveFire(s, stove), Is.Null, "随身柴炉不在任何一座上");
        Start(s, GameEngine.Deploy(stove));
        Run(s);
        var fac = s.Locations["w19_survey"].Facility;
        Assert.That(fac.ExtraFires.Count, Is.EqualTo(1));
        Assert.That(E.StoveFire(s, stove)!.Id, Is.EqualTo("w19_survey:fire#2"));   // B57b 改期望（B57 开发假设 1：与工地共用自增号，首座火堆的工地占了 1 号）：原 "w19_survey:fire#1"
        // 加木后放弃燃料收起：只清这一座
        E.CreateItems(s, "wood", 1, ItemInstance.Carried);
        Ok(E.DoInstant(s, InstantRequest.AddFuel(1).AtFire("w19_survey:fire#2")));
        Assert.That(E.CanStart(s, GameEngine.Pack(stove)), Does.StartWith("柴炉里还剩燃料"), "看这件柴炉自己的燃料");
        Start(s, GameEngine.Pack(stove, abandonFuel: true));
        Run(s);
        Assert.That(fac.ExtraFires.Count, Is.EqualTo(0), "追加的那一座从列表删除");
        Assert.That(fac.FireBuilt, Is.True, "首座野外火堆仍在");
        // 地面上一件没部署的柴炉：收起拒绝
        var loose = E.CreateItems(s, "folding_stove", 1, s.Ground).Single();
        Assert.That(E.CanStart(s, GameEngine.Pack(loose)), Is.EqualTo("这块折叠柴炉没有部署在当前区"));
    }

    [Test]
    public void FireOpsOnMissingOrRemoteFire_RefuseWithRealReason()
    {
        var s = Camp();
        BuildWildFire(s);
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        Assert.That(E.DoInstant(s, InstantRequest.AddFuel(1).AtFire("w19_survey:fire#9")).Reason, Is.EqualTo("这里没有火堆"));
        Assert.That(E.DoInstant(s, InstantRequest.AddFuel(1).AtFire("camp:fire")).Reason, Is.EqualTo("异地不能操作火堆"));
        Assert.That(E.DoInstant(s, InstantRequest.Extinguish().AtFire("camp:fire")).Reason, Is.EqualTo("异地不能操作火堆"));
        Assert.That(E.DoInstant(s, InstantRequest.Extinguish().AtFire("w19_survey:fire#9")).Reason, Is.EqualTo("火堆没有在燃烧"));
        var lighter = E.CreateItems(s, "lighter", 1, ItemInstance.Carried).Single();
        Assert.That(E.CanStart(s, ActionRequest.Ignite(lighter.InstanceId, "w19_survey:fire#9")), Is.EqualTo("这里没有火堆"));
        Assert.That(E.CanStart(s, ActionRequest.Ignite(lighter.InstanceId, "camp:fire")), Is.EqualTo("异地不能操作火堆"));
        var pot = E.CreateItems(s, "pot", 1, ItemInstance.Carried).Single();
        E.MaxPutInFire(s, pot, out var why, null, "w19_survey:fire#9");
        Assert.That(why, Is.EqualTo("这里没有火堆"));
        E.MaxPutInFire(s, pot, out var why2, null, "camp:fire");
        Assert.That(why2, Is.EqualTo("异地不能操作火堆"));
    }
}
