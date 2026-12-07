using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61b：开局引导卡面指向在撤水卡后改认「容器里的水」。
/// <list type="bullet">
/// <item>PRO08「一份安全的水」（S15 PRO08：让设施把一批脏水实际处理成净水）：S15 D6「用空瓶到已知水源取脏水，倒入现有金属锅煮为净水后按合法转移装回瓶」，
/// 脏水现在装在水瓶／分量水壶里（S10 B61a Q1053 撤水卡）。原规则「随身/锅里的脏水，或锅本身」——随身（不在当前地面）装着脏水的瓶、壶同样指向 PRO08；
/// 地面上的不指向（与原脏水卡同一归属口径）；装净水的、空的瓶不指向；锅照旧指向。</item>
/// <item>PRO02「留住力气」（可直接饮用）：S15 D6「开局引导引用瓶中可见净水」，B61a1 已认水瓶；撤水卡后净水同样装在分量水壶、滤水器存水里，同一口径。</item>
/// </list>
/// 做法：把同卡另会相关的 PRO02／PRO11 记为已完成，只看 PRO08 这一项会不会作为引导给出（GuideContext 无候选时返回 false、不改状态）。
/// </summary>
public class B61bGuideTests : BattleTestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Filter = "water_filter";
    private const string Dirty = "dirty_water";
    private const string Clean = "clean_water";

    /// <summary>新局读完开场对白（营地，PRO08 未完成、可引导）。</summary>
    private GameState Fresh()
    {
        var s = NewStory();
        ReadDialogues(s);
        Assert.That(GameEngine.TaskDone(s, "PRO08"), Is.False);
        return s;
    }

    /// <summary>同卡上另会相关的 PRO02（可直接饮用）、PRO11（地面↔随身转移）记完成，只剩 PRO08 可能被指向。</summary>
    private GameState OnlyPro08()
    {
        var s = Fresh();
        foreach (var id in new[] { "PRO02", "PRO11" }) s.Prologue.Tasks.TryAdd(id, new PrologueTaskRecord { CompletedAt = s.GameMinute, EventId = "test" });
        return s;
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private void AssertPro08(GameState s, string itemId, string owner, string why)
    {
        Assert.That(E.GuideContext(s, "item", itemId, owner), Is.True, why);
        Assert.That(s.Prologue.GuideActive, Is.EqualTo("PRO08"), why);
        Assert.That(E.CurrentHint(s)!.Value.TaskId, Is.EqualTo("PRO08"), why);
    }

    private void AssertNoGuide(GameState s, string itemId, string owner, string why)
    {
        var active = s.Prologue.GuideActive;
        Assert.That(E.GuideContext(s, "item", itemId, owner), Is.False, why);
        Assert.That(s.Prologue.GuideActive, Is.EqualTo(active), why);
    }

    // ───────────── PRO08 ─────────────

    /// <summary>S15 D6：随身装着脏水的水瓶（瓶装脏水）选中时指向 PRO08「一份安全的水」。</summary>
    [Test]
    public void Pro08_CarriedDirtyBottle_Points()
    {
        var s = OnlyPro08();
        Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        AssertPro08(s, Bottle, ItemInstance.Carried, "随身瓶装脏水");
    }

    /// <summary>未把其他项记完成时，随身瓶装脏水按 PRO 编号先给 PRO08（排在 PRO11 之前），且不给 PRO02（脏水会致病，不算可直接饮用）。</summary>
    [Test]
    public void Pro08_CarriedDirtyBottle_BeforePro11_NotPro02()
    {
        var s = Fresh();
        Make(s, Bottle, ItemInstance.Carried, Dirty, 300);
        AssertPro08(s, Bottle, ItemInstance.Carried, "PRO08 编号在 PRO11 之前，且 PRO02 不相关");
    }

    /// <summary>分量水壶装脏水随身同样指向 PRO08（脏水装在水瓶／分量水壶里，S10 B61a）。</summary>
    [Test]
    public void Pro08_CarriedDirtyCanteen_Points()
    {
        var s = OnlyPro08();
        Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        AssertPro08(s, Canteen, ItemInstance.Carried, "随身分量水壶装脏水");
    }

    /// <summary>装净水的瓶不指向 PRO08（净水已是处理后的水）。</summary>
    [Test]
    public void Pro08_CleanBottle_NotPointed()
    {
        var s = OnlyPro08();
        Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        AssertNoGuide(s, Bottle, ItemInstance.Carried, "随身瓶装净水不是 PRO08 目标");
    }

    /// <summary>空瓶不指向 PRO08（没有脏水可处理）。</summary>
    [Test]
    public void Pro08_EmptyBottle_NotPointed()
    {
        var s = OnlyPro08();
        var b = Make(s, Bottle, ItemInstance.Carried);
        Assert.That(b.LiquidMl, Is.EqualTo(0));
        AssertNoGuide(s, Bottle, ItemInstance.Carried, "随身空水瓶");
    }

    /// <summary>当前地面上的瓶装脏水不指向 PRO08（原规则「随身/锅里的脏水」：地面上的脏水卡也不指向，同一归属口径）；捡到随身后指向。</summary>
    [Test]
    public void Pro08_GroundDirtyBottle_NotPointed_UntilCarried()
    {
        var s = OnlyPro08();
        var here = s.CurrentLocation;
        var b = Make(s, Bottle, here, Dirty, 500);
        AssertNoGuide(s, Bottle, here, "当前地面上的瓶装脏水");
        b.Owner = ItemInstance.Carried;
        AssertPro08(s, Bottle, ItemInstance.Carried, "同一瓶随身后指向");
    }

    /// <summary>锅照旧指向 PRO08（原规则「或锅本身」），放在地面也算。</summary>
    [Test]
    public void Pro08_Pot_StillPoints()
    {
        var s = OnlyPro08();
        var here = s.CurrentLocation;
        Make(s, "pot", here);
        AssertPro08(s, "pot", here, "地面上的金属锅");
    }

    /// <summary>PRO08 已完成后，随身瓶装脏水不再指向（已完成项不再作为引导）。</summary>
    [Test]
    public void Pro08_Done_NotPointed()
    {
        var s = OnlyPro08();
        s.Prologue.Tasks.TryAdd("PRO08", new PrologueTaskRecord { CompletedAt = s.GameMinute, EventId = "test" });
        Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        AssertNoGuide(s, Bottle, ItemInstance.Carried, "PRO08 已完成");
    }

    // ───────────── PRO02 ─────────────

    /// <summary>随身分量水壶、滤水器里有可直接饮用的净水时指向 PRO02（与 B61a1 瓶装净水同一口径）。</summary>
    [TestCase(Canteen, 2000)]
    [TestCase(Filter, 2000)]
    public void Pro02_CleanWaterInContainer_Points(string itemId, int ml)
    {
        var s = Fresh();
        s.Prologue.Tasks.TryAdd("PRO11", new PrologueTaskRecord { CompletedAt = s.GameMinute, EventId = "test" });
        Make(s, itemId, ItemInstance.Carried, Clean, ml);
        Assert.That(E.GuideContext(s, "item", itemId, ItemInstance.Carried), Is.True, itemId);
        Assert.That(s.Prologue.GuideActive, Is.EqualTo("PRO02"), itemId);
    }

    /// <summary>空的分量水壶不指向 PRO02。</summary>
    [Test]
    public void Pro02_EmptyCanteen_NotPointed()
    {
        var s = Fresh();
        s.Prologue.Tasks.TryAdd("PRO11", new PrologueTaskRecord { CompletedAt = s.GameMinute, EventId = "test" });
        Make(s, Canteen, ItemInstance.Carried);
        AssertNoGuide(s, Canteen, ItemInstance.Carried, "空分量水壶");
    }
}
