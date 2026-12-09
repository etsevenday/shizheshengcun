using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B65b 对象检查层导航的网页壳（S10「2026-11-19 D15、D16」、S14 D15-01／D15-02／D16-02／D16-03；02 Q1073 A、Q1074 A、Q1119 A、Q1120 A）：
/// D15 中央加工菜单检查层标题区的路径点上级（重验身份后回那一层并关下层，失效回最近仍合法的父层）；
/// D16 卡下操作窗的「上一件」「下一件」（同一行、同一物品定义的容器按显示顺序切换，切换前重验，目标失效就留在当前详情）。
/// 全部只是界面状态，不改存档、不推进时间。
/// </summary>
public sealed partial class GameSession
{
    // ───────────── D15 ─────────────

    /// <summary>
    /// D15：中央加工菜单此刻检查层的路径（内核 <see cref="GameEngine.InspectPath"/>，无「加工位」段）——锅页「火堆 › 金属锅」、锅内内容「火堆 › 金属锅 › 生肉」、
    /// 直烤内容「火堆 › 生肉」；火堆本层（主层与停在加工位）只有一段即标题本身（沿 Q587 不重复标题），返回 null。
    /// </summary>
    public List<FireCrumb>? FireMenuPath()
    {
        if (State == null || FireMenu is not { Dead: false } m || m.Slot is not int k || !m.Open) return null;
        var slots = E.FireSlots(S, m.FireKey);
        if (k >= slots.Count || slots[k] is not ItemInstance occ || occ.InstanceId != m.SlotItem) return null;
        ItemInstance? target = occ;
        string? liquid = null;
        if (m.Inner is { } inner && E.IsPot(occ))
        {
            if (inner.Kind == SelectionKind.PotLiquid) liquid = inner.Id;
            else if (inner.InstanceId is int fid && E.FindItem(S, fid) is ItemInstance f) target = f;
            else return null;
        }
        var path = E.InspectPath(S, m.FireKey, target, liquid);
        return path is { Count: >= 2 } ? path : null;
    }

    /// <summary>
    /// D15（Q1073 A「点上级打开该层并关下层」、S10 D15「点击时按原身份、位置、归属与权限重验，父链失效回最近仍合法的父层」）：
    /// 点路径的「火堆」段回火堆本层（关锅与内容层）；点锅段先重验这一位里仍是同一口锅（实例号相同），是就回锅页（关内容层），否则回火堆本层——
    /// 不改认同名的另一口锅或另一座火堆。下层草稿沿 <see cref="FireMenuGoLevel"/> 原关闭规则（换目标清来源与数量）。
    /// </summary>
    public void FireMenuCrumb(FireCrumb c)
    {
        if (State == null || FireMenu is not { Dead: false } m) return;
        if (c.Kind == "pot")
        {
            var slots = E.FireSlots(S, m.FireKey);
            if (m.Slot is int k && k < slots.Count && slots[k] is ItemInstance occ && E.IsPot(occ)
                && occ.InstanceId == c.InstanceId && m.SlotItem == occ.InstanceId && m.Open)
            {
                FireMenuGoLevel(2);
                return;
            }
        }
        FireMenuGoLevel(0);
    }

    // ───────────── D16 ─────────────

    /// <summary>D16：卡下操作窗里这件容器同一行、同一物品定义的候选（本行此刻的排序；内核 <see cref="GameEngine.RowPeers"/>）。</summary>
    public List<ItemInstance> RowPeersOf(ItemInstance it) =>
        State == null ? new List<ItemInstance>() : E.RowPeers(S, it, ShelfSortOf(it.Owner));

    /// <summary>
    /// D16 切到同一行的另一件（「上一件」「下一件」）：按此刻状态重验——当前件仍是选中的那件、仍在原行，卡下操作窗是最高输入层，
    /// 目标仍是同一行同一定义的候选（实例号相同）；任一不成立就不切换，留在当前详情并刷新候选（S10 D16「不以同名或同位置的新件代替」）。
    /// 合法就同玩家点那张卡（<see cref="Select"/>：清上件未提交的数量、去向、食饮与丢弃草稿）；目标收在地面收叠牌组里时先展开该组，让它的卡在行里可见。
    /// </summary>
    public bool SwitchPeer(int currentId, int targetId)
    {
        if (State == null || !CardPopShown || PendingUseFor != null || PendingChoice != null || CityBrowsing || S.Progress.Dead) { Notify(); return false; }
        if (Selected.Kind != SelectionKind.Tool || Selected.InstanceId != currentId || E.FindItem(S, currentId) is not ItemInstance cur || cur.Owner != Selected.Owner)
        {
            Notify();
            return false;
        }
        var peers = RowPeersOf(cur);
        var target = peers.FirstOrDefault(p => p.InstanceId == targetId);
        if (target == null || target.InstanceId == currentId) { Notify(); return false; }
        if (target.Owner == S.Ground
            && E.GroundDecks(S, target.Owner).FirstOrDefault(d => d.Toggle && d.Items.Any(i => i.InstanceId == target.InstanceId)) is { } deck
            && deck.Front.InstanceId != target.InstanceId)
            _deckOpen.Add(deck.DeckKey);
        var forward = peers.IndexOf(target) > peers.FindIndex(p => p.InstanceId == currentId);
        Select(new Selection { Kind = SelectionKind.Tool, Id = target.ItemId, Owner = target.Owner, InstanceId = target.InstanceId });
        // 试玩修复 1、2：渲染后把新选中的卡滚进行内可见区（卡下操作窗锚在它上面），焦点给同一方向按钮；到头（该方向已禁用）就给另一方向
        PeerRevealPending = forward
            ? new[] { PeerFocusNext, PeerFocusPrev, PeerFocusPop }
            : new[] { PeerFocusPrev, PeerFocusNext, PeerFocusPop };
        return true;
    }

    /// <summary>
    /// B65b 试玩修复 1、2：切换后的待办——GameScreen 渲染后调 survivalPop.peerReveal：先把 #card-sel 滚进可见区，再按顺序把焦点给第一个可用的按钮
    /// （同方向「下一件」／「上一件」→ 另一方向 → 卡下操作窗本身），读一次即清。
    /// </summary>
    public string[]? PeerRevealPending { get; set; }

    public const string PeerFocusNext = ".card-pop [data-pt=peer-next]";
    public const string PeerFocusPrev = ".card-pop [data-pt=peer-prev]";
    public const string PeerFocusPop = ".card-pop .cact";

    /// <summary>
    /// D16（Q1119 A）：火堆加工菜单锅页切到同一座火堆里同一定义的另一口锅——火堆原规则最多一口锅，候选至多一件、按钮不出；
    /// 留着与卡下操作窗同一入口形状，重验仍在这一座的加工位后同点那一位（<see cref="FireMenuPickSlot"/>，换目标清旧草稿）。
    /// </summary>
    public bool FireMenuPeer(int targetPotId)
    {
        if (State == null || FireMenu is not { Dead: false } m || !FireMenuTop) return false;
        var slots = E.FireSlots(S, m.FireKey);
        var k = slots.FindIndex(x => x != null && x.InstanceId == targetPotId && E.IsPot(x));
        if (k < 0 || m.Slot == k) { Notify(); return false; }
        FireMenuPickSlot(k);
        return true;
    }
}
