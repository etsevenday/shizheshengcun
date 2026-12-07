using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61b 撤水卡回归修复：按水种找饮水来源（暂停层「可用补给」、按物品种类饮用）要认装着水的容器。
/// 规则出处：S12 D6「瓶装净水／脏水在既有饮水入口进行，以当前选中瓶内100毫升份数为限」；S10 B61a Q1053（水只装在容器里，撤水卡）；
/// S10 Q1127「到期前按原饮水资格使用现有饮水入口」（净水片处理中的脏水仍可按脏水喝）；S01 §7 暂停层补给「随身与地面」（移动途中只随身）；
/// S10／S12 B53a Q929 饮水按 N×100 毫升、一次 5 分钟。
/// 原饮水资格（GameEngine.Validate Use）：只用主角随身或当前地面的；预留的不能用。
/// </summary>
public class B61bPauseDrinkTests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Filter = "water_filter";
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";

    /// <summary>新局（无剧情），拿走开局的瓶、壶、锅与水，只留本例给的来源。</summary>
    private GameState Bare()
    {
        var s = New();
        s.Items.RemoveAll(i => E.IsWaterContainer(i) || E.IsWaterItem(i.ItemId));
        return s;
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private static int[] Ids(IEnumerable<ItemInstance> xs) => xs.Select(x => x.InstanceId).ToArray();

    /// <summary>
    /// 随身与当前地面装着净水的瓶、壶都是净水来源（随身在前）；移动途中（只随身）不含地面。
    /// 空瓶、装脏水的瓶、不足 100 毫升的瓶、同伴身上的瓶、预留的瓶都不是。
    /// </summary>
    [Test]
    public void CleanSources_CarriedThenGround_GroundOnlyWhenAllowed_Exclusions()
    {
        var s = Bare();
        var ground = Make(s, Canteen, s.Ground, Clean, 2000);
        var carried = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Make(s, Bottle, ItemInstance.Carried);                                    // 空瓶
        var dirty = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);            // 脏水
        Make(s, Bottle, ItemInstance.Carried, Clean, 50);                         // 不足一份 100 毫升
        Make(s, Bottle, ItemInstance.CarriedOwner("npc_lin_zhao"), Clean, 500);   // 不在主角身上
        var held = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        held.ReservedBy = 999;                                                    // 预留

        Assert.That(Ids(E.DrinkSourcesFor(s, Clean, true)), Is.EqualTo(new[] { carried.InstanceId, ground.InstanceId }), "随身在前，地面在后");
        Assert.That(Ids(E.DrinkSourcesFor(s, Clean, false)), Is.EqualTo(new[] { carried.InstanceId }), "移动途中只随身");
        Assert.That(Ids(E.DrinkSourcesFor(s, Dirty, true)), Is.EqualTo(new[] { dirty.InstanceId }), "脏水只列装脏水的");
    }

    /// <summary>滤水器存水可直接喝（S10 Q1128／B61a2b），同样是净水来源。</summary>
    [Test]
    public void FilterStoredWater_IsCleanSource()
    {
        var s = Bare();
        var f = Make(s, Filter, ItemInstance.Carried, Clean, 2000);
        Assert.That(Ids(E.DrinkSourcesFor(s, Clean, false)), Is.EqualTo(new[] { f.InstanceId }));
    }

    /// <summary>配对：原有来源照旧——锅里的净水、旧档残留的净水卡仍在列，排序同原「随身在前 → 实例号」。</summary>
    [Test]
    public void PotWaterAndLegacyCard_StillListed()
    {
        var s = Bare();
        var pot = Make(s, "pot", s.Ground);
        var potWater = E.CreateItems(s, Clean, 3, ItemInstance.ContainerOwner(pot.InstanceId)).Single();
        var card = E.CreateItems(s, Clean, 2, ItemInstance.Carried).Single();
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Assert.That(Ids(E.DrinkSourcesFor(s, Clean, true)), Is.EqualTo(new[] { card.InstanceId, bottle.InstanceId, potWater.InstanceId }));
        Assert.That(Ids(E.DrinkSourcesFor(s, Clean, false)), Is.EqualTo(new[] { card.InstanceId, bottle.InstanceId }));
    }

    /// <summary>
    /// 主行动暂停时从随身瓶装净水补给：作为子行动开始，一次 5 分钟，只扣所选 1 份 100 毫升（500→400），水分上升；补给后主行动仍暂停。
    /// </summary>
    [Test]
    public void PausedMain_DrinkFromCarriedBottle_SubAction_Takes100ml()
    {
        var s = Bare();
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        SetStats(s, 100, 80, 40, 90, 90, 60);
        Start(s, ActionRequest.Wait(60));
        s.Main!.Status = ActionStatus.Paused;
        var src = E.DrinkSourcesFor(s, Clean, true).First();
        Assert.That(src, Is.SameAs(b));
        var hyd = s.Stats.Hydration;
        var m0 = s.GameMinute;

        Start(s, ActionRequest.UseInstance(src.InstanceId, 1));
        Assert.That(s.Sub, Is.Not.Null, "暂停中作为补给子行动");
        Run(s);
        Assert.That(s.Sub, Is.Null);
        Assert.That(b.LiquidMl, Is.EqualTo(400), "只扣 1×100 毫升");
        Assert.That(s.Stats.Hydration, Is.GreaterThan(hyd));
        Assert.That(s.GameMinute - m0, Is.EqualTo(5), "一次 5 分钟");
        Assert.That(s.Main!.Status, Is.EqualTo(ActionStatus.Paused), "补给后保持暂停");
    }

    /// <summary>净水片处理中的瓶装脏水仍是脏水来源（Q1127「到期前按原饮水资格使用现有饮水入口」）。</summary>
    [Test]
    public void PurifyingDirtyBottles_StillDirtySources()
    {
        var s = Bare();
        var bottles = Enumerable.Range(0, 4).Select(_ => Make(s, Bottle, ItemInstance.Carried, Dirty, 500)).ToArray();
        E.DebugLearnAllKnowledge(s);   // 起点：会做净水片处理（同 B61a2bTests.Fresh）
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        UseTablet(s, bottles);
        Assert.That(E.IsPurifying(s, bottles[0]), Is.True, "起点：处理中");
        Assert.That(Ids(E.DrinkSourcesFor(s, Dirty, false)), Is.EqualTo(Ids(bottles)));
    }

    /// <summary>按物品种类饮用（不指定实例）时也从瓶里喝：只有随身瓶装净水时饮用净水成功，扣 100 毫升；什么都没有时仍拒「没有可用的净水」。</summary>
    [Test]
    public void UseItemByWaterId_DrinksFromBottle_ElseNoSource()
    {
        var s = Bare();
        Assert.That(E.CanStart(s, ActionRequest.UseItem(Clean)), Is.EqualTo("没有可用的净水"));
        var b = Make(s, Bottle, ItemInstance.Carried, Clean, 300);
        SetStats(s, 100, 80, 40, 90, 90, 60);
        Start(s, ActionRequest.UseItem(Clean));
        Run(s);
        Assert.That(b.LiquidMl, Is.EqualTo(200));
    }
}
