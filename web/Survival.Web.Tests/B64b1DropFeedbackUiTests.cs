using AngleSharp.Dom;
using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B64b1 拖放动作反馈（网页壳）：
/// S07 D11（2026-11-24 补充「动作短名只写在拖动中的卡面」）、S14 D11-02／D11-03、02 Q1068 暂用 A 句、Q1069 A（整句移到右栏悬停预估，Shift 句作第二行）；
/// S11 D5 空槽用途短句「拖入可加工物品」「拖入食材」「拖入可晾制物品」、S14 D5-01／D5-02；
/// S07 D17、S14 D17-01／D17-02 普通拖放成功后焦点落在接收卡。
/// 起点用内核 CreateItems／Debug* 造，之后只经拖放控制器（drag.js 调的同一组 JSInvokable）与组件操作；拖影本身是 JS，bUnit 看不到，断控制器给 drag.js 的 act 字段。
/// </summary>
public class B64b1DropFeedbackUiTests : WebTestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private JObject Begin(DragController dc, string src, params string[] targets) => JObject.Parse(dc.DragBegin(src, targets));

    private static string Act(JObject map, string key) => (string)map[key]!["act"]!;

    private void Clean()
    {
        S.Items.RemoveAll(i => i.ItemId is "stone" or "wood" or "raw_meat" or "raw_root" or "berry" or "lighter");
        S.Layout.Clear();
        G.Notify();
    }

    // ───────────── D11 拖动卡面短动作（act） ─────────────

    /// <summary>
    /// S14 D11-02：拖生肉经过火堆合法空加工位——拖动卡面短动作「投入加工」（act），可选数量（qty）；原整句 label 仍在（右栏用，Q1069 A）。
    /// 经过满位（两个加工位都占满）——静默：kind quiet、act 空、不高亮。S14 D11-03：木材拖到火堆卡「添燃料」。
    /// </summary>
    [Test]
    public void D11_02_03_DragBegin_ActOnFireTargets()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "raw_meat", 3, here);
        E.CreateItems(S, "wood", 2, here);
        var dc = new DragController(G);

        var map = Begin(dc, $"card:{here}|raw_meat", $"fslot:0:{here}", $"fire:{here}");
        Assert.That(((bool)map[$"fslot:0:{here}"]!["ok"]!, Act(map, $"fslot:0:{here}")), Is.EqualTo((true, "投入加工")));
        Assert.That(Act(map, $"fire:{here}"), Is.EqualTo("投入加工"));
        Assert.That((string)map[$"fire:{here}"]!["label"]!, Does.StartWith("放1份生肉进火堆加工位直接"), "Q1069 A：原整句保留给右栏");

        map = Begin(dc, $"card:{here}|wood", $"fire:{here}");
        Assert.That(Act(map, $"fire:{here}"), Is.EqualTo("添燃料"), "D11-03");
        Assert.That((string)map[$"fire:{here}"]!["label"]!, Is.EqualTo("投放1木材，燃料+60分钟"), "Q1069 举例的原整句（右栏原样显示）");

        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(S.Items.First(i => i.ItemId == "raw_meat" && i.Owner == here).InstanceId, 0)));
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(S.Items.First(i => i.ItemId == "raw_meat" && i.Owner == here).InstanceId, 1)));
        map = Begin(dc, $"card:{here}|raw_meat", $"fire:{here}");
        Assert.That(((bool)map[$"fire:{here}"]!["ok"]!, (string)map[$"fire:{here}"]!["kind"]!, Act(map, $"fire:{here}")), Is.EqualTo((false, "quiet", "")), "满位两处无新提示");
    }

    /// <summary>
    /// S07 D11「普通移动、整理、合堆分别用「移动」「调整位置」「合堆」」：地面石块→随身区「移动」，→本区插入线「调整位置」，→随身已有的石块卡「合堆」。
    /// </summary>
    [Test]
    public void D11_DragBegin_MoveReorderMerge()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "stone", 3, here);
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        var dc = new DragController(G);
        var map = Begin(dc, $"card:{here}|stone", "zone:carried", $"zone:{here}", "card:carried|stone");
        Assert.That(new[] { Act(map, "zone:carried"), Act(map, $"zone:{here}"), Act(map, "card:carried|stone") }, Is.EqualTo(new[] { "移动", "调整位置", "合堆" }));
    }

    /// <summary>
    /// 02 Q1068 A：装备拖到相容的整备槽拖动卡面「比较装备」；配对：不相容槽仍是原拒绝（kind no、有原因），不写动作字样。
    /// </summary>
    [Test]
    public void Q1068_GearSlot_CompareGear()
    {
        var gear = E.Config.Items.First(i => E.SlotsFor(i.Id).Count > 0);
        var ok = E.SlotsFor(gear.Id)[0];
        var other = E.Config.Items.SelectMany(i => E.SlotsFor(i.Id)).Distinct().First(x => !E.SlotsFor(gear.Id).Contains(x));
        var inst = E.CreateItems(S, gear.Id, 1, ItemInstance.Carried)[0];
        var dc = new DragController(G);
        var map = Begin(dc, $"{DragController.GearSrcKey}{inst.InstanceId}", $"{DragController.GearSlotKey}{ok}", $"{DragController.GearSlotKey}{other}");
        Assert.That(((bool)map[$"gearslot:{ok}"]!["ok"]!, Act(map, $"gearslot:{ok}")), Is.EqualTo((true, "比较装备")));
        Assert.That(((bool)map[$"gearslot:{other}"]!["ok"]!, (string)map[$"gearslot:{other}"]!["kind"]!, Act(map, $"gearslot:{other}")), Is.EqualTo((false, "no", "")));
        Assert.That((string)map[$"gearslot:{other}"]!["reason"]!, Is.Not.Empty, "配对：原拒绝原因照旧");
    }

    // ───────────── Q1069 A 原整句移到右栏 ─────────────

    private static IElement? DragRail(IRenderedComponent<DetailPanel> rail) => rail.FindAll("[data-pt=drag-hover-label]").FirstOrDefault();

    /// <summary>
    /// 02 Q1069 A「原整句里的数值（燃料+60分钟……）移到右栏悬停预估」：拖木材经过火堆卡时，右栏显示原整句「投放1木材，燃料+60分钟」，表头沿悬停预测「预测 · {地点}」；
    /// 离开落点（drag.js 传 null）即清。配对：同区调整顺序没有数值、不占右栏。
    /// </summary>
    [Test]
    public void Q1069_DragLabel_RightRail_ShowAndClear()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "wood", 2, here);
        var dc = new DragController(G);
        var rail = Ctx.RenderComponent<DetailPanel>();
        Assert.That(DragRail(rail), Is.Null, "起点");

        rail.InvokeAsync(() => dc.DragHover($"card:{here}|wood", $"fire:{here}"));
        var el = DragRail(rail);
        Assert.That(el, Is.Not.Null);
        Assert.That(el!.QuerySelector(".rail-head h2")!.TextContent.Trim(), Is.EqualTo("投放1木材，燃料+60分钟"));
        Assert.That(el.TextContent, Does.Contain($"预测 · {E.LocName(S.CurrentLocation)}"));

        rail.InvokeAsync(() => dc.DragHover($"card:{here}|wood", null));
        Assert.That(DragRail(rail), Is.Null, "离开即清");

        rail.InvokeAsync(() => dc.DragHover($"card:{here}|wood", $"zone:{here}"));
        Assert.That(DragRail(rail), Is.Null, "配对：调整顺序不占右栏");
    }

    /// <summary>
    /// 右栏优先级（B42 悬停对象之上、操作预测之下）：指针停在随身石块上（悬停查看）时拖木材经过火堆卡——右栏换成原整句；离开落点回到石块的悬停查看。
    /// 配对：打火器经过火堆（松手即开始点火）仍是原行动预测（预计耗时等），不被整句盖住。
    /// </summary>
    [Test]
    public void Q1069_DragLabel_RightRail_PriorityOverPeek_UnderActionPreview()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "wood", 2, here);
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        var lighter = E.CreateItems(S, "lighter", 1, ItemInstance.Carried)[0];
        G.Notify();
        var shelf = Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, ItemInstance.Carried).Add(x => x.Title, "随身物品"));
        var rail = Ctx.RenderComponent<DetailPanel>();
        G.PeekEnter(shelf.Find("[data-pt=card-stone]").GetAttribute("data-peek"));
        rail.Render();
        Assert.That(rail.Find(".rail-page .rail-head h2").TextContent.Trim(), Does.StartWith("石块"), "起点：悬停查看石块");

        var dc = new DragController(G);
        rail.InvokeAsync(() => dc.DragHover($"card:{here}|wood", $"fire:{here}"));
        Assert.That(DragRail(rail), Is.Not.Null, "整句盖过悬停查看");
        rail.InvokeAsync(() => dc.DragHover($"card:{here}|wood", null));
        Assert.That(DragRail(rail), Is.Null);
        Assert.That(rail.Find(".rail-page .rail-head h2").TextContent.Trim(), Does.StartWith("石块"), "回到悬停查看");

        E.DoInstant(S, InstantRequest.Extinguish());   // 起点：火堆未燃（已灭则无事）
        var ign = E.ResolveDrop(S, DropSource.Parse($"card:carried|lighter|{lighter.InstanceId}")!, DropTarget.Parse($"fire:{here}")!);
        Assert.That(ign.Ok, Is.True, "起点：打火器可点这座火（" + ign.Reason + "）");
        rail.InvokeAsync(() => dc.DragHover($"card:carried|lighter|{lighter.InstanceId}", $"fire:{here}"));
        Assert.That(DragRail(rail), Is.Null, "配对：点火走原行动预测");
        Assert.That(rail.FindAll("[data-pt=pv-minutes]"), Has.Count.EqualTo(1), "原预测（预计耗时）");
    }

    // ───────────── S11 D5 空槽用途短句 ─────────────

    private static List<string> Hints(IRenderedComponent<FireMenu> cut) => cut.FindAll(".fm-slot.empty [data-pt=slot-hint]").Select(x => x.TextContent).ToList();

    /// <summary>
    /// S14 D5-01（火源位）：打开火堆加工菜单，两个空加工位各写「拖入可加工物品」（取代「空位」）；把生肉拖进加工位 1 后由真卡接替，只剩加工位 2 写短句，
    /// 生肉数量与世界时间正确（0 分钟、扣 1 份）。D5-02：行动进行中不出指引，空位写回原「空位」。
    /// </summary>
    [Test]
    public void D5_FireMenu_EmptySlotHint_ReplacedByCard_HiddenWhenBusy()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "raw_meat", 2, here);
        G.OpenFireMenu();
        var cut = Ctx.RenderComponent<FireMenu>();
        Assert.That(Hints(cut), Is.EqualTo(new[] { "拖入可加工物品", "拖入可加工物品" }));
        Assert.That(cut.FindAll(".fm-slot.empty .fs-head span").Select(x => x.TextContent), Has.None.EqualTo("空位"), "短句取代「空位」");

        var t0 = S.GameMinute;
        var dc = new DragController(G);
        dc.DragBegin($"card:{here}|raw_meat", new[] { $"fslot:0:{here}" });
        var res = JObject.Parse(cut.InvokeAsync(() => dc.DragDrop($"card:{here}|raw_meat", $"fslot:0:{here}", 0, false)).Result);
        Assert.That((bool)res["ok"]!, Is.True, (string)res["reason"]!);
        cut.Render();
        Assert.That(Hints(cut), Is.EqualTo(new[] { "拖入可加工物品" }), "D5-01：落地后真卡接替这一位");
        Assert.That(cut.FindAll(".fm-slot.empty").Select(x => x.Id), Is.EqualTo(new[] { GameSession.FireMenuSlotId(1) }), "只剩加工位 2 空");
        Assert.That((S.Items.Where(i => i.ItemId == "raw_meat" && i.Owner == here).Sum(i => i.Count), S.GameMinute), Is.EqualTo((1, t0)), "原数量与世界时间");

        Ok(E.Start(S, ActionRequest.Wait(30)));
        G.Notify();
        cut.Render();
        Assert.That(Hints(cut), Is.Empty, "D5-02：行动进行中不出指引");
        Assert.That(cut.Find(".fm-slot.empty .fs-head span").TextContent, Is.EqualTo("空位"));
    }

    /// <summary>
    /// S14 D5-01（锅食材位）：地面空锅的展开内容两个空食材位写「拖入食材」；D5-02（遮罩）：拖放数量框（Shift 松手）开着时不出指引、写「空位」，取消后恢复；
    /// 行动进行中同样不出。
    /// </summary>
    [Test]
    public void D5_PotFood_EmptySlotHint_HiddenUnderQuantityBoxAndBusy()
    {
        Clean();
        var pot = S.Items.First(i => i.ItemId == "pot");
        E.CreateItems(S, "stone", 3, S.Ground);
        var cut = Ctx.RenderComponent<PotCard>(p => p.Add(x => x.Pot, pot).Add(x => x.Expanded, true));
        List<string> Slots() => cut.FindAll("[data-pt=pot-food-empty]").Select(x => x.TextContent).ToList();
        Assert.That(Slots(), Is.EqualTo(new[] { "拖入食材", "拖入食材" }));

        var dc = new DragController(G);
        dc.DragBegin($"card:{S.Ground}|stone", new[] { "zone:carried" });
        cut.InvokeAsync(() => dc.DragDrop($"card:{S.Ground}|stone", "zone:carried", 0, true));
        Assert.That(G.PendingDrop, Is.Not.Null, "起点：数量框开着");
        cut.Render();
        Assert.That(Slots(), Is.EqualTo(new[] { "空位", "空位" }), "D5-02：被数量框盖住不出指引");
        cut.InvokeAsync(G.CancelDropQuantity);
        cut.Render();
        Assert.That(Slots(), Is.EqualTo(new[] { "拖入食材", "拖入食材" }), "配对：关掉后恢复");

        Ok(E.Start(S, ActionRequest.Wait(30)));
        G.Notify();
        cut.Render();
        Assert.That(Slots(), Is.EqualTo(new[] { "空位", "空位" }), "D5-02：行动进行中不出");
    }

    /// <summary>
    /// S14 D5-01（晾制位）：晾制架 8 个位（S11 Q170 八位晾架）都空时各写「拖入可晾制物品」；投一批果干后在制的位 1 不写，其余 7 位照写；
    /// D5-02：行动进行中一个都不写。
    /// </summary>
    [Test]
    public void D5_Drying_EmptySlotHint()
    {
        Clean();
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        G.Notify();
        var cut = Ctx.RenderComponent<DryingOverlay>();
        List<string> Hints() => cut.FindAll("[data-pt=slot-hint]").Select(x => x.TextContent).ToList();
        Assert.That(Hints(), Is.EqualTo(Enumerable.Repeat("拖入可晾制物品", 8)));

        E.CreateItems(S, "berry", 2, ItemInstance.Carried);
        Ok(E.StartDrying(S, "dry_berries"));
        G.Notify();
        cut.Render();
        Assert.That(Hints(), Has.Count.EqualTo(7));
        Assert.That(cut.Find("[data-dry-slot='0']").QuerySelector("[data-pt=slot-hint]"), Is.Null, "在制位不写");

        Ok(E.Start(S, ActionRequest.Wait(30)));
        G.Notify();
        cut.Render();
        Assert.That(Hints(), Is.Empty, "D5-02");
    }

    /// <summary>
    /// S14 D5-02「条件不合法……时不显示可投指引」（槽本身不可投、上层没盖住）：进入战斗后（全屏战斗不算中央进度遮罩）晾制位与锅食材位都不写短句，空锅写「空位」。
    /// 配对：战斗前同一画面各有短句。
    /// </summary>
    [Test]
    public void D5_InBattle_NoHint_PairBefore()
    {
        Clean();
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        G.Notify();
        var pot = S.Items.First(i => i.ItemId == "pot");
        var dry = Ctx.RenderComponent<DryingOverlay>();
        var potCut = Ctx.RenderComponent<PotCard>(p => p.Add(x => x.Pot, pot).Add(x => x.Expanded, true));
        Assert.That(dry.FindAll("[data-pt=slot-hint]"), Has.Count.EqualTo(8), "配对：战斗前有");
        Assert.That(potCut.FindAll("[data-pt=pot-food-empty]").Select(x => x.TextContent), Is.EqualTo(new[] { "拖入食材", "拖入食材" }));

        var w = E.DebugSpawnEnemy(S, "shambler", "camp");
        Assert.That(E.DebugStartBattle(S, new[] { w.Id }, GameEngine.FearEncounter), Is.True, "起点：进入战斗");
        G.Notify();
        Assert.That(G.SlotHintLayer(true), Is.True, "起点：壳层没有遮罩（只看槽本身）");
        dry.Render();
        potCut.Render();
        Assert.That(dry.FindAll("[data-pt=slot-hint]"), Is.Empty);
        Assert.That(potCut.FindAll("[data-pt=pot-food-empty]").Select(x => x.TextContent), Is.EqualTo(new[] { "空位", "空位" }));
    }

    // ───────────── S07 D17 普通拖放成功后焦点落在接收卡 ─────────────

    private List<IReadOnlyList<object?>> FocusDrops() =>
        Ctx.JSInterop.Invocations.Where(i => i.Identifier == "survivalPop.focusDrop").Select(i => i.Arguments).ToList();

    private string Drop(IRenderedComponent<GameScreen> cut, string src, string dst, bool shift = false)
    {
        var dc = new DragController(G);
        dc.DragBegin(src, new[] { dst });
        var json = cut.InvokeAsync(() => dc.DragDrop(src, dst, 0, shift)).Result;
        cut.Render();
        return json;
    }

    /// <summary>
    /// S14 D17-01「拖一份普通物资到当前可见目标，焦点落真实接收卡」（S07 D17「拆一份聚焦新落点」）：地面石块×3 拖一份到随身——
    /// 渲染后给 survivalPop.focusDrop 的选择器正好命中随身行里那张石块卡（1 张），来源地面还有 2 份，回退选择器命中地面石块卡。
    /// 配对（S07 D17「来源消失按本层稳定后继控件回退」）：拖走地面最后一份时回退为空（不回到已不存在的原卡）。
    /// </summary>
    [Test]
    public void D17_SplitOne_FocusOnLandedCard_FallbackSource()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "stone", 3, here);
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();
        var res = JObject.Parse(Drop(cut, $"card:{here}|stone", "zone:carried"));
        Assert.That((bool)res["ok"]!, Is.True, (string)res["reason"]!);
        Assert.That(S.Items.Where(i => i.ItemId == "stone" && i.IsCarried).Sum(i => i.Count), Is.EqualTo(1), "起点：拆一份");

        var calls = FocusDrops();
        Assert.That(calls, Has.Count.EqualTo(1));
        var sel = (string)calls[0][0]!;
        Assert.That(sel, Is.EqualTo("[data-drop=\"zone:carried\"] [data-card=\"carried|stone\"]"));
        var landed = cut.FindAll(sel);
        Assert.That(landed, Has.Count.EqualTo(1));
        Assert.That(landed[0].GetAttribute("data-pt"), Is.EqualTo("card-stone"));
        var fb = (string?)calls[0][1];
        Assert.That(fb, Is.EqualTo($"[data-drop=\"zone:{here}\"] [data-card=\"{here}|stone\"]"));
        Assert.That(cut.FindAll(fb!), Has.Count.EqualTo(1), "回退指向地面仍在的原卡");

        // 配对：来源消失
        S.Items.RemoveAll(i => i.ItemId == "stone");
        E.CreateItems(S, "stone", 1, here);
        G.Notify();
        Drop(cut, $"card:{here}|stone", "zone:carried");
        calls = FocusDrops();
        Assert.That(calls, Has.Count.EqualTo(2));
        Assert.That(((string)calls[1][0]!, (string?)calls[1][1]), Is.EqualTo(("[data-drop=\"zone:carried\"] [data-card=\"carried|stone\"]", (string?)null)));
    }

    /// <summary>
    /// S07 D17「合堆聚焦真实接收组，整件容器跟随实际落点实例」：地面石块拖到随身石块卡（合堆）焦点给随身那张石块卡；随身打火器（独立件）放到地面焦点给地面同一实例的卡。
    /// </summary>
    [Test]
    public void D17_MergeAndInstance_FocusOnReceiver()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "stone", 2, here);
        E.CreateItems(S, "stone", 1, ItemInstance.Carried);
        var lighter = E.CreateItems(S, "lighter", 1, ItemInstance.Carried)[0];
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();

        Drop(cut, $"card:{here}|stone", "card:carried|stone");
        Assert.That(S.Items.Where(i => i.ItemId == "stone" && i.IsCarried).Sum(i => i.Count), Is.EqualTo(2), "起点：合堆");
        var merge = (string)FocusDrops().Last()[0]!;
        Assert.That(merge, Is.EqualTo("[data-drop=\"zone:carried\"] [data-card=\"carried|stone\"]"));
        Assert.That(cut.FindAll(merge), Has.Count.EqualTo(1));

        Drop(cut, $"card:carried|lighter|{lighter.InstanceId}", $"zone:{here}");
        Assert.That(E.FindItem(S, lighter.InstanceId)!.Owner, Is.EqualTo(here), "起点：打火器放到地面");
        var inst = (string)FocusDrops().Last()[0]!;
        Assert.That(inst, Is.EqualTo($"[data-drop=\"zone:{here}\"] [data-card=\"{here}|lighter|{lighter.InstanceId}\"]"));
        Assert.That(cut.FindAll(inst), Has.Count.EqualTo(1));
        Assert.That(FocusDrops(), Has.Count.EqualTo(2));
    }

    /// <summary>
    /// S07 D17「加工投料在动作完成后的界面仍回来源区可继续操作处」「失败且原卡仍有效时焦点留原卡」：木材拖到火堆（投燃料）不改焦点；
    /// 行动进行中拖石块到随身被拒，也不排焦点。配对：同一石块拖动在空闲时排焦点（先做）。
    /// </summary>
    [Test]
    public void D17_FuelAndRejected_NoFocusMove_PairIdleMove()
    {
        Clean();
        var here = S.Ground;
        E.CreateItems(S, "wood", 2, here);
        E.CreateItems(S, "stone", 3, here);
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();

        Drop(cut, $"card:{here}|stone", "zone:carried");
        Assert.That(FocusDrops(), Has.Count.EqualTo(1), "配对：空闲时普通移动排焦点");

        var fuel = JObject.Parse(Drop(cut, $"card:{here}|wood", $"fire:{here}"));
        Assert.That((bool)fuel["ok"]!, Is.True, (string)fuel["reason"]!);
        Assert.That(FocusDrops(), Has.Count.EqualTo(1), "投燃料不改焦点");

        Ok(E.Start(S, ActionRequest.Wait(30)));
        G.Notify();
        var no = JObject.Parse(Drop(cut, $"card:{here}|stone", "zone:carried"));
        Assert.That((bool)no["ok"]!, Is.False, "起点：行动中被拒");
        Assert.That(FocusDrops(), Has.Count.EqualTo(1), "失败不排焦点");
    }
}
