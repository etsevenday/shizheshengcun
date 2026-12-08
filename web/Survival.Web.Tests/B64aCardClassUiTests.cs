using AngleSharp.Dom;
using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B64a 物品卡常态两级类别（网页壳）：S06「2026-11-19 D11 物品卡常态显示两级类别」（名称下一行「{大类}·{小类}」，覆盖地面、随身、可查看的柜内和物品槽卡，
/// 以及这些卡的实际展开成员；与名称、数量、品质、新鲜度和交互箭头分别读取，常态可见且与实物一起更新；对象卡和空槽继续显示原对象信息）、
/// A07 D11（逐项映射与运行时状态）、S14 D11-01、02 Q1067 A（只这四处及展开成员；其他物品行不加）。
/// 期望标签都是 A07 表的字面量。起点用内核 CreateItems／Debug* 造，之后渲染组件、点真实按钮。
/// </summary>
public class B64aCardClassUiTests : WebTestBase
{
    private const string Cls = "[data-pt=card-class]";

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static string Text(IElement e) => e.TextContent.Trim();

    private void Clear()
    {
        S.Items.RemoveAll(i => i.Owner == S.Ground || i.IsCarried);
        G.Notify();
    }

    private IRenderedComponent<ItemShelf> Shelf(string owner) =>
        Ctx.RenderComponent<ItemShelf>(p => p.Add(x => x.Owner, owner).Add(x => x.Title, owner == ItemInstance.Carried ? "随身" : "地面"));

    /// <summary>卡上类别行的文字（恰一行）。</summary>
    private static string ClassOf(IElement card)
    {
        var lines = card.QuerySelectorAll(Cls);
        Assert.That(lines, Has.Length.EqualTo(1), "一件实物只显示一条");
        return Text(lines[0]);
    }

    // ───────────── 地面与随身：堆叠卡、单件卡 ─────────────

    /// <summary>
    /// S06 D11：随身野果卡名称下一行「食材·鲜果」（A07）；地面废金属「材料·金属」、布料「材料·布料」、木炭「燃料·固体燃料」（S14 D11-01）。
    /// 类别行在名称行之后、数量行之前，名称「野果」、数量「×3」仍各自一行原样显示（分别读取、不挤掉）。
    /// </summary>
    [Test]
    public void D11_01_StackCards_ClassUnderName_NameQtyKept()
    {
        Clear();
        E.CreateItems(S, "berry", 3, ItemInstance.Carried);
        E.CreateItems(S, "scrap", 2, S.Ground);
        E.CreateItems(S, "cloth", 1, S.Ground);
        E.CreateItems(S, "charcoal", 4, S.Ground);
        G.Notify();

        var carried = Shelf(ItemInstance.Carried);
        var berry = carried.Find("[data-pt=card-berry]");
        Assert.That(ClassOf(berry), Is.EqualTo("食材·鲜果"));
        var info = berry.QuerySelector(".k2-info")!.Children.ToList();
        Assert.That(info.Count, Is.GreaterThanOrEqualTo(3));
        Assert.That(info[0].ClassList.Contains("k2-name-row"), Is.True, "第一行名称");
        Assert.That(info[1].GetAttribute("data-pt"), Is.EqualTo("card-class"), "名称下一行是类别");
        Assert.That(info[2].ClassList.Contains("k2-sub"), Is.True, "其后数量");
        Assert.That((Text(berry.QuerySelector(".k2-name")!), Text(berry.QuerySelector(".k2-sub")!)), Is.EqualTo(("野果", "×3")), "名称、数量原样");
        Assert.That(berry.QuerySelectorAll(".card-arrow"), Has.Length.EqualTo(1), "交互箭头仍在");

        var ground = Shelf(S.Ground);
        Assert.That(ClassOf(ground.Find("[data-pt=card-scrap]")), Is.EqualTo("材料·金属"));
        Assert.That(ClassOf(ground.Find("[data-pt=card-cloth]")), Is.EqualTo("材料·布料"));
        Assert.That(ClassOf(ground.Find("[data-pt=card-charcoal]")), Is.EqualTo("燃料·固体燃料"));
    }

    /// <summary>
    /// S14 D11-01「打开已装水的水瓶仍为「容器·储水」，保留真实水种、毫升数与重量」：瓶装净水 500 毫升——名称「瓶装净水」、第二行「500毫升」照旧，类别「容器·储水」；
    /// 倒空后名称变「空水瓶」，类别不变（A07：空水瓶、瓶装脏水、瓶装净水共用）。
    /// </summary>
    [Test]
    public void D11_01_WaterBottle_ClassKept_NameAndMlKept()
    {
        Clear();
        var b = E.CreateItems(S, "water_bottle", 1, ItemInstance.Carried).Single();
        b.LiquidId = "clean_water";
        b.LiquidMl = 500;
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        var card = cut.Find("[data-pt=card-water_bottle]");
        Assert.That(ClassOf(card), Is.EqualTo("容器·储水"));
        Assert.That((Text(card.QuerySelector(".k2-name")!), Text(card.QuerySelector(".k2-l2")!)), Is.EqualTo(("瓶装净水", "500毫升")));

        b.LiquidId = null;
        b.LiquidMl = 0;
        G.Notify();
        cut.Render();
        card = cut.Find("[data-pt=card-water_bottle]");
        Assert.That(Text(card.QuerySelector(".k2-name")!), Is.EqualTo("空水瓶"), "起点核对：同一件换了状态名");
        Assert.That(ClassOf(card), Is.EqualTo("容器·储水"));
    }

    /// <summary>
    /// A07 D11「腐败转换后读腐败物的「废弃物·腐败物」」：随身生肉卡「食材·生肉」；到期转换（内核 UpdateFlags 的到期事务）后同一实物成了腐败物卡，类别跟着变（「与实物一起更新」）。
    /// </summary>
    [Test]
    public void SpoilConversion_ClassFollowsItem()
    {
        Clear();
        var meat = E.CreateItems(S, "raw_meat", 2, ItemInstance.Carried).Single();
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        Assert.That(ClassOf(cut.Find("[data-pt=card-raw_meat]")), Is.EqualTo("食材·生肉"));

        meat.ExpiresAt = S.GameMinute;   // 只造起点：到期
        E.UpdateFlags(S);
        Assert.That(meat.ItemId, Is.EqualTo(GameEngine.SpoiledMatterId), "起点核对：真实转换已发生");
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=card-raw_meat]"), Is.Empty);
        Assert.That(ClassOf(cut.Find("[data-pt=card-spoiled_matter]")), Is.EqualTo("废弃物·腐败物"));
    }

    /// <summary>A07 D11「识别前后的活性物质共用「特殊物品·活性物质」，公开名与其表现由已鉴定状态决定」：地面未鉴定、已鉴定白色各一张卡，名称不同、类别相同。</summary>
    [Test]
    public void ActiveSubstance_IdentifiedAndNot_SameClass()
    {
        Clear();
        const string sub = "active_substance_white_unidentified";
        E.CreateItems(S, sub, 1, S.Ground, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b64a-a" });
        var known = E.CreateItems(S, sub, 1, S.Ground, false, new ItemSource { WorldEnemyId = 2, BattleId = 10, GrantEventId = "b64a-b" }).Single();
        known.Appraisal = new AppraisalRecord { InstanceId = known.InstanceId, Result = AppraisalRecord.OrdinaryNoEffect };   // 只造起点：已鉴定普通白色
        G.Notify();
        var cards = Shelf(S.Ground).FindAll($"[data-pt=card-{sub}]");
        Assert.That(cards, Has.Count.EqualTo(2), "起点核对：两侧各一张卡");
        Assert.That(cards.Select(c => Text(c.QuerySelector(".k2-name")!)).Distinct().Count(), Is.EqualTo(2), "公开名不同");
        Assert.That(cards.Select(ClassOf), Is.All.EqualTo("特殊物品·活性物质"));
    }

    // ───────────── 实际展开成员 ─────────────

    /// <summary>S06 D11「以及这些卡的实际展开成员」：地面两把石刀收叠时正面一条「工具·切割」；点「展开」后两张成员卡各一条。</summary>
    [Test]
    public void GroundDeck_FrontAndExpandedMembers()
    {
        Clear();
        E.CreateItems(S, "stone_knife", 2, S.Ground);
        G.Notify();
        var cut = Shelf(S.Ground);
        var front = cut.FindAll("[data-pt=card-stone_knife]");
        Assert.That(front, Has.Count.EqualTo(1), "起点核对：默认收叠");
        Assert.That(ClassOf(front[0]), Is.EqualTo("工具·切割"));

        cut.Find("[data-pt=deck-expand]").Click();
        var cards = cut.FindAll("[data-pt=card-stone_knife]");
        Assert.That(cards, Has.Count.EqualTo(2));
        Assert.That(cards.Select(ClassOf), Is.All.EqualTo("工具·切割"));
    }

    /// <summary>可堆叠物的地面牌组（两批野果）：收叠正面与展开后的每一批成员卡都一条「食材·鲜果」。</summary>
    [Test]
    public void GroundStackDeck_FrontAndExpandedMembers()
    {
        Clear();
        E.CreateItems(S, "berry", 2, S.Ground).Single().ExpiresAt = S.GameMinute + 60;    // 起点：临期批
        E.CreateItems(S, "berry", 3, S.Ground).Single().ExpiresAt = S.GameMinute + 900;   // 起点：新鲜批
        G.Notify();
        var cut = Shelf(S.Ground);
        Assert.That(cut.FindAll("[data-pt=card-berry]"), Has.Count.EqualTo(1), "起点核对：默认收叠");
        Assert.That(ClassOf(cut.Find("[data-pt=card-berry]")), Is.EqualTo("食材·鲜果"));

        cut.Find("[data-pt=deck-expand]").Click();
        var cards = cut.FindAll("[data-pt=card-berry]");
        Assert.That(cards, Has.Count.EqualTo(2));
        Assert.That(cards.Select(ClassOf), Is.All.EqualTo("食材·鲜果"));
    }

    // ───────────── 锅卡 ─────────────

    /// <summary>A07「金属锅 `pot`」→「容器·炊具」：随身锅卡名称「金属锅」下一行类别，水量与食材摘要照旧在卡上。</summary>
    [Test]
    public void PotCard_Carried_Class()
    {
        var pot = S.Items.First(i => i.ItemId == "pot");
        Assert.That(pot.Owner, Is.EqualTo(ItemInstance.Carried), "起点核对：开局锅在随身");
        var cut = Shelf(ItemInstance.Carried);
        var card = cut.Find("[data-pt=card-pot]");
        Assert.That(ClassOf(card), Is.EqualTo("容器·炊具"));
        var title = card.QuerySelector(".pc-title")!.Children.ToList();
        Assert.That((title[0].TagName, Text(title[0])), Is.EqualTo(("B", "金属锅")), "名称在前");
        Assert.That(title[1].GetAttribute("data-pt"), Is.EqualTo("card-class"), "名称下一行是类别");
        Assert.That(card.QuerySelectorAll(".pot-fill"), Has.Length.EqualTo(1), "水量摘要照旧");
        Assert.That(card.QuerySelectorAll(".pc-sum"), Has.Length.EqualTo(1), "食材摘要照旧");
    }

    // ───────────── 设施物品槽卡 ─────────────

    /// <summary>
    /// S14 D11-01「加工位卡与库存卡同定义标签相同」：火堆加工位里的生肉卡与随身生肉卡都是「食材·生肉」；加工位卡原「加工位1」仍在。
    /// </summary>
    [Test]
    public void FireSlotCard_SameAsInventoryCard()
    {
        S.Items.RemoveAll(i => i.ItemId == "raw_meat");
        var a = E.CreateItems(S, "raw_meat", 1, S.Ground)[0];
        E.CreateItems(S, "raw_meat", 1, ItemInstance.Carried);
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(a.InstanceId, 0)));
        var inFire = S.Items.Single(i => i.ItemId == "raw_meat" && i.InFacility);
        G.Notify();

        var slotCard = Ctx.RenderComponent<FoodCard>(p => p.Add(c => c.Item, inFire).Add(c => c.Slot, 1));
        var shelfCard = Shelf(ItemInstance.Carried).Find("[data-pt=card-raw_meat]");
        Assert.That(ClassOf(slotCard.Find(".fc-food")), Is.EqualTo("食材·生肉"));
        Assert.That(ClassOf(shelfCard), Is.EqualTo(ClassOf(slotCard.Find(".fc-food"))), "加工位卡与库存卡同定义标签相同");
        Assert.That((Text(slotCard.Find(".pc-name")), Text(slotCard.Find(".pc-text .pc-status"))), Is.EqualTo(("生肉", "加工位1")), "名称与加工位原样");
    }

    /// <summary>火堆中央加工菜单的加工位里也是同一张卡：生肉放在加工位 1，菜单里这一位的卡有「食材·生肉」。</summary>
    [Test]
    public void FireMenu_SlotCard_Class()
    {
        S.Items.RemoveAll(i => i.ItemId == "raw_meat");
        var a = E.CreateItems(S, "raw_meat", 1, S.Ground)[0];
        Ok(E.DoInstant(S, InstantRequest.PutInFireSlot(a.InstanceId, 0)));
        G.OpenFireMenu();
        Assert.That(G.Panel, Is.EqualTo(GameSession.FireMenuPanel), "起点：火堆加工菜单开着");
        var cut = Ctx.RenderComponent<FireMenu>();
        var slot = cut.Find($"#{GameSession.FireMenuSlotId(0)}");
        Assert.That(ClassOf(slot.QuerySelector(".fc-food")!), Is.EqualTo("食材·生肉"));
    }

    /// <summary>锅页里烹饪容器的食材槽卡（与加工位食材卡同一卡面）：锅里一份生块根，槽卡「食材·根茎」；空槽「拖入食材」不画类别（S06 D11 空槽保持原信息）。</summary>
    [Test]
    public void PotPage_FoodSlotCard_Class_EmptySlotNone()
    {
        var pot = S.Items.First(i => i.ItemId == "pot");
        S.Items.RemoveAll(i => i.ItemId == "clean_water" && i.Owner == S.Ground);
        E.DebugGive(S, "clean_water", 10, S.Ground);
        var w = S.Items.First(i => i.ItemId == "clean_water" && i.Owner == S.Ground);
        Ok(E.DoInstant(S, InstantRequest.FillPot(w.InstanceId, pot.InstanceId, 10)));
        Ok(E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId)));
        var r = E.CreateItems(S, "raw_root", 1, S.Ground).First();
        Ok(E.DoInstant(S, InstantRequest.PutFoodInPot(r.InstanceId, pot.InstanceId, 1)));
        G.OpenFireMenu();
        var cut = Ctx.RenderComponent<FireMenu>();
        var potSlot = E.FireSlots(S, S.Ground).FindIndex(x => x != null && E.IsPot(x));
        Assert.That(ClassOf(cut.Find($"#{GameSession.FireMenuSlotId(potSlot)} [data-pt=card-pot]")), Is.EqualTo("容器·炊具"), "加工位上的锅卡");
        cut.Find($"#{GameSession.FireMenuSlotId(potSlot)}").Click();

        var foods = cut.FindAll("[data-pt=pot-food-card]");
        Assert.That(foods, Has.Count.EqualTo(1));
        Assert.That(ClassOf(foods[0]), Is.EqualTo("食材·根茎"));
        var empty = cut.FindAll("[data-pt=pot-food-empty]");
        Assert.That(empty, Has.Count.GreaterThanOrEqualTo(1), "起点核对：有空槽");
        Assert.That(empty.SelectMany(x => x.QuerySelectorAll(Cls)), Is.Empty, "空槽不画类别");
    }

    /// <summary>晾制位逐份物品卡：晾两份野果，两张晾制位卡各一条「食材·鲜果」，原名称与状态行仍在类别行之上。</summary>
    [Test]
    public void DryingSlotCards_Class()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        S.Items.RemoveAll(i => i.ItemId is "berry" or "dried_berries");
        E.CreateItems(S, "berry", 2, ItemInstance.Carried);
        Ok(E.StartDrying(S, "dry_berries"));
        var cut = Ctx.RenderComponent<DryingOverlay>();
        Assert.That(cut.FindAll("[data-pt=fac-item]"), Is.Empty, "起点核对：占用位默认收起（§Q1034）");
        cut.Find("[data-pt=dry-toggle][data-slot='0']").Click();   // 展开这一位
        var cards = cut.FindAll("[data-dry-items='0'] [data-pt=fac-item]");
        Assert.That(cards, Has.Count.EqualTo(2), "起点核对：每份一张卡（§Q1035）");
        Assert.That(cards.Select(ClassOf), Is.All.EqualTo("食材·鲜果"));
        var text = cards[0].QuerySelector(".ir-text")!.Children.ToList();
        Assert.That(text.Select(x => x.GetAttribute("data-pt") ?? x.ClassName), Is.EqualTo(new[] { "ir-line", "card-class" }), "名称（与状态）一行，类别在下一行");
        Assert.That(Text(cards[0].QuerySelector(".ir-name")!), Is.EqualTo("野果"));
    }

    /// <summary>B51c2b §Q925 B（原 Survival.Core.Tests B51c2bWiringTests 读 FacilityItemCard 源码，改 bUnit）：设施物品卡本体是起拖源 card:{owner|itemId|实例}。</summary>
    [Test]
    public void FacilityItemCard_BodyIsDragSource()
    {
        E.DebugBuildAllWorkshops(S);
        S.Skills["cooking"].Level = 5;
        S.Items.RemoveAll(i => i.ItemId is "berry" or "dried_berries");
        E.CreateItems(S, "berry", 2, ItemInstance.Carried);
        Ok(E.StartDrying(S, "dry_berries"));
        var cut = Ctx.RenderComponent<DryingOverlay>();
        cut.Find("[data-pt=dry-toggle][data-slot='0']").Click();   // 展开这一位
        var card = cut.FindAll("[data-pt=fac-item]")[0];
        var it = S.Items.Single(i => i.InstanceId.ToString() == card.GetAttribute("data-inst"));
        Assert.That(it.ItemId, Is.EqualTo("berry"));
        Assert.That(card.ClassList.Contains("fi-card"), Is.True);
        Assert.That(card.GetAttribute("data-drag"), Is.EqualTo($"card:{it.Owner}|berry|{it.InstanceId}"));
    }

    // ───────────── 柜内（02 Q1067 A） ─────────────

    private string Inside()
    {
        S.Progress.Flags.Add("hub_registered");
        Assert.That(E.DebugBuildSafehouse(S), Does.Contain("直接建成"), "起点核对：营地建屋");
        Assert.That(E.EnterSafehouse(S).Ok, Is.True, "起点核对：进屋");
        S.Items.RemoveAll(i => i.IsCarried || i.IsWorn || i.Owner == S.Ground);
        var cab = E.CabinetOwnerOf(S, S.CurrentLocation)!;
        G.OpenPanel("safehouse");
        return cab;
    }

    /// <summary>
    /// 02 Q1067 A：可查看的柜内组行名称下一行类别（野果「食材·鲜果」）；同一面板的随身、屋内地面两列是其他物品行，不加（配对：柜内确有）。
    /// </summary>
    [Test]
    public void Q1067_CabinetRows_Class_CarriedAndFloorColumnsNone()
    {
        var cab = Inside();
        E.CreateItems(S, "berry", 5, cab);
        E.CreateItems(S, "wood", 2, ItemInstance.Carried);
        E.CreateItems(S, "stone", 2, S.Ground);
        G.Notify();
        var cut = Ctx.RenderComponent<SafehouseOverlay>();
        var row = cut.Find("[data-pt=cab-col-cabinet] [data-pt=cab-group][data-item=berry]");
        Assert.That(ClassOf(row), Is.EqualTo("食材·鲜果"));
        Assert.That(Text(row.QuerySelector(".ir-status")!), Is.EqualTo("×5 · 可移5 · 1.00公斤"), "组行原状态照旧（Q716）");
        Assert.That(cut.FindAll("[data-pt=cab-col-carried] [data-pt=cab-group]"), Has.Count.EqualTo(1), "配对：随身区确有组行");
        Assert.That(cut.FindAll("[data-pt=cab-col-floor] [data-pt=cab-group]"), Has.Count.EqualTo(1), "配对：屋内地面区确有组行");
        Assert.That(cut.FindAll($"[data-pt=cab-col-carried] {Cls}"), Is.Empty);
        Assert.That(cut.FindAll($"[data-pt=cab-col-floor] {Cls}"), Is.Empty);
    }

    /// <summary>柜内两把石刀：组行一条「工具·切割」；点「展开」后两个成员行各一条（S06 D11 实际展开成员）。</summary>
    [Test]
    public void Cabinet_ExpandedMembers_Class()
    {
        var cab = Inside();
        E.CreateItems(S, "stone_knife", 2, cab);
        G.Notify();
        var cut = Ctx.RenderComponent<SafehouseOverlay>();
        var row = cut.Find("[data-pt=cab-col-cabinet] [data-pt=cab-group][data-item=stone_knife]");
        Assert.That(row.QuerySelectorAll(Cls), Has.Length.EqualTo(1), "收起时只组行一条");
        row.QuerySelector("[data-pt=deck-expand]")!.Click();
        var members = cut.FindAll("[data-pt=cab-col-cabinet] [data-pt=deck-member]");
        Assert.That(members, Has.Count.EqualTo(2));
        Assert.That(members.Select(ClassOf), Is.All.EqualTo("工具·切割"));
    }

    // ───────────── 空槽 ─────────────

    /// <summary>S06 D11「对象卡和空槽继续显示原对象信息」：随身只有一张卡时四个空位都不画类别；配对：那张物品卡有。</summary>
    [Test]
    public void CarriedEmptySlots_NoClass_ItemCardHas()
    {
        Clear();
        E.CreateItems(S, "wood", 1, ItemInstance.Carried);
        G.Notify();
        var cut = Shelf(ItemInstance.Carried);
        Assert.That(cut.FindAll(".slot-free"), Has.Count.EqualTo(4), "起点核对：四个空位");
        Assert.That(cut.FindAll(Cls), Has.Count.EqualTo(1), "只有物品卡那一条");
        Assert.That(ClassOf(cut.Find("[data-pt=card-wood]")), Is.EqualTo("材料·木料"), "S14 D11-03 木材卡常态分类");
    }
}
