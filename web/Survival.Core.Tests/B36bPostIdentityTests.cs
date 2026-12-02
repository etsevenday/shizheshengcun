using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B36b 内核：岗位当班身份（S14「2026-11-16 B36」Q826 A；「2026-11-18 B36b」Q957 A、Q960 A；Q901 B）与名册候选的职业模板 ID（Q959、Q893）。
/// 期望值出处：配置 data/config.v0.6.json city.npcs——npc_tao_cen「陶岑」岗位「样本鉴定师」、npc_xu_an「许安」「公事务协调员」，
/// 势力 hub_survivor 显示名「幸存者营区」，dutySpeaker「机构当班接续员」；卡名格式「{当班人名} · {岗位名}」、标记「在岗／代班」、
/// 悬停「{原人名}已不在岗」逐字取自 Q826、Q957。
/// </summary>
public class B36bPostIdentityTests : TestBase
{
    private GameState Registered(string loc)
    {
        var s = New();
        s.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        s.GameMinute = At(2, 9, 0);
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, loc);
        ReadDialogues(s);
        return s;
    }

    /// <summary>Q826 A：在岗——卡名「陶岑 · 样本鉴定师」、第二行势力「幸存者营区」、标记「在岗」，没有离岗句。</summary>
    [Test]
    public void Q826_OnDuty_Identity()
    {
        var s = Registered("h05_appraisal");
        var id = E.CityPostIdentity(s, "npc_tao_cen")!;
        Assert.That((id.Speaker, id.PostName, id.CardTitle, id.FactionName, id.Mark, id.AbsentNote, id.Substitute),
            Is.EqualTo(("陶岑", "样本鉴定师", "陶岑 · 样本鉴定师", "幸存者营区", "在岗", "", false)));
        var card = E.NpcsHere(s).Single(n => n.NpcId == "npc_tao_cen");
        Assert.That((card.CardTitle, card.Name, card.Role, card.Presence, card.AbsentNote, card.FactionName),
            Is.EqualTo(("陶岑 · 样本鉴定师", "陶岑", "样本鉴定师", "在岗", "", "幸存者营区")));
    }

    /// <summary>
    /// Q826 A／Q957 A：代班——卡名用接续员称呼加真实原岗位名「机构当班接续员 · 样本鉴定师」（不拼“代”），标记「代班」，
    /// 离岗句「陶岑已不在岗」只进 AbsentNote；岗位名不带长离岗括注。回岗后恢复在岗（配对）。
    /// </summary>
    [Test]
    public void Q826_Substitute_Identity()
    {
        var s = Registered("h05_appraisal");
        E.DebugToggleCityPostAbsent(s);
        var id = E.CityPostIdentity(s, "npc_tao_cen")!;
        Assert.That((id.Speaker, id.PostName, id.CardTitle, id.Mark, id.AbsentNote, id.Substitute),
            Is.EqualTo(("机构当班接续员", "样本鉴定师", "机构当班接续员 · 样本鉴定师", "代班", "陶岑已不在岗", true)));
        var card = E.NpcsHere(s).Single(n => n.NpcId == "npc_tao_cen");
        Assert.That((card.CardTitle, card.Role, card.Presence, card.AbsentNote, card.Substitute),
            Is.EqualTo(("机构当班接续员 · 样本鉴定师", "样本鉴定师", "代班", "陶岑已不在岗", true)));
        E.DebugToggleCityPostAbsent(s);
        Assert.That(E.CityPostIdentity(s, "npc_tao_cen")!.CardTitle, Is.EqualTo("陶岑 · 样本鉴定师"), "回岗按当前身份刷新");
    }

    /// <summary>同一函数给任意岗位（不要求人在场）：广场许安；非岗位 ID（来客程望）返回 null。</summary>
    [Test]
    public void PostIdentity_AnyPost_NonPostNull()
    {
        var s = Registered("h05_appraisal");
        Assert.That(E.CityPostIdentity(s, "npc_xu_an")!.CardTitle, Is.EqualTo("许安 · 公事务协调员"));
        Assert.That(E.CityPostIdentity(s, "npc_cheng_wang"), Is.Null, "来客不是岗位");
        Assert.That(E.CityPostIdentity(s, "npc_none"), Is.Null);
    }

    /// <summary>Q960 A：非岗位卡（来客程望）卡名仍原姓名、没有在岗／代班标记与离岗句。</summary>
    [Test]
    public void Q960_VisitorCardTitleIsName()
    {
        var s = New();
        s.Progress.Flags.Add(GameEngine.FactVisitorAvailable);   // 起点：来客已到营地（只造起点）
        var cards = E.NpcsHere(s);
        Assert.That(cards.Count, Is.EqualTo(1), "起点：营地只有来客程望");
        var c = cards[0];
        Assert.That((c.Kind, c.Name, c.CardTitle, c.Presence, c.AbsentNote), Is.EqualTo(("visitor", "程望", "程望", "", "")));
    }

    /// <summary>Q959／Q893：名册候选带职业模板 ID（recruitTemplate:{id} 图），且与模板显示名同源。</summary>
    [Test]
    public void Q959_CandidateTemplateId()
    {
        var s = New(12345);
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        s.GameMinute = At(1, 10, 0);
        E.DebugRecruitment(s, "go");
        var v = E.RecruitPreview(s);
        Assert.That(v.Candidates.Count, Is.EqualTo(s.Recruit.Candidates.Count));
        Assert.That(v.Candidates.Count, Is.GreaterThan(0));
        for (var i = 0; i < v.Candidates.Count; i++)
        {
            var c = s.Recruit.Candidates[i];
            Assert.That(v.Candidates[i].TemplateId, Is.EqualTo(c.TemplateId));
            Assert.That(v.Candidates[i].TemplateName, Is.EqualTo(Cfg.Party.Recruitment.Templates.Single(t => t.Id == c.TemplateId).Name));
        }
    }

    /// <summary>Q901 B（次要细节 5 A）：不给去向直接登记被拒，原因「先选去向」；配对：给去向（编入同行）能开工。</summary>
    [Test]
    public void Q901_NoPlacement_ShortReason()
    {
        var s = New(12345);
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        s.GameMinute = At(1, 10, 0);
        E.DebugRecruitment(s, "go");
        var c = s.Recruit.Candidates[0];
        var r = E.StartRecruit(s, c.CandidateId, null);
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, "先选去向")));
        Assert.That(E.RecruitPlacementBlocked(s, null), Is.EqualTo("先选去向"));
        Assert.That(E.StartRecruit(s, c.CandidateId, RecruitPlacement.Party).Ok, Is.True);
    }
}
