using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Web.Components;

namespace Survival.Web.Tests;

/// <summary>
/// B36b 同行者名册（S14「2026-11-16 B36」Q828 A、Q901 B；「2026-11-18 B36b」Q958 A、Q959 A；Q893 A；逐字稿 P07f；合同 roster／template）。
/// 区名与短标从合同取（quotaHeading「可登记名额」、refreshHeading「下次更新」、candidateHeading「候选资料」、destinationLabel「登记去向」、interimBadge「职业示意」、
/// interimAlt「{职业模板名}（职业示意）」）；「选择登记去向」取自逐字稿 P07f，「先选去向」取自 Q901；按钮原名「登记·编入同行（10分钟）」「登记·候补（10分钟）」取自 Q828。
/// 名额值仍原「{已用}/{K}」（Q958 例：已用1、上限3显示1/3）。
/// </summary>
public class B36bRosterUiTests : WebTestBase
{
    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    /// <summary>收容所杜穗的岗位事项盘（名册是盘内段落）；c4 加两份记录让容量 C4、K=3（同 B22gTests.AtShelter(4)）。</summary>
    private IRenderedComponent<CityServiceOverlay> Shelter(bool c4 = false)
    {
        if (c4) S.Progress.Flags.UnionWith(new[] { "church_route_record", "academy_safety_record" });
        E.DebugRecruitment(S, "go");
        AckAll();
        G.OpenCityServices("npc_du_sui");
        Assert.That(G.Panel, Is.EqualTo("city"), "起点：事项盘打开");
        Assert.That(E.RecruitPreview(S).Opened, Is.True, "起点：名册已开放");
        return Ctx.RenderComponent<CityServiceOverlay>();
    }

    private static string Reg(int minutes, string kind) => $"{kind}（{minutes}分钟）";

    /// <summary>B36B-Q958-01／02：「可登记名额」「下次更新」加在原行前（值仍原整行），「候选资料」小标题只标候选区；原段头「· 查看不耗时」与开放句保留。</summary>
    [Test]
    public void Q958_SectionLabels_KeepOriginalLines()
    {
        var cut = Shelter();
        var v = E.RecruitPreview(S);
        var quotaHead = Contract.B36b("roster.quotaHeading");
        var refreshHead = Contract.B36b("roster.refreshHeading");
        Assert.That((quotaHead, refreshHead), Is.EqualTo(("可登记名额", "下次更新")));
        Assert.That(cut.Find("[data-pt=rc-quota]").TextContent, Is.EqualTo($"{quotaHead} {v.QuotaText}"));
        Assert.That(cut.Find("[data-pt=rc-cycle]").TextContent, Is.EqualTo($"{refreshHead} {v.CycleText}"));
        var cand = cut.Find("[data-pt=rc-cand-heading]");
        Assert.That(cand.TextContent, Is.EqualTo(Contract.B36b("roster.candidateHeading")));
        Assert.That(cand.NextElementSibling!.ClassList.Contains("rc-cards"), Is.True, "小标题只标候选区");
        Assert.That(cut.Find(".recruit-panel h3 small").TextContent, Does.EndWith("· 查看不耗时"), "原段头保留");
        Assert.That(cut.Find(".recruit-panel").TextContent, Does.Contain(v.OpenText).And.Contain(v.CostText), "开放句与登记耗时说明保留");
    }

    /// <summary>B36B-Q958-01：已用 1、上限 3 时仍写原「1/3」，不改成剩余数「2」（登记一名进营区广场候补后）。</summary>
    [Test]
    public async Task Q958_QuotaStillUsedOverK()
    {
        var cut = Shelter(c4: true);
        Assert.That(E.RecruitPreview(S).QuotaText, Does.StartWith("随机/保底名册 0/3"), "起点：K=3、未用");
        var first = cut.FindAll("[data-pt=rc-pick-dest]");
        Assert.That(first.Count, Is.EqualTo(3));
        first[0].Click();
        cut.Find("[data-pt=rc-dest-reserve]").Change(true);
        await cut.Find("[data-pt=rc-register]").ClickAsync(new MouseEventArgs());
        AckAll();
        cut.Render();
        var quota = E.RecruitPreview(S).QuotaText;
        Assert.That(quota, Does.StartWith("随机/保底名册 1/3"));
        Assert.That(cut.Find("[data-pt=rc-quota]").TextContent, Is.EqualTo("可登记名额 " + quota));
        Assert.That(cut.Find("[data-pt=rc-quota]").TextContent, Does.Not.Contain(" 2/3").And.Not.Contain("剩余"));
    }

    /// <summary>
    /// Q828／次要细节 6 A：不在顶部统一选去向；每张可登记卡各一个「选择登记去向」，没展开时没有登记按钮；展开后有「登记去向」二选一与候补地点、原登记按钮，
    /// 没选时禁用写「先选去向」（Q901 B）；同一时间只展开一张；再点收起。
    /// </summary>
    [Test]
    public void Q828_PerCardDestination_ExpandCollapse()
    {
        var cut = Shelter();
        Assert.That(cut.FindAll(".recruit-panel > .rc-choice").Count, Is.EqualTo(0), "顶部统一选择已撤");
        var avail = E.RecruitPreview(S).Candidates.Count(c => c.Status == "available");
        Assert.That(avail, Is.EqualTo(3));
        var picks = cut.FindAll("[data-pt=rc-pick-dest]");
        Assert.That(picks.Count, Is.EqualTo(avail));
        Assert.That(picks.Select(p => p.TextContent), Is.All.EqualTo("选择登记去向"));
        Assert.That(cut.FindAll("[data-pt=rc-register]").Count, Is.EqualTo(0), "没展开时只有「选择登记去向」");

        picks[0].Click();
        var cards = cut.FindAll(".rc-card");
        Assert.That(cards[0].QuerySelectorAll("[data-pt=rc-dest-party]").Length, Is.EqualTo(1));
        Assert.That(cards[1].QuerySelectorAll("[data-pt=rc-dest-party]").Length, Is.EqualTo(0), "只展开所点那张");
        Assert.That(cards[0].QuerySelector(".rc-choice .rc-label")!.TextContent, Is.EqualTo(Contract.B36b("roster.destinationLabel")));
        Assert.That(cards[0].QuerySelector(".rc-choice")!.GetAttribute("aria-label"), Is.EqualTo("登记去向"));
        Assert.That(cards[0].QuerySelector("[data-pt=rc-dest-party]")!.HasAttribute("checked"), Is.False, "默认都不选");
        Assert.That(cards[0].QuerySelector("[data-pt=rc-dest-reserve]")!.HasAttribute("checked"), Is.False);
        var reg = cards[0].QuerySelector("[data-pt=rc-register]")!;
        Assert.That(reg.GetAttribute("aria-label"), Is.EqualTo($"{Reg(10, "登记")}，不可用：先选去向"));
        Assert.That(cards[0].TextContent, Does.Not.Contain("先在上方"));

        cut.FindAll("[data-pt=rc-pick-dest]")[1].Click();
        cards = cut.FindAll(".rc-card");
        Assert.That(cards[0].QuerySelectorAll("[data-pt=rc-register]").Length, Is.EqualTo(0), "展开另一张时前一张收起");
        Assert.That(cards[1].QuerySelectorAll("[data-pt=rc-register]").Length, Is.EqualTo(1));
        Assert.That(cut.FindAll("[data-pt=rc-pick-dest]")[1].GetAttribute("aria-expanded"), Is.EqualTo("true"));

        cut.FindAll("[data-pt=rc-pick-dest]")[1].Click();
        Assert.That(cut.FindAll("[data-pt=rc-register]").Count, Is.EqualTo(0), "再点收起");
    }

    /// <summary>
    /// Q828：选去向后原按钮名按真实选项（「登记·编入同行（10分钟）」／「登记·候补（10分钟）」）；各卡各记各的去向，换另一候选不沿用上一人的目标；
    /// 展开、选去向都不登记、不耗时。
    /// </summary>
    [Test]
    public void Q828_ChoicePerCard_NoTimeNoSteal()
    {
        var cut = Shelter();
        var minute = S.GameMinute;
        cut.FindAll("[data-pt=rc-pick-dest]")[0].Click();
        cut.Find("[data-pt=rc-dest-party]").Change(true);
        var reg = cut.Find("[data-pt=rc-register]");
        Assert.That((reg.TextContent.Trim(), reg.HasAttribute("aria-disabled")), Is.EqualTo((Reg(10, "登记·编入同行"), false)));
        cut.Find("[data-pt=rc-dest-reserve]").Change(true);
        Assert.That(cut.Find("[data-pt=rc-register]").TextContent.Trim(), Is.EqualTo(Reg(10, "登记·候补")));
        Assert.That(cut.Find("[data-pt=rc-dest-place]").HasAttribute("disabled"), Is.False, "选候补后可选地点");

        cut.FindAll("[data-pt=rc-pick-dest]")[1].Click();
        var reg1 = cut.Find("[data-pt=rc-register]");
        Assert.That(reg1.GetAttribute("aria-label"), Is.EqualTo($"{Reg(10, "登记")}，不可用：先选去向"), "第二张不沿用第一张的去向");
        Assert.That(cut.Find("[data-pt=rc-dest-place]").HasAttribute("disabled"), Is.True);
        cut.FindAll("[data-pt=rc-pick-dest]")[0].Click();
        Assert.That(cut.Find("[data-pt=rc-register]").TextContent.Trim(), Is.EqualTo(Reg(10, "登记·候补")), "回到第一张仍是它自己的去向");

        Assert.That(S.GameMinute, Is.EqualTo(minute), "展开与选择不耗时");
        Assert.That(S.Main, Is.Null, "不开工登记");
        Assert.That(E.RecruitPreview(S).Candidates.Select(c => c.Status), Is.All.EqualTo("available"), "不登记");
    }

    /// <summary>
    /// B36B-Q959-02（可测部分）：本批没有正式本人组合图（Q835／B37 未到），名册卡仍是过渡态；登记入队后本人图仍按 Q884 统一问号（glyph:unknown），
    /// 不拿职业模板图冒充本人，入队前后候选的性别与外观资料不变（不重抽）。正式图到位后撤短标属 B37，本批未做。
    /// </summary>
    [Test]
    public async Task Q959_02_JoinedStillUnknown_NoReroll()
    {
        var cut = Shelter();
        var c0 = S.Recruit.Candidates[0];
        var identity = E.RecruitPreview(S).Candidates[0].IdentityText;
        cut.FindAll("[data-pt=rc-pick-dest]")[0].Click();
        cut.Find("[data-pt=rc-dest-reserve]").Change(true);
        await cut.Find("[data-pt=rc-register]").ClickAsync(new MouseEventArgs());
        AckAll();
        var after = S.Recruit.Candidates.Single(c => c.CandidateId == c0.CandidateId);
        Assert.That(after.Status, Is.EqualTo("recruited"));
        Assert.That(after.ActorId, Is.Not.Null);
        Assert.That(S.Roster.Single(r => r.ActorId == after.ActorId).IsRandom, Is.True);
        Assert.That(Survival.Web.Services.ActorArt.ForActor(Survival.Web.Services.ArtAssets.Catalog, S, after.ActorId!), Is.EqualTo(Survival.Web.Services.ActorArt.Unknown), "Q884 入队问号过渡不变");
        Assert.That(E.RecruitPreview(S).Candidates.Single(c => c.CandidateId == c0.CandidateId).IdentityText, Is.EqualTo(identity), "外观资料不重抽");
    }

    /// <summary>B36B-Q959-01：候选卡职业模板图——清单 recruitTemplate:{模板}、读屏「{职业模板名}（职业示意）」、图上短标「职业示意」，不加解释句；本局真实姓名在图下资料里。</summary>
    [Test]
    public void Q959_TemplateArt_InterimBadge()
    {
        var cut = Shelter();
        var badge = Contract.B36b("template.interimBadge");
        Assert.That(badge, Is.EqualTo("职业示意"));
        var cands = E.RecruitPreview(S).Candidates;
        var cards = cut.FindAll(".rc-card");
        Assert.That(cards.Count, Is.EqualTo(cands.Count));
        Assert.That(cards.Count, Is.EqualTo(3));
        for (var i = 0; i < cards.Count; i++)
        {
            var art = cards[i].QuerySelector("[data-pt=rc-art] svg.ink-sprite")!;
            Assert.That(art.GetAttribute("data-art"), Is.EqualTo("recruitTemplate:" + cands[i].TemplateId));
            Assert.That(art.GetAttribute("aria-label"), Is.EqualTo($"{cands[i].TemplateName}（{badge}）"));
            Assert.That(cards[i].QuerySelector("[data-pt=rc-art-tag]")!.TextContent, Is.EqualTo(badge));
            Assert.That(cards[i].QuerySelector(".rc-head b")!.TextContent, Is.EqualTo(cands[i].Name), "本局真实姓名");
            Assert.That(cards[i].TextContent, Does.Not.Contain("不代表个人肖像").And.Not.Contain("以下方资料为准"), "不加解释句");
        }
        Assert.That(cards[0].FirstElementChild!.GetAttribute("data-pt"), Is.EqualTo("rc-art"), "图在上、资料在图下");
    }
}
