using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B57b 持续工地（S09 文首 2026-11-17 Q935 B、2026-11-18 Q982—Q990、2026-11-19 Q1012—Q1015；S14 同批验收）：
/// 设施栏灰工地卡点开「{设施名}工地」页（一级面板 <see cref="SitePanel"/>，绑定这一处工地），页内逐项「投入材料」（数量窗）、
/// 「开始建造／继续建造」「拆除设施」；手工制作「设施建造」里的配方点「放置工地」新增一张灰卡（Q1014，不跳已有工地）；
/// 拖材料后的配方候选按 Q983：当前区一处同配方工地直开、多处先列出选、零处沿配方入口。
/// </summary>
public partial class GameSession
{
    /// <summary>工地页的面板键。</summary>
    public const string SitePanel = "site";

    /// <summary>工地页绑定的工地 ID；人离开该区或工地消失（完工、拆除）即失去绑定，按原返回规则关这一层。</summary>
    public int? SiteAt { get; private set; }

    /// <summary>工地页绑定的那处工地（当前区真实状态）；不在为 null。</summary>
    public SiteView? SiteViewNow => State != null && SiteAt is int id ? E.SiteViewHere(S, id) : null;

    /// <summary>工地页「投入材料」数量窗：哪一项材料（物品 ID）；null 为未打开。</summary>
    public string? SiteQtyItem { get; private set; }

    /// <summary>数量窗里的数量文字（每次打开从默认 1 起，S07 Q935“原默认1／Shift数量”）。</summary>
    public string SiteQtyText { get; set; } = "1";

    /// <summary>Q983：拖材料候选里点了有多处工地的配方——先列出当前区这条配方的全部工地供选（配方 ID）；null 为不在选择中。</summary>
    public string? SitePickRecipe { get; private set; }

    /// <summary>B57b 试玩修复 1：选择列表刚出现，渲染后要滚进视野（一次性，CraftOverlay 取走）。</summary>
    public bool SitePickReveal { get; set; }

    /// <summary>打开这处工地的工地页（替换打开；同设施卡进工作区）。工地不在当前区不打开。</summary>
    public void OpenSite(int siteId)
    {
        if (State == null || E.SiteViewHere(S, siteId) == null) return;
        SiteAt = siteId;
        SiteQtyItem = null;
        SitePickRecipe = null;
        SiteSourceOpen.Clear();
        OpenPanel(SitePanel);
    }

    /// <summary>
    /// Q983（S09 文首 2026-11-18；Q1014 只保留拖材料候选这条导航）：候选里点一条现场建造配方——当前区恰一处该配方工地直接打开；
    /// 多处时在制作页里列出这些工地，由玩家选一处打开；零处返回 false，沿配方入口（制作页里选中该配方，可放置工地）。
    /// </summary>
    public bool RouteCandidateToSite(string recipeId)
    {
        if (State == null) return false;
        var sites = E.SitesForRecipeHere(S, recipeId);
        if (sites.Count == 0) return false;
        if (sites.Count == 1) { OpenSite(sites[0].Id); return true; }
        // B57b 试玩修复 1：多处时中间详情同时换成这条配方（不留旧选项），选择列表渲染后滚进视野（CraftOverlay 按 SitePickReveal 定位）
        SelectCraftRecipe(recipeId);
        SitePickRecipe = recipeId;
        SitePickReveal = true;
        Notify();
        return true;
    }

    /// <summary>收起 Q983 多处工地选择列表（回候选列表）。</summary>
    public void CloseSitePick()
    {
        SitePickRecipe = null;
        Notify();
    }

    /// <summary>手工制作「设施建造」里点「放置工地」（Q1014：总是新增一张灰卡，不跳入已有工地）。0 分钟，失败写提示。</summary>
    public ActionResult PlaceSite(string recipeId) => EngineDo(() => E.PlaceSite(S, recipeId, Guid.NewGuid().ToString("N")));

    /// <summary>工地页某项材料点「投入材料」：可投上限 ≥1 时打开数量窗（默认 1）；不能投时不打开（按钮本身置灰并写原因）。</summary>
    public void AskSiteInvest(string itemId)
    {
        if (SiteViewNow is not { } v || E.SiteInvestMax(S, v.Id, itemId, CompanionSupply) < 1) return;
        SiteQtyItem = itemId;
        SiteQtyText = "1";
        Notify();
    }

    public void CancelSiteInvest()
    {
        SiteQtyItem = null;
        Notify();
    }

    /// <summary>数量窗确认：按所填份数交内核整笔重验后移入工地（超出缺口整笔拒，失败不部分搬入）。</summary>
    public ActionResult ConfirmSiteInvest(int count)
    {
        if (SiteViewNow is not { } v || SiteQtyItem is not string item) return ActionResult.Fail(GameEngine.SiteMissingText);
        SiteQtyItem = null;
        // B35a2b（Q1016）：按本机偏好授权（内核只在该工地显示复选框时才动同伴物）
        return EngineDo(() => E.InvestSite(S, v.Id, item, count, Guid.NewGuid().ToString("N"), CompanionSupply));
    }

    /// <summary>
    /// B62（S09 D26，次要 ① 按 A）：工地页里展开了「材料来源」的材料槽（物品 ID）；点未满的槽展开／收起，内容在槽下方。换工地时清空。
    /// </summary>
    public HashSet<string> SiteSourceOpen { get; } = new();

    /// <summary>B62：点未满材料槽展开／收起「材料来源」（已投满的槽不响应）。仅浏览，不投料、不改时钟。</summary>
    public void ToggleSiteSource(string itemId)
    {
        if (SiteViewNow is not { } v || v.Materials.FirstOrDefault(m => m.ItemId == itemId) is not { Full: false }) return;
        if (!SiteSourceOpen.Remove(itemId)) SiteSourceOpen.Add(itemId);
        Notify();
    }

    /// <summary>
    /// B62（S09 D2／D45）：工地页「自动填充」——按渲染按钮时所见计划签名 key 交内核整笔重验后投入（0 分钟、无确认）；计划变了整笔拒「物品已变，请重选。」。
    /// </summary>
    public ActionResult AutoFillSite(string key)
    {
        if (SiteViewNow is not { } v) return ActionResult.Fail(GameEngine.SiteMissingText);
        return EngineDo(() => E.AutoFillSite(S, v.Id, key, Guid.NewGuid().ToString("N")));
    }

    /// <summary>「开始建造／继续建造」：带这处工地开工（单人原速度，开工后工地页留在中央进度浮窗下）。</summary>
    public Task<ActionResult> StartSiteBuild()
    {
        if (SiteViewNow is not { } v) return Task.FromResult(ActionResult.Fail(GameEngine.SiteMissingText));
        return StartAction(ActionRequest.BuildSite(v.RecipeId, v.Id), Guid.NewGuid().ToString("N"));
    }

    /// <summary>「拆除设施」：0 分钟退回实际已投材料到本区地面并移除工地；工地页随之按返回规则关闭。</summary>
    public ActionResult DemolishSite()
    {
        if (SiteViewNow is not { } v) return ActionResult.Fail(GameEngine.SiteMissingText);
        return EngineDo(() => E.DemolishSite(S, v.Id, Guid.NewGuid().ToString("N")));
    }

    /// <summary>工地页绑定的工地仍在当前区。</summary>
    private bool SiteBound() => SiteViewNow != null;

    /// <summary>
    /// 每次刷新前：工地页绑定的工地已不在当前区（完工移除、拆除、离开该区）——清掉绑定与数量窗，按原返回规则关这一层、恢复下面合法的一层（同床垫检查层 Q1044）。
    /// 数量窗所选材料已投齐或没来源时收起数量窗。
    /// </summary>
    private void ReconcileSitePanel()
    {
        if (State == null) return;
        if (Panel == SitePanel && !SiteBound())
        {
            SiteAt = null;
            SiteQtyItem = null;
            var next = _chain.Count > 0 ? PopRestorable() : null;
            Panel = next;
            if (next != null) RestorePanel(next);
            if (_chain.Count == 0) _chainAt = null;
            if (next == null && Selected.Kind == SelectionKind.None) DetailTab = DetailTab.Character;
        }
        if (SiteQtyItem is string item && (SiteViewNow is not { } v || E.SiteInvestMax(S, v.Id, item, CompanionSupply) < 1)) SiteQtyItem = null;
        if (SitePickRecipe is string r && (Panel != "craft" || E.SitesForRecipeHere(S, r).Count < 2)) SitePickRecipe = null;
    }
}
