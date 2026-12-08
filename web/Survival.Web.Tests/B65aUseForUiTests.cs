using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B65a「用于…」目标选择器（网页壳）：S07 D12（含 B65 Q1071 B、Q1117 B 段与 B65 验收）、S14 D12-02／D12-03／D12-04、S12 Q1117、Q1118 A、Q1072 A。
/// 真实渲染卡下操作窗（CardActions，主界面选卡盘不带 Sel）与「用于…」层（UseForPicker）、食饮盘（FeedPop），点真实按钮，断玩家看到的文字与提交后的真实状态。
/// 期望文字：入口与标题「用于…」（S07 D12 逐字、Q1072 A），行「{短动作} · {目标名}」（Q1072 A；短动作 S07 D11／Q1068），
/// 「喂食 · {姓名}」「用药 · {姓名}」与「{姓名}：」前缀（派活给定暂用），失效句「物品已变，请重选。」（S07 D12）。
/// </summary>
public class B65aUseForUiTests : WebTestBase
{
    private const string Lin = "npc_lin_zhao";
    private const string Carried = ItemInstance.Carried;
    private string Here => S.Ground;

    private int Count(string item, string owner) => S.Items.Where(i => i.ItemId == item && i.Owner == owner).Sum(i => i.Count);

    private void Clean()
    {
        S.Items.RemoveAll(i => i.ItemId is "wood" or "lighter" or "bandage" or "cooked_meat" or "stone" or "water_bottle" or "pot" or "ration_canteen" or "raw_meat");
        S.Layout.Clear();
        G.Notify();
    }

    private void WithLin()
    {
        S.Progress.Flags.Add("hub_registered");
        S.Progress.Flags.Add("church_route_record");
        S.Progress.Flags.Add("academy_safety_record");
        E.DebugRecruit(S, Lin);
        foreach (var a in S.Actors.Values) { a.Stats.Satiety = 50; a.Stats.Hydration = 50; a.Stats.Morale = 50; }
        G.Notify();
    }

    private void SelectGroup(string owner, string item) => G.Select(new Selection { Kind = SelectionKind.ItemGroup, Id = item, Owner = owner });

    private IRenderedComponent<CardActions> Actions() => Ctx.RenderComponent<CardActions>();

    private static string[] Rows(IRenderedComponent<UseForPicker> cut) =>
        cut.FindAll("[data-pt=use-for-opt] .dc-name").Select(e => e.TextContent.Trim()).ToArray();

    private static void ClickRow(IRenderedComponent<UseForPicker> cut, string text) =>
        cut.FindAll("[data-pt=use-for-opt]").Single(b => b.QuerySelector(".dc-name")!.TextContent.Trim() == text).Click();

    /// <summary>
    /// S14 D12-03（Q1118 A）：随身 3 份木材，卡下「用于…」→ 层标题「用于…」、行里有「添燃料 · 火堆」，打开与浏览存档不变、Esc 归这一层；
    /// 点这一行按原默认量投入 1 份（木材 3→2、燃料 +60 分钟，S09 木材每份 60 分钟），层关闭。
    /// </summary>
    [Test]
    public void D12_03_WoodToFire_DefaultOne()
    {
        Clean();
        E.CreateItems(S, "wood", 3, Carried);
        var fac = E.FireAt(S, Here)!.Fac;
        fac.FuelMinutes = 0;
        SelectGroup(Carried, "wood");
        var acts = Actions();
        var before = SaveSerializer.Serialize(S);
        Assert.That(acts.Find("[data-pt=use-for]").TextContent.Trim(), Is.EqualTo("用于…"));
        acts.Find("[data-pt=use-for]").Click();
        var cut = Ctx.RenderComponent<UseForPicker>();
        Assert.That(cut.Find("[data-pt=use-for-layer] .dq-head").TextContent, Is.EqualTo("用于…"));
        Assert.That(Rows(cut), Does.Contain("添燃料 · 火堆"));
        Assert.That(Rows(cut), Has.None.Contain("移动").And.None.Contain("合堆"), "普通移动不进「用于…」");
        Assert.That(G.EscOwner, Is.EqualTo(EscOwner.UseFor));
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "打开、浏览不执行");

        ClickRow(cut, "添燃料 · 火堆");
        Assert.That(Count("wood", Carried), Is.EqualTo(2), "按原默认量投入 1 份");
        Assert.That(fac.FuelMinutes, Is.EqualTo(60));
        Assert.That(G.PendingUseFor, Is.Null, "选中后层关闭");
    }

    /// <summary>S07 D12「打开清单、浏览和取消均不执行动作」：「取消」与窗上 Esc 都只关层、存档不变，回到原卡下操作窗（选中仍在）。</summary>
    [Test]
    public void D12_CancelAndEsc_NoAction()
    {
        Clean();
        E.CreateItems(S, "wood", 3, Carried);
        SelectGroup(Carried, "wood");
        var before = SaveSerializer.Serialize(S);
        Actions().Find("[data-pt=use-for]").Click();
        var cut = Ctx.RenderComponent<UseForPicker>();
        cut.Find("[data-pt=use-for-cancel]").Click();
        Assert.That(G.PendingUseFor, Is.Null);
        Actions().Find("[data-pt=use-for]").Click();
        cut.Render();
        cut.Find("[data-pt=use-for-layer]").KeyDown(new KeyboardEventArgs { Key = "Tab" });
        Assert.That(G.PendingUseFor, Is.Not.Null, "配对：别的键不关");
        cut.Find("[data-pt=use-for-layer]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.That(G.PendingUseFor, Is.Null);
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "什么都没执行");
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.ItemGroup), "回到原卡下操作窗");
    }

    /// <summary>
    /// 没有任何候选时隐藏「用于…」（派活给定口径）：没有同行者时随身一份抗生素没有卡对卡用途、也没有可用药的队友——卡下没有这个按钮。配对：木材有添燃料时有。
    /// S14 D12-02：能喝水的瓶卡照原有饮水操作，不出现「移到…」。
    /// </summary>
    [Test]
    public void D12_02_NoCandidates_Hidden_NoMoveTo()
    {
        Clean();
        S.Items.RemoveAll(i => i.ItemId == "antibiotics");
        var ab = E.CreateItems(S, "antibiotics", 1, Carried).Single();
        SelectGroup(Carried, "antibiotics");
        Assert.That(E.UseForOptions(S, DropSource.Parse($"card:{Carried}|antibiotics")!, ab.InstanceId), Is.Empty, "起点：抗生素此刻没有候选");
        Assert.That(Actions().FindAll("[data-pt=use-for]"), Is.Empty);
        E.CreateItems(S, "wood", 1, Carried);
        SelectGroup(Carried, "wood");
        Assert.That(Actions().FindAll("[data-pt=use-for]").Count, Is.EqualTo(1), "配对：有候选才显示");

        var b = E.CreateItems(S, "water_bottle", 1, Carried).Single();
        b.LiquidId = "clean_water";
        b.LiquidMl = 500;
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = b.ItemId, Owner = b.Owner, InstanceId = b.InstanceId });
        var acts = Actions();
        Assert.That(acts.Markup, Does.Not.Contain("移到…"));
        Assert.That(acts.FindAll("[data-drink-entry]").Count, Is.EqualTo(1), "原喝水操作仍在（B61a1 饮水入口）");
    }

    /// <summary>
    /// S07 D12 B65「喂食、喂水沿已有流程……选人打开预估，确认后才实际执行」：林昭同行，随身烤肉「用于…」有「喂食 · 林昭」；点了打开原食饮盘，同行者已选林昭、来源为这一份，
    /// 盘里出预计变化，此前存档不变；确认后林昭吃掉 1 份。
    /// </summary>
    [Test]
    public void B65_Feed_OpensOriginalFeedPop_Preselected()
    {
        Clean();
        WithLin();
        E.CreateItems(S, "cooked_meat", 2, Carried);
        SelectGroup(Carried, "cooked_meat");
        var before = SaveSerializer.Serialize(S);
        Actions().Find("[data-pt=use-for]").Click();
        var cut = Ctx.RenderComponent<UseForPicker>();
        Assert.That(Rows(cut), Does.Contain("喂食 · 林昭"));
        ClickRow(cut, "喂食 · 林昭");
        Assert.That(G.PendingUseFor, Is.Null);
        Assert.That(G.FeedPending, Is.Not.Null, "打开原食饮盘");
        Assert.That(G.FeedPending!.Draft.TargetActorId, Is.EqualTo(Lin), "同行者已选林昭");
        var pop = Ctx.RenderComponent<FeedPop>();
        var confirm = pop.Find("[data-feed-confirm]");
        Assert.That(confirm.HasAttribute("disabled"), Is.False, "来源已是这一份，可确认");
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "确认前不执行");
        var satBefore = S.Actors[Lin].Stats.Satiety;
        confirm.Click();
        Assert.That(Count("cooked_meat", Carried), Is.EqualTo(1));
        Assert.That(S.Actors[Lin].Stats.Satiety, Is.GreaterThan(satBefore), "林昭吃了");
    }

    /// <summary>
    /// S14 D12-04：林昭出血，草药绷带「用于…」→「用药 · 林昭」→ 本层换成预估页：标题「用药 · 林昭」，效果以「止血」开头、写 5 分钟，确认按钮「给林昭使用1份草药绷带·5分钟」（暂用）；
    /// 「取消」药、时间与状态均不变；再进来确认后用 1 份、林昭止血。
    /// </summary>
    [Test]
    public void D12_04_Medicine_PreviewThenConfirm()
    {
        Clean();
        WithLin();
        var lin = S.Actors[Lin];
        lin.Body.BleedTriggers = 3;
        lin.Body.BleedDamage = 0.4;
        E.CreateItems(S, "bandage", 2, Carried);
        SelectGroup(Carried, "bandage");
        var before = SaveSerializer.Serialize(S);
        Actions().Find("[data-pt=use-for]").Click();
        var cut = Ctx.RenderComponent<UseForPicker>();
        Assert.That(Rows(cut), Does.Contain("用药 · 林昭"));
        ClickRow(cut, "用药 · 林昭");
        Assert.That(cut.Find("[data-pt=med-on-title]").TextContent, Is.EqualTo("用药 · 林昭"));
        Assert.That(cut.Find("[data-pt=med-on-effect]").TextContent, Does.StartWith("止血").And.EndWith(" · 5分钟"));
        Assert.That(cut.Find("[data-pt=med-on-confirm]").TextContent.Trim(), Is.EqualTo("给林昭使用1份草药绷带·5分钟"));
        cut.Find("[data-pt=use-for-cancel]").Click();
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "取消：药、时间、状态均不变");

        Actions().Find("[data-pt=use-for]").Click();
        cut.Render();
        ClickRow(cut, "用药 · 林昭");
        cut.Find("[data-pt=med-on-confirm]").Click();
        Assert.That(Count("bandage", Carried), Is.EqualTo(1), "用 1 份");
        Assert.That(lin.Body.BleedTriggers, Is.EqualTo(0), "林昭止血");
        Assert.That(G.PendingUseFor, Is.Null);
    }

    /// <summary>
    /// S14 D12-04「队友失效时重验拒绝」：预估页开着时林昭止血且健康满（用药已无效），页上写「林昭：健康已满且没有出血，包扎没有效果」、确认不可点，点也不扣药。
    /// </summary>
    [Test]
    public void D12_04_Medicine_InvalidAfterOpen_ConfirmBlocked()
    {
        Clean();
        WithLin();
        var lin = S.Actors[Lin];
        lin.Body.BleedTriggers = 3;
        lin.Body.BleedDamage = 0.4;
        E.CreateItems(S, "bandage", 1, Carried);
        SelectGroup(Carried, "bandage");
        Actions().Find("[data-pt=use-for]").Click();
        var cut = Ctx.RenderComponent<UseForPicker>();
        ClickRow(cut, "用药 · 林昭");
        Assert.That(cut.FindAll("[data-pt=med-on-why]"), Is.Empty, "配对：有效时没有原因行");
        lin.Body.BleedTriggers = 0;
        lin.Body.BleedDamage = 0;
        lin.Stats.Health = lin.Stats.HealthMax;
        G.Notify();
        cut.Render();
        Assert.That(cut.Find("[data-pt=med-on-why]").TextContent, Is.EqualTo("林昭：健康已满且没有出血，包扎没有效果"));
        Assert.That(cut.Find("[data-pt=med-on-confirm]").HasAttribute("disabled"), Is.True);
        var before = SaveSerializer.Serialize(S);
        _ = G.ConfirmMedicineOn();
        Assert.That(SaveSerializer.Serialize(S), Is.EqualTo(before), "不扣药、不耗时");
    }

    /// <summary>S07 D12：打开后目标失效（火堆燃料满）再点「添燃料 · 火堆」——拒绝并在右栏反馈写原燃料容量原因，木材不动、不改做别的。</summary>
    [Test]
    public void D12_StaleRow_NoticeReason_NothingMoved()
    {
        Clean();
        E.CreateItems(S, "wood", 3, Carried);
        var fac = E.FireAt(S, Here)!.Fac;
        fac.FuelMinutes = 0;
        SelectGroup(Carried, "wood");
        Actions().Find("[data-pt=use-for]").Click();
        var cut = Ctx.RenderComponent<UseForPicker>();
        fac.FuelMinutes = E.FuelCapOf(fac);
        ClickRow(cut, "添燃料 · 火堆");
        Assert.That(G.Notice, Does.StartWith("至少需要60分钟空余容量（燃料上限"), "原燃料容量拒绝句（S09 木材每份 60 分钟）");
        Assert.That(Count("wood", Carried), Is.EqualTo(3), "木材不动");
        Assert.That(G.PendingUseFor, Is.Null);
    }

    /// <summary>S07 D12「通用入口不得绕过……子层遮罩」：层开着时 D5 空槽短句门槛为否（与拖放数量框、「选择操作」层同等对待），关后恢复。</summary>
    [Test]
    public void D12_LayerOpen_SlotHintHidden()
    {
        Clean();
        E.CreateItems(S, "wood", 3, Carried);
        SelectGroup(Carried, "wood");
        Assert.That(G.SlotHintLayer(true), Is.True, "配对：层没开");
        Actions().Find("[data-pt=use-for]").Click();
        Assert.That(G.SlotHintLayer(true), Is.False);
        G.CancelUseFor();
        Assert.That(G.SlotHintLayer(true), Is.True);
    }

    /// <summary>开发入口「B65a 用于…试用」：林昭同行并出血；随身绷带 2、烤肉 2、木材 3、打火器 1、两只水瓶（一只 500 毫升净水）；绷带卡「用于…」有「用药 · 林昭」。再点不重复招募。</summary>
    [Test]
    public void DevKit_SetsUpRows()
    {
        Clean();
        E.DebugUseForKit(S);
        E.DebugUseForKit(S);
        Assert.That(S.Party.Count(x => x == Lin), Is.EqualTo(1), "再点不重复招募");
        Assert.That(S.Actors[Lin].Body.BleedTriggers, Is.GreaterThan(0), "林昭出血");
        Assert.That(Count("bandage", Carried), Is.EqualTo(4));
        var band = S.Items.First(i => i.ItemId == "bandage" && i.Owner == Carried);
        Assert.That(E.UseForOptions(S, DropSource.Parse($"card:{Carried}|bandage")!, band.InstanceId).Select(o => o.Text), Does.Contain("用药 · 林昭"));
        Assert.That(E.UseForOptions(S, DropSource.Parse($"card:{Carried}|wood")!, null).Select(o => o.Text), Does.Contain("添燃料 · 火堆"));
    }
}
