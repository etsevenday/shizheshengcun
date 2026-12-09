using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B65b 对象检查层导航（网页壳）：S10「2026-11-19 D15、D16」、S14 D15-01／D15-02／D16-02／D16-03、R06「2026-11-20 D44」与 S14 D44-01；
/// 02 Q1073 A、Q1074 A、Q1075 A、Q1119 A、Q1120 A。真实渲染中央加工菜单（FireMenu）、卡下操作窗（CardActions）与右栏物品详情（ItemDetail），点真实按钮。
/// 期望文字：路径「火堆 › 金属锅 › 生肉」（S10 D15 例句）；「上一件」「下一件」（S10 D16）；「可用工具」「预计产物」「处理尸体」（R06 D44、S14 D39–D45 节）；
/// 狼尸体产物生肉 3、兽皮 1（R06 §2 主表）；水壶水量「{水名} {毫升}/{容量}毫升」为 S10 X4 原水况写法（分量水壶容量 2000 毫升）。
/// </summary>
public class B65bInspectNavUiTests : WebTestBase
{
    private const string Carried = ItemInstance.Carried;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private void Clean()
    {
        S.Items.RemoveAll(i => i.ItemId is "pot" or "ration_canteen" or "water_bottle" or "stone_knife" or "kitchen_knife" or "hatchet" or "raw_meat" or "hide"
            || i.ItemId.StartsWith("carcass_", StringComparison.Ordinal));
        S.Layout.Clear();
        G.Notify();
    }

    private (ItemInstance pot, ItemInstance meat) PotWithMeat()
    {
        var pot = E.CreateItems(S, "pot", 1, S.Ground).Single();
        Ok(E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId)));
        var raw = E.CreateItems(S, "raw_meat", 1, S.Ground).Single();
        Ok(E.DoInstant(S, InstantRequest.PutFoodInPot(raw.InstanceId, pot.InstanceId, 1)));
        G.Notify();
        return (pot, S.Items.Single(i => i.ItemId == "raw_meat" && i.Owner == ItemInstance.ContainerOwner(pot.InstanceId)));
    }

    private ItemInstance Canteen(string owner, string? water, int ml)
    {
        var c = E.CreateItems(S, "ration_canteen", 1, owner).Single();
        c.LiquidId = water;
        c.LiquidMl = ml;
        G.Notify();
        return c;
    }

    private static string[] PathTexts(IRenderedComponent<FireMenu> cut) =>
        cut.FindAll("[data-pt=inspect-path] button, [data-pt=inspect-path] b").Select(x => x.TextContent.Trim()).ToArray();

    /// <summary>打开火堆加工菜单，点放着锅的加工位进入锅页。</summary>
    private IRenderedComponent<FireMenu> PotPage(ItemInstance pot)
    {
        G.OpenFireMenu();
        var cut = Ctx.RenderComponent<FireMenu>();
        var k = E.FireSlots(S, S.Ground).FindIndex(x => x != null && x.InstanceId == pot.InstanceId);
        cut.Find($"#{GameSession.FireMenuSlotId(k)}").Click();
        Assert.That(G.FireMenuLevel, Is.EqualTo(2), "起点：已进入锅页");
        return cut;
    }

    // ───────────── D15 ─────────────

    /// <summary>
    /// S14 D15-01／D15-02、Q1073 A：火堆主层没有路径行（Q587 不重复标题）；锅页「火堆 › 金属锅」，点锅里的生肉后「火堆 › 金属锅 › 生肉」，最后一段是当前对象（不可点），
    /// 全程没有「加工位」段。点「金属锅」回这口锅的锅页（关生肉层），点「火堆」回火堆本层（关锅页）、右栏同步到火堆。查看前后存档不变。
    /// </summary>
    [Test]
    public void D15_01_PathUpOpensThatLayer_ClosesLower()
    {
        Clean();
        var (pot, meat) = PotWithMeat();
        G.OpenFireMenu();
        var cut = Ctx.RenderComponent<FireMenu>();
        Assert.That(cut.FindAll("[data-pt=inspect-path]"), Is.Empty, "火堆本层没有路径行");
        // 打开菜单本身沿原引导（GuideSeen）记一笔，不属本批；从这里起只看路径导航
        var before = SaveSerializer.Serialize(S);

        var k0 = E.FireSlots(S, S.Ground).FindIndex(x => x != null && x.InstanceId == pot.InstanceId);
        cut.Find($"#{GameSession.FireMenuSlotId(k0)}").Click();
        Assert.That(PathTexts(cut), Is.EqualTo(new[] { "火堆", "金属锅" }));
        Assert.That(cut.Find("[data-pt=inspect-path-cur]").TextContent, Is.EqualTo("金属锅"), "最后一段为当前对象");

        cut.Find($".fm-obj [data-pt=pot-food-card][data-inst=\"{meat.InstanceId}\"]").Click();
        Assert.That(G.FireMenuLevel, Is.EqualTo(3), "进入锅里生肉的检查层");
        Assert.That(PathTexts(cut), Is.EqualTo(new[] { "火堆", "金属锅", "生肉" }));
        Assert.That(PathTexts(cut), Has.None.StartsWith("加工位"));

        cut.FindAll("[data-pt=inspect-path-up]").Single(b => b.TextContent.Trim() == "金属锅").Click();
        Assert.That((G.FireMenuLevel, G.FireMenu!.Inner), Is.EqualTo((2, (Selection?)null)), "回到这口锅，生肉层关闭");
        Assert.That(G.Selected.InstanceId, Is.EqualTo(pot.InstanceId), "右栏同步这口锅");

        cut.FindAll("[data-pt=inspect-path-up]").Single(b => b.TextContent.Trim() == "火堆").Click();
        Assert.That(G.FireMenuLevel, Is.EqualTo(0), "回到火堆本层，锅页关闭");
        Assert.That(G.FireMenu!.Slot, Is.Null);
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.Facility));
        Assert.That(cut.FindAll("[data-pt=inspect-path]"), Is.Empty);
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "查看与路径导航不改存档");
    }

    /// <summary>
    /// S14 D15-01「同名邻锅不被选中，父链变化后安全回退」：停在锅里生肉层时记下当时的锅段；这口锅被取下、同一加工位换上另一口同名金属锅后再点旧锅段——
    /// 不进入新锅，回最近仍合法的父层（火堆本层），没有任何移动。配对：锅没换时点锅段回锅页（上一条）。
    /// </summary>
    [Test]
    public void D15_01_StaleParent_FallsBackToFire()
    {
        Clean();
        var (pot, meat) = PotWithMeat();
        var cut = PotPage(pot);
        cut.Find($".fm-obj [data-pt=pot-food-card][data-inst=\"{meat.InstanceId}\"]").Click();
        var stale = G.FireMenuPath()!.Single(c => c.Kind == "pot");
        Assert.That(stale.InstanceId, Is.EqualTo(pot.InstanceId));

        var k = E.FireSlots(S, S.Ground).FindIndex(x => x != null && x.InstanceId == pot.InstanceId);
        Ok(E.DoInstant(S, InstantRequest.TakeOut(pot.InstanceId, S.Ground)));
        var other = E.CreateItems(S, "pot", 1, S.Ground).Single();
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(other.InstanceId, k)));
        G.Notify();
        var save = SaveSerializer.Serialize(S);

        G.FireMenuCrumb(stale);
        Assert.That(G.FireMenuLevel, Is.EqualTo(0), "旧锅段失效：回火堆本层");
        Assert.That(G.FireMenu!.Inner, Is.Null);
        Assert.That(G.Selected.InstanceId, Is.Not.EqualTo(other.InstanceId), "不选中同名的新锅");
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(save), "导航不移动任何东西");
    }

    // ───────────── D16 ─────────────

    /// <summary>
    /// S14 D16-03（Q1119 A）：当前地面两只分量水壶，打开第一只——卡下操作窗标题区有「上一件」（禁用，首件）与「下一件」；点「下一件」看到第二只的实际水量
    /// （脏水 1200/2000毫升），再点「上一件」回第一只（净水 500/2000毫升）。收叠牌组里的第二只切到时展开该组。两只壶的水量、位置与时钟不变。
    /// </summary>
    [Test]
    public void D16_03_GroundCanteens_NextShowsSecondWater()
    {
        Clean();
        var c1 = Canteen(S.Ground, "clean_water", 500);
        var c2 = Canteen(S.Ground, "dirty_water", 1200);
        var minute = S.GameMinute;
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "ration_canteen", Owner = S.Ground, InstanceId = c1.InstanceId });
        var cut = Ctx.RenderComponent<CardActions>();
        Assert.That(cut.Find("[data-pt=peer-prev]").TextContent, Is.EqualTo("上一件"));
        Assert.That(cut.Find("[data-pt=peer-next]").TextContent, Is.EqualTo("下一件"));
        Assert.That(cut.Find("[data-pt=peer-prev]").HasAttribute("disabled"), Is.True, "首件禁用上一件");
        Assert.That(cut.Find("[data-pt=peer-next]").HasAttribute("disabled"), Is.False);
        Assert.That(cut.Find("[data-canteen]").TextContent, Does.StartWith("净水 500/2000毫升"));

        cut.Find("[data-pt=peer-next]").Click();
        Assert.That(G.Selected.InstanceId, Is.EqualTo(c2.InstanceId));
        cut.Render();
        Assert.That(cut.Find("[data-canteen]").TextContent, Does.StartWith("脏水 1200/2000毫升"), "看到第二只的实际水量");
        Assert.That(cut.Find("[data-pt=peer-next]").HasAttribute("disabled"), Is.True, "末件禁用下一件（不循环）");
        Assert.That(cut.Find("[data-pt=peer-prev]").HasAttribute("disabled"), Is.False);
        var deck = E.GroundDecks(S, S.Ground).Single(d => d.ItemId == "ration_canteen");
        Assert.That(G.DeckOpen(deck.DeckKey), Is.True, "第二只收在牌组里：展开让它可见");

        cut.Find("[data-pt=peer-prev]").Click();
        cut.Render();
        Assert.That(G.Selected.InstanceId, Is.EqualTo(c1.InstanceId));
        Assert.That(cut.Find("[data-canteen]").TextContent, Does.StartWith("净水 500/2000毫升"));
        Assert.That((c1.LiquidMl, c2.LiquidMl, c1.Owner, c2.Owner, S.GameMinute), Is.EqualTo((500, 1200, S.Ground, S.Ground, minute)), "内容与时钟不变");
    }

    /// <summary>
    /// S14 D16-03：随身的分量水壶和地面的水瓶不混入——随身唯一一只水壶没有切换（仅有一件省略按钮），地面只有一只水壶加一只水瓶时也没有（不同定义）。
    /// Q1120 A：地面两口金属锅沿原卡片操作，不给切换。配对：地面两只水壶时有（上一条）。
    /// </summary>
    [Test]
    public void D16_03_NoMixAcrossParentsOrDefs_PotsNone()
    {
        Clean();
        var g = Canteen(S.Ground, "clean_water", 500);
        var mine = Canteen(Carried, null, 0);
        E.CreateItems(S, "water_bottle", 1, S.Ground);
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "ration_canteen", Owner = Carried, InstanceId = mine.InstanceId });
        Assert.That(Ctx.RenderComponent<CardActions>().FindAll("[data-pt=peer-nav]"), Is.Empty, "随身只有一只");
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "ration_canteen", Owner = S.Ground, InstanceId = g.InstanceId });
        Assert.That(Ctx.RenderComponent<CardActions>().FindAll("[data-pt=peer-nav]"), Is.Empty, "地面另一件是水瓶（不同定义）");

        var p1 = E.CreateItems(S, "pot", 1, S.Ground).Single();
        E.CreateItems(S, "pot", 1, S.Ground);
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "pot", Owner = S.Ground, InstanceId = p1.InstanceId });
        Assert.That(Ctx.RenderComponent<CardActions>().FindAll("[data-pt=peer-nav]"), Is.Empty, "地面的锅不给切换");
    }

    /// <summary>
    /// S14 D16-02「上件未提交的数量选择不带到下件」：第一只水壶打开饮水窗、数量改成 3，点「下一件」后第二只的饮水窗收起（再开数量回 1），没有喝水。
    /// 配对：不切换时重绘，第一只的饮水窗仍开着、数量仍是 3。
    /// </summary>
    [Test]
    public void D16_02_DraftNotCarriedToNext()
    {
        Clean();
        var c1 = Canteen(S.Ground, "clean_water", 500);
        Canteen(S.Ground, "clean_water", 800);
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "ration_canteen", Owner = S.Ground, InstanceId = c1.InstanceId });
        var cut = Ctx.RenderComponent<CardActions>();
        cut.Find("[data-drink-entry]").Click();
        cut.Find("[data-drink] input").Input("3");
        cut.Render();
        Assert.That(cut.Find("[data-drink] input").GetAttribute("value"), Is.EqualTo("3"), "配对：不切换时草稿还在");

        cut.Find("[data-pt=peer-next]").Click();
        cut.Render();
        Assert.That(cut.FindAll("[data-drink]"), Is.Empty, "下件的饮水窗收起");
        cut.Find("[data-drink-entry]").Click();
        Assert.That(cut.Find("[data-drink] input").GetAttribute("value"), Is.EqualTo("1"), "下件数量回默认 1");
        Assert.That(c1.LiquidMl, Is.EqualTo(500), "没有喝水");
    }

    /// <summary>
    /// S14 D16-02「切换前若目标离开原父层，仍在有效的当前详情，并刷新候选」：按钮显示后第二只被拿到随身，再点「下一件」——不切换，仍在第一只；
    /// 重绘后候选刷新为只有一件，切换按钮不再显示。
    /// </summary>
    [Test]
    public void D16_02_TargetLeftParent_StayAndRefresh()
    {
        Clean();
        var c1 = Canteen(S.Ground, "clean_water", 500);
        var c2 = Canteen(S.Ground, "dirty_water", 1200);
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "ration_canteen", Owner = S.Ground, InstanceId = c1.InstanceId });
        var cut = Ctx.RenderComponent<CardActions>();
        Assert.That(cut.FindAll("[data-pt=peer-next]").Count, Is.EqualTo(1), "起点：有下一件");

        Ok(E.DoInstant(S, InstantRequest.Pickup(c2.InstanceId, 1)));
        Assert.That(c2.Owner, Is.EqualTo(Carried), "起点：第二只已离开地面");
        Assert.That(G.SwitchPeer(c1.InstanceId, c2.InstanceId), Is.False);
        Assert.That(G.Selected.InstanceId, Is.EqualTo(c1.InstanceId), "仍在第一只");
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=peer-nav]"), Is.Empty, "候选刷新：只剩一件");
    }

    /// <summary>
    /// B65b 试玩修复 1、2（开发记录 B65b.3 假设 3「让被选中的卡在行里可见、卡下操作窗锚到它」）：整屏里点「下一件」后，渲染完调一次 survivalPop.peerReveal——
    /// 先把锚点 #card-sel 滚进可见区，焦点依次试同方向按钮、另一方向按钮、卡下操作窗本身（到末件「下一件」禁用时落到「上一件」，不掉到页面上）；
    /// 点「上一件」则顺序反过来。待办读一次即清。选择器在真实整屏里都找得到（不是空选择器）。配对：切换被拒（目标已离开地面）不发这次调用。
    /// </summary>
    [Test]
    public void PlayFix_PeerSwitch_RevealsCardAndKeepsFocusInPop()
    {
        Clean();
        var c1 = Canteen(S.Ground, "clean_water", 500);
        var c2 = Canteen(S.Ground, "dirty_water", 1200);
        var screen = Ctx.RenderComponent<GameScreen>();
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = "ration_canteen", Owner = S.Ground, InstanceId = c1.InstanceId });
        screen.Render();
        List<object?[]> Calls() => Ctx.JSInterop.Invocations.Where(i => i.Identifier == "survivalPop.peerReveal").Select(i => i.Arguments.ToArray()).ToList();
        Assert.That(Calls(), Is.Empty, "起点：只选中，不发");

        screen.Find(GameSession.PeerFocusNext).Click();
        Assert.That(G.Selected.InstanceId, Is.EqualTo(c2.InstanceId));
        var next = Calls();
        Assert.That(next, Has.Count.EqualTo(1));
        Assert.That(next[0][0], Is.EqualTo("#card-sel"), "滚动的是选中卡（卡下操作窗的锚点）");
        Assert.That(next[0][1], Is.EqualTo(new[] { GameSession.PeerFocusNext, GameSession.PeerFocusPrev, GameSession.PeerFocusPop }), "同方向优先，末件禁用时落另一方向，再落卡下操作窗");
        Assert.That(G.PeerRevealPending, Is.Null, "读一次即清");
        Assert.That(screen.FindAll("#card-sel"), Has.Count.EqualTo(1), "锚点在整屏里");
        Assert.That(screen.FindAll(GameSession.PeerFocusPrev), Has.Count.EqualTo(1));
        Assert.That(screen.FindAll(GameSession.PeerFocusPop), Has.Count.EqualTo(1));

        screen.Find(GameSession.PeerFocusPrev).Click();
        Assert.That(G.Selected.InstanceId, Is.EqualTo(c1.InstanceId));
        var prev = Calls();
        Assert.That(prev, Has.Count.EqualTo(2));
        Assert.That(prev[1][1], Is.EqualTo(new[] { GameSession.PeerFocusPrev, GameSession.PeerFocusNext, GameSession.PeerFocusPop }), "「上一件」方向反过来");

        Ok(E.DoInstant(S, InstantRequest.Pickup(c2.InstanceId, 1)));
        Assert.That(G.SwitchPeer(c1.InstanceId, c2.InstanceId), Is.False);
        screen.Render();
        Assert.That(Calls(), Has.Count.EqualTo(2), "配对：没切换就不滚、不挪焦点");
    }

    /// <summary>
    /// S14 D16-03「同一火堆只有一口可查看的锅时不显示切换」：火堆锅页没有「上一件」「下一件」。
    /// 配对（组件本身）：给两件同定义候选时按钮出现（同一个 PeerNav）。
    /// </summary>
    [Test]
    public void D16_03_FirePotPage_NoSwitch()
    {
        Clean();
        var (pot, _) = PotWithMeat();
        var cut = PotPage(pot);
        Assert.That(cut.FindAll("[data-pt=peer-nav]"), Is.Empty);

        var a = Canteen(S.Ground, null, 0);
        var b = Canteen(S.Ground, null, 0);
        var nav = Ctx.RenderComponent<PeerNav>(p => p.Add(x => x.Peers, new List<ItemInstance> { a, b }).Add(x => x.CurrentId, a.InstanceId));
        Assert.That(nav.FindAll("[data-pt=peer-prev], [data-pt=peer-next]").Count, Is.EqualTo(2));
    }

    // ───────────── D44 ─────────────

    private ItemInstance Wolf() => E.CreateItems(S, "carcass_wolf", 1, S.Ground).Single();

    private void SelectOne(ItemInstance it) =>
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = it.ItemId, Owner = it.Owner, InstanceId = it.InstanceId });

    /// <summary>
    /// S14 D44-01、Q1075 A：点地面狼尸体，右栏详情依次是本件状态（新鲜度、重量）、「可用工具」（只这次会用的石刀及其耐久）、「预计产物」（生肉×3、兽皮×1）和「处理尸体·30分钟」。
    /// 查看不改存档；点按钮按原事务整件处理一次：尸体消失、地面得生肉 3、兽皮 1。
    /// </summary>
    [Test]
    public async Task D44_01_CarcassDetail_ThreeSections_ThenButcherOnce()
    {
        Clean();
        var knife = E.CreateItems(S, "stone_knife", 1, Carried).Single();
        knife.MaxDurability = 20;
        knife.Durability = 12;
        var wolf = Wolf();
        SelectOne(wolf);
        var before = SaveSerializer.Serialize(S);
        var cut = Ctx.RenderComponent<ItemDetail>();
        var html = cut.Markup;
        Assert.That(cut.Find(".rail-main").TextContent, Does.Contain("新鲜度"), "本件状态：新鲜度");
        Assert.That(cut.Find(".rail-main").TextContent, Does.Contain("公斤"), "本件状态：重量");
        Assert.That(html.IndexOf("rail-main", StringComparison.Ordinal), Is.LessThan(html.IndexOf("carcass-inspect", StringComparison.Ordinal)), "本件状态在前");
        var heads = cut.FindAll("[data-pt=carcass-inspect] h4").Select(h => h.TextContent).ToArray();
        Assert.That(heads, Is.EqualTo(new[] { "可用工具", "预计产物" }));
        var tool = cut.FindAll("[data-pt=carcass-tool]");
        Assert.That(tool.Count, Is.EqualTo(1), "只列这次会用的那把");
        Assert.That(tool[0].QuerySelector(".ir-name")!.TextContent.Trim(), Is.EqualTo("石刀"));
        Assert.That(tool[0].QuerySelector(".ir-status")!.TextContent.Trim(), Is.EqualTo("耐久12.00/20.00"));
        var outs = cut.FindAll("[data-pt=carcass-out] .ir-name").Select(x => x.TextContent.Trim()).ToArray();
        Assert.That(outs, Is.EqualTo(new[] { "生肉×3", "兽皮×1" }));
        var btn = cut.Find("[data-pt=carcass-butcher]");
        Assert.That(btn.TextContent, Is.EqualTo("处理尸体·30分钟"));
        Assert.That(btn.HasAttribute("disabled"), Is.False);
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "查看只读");

        await btn.ClickAsync(new MouseEventArgs());
        Assert.That(S.Main, Is.Null, "行动已结束");
        Assert.That(S.Items.Any(i => i.InstanceId == wolf.InstanceId), Is.False, "整件处理一次");
        Assert.That(S.Items.Where(i => i.ItemId == "raw_meat" && i.Owner == S.Ground).Sum(i => i.Count), Is.EqualTo(3));
        Assert.That(S.Items.Where(i => i.ItemId == "hide" && i.Owner == S.Ground).Sum(i => i.Count), Is.EqualTo(1));
    }

    /// <summary>
    /// S14 D44-01「缺工具时不能开始」、Q1075 A「没有时写原缺工具原因」：随身没有刀斧——「可用工具」下写「需要随身有效的石刀/厨房刀/简易斧」，没有工具行，
    /// 「处理尸体」禁用且不重复写同一句；点了也不开工。配对：上一条有石刀时可用。卡下操作窗原「处理尸体」按钮保留。
    /// </summary>
    [Test]
    public void D44_NoTool_ReasonAndDisabled_CardButtonKept()
    {
        Clean();
        var wolf = Wolf();
        SelectOne(wolf);
        var cut = Ctx.RenderComponent<ItemDetail>();
        Assert.That(cut.FindAll("[data-pt=carcass-tool]"), Is.Empty);
        Assert.That(cut.Find("[data-pt=carcass-tool-why]").TextContent, Is.EqualTo("需要随身有效的石刀/厨房刀/简易斧"));
        Assert.That(cut.Find("[data-pt=carcass-butcher]").HasAttribute("disabled"), Is.True);
        Assert.That(cut.FindAll("[data-pt=carcass-butcher-why]"), Is.Empty, "同一原因不写两遍");
        Assert.That(S.Main, Is.Null);
        var card = Ctx.RenderComponent<CardActions>();
        Assert.That(card.FindAll("button").Any(b => b.TextContent == "处理尸体·30分钟"), Is.True, "卡下操作窗按钮保留");
    }

    /// <summary>悬停只读查看（ReadOnly）：同样显示「可用工具」「预计产物」，但不放「处理尸体」按钮。配对：正式点选有按钮（上两条）。</summary>
    [Test]
    public void D44_HoverReadOnly_NoButton()
    {
        Clean();
        E.CreateItems(S, "stone_knife", 1, Carried);
        var wolf = Wolf();
        G.Notify();
        var sel = new Selection { Kind = SelectionKind.Tool, Id = wolf.ItemId, Owner = wolf.Owner, InstanceId = wolf.InstanceId };
        var cut = Ctx.RenderComponent<ItemDetail>(p => p.Add(x => x.Sel, sel).Add(x => x.ReadOnly, true));
        Assert.That(cut.FindAll("[data-pt=carcass-inspect] h4").Count, Is.EqualTo(2));
        Assert.That(cut.FindAll("[data-pt=carcass-butcher]"), Is.Empty);
    }
}
