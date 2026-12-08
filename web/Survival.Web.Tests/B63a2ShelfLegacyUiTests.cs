using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B63a2 改 ItemShelf 时按测试规则第 8 条把 Survival.Core.Tests 里读 ItemShelf.razor 源码的旧断言换成渲染断言（原测试与条目见各条注释）：
/// B32aCardTests.Q345_Wiring／Q340_Subtitles／PlaytestFix_SingleItemCardSpoiled／Q361_A01_ReservedQtySub（S14 B32a 逐字稿 §1.2—§1.4 Q345、Q340、Q356、Q361），
/// B42HoverPeekTests.DeskHotZones（HOVER-A01、A06），BM5b2Tests.Q606_Q642_Ui_ReadOnlyBatches_GroupSourceKey（S06 Q606）。
/// 起点用 CreateItems／SplitOff 造（到期、预留、耐久直接设上），断真正渲染出的类名、文字与属性。
/// </summary>
public class B63a2ShelfLegacyUiTests : WebTestBase
{
    private void Clean()
    {
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        S.Layout.Clear();
        G.Notify();
    }

    private IRenderedComponent<ItemShelf> Shelf(string owner) => Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, owner));

    /// <summary>
    /// 原 B32a Q345_Wiring（Q345：腐败与耐久 0 为危险）：已过期未转换的野果整卡挂「st-danger」与「spoiled」，耐久 0 的石刀挂「broken st-danger」；
    /// 配对：新鲜野果、完好石刀都不挂。
    /// </summary>
    [Test]
    public void Q345_SpoiledStack_BrokenTool_DangerClass()
    {
        Clean();
        var berry = E.CreateItems(S, "berry", 3, ItemInstance.Carried).Single();
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        Assert.That(cut.Find("[data-pt=card-berry]").ClassList.Contains("st-danger"), Is.False);
        Assert.That(cut.Find("[data-pt=card-stone_knife]").ClassList.Contains("st-danger"), Is.False);
        berry.ExpiresAt = S.GameMinute - 1;   // 起点：过期（世界结算前仍是原物）
        knife.Durability = 0;
        cut.Render();
        var b = cut.Find("[data-pt=card-berry]").ClassList;
        Assert.That((b.Contains("st-danger"), b.Contains("spoiled")), Is.EqualTo((true, true)));
        var k = cut.Find("[data-pt=card-stone_knife]").ClassList;
        Assert.That((k.Contains("broken"), k.Contains("st-danger")), Is.EqualTo((true, true)));
    }

    /// <summary>原 B32a PlaytestFix_SingleItemCardSpoiled（试玩 1：不可堆叠的尸体走单件卡，腐败挂危险叠层与腐败样式）。配对：未腐败不挂。</summary>
    [Test]
    public void PlaytestFix_SpoiledCarcass_SingleCardClass()
    {
        Clean();
        var wolf = E.CreateItems(S, "carcass_wolf", 1, S.Ground).Single();
        G.Notify();
        var cut = Shelf(S.Ground);
        Assert.That(cut.Find("[data-pt=card-carcass_wolf]").ClassList.Contains("spoiled"), Is.False);
        wolf.ExpiresAt = S.GameMinute - 1;
        cut.Render();
        var c = cut.Find("[data-pt=card-carcass_wolf]").ClassList;
        Assert.That((c.Contains("spoiled"), c.Contains("st-danger")), Is.EqualTo((true, true)));
    }

    /// <summary>
    /// 原 B32a Q340_Subtitles（Q356 取代：副标固定写本卡数量；物品卡不显示内部编号）、Q361_A01（预留数按本卡实际预留份数现算）：
    /// 随身野果 8 份「×8」；其中 2 份被预留后「×8（预留2）」；卡上没有「#」。
    /// </summary>
    [Test]
    public void Q340_Q361_QtySub_Reserved_NoInternalId()
    {
        Clean();
        var berry = E.CreateItems(S, "berry", 8, ItemInstance.Carried).Single();
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        Assert.That(cut.Find("[data-pt=card-berry] .k2-sub.is-qty").TextContent.Trim(), Is.EqualTo("×8"));
        E.SplitOff(S, berry, 2).ReservedBy = 999;   // 起点：2 份被预留
        cut.Render();
        Assert.That(cut.Find("[data-pt=card-berry] .k2-sub.is-qty").TextContent.Trim(), Is.EqualTo("×8（预留2）"));
        Assert.That(cut.Find("[data-pt=card-berry]").TextContent, Does.Not.Contain("#"));
        Assert.That(cut.FindAll(".k2-tag.qty"), Is.Empty, "Q356：不出主图数量角标");
    }

    /// <summary>
    /// 原 B42 DeskHotZones 的物品卡部分（HOVER-A01、A06：物品卡含叠卡后层都带与点击同一身份的悬停键）：随身野果整卡 data-peek＝物品组键；
    /// 叠卡后层带本批键；石刀带工具实例键。
    /// </summary>
    [Test]
    public void Hover_A01_PeekKeys_StackLayerAndTool()
    {
        Clean();
        var early = E.CreateItems(S, "berry", 20, ItemInstance.Carried).Single();
        early.ExpiresAt = S.GameMinute + 120;
        var late = E.CreateItems(S, "berry", 5, ItemInstance.Carried).Single();
        var knife = E.CreateItems(S, "stone_knife", 1, ItemInstance.Carried).Single();
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        Assert.That(cut.FindAll(".stack-layer"), Has.Count.EqualTo(1), "起点：两批占两格成叠卡");
        Assert.That(cut.Find("[data-pt=card-berry]").GetAttribute("data-peek"), Is.EqualTo(Peek.Sel(SelectionKind.ItemGroup, "berry", ItemInstance.Carried)));
        Assert.That(cut.Find(".stack-layer").GetAttribute("data-peek"), Is.EqualTo(Peek.Sel(SelectionKind.ItemGroup, "berry", ItemInstance.Carried, null, GameEngine.BatchKeyOf(late))));
        Assert.That(cut.Find("[data-pt=card-stone_knife]").GetAttribute("data-peek"), Is.EqualTo(Peek.Sel(SelectionKind.Tool, "stone_knife", ItemInstance.Carried, knife.InstanceId)));
    }

    /// <summary>
    /// 原 BM5b2 Q606_Q642_Ui 的叠卡部分（S06 Q606：点叠卡任一层选同一物品组，不指定该批）：点后层（晚批）选中的是野果物品组、批次是最前合法批（早批），
    /// 卡上没有「（点选这一批）」。配对：点正面选同一物品组的默认批（也是早批）。
    /// </summary>
    [Test]
    public void Q606_StackLayerClick_SelectsGroupFrontBatch()
    {
        Clean();
        var early = E.CreateItems(S, "berry", 20, ItemInstance.Carried).Single();
        early.ExpiresAt = S.GameMinute + 120;
        E.CreateItems(S, "berry", 5, ItemInstance.Carried);
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        Assert.That(cut.Markup, Does.Not.Contain("（点选这一批）"));
        cut.Find(".stack-layer").Click();
        Assert.That((G.Selected.Kind, G.Selected.Id, G.SelectedBatchKey), Is.EqualTo((SelectionKind.ItemGroup, "berry", GameEngine.BatchKeyOf(early))));
        G.ClearSelection();
        cut.Find("[data-pt=card-berry]").Click();
        Assert.That((G.Selected.Kind, G.SelectedBatchKey), Is.EqualTo((SelectionKind.ItemGroup, (string?)null)), "点正面＝默认批（Q24）");
        Assert.That(G.CurrentBatch(ItemInstance.Carried, "berry", E.BatchesOf(S, ItemInstance.Carried, "berry"))?.Key, Is.EqualTo(GameEngine.BatchKeyOf(early)), "默认批就是早批");
    }
}
