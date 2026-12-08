using Microsoft.AspNetCore.Components;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>B50b2：牌组所在的界面（收展后回焦由该处渲染后取走）。</summary>
public enum DeckHost { Ground, Party, Seal }

/// <summary>收展后要回焦的开关：所在界面、组键与选择器。</summary>
public sealed record DeckFocusTarget(DeckHost Host, string DeckKey, string Selector);

/// <summary>
/// B50b2 清单容器（遗物／认领箱、回收箱、封存栏、远征物资窗当前节点地面）牌组里的一行：Item 是这一行原按钮绑定的真实一堆（Q849），
/// Label 是行文字（数量已按正面总数／成员自身数量换好），Deck 是「牌组 · n张」「展开」或「堆叠」（没有为 null），Member 表示展开后的成员行。
/// </summary>
public sealed record DeckRow(ItemInstance Item, string Label, RenderFragment? Deck, bool Member);

/// <summary>
/// B50b2 地面与清单容器牌组的会话状态（S14 Q717「每组收展态仅存UI会话，以真实owner＋itemId＋卡侧记；新会话默认收叠」，Q758、Q1199、Q1200、Q1201）。
/// 收展键与柜子共用 <see cref="DeckOpen"/>（同一 owner＋物品＋卡侧是同一组）；只改视图，不选卡、不移动、不推进世界。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>Q1199：玩家在展开的地面牌组里明确点选的那一批（真实批次键）；只有它仍等于 <see cref="SelectedBatchKey"/> 时才算手选。</summary>
    private string? _handBatch;

    /// <summary>收展后要回焦的开关（S14 Q717「切换焦点回同组相应开关」）：所在界面与选择器；该界面渲染后取走一次。</summary>
    public DeckFocusTarget? DeckFocus { get; set; }

    /// <summary>
    /// 当前选中的物品组批次是玩家在展开的地面牌组里明确点选的（S06 Q1199：视为 Q858 明确手选；收叠正面、叠卡后层与系统默认首批都不算）。
    /// </summary>
    public bool BatchHandPicked => _handBatch != null && Selected.Kind == SelectionKind.ItemGroup && _handBatch == SelectedBatchKey;

    /// <summary>展开地面牌组后点某一批（Q1199）：选中这一物品组并记为明确手选这一批。只影响「丢弃」范围；拖取、食用与卡角箭头仍按整组先到期（Q606）。</summary>
    public void PickDeckBatch(string owner, string itemId, string batchKey)
    {
        PickBatch(owner, itemId, batchKey);
        _handBatch = batchKey;
        Notify();
    }

    /// <summary>
    /// 地面与清单容器牌组的「展开」／「堆叠」（S14 Q717）：只改视图；焦点回同组相应开关（展开后回第一张的「堆叠」，堆叠后回「展开」）。
    /// 收起时若选中的是本组里明确手选的那一批，回到默认批（被选的成员卡已收起，开发假设：收叠正面按整组）。
    /// </summary>
    public void ToggleListDeck(string deckKey, DeckHost host)
    {
        var open = !_deckOpen.Remove(deckKey);
        if (open) _deckOpen.Add(deckKey);
        else if (BatchHandPicked && $"{Selected.Owner}|{Selected.Id}|" is var prefix && deckKey.StartsWith(prefix)
                 && E.BatchesOf(S, Selected.Owner, Selected.Id).FirstOrDefault(b => b.Key == SelectedBatchKey) is { } picked
                 && E.CardSideOf(picked.Stacks[0]) == (deckKey.Length > prefix.Length ? deckKey.Substring(prefix.Length) : null))
        {
            SelectedBatchKey = null;
            _handBatch = null;
        }
        DeckFocus = new DeckFocusTarget(host, deckKey, $"[data-deck=\"{deckKey}\"] [data-pt={(open ? "deck-collapse" : "deck-expand")}]");
        Notify();
    }

    /// <summary>组消失时清掉它的本地视图键（S14 Q717「组消失清本地视图键」）。</summary>
    public void ForgetDeck(string deckKey) => _deckOpen.Remove(deckKey);

    /// <summary>地面某组此刻画出的可拖卡数：有收展键且展开时为成员数，其余 1（收叠正面或单成员）；B63a2：被共享筛选隐藏的组为 0（S14 D10）。</summary>
    public int GroundDeckVisible(ListDeck d) =>
        ShelfFilter.Count > 0 && !ShelfFilter.Contains(E.ShelfCategory(d.ItemId)) ? 0 : d.Toggle && DeckOpen(d.DeckKey) ? d.Members.Count : 1;

    /// <summary>
    /// 地面同区拖到插入线（S14 Q1200 A）：被拖的卡所在组整组作为一个手排单位移动，插入线位置按当前画出的卡换算成手排下标；其余组相对位置不变。
    /// 随身与非地面区沿原单卡排序。
    /// </summary>
    private InstantRequest GroundDeckReorder(InstantRequest r)
    {
        if (r.Zone != S.Ground || r.CardKeys != null) return r;
        var decks = E.GroundDecks(S, r.Zone);
        var mine = decks.FirstOrDefault(d => d.Keys.Contains(r.CardKey));
        if (mine == null) return r;
        var units = decks.Select(d => (d.DeckKey, (IReadOnlyList<string>)d.Keys, GroundDeckVisible(d))).ToList();
        var index = GameEngine.DeckDropIndex(units, mine.DeckKey, r.Index, E.OrderedCards(S, r.Zone));
        var block = InstantRequest.ReorderDeck(r.Zone, mine.Keys, index);
        block.RequestId = r.RequestId;
        return block;
    }
}
