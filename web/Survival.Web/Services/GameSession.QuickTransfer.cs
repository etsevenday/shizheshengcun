using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B63a1 右键与卡缘长按快速转移（S07「2026-11-19 交互融合 D1 右键与卡缘长按」、文首「2026-12-08 B63a1 收起牌组与展开批次的快捷转移」Q1208 B／Q1209 B；
/// S06「交互融合 D1 地面与随身快捷转移」；S14 D1-01—04 与文首 B63a1 验收）。只管当前区地面与本人随身两行的普通物品卡。
/// <list type="bullet">
/// <item>右键（<see cref="QuickOne"/>）：与这张卡的三角箭头同一个 0 分钟移物事务、同一方向（地面→随身、随身→当前区地面），移 1 份／1 件；
/// 可堆叠物沿 Q606 整组先到期（Q1209 B：展开的成员卡、随身叠卡后层都一样）；独立件、锅、水瓶按这一件实例；收起的独立件牌组只转正面那一件（Q1208 B）。</item>
/// <item>卡缘长按（<see cref="QuickHoldBegin"/> 起按时绑定，<see cref="QuickHoldStep"/> 每次转 1 份）：可堆叠物在按下时按 Q606 整组顺序定出首个真实可转批次，
/// 该批至少两份可转才接管（Q1059 A、Q1209 B），之后只转这一批，用尽、组里下一份不再是这一批或失败即停；
/// 地面收起的独立件牌组（Q1208 B）按下时记下本组真实成员顺序（第一件是当时的正面），逐件往随身移，下一原成员不在原处或移不动即停；单件不接管。
/// 每次转前按当时实物重验（同一事务），输入层失效（对白、进度遮罩、局部盘、数量框、战斗、菜单等）即停且本次手势不再提交。</item>
/// </list>
/// 节奏（400 毫秒首次、之后每 100 毫秒至多一次）、起拖／松手／离开卡缘／失焦等手势判定在 wwwroot/js/drag.js。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>按下时绑定的一次卡缘长按。</summary>
    private sealed class QuickHold
    {
        public int Token;
        /// <summary>绑定时的实际地图（当前地面 owner）；换了即停。</summary>
        public string Ground = "";
        public string Owner = "";
        public string ItemId = "";
        public string? Side;
        public bool ToCarried;
        /// <summary>可堆叠物：锁定的真实批次键（<see cref="GameEngine.BatchKeyOf"/>）；独立件牌组为 null。</summary>
        public string? Batch;
        /// <summary>独立件牌组：起按时的成员实例（牌组顺序，第一件是当时的正面）。</summary>
        public List<int>? Pieces;
        public int Next;
        /// <summary>已处理到的步号（同一步重放不重复移动）。</summary>
        public int LastSeq;
    }

    private QuickHold? _quickHold;
    private int _quickSeq;

    /// <summary>
    /// 地面与随身两行此刻接收右键／长按（S14「D1—D3 界面与验收」「两者输入仍受当前最高层约束」、Q1030）：没有对白、中央进度遮罩、居中局部盘（含卡下操作窗）、数量框、
    /// 菜单、战斗、特写播放、结束记录、强制整理、鸟瞰浏览。顶栏面板只盖①②两行，地面与随身仍可整理（同三角箭头），不在此列。
    /// </summary>
    public bool QuickInputOpen =>
        State != null && !S.Progress.Dead && !InBattleUi && !DialogueLocked && !MenuOpen && !BattleMenuOpen && !ProgressLock && !PlaybackActive
        && EndedLog == null && !LocalDiskOpen && PendingDrop == null && SiteQtyItem == null && !OverflowPending && !DuplicateWeaponsPending && !CityBrowsing;

    /// <summary>卡片上的快速转移键（ItemShelf 的 data-quick）：可堆叠物整组「g|{区}|{物品}|{卡侧}」，单件「p|{实例}」，地面收起的独立件牌组正面「d|{正面实例}」。</summary>
    public static string QuickStackKey(string owner, string itemId, string? side) => $"g|{owner}|{itemId}|{side}";
    public static string QuickPieceKey(int instanceId) => $"p|{instanceId}";
    public static string QuickDeckKey(int frontInstanceId) => $"d|{frontInstanceId}";

    private sealed record QuickRef(char Kind, string Owner, string ItemId, string? Side, ItemInstance? Piece);

    /// <summary>解析快速转移键；来源不在随身或当前地面（或已不在）为 null。</summary>
    private QuickRef? ParseQuick(string key)
    {
        if (State == null || string.IsNullOrEmpty(key) || key.Length < 3 || key[1] != '|') return null;
        var kind = key[0];
        if (kind == 'g')
        {
            var parts = key.Split('|');
            if (parts.Length != 4) return null;
            var owner = parts[1];
            if (owner != ItemInstance.Carried && owner != S.Ground) return null;
            return new QuickRef('g', owner, parts[2], parts[3].Length == 0 ? null : parts[3], null);
        }
        if ((kind == 'p' || kind == 'd') && int.TryParse(key.Substring(2), out var id) && E.FindItem(S, id) is { } it
            && (it.Owner == ItemInstance.Carried || it.Owner == S.Ground) && !E.Item(it.ItemId).IsStackable)
            return new QuickRef(kind, it.Owner, it.ItemId, null, it);
        return null;
    }

    /// <summary>
    /// 右键一次（S07 D1「右键点合格卡片本体移 1 份／1 件」、S14 D1-01）：同这张卡三角箭头的转移事务与方向；输入层不接收时什么也不做（返回 null）。
    /// 失败照原事务的原因反馈（结果提示），不选卡、不开数量框、不推进时间。
    /// </summary>
    public ActionResult? QuickOne(string key)
    {
        if (!QuickInputOpen || ParseQuick(key) is not { } q) return null;
        if (q.Piece != null) return TransferOne(q.Owner, q.ItemId, q.Piece.InstanceId);
        // BM5b2（Q606）：可堆叠物按所点卡侧的物品组转 1 份（同卡角箭头 TransferOne → TransferGroup）
        return TransferGroup(q.Owner, q.ItemId, q.Side, 1, q.Owner != ItemInstance.Carried);
    }

    /// <summary>
    /// 卡缘按下（S07 D1「起按时绑定实际来源区、物品身份、批次和本次可用范围」）：能接管时返回本次长按的令牌（&gt;0），不能接管（单件、该批不足两份、输入层不接收）为 0——
    /// 此时这次按压仍是原卡片点击或原拖拽。只绑定，不移物。
    /// </summary>
    public int QuickHoldBegin(string key)
    {
        _quickHold = null;
        if (!QuickInputOpen || ParseQuick(key) is not { } q) return 0;
        var hold = new QuickHold { Ground = S.Ground, Owner = q.Owner, ItemId = q.ItemId, Side = q.Side, ToCarried = q.Owner != ItemInstance.Carried };
        if (q.Kind == 'g')
        {
            // Q1059 A、Q1209 B：按 Q606 整组顺序（最早有效到期在前）定出首个真实可转批次，这一批至少两份可转才接管
            var stacks = E.GroupStacks(S, q.Owner, q.ItemId, q.Side);
            if (stacks.Count == 0) return 0;
            var batch = GameEngine.BatchKeyOf(stacks[0]);
            if (stacks.Where(i => GameEngine.BatchKeyOf(i) == batch).Sum(i => i.Count) < 2) return 0;
            hold.Batch = batch;
        }
        else if (q.Kind == 'd' && q.Owner == S.Ground)
        {
            // Q1208 B：地面收起的独立件牌组——起按时的真实成员按本组原顺序（第一件是当时的正面）；本组至少两件可转才接管
            var deck = E.GroundDecks(S, q.Owner).FirstOrDefault(d => d.Items.Any(i => i.InstanceId == q.Piece!.InstanceId));
            if (deck is not { Toggle: true } || DeckOpen(deck.DeckKey)) return 0;
            if (deck.Items.Count(i => i.ReservedBy == null && !E.IsLocked(S, i) && !E.IsDeployed(S, i)) < 2) return 0;
            hold.Pieces = deck.Items.Select(i => i.InstanceId).ToList();
        }
        else return 0;   // 单件卡的快速操作走右键或原箭头（S07 D1）
        hold.Token = ++_quickSeq;
        _quickHold = hold;
        return hold.Token;
    }

    /// <summary>
    /// 长按到点转 1 份（S07 D1「每次转前重验原来源、可用份数、容量、权限和主层锁」）：返回 true 表示这一份已转、可以接着按节奏转下一份；
    /// false 表示本次长按到此为止（批次用尽或变了、原成员取完或不在原处、事务失败、输入层不接收、换了地图）——之后同一手势不再提交。
    /// seq 是本次手势的步号，同一步重放不重复移动。
    /// </summary>
    public bool QuickHoldStep(int token, int seq)
    {
        var h = _quickHold;
        if (h == null || h.Token != token) return false;
        if (seq <= h.LastSeq) return true;
        h.LastSeq = seq;
        if (!QuickInputOpen || State == null || S.Ground != h.Ground) return EndHold();
        var requestId = $"quick-{token}-{seq}-{Guid.NewGuid():N}";
        ActionResult res;
        if (h.Batch != null)
        {
            // 组里下一份（Q606 顺序）仍是锁定的这一批才转；别的批次不接着转（Q1209 B「当次长按不转入别的批次」）
            var stacks = E.GroupStacks(S, h.Owner, h.ItemId, h.Side);
            if (stacks.Count == 0 || GameEngine.BatchKeyOf(stacks[0]) != h.Batch) return EndHold();
            res = TransferGroup(h.Owner, h.ItemId, h.Side, 1, h.ToCarried, requestId);
        }
        else
        {
            // Q1208 B：按起按时的原成员顺序，下一件仍在原地面才转；新入组或占到旧位置的同名实例不接着转
            if (h.Pieces == null || h.Next >= h.Pieces.Count) return EndHold();
            var id = h.Pieces[h.Next];
            if (E.FindItem(S, id) is not { } it || it.Owner != h.Owner) return EndHold();
            var r = InstantRequest.Pickup(id, 1);
            r.RequestId = requestId;
            res = Instant(r);
            if (res.Ok) h.Next++;
        }
        return res.Ok || EndHold();
    }

    /// <summary>松手、离开卡缘、取消、失焦等（drag.js）：结束这次长按。</summary>
    public void QuickHoldEnd(int token)
    {
        if (_quickHold?.Token == token) _quickHold = null;
    }

    private bool EndHold()
    {
        _quickHold = null;
        return false;
    }

    /// <summary>
    /// 开发：B63a1 快速转移组（只造起点）。当前地面放野果两批（新鲜度 8%×3、100%×5，S14 B63a1 Q1209 验收）、木材 3（D1-01）；
    /// Q1208 验收的两只水瓶用开局营地地面原有的那两只（收起成「牌组 · 2张」）。
    /// </summary>
    public string DebugQuickKit()
    {
        if (State == null) return "";
        var early = E.CreateItems(S, "berry", 3, S.Ground).Single();
        early.ShelfFullMinutes = 1440;
        early.ExpiresAt = S.GameMinute + 116;   // 116／1440 → 8%（Q1020 向下取整）
        E.CreateItems(S, "berry", 5, S.Ground);
        E.CreateItems(S, "wood", 3, S.Ground);
        E.UpdateFlags(S);
        return "开发：快速转移组——地面野果两批（新鲜度8%×3、100%×5）、木材3";
    }
}
