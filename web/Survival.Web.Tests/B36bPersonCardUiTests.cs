using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B36b 地点人物卡（S14「2026-11-16 B36」Q826 A；「2026-11-18 B36b」Q956 A、Q960 A；合同 b36b-q956-q960-actor-recruit-ui.json；
/// 05 P07「岗位卡点图只查」、06 §2「点击仍选择/查看」，B36b 次要细节 1 A 扩到全部人物卡）。
/// 期望值出处：配置 city.npcs（npc_tao_cen 陶岑「样本鉴定师」、hub_survivor「幸存者营区」、dutySpeaker「机构当班接续员」）；
/// prologue.visitor 程望；B15 RN01 林昭「营区巡路」固定同行者；美术清单 ink-v2.json actor:npc_tao_cen／duty:npc_tao_cen／actor:npc_cheng_wang／actor:npc_lin_zhao。
/// </summary>
public class B36bPersonCardUiTests : WebTestBase
{
    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    private IRenderedComponent<PrologueCards> At(string loc)
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, loc);
        AckAll();
        return Ctx.RenderComponent<PrologueCards>();
    }

    private static string Art(AngleSharp.Dom.IElement card) => card.QuerySelector("[data-pt=npc-art] svg.ink-sprite")!.GetAttribute("data-art")!;

    /// <summary>B36B-Q956-01／Q826：在岗岗位卡——卡名「陶岑 · 样本鉴定师」、第二行只写「幸存者营区」、状态行以「在岗」起头；80×80 图位画本人 actor 全身裁窗（不是头脸肖像）。</summary>
    [Test]
    public void Q826_Q956_PostCard_OnDuty()
    {
        var cut = At("h05_appraisal");
        var card = cut.Find("#npc-npc_tao_cen");
        Assert.That(card.QuerySelector(".oc-head b")!.TextContent, Is.EqualTo("陶岑 · 样本鉴定师"));
        var lines = card.QuerySelectorAll(".oc-body .oc-line");
        Assert.That(lines.Length, Is.EqualTo(2));
        Assert.That(lines[0].TextContent, Is.EqualTo("幸存者营区"));
        Assert.That(lines[1].TextContent, Does.StartWith("在岗 · "));
        Assert.That(card.QuerySelectorAll("[data-pt=npc-art]").Length, Is.EqualTo(1));
        Assert.That(Art(card), Is.EqualTo("actor:npc_tao_cen"));
        Assert.That(card.QuerySelector("[data-pt=npc-art] img"), Is.Null, "全身裁窗是 ink-sprite，不是 portrait 头脸 img");
        Assert.That(card.GetAttribute("title"), Does.Not.Contain("已不在岗"));
    }

    /// <summary>
    /// B36B-Q956-01／Q826：代班——卡名「机构当班接续员 · 样本鉴定师」（不拼“代”）、第二行只写势力，状态行「代班」，
    /// 离岗句「陶岑已不在岗」只在悬停说明（卡与状态行的 title），卡面文字不出；图位用岗位 duty，不画离岗原人。
    /// </summary>
    [Test]
    public void Q826_Q956_PostCard_Substitute()
    {
        var cut = At("h05_appraisal");
        E.DebugToggleCityPostAbsent(S);
        G.Notify();
        cut.Render();
        var card = cut.Find("#npc-npc_tao_cen");
        Assert.That(card.QuerySelector(".oc-head b")!.TextContent, Is.EqualTo("机构当班接续员 · 样本鉴定师"));
        Assert.That(card.QuerySelectorAll(".oc-body .oc-line")[0].TextContent, Is.EqualTo("幸存者营区"));
        var status = card.QuerySelector("[data-pt=npc-status]")!;
        Assert.That(status.TextContent, Does.StartWith("代班 · "));
        Assert.That(status.GetAttribute("title"), Does.EndWith("（陶岑已不在岗）"));
        Assert.That(card.GetAttribute("title"), Does.Contain("陶岑已不在岗。"));
        Assert.That(card.QuerySelector(".oc-body")!.TextContent, Does.Not.Contain("已不在岗"), "卡面不重复离岗括注");
        Assert.That(card.QuerySelector(".oc-body")!.TextContent, Does.Not.Contain("代样本鉴定师"));
        Assert.That(Art(card), Is.EqualTo("duty:npc_tao_cen"));
    }

    /// <summary>B36B-Q960-01／Q956-01：来客程望卡仍叫「程望」、角标「来客」、没有岗位第二行和在岗标记；图位画程望本人 actor。</summary>
    [Test]
    public void Q960_VisitorCard_KeepsName_ArtRestored()
    {
        S.Progress.Flags.Add(GameEngine.FactVisitorAvailable);   // 起点：来客已到营地
        G.Notify();
        var cut = Ctx.RenderComponent<PrologueCards>();
        var card = cut.Find("#npc-npc_cheng_wang");
        Assert.That(card.QuerySelector(".oc-head b")!.TextContent, Is.EqualTo("程望"));
        Assert.That(card.QuerySelector(".oc-badge")!.TextContent, Is.EqualTo("来客"));
        var lines = card.QuerySelectorAll(".oc-body .oc-line");
        Assert.That(lines.Length, Is.EqualTo(1), "来客只有状态行");
        Assert.That(lines[0].TextContent, Does.Not.Contain("在岗").And.Not.Contain("代班"));
        Assert.That(Art(card), Is.EqualTo("actor:npc_cheng_wang"));
    }

    /// <summary>
    /// B36B-Q960-01／Q960-02：固定同行者邀约卡标题仍「林昭」、角标「固定同行者」、第二行「固定同行者 · 营区巡路」（不套岗位格式）；
    /// 同屏许安岗位卡用「许安 · 公事务协调员」（配对）。两张都恢复图位。
    /// </summary>
    [Test]
    public void Q960_CompanionCard_KeepsFormat_PostCardBeside()
    {
        var cut = At("h02_square");
        var lin = cut.Find("#npc-npc_lin_zhao");
        Assert.That(lin.QuerySelector(".oc-head b")!.TextContent, Is.EqualTo("林昭"));
        Assert.That(lin.QuerySelector(".oc-badge")!.TextContent, Is.EqualTo("固定同行者"));
        Assert.That(lin.QuerySelectorAll(".oc-body .oc-line")[0].TextContent, Is.EqualTo("固定同行者 · 营区巡路"));
        Assert.That(Art(lin), Is.EqualTo("actor:npc_lin_zhao"));
        Assert.That(lin.QuerySelector("[data-pt=npc-talk] strong")!.TextContent, Is.EqualTo("交谈"), "原交谈／邀约入口不变（RN01 交谈后才登记同行）");
        Assert.That(lin.QuerySelector("[data-pt=npc-talk]")!.HasAttribute("aria-disabled"), Is.False);
        var xu = cut.Find("#npc-npc_xu_an");
        Assert.That(xu.QuerySelector(".oc-head b")!.TextContent, Is.EqualTo("许安 · 公事务协调员"));
        Assert.That(Art(xu), Is.EqualTo("actor:npc_xu_an"));
    }

    /// <summary>
    /// 05 P07「岗位卡点图只查」（次要细节 1 A）：点卡面只在右栏显示本卡（卡名出现在右栏），不交谈、不出对白、不记问候；
    /// 配对：点「交谈」按钮才开对白。悬停说明不再写「点卡片或」。
    /// </summary>
    [Test]
    public void CardClick_ViewsOnly_TalkButtonTalks()
    {
        var cut = At("h05_appraisal");
        var rail = Ctx.RenderComponent<DetailPanel>();
        var card = cut.Find("#npc-npc_tao_cen");
        Assert.That(card.GetAttribute("title"), Does.Not.Contain("点卡片或"));
        Assert.That(card.GetAttribute("title"), Does.Contain("“交谈”开始（不耗时"));
        var minute = S.GameMinute;
        card.Click();
        Assert.That(G.DialogueLocked, Is.False, "点卡面不交谈");
        Assert.That(S.City.Greeted.Contains("npc_tao_cen"), Is.False);
        Assert.That(G.PeekKeyNow, Is.EqualTo(Peek.Card("npc-npc_tao_cen")));
        rail.Render();
        Assert.That(rail.Find(".detail-body").TextContent, Does.Contain("陶岑 · 样本鉴定师"));
        Assert.That(S.GameMinute, Is.EqualTo(minute));

        cut.Find("#npc-npc_tao_cen [data-pt=npc-talk]").Click();
        Assert.That(G.DialogueLocked, Is.True, "按钮才交谈");
    }
}
