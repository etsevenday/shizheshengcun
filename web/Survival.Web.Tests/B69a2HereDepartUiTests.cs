using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B69a2 当前地点卡方位出发（网页壳）。规则：S02 §D4「在当前地点卡上为每条已揭示、已开通的实际相邻出边提供「{方向} · {地点名}」……点可立即出发的方位入口，
/// 按原相邻移动请求直接开始一段……系统另有强制确认、真实风险提示……先开原相邻移动确认，再由玩家明确出发」「悬停／聚焦时右栏继续显示估计耗时、到达及警示」
/// 「受行动……限制的已开通边按现有原因禁用」「相邻卡浮窗和区域地图「出发」继续是原入口」与系统说明句；B69a Q1077 A；B69a2 Q1242 C、Q1243 A；S14 D4-01…D4-04；
/// 02 Q1081 暂用 A（帮助句只接在「移动」条目原句后）。地名按 A08；camp→field 在正右、基础 15 分钟（map-v3）；白天 06:00—18:00（S01）；水分提醒线 20、体力 4（S12）。
/// 起点用内核 Debug* 造；之后点组件里真实的按钮。
/// </summary>
public class B69a2HereDepartUiTests : WebTestBase
{
    private const string FieldLabel = "右 · 农野荒地";   // S02 §D4「{方向} · {地点名}」；方向短名 S14 §16；地名 A08
    private const string HelpLine = "在当前地点卡点方位，可沿已开通的路线前往相邻地点。需要确认风险时先看预览。";   // S02 §D4 原句

    private static AngleSharp.Dom.IElement FieldBtn(IRenderedFragment cut) => cut.Find("[data-pt=here-dir][data-target=field]");

    private static string[] Risks(IRenderedFragment cut) => cut.FindAll(".apop.travel .apop-risk").Select(x => x.TextContent.Trim()).ToArray();

    /// <summary>点方位按钮后：原移动确认窗开在按钮旁、人没动、没耗时、没建行动（关闭留在原地）。</summary>
    private void AssertConfirmOpen(IRenderedFragment cut, int minute)
    {
        Assert.That(G.Pop, Is.EqualTo(new GameSession.PopContext("travel", "field", "here-dir-field")), "打开原 travel 确认窗，锚在方位按钮");
        Assert.That((S.CurrentLocation, S.GameMinute, S.Main), Is.EqualTo(("camp", minute, (ActionState?)null)), "确认前不出发");
        Assert.That(cut.Find(".apop.travel .apop-title b").TextContent, Is.EqualTo("前往农野荒地"), "原确认窗标题");
        Assert.That(cut.Find(".apop.travel .apop-go").TextContent, Does.StartWith("确认移动"));
    }

    // ───────────── 按钮（D4） ─────────────

    /// <summary>D4：当前地点卡上每个已开通相邻目的地一枚，文字「右 · 农野荒地」；相邻卡「前往 ▸」仍在（原入口）。</summary>
    [Test]
    public void HereCard_DirectionButtons()
    {
        var cut = Ctx.RenderComponent<GameScreen>();
        var btns = cut.FindAll(".map-card[data-pt=here-card] [data-pt=here-dir]");
        Assert.That(btns.Count, Is.EqualTo(E.HereDepartures(S).Count), "每条已开通出边一枚");
        Assert.That(btns.Select(b => b.GetAttribute("data-target")), Is.EqualTo(E.AdjacentUnlocked(S).Select(x => x.Other("camp")).Distinct()), "沿出边顺序");
        var f = FieldBtn(cut);
        Assert.That(f.TextContent.Trim(), Is.EqualTo(FieldLabel));
        Assert.That(f.HasAttribute("disabled"), Is.False);
        Assert.That(cut.FindAll("#loc-field .oc-btn").Select(x => x.TextContent.Trim()), Is.EqualTo(new[] { "前往 ▸" }), "相邻卡原入口照旧");
    }

    /// <summary>D4「受行动限制……按现有原因禁用」：有行动在做时按钮置灰并写原「行动进行中」；配对空闲可点见上。</summary>
    [Test]
    public void HereCard_Busy_DisabledWithReason()
    {
        Assert.That(E.Start(S, ActionRequest.Wait(30).WithRequestId("busy")).Ok, Is.True);
        G.Notify();
        var cut = Ctx.RenderComponent<GameScreen>();
        var f = FieldBtn(cut);
        Assert.That(f.HasAttribute("disabled"), Is.True);
        Assert.That(f.QuerySelector("small")!.TextContent, Is.EqualTo("行动进行中"));
    }

    /// <summary>D4「悬停／聚焦时右栏继续显示估计耗时、到达及警示」：悬停方位按钮，右栏预测读与原确认窗同一移动请求，标题沿原「前往农野荒地」；只读。</summary>
    [Test]
    public void Hover_RightRailSameTravelPreview()
    {
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        FieldBtn(cut).TriggerEvent("onmouseenter", new MouseEventArgs());
        Assert.That((G.HoverPreview?.Type, G.HoverPreview?.TargetId, G.HoverTitle), Is.EqualTo(((ActionType?)ActionType.Travel, (string?)"field", "前往农野荒地")));
        Assert.That((S.CurrentLocation, S.GameMinute, S.Main, G.Pop), Is.EqualTo(("camp", minute, (ActionState?)null, (GameSession.PopContext?)null)), "悬停不出发、不开窗");
    }

    // ───────────── 直接出发（D4-01） ─────────────

    /// <summary>D4-01：白天无提醒——单击直接走一段，不开确认窗，到达农野荒地，耗时为原移动 15 分钟。</summary>
    [Test]
    public async Task D4_01_Click_DirectGo()
    {
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        Assert.That(G.Pop, Is.Null, "不开确认窗");
        Assert.That((S.CurrentLocation, S.GameMinute - minute), Is.EqualTo(("field", 15)));
    }

    /// <summary>D4-04：只有普通阈值提醒（水分 20.5 途中到 20）——单击直接开始，到线按原机制暂停，人仍在出发地。</summary>
    [Test]
    public async Task D4_04_ThresholdOnly_DirectGo_Pauses()
    {
        E.DebugSetStats(S, 20, 80, 20.5, 18, 90, 60);
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        Assert.That(G.Pop, Is.Null, "不开确认窗");
        Assert.That(S.Main, Is.Not.Null, "已开始移动");
        Assert.That((S.Main!.Type, S.Main.Status, S.Main.PauseReason, S.CurrentLocation), Is.EqualTo((ActionType.Travel, ActionStatus.Paused, PauseReason.StatAlert, "camp")), "到线暂停");
    }

    // ───────────── 先开原确认（D4-03、D4-04、Q1077） ─────────────

    /// <summary>
    /// D4-03 ①／B69a 验收：17:55 出发预告入夜倍率变化——开原确认窗，原提醒「预计18:00起工作倍率变为×1.5…」与「☾ 到达时已入夜」照原样显示；
    /// 「取消」收窗、人仍在原地；再点按钮、点「确认移动」才出发并到达。
    /// </summary>
    [Test]
    public async Task D4_03_NightFactor_Confirm_CancelStays_ConfirmGoes()
    {
        S.GameMinute = 17 * 60 + 55;
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        AssertConfirmOpen(cut, minute);
        var risks = Risks(cut);
        Assert.That(risks, Has.Some.StartsWith("预计18:00起工作倍率变为×1.5"));
        Assert.That(risks, Has.Member("☾ 到达时已入夜"));
        Assert.That(G.Selected, Is.EqualTo(new Selection { Kind = SelectionKind.Entrance, Id = "field" }).Using<Selection>((a, b) => a.Kind == b.Kind && a.Id == b.Id), "同相邻卡「前往」：选中这条路线");

        cut.Find(".apop.travel .apop-cancel").Click();
        Assert.That(G.Pop, Is.Null);
        Assert.That((S.CurrentLocation, S.GameMinute, S.Main), Is.EqualTo(("camp", minute, (ActionState?)null)), "取消留在原地");

        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        await cut.Find(".apop.travel .apop-go").ClickAsync(new MouseEventArgs());
        Assert.That(S.CurrentLocation, Is.EqualTo("field"), "确认移动才出发");
    }

    /// <summary>D4-03 ②：白天体力 4.1、途中低体力倍率变化——开原确认窗（原提醒「…工作倍率变为×1.25…」）。</summary>
    [Test]
    public async Task D4_03_LowEnergyFactor_Confirm()
    {
        E.DebugSetStats(S, 20, 80, 80, 4.1, 90, 60);
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        AssertConfirmOpen(cut, minute);
        Assert.That(Risks(cut), Has.Some.Contains("工作倍率变为×1.25"));
        Assert.That(Risks(cut), Has.None.EqualTo("☾ 到达时已入夜"), "白天到达");
    }

    /// <summary>D4-03 ③：22:00 已是夜间、只报「到达时已入夜」——仍开原确认窗；关闭（×）留在原地。</summary>
    [Test]
    public async Task D4_03_AlreadyNight_Confirm_CloseStays()
    {
        S.GameMinute = 22 * 60;
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        AssertConfirmOpen(cut, minute);
        Assert.That(Risks(cut), Is.EqualTo(new[] { "☾ 到达时已入夜" }), "只有这一行提醒");
        cut.Find(".apop.travel .apop-x").Click();
        Assert.That((G.Pop, S.CurrentLocation, S.Main), Is.EqualTo(((GameSession.PopContext?)null, "camp", (ActionState?)null)));
    }

    /// <summary>D4-04：普通阈值提醒与尸变风险同时出现——只开一个原确认窗，两条提醒都在里面；取消时仍在原地。</summary>
    [Test]
    public async Task D4_04_ThresholdPlusVirus_OneConfirm()
    {
        E.DebugSetStats(S, 20, 80, 20.5, 18, 90, 60);
        E.DebugSetVirus(S, 99.9);
        S.Body.Immunity = 0;
        var minute = S.GameMinute;
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        AssertConfirmOpen(cut, minute);
        Assert.That(cut.FindAll(".apop.travel"), Has.Count.EqualTo(1), "合用一个原确认窗");
        var risks = Risks(cut);
        Assert.That(risks, Has.Member("途中水分将越过提醒阈值，行动会暂停"));
        Assert.That(risks, Has.Some.StartsWith("按当前已知状态推算，若本次行动继续推进，你的病毒量预计在计划结束前或结束时达到尸变上限。"));
        cut.Find(".apop.travel .apop-cancel").Click();
        Assert.That((S.CurrentLocation, S.Main), Is.EqualTo(("camp", (ActionState?)null)));
    }

    // ───────────── 提交重验与入口 ─────────────

    /// <summary>D4「到提交时重验真实起点、该边」：拿着营地时的按钮数据、人已在荒地——什么都不做（不开窗、不出发、不回执）；配对当前按钮照常。</summary>
    [Test]
    public async Task StaleRequest_DoesNothing()
    {
        var old = E.HereDepartures(S).Single(d => d.Target == "field");
        E.DebugTeleport(S, "field");
        var minute = S.GameMinute;
        await G.HereDepart(old);
        Assert.That((G.Pop, S.Main, S.CurrentLocation, S.GameMinute, G.Notice), Is.EqualTo(((GameSession.PopContext?)null, (ActionState?)null, "field", minute, (string?)null)));
        var back = E.HereDepartures(S).Single(d => d.Target == "camp");
        await G.HereDepart(back);
        Assert.That(S.CurrentLocation, Is.EqualTo("camp"), "配对：当前按钮照常走");
    }

    /// <summary>D4 与 S14 D4：点方位按钮不当成点卡面（不选中当前地点、不开探索预估）。</summary>
    [Test]
    public async Task Click_DoesNotSelectHereCard()
    {
        S.GameMinute = 22 * 60;
        var cut = Ctx.RenderComponent<GameScreen>();
        await FieldBtn(cut).ClickAsync(new MouseEventArgs());
        Assert.That(G.Selected.Kind, Is.Not.EqualTo(SelectionKind.Location));
        Assert.That(G.Selected.Kind, Is.EqualTo(SelectionKind.Entrance), "配对：点到的是方位按钮（选中路线）");
    }

    // ───────────── 系统说明（S02 §D4、Q1081 暂用 A） ─────────────

    /// <summary>Q1081 A：帮助句只接在「地图、探索与资源 → 移动」原第一段末尾；「分层地图」等别处不加。</summary>
    [Test]
    public void Help_TravelEntryOnly()
    {
        G.OpenTopPanel("help");
        var cut = Ctx.RenderComponent<HelpOverlay>();
        cut.Find("[data-pt=help-topic][data-topic=map]").Click();
        cut.Find("[data-pt=help-entry][data-entry=travel]").Click();
        var paras = cut.FindAll(".help-article p").Select(p => p.TextContent).ToArray();
        Assert.That(paras.Length, Is.EqualTo(3), "条目段数不变");
        Assert.That(paras[0], Is.EqualTo("一次只能沿一条已知路线走到相邻地点，没有自动寻路。点相邻地图卡在浮窗里确认移动；在区域地图上，先选相邻地点，在路线区点“出发”。" + HelpLine));
        var others = HelpCatalog.Topics.SelectMany(t => t.Entries.Select(en => (t.Id, en))).Where(x => x.en.Id != "travel")
            .SelectMany(x => x.en.Paragraphs(E, S)).Where(p => p.Contains(HelpLine)).ToList();
        Assert.That(others, Is.Empty, "只加在移动条目");
    }
}
