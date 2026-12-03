using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B45「设施加工移至中央次级菜单、右栏只读」（S14「2026-11-12 用户直接裁定：设施加工改在中央次级菜单操作」、Q542—Q548、Q556—Q562）：
/// 火堆／柴炉卡点击打开中央加工菜单（一级面板 "fire"，盖住中部四轨），菜单自己记住设施地点／区域／身份、工位、锅与内容、来源与数量草稿，
/// 不从右栏当前显示对象取执行目标；右栏只做只读同步（<see cref="SyncRight"/>）。B35a1（Q795 B）起工坊汇总卡与「选择设施」盘撤掉，每座设施一张卡直接进入。
/// 全部只是界面状态，不进存档；关闭、换区、战斗、读档等清空。
/// </summary>
public sealed partial class GameSession
{
    public const string FireMenuPanel = "fire";

    /// <summary>中央火堆加工菜单的上下文（只在会话内）。</summary>
    public sealed class FireMenuContext
    {
        public string Location { get; init; } = "";
        public string Ground { get; init; } = "";
        /// <summary>B57a（S09 Q981 同区多座火堆／柴炉各按具体实例办理）：这份菜单绑定的那一座火堆的键（首座为区 place，其余为火堆设施 ID）。</summary>
        public string FireKey { get; init; } = "";
        /// <summary>B57a：打开时那一座的火堆设施 ID（首座收起后同区另一座顶上首位也算这处设施失效，不跳相邻实例，Q604）。</summary>
        public string FireId { get; init; } = "";
        /// <summary>明确点开的加工位（0 起）；null = 设施主层。</summary>
        public int? Slot { get; set; }
        /// <summary>进入该加工位时位里的实例（空位为 null），用来发现位里内容变了。</summary>
        public int? SlotItem { get; set; }
        /// <summary>
        /// 已进入位里的内容（锅这一层，或直烤食材／煅烧批这一层）；false = 停在「加工位{序号}」这一层（S14 层级「{设施名} › 加工位{序号} › {锅名} › {内容}」逐级返回）。
        /// </summary>
        public bool Open { get; set; }
        /// <summary>锅里明确点开的水（PotLiquid）或食材（Tool）；null = 锅这一层。</summary>
        public Selection? Inner { get; set; }
        /// <summary>明确选中的原料来源实例（随身或当前地面）；BM5b2（Q642）起为所选来源组此刻的组首（组首用掉／转换后在同组内重配）。</summary>
        public int? SourceId { get; set; }
        /// <summary>BM5b2（S14 Q642）：所选来源行的稳定键（可堆叠物品为来源组键「g:{owner}|{物品}|{卡侧}」，其余「i:{实例}」）。</summary>
        public string? SourceKey { get; set; }
        /// <summary>Q545：通用来源数量草稿（原文，不悄悄取整）。</summary>
        public string Qty { get; set; } = "1";
        /// <summary>「内容已变化，请重新选择。」等一次性提示；下一次明确选择时清掉。</summary>
        public string? Lost { get; set; }
        /// <summary>设施真实消失（「这处设施已无法操作，请关闭后重新选择。」）。</summary>
        public bool Dead { get; set; }
        /// <summary>上次核对时的世界分钟：不是 0 分钟自己操作造成的变化才提示内容已变化。</summary>
        public int Minute { get; set; }
        /// <summary>
        /// B45b（Q582 选 B）：先选空位与来源、该位随后被别处操作占用——保留这份未提交选择（目标仍是这个加工位、来源与数量原样），
        /// 不跟随新内容、不换到另一空位；下一次真实提交才重验并提示「加工位{序号}已被占用，请重新选择。」。玩家明确改选或进入新内容即结束。
        /// </summary>
        public bool Taken { get; set; }
        /// <summary>B45b：菜单里上一次提交被拒的真实原因（下一次明确选择或提交成功时清掉）。</summary>
        public string? Fail { get; set; }
        /// <summary>
        /// B45b（Q588）：选目标或库存变化使已选来源对当前目标不可放入——来源已清掉，这里留该来源的真实拒绝句（显示在底部说明位），
        /// 须另选可用材料；不自动换料／换批／换工位。下一次明确选择时清掉。
        /// </summary>
        public string? SrcWhy { get; set; }
        /// <summary>
        /// BM5b1（S14 Q601）：当前来源是为哪个执行目标选的（<see cref="FireMenuTargetKey"/>；主层未选目标时为 null）。
        /// 明确切到不同工位、打开锅或进入新的内容目标时，与之不同即清旧来源／数量文本／提交意图（<see cref="FireMenuRetarget"/>）。
        /// </summary>
        public string? SourceFor { get; set; }
    }

    /// <summary>B45b（Q582）：菜单自己的放入正在提交（放入加工位／装水／放入食材、煅烧确认），核对时把新内容认作本菜单的放入，不当成“被别处占用”。</summary>
    private bool _fireMenuOwnPut;

    /// <summary>B45b（Q584）：菜单底部数量框的 id（点选来源行后焦点进这里）。</summary>
    public const string FireMenuQtyId = "fm-qty";
    /// <summary>B45b（Q583）：菜单标题（焦点的安全落点）。</summary>
    public const string FireMenuTitleId = "fm-title";
    /// <summary>B45b（Q583）：菜单里加工位卡的 id（0 起）。</summary>
    public static string FireMenuSlotId(int k) => $"fm-slot-{k}";

    public FireMenuContext? FireMenu { get; private set; }

    /// <summary>当前菜单层级：0 设施主层、1 加工位、2 位里的内容（锅，或直烤食材／煅烧批）、3 锅里的水或食材（路径「{设施名} › 加工位{序号} › {锅名} › {内容}」）。</summary>
    public int FireMenuLevel => FireMenu is not { } m ? 0 : m.Inner != null ? 3 : m.Slot == null ? 0 : m.Open && m.SlotItem != null ? 2 : 1;

    /// <summary>
    /// BM5b1（S14 Q602）：中央加工菜单此刻是最高输入层——菜单开着、在最上面（没有被顶栏页盖住），且这一下 Esc 正由它承接（返回上一层或关闭）；
    /// 游戏菜单、对白、就近盘、点火盘、食饮浮窗、数量框等更高层开着时为 false（不让被盖住的菜单抢焦点／消费 Tab）。与 <see cref="EscOwner"/> 同源。
    /// </summary>
    public bool FireMenuTop => State != null && Panel == FireMenuPanel && FireMenu != null && !ProgressLock && EscOwner is EscOwner.FacBack or EscOwner.Panel;

    /// <summary>
    /// BM5b1（S14 Q604）：自动内容变化（取出、内容消失／失效、设施失效）后的焦点修复目标——只在当前焦点因该项消失而失效（落到页面本身）时才交给它，
    /// 仍有效的输入／阅读焦点不被刷新抢走；更高层盖着菜单时不排（<see cref="FireMenuTop"/>）。GameScreen 渲染后读一次即清；同一次有 <see cref="FocusIdPending"/> 时让位。
    /// </summary>
    public string? FocusIdSoftPending { get; set; }

    /// <summary>关闭菜单后待恢复焦点的元素 id（GameScreen 渲染后读一次即清）。</summary>
    public string? FocusIdPending { get; set; }

    /// <summary>
    /// 点火堆／柴炉卡主体（或手工制作「查看火堆 ▸」，Q547）：重验当前区真实火源，打开中央加工菜单两加工位主层，不预选锅或空位、不投料。
    /// 右栏同步该设施只读事实；Guide 沿原「选中火堆」的操作前引导上下文。
    /// </summary>
    public void OpenFireMenu() => OpenFireMenu(null);

    /// <summary>B57a（Q981）：点某一座火堆／柴炉卡打开它自己的加工菜单（fireKey 为空时为当前区第一座，沿旧入口）。</summary>
    public void OpenFireMenu(string? fireKey)
    {
        var key = fireKey ?? S.Ground;
        if (State == null || S.Progress.Dead || InBattleUi || DialogueLocked || E.FireAt(S, key) is not { } fire || fire.Place != S.Ground) return;
        HoverPreview = null;
        // 先建上下文再开面板（OpenPanel 里的 Notify 会核对菜单，没有上下文的 fire 面板视为失效）；已开着时重开回主层
        FireMenu = new FireMenuContext { Location = S.CurrentLocation, Ground = S.Ground, FireKey = fire.Key, FireId = fire.Id, Minute = S.GameMinute };
        OpenPanel(FireMenuPanel);
        if (Panel != FireMenuPanel) { FireMenu = null; return; }
        SyncRightSilently(new Selection { Kind = SelectionKind.Facility, Id = fire.Id });
        Guide("fire");
        PanelFocusPending = true;
        Notify();
    }

    /// <summary>离开火堆菜单（关闭或换到别的面板）：丢未提交草稿；右栏若停在火堆内容或来源上，回到该火堆（仍在）或清空；关闭时焦点回原火堆卡。</summary>
    private void LeaveFireMenu(bool closing)
    {
        var key = FireMenu?.FireKey is { Length: > 0 } k ? k : S.Ground;
        FireMenu = null;
        if (State == null) return;
        var fire = E.FireAt(S, key) is { } f && f.Place == S.Ground ? f : null;
        var fireSel = new Selection { Kind = SelectionKind.Facility, Id = fire?.Id ?? GameEngine.FireIdOf(S.Ground) };
        if (Selected.Kind != SelectionKind.None && Selected.Key != fireSel.Key)
        {
            if (fire != null) { Selected = fireSel; SelectedBatchKey = null; }
            else ClearSelectionSilently();
        }
        if (closing) FocusIdPending = fire != null ? FireCardDomId(fire.Id) : null;
    }

    /// <summary>B57a（Q981）：火堆卡的 DOM id——首座沿旧 fire-card，追加的一座为 fire-card-{序号}（同区多张火堆卡各自一个）。</summary>
    public static string FireCardDomId(string fireId)
    {
        var k = fireId.LastIndexOf(GameEngine.FireSeqSep);
        return k < 0 ? "fire-card" : "fire-card-" + fireId[(k + 1)..];
    }

    /// <summary>B57a（Q981）：卡面「点燃」按钮的 id（首座沿旧 fc-ignite，追加的一座为 fc-ignite-{序号}）。</summary>
    public static string IgniteCardAnchor(string fireId)
    {
        var k = fireId.LastIndexOf(GameEngine.FireSeqSep);
        return k < 0 ? IgniteAnchorCard : IgniteAnchorCard + "-" + fireId[(k + 1)..];
    }

    /// <summary>
    /// B57a（Q981）：此刻界面操作的那一座火堆的键——煅烧投料盘开着用盘的火堆，加工菜单开着用菜单的火堆，右栏选中某座火堆用那一座，否则为当前区第一座。
    /// </summary>
    public string FireKeyNow =>
        Pop is { Kind: "charcoal" } p ? p.Id
        : FireMenu is { FireKey.Length: > 0 } m ? m.FireKey
        : SelectedFireKey;

    /// <summary>B57a（Q981）：右栏选中的那一座火堆的键（首座为区 place，其余为火堆设施 ID）；没选中当前区的火堆时为当前区 place。</summary>
    public string SelectedFireKey =>
        State != null && Selected.Kind == SelectionKind.Facility && E.FireAt(S, Selected.Id) is { } f && f.Place == S.Ground ? f.Key : S.Ground;

    /// <summary>
    /// Q548：右栏同步菜单里明确点击的真实对象——只读，不清就近盘／食饮草稿、不给操作前引导、不记任务、不改中央菜单。
    /// </summary>
    public void SyncRight(Selection sel)
    {
        SyncRightSilently(sel);
        Notify();
    }

    private void SyncRightSilently(Selection sel)
    {
        if (sel.Key != Selected.Key) SelectedBatchKey = null;
        Selected = sel;
        CardPopCovered = false;
        PeekClear();
        if (sel.Kind != SelectionKind.None) DetailTab = DetailTab.Object;
    }

    /// <summary>右栏只读层级路径（FireCrumbs）点前面的层级：只换右栏显示，不改中央菜单、不开操作盘（Q548）。</summary>
    public void ReadOnlyCrumb(Selection sel) => SyncRight(sel);

    private Selection FireSelection => new() { Kind = SelectionKind.Facility, Id = E.FireIdAt(S, FireMenu?.FireKey is { Length: > 0 } k ? k : S.Ground) };

    private static Selection ItemSel(GameEngine e, ItemInstance it) =>
        e.Item(it.ItemId).IsStackable && !it.InFacility && !it.InContainer
            ? new Selection { Kind = SelectionKind.ItemGroup, Id = it.ItemId, Owner = it.Owner }
            : new Selection { Kind = SelectionKind.Tool, Id = it.ItemId, Owner = it.Owner, InstanceId = it.InstanceId };

    /// <summary>明确点菜单里的加工位（0 起）：进入该位（空位为放入目标，有内容为内容层），右栏同步位里的真实对象（空位不伪造详情，仍是设施）。</summary>
    public void FireMenuPickSlot(int k)
    {
        if (FireMenu is not { Dead: false } m || State == null) return;
        var slots = E.FireSlots(S, m.FireKey);
        if (k < 0 || k >= slots.Count) return;
        if (m.Slot != k) m.Qty = "1";
        m.Slot = k;
        m.SlotItem = slots[k]?.InstanceId;
        m.Open = slots[k] != null;   // 点有内容的加工位直接进入位里的内容；Esc／路径「加工位{序号}」再退回这一位
        m.Inner = null;
        m.Lost = null;
        m.Taken = false;   // Q582：明确改选／进入新内容才换目标
        m.Fail = null;
        m.SrcWhy = null;
        FireMenuRetarget();
        SyncRight(slots[k] is ItemInstance it ? ItemSel(E, it) : FireSelection);
    }

    /// <summary>明确点锅里的水或食材：进入内容层（收起来源区），右栏同步该对象。</summary>
    public void FireMenuPickInner(Selection sel)
    {
        if (FireMenu is not { Dead: false } m || m.Slot == null) return;
        m.Open = true;
        m.Inner = sel;
        m.Lost = null;
        m.Taken = false;
        m.Fail = null;
        m.SrcWhy = null;
        FireMenuRetarget();
        SyncRight(sel);
    }

    /// <summary>菜单层级路径：点前面的层级回到那一层（0 主层、1 加工位、2 锅／位里的内容）。</summary>
    public void FireMenuGoLevel(int level)
    {
        if (FireMenu is not { } m || State == null) return;
        var from = FireMenuLevel;
        var left = m.Slot;
        if (level <= 0)
        {
            if (m.Slot != null) m.Qty = "1";
            m.Slot = null;
            m.SlotItem = null;
            m.Open = false;
            m.Inner = null;
        }
        else if (level == 1) { m.Open = false; m.Inner = null; }
        else if (level == 2) m.Inner = null;
        m.Lost = null;
        m.Fail = null;
        m.SrcWhy = null;
        FireMenuRetarget();
        // Q583（选 A）：回父层后键盘焦点回到刚离开的加工位卡（锅里内容回锅这一层时回锅卡）；只聚焦、不执行
        if (level < from && left is int k) FocusIdPending = FireMenuReturnFocus(Math.Max(0, level), k);
        SyncRight(CurrentFireMenuObject());
    }

    /// <summary>
    /// Q583：回到第 level 层后焦点去哪——0／1 层回刚离开的加工位卡，2 层（锅这一层）回该位里的锅卡；对象已不在则回最近合法父层：
    /// 加工位卡（菜单固定两个加工位），连加工位都没有时回菜单标题。不自动选相邻实例。
    /// </summary>
    private string FireMenuReturnFocus(int level, int k)
    {
        if (FireMenu is not { Dead: false } m) return FireMenuTitleId;
        var slots = E.FireSlots(S, m.FireKey);
        if (k < 0 || k >= slots.Count) return FireMenuTitleId;
        if (level >= 2 && slots[k] is ItemInstance it && E.IsPot(it)) return $"#{FireMenuSlotId(k)} .pc-head";
        return FireMenuSlotId(k);
    }

    /// <summary>Esc／「返回」：退一层（锅里内容→锅→加工位→主层）。</summary>
    public void FireMenuBack() => FireMenuGoLevel(FireMenuLevel - 1);

    /// <summary>当前层对应的真实对象（右栏同步用）：主层与空位为设施本身。</summary>
    private Selection CurrentFireMenuObject()
    {
        if (FireMenu is not { } m) return FireSelection;
        if (m.Inner is { } inner) return inner;
        if (m.Slot is int k && E.FireSlots(S, m.FireKey) is var slots && k < slots.Count && slots[k] is ItemInstance it) return ItemSel(E, it);
        return FireSelection;
    }

    /// <summary>明确点原料来源行：只选这个来源批次（不转移），数量回 1，右栏同步该来源。</summary>
    public void FireMenuPickSource(ItemInstance it)
    {
        if (FireMenu is not { Dead: false } m) return;
        // Q588：对当前目标不可放入的材料不能被设为来源（鼠标、触屏、键盘一律在这里同源拒绝），不选、不改已有合法来源
        if (FireMenuBlockWhy(it) != null) return;
        var key = FireMenuSourceKey(it);
        if (m.SourceId == null || m.SourceKey != key) m.Qty = "1";
        m.SourceId = it.InstanceId;
        m.SourceKey = key;
        m.SourceFor = FireMenuTargetKey();
        m.Lost = null;
        m.Fail = null;
        m.SrcWhy = null;
        var sel = ItemSel(E, it);
        SyncRightSilently(sel);
        if (sel.Kind == SelectionKind.ItemGroup) SelectedBatchKey = GameEngine.BatchKeyOf(it);
        // Q584（选 A）：明确点选来源行后，焦点进入当前动作的数量框（框可编辑时），Enter 按最新合法数量与该次投放按钮同源提交
        if (FireMenuTarget(out var slot, out var pot) && slot != null && !(E.IsBusy(S) || Running)
            && (m.Taken || FireMenuMaxFor(it, slot, pot, out var why) > 0 && why == null))
            FocusIdPending = FireMenuQtyId;
        Notify();
    }

    /// <summary>
    /// BM5b1（Q601）：当前层的执行目标键——主层（没有目标）为 null；空位（含 Q582 保留草稿的被占位）「slot:{k}」；锅这一层「pot:{k}:{锅实例}」；
    /// 其余没有来源区的层（有内容的加工位、直烤／煅烧内容、锅里的水或食材）各自一键，进入即算换了执行目标。
    /// </summary>
    private string? FireMenuTargetKey()
    {
        if (FireMenu is not { } m) return null;
        if (FireMenuTarget(out var slot, out var pot))
            return slot is not int k ? null : pot != null ? $"pot:{k}:{pot.InstanceId}" : $"slot:{k}";
        return $"view:{m.Slot}:{m.SlotItem}:{m.Inner?.Key}";
    }

    /// <summary>
    /// BM5b1（S14 Q601）：明确换层后核对来源草稿——来源是为别的目标选的（含回到主层），清旧来源、数量文本回原默认 1、清旧提交意图；
    /// 主层先选、尚未绑定目标的来源在第一次明确进入目标时绑定到它（沿 Q588 先选来源再选目标，对新目标不可放入时由核对清掉并给原因）。
    /// 只在玩家明确的层级操作里调用；右栏只读同步、悬停、改同一动作数量、内容变化核对都不经过这里。
    /// </summary>
    private void FireMenuRetarget()
    {
        if (FireMenu is not { } m) return;
        var key = FireMenuTargetKey();
        if (m.SourceId == null) { m.SourceFor = null; return; }
        if (m.SourceFor == null) { m.SourceFor = key; return; }
        if (m.SourceFor == key) return;
        m.SourceId = null;
        m.SourceFor = null;
        m.Qty = "1";
        m.Taken = false;
        m.Fail = null;
        m.SrcWhy = null;
    }

    /// <summary>
    /// 当前层来源区的放入目标：主层没有目标（slot＝null，仍列来源）；加工位层的空位（或 Q582 被别处占用、保留草稿的那一位）为 (k, null)；
    /// 锅这一层为 (k, 锅)。其余层（停在有内容的加工位、直烤／煅烧内容、锅里的水或食材）没有来源区，返回 false。
    /// </summary>
    public bool FireMenuTarget(out int? slot, out ItemInstance? pot)
    {
        slot = null;
        pot = null;
        if (FireMenu is not { Dead: false } m || State == null || m.Inner != null) return false;
        if (m.Slot is not int k) return true;
        var slots = E.FireSlots(S, m.FireKey);
        var occ = k < slots.Count ? slots[k] : null;
        slot = k;
        if (occ == null || m.Taken) return true;
        if (m.Open && E.IsPot(occ)) { pot = occ; return true; }
        return false;
    }

    /// <summary>
    /// B45b（Q588）：这份材料对当前明确目标是否不可放入——不可放入时返回该行原真实拒绝句（同源预演 <see cref="FireMenuMaxFor"/>；
    /// 预演没有原因但可放入量为 0 时用「当前没有可放入数量。」），可放入为 null。没有明确目标（主层，沿 Q544 列料）或
    /// Q582 保留草稿（目标位已被别处占用，提交时才重验）时不判定，返回 null。
    /// </summary>
    public string? FireMenuBlockWhy(ItemInstance it)
    {
        if (FireMenu is not { } m || !FireMenuTarget(out var slot, out var pot)) return null;
        // BM5b1（Q603）：主层未选目标就把木材灰显——不能选为普通投放源（投入木材、煅烧木炭仍走各自原入口）
        // BM5b1（Q637 选 A）：只在真实走到木材拒绝分支时用主层句；更优先的忙碌／位置／预留等原拒绝句保持（同源整卡预演）
        if (slot == null) return it.ItemId == WoodItemId ? WoodMainWhy(it) : null;
        if (m.Taken && pot == null) return null;
        var max = FireMenuMaxFor(it, slot, pot, out var why);
        return why ?? (max <= 0 ? GameEngine.NoQtyText : null);
    }

    /// <summary>BM5b1（Q637-A01）：主层木材的原因——整卡预演给出的更优先原拒绝句保持，走到木材分支（或无原因）时用主层句。</summary>
    private string WoodMainWhy(ItemInstance it)
    {
        var fk = FireMenu?.FireKey is { Length: > 0 } k ? k : S.Ground;
        E.MaxPutInFire(S, it, out var why, null, GameEngine.NullIfPlace(fk));
        if (why != null && !why.StartsWith(GameEngine.WoodIsFuelNote, StringComparison.Ordinal)) return why;
        // BM5b1 试玩修复（Q637「不覆盖……容量等真实原因」）：燃料空余容量不足一份木材时写原容量句（同「投入木材」与拖木到火堆）
        if (E.FireFac(S, fk) is FacilityState fac && E.MaxWoodForFire(fac) < 1) return E.FuelRoomText(fac);
        return GameEngine.WoodSourceWhy;
    }

    /// <summary>BM5b1（Q603）：来源区按“木材”灰显的物品（与「投入木材」同一燃料物品）。</summary>
    public const string WoodItemId = "wood";

    /// <summary>明确目标下这份来源的最大可提交量与原因（同源预演：工位 MaxPutInFire(明确位)、锅 MaxFill／MaxPutFood）。</summary>
    public int FireMenuMaxFor(ItemInstance it, int? slot, ItemInstance? pot, out string? why) => FireMenuMaxFor(it, slot, pot, out why, CompanionSupply);

    /// <summary>B35a2b（Q991）：同上；companions 为按已勾选“允许使用同伴的材料”预演（合格同伴随身的来源也可放）。</summary>
    public int FireMenuMaxFor(ItemInstance it, int? slot, ItemInstance? pot, out string? why, bool companions)
    {
        // BM5b2（Q642）：可堆叠来源按同组合计份数（与提交时的同组配批同源）
        int? avail = E.Groupable(it) ? E.GroupCount(S, it) : null;
        if (pot != null) return E.IsLiquid(it) ? E.MaxFill(S, it, pot, out why, avail) : E.MaxPutFood(S, it, pot, out why, avail, companions);
        if (slot is int k) return E.MaxPutInFire(S, it, out why, k, GameEngine.NullIfPlace(FireMenu?.FireKey), companions);
        why = null;
        return 0;
    }

    /// <summary>
    /// 菜单的放入提交（放入加工位{序号}／装水／放入食材，Q545／Q557／Q562）：同一事务重验后一次提交，失败原子不扣、记下真实原因。
    /// B45b（Q582 选 B）：成功后停在提交前的菜单层，按真实状态刷新，清空本次来源物品选择（数量文本不动）；不自动进入新物件子层。
    /// </summary>
    public ActionResult FireMenuSubmit(InstantRequest req)
    {
        _fireMenuOwnPut = true;
        ActionResult res;
        try { res = Instant(req); }
        finally { _fireMenuOwnPut = false; }
        if (FireMenu is { } m)
        {
            if (res.Ok)
            {
                m.SourceId = null;
                m.SourceFor = null;
                m.Taken = false;
                m.Fail = null;
                m.SrcWhy = null;
                // BM5b1（Q604）：放入成功回刚放入内容的工位卡（锅这一层沿 Q583 回该位里的锅卡），只聚焦、不进入新内容
                if (!res.Duplicate && (req.Slot ?? m.Slot) is int k) FocusIdPending = FireMenuReturnFocus(FireMenuLevel, k);
            }
            else m.Fail = res.Reason;
            Notify();
        }
        return res;
    }

    /// <summary>B45b（Q582-A02）：菜单提交前重验得到的拒绝原因（如加工位已被占用），不扣物、不改投。</summary>
    public void FireMenuRefuse(string why)
    {
        if (FireMenu is not { } m) return;
        m.Fail = why;
        Notify();
    }

    /// <summary>
    /// BM5b1（S14 Q601）：主层「移入锅（加工位{目标序号}）」与拖工位食材到同火源锅（<see cref="ExecuteDrop"/>）的同一提交：
    /// 内核原子重验后一次 0 分钟移物；成功留在主层、清投放草稿，焦点回目标锅所在工位卡（Q604）；失败留主层与原物、记真实原因，不自动再投。
    /// </summary>
    public ActionResult FireMenuMove(InstantRequest req)
    {
        _fireMenuOwnPut = true;
        ActionResult res;
        try { res = Instant(req); }
        finally { _fireMenuOwnPut = false; }
        if (FireMenu is { } m)
        {
            if (res.Ok)
            {
                m.SourceId = null;
                m.SourceFor = null;
                m.Qty = "1";
                m.Taken = false;
                m.Fail = null;
                m.SrcWhy = null;
                m.Lost = null;
                if (!res.Duplicate && req.TargetSlot is int to) FocusIdPending = FireMenuSlotId(to);
            }
            else m.Fail = res.Reason;
            Notify();
        }
        else if (res.Ok) ReconcileSelection();
        return res;
    }

    public void FireMenuSetQty(string text)
    {
        if (FireMenu is not { } m) return;
        m.Qty = text;
    }

    /// <summary>
    /// 菜单失效与内容变化的核对（每次刷新界面前）：换地点／区、战斗、死亡即关闭（丢草稿）；设施消失显示定句只留关闭；
    /// 加工位或锅里所点内容消失回最近合法父层（时间推进造成的才提示「内容已变化，请重新选择。」）；来源离开随身／当前地面即清掉。
    /// </summary>
    private void ReconcileFireMenu()
    {
        if (Panel != FireMenuPanel)
        {
            // BM4a（Q590）：菜单被顶栏面板盖在下层时保留上下文，恢复时再核对
            if (!_chain.Contains(FireMenuPanel)) FireMenu = null;
            return;
        }
        if (FireMenu is not { } m || State == null || S.Progress.Dead || InBattleUi || S.CurrentLocation != m.Location || S.Ground != m.Ground)
        {
            Panel = null;
            FireMenu = null;
            return;
        }
        var passive = S.GameMinute != m.Minute;
        m.Minute = S.GameMinute;
        if (E.FireAt(S, m.FireKey) is not { } liveFire || (m.FireId.Length > 0 && liveFire.Id != m.FireId))
        {
            if (!m.Dead && FireMenuTop) FocusIdSoftPending = FireMenuTitleId;   // Q604：整个设施失效回菜单标题（原关闭仍在），不跳相邻实例
            m.Dead = true;
            m.Slot = null;
            m.SlotItem = null;
            m.Inner = null;
            m.SourceId = null;
            return;
        }
        m.Dead = false;
        if (m.Slot is int k)
        {
            var slots = E.FireSlots(S, m.FireKey);
            var occ = k < slots.Count ? slots[k] : null;
            if (occ == null) m.Taken = false;
            if (occ?.InstanceId != m.SlotItem)
            {
                if (m.SlotItem == null && occ != null && !_fireMenuOwnPut && m.SourceId != null)
                {
                    // Q582（选 B）：先选空位与来源、再由其他操作占用该位——保留未提交选择，不跟随新内容、不换空位；提交时重验出占位句
                    m.Taken = true;
                }
                else
                {
                    // 位里原有的内容没了（取出、吃完、腐败清理）：留在这个加工位（现为空位或新内容）。
                    // Q582（选 B）：新放进来的内容（本菜单放入成功或别处放入）只显示在加工位卡上，不自动进入新物件子层
                    if (m.SlotItem != null && passive) m.Lost = GameEngine.ContentChangedText;
                    // BM5b1（Q604）：原内容取出／消失使内容页返回时，焦点回这一加工位卡（只在焦点因此失效时）
                    if (m.SlotItem != null && FireMenuTop) FocusIdSoftPending = FireMenuSlotId(k);
                    m.SlotItem = occ?.InstanceId;
                    m.Open = false;
                    m.Inner = null;
                    m.Taken = false;
                }
            }
            if (m.Inner is { } inner && occ != null && E.IsPot(occ))
            {
                if (inner.Kind == SelectionKind.PotLiquid)
                {
                    var liquids = E.PotLiquids(S, occ.InstanceId);
                    if (liquids.Count == 0) { m.Inner = null; if (passive) m.Lost = GameEngine.ContentChangedText; FireMenuSoftBack(k); }
                    else if (liquids.All(l => l.ItemId != inner.Id))
                        m.Inner = new Selection { Kind = SelectionKind.PotLiquid, Id = liquids[0].ItemId, Owner = inner.Owner, InstanceId = inner.InstanceId };
                }
                else if (inner.InstanceId is int fid)
                {
                    var f = E.FindItem(S, fid);
                    if (f == null || f.Owner != ItemInstance.ContainerOwner(occ.InstanceId)) { m.Inner = null; if (passive) m.Lost = GameEngine.ContentChangedText; FireMenuSoftBack(k); }
                    else if (f.ItemId != inner.Id) m.Inner = new Selection { Kind = SelectionKind.Tool, Id = f.ItemId, Owner = f.Owner, InstanceId = f.InstanceId };
                }
            }
            else if (m.Inner != null) m.Inner = null;
        }
        // BM5b2（S14 Q642）：所选来源组仍在时按同组实时实物重新取组首（早批用完／转为腐败物后由同组下一合格批接替）；组整体消失才清来源，不改选腐败物或别的组
        if (m.SourceKey is string gk && gk.StartsWith("g:", StringComparison.Ordinal) && m.SourceId is int gsid)
        {
            var head = FireMenuGroupHead(gk);
            if (head != null) m.SourceId = head.InstanceId;
            else if (E.FindItem(S, gsid) is ItemInstance old && FireMenuSourceKey(old) != gk) m.SourceId = -1;
        }
        if (m.SourceId is int sid)
        {
            var src = E.FindItem(S, sid);
            if (src == null || !(src.IsCarried || src.Owner == m.Ground || (CompanionSupply && E.IsCompanionSupplyOwner(S, src.Owner, out _))))
            {
                m.SourceId = null;
                if (passive) m.Lost = GameEngine.ContentChangedText;
            }
            else if (!_fireMenuOwnPut && FireMenuBlockWhy(src) is string why)
            {
                // Q588：选目标或库存／容量变化使已选来源对当前目标不可放入——清掉该来源、显示其真实原因、禁止提交；不自动换料／换批／换工位
                m.SourceId = null;
                m.SrcWhy = why;
            }
        }
        // 右栏所看的来源被用完（如两份净水全部装进锅）而清空选中时，右栏回这处设施的只读摘要，不跳回人物页（FACPROC 第 2 条）
        if (Selected.Kind == SelectionKind.None) SyncRightSilently(FireSelection);
    }

    /// <summary>BM5b2（S14 Q642）：来源行稳定键——可堆叠物品（随身／当前地面）按「来源组 × 物品 × 原卡侧」，其余按实例。</summary>
    public string FireMenuSourceKey(ItemInstance it) =>
        E.Groupable(it) ? $"g:{it.Owner}|{it.ItemId}|{E.CardSideOf(it)}" : $"i:{it.InstanceId}";

    /// <summary>来源组此刻的组首（最早有效到期、未占用的一堆）；组已无可用实物为 null。</summary>
    private ItemInstance? FireMenuGroupHead(string key)
    {
        var parts = key.Substring(2).Split('|');
        if (parts.Length != 3) return null;
        return E.GroupStacks(S, parts[0], parts[1], parts[2].Length == 0 ? null : parts[2]).FirstOrDefault();
    }

    /// <summary>BM5b1（Q604）：锅里所点的水或食材没了、锅仍在——焦点沿 Q583 回该位里的锅卡（只在焦点因此失效时）。</summary>
    private void FireMenuSoftBack(int k)
    {
        if (FireMenuTop) FocusIdSoftPending = FireMenuReturnFocus(2, k);
    }

    /// <summary>火堆维护（投料、熄灭、点火）：空闲或主行动暂停时可做，移动途中与执行中不可（拖拽与容器案 8；原 FireCard 判断，B45 起卡面与菜单同源）。</summary>
    public bool FireMaintBlocked => State != null && (Running || S.Sub != null || (S.Main != null && (S.Main.Status != ActionStatus.Paused || S.Main.Type == ActionType.Travel)));

    /// <summary>「投入木材」快捷（每次1份）的不可用原因（卡面与菜单主层同源，Q556）；可用为 null。</summary>
    public string? FireWoodWhy(out int wood) => FireWoodWhy(out wood, null);

    /// <summary>B57a（Q981）：某一座火堆的「投入木材」原因（fireKey 为空时为当前区第一座）。</summary>
    public string? FireWoodWhy(out int wood, string? fireKey)
    {
        wood = 0;
        if (State == null || E.FireFac(S, fireKey ?? S.Ground) is not FacilityState fac) return null;
        wood = E.AvailableCount(S, "wood", true);
        var room = E.MaxWoodForFire(fac);
        return FireMaintBlocked ? "行动进行中，暂不能维护火堆" : room < 1 ? $"至少需要{E.Config.Fire.BurnMinutesPerWood}分钟空余容量（燃料上限{E.FuelCapOf(fac)}分钟）" : wood < 1 ? "随身和当前地面没有木材" : null;
    }

    /// <summary>
    /// 一级面板的 Esc／关闭按钮：B35a1（Q934）从拖拽候选进入的设施工作区先回保留的候选列表（重验），再按一次才关；其余照原关闭。
    /// </summary>
    public void PanelEscape()
    {
        // B67（S14 D22）：来源定位层在最上层——返回／ESC 先回材料来源侧页
        if (CraftLocating) { EndCraftLocate(); return; }
        // B35b（Q592／Q949）：制作窗口的材料来源侧页开着时，返回／ESC 先回配方（一次只退一层）
        if (CraftSourcesOpen) { CloseCraftSources(); return; }
        // BM4a（Q590）：制作页下面另有被盖住的窗口时返回先回紧挨着的下层
        if (CraftFromCandidates && State != null && _chain.Count == 0) { ReturnToCandidates(); return; }
        OpenPanel(null);
    }
}
