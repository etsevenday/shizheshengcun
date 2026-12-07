using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;

namespace Survival.Web.Tests;

/// <summary>
/// B61b 撤水卡回归修复（网页壳）：主行动暂停窗「可用补给」的饮水入口认装着水的水瓶、分量水壶。
/// 规则：S12 D6「瓶装净水／脏水在既有饮水入口进行，以当前选中瓶内100毫升份数为限」；S10／S12 B53a Q929「暂停层与卡下同一饮水窗」；S01 §7 暂停层补给「随身与地面」。
/// 入口文字沿 02 Q975 A／Q976 B 定稿（合同 b56-q975-q979-water-ui-copy.json drinkCopy.pausedClean／pausedDirty、contextualCopy.dirtyWaterRisk），不新写文字。
/// 起点用内核入口造（拿走开局的瓶壶锅与水、给本例的瓶、开工并标暂停），之后点暂停窗里真实的饮水入口与饮水窗按钮。
/// </summary>
public class B61bPauseWaterUiTests : WebTestBase
{
    private const string CopyFile = "b56-q975-q979-water-ui-copy.json";

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>拿走开局的瓶、壶、锅与水（只留本例给的来源）。</summary>
    private void Bare() => S.Items.RemoveAll(i => E.IsWaterContainer(i) || E.IsWaterItem(i.ItemId));

    private ItemInstance Make(string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(S, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    /// <summary>营地等待开工后标成暂停（同 B60aPauseResumeUiTests 起点写法）。</summary>
    private void Paused()
    {
        Ok(E.Start(S, ActionRequest.Wait(60)));
        S.Main!.Status = ActionStatus.Paused;
        S.Main.PauseReason = PauseReason.StatAlert;
        G.Notify();
    }

    private static AngleSharp.Dom.IElement? Entry(IRenderedComponent<PauseLayer> cut, string text) =>
        cut.FindAll("[data-pt=pause-dialog] [data-drink-entry]").FirstOrDefault(b => b.TextContent.Trim() == text);

    /// <summary>随身瓶装净水：暂停窗有「饮用净水·5分钟」，点开饮水窗选 1 份并开始，瓶 500→400 毫升、水分上升，主行动仍暂停。</summary>
    [Test]
    public async Task Paused_CarriedCleanBottle_EntryDrinks100ml()
    {
        Bare();
        var b = Make("water_bottle", ItemInstance.Carried, "clean_water", 500);
        E.DebugSetStats(S, 100, 80, 40, 90, 90, 60);
        Paused();
        var cut = Ctx.RenderComponent<PauseLayer>();
        var entry = Entry(cut, Contract.Text(CopyFile, "drinkCopy.pausedClean"));
        Assert.That(entry, Is.Not.Null, "随身瓶装净水出现饮水入口");
        var hyd = S.Stats.Hydration;

        await entry!.ClickAsync(new MouseEventArgs());
        var go = cut.Find("[data-pt=pause-dialog] [data-drink] .tbar-go");
        Assert.That(go.TextContent.Trim(), Is.EqualTo(DrinkCopy.ActionText(100)));
        await go.ClickAsync(new MouseEventArgs());

        Assert.That(b.LiquidMl, Is.EqualTo(400), "只扣所选 1 份 100 毫升");
        Assert.That(S.Stats.Hydration, Is.GreaterThan(hyd));
        Assert.That(S.Main!.Status, Is.EqualTo(ActionStatus.Paused), "补给后保持暂停");
    }

    /// <summary>当前地面的分量水壶净水同样可用（非移动途中暂停为「随身与地面」）。</summary>
    [Test]
    public void Paused_GroundCanteenClean_EntryShown()
    {
        Bare();
        Make("ration_canteen", S.Ground, "clean_water", 2000);
        Paused();
        var cut = Ctx.RenderComponent<PauseLayer>();
        Assert.That(Entry(cut, Contract.Text(CopyFile, "drinkCopy.pausedClean")), Is.Not.Null);
        Assert.That(cut.Markup, Does.Not.Contain("随身和地面都没有可用的补给。"));
    }

    /// <summary>随身瓶装脏水：出现「仍然饮用脏水」与脏水短稿，点开喝 1 份扣 100 毫升。</summary>
    [Test]
    public async Task Paused_CarriedDirtyBottle_RiskEntryDrinks()
    {
        Bare();
        var b = Make("water_bottle", ItemInstance.Carried, "dirty_water", 500);
        Paused();
        var cut = Ctx.RenderComponent<PauseLayer>();
        Assert.That(cut.Markup, Does.Contain(Contract.Text(CopyFile, "contextualCopy.dirtyWaterRisk")));
        var entry = Entry(cut, Contract.Text(CopyFile, "drinkCopy.pausedDirty"));
        Assert.That(entry, Is.Not.Null);
        Assert.That(Entry(cut, Contract.Text(CopyFile, "drinkCopy.pausedClean")), Is.Null, "没有净水来源就没有净水入口");

        await entry!.ClickAsync(new MouseEventArgs());
        await cut.Find("[data-pt=pause-dialog] [data-drink] .tbar-go").ClickAsync(new MouseEventArgs());
        Assert.That(b.LiquidMl, Is.EqualTo(400));
    }

    /// <summary>配对：只有空瓶时没有饮水入口，写「随身和地面都没有可用的补给。」（原句）。</summary>
    [Test]
    public void Paused_EmptyBottleOnly_NoEntry_NoSupplies()
    {
        Bare();
        // 起点：再拿走暂停窗补给清单里的其余物资（开局罐头等），只看水
        S.Items.RemoveAll(i => i.ItemId is "boiled_root" or "cooked_root" or "boiled_meat" or "cooked_meat" or "canned_food" or "berry" or "bandage" or "antibiotics");
        Make("water_bottle", ItemInstance.Carried);
        Paused();
        var cut = Ctx.RenderComponent<PauseLayer>();
        Assert.That(cut.FindAll("[data-pt=pause-dialog] [data-drink-entry]"), Is.Empty);
        Assert.That(cut.Markup, Does.Not.Contain(Contract.Text(CopyFile, "contextualCopy.dirtyWaterRisk")));
        Assert.That(cut.Markup, Does.Contain("随身和地面都没有可用的补给。"));
    }
}
