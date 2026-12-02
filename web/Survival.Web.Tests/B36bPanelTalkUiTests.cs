using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B36b 岗位事项盘内「交谈」（S14「2026-11-16 B36」Q818 A：与人物卡同一次原交谈事务、0 分钟，受阻沿 Q317 原句、会接委托时沿 Q312 原预告；
/// 原事项盘保留、对白覆盖其上，读完回同一盘并按真实状态刷新，不第二次接取／交谈；B36B-Q957-03「导航不重复问候／办理」）。
/// 期望值出处：GameEngine.CityBusyText「当前行动未结束，暂时无法办理。」（Q317，B38bN02TemplateTests 已核）、TalkOfferPreviewText「这次交谈会接取「{任务名}」。」（Q312）；
/// 罗铮 npc_luo_zheng（h03_workshop）名下有可接委托（B39aQ317Tests 同起点）。
/// </summary>
public class B36bPanelTalkUiTests : WebTestBase
{
    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    private IRenderedComponent<CityServiceOverlay> Panel(string loc, string npc)
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, loc);
        AckAll();
        G.OpenCityServices(npc);
        Assert.That(G.Panel, Is.EqualTo("city"), "起点：事项盘打开");
        return Ctx.RenderComponent<CityServiceOverlay>();
    }

    /// <summary>
    /// Q818：鉴定所陶岑首次交谈——盘内点「交谈」出对白、0 分钟、事项盘不收起；读完对白盘仍在、问候已记；问候只记一次。
    /// </summary>
    [Test]
    public void Q818_TalkInPanel_KeepsPanel_ReturnsAfterDialogue()
    {
        var cut = Panel("h05_appraisal", "npc_tao_cen");
        Assert.That(S.City.Greeted.Contains("npc_tao_cen"), Is.False, "起点：还没问候过");
        var minute = S.GameMinute;
        var btn = cut.Find("[data-pt=post-talk]");
        Assert.That(btn.TextContent, Is.EqualTo("交谈"));
        btn.Click();
        Assert.That((G.DialogueLocked, G.Panel), Is.EqualTo((true, "city")), "对白盖在盘上，盘不收起");
        Assert.That(S.GameMinute, Is.EqualTo(minute), "0 分钟");
        AckAll();
        Assert.That((G.DialogueLocked, G.Panel, G.CityNpcId), Is.EqualTo((false, "city", "npc_tao_cen")), "读完回到同一事项盘");
        Assert.That(S.City.Greeted.Contains("npc_tao_cen"), Is.True);
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=post-duty]").Count, Is.EqualTo(1), "盘按真实状态重绘");
        Assert.That(S.GameMinute, Is.EqualTo(minute));
    }

    /// <summary>配对（次要细节 9 A：只改交谈）：人物卡「交谈」（G.TalkNpc）照旧在出对白时收起浏览面板。</summary>
    [Test]
    public void Pair_CardTalk_StillClosesPanel()
    {
        Panel("h05_appraisal", "npc_tao_cen");
        G.TalkNpc("npc_tao_cen");
        Assert.That((G.DialogueLocked, G.Panel), Is.EqualTo((true, (string?)null)));
    }

    /// <summary>
    /// Q818／Q312：这次交谈会接取委托时，盘内「交谈」旁显示与人物卡同一预告；交谈只接取一次——读完后同一委托已接、预告换成内核当下的选择（不再是这项），
    /// 再点交谈不再接取这项（状态不变）。
    /// </summary>
    [Test]
    public void Q818_Preview_AcceptOnlyOnce()
    {
        var cut = Panel("h03_workshop", "npc_luo_zheng");
        var cardPv = E.NpcsHere(S).Single(n => n.NpcId == "npc_luo_zheng").TalkPreview;
        var title = E.TalkOfferTitle(S, "npc_luo_zheng");
        Assert.That(title, Is.Not.Null, "起点：罗铮这次交谈会接取一项委托");
        Assert.That(cardPv, Is.EqualTo($"这次交谈会接取「{title}」。"));
        Assert.That(cut.Find("#post-talk-pv").TextContent, Is.EqualTo(cardPv), "与卡面同一预告");
        Assert.That(cut.Find("[data-pt=post-talk]").GetAttribute("aria-describedby"), Is.EqualTo("post-talk-pv"));
        var qid = E.CityPanelQuests(S, "npc_luo_zheng").Single(q => q.Title == title).Id;
        Assert.That(E.CityPanelQuests(S, "npc_luo_zheng").Single(q => q.Id == qid).AcceptHere, Is.True, "起点：未接");

        cut.Find("[data-pt=post-talk]").Click();
        AckAll();
        Assert.That(G.Panel, Is.EqualTo("city"));
        var after = E.CityPanelQuests(S, "npc_luo_zheng").Single(q => q.Id == qid);
        Assert.That(after.AcceptHere, Is.False, "已接取");
        var status = after.Status;
        cut.Render();
        // 罗铮名下还有一项委托：预告按内核当下的选择刷新，不再是刚接过的那项
        var nextPv = E.NpcsHere(S).Single(n => n.NpcId == "npc_luo_zheng").TalkPreview;
        Assert.That(nextPv, Is.Not.EqualTo(cardPv), "刚接过的委托不再预告");
        Assert.That(cut.FindAll("#post-talk-pv").Select(x => x.TextContent), Is.EqualTo(nextPv == null ? Array.Empty<string>() : new[] { nextPv }));

        cut.Find("[data-pt=post-talk]").Click();
        AckAll();
        Assert.That(E.CityPanelQuests(S, "npc_luo_zheng").Single(q => q.Id == qid).Status, Is.EqualTo(status), "第二次交谈不再接取");
        Assert.That(G.Panel, Is.EqualTo("city"));
    }

    /// <summary>
    /// Q818／Q317：主行动占用（睡眠开工未推进）时盘内「交谈」受阻、写盘内统一句 CityBusyText，旁边同句、不出预告；点了不交谈。
    /// 配对：人物卡视图仍是原句「行动进行中」（盘外不换句）。
    /// </summary>
    [Test]
    public void Q818_Busy_PanelReason()
    {
        Panel("h03_workshop", "npc_luo_zheng");
        Assert.That(E.Start(S, ActionRequest.Sleep(Cfg.Actions.SleepMinutes.Min())).Ok, Is.True, "起点：睡眠开工（未推进）");
        G.Notify();
        var cut = Ctx.RenderComponent<CityServiceOverlay>();
        var btn = cut.Find("[data-pt=post-talk]");
        Assert.That(btn.GetAttribute("aria-label"), Is.EqualTo($"交谈，不可用：{GameEngine.CityBusyText}"));
        Assert.That(cut.Find("[data-pt=post-duty]").TextContent, Does.Contain(GameEngine.CityBusyText));
        Assert.That(cut.FindAll("#post-talk-pv").Count, Is.EqualTo(0));
        btn.Click();
        Assert.That(G.DialogueLocked, Is.False, "受阻不交谈");
        Assert.That(G.Notice, Is.EqualTo(GameEngine.CityBusyText));
        Assert.That(E.NpcsHere(S).Single(n => n.NpcId == "npc_luo_zheng").TalkBlocked, Is.EqualTo("行动进行中"), "盘外原句不变");
    }

    private Survival.Core.Config.GameConfig Cfg => E.Config;
}
