using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B57b（S09 文首 2026-11-18 Q984“退出前省去施工专用的预告，停止后也省去‘已停止建造。’等施工结果提示，包含撤退离地停止的情况……按Q935保留工地、已投材料和累计进度”；
/// B57-Q984-01）：工地施工暂停中战斗撤退离开工地所在地点——施工结束（主行动位清空），工地、已投材料（解开预留、留在工地）与累计进度保留，不写中止句。
/// 配对：普通制作同样撤退离地仍写原中止句（B41bKeptWorkTests.Q1100_StatAlertPauseThenRetreatAway…）。
/// </summary>
public class B57bRetreatTests : B41bTestBase
{
    [Test]
    public void Q984_RetreatAwayFromSite_StopsSilently_SiteKept()
    {
        var s = Field(3);
        int site = 0;
        RetreatEndsAtField(s, g =>
        {
            E.CreateItems(g, "stone", 4, g.Ground);
            E.CreateItems(g, "wood", 2, g.Ground);
            var placed = E.PlaceSite(g, "wild_fixed_fire");
            Assert.That(placed.Ok, Is.True, placed.Reason);
            site = placed.ActionId!.Value;
            Assert.That(E.InvestSite(g, site, "stone", 4).Ok && E.InvestSite(g, site, "wood", 2).Ok, Is.True, "起点：齐料");
            return ActionRequest.BuildSite("wild_fixed_fire", site);
        });
        var fac = s.Locations["field"].Facility;
        var st = fac.Sites.Single();
        Assert.That(st.Id, Is.EqualTo(site), "工地保留");
        Assert.That(st.DoneWork, Is.GreaterThan(0), "累计进度保留（撤退前已提交一段）");
        var mats = s.Items.Where(i => i.Owner == ItemInstance.SiteOwner("field", site)).ToList();
        Assert.That(mats.Select(i => (i.ItemId, i.Count)).OrderBy(x => x.ItemId), Is.EqualTo(new[] { ("stone", 4), ("wood", 2) }), "已投材料留在工地");
        Assert.That(mats.All(i => i.ReservedBy == null), Is.True, "解开预留");
        Assert.That(s.Log[^1].Text, Does.StartWith("撤退成功"), "撤退战报之后不接施工中止句");
        Assert.That(s.Log.Any(l => l.Text.Contains("未完成") || l.Text.Contains("已中止")), Is.False);
    }
}
