using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B66 火源工位网页壳（S11 D7「只等这一项」、Q1046 原 C、Q1048 A；S11 D31 受热进度旁热源；验收 S14 D7-01／D7-03、D31-01／02）：
/// 火堆加工菜单里加工位卡与锅页食材行旁的「等这一项」、锅这一格多项时的「等哪一项」选择层（可取消、取消不推进时间）、
/// 右栏单项预估只列所选目标、加工位食材与锅页食材受热进度旁的热源行。
/// 玩家文字期望为逐字稿原句（重墨 V2 开工裁定与界面逐字稿 2026-11-19 D4—D10、2026-11-20 D25–D31）。
/// </summary>
public class B66CookOneUiTests : WebTestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private FacilityState Fire(int fuel)
    {
        var fac = E.FacOf(S, S.Ground)!;
        fac.FireLit = true;
        fac.FuelMinutes = fuel;
        return fac;
    }

    private ItemInstance RootInSlot()
    {
        var root = E.CreateItems(S, "raw_root", 1, S.Ground).Single();
        Ok(E.DoInstant(S, InstantRequest.PutInFire(root.InstanceId, 1)));
        return root;
    }

    private ItemInstance PotOnFire(string water, int units)
    {
        var pot = S.Items.First(i => i.ItemId == "pot");
        S.Items.RemoveAll(i => i.ItemId == water && i.Owner == S.Ground);   // 只造起点：地面只留这次给的水（同 Core 测试 DebugGive＋First）
        E.DebugGive(S, water, units, S.Ground);
        var w = S.Items.First(i => i.ItemId == water && i.Owner == S.Ground);
        Ok(E.DoInstant(S, InstantRequest.FillPot(w.InstanceId, pot.InstanceId, units)));
        Ok(E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId)));
        return pot;
    }

    private void RootsInPot(ItemInstance pot, int n)
    {
        var r = E.CreateItems(S, "raw_root", n, S.Ground).First();
        Ok(E.DoInstant(S, InstantRequest.PutFoodInPot(r.InstanceId, pot.InstanceId, n)));
    }

    private IRenderedComponent<FireMenu> Menu()
    {
        G.OpenFireMenu();
        Assert.That(G.Panel, Is.EqualTo(GameSession.FireMenuPanel), "起点：火堆加工菜单开着");
        return Ctx.RenderComponent<FireMenu>();
    }

    /// <summary>
    /// D7-01：加工位里正在烤的生块根卡旁有「等这一项」；悬停时右栏预演是这一项（带进程、行动名「等待生块根加工」）；点击开始，
    /// 它完成便停、写「等待加工结束：生块根已完成，成品留在原位（{已耗时}）。」，锅里同时在煮的那份按已过时间增长。
    /// </summary>
    [Test]
    public async Task SlotCard_WaitOne_StartsSingleAndEndsOnItsReceipt()
    {
        var pot = PotOnFire("clean_water", 10);
        RootsInPot(pot, 1);
        var roast = RootInSlot();
        Fire(180);
        E.ProcessOf(S, roast)!.HeatDoneMinutes = 20;
        var boil = E.PotFood(S, pot.InstanceId).Single();
        var cut = Menu();

        var foodSlot = cut.FindAll(".fm-slot.food");
        Assert.That(foodSlot, Has.Count.EqualTo(1), "起点：一个直烤加工位");
        var btn = foodSlot[0].QuerySelector("[data-pt=cook-one-btn]")!;
        Assert.That(btn.TextContent, Is.EqualTo("等这一项"), "逐字稿「单项等待入口」");
        Assert.That(btn.HasAttribute("disabled"), Is.False);
        btn.TriggerEvent("onmouseenter", new MouseEventArgs());
        Assert.That(G.HoverPreview?.CookProcessId, Is.EqualTo(E.ProcessOf(S, roast)!.ProcessId), "悬停预演的是这一项");

        var m0 = S.GameMinute;
        await cut.Find(".fm-slot.food [data-pt=cook-one-btn]").ClickAsync(new MouseEventArgs());
        Assert.That(S.Main, Is.Null, "已结束");
        Assert.That(S.GameMinute - m0, Is.EqualTo(10), "只等这一项（余 10 分钟）");
        Assert.That(S.Log.Last(l => l.Kind == "ActionCompleted").Text, Is.EqualTo("等待加工结束：生块根已完成，成品留在原位（10分钟）。"));
        Assert.That(E.ProcessOf(S, boil)!.HeatDoneMinutes, Is.EqualTo(10), "另一项按已过时间正常增长");
    }

    /// <summary>
    /// D7-03（Q1046 原 C）：锅里只有脏水——锅这一格没有「等这一项」，主层仍有火源级「等待加工」；配对：锅里放进一份生块根后锅这一格出现「等这一项」。
    /// </summary>
    [Test]
    public void PureWaterPot_NoWaitOne_PairWithFood()
    {
        var pot = PotOnFire("dirty_water", 10);
        Fire(180);
        var cut = Menu();
        Assert.That(cut.FindAll(".fm-slot.pot [data-pt=cook-one-btn]"), Is.Empty, "纯烧水不出单项入口（Q1046）");
        Assert.That(cut.Find(".fm-quick button.cook").TextContent, Does.Contain("等待加工"), "仍从火源「等待加工」启动");

        RootsInPot(pot, 1);
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll(".fm-slot.pot [data-pt=cook-one-btn]"), Has.Count.EqualTo(1), "配对：锅里有可等的食材时出现");
    }

    /// <summary>
    /// D7-03（Q1048 A）：锅这一格两份同名生块根不能唯一绑定——点「等这一项」先开「等哪一项」，两行都是「生块根 · 水煮」、无内部编号；
    /// 「取消」关掉选择层、不开工、不推进时间；再开选第一行就开始只等那一份。
    /// </summary>
    [Test]
    public async Task PotSlot_TwoCandidates_PickLayer_CancelThenPick()
    {
        var pot = PotOnFire("clean_water", 10);
        RootsInPot(pot, 2);
        Fire(180);
        var cut = Menu();
        Assert.That(cut.FindAll("[data-pt=cook-pick]"), Is.Empty, "起点：选择层未开");

        cut.Find(".fm-slot.pot [data-pt=cook-one-btn]").Click();
        var pick = cut.Find("[data-pt=cook-pick]");
        Assert.That(pick.QuerySelector(".cook-pick-title")!.TextContent, Is.EqualTo("等哪一项"), "Q1048 A 标题");
        var rows = pick.QuerySelectorAll("[data-pt=cook-pick-row]");
        Assert.That(rows.Select(r => r.TextContent), Is.EqualTo(new[] { "生块根 · 水煮", "生块根 · 水煮" }), "Q1048 A 行「{物品名} · {工序}」，同名逐条列");

        var m0 = S.GameMinute;
        cut.Find("[data-pt=cook-pick-cancel]").Click();
        Assert.That(cut.FindAll("[data-pt=cook-pick]"), Is.Empty, "取消关掉选择层");
        Assert.That((S.Main, S.GameMinute), Is.EqualTo(((ActionState?)null, m0)), "取消不启动等待、不推进时间");

        cut.Find(".fm-slot.pot [data-pt=cook-one-btn]").Click();
        var first = E.CookOneOptions(S, pot)[0];
        var run = cut.Find("[data-pt=cook-pick-row]").ClickAsync(new MouseEventArgs());
        Assert.That(S.Main?.CookTargets, Is.EqualTo(new[] { first.ProcessId }), "只绑定所选那一份");
        Assert.That(S.Main!.Label, Is.EqualTo("等待生块根加工"));
        await run;
    }

    /// <summary>D7（锅页）：进锅这一层后，锅里每张正在加工的食材行旁都有「等这一项」，指向各自那一份。</summary>
    [Test]
    public void PotPage_EachFoodRow_HasWaitOne()
    {
        var pot = PotOnFire("clean_water", 10);
        RootsInPot(pot, 2);
        Fire(180);
        var cut = Menu();
        var potSlot = E.FireSlots(S, S.Ground).FindIndex(x => x != null && E.IsPot(x));
        G.FireMenuPickSlot(potSlot);
        cut.Render();
        // B50b3 改选择器（§Q850／§Q851：锅页食材由「每份一行」改为逐槽单卡 [data-pt=pot-food-card]），期望不变
        var rows = cut.FindAll(".fm-obj [data-pt=pot-food-card]");
        Assert.That(rows, Has.Count.EqualTo(2), "起点：锅页两张食材卡");
        Assert.That(rows.Select(r => r.QuerySelectorAll("[data-pt=cook-one-btn]").Length), Is.EqualTo(new[] { 1, 1 }));
    }

    /// <summary>
    /// D31-01：加工位里的生块根受热进度旁显示「热源：火堆 · 还需受热30分钟 · 当前热源约可维持20分钟 · 燃料不足」；
    /// D31-02 配对：已烤熟留在原位的成品不显示热源行。
    /// </summary>
    [Test]
    public void SlotFood_HeatSourceLine_AndProductHasNone()
    {
        var root = RootInSlot();
        Fire(20);
        var cut = Menu();
        Assert.That(cut.Find(".fm-slot.food [data-pt=heat-src]").TextContent,
            Is.EqualTo("热源：火堆 · 还需受热30分钟 · 当前热源约可维持20分钟 · 燃料不足"), "逐字稿 D25–D31 工位受热区三句＋原「燃料不足」");

        root.ItemId = "cooked_root";   // 只造起点：已是成品
        E.SyncFacilities(S);
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll(".fm-slot.food [data-pt=heat-src]"), Is.Empty, "成品不显示受热进度与热源");
        Assert.That(cut.FindAll(".fm-slot.food [data-pt=cook-one-btn]"), Is.Empty, "成品没有「等这一项」");
    }

    /// <summary>D31：锅页里正在水煮的食材行与锅里正在烧的水行都显示热源行。</summary>
    [Test]
    public void PotPage_FoodAndWater_HeatSourceLines()
    {
        var pot = PotOnFire("dirty_water", 10);
        Fire(60);
        var cut = Menu();
        var potSlot = E.FireSlots(S, S.Ground).FindIndex(x => x != null && E.IsPot(x));
        G.FireMenuPickSlot(potSlot);
        cut.Render();
        Assert.That(cut.Find(".fm-obj .pc-row.liquid [data-pt=heat-src]").TextContent, Is.EqualTo("热源：火堆 · 还需受热15分钟 · 当前热源约可维持1小时"), "烧水 15 分钟（S11 净水）");

        RootsInPot(pot, 1);
        G.Notify();
        cut.Render();
        Assert.That(cut.Find(".fm-obj [data-pt=pot-food-card] [data-pt=heat-src]").TextContent, Is.EqualTo("热源：火堆"), "还在等水净化：只呈现可信部分（D31-02）");
    }

    // ───────────── 试玩修复（M1245） ─────────────

    /// <summary>
    /// 试玩修复 1（S11 D7「开始前右栏只预估所选实际目标」）：火堆加工菜单（面板 fire）开着时，悬停加工位卡「等这一项」，
    /// 完整右栏 DetailPanel 显示这一项的预估（行「生块根 · 烤制」，不写“全部完成才结束”）。
    /// </summary>
    [Test]
    public void PlayFix_DetailPanel_HoverWaitOne_ShowsSinglePreviewUnderFireMenu()
    {
        var pot = PotOnFire("clean_water", 10);
        RootsInPot(pot, 1);
        RootInSlot();
        Fire(180);
        var cut = Menu();
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(rail.FindAll("[data-pt=cook-plan]"), Is.Empty, "起点：右栏没有等待预估");

        cut.Find(".fm-slot.food [data-pt=cook-one-btn]").TriggerEvent("onmouseenter", new MouseEventArgs());
        rail.Render();
        var plan = rail.Find("[data-pt=cook-plan]");
        Assert.That(plan.QuerySelectorAll("[data-pt=cook-target]").Select(r => r.TextContent), Is.EqualTo(new[] { "生块根 · 烤制约30分钟" }), "目标行只有这一项");
        Assert.That(plan.TextContent, Does.Not.Contain("全部完成").And.Not.Contain("水煮"), "只预估所选这一项");
    }

    /// <summary>配对（不改既有行为）：火堆加工菜单里悬停主层「等待加工」，右栏仍不被悬停预测接管（原规则：面板开着时悬停预测不进右栏）。</summary>
    [Test]
    public void PlayFix_Pair_DetailPanel_HoverFacilityWait_UnchangedUnderFireMenu()
    {
        RootInSlot();
        Fire(180);
        var cut = Menu();
        var rail = Ctx.RenderComponent<DetailPanel>();
        cut.Find(".fm-quick button.cook").TriggerEvent("onmouseenter", new MouseEventArgs());
        Assert.That(G.HoverPreview?.Type, Is.EqualTo(ActionType.WaitCook), "起点核对：确有悬停预测");
        rail.Render();
        Assert.That(rail.FindAll("[data-pt=cook-plan]"), Is.Empty);
    }

    /// <summary>试玩修复 2：锅格展开「等哪一项」时，把选择层交给 survival.revealNearest 滚进菜单可视区（取消行标 data-reveal-last）；收起再开会再滚一次。</summary>
    [Test]
    public void PlayFix_PickLayer_RevealedOnOpen()
    {
        var pot = PotOnFire("clean_water", 10);
        RootsInPot(pot, 2);
        Fire(180);
        var cut = Menu();
        int Reveals() => Ctx.JSInterop.Invocations.Count(i => i.Identifier == "survival.revealNearest");
        Assert.That(Reveals(), Is.EqualTo(0), "起点：未滚动");
        cut.Find(".fm-slot.pot [data-pt=cook-one-btn]").Click();
        Assert.That(Reveals(), Is.EqualTo(1), "展开即滚到可见");
        Assert.That(cut.Find("[data-pt=cook-pick-cancel]").HasAttribute("data-reveal-last"), Is.True, "保证取消行在可视区");
        cut.Find("[data-pt=cook-pick-cancel]").Click();
        Assert.That(Reveals(), Is.EqualTo(1), "收起不滚");
        cut.Find(".fm-slot.pot [data-pt=cook-one-btn]").Click();
        Assert.That(Reveals(), Is.EqualTo(2), "再开再滚");
    }

    /// <summary>试玩修复 3：热源行末尾的「燃料不足」单独加粗（.heat-note），全文不变。</summary>
    [Test]
    public void PlayFix_HeatNote_Bold()
    {
        RootInSlot();
        Fire(20);
        var cut = Menu();
        var line = cut.Find(".fm-slot.food [data-pt=heat-src]");
        Assert.That(line.TextContent, Is.EqualTo("热源：火堆 · 还需受热30分钟 · 当前热源约可维持20分钟 · 燃料不足"));
        Assert.That(line.QuerySelector(".heat-note")?.TextContent, Is.EqualTo("燃料不足"));
    }

    /// <summary>S11 D7「开始前右栏只预估所选实际目标」：单项预演不写“全部完成才结束”“预计全部完成”，只列这一项；配对：设施级预演照原写。</summary>
    [Test]
    public void Preview_Single_OnlySelectedTarget_PairFull()
    {
        var pot = PotOnFire("clean_water", 10);
        RootsInPot(pot, 1);
        var roast = RootInSlot();
        Fire(180);
        G.OpenFireMenu();
        var pid = E.ProcessOf(S, roast)!.ProcessId;
        var one = Ctx.RenderComponent<PreviewView>(p => p.Add(x => x.Request, ActionRequest.WaitCookOne(null, pid)));
        var plan = one.Find("[data-pt=cook-plan]");
        Assert.That(plan.TextContent, Does.Not.Contain("全部完成"));
        Assert.That(plan.QuerySelectorAll("[data-pt=cook-target]").Select(r => r.TextContent), Is.EqualTo(new[] { "生块根 · 烤制约30分钟" }), "目标行只有这一项");
        Assert.That(plan.TextContent, Does.Not.Contain("水煮"), "不列同火源其他内容");

        var all = Ctx.RenderComponent<PreviewView>(p => p.Add(x => x.Request, ActionRequest.WaitCook()));
        Assert.That(all.Find("[data-pt=cook-plan]").TextContent, Does.Contain("本次等待目标 · 全部完成才结束").And.Contain("预计全部完成"));
    }
}
