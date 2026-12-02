using Bunit;
using Survival.Core.Engine;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B36b 岗位事项盘（S14「2026-11-16 B36」Q817 A、Q827 A、Q829 A、Q900 A；「2026-11-18 B36b」Q957 A；逐字稿 P07e；合同 dutyPanel）。
/// 文案期望从合同 b36b-q956-q960-actor-recruit-ui.json 取（rightTitle「岗位事项」、leftTitle「当班人员」、badges「在岗」「代班」）；
/// 「事项」「委托」「当前进度」取自逐字稿 P07e；人物数据取自配置 city.npcs（npc_tao_cen 陶岑「样本鉴定师」，HU01 委托）。
/// </summary>
public class B36bPostPanelUiTests : WebTestBase
{
    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    /// <summary>人在营区鉴定所、打开陶岑的岗位事项盘（鉴定服务＋HU01 委托）。</summary>
    private IRenderedComponent<CityServiceOverlay> Panel(string loc = "h05_appraisal", string npc = "npc_tao_cen")
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, loc);
        AckAll();
        G.OpenCityServices(npc);
        Assert.That(G.Panel, Is.EqualTo("city"), "起点：事项盘打开");
        return Ctx.RenderComponent<CityServiceOverlay>();
    }

    /// <summary>B36B-Q957-02：右侧盘标题「岗位事项」（也是读屏名），原副标「{势力} · {岗位} · 查看不耗时」删除；关闭键沿原真实来路字。</summary>
    [Test]
    public void Q957_TitleIsPostItems_NoOldSubtitle()
    {
        var cut = Panel();
        var title = Contract.B36b("dutyPanel.rightTitle");
        Assert.That(title, Is.EqualTo("岗位事项"));
        Assert.That(cut.Find(".sub-head h2").TextContent, Is.EqualTo(title));
        Assert.That(cut.Find(".city-panel").GetAttribute("aria-label"), Is.EqualTo(title));
        Assert.That(cut.FindAll(".sub-head .sub").Count, Is.EqualTo(0), "旧副标删除");
        Assert.That(cut.Find(".sub-head").TextContent, Does.Not.Contain("查看不耗时").And.Not.Contain("陶岑"));
        Assert.That(cut.Find(".sub-head button").TextContent, Does.StartWith(G.PanelCloseLabel));
    }

    /// <summary>B36B-Q957-01／Q829：左栏「当班人员」——在岗：全身图 actor、「陶岑 · 样本鉴定师」、「幸存者营区」、「在岗」（无离岗悬停）。</summary>
    [Test]
    public void Q957_LeftColumn_OnDuty()
    {
        var cut = Panel();
        var left = cut.Find("[data-pt=post-duty]");
        Assert.That(left.QuerySelector("h3")!.TextContent, Is.EqualTo(Contract.B36b("dutyPanel.leftTitle")));
        Assert.That(left.QuerySelector("[data-pt=post-duty-art] svg.ink-sprite")!.GetAttribute("data-art"), Is.EqualTo("actor:npc_tao_cen"));
        Assert.That(left.QuerySelector("[data-pt=post-duty-name]")!.TextContent, Is.EqualTo("陶岑 · 样本鉴定师"));
        Assert.That(left.QuerySelector("[data-pt=post-duty-faction]")!.TextContent, Is.EqualTo("幸存者营区"));
        var mark = left.QuerySelector("[data-pt=post-duty-mark]")!;
        Assert.That(mark.TextContent, Is.EqualTo(Contract.B36b("dutyPanel.badges.0")));
        Assert.That(mark.HasAttribute("title"), Is.False, "在岗没有离岗悬停");
    }

    /// <summary>
    /// B36B-Q957-01／Q957-03：代班——左栏图用岗位 duty、「机构当班接续员 · 样本鉴定师」（不拼“代”）、标记「代班」、悬停「陶岑已不在岗」（不编原因）；
    /// 右侧短句前缀随当前当班人。盘开着时换当班，重绘即按当前身份刷新。
    /// </summary>
    [Test]
    public void Q957_LeftColumn_Substitute_RefreshesOnChange()
    {
        var cut = Panel();
        E.DebugToggleCityPostAbsent(S);
        G.Notify();
        cut.Render();
        var left = cut.Find("[data-pt=post-duty]");
        Assert.That(left.QuerySelector("[data-pt=post-duty-art] svg.ink-sprite")!.GetAttribute("data-art"), Is.EqualTo("duty:npc_tao_cen"));
        Assert.That(left.QuerySelector("[data-pt=post-duty-name]")!.TextContent, Is.EqualTo("机构当班接续员 · 样本鉴定师"));
        var mark = left.QuerySelector("[data-pt=post-duty-mark]")!;
        Assert.That(mark.TextContent, Is.EqualTo(Contract.B36b("dutyPanel.badges.1")));
        Assert.That(mark.GetAttribute("title"), Is.EqualTo("陶岑已不在岗"));
        Assert.That(cut.Find(".city-offer b").TextContent, Is.EqualTo("机构当班接续员："));
    }

    /// <summary>
    /// B36B-Q957-02／Q827：右侧最上是原岗位短句「{当班人名}：{短句}」；下面先「事项」（鉴定服务段）后「委托」（HU01），委托仍带真实类型。
    /// </summary>
    [Test]
    public void Q827_OfferFirst_ItemsBeforeQuests()
    {
        var cut = Panel();
        var main = cut.Find(".post-main");
        Assert.That(main.FirstElementChild!.ClassList.Contains("city-offer"), Is.True, "短句在右侧最上");
        Assert.That(main.FirstElementChild!.TextContent, Is.EqualTo("陶岑：" + E.CityOfferLine("npc_tao_cen")));
        var secs = cut.FindAll(".post-sec");
        Assert.That(secs.Select(h => h.TextContent), Is.EqualTo(new[] { "事项", "委托" }));
        var html = main.InnerHtml;
        var items = html.IndexOf("data-pt=\"post-sec-items\"", StringComparison.Ordinal);
        var appraisal = html.IndexOf("活性样本鉴定", StringComparison.Ordinal);
        var quests = html.IndexOf("data-pt=\"post-sec-quests\"", StringComparison.Ordinal);
        var quest = html.IndexOf("city-quest", StringComparison.Ordinal);
        Assert.That(new[] { items, appraisal, quests, quest }.All(i => i > 0), Is.True, $"{items} {appraisal} {quests} {quest}");
        Assert.That(items < appraisal && appraisal < quests && quests < quest, Is.True, "事项（服务）在前、委托在后");
        var q = E.CityPanelQuests(S, "npc_tao_cen").Single(x => x.Id == "HU01");
        Assert.That(cut.Find(".city-quest h3 small").TextContent, Does.StartWith(q.KindLabel + " · "), "委托仍带真实类型");
    }

    /// <summary>Q900 A：未结算委托行「当前进度：{真实进度}」；配对：已完成仍「结果：」。</summary>
    [Test]
    public void Q900_CurrentProgressLabel_DoneKeepsResult()
    {
        var cut = Panel();
        var hu01 = E.CityPanelQuests(S, "npc_tao_cen").Single(x => x.Id == "HU01");
        Assert.That(hu01.Status, Is.Not.EqualTo("done"), "起点：HU01 未结算");
        Assert.That(cut.Find(".city-quest .city-summary").TextContent, Is.EqualTo("当前进度：" + hu01.Step));
        Assert.That(cut.Find(".post-main").TextContent, Does.Not.Contain("下一步："));
        S.Progress.Flags.Add(GameEngine.QuestFact("HU01", "completed"));
        G.Notify();
        cut.Render();
        var done = E.CityPanelQuests(S, "npc_tao_cen").Single(x => x.Id == "HU01");
        Assert.That(done.Status, Is.EqualTo("done"));
        var lines = cut.FindAll(".city-quest.done .city-summary");
        Assert.That(lines.Count, Is.EqualTo(1));
        Assert.That(lines[0].TextContent, Is.EqualTo("结果：" + done.Step));
    }

    /// <summary>空分区不显示（§2 通则只保留可用入口）：营门陆衡名下没有委托时不出「委托」小标题（配对：有服务仍出「事项」；鉴定所两段都出见上条）。</summary>
    [Test]
    public void EmptySectionHidden()
    {
        var cut = Panel("h01_gate", "npc_lu_heng");
        Assert.That(E.CityPanelQuests(S, "npc_lu_heng"), Is.Empty, "起点：营门陆衡名下没有委托");
        Assert.That(E.CityServicesOf(S, "npc_lu_heng").Count, Is.EqualTo(1));
        Assert.That(cut.FindAll(".post-sec").Select(h => h.TextContent), Is.EqualTo(new[] { "事项" }));
    }
}
