using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B50b1 安全屋柜子按组存取的会话状态（S06 Q670「同行数量草稿互不串」、Q716 明细默认收起、S14 Q717「每组收展态仅存UI会话，以真实owner＋itemId＋卡侧记；
/// 关闭重开可保留本会话同组状态，新会话默认收叠」）。只在会话内，读档／新局／回标题清空；看数量、展开明细或牌组都不改游戏状态。
/// 组级按钮只用当前草稿数量提交一次（带独立件计划快照），不自动缩量或改去向。
/// </summary>
public sealed partial class GameSession
{
    private readonly Dictionary<string, string> _cabQty = new();
    private readonly HashSet<string> _cabDetails = new();
    private readonly HashSet<string> _deckOpen = new();

    /// <summary>收展牌组后要把焦点移到的元素选择器（S14 Q717「切换焦点回同组相应开关」）；渲染后由面板取走。</summary>
    public string? CabinetFocus { get; set; }

    private void ResetCabinetUi()
    {
        _cabQty.Clear();
        _cabDetails.Clear();
        _deckOpen.Clear();
        CabinetFocus = null;
    }

    /// <summary>这一组的数量草稿原文（默认「1」，Q670「初选默认1」）。</summary>
    public string CabinetQtyText(CabinetGroupView g) => _cabQty.TryGetValue(g.Key, out var t) ? t : "1";

    /// <summary>输入框改数量：只留数字（非法时由按钮写「请输入1到{最大值}之间的整数。」，不自动改成合法值）。</summary>
    public void SetCabinetQty(CabinetGroupView g, string text)
    {
        _cabQty[g.Key] = new string((text ?? "").Where(char.IsDigit).ToArray());
        Notify();
    }

    /// <summary>−／＋：整数步长 1，下限 1、上限为该组可移数（Q670）。</summary>
    public void StepCabinetQty(CabinetGroupView g, int k)
    {
        var n = int.TryParse(CabinetQtyText(g), out var v) ? v : 0;
        _cabQty[g.Key] = Math.Clamp(n + k, 1, Math.Max(1, g.Movable)).ToString();
        Notify();
    }

    /// <summary>「批次明细」开着（Q716 默认收起；「存取明细」随它一起收展，Q854）。</summary>
    public bool CabinetDetailsOpen(CabinetGroupView g) => _cabDetails.Contains(g.Key);

    public void ToggleCabinetDetails(CabinetGroupView g)
    {
        if (!_cabDetails.Remove(g.Key)) _cabDetails.Add(g.Key);
        Notify();
    }

    /// <summary>牌组是否展开（会话键＝owner|itemId|卡侧）。</summary>
    public bool DeckOpen(string deckKey) => _deckOpen.Contains(deckKey);

    /// <summary>「展开」／「堆叠」：只改视图，不选卡、不移动（S14 Q717）；焦点回同组相应开关。</summary>
    public void ToggleDeck(string deckKey)
    {
        var open = !_deckOpen.Remove(deckKey);
        if (open) _deckOpen.Add(deckKey);
        CabinetFocus = $"[data-deck-key=\"{deckKey}\"] [data-pt={(open ? "deck-collapse" : "deck-expand")}]";
        Notify();
    }

    /// <summary>
    /// 组级按钮（放进柜子／取到随身／取到屋内地面）：按当前数量草稿提交一次组级请求，独立件带玩家看到的那份计划快照 shownStamp
    /// （提交重算不同整次拒「物品已变，请重选。」，不偷换成新前卡）。成功后该组数量回到默认 1；失败保留草稿，原因走原提示条。
    /// </summary>
    public ActionResult CabinetGroupDo(CabinetGroupView g, CabinetTarget t, string? shownStamp)
    {
        var n = int.TryParse(CabinetQtyText(g), out var v) ? v : 0;
        var stamp = shownStamp;
        var req = t == CabinetTarget.Store
            ? InstantRequest.StoreCabinetGroup(g.Owner, g.ItemId, g.Side, n, stamp)
            : InstantRequest.TakeCabinetGroup(g.Owner, g.ItemId, g.Side, n, t == CabinetTarget.TakeCarried ? ItemInstance.Carried : S.Ground, stamp);
        var res = Instant(req);
        if (res.Ok) _cabQty.Remove(g.Key);
        return res;
    }
}
