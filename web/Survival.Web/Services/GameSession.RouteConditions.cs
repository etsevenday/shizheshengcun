namespace Survival.Web.Services;

/// <summary>
/// B69a1 路线「通行条件」的定位（S02 §D36「点条件仅看或定位，不能代做清障、战斗、交付、开路或移动」；02 Q1080 按 A；次要口径⑤按 A）。
/// 只有未满足的当前地点探索行有「定位」：收起地图，把当前地点卡滚到可见、高亮并给焦点（做法同书签定位的设施分支 <see cref="LocateBookmark"/>）。
/// 只看：0 分钟、不移动、不开始探索、不选中卡、不弹操作窗。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>当前地点卡的选择器（data-pt 钩子，试玩脚本同用）。</summary>
    public const string HereCardSelector = "[data-pt=here-card]";

    /// <summary>按通行条件定位到的当前地点（高亮用；换选中、开面板、换地点即不再显示）。</summary>
    public string? RouteLocated { get; private set; }

    /// <summary>当前地点卡此刻是否带通行条件定位高亮（只认人还在那个地点）。</summary>
    public bool HereCardLocated => State != null && RouteLocated != null && RouteLocated == S.CurrentLocation;

    /// <summary>
    /// 通行条件「定位」：重验目标就是人物真实所在地点（不是就什么都不做），整条面板链收起（地图连同下面压着的页一起收，地点卡才露出来），
    /// 清选中与浮窗，记高亮，渲染后由 GameScreen 交 app.js 滚到可见并给焦点。
    /// </summary>
    public void LocateRouteCondition(string nodeId)
    {
        if (State == null || nodeId != S.CurrentLocation) return;
        CloseAllPanels();
        ClearSelectionSilently();
        Pop = null;
        RouteLocated = nodeId;
        BookmarkReveal = HereCardSelector;
        Notify();
    }
}
