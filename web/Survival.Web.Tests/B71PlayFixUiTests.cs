using Bunit;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B71 本地 Release 包试玩修复（2026-12-02）：
/// 1. 已建成床垫卡的效果句数字写死「+5」，与配置、日志、制作页说明、床垫检查层的 +1/小时不一致（S13 2026-10-27【实现同步】v0.6 尺度：床垫睡眠体力额外 +1/h）。
/// 3. 系统说明「休息与睡眠」两句的「可选…」只列有床表，与 S13 D39 两张档位表不符（暂用文案，待确认 Q1135）。
/// </summary>
public class B71PlayFixUiTests : WebTestBase
{
    /// <summary>修复 1：卡面副标与悬停都写「营地睡眠体力每小时额外+1」（+1 出 S13 2026-10-27【实现同步】），句子其余不变。</summary>
    [Test]
    public void BuiltBedCard_EffectUsesRealBonus()
    {
        S.Locations["camp"].Facility.ShelterBuilt = true;
        S.Locations["camp"].Facility.BedBuilt = true;
        G.Notify();
        var card = Ctx.RenderComponent<FacilityCard>(ps => ps.Add(p => p.View, E.FacilityCardsHere(S).Single(c => c.Kind == "bed")));
        Assert.That(card.Find(".k2-sub").TextContent, Is.EqualTo("营地睡眠体力每小时额外+1"));
        Assert.That(card.Find(".ocard").GetAttribute("title"), Is.EqualTo("营地睡眠体力每小时额外+1"));
        Assert.That(card.Markup, Does.Not.Contain("+5"));
    }

    private static List<string> RestHelp(Survival.Core.Engine.GameEngine e, GameState s) =>
        HelpCatalog.Topics.SelectMany(t => t.Entries).Single(x => x.Id == "rest").Paragraphs(e, s).ToList();

    /// <summary>
    /// 修复 3（暂用，Q1135）：休息句「可选30分钟、1小时、2小时；没有可用床位时可选15分钟、30分钟、1小时」，
    /// 睡眠句「可选2小时、4小时、8小时；没有可用床位时可选1小时、2小时、4小时」——档位出 S13 D39 档位表（有床 30／60／120、120／240／480 分钟；无床 15／30／60、60／120／240 分钟），
    /// 时长按原句的分钟／小时写法；两句其余文字不变。
    /// </summary>
    [Test]
    public void RestHelp_ListsBothTierTables()
    {
        var ps = RestHelp(E, S);
        Assert.That(ps[0], Does.StartWith("休息（每小时").And.EndWith("）只恢复体力，不恢复清醒。可选30分钟、1小时、2小时；没有可用床位时可选15分钟、30分钟、1小时。"));
        Assert.That(ps[1], Does.StartWith("睡眠是唯一恢复清醒的方式：遮蔽处每小时")
            .And.EndWith("。可选2小时、4小时、8小时；没有可用床位时可选1小时、2小时、4小时，任何时间都能睡。"));
    }
}
