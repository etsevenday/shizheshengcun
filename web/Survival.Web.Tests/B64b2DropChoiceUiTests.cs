using Bunit;
using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B64b2 选择操作窗与预计产物（网页壳）：
/// S07 D14（含 Q1116 A）、S14 D14-01／D14-02／D14-03——同一配对两条及以上可执行动作时松手开「选择操作」层（每项原动作名、默认无选中项、取消／Esc 回原来源，
/// 打开与关闭不耗时不扣物），选一项只进入该动作原步骤，失效即拒绝不改做另一项；现有拖法不弹新窗。按 Q1116 A 游戏里没有这种组合，
/// 用测试登记的两条真实不同动作验证（生肉拖到火堆卡：原「投入加工」＋测试来源「拾取到随身」＝「移动」）。
/// S07 D25、S14 D25-02／D25-03——拖放控制器给 drag.js 的 out 字段「预计产物：{产物清单}」。
/// 起点用内核 CreateItems／Debug* 造；之后只经拖放控制器（drag.js 调的同一组 JSInvokable）与组件按钮。
/// </summary>
public class B64b2DropChoiceUiTests : WebTestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private JObject Begin(DragController dc, string src, params string[] targets) => JObject.Parse(dc.DragBegin(src, targets));

    private static string F(JObject map, string key, string field) => (string)map[key]![field]!;

    private string Here => S.Ground;
    private string MeatKey => $"card:{Here}|raw_meat";
    private string FireKey => $"fire:{Here}";

    private void Clean()
    {
        S.Items.RemoveAll(i => i.ItemId is "raw_meat" or "wood" or "cloth" or "herb" or "stone");
        S.Layout.Clear();
        G.Notify();
    }

    /// <summary>测试来源：物品卡拖到火堆卡面时另给「拾取到随身」（与拖到随身区同一真实事务）。</summary>
    private void RegisterPickupOnFire() => E.DropActionSources.Add((s, src, head, dst) =>
        dst.Kind == DropTargetKind.FireCard ? new[] { E.ResolveDrop(s, src, DropTarget.Parse("zone:carried")!) } : Array.Empty<DropIntent>());

    private int Count(string itemId, string owner) => S.Items.Where(i => i.ItemId == itemId && i.Owner == owner).Sum(i => i.Count);

    private int InFire(string itemId) => S.Items.Where(i => i.ItemId == itemId && i.InFacility).Sum(i => i.Count);

    private static string[] Options(IRenderedComponent<DropChoice> cut) =>
        cut.FindAll("[data-pt=drop-choice-opt] .dc-name").Select(e => e.TextContent.Trim()).ToArray();

    // ───────────── D14 选择层 ─────────────

    /// <summary>
    /// S14 D14-01：测试对造出两个合法动作——拖动卡面「选择操作」、琥珀高亮（kind preview）、无预计产物；松手打开「选择操作」层：
    /// 标题「选择操作」，两项「投入加工」「移动」（原动作名，不同名不加区分标签），默认无选中项（没有主按钮样式、没有回车默认项），Esc 归这一层；
    /// 从起拖到层打开，存档完全不变（不耗时、不扣物、不改归属）。
    /// </summary>
    [Test]
    public void D14_01_OpenChooseLayer_NoStateChange()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 2, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        var before = SaveSerializer.Serialize(S);

        var map = Begin(dc, MeatKey, FireKey);
        Assert.That((F(map, FireKey, "kind"), F(map, FireKey, "act"), F(map, FireKey, "out")), Is.EqualTo(("preview", "选择操作", "")));
        var cut = Ctx.RenderComponent<DropChoice>();
        Assert.That(cut.FindAll("[data-pt=drop-choice]"), Is.Empty, "起点");

        Ok(JObject.Parse(dc.DragDrop(MeatKey, FireKey, 0, false)).ToObject<ResultDto>()!.ToResult());
        Assert.That(cut.Find("[data-pt=drop-choice] h3").TextContent.Trim(), Is.EqualTo("选择操作"));
        Assert.That(Options(cut), Is.EqualTo(new[] { "投入加工", "移动" }));
        Assert.That(cut.FindAll("[data-pt=drop-choice-opt] .dc-tag"), Is.Empty, "动作名不同不需区分标签");
        Assert.That(cut.FindAll("[data-pt=drop-choice] .primary, [data-pt=drop-choice] [data-enter]"), Is.Empty, "默认无选中项");
        Assert.That(G.EscOwner, Is.EqualTo(EscOwner.DropChoice));
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "打开选择层前后无资源或时间变化");
    }

    /// <summary>
    /// S07 D14「Esc 关闭回原来源上下文」：选择层开着按 Esc（GameScreen.OnKey，与玩家按键同一入口）——层关闭、什么都不执行、存档不变；
    /// 焦点排回原来源卡（地面生肉卡）。配对：点「取消」同样关闭不执行。
    /// </summary>
    [Test]
    public void D14_EscAndCancel_CloseWithoutAction_FocusSource()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 2, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        var before = SaveSerializer.Serialize(S);
        var cut = Ctx.RenderComponent<GameScreen>();

        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        Assert.That(cut.FindAll("[data-pt=drop-choice]"), Has.Count.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=drop-choice-cancel] .kc"), Has.Count.EqualTo(1), "Esc 提示在「取消」上");
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That(cut.FindAll("[data-pt=drop-choice]"), Is.Empty);
        Assert.That(G.PendingChoice, Is.Null);
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "关闭不执行任何一项");
        var head = E.CardHead(S, DropSource.Parse(MeatKey)!)!;
        var focus = Ctx.JSInterop.Invocations.Where(i => i.Identifier == "survivalPop.focusDrop").Select(i => (string?)i.Arguments[0]).ToList();
        Assert.That(focus, Is.EqualTo(new[] { GameSession.ShelfCardKeySelector(Here, E.CardKey(head)) }), "焦点回原来源卡（只排这一次）");

        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        cut.Find("[data-pt=drop-choice-cancel]").Click();
        Assert.That(G.PendingChoice, Is.Null);
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "取消同样不执行");
    }

    /// <summary>
    /// 试玩修复 B1（S07 D14「Esc 关闭回原来源上下文」）：层打开后焦点在窗本身，app.js 对焦点在 .modal 里的 Esc 不交给 Esc 栈（数量框等弹窗自己处理），
    /// 所以 Esc 必须由窗自己接——在窗上按 Esc（组件按键事件，与浏览器里焦点在窗内时同一路）：层关闭、什么都不执行、焦点排回原生肉卡。
    /// 配对：按别的键（Tab）不关。上一条测试直调 GameScreen.OnKey，绕过了这一层。
    /// </summary>
    [Test]
    public void D14_EscKeyOnDialog_Closes_PairOtherKeyKeeps()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 2, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        var before = SaveSerializer.Serialize(S);
        var cut = Ctx.RenderComponent<DropChoice>();
        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        cut.Find("[data-pt=drop-choice]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Tab" });
        Assert.That(cut.FindAll("[data-pt=drop-choice]"), Has.Count.EqualTo(1), "配对：别的键不关");
        cut.Find("[data-pt=drop-choice]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Assert.That(cut.FindAll("[data-pt=drop-choice]"), Is.Empty);
        Assert.That(G.PendingChoice, Is.Null);
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "Esc 不执行任何一项");
        var head = E.CardHead(S, DropSource.Parse(MeatKey)!)!;
        Assert.That(G.DropFocusPending, Is.EqualTo(GameSession.ShelfCardKeySelector(Here, E.CardKey(head))), "焦点回原来源卡");
    }

    /// <summary>
    /// S07 D14「选择一项后只进入该动作原步骤」：点「移动」＝原拾取（随身 1 份生肉、地面余 1），火堆不变；另一局点「投入加工」＝原投入火堆加工位（1 份进火堆）。
    /// </summary>
    [Test]
    public void D14_PickEach_RunsOnlyThatAction()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 2, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        var cut = Ctx.RenderComponent<DropChoice>();

        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        cut.FindAll("[data-pt=drop-choice-opt]").Single(b => b.TextContent.Contains("移动")).Click();
        Assert.That((Count("raw_meat", ItemInstance.Carried), Count("raw_meat", Here), InFire("raw_meat")), Is.EqualTo((1, 1, 0)));
        Assert.That(cut.FindAll("[data-pt=drop-choice]"), Is.Empty, "选定后层关闭");

        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        cut.FindAll("[data-pt=drop-choice-opt]").Single(b => b.TextContent.Contains("投入加工")).Click();
        Assert.That((Count("raw_meat", ItemInstance.Carried), Count("raw_meat", Here), InFire("raw_meat")), Is.EqualTo((1, 0, 1)));
    }

    /// <summary>
    /// S14 D14-02：层打开后让被选动作（投入加工）失效（两个加工位被别的生肉占满）、另一动作（拾取）仍合法——点「投入加工」被拒：
    /// 右栏反馈「物品已变，请重选。」（暂用，D12 原句），地面生肉不少、随身没有多出（不自动改做拾取），层关闭。
    /// 配对：同样失效后点仍合法的「移动」照原拾取。
    /// </summary>
    [Test]
    public void D14_02_SelectedInvalid_Rejected_NoSwap_PairOtherRuns()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 4, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        var cut = Ctx.RenderComponent<DropChoice>();

        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        Assert.That(Options(cut), Has.Length.EqualTo(2));
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(S.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Here).InstanceId, 0)));
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(S.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Here).InstanceId, 1)));
        cut.FindAll("[data-pt=drop-choice-opt]").Single(b => b.TextContent.Contains("投入加工")).Click();
        Assert.That(G.Notice, Is.EqualTo("物品已变，请重选。"));
        Assert.That((Count("raw_meat", Here), Count("raw_meat", ItemInstance.Carried), InFire("raw_meat")), Is.EqualTo((2, 0, 2)), "不自动执行另一项");
        Assert.That(G.PendingChoice, Is.Null);

        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        Assert.That(G.PendingChoice, Is.Null, "火堆满后只剩拾取一种合法动作：不出选择层，照原直接拾取");
        Assert.That((Count("raw_meat", Here), Count("raw_meat", ItemInstance.Carried)), Is.EqualTo((1, 1)));
    }

    /// <summary>
    /// 「选择一项后只进入该动作原步骤」含原数量流程：松手时按住 Shift，选可选数量的「投入加工」＝打开原拖放数量框（该动作、上限 2＝两个空加工位），不直接投；
    /// 配对：没按 Shift 选同一项直接投 1 份（D14_PickEach）。
    /// </summary>
    [Test]
    public void D14_ShiftRelease_PickQuantifiable_OpensQuantityBox()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 3, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        var cut = Ctx.RenderComponent<DropChoice>();
        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, true));
        cut.FindAll("[data-pt=drop-choice-opt]").Single(b => b.TextContent.Contains("投入加工")).Click();
        Assert.That(G.PendingDrop, Is.Not.Null);
        Assert.That((G.PendingDrop!.Verb, G.PendingDrop.MaxQuantity), Is.EqualTo((DropVerb.PutInFire, 2)));
        Assert.That((Count("raw_meat", Here), InFire("raw_meat")), Is.EqualTo((3, 0)), "数量框确认前不投");
    }

    /// <summary>
    /// S14 D14-03（Q1116 A）：没有登记来源时现有拖法不弹新窗——木材拖到火堆卡直接加燃料（木材少 1）；生肉拖到架了锅的火堆直接进原加工位；
    /// 材料拖材料有两条以上配方打开原配方候选面板（制作面板带候选），都没有「选择操作」层。
    /// </summary>
    [Test]
    public void D14_03_ExistingDrops_NoNewLayer()
    {
        Clean();
        E.CreateItems(S, "wood", 2, Here);
        E.CreateItems(S, "raw_meat", 1, Here);
        var dc = new DragController(G);
        Ok(JObject.Parse(dc.DragDrop($"card:{Here}|wood", FireKey, 0, false)).ToObject<ResultDto>()!.ToResult());
        Assert.That((G.PendingChoice, Count("wood", Here)), Is.EqualTo(((DropChoiceLayer?)null, 1)));

        var pot = S.Items.First(i => i.ItemId == "pot");
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(pot.InstanceId, 0)));
        Ok(JObject.Parse(dc.DragDrop(MeatKey, FireKey, 0, false)).ToObject<ResultDto>()!.ToResult());
        Assert.That((G.PendingChoice, InFire("raw_meat")), Is.EqualTo(((DropChoiceLayer?)null, 1)));

        var mats = E.Config.Items.Select(i => i.Id).Where(E.IsRecipeMaterial).ToList();
        var pair = mats.SelectMany(a => mats.Where(b => b != a).Select(b => (a, b))).First(p => E.DropRecipeCandidates(S, new[] { p.a, p.b }, false).Count >= 2);
        S.Items.RemoveAll(i => i.ItemId == pair.a || i.ItemId == pair.b);
        E.CreateItems(S, pair.a, 1, ItemInstance.Carried);
        var target = E.CreateItems(S, pair.b, 1, Here)[0];
        Ok(JObject.Parse(dc.DragDrop($"card:carried|{pair.a}", $"card:{E.CardKey(target)}", 0, false)).ToObject<ResultDto>()!.ToResult());
        Assert.That(G.PendingChoice, Is.Null);
        Assert.That(G.Panel, Is.EqualTo("craft"));
        Assert.That(G.CraftCandidates, Has.Count.GreaterThanOrEqualTo(2), "原候选面板");
    }

    /// <summary>S11 D5「被上层遮罩的槽不出现可投指引」：选择层开着时空槽用途短句的层门槛为否；配对：关闭后恢复。</summary>
    [Test]
    public void D5_SlotHintHidden_WhileChoiceOpen()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 2, Here);
        RegisterPickupOnFire();
        var dc = new DragController(G);
        Assert.That(G.SlotHintLayer(true), Is.True, "配对：起点可出");
        dc.DragDrop(MeatKey, FireKey, 0, false);
        Assert.That(G.SlotHintLayer(true), Is.False);
        G.CancelDropChoice();
        Assert.That(G.SlotHintLayer(true), Is.True);
    }

    /// <summary>
    /// S07 D14「每项沿原动作名及必要的原区分标签」：两项原动作名相同（都是「移动」）时各自另写原落点整句作区分（「拾取1生肉到随身」「放下1生肉到地面」）。
    /// 选择层内容由真实落点解析的两项组成（显示用；游戏里按 Q1116 A 暂无此组合）。配对：名字不同不加标签（D14_01）。
    /// </summary>
    [Test]
    public void D14_SameName_ShowsOriginalLabelTag()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 1, Here);
        E.CreateItems(S, "raw_meat", 1, ItemInstance.Carried);
        var up = E.ResolveDrop(S, DropSource.Parse(MeatKey)!, DropTarget.Parse("zone:carried")!);
        var down = E.ResolveDrop(S, DropSource.Parse("card:carried|raw_meat")!, DropTarget.Parse($"zone:{Here}")!);
        Assert.That((up.Short, down.Short), Is.EqualTo(("移动", "移动")), "起点：两项同名");
        var cut = Ctx.RenderComponent<DropChoice>();
        cut.InvokeAsync(() => G.OpenDropChoice(MeatKey, FireKey, 0, false,
            new DropIntent { Ok = true, Verb = DropVerb.Choose, Short = "选择操作", Choices = new() { up, down } }, "req"));
        Assert.That(cut.FindAll("[data-pt=drop-choice-opt] .dc-tag").Select(e => e.TextContent.Trim()), Is.EqualTo(new[] { "拾取1生肉到随身", "放下1生肉到地面" }));
    }

    /// <summary>
    /// 开发入口「B64b2 选择操作试用」（给试玩代理看层的样子）：点两次只登记一条来源——当前地面生肉 4 份，拖到火堆卡面出「选择操作」层、正好两项；
    /// 配对：点之前同一拖法是「投入加工」。
    /// </summary>
    [Test]
    public void DevKit_RegistersOnce_ShowsChooseLayer()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 1, Here);
        var dc = new DragController(G);
        Assert.That(F(Begin(dc, MeatKey, FireKey), FireKey, "act"), Is.EqualTo("投入加工"), "配对：开发入口前");
        E.DebugDropChoiceKit(S);   // 菜单开发区 data-pt=dev-drop-choice-kit 按钮调的同一方法
        E.DebugDropChoiceKit(S);
        Assert.That(Count("raw_meat", Here), Is.EqualTo(5));
        Assert.That(F(Begin(dc, MeatKey, FireKey), FireKey, "act"), Is.EqualTo("选择操作"));
        var cut = Ctx.RenderComponent<DropChoice>();
        cut.InvokeAsync(() => dc.DragDrop(MeatKey, FireKey, 0, false));
        Assert.That(Options(cut), Is.EqualTo(new[] { "投入加工", "移动" }));
    }

    // ───────────── D25 预计产物（控制器给 drag.js 的 out） ─────────────

    /// <summary>
    /// S14 D25-02：布料拖到草药卡、唯一已知候选草药绷带——拖动卡面短动作「查看可制作的配方」下一行「预计产物：草药绷带」；起拖解析存档不变。
    /// 配对（「无可靠产物……只显示原动作」）：同一次起拖里布料拖到随身区（移动）没有产物行。离开目标即清由 drag.js 按落点切换（out 只挂在这一落点上）。
    /// </summary>
    [Test]
    public void D25_02_DragBegin_OutOnRecipeTarget_PairMoveNone()
    {
        Clean();
        E.CreateItems(S, "cloth", 1, Here);
        var herb = E.CreateItems(S, "herb", 1, Here)[0];
        E.CreateItems(S, "cloth", 1, ItemInstance.Carried);
        var dc = new DragController(G);
        var before = SaveSerializer.Serialize(S);
        var herbKey = $"card:{E.CardKey(herb)}";
        var map = Begin(dc, "card:carried|cloth", herbKey, $"zone:{Here}");
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "预览期间物资、时间、随机状态无变化");
        Assert.That((F(map, herbKey, "act"), F(map, herbKey, "out")), Is.EqualTo(("查看可制作的配方", "预计产物：草药绷带")));
        Assert.That((F(map, $"zone:{Here}", "act"), F(map, $"zone:{Here}", "out")), Is.EqualTo(("移动", "")));
    }

    /// <summary>
    /// S14 D25-03：满位等无效目标沿原静默（不高亮、无动作、无产物）；D14 选择层的落点不猜单一产物。配对：空位时一份生肉进加工位「预计产物：烤肉×1」。
    /// </summary>
    [Test]
    public void D25_03_InvalidAndChoose_NoOut_PairRoast()
    {
        Clean();
        E.CreateItems(S, "raw_meat", 1, Here);
        var dc = new DragController(G);
        var slot = $"fslot:0:{Here}";
        var map = Begin(dc, MeatKey, slot);
        Assert.That(F(map, slot, "out"), Is.EqualTo("预计产物：烤肉×1"));

        RegisterPickupOnFire();
        map = Begin(dc, MeatKey, FireKey);
        Assert.That((F(map, FireKey, "act"), F(map, FireKey, "out")), Is.EqualTo(("选择操作", "")));
        E.DropActionSources.Clear();

        E.CreateItems(S, "raw_meat", 2, Here);
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(S.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Here).InstanceId, 0)));
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(S.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Here).InstanceId, 1)));
        map = Begin(dc, MeatKey, FireKey);
        Assert.That((F(map, FireKey, "kind"), F(map, FireKey, "act"), F(map, FireKey, "out")), Is.EqualTo(("quiet", "", "")));
    }

    private sealed class ResultDto
    {
        public bool ok { get; set; }
        public string reason { get; set; } = "";
        public ActionResult ToResult() => ok ? ActionResult.Success() : ActionResult.Fail(reason);
    }
}
