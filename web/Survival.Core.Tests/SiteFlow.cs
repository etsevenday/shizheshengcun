using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B57b（S09 文首 2026-11-17 Q935 B、Q990）：建造改为「放置工地 → 投料 → 开始建造」。旧用例、自动试玩机器人与 COMP20 驱动里
/// 不带工地的建造请求（Craft／Build 某条现场建造配方）按新流程代办：先在副本上走一遍，开不了工就原样返回拒绝、真实状态不动；
/// 能开工才在真实状态上放置（或用当前区已有的那处工地）、从随身与当前地面按缺口投入能投的材料、带工地开工。只是走法适配，不改期望值。
/// </summary>
public static class SiteFlow
{
    public static ActionResult Start(GameEngine e, GameState s, ActionRequest r)
    {
        if (r.SiteId == null && r.Type is ActionType.Craft or ActionType.Build
            && e.Config.Recipes.FirstOrDefault(x => x.Id == r.TargetId) is { } rc && GameEngine.IsSiteRecipe(rc))
        {
            var probe = Build(e, s.Clone(), rc.Id, r.RequestId);
            return probe.Ok ? Build(e, s, rc.Id, r.RequestId) : probe;
        }
        return e.Start(s, r);
    }

    /// <summary>在副本上放置（或用已有）工地并投料后，带工地开工的校验原因；放置被拒返回放置原因。真实状态不动。</summary>
    public static string? Why(GameEngine e, GameState s, string recipeId)
    {
        var c = s.Clone();
        var site = e.SitesForRecipeHere(c, recipeId).FirstOrDefault()?.Id;
        if (site == null)
        {
            var placed = e.PlaceSite(c, recipeId);
            if (!placed.Ok) return placed.Reason;
            site = placed.ActionId;
        }
        InvestAll(e, c, site!.Value);
        return e.CanStart(c, ActionRequest.BuildSite(recipeId, site.Value));
    }

    /// <summary>把随身与当前地面能投的材料按缺口投进这处工地（按钮路径，每项一次）；返回实际投入总份数。</summary>
    public static int InvestAll(GameEngine e, GameState s, int siteId)
    {
        var total = 0;
        if (e.SiteViewHere(s, siteId) is not { } v) return 0;
        foreach (var m in v.Materials)
        {
            var n = e.SiteInvestMax(s, siteId, m.ItemId);
            if (n > 0 && e.InvestSite(s, siteId, m.ItemId, n).Ok) total += n;
        }
        return total;
    }

    private static ActionResult Build(GameEngine e, GameState s, string recipeId, string? requestId)
    {
        var site = e.SitesForRecipeHere(s, recipeId).FirstOrDefault()?.Id;
        if (site == null)
        {
            var placed = e.PlaceSite(s, recipeId);
            if (!placed.Ok) return placed;
            site = placed.ActionId;
        }
        InvestAll(e, s, site!.Value);
        var req = ActionRequest.BuildSite(recipeId, site.Value);
        req.RequestId = requestId;
        return e.Start(s, req);
    }
}
