using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B64b2 变异测试补测（基线 349c25b2..16bee4a0 存活变异，处理表见开发记录 B64b2.11）。
/// 规则出处：S07 D14（「先按当前地点、原热区、来源／目标实例、物权和操作模式过滤，再按实际事务语义去掉重复项」「仅一个合法动作时照原直接或原确认流程」
/// 「若动作失效则终止本次，不能自动改为另一项合法动作」）、S07 D12「通用入口不得绕过战斗、对白、主行动及子层遮罩」「失效原因无领域文本时用「物品已变，请重选。」」、
/// S06 Q606（按组配批的请求提交时按同组实时重配，组首实例不是事务身份）、S07 D25（建成设施名）。
/// 测试来源一律是测试登记的候选（S07 D14 Q1116 段末「通用选择窗可通过……测试候选验证」）；「死板来源」指不自己查门槛、原样交回起点时算好的合法意图的来源，
/// 用来验证引擎自己的门槛（死亡、卡不在、异地、忙碌）不被登记来源绕过。
/// </summary>
public class B64b2MutationGapTests : TestBase
{
    private const string Camp = "camp";

    private static DropSource Card(string owner, string item) => DropSource.Parse($"card:{owner}|{item}")!;

    private static DropTarget T(string key) => DropTarget.Parse(key)!;

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private GameState MeatCamp(int meat)
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "raw_meat");
        E.CreateItems(s, "raw_meat", meat, Camp);
        return s;
    }

    /// <summary>死板来源：拖到火堆卡面时原样交回 fixedIntent（不重查门槛）。</summary>
    private void RegisterFixed(DropIntent fixedIntent) =>
        E.DropActionSources.Add((s, src, head, dst) => dst.Kind == DropTargetKind.FireCard ? new[] { fixedIntent } : Array.Empty<DropIntent>());

    private void RegisterPickupOnFire() => E.DropActionSources.Add((s, src, head, dst) =>
        dst.Kind == DropTargetKind.FireCard ? new[] { E.ResolveDrop(s, src, T("zone:carried")) } : Array.Empty<DropIntent>());

    private void FillBothSlots(GameState s)
    {
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 0)));
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 1)));
    }

    // ───────────── 只剩一条合法动作（Drop.cs:219、DropChoice.cs:92） ─────────────

    /// <summary>
    /// S07 D14「仅一个合法动作时照原直接」：原动作（投入加工）因两个加工位占满而静默失效、登记来源的拾取仍合法——只剩这一条，直接给拾取（Transfer），不出选择层。
    /// 配对：加工位空时两条都合法＝选择层。
    /// </summary>
    [Test]
    public void D14_OnlyRegisteredActionLegal_GoesDirect_PairBothLegalChoose()
    {
        var s = MeatCamp(4);
        RegisterPickupOnFire();
        Assert.That(E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}")).Verb, Is.EqualTo(DropVerb.Choose), "配对：两条合法");
        FillBothSlots(s);
        var d = E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"));
        Assert.That((d.Ok, d.Verb, d.Short, d.Instant!.Kind), Is.EqualTo((true, DropVerb.Transfer, "移动", InstantKind.Pickup)));
    }

    /// <summary>
    /// S07 D14「同一配对剩两个或以上可见可执行动作时」才出层：登记来源这次给的是不合法动作（随身超 30 公斤，拾取被拒）——只剩原动作一条，照原「投入加工」。
    /// </summary>
    [Test]
    public void D14_RegisteredActionIllegal_NotCounted_SingleOriginal()
    {
        var s = MeatCamp(2);
        RegisterPickupOnFire();
        s.Items.RemoveAll(i => i.Owner == ItemInstance.Carried);
        E.CreateItems(s, "plank", 60, ItemInstance.Carried);   // 起点：三张木板卡 36 公斤
        var d = E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"));
        Assert.That((d.Ok, d.Verb, d.Short), Is.EqualTo((true, DropVerb.PutInFire, "投入加工")));
        Assert.That(d.Choices, Is.Empty);
    }

    // ───────────── 引擎门槛不被登记来源绕过（DropChoice.cs:60／62／64／68） ─────────────

    /// <summary>
    /// S07 D12「通用入口不得绕过……」、D14 先按当前状态过滤：角色死亡时，死板来源交回起点算好的合法拾取也不收，只给原拒绝「角色已死亡」。
    /// 配对：活着时同一死板来源出选择层。
    /// </summary>
    [Test]
    public void D14_Dead_RegisteredNotAsked_PairAlive()
    {
        var s = MeatCamp(2);
        RegisterFixed(E.ResolveDrop(s, Card(Camp, "raw_meat"), T("zone:carried")));
        Assert.That(E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}")).Verb, Is.EqualTo(DropVerb.Choose), "配对：活着");
        s.Progress.Dead = true;   // 起点：本局已结束
        var d = E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"));
        Assert.That((d.Ok, d.Reason), Is.EqualTo((false, "角色已死亡")));
    }

    /// <summary>卡已不在（拖的那组物品已没有）时死板来源不收，只给原拒绝「物品已不在」。</summary>
    [Test]
    public void D14_CardGone_RegisteredNotAsked()
    {
        var s = MeatCamp(2);
        RegisterFixed(E.ResolveDrop(s, Card(Camp, "raw_meat"), T("zone:carried")));
        var d = E.ResolveDrop(s, Card(Camp, "berry_none"), T($"fire:{Camp}"));
        Assert.That((d.Ok, d.Reason), Is.EqualTo((false, "物品已不在")));
    }

    /// <summary>
    /// D14「按当前地点……过滤」：别的地点的物品卡，死板来源不收，只给原拒绝「其他地点的物品不能操作」。
    /// 配对：随身的物品卡（不在地面也合法）同一死板来源出选择层。
    /// </summary>
    [Test]
    public void D14_OtherPlace_RegisteredNotAsked_PairCarriedAsked()
    {
        var s = MeatCamp(2);
        E.CreateItems(s, "raw_meat", 2, ItemInstance.Carried);
        RegisterFixed(E.ResolveDrop(s, Card(Camp, "raw_meat"), T("zone:carried")));
        var carried = E.ResolveDrop(s, Card(ItemInstance.Carried, "raw_meat"), T($"fire:{Camp}"));
        Assert.That((carried.Verb, carried.Choices.Count), Is.EqualTo((DropVerb.Choose, 2)), "配对：随身卡");

        var far = s.Locations.Keys.First(k => k != Camp && k != s.Ground && !k.Contains(':'));
        s.Items.RemoveAll(i => i.ItemId == "stone");
        E.CreateItems(s, "stone", 1, far);
        var d = E.ResolveDrop(s, Card(far, "stone"), T($"fire:{Camp}"));
        Assert.That((d.Ok, d.Reason), Is.EqualTo((false, "其他地点的物品不能操作")));
    }

    /// <summary>
    /// 忙碌表（拖拽与容器案 8，原落点同一张）：行动进行中，死板来源交回的合法拾取同样被挡下，不出层、不给拾取；
    /// 结果是原落点自己的原拒绝（火堆投放在行动中的原句「行动进行中，不能整理物品」，B64b2 前已有、未改）。配对：空闲时出选择层。
    /// </summary>
    [Test]
    public void D14_Busy_RegisteredBlocked_PairIdle()
    {
        var s = MeatCamp(2);
        RegisterFixed(E.ResolveDrop(s, Card(Camp, "raw_meat"), T("zone:carried")));
        Assert.That(E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}")).Verb, Is.EqualTo(DropVerb.Choose), "配对：空闲");
        Start(s, ActionRequest.Wait(30));
        var d = E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"));
        Assert.That((d.Ok, d.Reason), Is.EqualTo((false, "行动进行中，不能整理物品")));
    }

    /// <summary>
    /// S07 D14「若动作失效则终止本次」写该动作自己的原因：拾取在行动进行中又超 30 公斤时，它本身就不合法，原因是负重原句「携带后将超过30公斤…」，
    /// 忙碌表只挡合法动作、不改写不合法动作的原因（与原落点 ResolveDropCore 同一口径）。
    /// </summary>
    [Test]
    public void D14_Busy_IllegalKeepsOwnReason()
    {
        var s = MeatCamp(2);
        RegisterPickupOnFire();
        var pickKey = E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}")).Choices[1].ChoiceKey;
        s.Items.RemoveAll(i => i.Owner == ItemInstance.Carried);
        E.CreateItems(s, "plank", 60, ItemInstance.Carried);
        Start(s, ActionRequest.Wait(30));
        var r = E.ResolveDropChoice(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"), pickKey);
        Assert.That(r.Ok, Is.False);
        Assert.That(r.Reason, Does.StartWith("携带后将超过30公斤"));
    }

    // ───────────── 失效原因只取被选那一项（DropChoice.cs:70／140／141） ─────────────

    /// <summary>
    /// S07 D14「不能自动改为另一项」及 D12 兜底句：两个登记来源（拾取；另一条此刻不合法并带自己的原因），选的是原动作（投入加工），加工位占满后它静默失效——
    /// 拒绝写「物品已变，请重选。」，不拿另一来源的原因。配对：选第二个来源那一项时写它自己的原因。
    /// </summary>
    [Test]
    public void D14_Reason_OnlyFromSelectedOrigin()
    {
        var s = MeatCamp(4);
        RegisterPickupOnFire();
        var blocked = false;
        E.DropActionSources.Add((st, src, head, dst) => dst.Kind != DropTargetKind.FireCard ? Array.Empty<DropIntent>()
            : blocked ? new[] { DropIntent.No("测试来源二不可用") } : new[] { E.ResolveDrop(st, src, T($"zone:{Camp}")) });
        // 起点：第二来源给「同区调整位置」（与原动作、拾取都不同的事务）
        var open = E.ResolveDrop(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"));
        Assert.That(open.Choices, Has.Count.EqualTo(3));
        var putKey = open.Choices[0].ChoiceKey;
        var thirdKey = open.Choices[2].ChoiceKey;
        FillBothSlots(s);
        blocked = true;
        Assert.That(E.ResolveDropChoice(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"), putKey).Reason, Is.EqualTo("物品已变，请重选。"));
        Assert.That(E.ResolveDropChoice(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"), thirdKey).Reason, Is.EqualTo("测试来源二不可用"), "配对");
    }

    /// <summary>不认得的身份（不是本层给出的）一律按失效处理，写「物品已变，请重选。」，不借任何来源的原因、不给任何动作。</summary>
    [Test]
    public void D14_UnknownKey_Stale()
    {
        var s = MeatCamp(2);
        E.DropActionSources.Add((st, src, head, dst) => new[] { DropIntent.No("测试来源不可用") });
        var r = E.ResolveDropChoice(s, Card(Camp, "raw_meat"), T($"fire:{Camp}"), "x");
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "物品已变，请重选。")));
    }

    // ───────────── 事务键（DropChoice.cs:109／110／113／114） ─────────────

    private static DropIntent Inst(InstantRequest r) => new DropIntent { Ok = true, Verb = DropVerb.Transfer, Instant = r };

    /// <summary>
    /// S06 Q606：按组配批的请求提交时按同组实时重配，组首实例不同仍是同一事务（同键）；不同组（物品不同）不是同一事务。
    /// 配对（D14「来源／目标实例」）：不按组的请求，来源实例不同就是不同事务。
    /// </summary>
    [Test]
    public void TxKey_GroupIgnoresHead_InstanceDistinguishes()
    {
        InstantRequest G(int inst, string item) => new InstantRequest { Kind = InstantKind.Pickup, InstanceId = inst, Group = true, GroupOwner = Camp, GroupItemId = item };
        Assert.That(GameEngine.DropTxKey(Inst(G(5, "raw_meat"))), Is.EqualTo(GameEngine.DropTxKey(Inst(G(6, "raw_meat")))));
        Assert.That(GameEngine.DropTxKey(Inst(G(5, "raw_meat"))), Is.Not.EqualTo(GameEngine.DropTxKey(Inst(G(5, "berry")))));
        var a = new InstantRequest { Kind = InstantKind.Pickup, InstanceId = 5 };
        var b = new InstantRequest { Kind = InstantKind.Pickup, InstanceId = 6 };
        Assert.That(GameEngine.DropTxKey(Inst(a)), Is.Not.EqualTo(GameEngine.DropTxKey(Inst(b))));
        Assert.That(GameEngine.DropTxKey(Inst(a)), Is.EqualTo(GameEngine.DropTxKey(Inst(new InstantRequest { Kind = InstantKind.Pickup, InstanceId = 5, Count = 3 }))), "份数不算");
    }

    /// <summary>整组排序时卡片集合不同（含拼接边界）就是不同事务。</summary>
    [Test]
    public void TxKey_CardKeysDistinguish()
    {
        InstantRequest R(params string[] keys) => new InstantRequest { Kind = InstantKind.Reorder, Zone = Camp, CardKeys = keys.ToList() };
        Assert.That(GameEngine.DropTxKey(Inst(R("a", "bc"))), Is.Not.EqualTo(GameEngine.DropTxKey(Inst(R("ab", "c")))));
        Assert.That(GameEngine.DropTxKey(Inst(R("a"))), Is.Not.EqualTo(GameEngine.DropTxKey(Inst(R("b")))));
        Assert.That(GameEngine.DropTxKey(Inst(R("a"))), Is.EqualTo(GameEngine.DropTxKey(Inst(R("a")))));
    }

    /// <summary>行动请求不同（采集不同资源点）是不同事务，同一请求同键；只有配方预览的按配方区分，预览与行动不混同。</summary>
    [Test]
    public void TxKey_ActionAndRecipePreviewDistinguish()
    {
        DropIntent A(string node) => new DropIntent { Ok = true, Verb = DropVerb.PreviewGatherTool, Action = ActionRequest.Gather(node, 7) };
        Assert.That(GameEngine.DropTxKey(A("n1")), Is.Not.EqualTo(GameEngine.DropTxKey(A("n2"))));
        Assert.That(GameEngine.DropTxKey(A("n1")), Is.EqualTo(GameEngine.DropTxKey(A("n1"))));
        DropIntent P(params string[] rs) => new DropIntent { Ok = true, Verb = DropVerb.PreviewRecipe, Recipes = rs.ToList() };
        Assert.That(GameEngine.DropTxKey(P("bandage")), Is.Not.EqualTo(GameEngine.DropTxKey(P("bed"))));
        Assert.That(GameEngine.DropTxKey(P("a", "bc")), Is.Not.EqualTo(GameEngine.DropTxKey(P("ab", "c"))));
        Assert.That(GameEngine.DropTxKey(P("bandage")), Is.Not.EqualTo(GameEngine.DropTxKey(A("n1"))));
        Assert.That(GameEngine.DropTxKey(P("bandage")), Is.Not.EqualTo(GameEngine.DropTxKey(new DropIntent { Ok = true, Verb = DropVerb.PreviewGatherTool, Recipes = new() { "bandage" } })), "动词不同");
    }

    // ───────────── 建成设施名（DropChoice.cs:201） ─────────────

    /// <summary>S07 D25「建成设施」：绳索拖到营地地点卡，唯一已知候选建晾制架——预计产物「晾制架」（S11 晾制架；配方名去「建」）。配对「铺」见 D25_CampCard（床垫）。</summary>
    [Test]
    public void D25_CampCard_BuildFacilityName()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "rope");
        E.CreateItems(s, "rope", 2, ItemInstance.Carried);
        var d = E.ResolveDrop(s, Card(ItemInstance.Carried, "rope"), T($"loc:{s.CurrentLocation}"));
        Assert.That((d.Ok, d.Recipes.Count, d.Products), Is.EqualTo((true, 1, "晾制架")));
    }
}
