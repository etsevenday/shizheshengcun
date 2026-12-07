using Newtonsoft.Json.Linq;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B62 变异测试补测（基线 fb12b4ac..8b08182d，存活／无覆盖逐条处理表见开发记录「B62 工地自动填充与来源概况」B62.10「变异测试」）。
/// 期望字面量均注明出处（S09 D2／D26／D45、S14 D2／D26／D45 验收句、02 Q1051／Q1115／Q1134、B57 合同 Q986／Q987、拖拽与容器案合堆规则、
/// 配置 data/config.v0.6.json：木材 stackMax 20；遮蔽棚 木材4 植物纤维4；野外火堆 石块4 木材2）。
/// 起点只用 CreateItems／直接造堆，结论都走真实的自动填充、拖放解析与即时提交入口。
/// </summary>
[TestFixture]
public class B62MutationGapTests : TestBase
{
    private const string Lin = "npc_lin_zhao";
    private static string Bag => ItemInstance.CarriedOwner(Lin);
    private static readonly JObject Q935 = SourceText.Contract("b35a1-secondary-q932-q937-construction.json");
    private static readonly JObject Q982 = SourceText.Contract("b57-q982-q990-construction-ui.json");

    /// <summary>S09 D2 原句。</summary>
    private const string Changed = "物品已变，请重选。";

    private static string Invested(string list) => ((string)Q935["copy"]!["invested"]!).Replace("{物品清单}", list);

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static int Sum(GameState s, string itemId, string owner) => s.Items.Where(i => i.ItemId == itemId && i.Owner == owner).Sum(i => i.Count);

    private static int[] Stacks(GameState s, string itemId, string owner) =>
        s.Items.Where(i => i.ItemId == itemId && i.Owner == owner).OrderBy(i => i.InstanceId).Select(i => i.Count).ToArray();

    private GameState Camp()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
        return s;
    }

    private GameState Field()
    {
        var s = New();
        E.DebugTeleport(s, "field");
        s.WorldEnemies.RemoveAll(w => w.LocationId == "field");
        s.Items.RemoveAll(i => i.ItemId is "stone" or "wood");
        return s;
    }

    /// <summary>林昭同行（招募前置同 B62SiteFillTests／B35a2b 样板）。</summary>
    private void WithLin(GameState s)
    {
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        Assert.That(E.CompanionSuppliers(s), Is.EqualTo(new[] { Lin }), "起点：林昭同行");
        s.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
    }

    private int Place(GameState s, string recipeId)
    {
        var r = E.PlaceSite(s, recipeId);
        Ok(r);
        return r.ActionId!.Value;
    }

    private string[] Lines(GameState s, int site) => E.SiteViewHere(s, site)!.Materials.Select(m => m.Line).ToArray();

    private static ItemInstance Pile(GameState s, string item, string owner, int count, int? expires = null)
    {
        var i = new ItemInstance { InstanceId = s.NextInstanceId++, ItemId = item, Count = count, Owner = owner, ExpiresAt = expires };
        s.Items.Add(i);
        return i;
    }

    private static DropSource Card(string owner, string item) => DropSource.Parse($"card:{owner}|{item}")!;
    private static DropTarget Slot(int site, string item) => DropTarget.Parse(GameEngine.SiteSlotDropKey(site, item))!;

    private static void AssertSilent(DropIntent d, string what) =>
        Assert.That((d.Ok, d.Silent, d.Reason), Is.EqualTo((false, true, "")), what + "：静默（无高亮、无转移、无提示）");

    // ───────────── 计划：缺口与只补缺口（SiteFill.cs:88／91／98／101） ─────────────

    /// <summary>
    /// S09 D2「目标量＝缺口与合法可投量的较小者」：遮蔽棚已手投木材1、植物纤维4（投满），地面木材6——计划只取木材 3（缺口 4−1），
    /// 已投满的植物纤维不进计划；投后「木材 4/4」，地面余 2，结果「已投入木材×3。」。
    /// </summary>
    [Test]
    public void D2_PlanUsesRemainingShortfall_AfterManualInvest()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 6, s.Ground);
        E.CreateItems(s, "fiber", 4, s.Ground);
        var site = Place(s, "shelter");
        Ok(E.InvestSite(s, site, "wood", 1));
        Ok(E.InvestSite(s, site, "fiber", 4));

        var plan = E.SiteAutoFillPlan(s, site);
        Assert.That(plan.Select(t => (t.ItemId, t.Group, t.Count)), Is.EqualTo(new[] { ("wood", SiteFillGroup.Ground, 3) }), "缺口 4−已投 1＝3；纤维已满不进计划");
        Ok(E.AutoFillSite(s, site));
        Assert.That(Lines(s, site), Is.EqualTo(new[] { "木材 4/4", "植物纤维 4/4" }));
        Assert.That(Sum(s, "wood", s.Ground), Is.EqualTo(2));
        Assert.That(s.Log[^1].Text, Is.EqualTo(Invested("木材×3")));
    }

    /// <summary>
    /// S09 D2「每项先本人随身、再当前区地面，最后合格同伴」＋「只补缺口」、S14 D45-01「同伴最后补」：木材缺 4，本人随身恰好 4——
    /// 计划只有随身那一笔（地面与林昭的都不列、也不出 0 份的空笔）；投后地面 3、林昭 2 原样。
    /// </summary>
    [Test]
    public void D2_OwnCarriedCoversGap_GroundAndCompanionUntouched()
    {
        var s = Camp();
        WithLin(s);
        E.CreateItems(s, "wood", 4, ItemInstance.Carried);
        E.CreateItems(s, "wood", 3, s.Ground);
        E.CreateItems(s, "wood", 2, Bag);
        var site = Place(s, "shelter");

        var plan = E.SiteAutoFillPlan(s, site);
        Assert.That(plan.Select(t => (t.ItemId, t.Group, t.Count)), Is.EqualTo(new[] { ("wood", SiteFillGroup.Carried, 4) }), "缺口补满后不再列地面、同伴");
        Ok(E.AutoFillSite(s, site));
        Assert.That(Lines(s, site)[0], Is.EqualTo("木材 4/4"));
        Assert.That((Sum(s, "wood", ItemInstance.Carried), Sum(s, "wood", s.Ground), Sum(s, "wood", Bag)), Is.EqualTo((0, 3, 2)));
    }

    /// <summary>
    /// S09 D45＋D2「只补缺口」：野外火堆木材缺 2，只有林昭有木材、分两批（早到期 1 份、晚到期 3 份，Q1016／Q596 到期升序）——
    /// 计划取早批 1、晚批 1，合计正好 2；投后「木材 2/2」，林昭余 2。
    /// </summary>
    [Test]
    public void D45_CompanionTwoBatches_CappedAtShortfall()
    {
        var s = Field();
        WithLin(s);
        var early = Pile(s, "wood", Bag, 1, expires: s.GameMinute + 5000);
        var late = Pile(s, "wood", Bag, 3, expires: s.GameMinute + 9000);
        var site = Place(s, "wild_fixed_fire");

        var plan = E.SiteAutoFillPlan(s, site).Where(t => t.ItemId == "wood").ToList();
        Assert.That(plan.Select(t => (t.InstanceId, t.Group, t.Count)),
            Is.EqualTo(new[] { (early.InstanceId, SiteFillGroup.Companion, 1), (late.InstanceId, SiteFillGroup.Companion, 1) }));
        Ok(E.AutoFillSite(s, site));
        Assert.That(Lines(s, site)[1], Is.EqualTo("木材 2/2"));
        Assert.That(Sum(s, "wood", Bag), Is.EqualTo(2));
    }

    // ───────────── 计划签名（SiteFill.cs:108） ─────────────

    /// <summary>
    /// S09 D2「绑定计划已失效」：计划签名逐笔记实例与份数，不同的计划签名必须不同（份数 1／23 与 12／3 拼在一起不能撞成同一串）。
    /// 真实情形：点击时地面那堆 3 份，提交前只剩 2 份（笔数不变、份数变了）——整笔拒「物品已变，请重选。」，什么都不投。
    /// </summary>
    [Test]
    public void D2_PlanKey_DistinguishesInstanceAndCount()
    {
        var a = new[] { new SiteFillTake { ItemId = "wood", InstanceId = 5, Count = 1 }, new SiteFillTake { ItemId = "wood", InstanceId = 23, Count = 2 } };
        var b = new[] { new SiteFillTake { ItemId = "wood", InstanceId = 5, Count = 12 }, new SiteFillTake { ItemId = "wood", InstanceId = 3, Count = 2 } };
        Assert.That(GameEngine.SiteAutoFillKey(a), Is.Not.EqualTo(GameEngine.SiteAutoFillKey(b)), "不同计划签名不同");
        Assert.That(GameEngine.SiteAutoFillKey(a), Is.EqualTo(GameEngine.SiteAutoFillKey(a.Select(t => new SiteFillTake { ItemId = t.ItemId, InstanceId = t.InstanceId, Count = t.Count }))), "配对：同一计划签名相同");

        var s = Camp();
        var pile = Pile(s, "wood", s.Ground, 3);
        var site = Place(s, "shelter");
        var key = E.SiteAutoFillKeyNow(s, site);
        pile.Count = 2;
        Assert.That(E.SiteAutoFillPlan(s, site).Count, Is.EqualTo(1), "起点核对：笔数没变");
        Assert.That(E.AutoFillSite(s, site, key).Reason, Is.EqualTo(Changed));
        Assert.That(Lines(s, site)[0], Is.EqualTo("木材 0/4"));
        Ok(E.AutoFillSite(s, site, E.SiteAutoFillKeyNow(s, site)));
        Assert.That(Lines(s, site)[0], Is.EqualTo("木材 2/4"), "配对：按新签名照投");
    }

    // ───────────── 材料来源（SiteFill.cs:138） ─────────────

    /// <summary>S09 D26「每种材料一个卡片槽」的来源概况：配方不需要的物品（遮蔽棚不要石块）没有来源概况；配对：本工地材料有。</summary>
    [Test]
    public void D26_SourceOf_NonMaterial_Null()
    {
        var s = Camp();
        E.CreateItems(s, "stone", 2, s.Ground);
        var site = Place(s, "shelter");
        Assert.That(E.SiteSourceOf(s, site, "stone"), Is.Null);
        Assert.That(E.SiteSourceOf(s, site, "wood")!.ShortText, Is.EqualTo("还缺4"));
    }

    // ───────────── 搬入：原批次、合堆、卡片顺序（SiteFill.cs:172／173／177／178／181） ─────────────

    /// <summary>S09 D2「保原批次」：整堆投入时同一实例进工地（不拆出新实例、不在地面留 0 份空堆）。</summary>
    [Test]
    public void D2_WholeStack_SameInstanceMovesIntoSite()
    {
        var s = Camp();
        var pile = E.CreateItems(s, "wood", 4, s.Ground).Single();
        var site = Place(s, "shelter");
        Ok(E.AutoFillSite(s, site));
        var inSite = s.Items.Where(i => i.ItemId == "wood" && i.Owner == ItemInstance.SiteOwner("camp", site)).ToList();
        Assert.That(inSite.Select(i => (i.InstanceId, i.Count)), Is.EqualTo(new[] { (pile.InstanceId, 4) }));
        Assert.That(s.Items.Any(i => i.ItemId == "wood" && i.Owner == s.Ground), Is.False, "地面不留空堆");
    }

    /// <summary>
    /// 拖拽与容器案合堆规则（同物品同到期合堆，超过堆叠上限 20 才分新堆；木材 stackMax 20）：随身木材2＋地面木材22（20＋2 两堆）自动填充遮蔽棚——
    /// 取随身 2、地面 2；工地里两份来源合成一堆 4；地面余 20 重排成一堆 20。
    /// </summary>
    [Test]
    public void D2_SiteAndSourceZonesRestacked()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 2, ItemInstance.Carried);
        E.CreateItems(s, "wood", 22, s.Ground);
        Assert.That(Stacks(s, "wood", s.Ground), Is.EqualTo(new[] { 20, 2 }), "起点：地面两堆");
        var site = Place(s, "shelter");
        Ok(E.AutoFillSite(s, site));
        Assert.That(Stacks(s, "wood", ItemInstance.SiteOwner("camp", site)), Is.EqualTo(new[] { 4 }), "工地里合成一堆");
        Assert.That(Stacks(s, "wood", s.Ground), Is.EqualTo(new[] { 20 }), "来源区重排合堆");
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(0));
    }

    /// <summary>
    /// 拖拽与容器案 2「有手工顺序的区：去掉已不存在的卡，新卡按配置顺序追加在尾部」：随身木材卡被手工排在最前，自动填充把随身木材全投进工地后，
    /// 存下的手工顺序里不再有这张卡；之后再得到木材，木材卡排在尾部。
    /// </summary>
    [Test]
    public void D2_AutoFill_PrunesSavedCardOrder()
    {
        var s = Camp();
        var wood = E.CreateItems(s, "wood", 2, ItemInstance.Carried).Single();
        E.CreateItems(s, "stone", 1, ItemInstance.Carried);
        var key = E.CardKey(wood);
        var order = E.OrderedCards(s, ItemInstance.Carried);
        order.Remove(key);
        order.Insert(0, key);
        s.Layout[ItemInstance.Carried] = order;
        Assert.That(order.Count, Is.GreaterThanOrEqualTo(2), "起点：随身至少两张卡");
        var site = Place(s, "shelter");

        Ok(E.AutoFillSite(s, site));
        Assert.That(s.Layout[ItemInstance.Carried], Has.No.Member(key), "已不存在的卡从手工顺序里去掉");
        E.CreateItems(s, "wood", 1, ItemInstance.Carried);
        Assert.That(E.OrderedCards(s, ItemInstance.Carried)[^1], Is.EqualTo(key), "重新得到的木材卡追加在尾部");
    }

    // ───────────── 拖到材料槽（SiteFill.cs:199／201／202／213／214、Drop.cs:90） ─────────────

    /// <summary>S14 D26-03「普通松手直接投 min(本槽缺口, 所拖来源可投)」：火堆木材已投 1（缺口 1），随身 2 份拖入——默认与上限都是 1；投后「木材 2/2」、随身余 1。</summary>
    [Test]
    public void D26_03_PartiallyFilledSlot_DefaultIsRemainingShortfall()
    {
        var s = Field();
        E.CreateItems(s, "wood", 3, ItemInstance.Carried);
        var site = Place(s, "wild_fixed_fire");
        Ok(E.InvestSite(s, site, "wood", 1));
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(2), "起点核对");

        var i = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(site, "wood"));
        Assert.That((i.Ok, i.DefaultQuantity, i.MaxQuantity), Is.EqualTo((true, 1, 1)));
        Ok(E.DoInstant(s, i.Instant!));
        Assert.That(Lines(s, site)[1], Is.EqualTo("木材 2/2"));
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(1));
    }

    /// <summary>
    /// Q1115 A「所拖来源可投」按卡算（Q606 可堆叠卡按同组）：随身一张木材卡下有两批各 1 份（到期不同），拖到火堆缺 2 的木材槽——默认 2（两批合计），
    /// 请求挂同组；投后「木材 2/2」、随身无木材。
    /// </summary>
    [Test]
    public void Q1115_SlotDrop_CardGroupSumsBatches()
    {
        var s = Field();
        Pile(s, "wood", ItemInstance.Carried, 1, expires: s.GameMinute + 5000);
        Pile(s, "wood", ItemInstance.Carried, 1, expires: s.GameMinute + 9000);
        var site = Place(s, "wild_fixed_fire");

        var i = E.ResolveDrop(s, Card(ItemInstance.Carried, "wood"), Slot(site, "wood"));
        Assert.That((i.Ok, i.DefaultQuantity, i.MaxQuantity, i.Instant!.Group), Is.EqualTo((true, 2, 2, true)));
        Ok(E.DoInstant(s, i.Instant));
        Assert.That(Lines(s, site)[1], Is.EqualTo("木材 2/2"));
        Assert.That(Sum(s, "wood", ItemInstance.Carried), Is.EqualTo(0));
    }

    /// <summary>
    /// SiteSlotQuiet 文档与 B62 次要 ⑦（Q1175 按 A）：落点对应的工地不在当前区（或落点键里的工地号不是数字）静默；
    /// 锅里的东西（锅内来源）拖到材料槽静默。配对：同一槽接受当前地面的木材卡。
    /// </summary>
    [Test]
    public void SlotDrop_MissingSite_And_PotChild_Silent()
    {
        var s = New();
        E.DebugGive(s, "clean_water", 10, "camp");   // B61a1 起点：新局开局净水改为两瓶瓶装净水（S15 D6），本用例测水卡路径，补回原开局 10 份净水卡（水卡本批暂留，交互不变）
        s.Items.RemoveAll(i => i.ItemId is "wood" or "fiber" or "stone");
        E.CreateItems(s, "wood", 2, s.Ground);
        var site = Place(s, "shelter");

        AssertSilent(E.ResolveDrop(s, Card(s.Ground, "wood"), Slot(9999, "wood")), "工地不在");
        AssertSilent(E.ResolveDrop(s, Card(s.Ground, "wood"), DropTarget.Parse("sitemat:abc:wood")!), "工地号不是数字");

        var pot = s.Items.First(i => i.ItemId == "pot");
        Ok(E.DoInstant(s, InstantRequest.FillPot(First(s, "clean_water", "camp").InstanceId, pot.InstanceId, 1)));
        var child = E.PotContents(s, pot.InstanceId).Single();
        AssertSilent(E.ResolveDrop(s, DropSource.Parse($"potchild:{child.InstanceId}")!, Slot(site, "wood")), "锅里的东西");

        Assert.That(E.ResolveDrop(s, Card(s.Ground, "wood"), Slot(site, "wood")).Ok, Is.True, "配对：地面木材拖到对的空槽合法");
    }

    /// <summary>落点键 sitemat:{工地ID}:{物品ID}（S09 D26）：工地号缺省的键无效（解析为 null）。</summary>
    [Test]
    public void SlotKey_EmptySiteId_Null()
    {
        Assert.That(DropTarget.Parse("sitemat::wood"), Is.Null);
        Assert.That(DropTarget.Parse("sitemat:7:wood")!.Id, Is.EqualTo("7"), "配对");
    }

    // ───────────── 提交时已满：只有材料槽请求静默（Sites.cs:406） ─────────────

    /// <summary>
    /// B62 只让绑定材料槽的请求在提交时“格满”静默（S14 D26-03 末句）；不绑槽的旧投料请求（B57 灰工地卡／投入材料路径）提交时已满仍照 Q986「已满」报因。
    /// 配对：同样已满，绑定木材槽的请求原因为空。
    /// </summary>
    [Test]
    public void SubmitWhenFull_OnlySlotBoundRequestQuiet()
    {
        var s = Camp();
        E.CreateItems(s, "wood", 6, s.Ground);
        var site = Place(s, "shelter");
        Ok(E.InvestSite(s, site, "wood", 4));
        var head = First(s, "wood", "camp").InstanceId;

        var card = E.DoInstant(s, InstantRequest.SiteInvest(head, site, 1));
        Assert.That((card.Ok, card.Reason), Is.EqualTo((false, (string)Q982["materialDisabledReasons"]!["full"]!)), "不绑槽：Q986「已满」");

        var slot = InstantRequest.SiteInvest(head, site, 1);
        slot.ExpectItemId = "wood";
        var quiet = E.DoInstant(s, slot);
        Assert.That((quiet.Ok, quiet.Reason), Is.EqualTo((false, "")), "绑槽：静默");
        Assert.That(Sum(s, "wood", s.Ground), Is.EqualTo(2), "都不扣");
    }
}
