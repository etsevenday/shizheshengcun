using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B69b 网页壳（S05 §D37／§D38、S04 文首 D38、S14 验收 D37-01／D37-02／D38-01／D38-02、02 Q1082 A／Q1083 A／Q1084 A）：
/// 真实渲染资源卡、右栏预估与卡旁开始浮窗，点真实按钮，断玩家看到的「资源{p}%」「补给恢复{r}%」「本次消耗{d}%」与结算后的选中。
/// 期望数是验收表字面数或 D37 取整规则下的确切值（50%、33.3%、16.6%、8.3%），不从引擎读。
/// </summary>
public class B69bResourcePercentUiTests : WebTestBase
{
    private const string Berries = "berries";          // 树林边缘野果丛：上限 6、日补 3、每次 2
    private const string Orchard = "w11_orchard_a";    // 果园块根地：上限 12、每次 2、合格工具石刀

    private void At(string node)
    {
        E.DebugMapTeleport(S, node);
        if (S.Locations[node].Progress < 100) E.DebugSetProgress(S, node, 100);
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        S.City.OverviewPending = null;
        if (G.Panel != null) G.OpenPanel(null);
        G.Notify();
    }

    private void NoCarriedContainers()
    {
        foreach (var c in S.Items.Where(i => i.IsCarried && E.IsWaterContainer(i)).ToList()) c.Owner = "camp";
    }

    private async Task WaitIdle()
    {
        for (var k = 0; k < 500 && (G.Running || S.Main != null); k++) await Task.Delay(10);
        Assert.That(G.Running, Is.False, "推进已结束");
    }

    // ───────────── D37 卡面 ─────────────

    /// <summary>D37-01：卡面角标「资源50%」、补给行「补给恢复50%」；卡面不写本次消耗（Q1083 A）。</summary>
    [Test]
    public void D37_01_CardFace_StockAndRefill()
    {
        At("woods");
        S.Resources[Berries].Available = 3;
        G.Notify();
        var strip = Ctx.RenderComponent<LocationStrip>();
        Assert.That(strip.Find($"#res-{Berries} .k2-tag").TextContent, Is.EqualTo("资源50%"));
        Assert.That(strip.Find($"#res-{Berries} [data-pt=res-refill]").TextContent, Is.EqualTo("补给恢复50%"));
        Assert.That(strip.Markup, Does.Not.Contain("本次消耗"), "卡面只显示资源与补给恢复");
    }

    /// <summary>D37「满时省去补给增量」：满库存卡面「资源100%」、没有补给行（对照见上条）。</summary>
    [Test]
    public void D37_CardFace_Full_NoRefillLine()
    {
        At("woods");
        S.Resources[Berries].Available = 6;
        G.Notify();
        var strip = Ctx.RenderComponent<LocationStrip>();
        Assert.That(strip.Find($"#res-{Berries} .k2-tag").TextContent, Is.EqualTo("资源100%"));
        Assert.That(strip.FindAll($"#res-{Berries} [data-pt=res-refill]"), Is.Empty);
    }

    // ───────────── D37 右栏预估与开始浮窗（Q1083 A） ─────────────

    /// <summary>D37-01：选中野果丛，右栏预估「本次消耗33.3%」，表头来源行同卡面「资源50%」。</summary>
    [Test]
    public void D37_01_RightRail_Consume()
    {
        At("woods");
        S.Resources[Berries].Available = 3;
        G.Select(new Selection { Kind = SelectionKind.Resource, Id = Berries });
        var cut = Ctx.RenderComponent<SelectionDetail>(p => p.Add(x => x.Sel, G.Selected));
        Assert.That(cut.Find("[data-pt=pv-consume]").TextContent, Is.EqualTo("本次消耗33.3%"));
        Assert.That(cut.Markup, Does.Contain("资源50%"));
    }

    /// <summary>D37-02：无限水源右栏不写本次消耗（未选容器本来也不能开工；对照见上条）。</summary>
    [Test]
    public void D37_02_RightRail_UnlimitedWater_NoConsume()
    {
        At("stream");
        G.Select(new Selection { Kind = SelectionKind.Resource, Id = "water" });
        var cut = Ctx.RenderComponent<SelectionDetail>(p => p.Add(x => x.Sel, G.Selected));
        Assert.That(cut.FindAll("[data-pt=pv-consume]"), Is.Empty);
        Assert.That(cut.Markup, Does.Contain("无限"));
    }

    /// <summary>D37-02：有限水源选容器层按所选空水瓶 500 毫升算——营地外蓄水池上限 6000 毫升（60 份）→「本次消耗8.3%」；无限水源选容器层不写。</summary>
    [Test]
    public void D37_02_DrawPop_FiniteWater_Consume_UnlimitedNone()
    {
        At("w16_service");
        NoCarriedContainers();
        S.Resources["w16_service_cistern"].Available = 60;
        E.CreateItems(S, "water_bottle", 1, ItemInstance.Carried);
        G.Notify();
        Ctx.RenderComponent<LocationStrip>().Find("[data-pt=res-go][data-node=w16_service_cistern]").Click();
        var pops = Ctx.RenderComponent<ActionPops>();
        Assert.That(pops.Find("[data-pt=water-into-line]").TextContent, Is.EqualTo("装入空水瓶：预计500毫升"));
        Assert.That(pops.Find("[data-pt=pop-consume]").TextContent, Is.EqualTo("本次消耗8.3%"));

        G.ClosePop();
        At("stream");
        G.Notify();
        Ctx.RenderComponent<LocationStrip>().Find("[data-pt=res-go][data-node=water]").Click();
        var pops2 = Ctx.RenderComponent<ActionPops>();
        Assert.That(pops2.Find("[data-pt=water-into-line]").TextContent, Is.EqualTo("装入空水瓶：预计500毫升"), "无限水源仍写实际计划可装量");
        Assert.That(pops2.FindAll("[data-pt=pop-consume]"), Is.Empty, "无限水源没有本次消耗");
    }

    /// <summary>D37：拖石刀到果园块根地，卡旁开始浮窗按这把工具的开工计划写「本次消耗16.6%」（上限 12、每次 2）。</summary>
    [Test]
    public void D37_GatherPop_ToolDrop_Consume()
    {
        At("w11_orchard");
        S.Resources[Orchard].Available = 12;
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        G.ShowAction(ActionRequest.Gather(Orchard, knife.InstanceId), "采集果园块根地");
        var pops = Ctx.RenderComponent<ActionPops>();
        Assert.That(pops.Find("[data-pt=pop-consume]").TextContent, Is.EqualTo("本次消耗16.6%"));
    }

    // ───────────── D38 结算后保留原对象（Q1084 A） ─────────────

    /// <summary>
    /// D38-01：拖工具开始（开工时清掉拖拽预览选中）的采集完成后，重新选中这张资源卡（卡面选中、右栏回它的预估），按钮照常可点、不自动开下一轮，
    /// 结果提示不因重新选中被收起；拖入的工具不跟随（下一次按钮请求不带工具实例）。
    /// </summary>
    [Test]
    public async Task D38_01_ToolDropGather_Completes_ReselectsCard()
    {
        At("w11_orchard");
        S.Resources[Orchard].Available = 12;
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        G.ShowAction(ActionRequest.Gather(Orchard, knife.InstanceId), "采集果园块根地");
        var pops = Ctx.RenderComponent<ActionPops>();
        await pops.Find("[data-pt=gather-pop-go]").ClickAsync(new MouseEventArgs());
        await WaitIdle();
        Assert.That(S.Resources[Orchard].Available, Is.EqualTo(10), "起点：已采完一次");
        Assert.That((G.Selected.Kind, G.Selected.Id), Is.EqualTo((SelectionKind.Resource, Orchard)), "重新选中原资源卡");
        Assert.That(S.Main, Is.Null, "不自动开下一轮");
        Assert.That(G.Toast, Is.Not.Null, "结果提示保留");
        var strip = Ctx.RenderComponent<LocationStrip>();
        Assert.That(strip.Find($"#res-{Orchard}").ClassList, Does.Contain("selected"));
        var go = strip.Find($"[data-pt=res-go][data-node={Orchard}]");
        Assert.That(go.HasAttribute("disabled"), Is.False, "按钮照常可点");
        Assert.That(strip.Find($"#res-{Orchard} .k2-tag").TextContent, Is.EqualTo("资源83.3%"), "按新库存 10/12");
    }

    /// <summary>D38-02 目标耗尽：同样拖工具采走最后一批后不选中这张卡（对照见上条）。</summary>
    [Test]
    public async Task D38_02_ToolDropGather_Exhausted_NotSelected()
    {
        At("w11_orchard");
        S.Resources[Orchard].Available = 2;
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        G.ShowAction(ActionRequest.Gather(Orchard, knife.InstanceId), "采集果园块根地");
        var pops = Ctx.RenderComponent<ActionPops>();
        await pops.Find("[data-pt=gather-pop-go]").ClickAsync(new MouseEventArgs());
        await WaitIdle();
        Assert.That(S.Resources[Orchard].Available, Is.EqualTo(0), "起点：已采空");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None));
    }

    /// <summary>起点：拖工具起手时指针悬停在这把工具上（B42 悬停覆盖），再把它拖到果园块根地、点浮窗「开始」等完成。返回工具的悬停键。</summary>
    private async Task<string> HoverToolThenDropGather(int stock)
    {
        At("w11_orchard");
        S.Resources[Orchard].Available = stock;
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        G.Notify();
        var key = Peek.Sel(SelectionKind.Tool, knife.ItemId, knife.Owner, knife.InstanceId);
        G.PeekEnter(key);
        Assert.That(G.PeekKeyNow, Is.EqualTo(key), "起点：右栏是这把工具的悬停覆盖");
        G.ShowAction(ActionRequest.Gather(Orchard, knife.InstanceId), "采集果园块根地");
        var pops = Ctx.RenderComponent<ActionPops>();
        await pops.Find("[data-pt=gather-pop-go]").ClickAsync(new MouseEventArgs());
        await WaitIdle();
        return key;
    }

    /// <summary>
    /// B69b 试玩修复 1（Q1084 A「重新选中后右栏回这张资源卡」）：开工前留着工具的悬停覆盖，结算保留时覆盖结束，
    /// 右栏是这张资源卡的点选预估（眉标「已选中 · 」、有「本次消耗16.6%」，10/12 再扣 2）。
    /// </summary>
    [Test]
    public async Task PlayFix1_Retain_EndsStaleHover_RailShowsResource()
    {
        await HoverToolThenDropGather(12);
        Assert.That((G.Selected.Kind, G.Selected.Id), Is.EqualTo((SelectionKind.Resource, Orchard)));
        Assert.That(G.PeekKeyNow, Is.Null, "旧悬停覆盖已结束");
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(rail.Find("[data-pt=pv-consume]").TextContent, Is.EqualTo("本次消耗16.6%"));
        Assert.That(rail.Markup, Does.Contain("已选中 · "));
    }

    /// <summary>B69b 试玩修复 1 对照（D38-02）：采空不保留时不动悬停覆盖（仍是那把工具）、不选中，右栏没有资源预估。</summary>
    [Test]
    public async Task PlayFix1_NotRetained_KeepsHover()
    {
        var key = await HoverToolThenDropGather(2);
        Assert.That(S.Resources[Orchard].Available, Is.EqualTo(0), "起点：已采空");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None));
        Assert.That(G.PeekKeyNow, Is.EqualTo(key), "不保留时悬停覆盖照旧");
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(rail.FindAll("[data-pt=pv-consume]"), Is.Empty);
    }

    /// <summary>
    /// D38-02「上次水瓶已装满」：把空水瓶拖到溪流直接取水，装满 500 毫升后不选中水源卡；
    /// 对照：随身余量只够装 500 毫升的空水壶（没装满）取水后选中原水源卡。
    /// </summary>
    [Test]
    public async Task D38_02_DragBottleToWater_Full_NotSelected_PartialSelected()
    {
        At("stream");
        NoCarriedContainers();
        var bottle = E.CreateItems(S, "water_bottle", 1, ItemInstance.Carried).Single();
        G.Notify();
        var dc = new DragController(G);
        dc.DragDrop($"card:carried|water_bottle|{bottle.InstanceId}", "res:water", 0, false);
        await WaitIdle();
        Assert.That(bottle.LiquidMl, Is.EqualTo(500), "起点：瓶已装满");
        Assert.That(G.OverflowPending, Is.False, "起点：没有超额整理窗（不选中只因瓶满）");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None), "上次水瓶已装满，不选中");

        // 起点：随身其余物品放回营地（随身不超五张卡，不弹超额整理），只留这只瓶、水壶与压重的木材布料
        foreach (var i in S.Items.Where(i => i.IsCarried && i.InstanceId != bottle.InstanceId).ToList()) i.Owner = "camp";
        var jug = await PartialJugDraw(dc);
        Assert.That(G.OverflowPending, Is.False, "起点：没有超额整理窗");
        Assert.That((G.Selected.Kind, G.Selected.Id), Is.EqualTo((SelectionKind.Resource, "water")));
    }

    /// <summary>随身余量压到 500—599 克后，把空水壶拖到溪流取水（只装得下 500 毫升，没装满）。</summary>
    private async Task<ItemInstance> PartialJugDraw(DragController dc)
    {
        var jug = E.CreateItems(S, "ration_canteen", 1, ItemInstance.Carried).Single();
        var left = E.Config.Carry.HardGrams - E.CarriedGrams(S) - 500;
        if (left / 500 > 0) E.CreateItems(S, "wood", left / 500, ItemInstance.Carried);
        if (left % 500 / 100 > 0) E.CreateItems(S, "cloth", left % 500 / 100, ItemInstance.Carried);
        G.Notify();
        dc.DragDrop($"card:carried|ration_canteen|{jug.InstanceId}", "res:water", 0, false);
        await WaitIdle();
        Assert.That(jug.LiquidMl, Is.EqualTo(500), "起点：水壶没装满");
        return jug;
    }

    /// <summary>
    /// Q1084 A「更高输入层」：结算后随身超过五张卡、弹出超额整理窗时，不选中原水源卡（对照：上条同样没装满、没有整理窗时选中）。
    /// </summary>
    [Test]
    public async Task D38_02_OverflowLayer_NotSelected()
    {
        At("stream");
        NoCarriedContainers();
        // 起点：开局随身物品留着，再加一只空水瓶、水壶与压重的木材（每堆 20），随身超过五张卡
        E.CreateItems(S, "water_bottle", 1, ItemInstance.Carried);
        await PartialJugDraw(new DragController(G));
        Assert.That(G.OverflowPending, Is.True, "起点：超额整理窗在上层");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.None));
    }

    /// <summary>S04 D38：点「清理」完成后保留这块地的「清理」选中，按钮按剩余次数照常可点。</summary>
    [Test]
    public async Task D38_01_Clear_KeepsClearSelection()
    {
        At("woods");
        var strip = Ctx.RenderComponent<LocationStrip>();
        Assert.That(E.ClearChargesAt(S, "woods").charges, Is.GreaterThanOrEqualTo(2), "起点：至少 2 次清理");
        await strip.Find("[data-pt=here-clear]").ClickAsync(new MouseEventArgs());
        await WaitIdle();
        Assert.That((G.Selected.Kind, G.Selected.Id), Is.EqualTo((SelectionKind.Clear, "woods")));
        Assert.That(S.Main, Is.Null, "不自动开下一轮");
        strip.Render();
        Assert.That(strip.Find("[data-pt=here-clear]").HasAttribute("disabled"), Is.False, "按剩余次数照常可点");
    }
}
