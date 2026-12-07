using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B50b3 锅页食材逐槽单卡（Q851 收尾）：
/// S06／S10「2026-11-16 B50b Q848—Q855」§Q850「烹饪容器内按真实槽位逐张显示食材，同名同批也不叠堆……不造收叠入口」；
/// S14 同批「火堆主层与烹饪容器内容层」§Q851「内容区按本项目原食材槽位排列空槽／单卡」、「容器层返回……先回它原所属火堆主层」；
/// S11「2026-11-19 B51c2a2原批Q1028—Q1030」§Q1028「锅页显示实际食材槽，一槽一张食材卡，同名同批也各自显示」；
/// 逐字稿 B50b 表 Q850「不显示堆叠／展开及牌组张数……空槽沿原空位样式与原合法控件名」；S11 D5「锅食材位用「拖入食材」」。
/// 金属锅食材槽 2 个：S10 2026-11-18 B56 表「金属锅……食材槽仍2个且逐张不可折叠」。
/// 验收：S06／S14 Q850-A01、Q851-A01、Q851-A02。
/// 渲染真实的火堆加工菜单（FireMenu，锅页＝点放着锅的加工位）与选卡浮窗里的锅卡展开内容（PotCard Expanded，无 OnPick）。
/// </summary>
public class B50b3PotSlotUiTests : WebTestBase
{
    /// <summary>金属锅食材槽数（S10 B56 表「食材槽仍2个」）。</summary>
    private const int PotSlots = 2;

    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private void Fire(int fuel)
    {
        var fac = E.FacOf(S, S.Ground)!;
        fac.FireLit = true;
        fac.FuelMinutes = fuel;
    }

    /// <summary>只造起点：开局那口锅装净水，按需放上火堆。</summary>
    private ItemInstance Pot(bool onFire)
    {
        var pot = S.Items.First(i => i.ItemId == "pot");
        S.Items.RemoveAll(i => i.ItemId == "clean_water" && i.Owner == S.Ground);
        E.DebugGive(S, "clean_water", 10, S.Ground);
        var w = S.Items.First(i => i.ItemId == "clean_water" && i.Owner == S.Ground);
        Ok(E.DoInstant(S, InstantRequest.FillPot(w.InstanceId, pot.InstanceId, 10)));
        if (onFire) Ok(E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId)));
        return pot;
    }

    /// <summary>只造起点：同一批 n 份生块根一次放进锅（同名同批）。</summary>
    private void RootsInPot(ItemInstance pot, int n)
    {
        var r = E.CreateItems(S, "raw_root", n, S.Ground).First();
        Ok(E.DoInstant(S, InstantRequest.PutFoodInPot(r.InstanceId, pot.InstanceId, n)));
    }

    /// <summary>打开火堆加工菜单并点放着锅的加工位，进入锅页。</summary>
    private IRenderedComponent<FireMenu> PotPage()
    {
        G.OpenFireMenu();
        Assert.That(G.Panel, Is.EqualTo(GameSession.FireMenuPanel), "起点：火堆加工菜单开着");
        var cut = Ctx.RenderComponent<FireMenu>();
        var potSlot = E.FireSlots(S, S.Ground).FindIndex(x => x != null && E.IsPot(x));
        Assert.That(potSlot, Is.GreaterThanOrEqualTo(0), "起点：锅在加工位上");
        cut.Find($"#{GameSession.FireMenuSlotId(potSlot)}").Click();
        Assert.That(cut.FindAll(".fm-obj .pot-pop-detail"), Has.Count.EqualTo(1), "已进入锅页（锅的展开内容）");
        return cut;
    }

    /// <summary>
    /// Q850-A01：锅内同批两份各占真实槽，各有真实进度和卡；没有收叠入口。
    /// 两张卡各写「生块根」（不叠成「生块根×2」），各绑一个真实实例，各有自己的受热进度；两槽都占，空位为 0；占槽「食材 2/2」。
    /// </summary>
    [Test]
    public void Q850_A01_SameBatchTwo_TwoCards_NotStacked()
    {
        var pot = Pot(onFire: true);
        RootsInPot(pot, 2);
        Fire(180);
        var foods = E.PotFood(S, pot.InstanceId);
        Assert.That(foods, Has.Count.EqualTo(2), "起点：同批两份是锅里两个实例");
        var cut = PotPage();

        var cards = cut.FindAll(".fm-obj [data-pt=pot-food-card]");
        Assert.That(cards, Has.Count.EqualTo(2), "Q850-A01：两份各一张卡");
        Assert.That(cards.Select(c => c.QuerySelector(".pc-name")!.TextContent), Is.EqualTo(new[] { "生块根", "生块根" }), "各写真实食材名，不合成「生块根×2」");
        Assert.That(cards.Select(c => c.GetAttribute("data-inst")), Is.EqualTo(foods.Select(f => f.InstanceId.ToString())), "每张卡绑这口锅里的一个真实实例，按槽序");
        Assert.That(cards.Select(c => c.QuerySelectorAll(".heat-track").Length), Is.EqualTo(new[] { 1, 1 }), "各有自己的受热进度");
        Assert.That(cards.Select(c => c.GetAttribute("data-peek")),
            Is.EqualTo(foods.Select(f => Peek.Sel(SelectionKind.Tool, f.ItemId, f.Owner, f.InstanceId))), "悬停热区仍按各自实例（B42）");
        Assert.That(cut.FindAll(".fm-obj [data-pt=pot-food-empty]"), Is.Empty, "两槽都占：没有空位");
        Assert.That(cut.Find(".fm-obj [data-pt=pot-food-count]").TextContent, Is.EqualTo($"食材 2/{PotSlots}"), "占槽沿原「食材 {n}/{m}」");
        Assert.That(cut.Find(".fm-obj .pc-foods").TextContent, Does.Not.Contain("×2"), "不写牌组张数");
    }

    /// <summary>
    /// Q851「内容区按原食材槽位排列空槽／单卡」、逐字稿 Q850「空槽沿原空位样式与原合法控件名」：空锅两个空位，各写「拖入食材」；
    /// 放进一份后一张卡＋一个空位（与上一条两槽都占时没有空位配对）。
    /// </summary>
    [Test]
    public void Q851_EmptySlots_OnePerFreeSlot()
    {
        var pot = Pot(onFire: true);
        Fire(180);
        var cut = PotPage();
        var empties = cut.FindAll(".fm-obj [data-pt=pot-food-empty]");
        Assert.That(empties, Has.Count.EqualTo(PotSlots), "空锅：每个食材槽一个空位");
        Assert.That(empties.Select(x => x.TextContent.Trim()), Is.EqualTo(new[] { "拖入食材", "拖入食材" }), "S11 D5 锅食材位「拖入食材」");
        Assert.That(cut.FindAll(".fm-obj [data-pt=pot-food-card]"), Is.Empty);
        Assert.That(cut.Find(".fm-obj [data-pt=pot-food-count]").TextContent, Is.EqualTo($"食材 0/{PotSlots}"));

        RootsInPot(pot, 1);
        G.Notify();
        cut.Render();
        Assert.That(cut.FindAll(".fm-obj [data-pt=pot-food-card]"), Has.Count.EqualTo(1), "占了一槽：一张卡");
        Assert.That(cut.FindAll(".fm-obj [data-pt=pot-food-empty]"), Has.Count.EqualTo(1), "剩一槽：一个空位");
        Assert.That(cut.Find(".fm-obj [data-pt=pot-food-count]").TextContent, Is.EqualTo($"食材 1/{PotSlots}"));
    }

    /// <summary>
    /// Q851-A02「查看或切换具体锅只显示该ID……各槽卡」＋原逐张操作保留：点第二张卡只选第二份（进它的内容层），
    /// 「返回」退回锅页（S14「容器层返回……逐层」），点第二张卡的 ▼ 只把第二份取到随身，第一份留在锅里、那一槽变回空位。
    /// </summary>
    [Test]
    public void Q851_A02_CardPicksThatFood_BackToPot_ArrowTakesOnlyThat()
    {
        var pot = Pot(onFire: true);
        RootsInPot(pot, 2);
        Fire(180);
        var foods = E.PotFood(S, pot.InstanceId);
        var (first, second) = (foods[0], foods[1]);
        var cut = PotPage();

        var cards = cut.FindAll(".fm-obj [data-pt=pot-food-card]");
        Assert.That(cards, Has.Count.EqualTo(2), "起点：两张卡");
        cards[1].Click();
        Assert.That(G.FireMenu!.Inner?.InstanceId, Is.EqualTo(second.InstanceId), "点第二张卡＝选第二份（不是第一份、不是整锅）");

        G.FireMenuBack();
        cut.Render();
        Assert.That(G.FireMenu!.Inner, Is.Null, "返回先退到锅页");
        Assert.That(cut.FindAll(".fm-obj [data-pt=pot-food-card]"), Has.Count.EqualTo(2), "锅页两张卡仍在");

        cut.FindAll(".fm-obj [data-pt=pot-food-card]")[1].QuerySelector("[data-pt=pot-food-take]")!.Click();
        Assert.That(second.Owner, Is.EqualTo(ItemInstance.Carried), "第二张卡的 ▼：第二份到随身");
        Assert.That(first.Owner, Is.EqualTo(ItemInstance.ContainerOwner(pot.InstanceId)), "第一份仍在锅里");
        cut.Render();
        var left = cut.FindAll(".fm-obj [data-pt=pot-food-card]");
        Assert.That(left.Select(c => c.GetAttribute("data-inst")), Is.EqualTo(new[] { first.InstanceId.ToString() }), "只剩第一份的卡");
        Assert.That(cut.FindAll(".fm-obj [data-pt=pot-food-empty]"), Has.Count.EqualTo(1), "取走的那槽变回空位");
    }

    /// <summary>
    /// 选卡浮窗（地面锅点开，PotCard Expanded、无 OnPick）同样逐槽单卡：两份两张、点卡全局选中那一份；
    /// 「等这一项」只在火堆加工菜单锅页（B66 S11 D7），浮窗里没有——与锅页每张卡都有配对。
    /// </summary>
    [Test]
    public void CardPop_SameSlotCards_WaitOneOnlyInFireMenu()
    {
        var pot = Pot(onFire: true);
        RootsInPot(pot, 2);
        Fire(180);
        var foods = E.PotFood(S, pot.InstanceId);

        var pop = Ctx.RenderComponent<PotCard>(p => p.Add(x => x.Pot, pot).Add(x => x.Expanded, true));
        var cards = pop.FindAll("[data-pt=pot-food-card]");
        Assert.That(cards, Has.Count.EqualTo(2), "浮窗里也是一份一张");
        Assert.That(pop.FindAll("[data-pt=pot-food-card] [data-pt=cook-one-btn]"), Is.Empty, "浮窗里不给「等这一项」");
        cards[1].Click();
        Assert.That((G.Selected.Kind, G.Selected.InstanceId), Is.EqualTo((SelectionKind.Tool, (int?)foods[1].InstanceId)), "点卡选中那一份");

        var menu = PotPage();
        Assert.That(menu.FindAll(".fm-obj [data-pt=pot-food-card]").Select(c => c.QuerySelectorAll("[data-pt=cook-one-btn]").Length),
            Is.EqualTo(new[] { 1, 1 }), "配对：锅页每张卡都有「等这一项」");
    }
}
