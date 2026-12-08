using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B64b2 选择操作窗与预计产物（内核部分）。
/// S07 D14（含 Q1116 A）、S14 D14-01／D14-02／D14-03：同一配对去重后两条及以上可执行动作时先选动作（拖动卡面「选择操作」），只有一条照原流程，
/// 明确的专用热区不出额外一层；提交时只重验选定那一项，失效即拒绝、不改做另一项。按 Q1116 A 游戏里没有这种组合，通用窗用测试登记的两条真实不同动作验证
/// （生肉拖到火堆卡：原「投入加工」＋测试来源「拾取到随身」）。
/// S07 D25、S14 D25-02／D25-03：合法单一动作能通过真实配方明确得出的产物写「预计产物：」清单（多种用「、」，次要缺口按 A），解析只读。
/// </summary>
public class B64b2DropChoiceTests : TestBase
{
    private const string Camp = "camp";

    private static DropSource Card(string owner, string item, int? inst = null) =>
        DropSource.Parse(inst is int n ? $"card:{owner}|{item}|{n}" : $"card:{owner}|{item}")!;

    private DropIntent Drop(GameState s, DropSource src, string target) => E.ResolveDrop(s, src, DropTarget.Parse(target)!);

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>测试来源：物品卡拖到火堆卡面时另给「拾取到随身」（与随身区落点同一真实事务，语义不同于投入加工）。调用次数记在 calls。</summary>
    private int calls;
    private void RegisterPickupOnFire() => E.DropActionSources.Add((s, src, head, dst) =>
    {
        calls++;
        return dst.Kind == DropTargetKind.FireCard ? new[] { E.ResolveDrop(s, src, DropTarget.Parse("zone:carried")!) } : Array.Empty<DropIntent>();
    });

    private GameState MeatCamp(int meat)
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId == "raw_meat");
        E.CreateItems(s, "raw_meat", meat, Camp);
        return s;
    }

    // ───────────── D14 ─────────────

    /// <summary>
    /// S14 D14-01：测试对造出两个合法动作（投入加工、拾取到随身）时，泛化拖入火堆卡＝「选择操作」：两项按原动作名「投入加工」「移动」、默认顺序原动作在前；
    /// 不报预计产物（D25「拖影维持……「选择操作」」）、没有原整句；解析前后存档完全相同（此前无资源或时间变化）。
    /// 配对：没登记测试来源时同一拖法照原「投入加工」（只有一种合法动作不出额外一层）。
    /// </summary>
    [Test]
    public void D14_01_TwoDistinctActions_OpenChoose_NoStateChange_PairSingle()
    {
        var s = MeatCamp(2);
        var single = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((single.Ok, single.Verb, single.Short), Is.EqualTo((true, DropVerb.PutInFire, "投入加工")), "配对：只有一种合法动作");

        RegisterPickupOnFire();
        var before = SaveSerializer.Serialize(s);
        var d = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "打开前不耗时、不扣物、不改归属、不抽随机");
        Assert.That((d.Ok, d.Verb, d.Short, d.Products, d.Label), Is.EqualTo((true, DropVerb.Choose, "选择操作", "", "")));
        Assert.That(d.Choices, Has.Count.EqualTo(2));
        Assert.That(d.Choices.Select(c => c.Short), Is.EqualTo(new[] { "投入加工", "移动" }), "S07 D11 原动作名");
        Assert.That(d.Choices.Select(c => c.Verb), Is.EqualTo(new[] { DropVerb.PutInFire, DropVerb.Transfer }));
        Assert.That(d.Choices.Select(c => c.ChoiceKey).Distinct().Count(), Is.EqualTo(2), "两项身份不同");
    }

    /// <summary>
    /// S14 D14-01「指定专用热区……不出现额外一层」：同样登记了测试来源，拖到明确加工位（fslot）仍直接「投入加工」，测试来源不被询问。
    /// 配对：拖到火堆卡面（泛化）时测试来源被询问并出选择层。
    /// </summary>
    [Test]
    public void D14_01_DedicatedHotZone_NoExtraLayer_PairGenericCard()
    {
        var s = MeatCamp(2);
        RegisterPickupOnFire();
        var hot = Drop(s, Card(Camp, "raw_meat"), $"fslot:0:{Camp}");
        Assert.That((hot.Ok, hot.Verb, hot.Short), Is.EqualTo((true, DropVerb.PutInFire, "投入加工")));
        Assert.That(calls, Is.EqualTo(0), "专用热区不收集其他动作");
        var card = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That(card.Verb, Is.EqualTo(DropVerb.Choose));
        Assert.That(calls, Is.EqualTo(1));
    }

    /// <summary>
    /// S07 D14「两个名字指向同一实际事务时不额外制造选择」：测试来源给出的是同一事务（同一组生肉放进同一座火堆、整卡不指定位）＝去重后只剩一条，照原「投入加工」。
    /// 配对：语义不同的事务（拾取到随身）才出选择层（见 D14_01）。
    /// </summary>
    [Test]
    public void D14_SameTransaction_Deduped_NoChoose()
    {
        var s = MeatCamp(2);
        E.DropActionSources.Add((st, src, head, dst) => new[] { E.ResolveDrop(st, src, DropTarget.Parse($"fireslot:{Camp}")!) });
        var d = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((d.Ok, d.Verb, d.Short), Is.EqualTo((true, DropVerb.PutInFire, "投入加工")));
        Assert.That(d.Choices, Is.Empty);
    }

    /// <summary>
    /// S14 D14-02：选择层打开后让被选动作（投入加工）失效（两个加工位都被别的生肉占满）、另一动作（拾取）仍合法——提交被选动作仍拒绝，
    /// 不改成另一项（返回不合法、没有请求）；该动作此刻是满位静默、没有领域原因，用「物品已变，请重选。」（暂用，D12 原句）。
    /// 配对：同一时刻提交仍合法的那一项（拾取）照原事务返回。
    /// </summary>
    [Test]
    public void D14_02_SelectedInvalid_Rejected_NotSwapped_PairOtherStillValid()
    {
        var s = MeatCamp(4);
        RegisterPickupOnFire();
        var open = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That(open.Choices, Has.Count.EqualTo(2));
        var putKey = open.Choices[0].ChoiceKey;
        var pickKey = open.Choices[1].ChoiceKey;

        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 0)));
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 1)));

        var put = E.ResolveDropChoice(s, Card(Camp, "raw_meat"), DropTarget.Parse($"fire:{Camp}")!, putKey);
        Assert.That((put.Ok, put.Reason, put.Instant, put.Verb), Is.EqualTo((false, "物品已变，请重选。", (InstantRequest?)null, DropVerb.None)), "不自动执行另一项");
        var pick = E.ResolveDropChoice(s, Card(Camp, "raw_meat"), DropTarget.Parse($"fire:{Camp}")!, pickKey);
        Assert.That((pick.Ok, pick.Verb, pick.Instant!.Kind), Is.EqualTo((true, DropVerb.Transfer, InstantKind.Pickup)));
    }

    /// <summary>
    /// S07 D14「若动作失效则终止本次」：被选动作（拾取）因随身将超过 30 公斤失效、它自己有领域原因时，拒绝写该原因（S06 30 公斤硬上限原句「携带后将超过30公斤…」），
    /// 不是兜底句；另一项（投入加工）仍合法也不改做。配对：负重未满时同一项合法。
    /// </summary>
    [Test]
    public void D14_SelectedInvalid_DomainReason_PairValidBefore()
    {
        var s = MeatCamp(2);
        RegisterPickupOnFire();
        var open = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        var pickKey = open.Choices[1].ChoiceKey;
        Assert.That(E.ResolveDropChoice(s, Card(Camp, "raw_meat"), DropTarget.Parse($"fire:{Camp}")!, pickKey).Ok, Is.True, "配对：负重未满");

        s.Items.RemoveAll(i => i.Owner == ItemInstance.Carried);
        E.CreateItems(s, "plank", 60, ItemInstance.Carried);   // 起点：随身三张木板卡共 36 公斤（超过 30 公斤，卡位未满）
        var pick = E.ResolveDropChoice(s, Card(Camp, "raw_meat"), DropTarget.Parse($"fire:{Camp}")!, pickKey);
        Assert.That(pick.Ok, Is.False);
        Assert.That(pick.Reason, Does.StartWith("携带后将超过30公斤"));
        Assert.That(E.ResolveDropChoice(s, Card(Camp, "raw_meat"), DropTarget.Parse($"fire:{Camp}")!, open.Choices[0].ChoiceKey).Ok, Is.True, "另一项仍合法");
    }

    /// <summary>
    /// S14 D14-03（Q1116 A）：现有拖法不改——没有登记来源时，合法木材拖到火堆仍是加燃料；合法生肉拖到架了锅的火堆仍进原加工位（直烤，不弹选择）；
    /// 材料拖材料得到多个配方仍是原配方候选预览（PreviewRecipe，拖影「选择操作」，Q1070 A），不是新的选择层（Verb 不为 Choose）。
    /// </summary>
    [Test]
    public void D14_03_ExistingMappings_Unchanged()
    {
        var s = MeatCamp(1);
        s.Items.RemoveAll(i => i.ItemId == "wood");
        E.CreateItems(s, "wood", 2, Camp);
        var wood = Drop(s, Card(Camp, "wood"), $"fire:{Camp}");
        Assert.That((wood.Ok, wood.Verb), Is.EqualTo((true, DropVerb.AddFuel)));

        var pot = s.Items.First(i => i.ItemId == "pot");
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(pot.InstanceId, 0)));
        var meat = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((meat.Ok, meat.Verb, meat.Instant!.Kind), Is.EqualTo((true, DropVerb.PutInFire, InstantKind.PutInFire)));

        var mats = Cfg.Items.Select(i => i.Id).Where(E.IsRecipeMaterial).ToList();
        var pair = mats.SelectMany(a => mats.Where(b => b != a).Select(b => (a, b))).First(p => E.DropRecipeCandidates(s, new[] { p.a, p.b }, false).Count >= 2);
        s.Items.RemoveAll(i => i.ItemId == pair.a || i.ItemId == pair.b);
        E.CreateItems(s, pair.a, 1, ItemInstance.Carried);
        var target = E.CreateItems(s, pair.b, 1, Camp)[0];
        var many = Drop(s, Card(ItemInstance.Carried, pair.a), $"card:{E.CardKey(target)}");
        Assert.That((many.Ok, many.Verb, many.Short), Is.EqualTo((true, DropVerb.PreviewRecipe, "选择操作")), pair.ToString());
        Assert.That(many.Recipes.Count, Is.GreaterThanOrEqualTo(2));
    }

    // ───────────── D25 ─────────────

    /// <summary>
    /// S14 D25-02（S07 D25 例句）：布料拖到草药卡、唯一已知候选为草药绷带——预计产物「草药绷带」；动作仍是原候选预览（「查看可制作的配方」），
    /// 批数要在面板里选，只列名。解析前后存档（物资、时间、随机状态）完全相同。
    /// </summary>
    [Test]
    public void D25_02_ClothOnHerb_Bandage_ReadOnly()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "cloth" or "herb");
        E.CreateItems(s, "cloth", 2, ItemInstance.Carried);
        var herb = E.CreateItems(s, "herb", 1, Camp)[0];
        var before = SaveSerializer.Serialize(s);
        var d = Drop(s, Card(ItemInstance.Carried, "cloth"), $"card:{E.CardKey(herb)}");
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "预览不搬实物、不推进时间、不抽随机");
        Assert.That((d.Ok, d.Verb, d.Short, d.Products), Is.EqualTo((true, DropVerb.PreviewRecipe, "查看可制作的配方", "草药绷带")));
    }

    /// <summary>
    /// S14 D25-03：同一配对有两种以上实际不同结果——不猜单一产物（候选预览两条以上、D14 选择层都不报产物）；满位等无效目标静默、无产物。
    /// 配对：只有一条候选时报产物（D25_02）。
    /// </summary>
    [Test]
    public void D25_03_MultipleResults_OrInvalid_NoProducts()
    {
        var s = MeatCamp(4);
        var mats = Cfg.Items.Select(i => i.Id).Where(E.IsRecipeMaterial).ToList();
        var pair = mats.SelectMany(a => mats.Where(b => b != a).Select(b => (a, b))).First(p => E.DropRecipeCandidates(s, new[] { p.a, p.b }, false).Count >= 2);
        s.Items.RemoveAll(i => i.ItemId == pair.a || i.ItemId == pair.b);
        E.CreateItems(s, pair.a, 1, ItemInstance.Carried);
        var target = E.CreateItems(s, pair.b, 1, Camp)[0];
        var many = Drop(s, Card(ItemInstance.Carried, pair.a), $"card:{E.CardKey(target)}");
        Assert.That((many.Ok, many.Short, many.Products), Is.EqualTo((true, "选择操作", "")));

        RegisterPickupOnFire();
        var choose = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((choose.Verb, choose.Products), Is.EqualTo((DropVerb.Choose, "")));
        E.DropActionSources.Clear();

        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 0)));
        Ok(E.DoInstant(s, InstantRequest.PutInFireSlot(s.Items.First(i => i.ItemId == "raw_meat" && i.Owner == Camp).InstanceId, 1)));
        var full = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((full.Ok, full.Silent, full.Products), Is.EqualTo((false, true, "")), "满位：静默、不报产物");
    }

    /// <summary>
    /// S07 D25「已确定数量时用原数量格式，数量仍待选择时先列能确定的产物名」：一份生肉拖到火堆空加工位（只能放 1 份）＝「烤肉×1」（S11 生肉直烤得烤肉、原数量格式「{名}×{n}」）；
    /// 三份生肉拖到火堆卡（可按 Shift 选份数）＝只列「烤肉」。
    /// </summary>
    [Test]
    public void D25_Roast_FixedQuantityVsPending()
    {
        var s = MeatCamp(1);
        var one = Drop(s, Card(Camp, "raw_meat"), $"fslot:0:{Camp}");
        Assert.That((one.Ok, one.Quantifiable, one.Products), Is.EqualTo((true, false, "烤肉×1")));

        E.CreateItems(s, "raw_meat", 2, Camp);
        var many = Drop(s, Card(Camp, "raw_meat"), $"fire:{Camp}");
        Assert.That((many.Ok, many.Quantifiable, many.Products), Is.EqualTo((true, true, "烤肉")));
    }

    /// <summary>
    /// S07 D25「最终物品或建成设施」：布料拖到营地地点卡，唯一已知候选为铺床垫——预计产物写建成设施「床垫」（S09 营地设施名）。
    /// 配对：灰工地卡投材料（「投入材料」）不显示建成设施（次要缺口按 A），普通移动、添燃料无产物。
    /// </summary>
    [Test]
    public void D25_CampCard_Facility_PairSiteMoveFuelNone()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "cloth" or "wood" or "fiber");
        E.CreateItems(s, "cloth", 2, ItemInstance.Carried);
        var loc = Drop(s, Card(ItemInstance.Carried, "cloth"), $"loc:{s.CurrentLocation}");
        Assert.That((loc.Ok, loc.Recipes.Count, loc.Products), Is.EqualTo((true, 1, "床垫")));

        E.CreateItems(s, "wood", 6, Camp);
        var site = E.PlaceSite(s, "shelter");
        Ok(site);
        var invest = Drop(s, Card(Camp, "wood"), $"site:{site.ActionId}");
        Assert.That((invest.Ok, invest.Short, invest.Products), Is.EqualTo((true, "投入材料", "")));
        Assert.That(Drop(s, Card(Camp, "wood"), "zone:carried").Products, Is.EqualTo(""));
        Assert.That(Drop(s, Card(Camp, "wood"), $"fire:{Camp}").Products, Is.EqualTo(""));
    }

    /// <summary>
    /// S07 D25「直接投入晾制的原交互仍用 Q1028／Q1029 及实际配方办理」：野果拖到空晾制位，这一位的晾制配方（果干：野果×2→果干×1，S11 晾制表）＝「果干×1」；
    /// 动作与默认份数沿原（「投入野果×2」）。配对：没有可用晾制配方的物品（石块）静默、无产物。
    /// </summary>
    [Test]
    public void D25_Drying_RecipeOutput_PairInvalidSilent()
    {
        var s = New();
        s.GameMinute = At(2, 8, 0);
        s.Skills["cooking"].Level = 5;
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.Owner == ItemInstance.Carried);
        E.CreateItems(s, "wood", 4, s.Ground);
        E.CreateItems(s, "rope", 2, s.Ground);
        Start(s, ActionRequest.Craft("build_drying_rack"));
        Run(s);
        Assert.That(E.DryingRackHere(s), Is.True, "起点：晾制架建成");
        s.Items.RemoveAll(i => i.Owner == s.Ground || i.Owner == ItemInstance.Carried);
        var berry = E.CreateItems(s, "berry", 3, s.Ground)[0];
        var d = Drop(s, Card(berry.Owner, "berry", berry.InstanceId), "dryslot:0");
        Assert.That((d.Ok, d.Short, d.Products), Is.EqualTo((true, "投入野果×2", "果干×1")));
        var stone = E.CreateItems(s, "stone", 1, s.Ground)[0];
        var no = Drop(s, Card(stone.Owner, "stone", stone.InstanceId), "dryslot:0");
        Assert.That((no.Ok, no.Silent, no.Products), Is.EqualTo((false, true, "")));
    }

    /// <summary>次要缺口按 A：一个结果有多种产物时以「、」分隔（S07 D25「按原公开配方顺序列成一份清单」）。拼接字样常量本身。</summary>
    [Test]
    public void D25_Copy_PrefixAndSeparator()
    {
        Assert.That(DropProductCopy.Line("甲" + DropProductCopy.Separator + "乙"), Is.EqualTo("预计产物：甲、乙"));
    }

    /// <summary>
    /// 拖影是浏览器脚本，bUnit 渲染不到（只能断控制器给的 out 字段，见网页 B64b2DropChoiceUiTests）：drag.js 在短动作行 dg-label 之后放 dg-out 行，
    /// 指针在合法落点且有 out 时写出、否则隐藏（S07 D25「离开有效目标就清除预览」、S14 D25 节「沿 D11 动作短词排在实际原卡身份旁」）。
    /// </summary>
    [Test]
    public void D25_DragJs_OutLineWiring()
    {
        var js = SourceText.Web("wwwroot/js/drag.js");
        Assert.That(js, Does.Contain("<div class=\"dg-label\"></div><div class=\"dg-out\" hidden></div>"), "紧接短动作一行");
        Assert.That(js, Does.Contain("var out = h && h.r && h.r.ok && h.r.out ? h.r.out : '';"));
        Assert.That(js, Does.Contain("outLine.textContent = out;"));
        Assert.That(js, Does.Contain("outLine.hidden = !out;"));
    }
}
