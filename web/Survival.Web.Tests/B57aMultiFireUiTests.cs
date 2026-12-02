using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B57a 多火源（S09 文首 2026-11-18 Q981；B57-Q981-03「选中第二座点火、投料、取出或收起时只作用于该座」）：
/// 同区两座火堆各一张卡、各自的 DOM id 与点火盘锚；在第二张卡上点「投入木材」只加第二座的燃料，点「点燃」盘记下第二座。
/// </summary>
public class B57aMultiFireUiTests : WebTestBase
{
    /// <summary>当前外部区：首座野外火堆＋追加的一座（直接摆状态，只测网页壳的绑定）。</summary>
    private (FireRef First, FireRef Second) TwoFires()
    {
        var fac = E.FacOf(S, S.Ground)!;
        fac.FireBuilt = true;
        fac.FacilityId = GameEngine.FireIdOf(S.Ground);
        fac.ExtraFires.Add(new FacilityState { FacilityId = GameEngine.FireIdOf(S.Ground) + "#7", FireBuilt = true });
        E.CreateItems(S, "wood", 3, ItemInstance.Carried);
        G.Notify();
        var fires = E.FiresIn(S, S.Ground).ToList();
        Assert.That(fires.Count, Is.EqualTo(2));
        return (fires[0], fires[1]);
    }

    [Test]
    public void SecondFireCard_HasOwnIds_AndAddWoodOnlyFeedsIt()
    {
        var (first, second) = TwoFires();
        var c1 = Ctx.RenderComponent<FireCard>(p => p.Add(x => x.FireKey, first.Key));
        var c2 = Ctx.RenderComponent<FireCard>(p => p.Add(x => x.FireKey, second.Key));
        Assert.That(c1.FindAll("#fire-card"), Has.Count.EqualTo(1), "首座沿旧 id");
        Assert.That(c2.FindAll("#fire-card-7"), Has.Count.EqualTo(1), "追加的一座 fire-card-{序号}");
        Assert.That(c2.Find("[data-pt=fire-ignite]").Id, Is.EqualTo("fc-ignite-7"), "点火盘锚各自一个");

        c2.Find("[data-pt=fire-add-wood]").Click();
        // 每份木材 +BurnMinutesPerWood 分钟（S09 §7 火堆燃料）
        Assert.That(second.Fac.FuelMinutes, Is.EqualTo(E.Config.Fire.BurnMinutesPerWood), "只加到第二座");
        Assert.That(first.Fac.FuelMinutes, Is.EqualTo(0), "首座燃料不变");

        c1.Find("[data-pt=fire-add-wood]").Click();
        Assert.That(first.Fac.FuelMinutes, Is.EqualTo(E.Config.Fire.BurnMinutesPerWood), "首座卡加首座");
        Assert.That(second.Fac.FuelMinutes, Is.EqualTo(E.Config.Fire.BurnMinutesPerWood));
    }

    [Test]
    public void SecondFireCard_IgniteAndMenu_BindThatFire()
    {
        var (_, second) = TwoFires();
        var c2 = Ctx.RenderComponent<FireCard>(p => p.Add(x => x.FireKey, second.Key));
        c2.Find("[data-pt=fire-ignite]").Click();
        Assert.That((G.IgniteMenuOpen, G.IgniteAnchor, G.IgniteFireKey), Is.EqualTo((true, "fc-ignite-7", second.Key)));
        G.CloseIgniteMenu();
        c2.Find("#fire-card-7").Click();
        Assert.That(G.FireMenu, Is.Not.Null);
        Assert.That((G.FireMenu!.FireKey, G.FireMenu.FireId), Is.EqualTo((second.Key, second.Id)), "加工菜单绑定第二座");
        Assert.That(G.Selected.Id, Is.EqualTo(second.Id), "右栏同步第二座");
    }
}
