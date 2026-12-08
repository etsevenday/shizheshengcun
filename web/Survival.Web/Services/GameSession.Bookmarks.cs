using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B63b 地图书签的网页壳（S14 D9、B63b Q1063／Q1064 裁定；02 Q1065、Q1066 按 A；本批次要问题按 A，见开发记录 B63b）。
/// 书签本身在内核与存档（GameState.Bookmarks）；这里只管：右栏「设为书签」的数字层、数字键／书签按钮的定位（清共享筛选、展开牌组、选中卡、滚到可见）、
/// 原位灰卡的定位高亮与空位／无法定位的反馈。定位只查看：0 分钟、不移物、不开设施、不弹卡下操作窗。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>数字层正为哪张卡打开（详情的选择键；火堆为「fire:{设施ID}」）；没开为 null。</summary>
    private string? _bmPickKey;
    private BookmarkTarget? _bmPickTarget;
    /// <summary>上面这些会话态属于哪张地图（当前地面 owner）；换了就收起。</summary>
    private string? _bmMap;

    /// <summary>按书签定位到的原位灰卡号（高亮用；换选中、换地图即清）。</summary>
    public int? BookmarkGhostLocated { get; private set; }

    /// <summary>B63a1（02 Q1231 A）：按书签定位到的设施卡（设施实例键；高亮用，换选中、开面板、换地图即清）。</summary>
    public string? BookmarkFacilityLocated { get; private set; }

    /// <summary>
    /// B63a1 试玩修复 3（02 Q1231 A「绑定本次面板实际对应的合法设施实例」）：这次手工制作面板是点已建成遮蔽棚卡打开的。
    /// 顶栏「手工制作」（按 C）即使停在遮蔽棚条目也不是遮蔽棚的面板；任何一次换面板（开、关、换层）都清掉。
    /// </summary>
    private bool _shelterCardPanel;

    /// <summary>点已建成遮蔽棚卡：照原入口打开手工制作的遮蔽棚条目，并记下这次面板属于这座遮蔽棚。</summary>
    public void OpenShelterCard()
    {
        OpenHandCraft("shelter");
        _shelterCardPanel = Panel == "craft" && CraftRecipe == "shelter";
        Notify();
    }

    /// <summary>换面板时由 <c>SwitchPanel</c> 调：遮蔽棚卡打开的那次面板到此为止。</summary>
    private void ForgetShelterCardPanel() => _shelterCardPanel = false;

    /// <summary>定位后要滚到可见并给焦点的元素选择器（GameScreen 渲染后取走一次）。</summary>
    public string? BookmarkReveal { get; set; }

    /// <summary>灰卡的选择器（data-pt 钩子，试玩脚本同用）。</summary>
    public static string BookmarkGhostSelector(int slot) => $"[data-pt=bookmark-ghost][data-bm=\"{slot}\"]";

    private void ResetBookmarkUi()
    {
        _bmPickKey = null;
        _bmPickTarget = null;
        BookmarkGhostLocated = null;
        BookmarkFacilityLocated = null;
        BookmarkReveal = null;
        _bmMap = State == null ? null : S.Ground;
    }

    /// <summary>换了实际地图（换地点、进出屋内）：数字层与灰卡高亮属于旧图，收起。</summary>
    private void SyncBookmarkMap()
    {
        if (State == null) return;
        if (_bmMap != S.Ground) { ResetBookmarkUi(); return; }
        // B63a1：设施面板标题旁的数字层属于那一层面板——面板关了或换成别的设施即收起
        if (_bmPickTarget is { Kind: BookmarkKinds.Facility } t && FacilityPanelMark != t.FacilityKey) { _bmPickKey = null; _bmPickTarget = null; }
    }

    /// <summary>
    /// B63a1（02 Q1231 A；S14 B63a1「已建成设施从面板标题设书签」）：当前打开的一级面板实际对应的已建成设施（设施书签键），面板标题旁据此出「设为书签」；
    /// 不是设施面板、或共用面板没有进入具体合法设施时为 null。
    /// 工坊与公共设施＝制作面板的设施工作区（<see cref="CraftSite"/>）；遮蔽棚＝顶栏手工制作里选着已建成遮蔽棚的建造条目（遮蔽棚卡点开的就是它）；
    /// 床垫＝床垫检查层（休息页不算）；晾制架＝晾制架面板；安全屋＝安全屋面板（当前地点已建成）。都按当前地图重验仍在（<see cref="GameEngine.FacilityMarkHere"/>）。
    /// </summary>
    public string? FacilityPanelMark
    {
        get
        {
            if (State == null || Panel == null || CraftLocating) return null;
            var key = Panel switch
            {
                "craft" when CraftSite is { } w => w.Key,
                "craft" when _shelterCardPanel && CraftCandidates == null && CraftRecipe == "shelter" => GameEngine.ShelterMarkKey(S.Ground),
                BedPanel => GameEngine.BedMarkKey(S.Ground),
                "drying" => GameEngine.DryingMarkKey(S.Ground),
                "safehouse" => GameEngine.SafehouseMarkKey(S.CurrentLocation),
                _ => null,
            };
            return key != null && E.FacilityMarkHere(S, key) ? key : null;
        }
    }

    /// <summary>设施卡的 DOM id（定位滚到并给焦点）：与 FacilityCard／DryingRackCard／SafehouseCard 的卡 id 一致。</summary>
    public static string FacilityCardDomId(string key)
    {
        var parts = key.Split('|');
        return parts[0] switch
        {
            "shelter" => "fac-shelter",
            "bed" => "fac-bed",
            "drying" => "drying-rack",
            "safehouse" => "safehouse-card",
            "pub" => "ps-" + parts[^1],
            _ => "fac-" + parts[^1],
        };
    }

    /// <summary>某张卡的数字层是否开着。</summary>
    public bool BookmarkPickOpen(string key) { SyncBookmarkMap(); return _bmPickKey == key; }

    /// <summary>数字层开着（它是当前最高的输入层：数字键选号，Esc 收起）。</summary>
    public bool BookmarkPicking { get { SyncBookmarkMap(); return _bmPickKey != null; } }

    /// <summary>
    /// S14 D9「书签只在普通主界面且无这些接管时接受」＋02 Q1066 A：没有对白、菜单、战斗与敌踪、中央进度遮罩，没有顶栏面板、居中局部盘（含卡下操作窗）、
    /// 数量框、状态浮层、丢弃子区、人物二级页、强制整理、鸟瞰浏览等任一接管层时，数字键与书签按钮才定位。
    /// </summary>
    public bool BookmarkInputOpen =>
        State != null && !S.Progress.Dead && !InBattleUi && !DialogueLocked && !MenuOpen && !BattleMenuOpen && !ProgressLock && !PlaybackActive
        && EndedLog == null && Panel == null && !LocalDiskOpen && PendingDrop == null && SiteQtyItem == null && StatusPinned == null
        && Discarding == null && !(CharPage != null && DetailTab == DetailTab.Character) && !OverflowPending && !DuplicateWeaponsPending && !CityBrowsing;

    /// <summary>
    /// 右栏详情里这张卡能设的书签对象（B63b Q1063 B）：随身或当前地面的单件（按实例）、可堆叠物（按所在区＋物品＋卡侧＋当前批）；其余（锅里、设施里、别处）为 null。
    /// 地面多批合组收叠着、没有明确点选其中一批时给出不能设的原因（S14 D9「可枚举多批的合组先选择具体实卡」）。随身叠卡按正面那一批（02 本批次要问题 A）。
    /// </summary>
    public BookmarkTarget? BookmarkTargetOf(Selection sel, out string? blocked)
    {
        blocked = null;
        if (State == null) return null;
        if (sel.Kind == SelectionKind.Tool && sel.InstanceId is int id && E.FindItem(S, id) is { } piece
            && !E.Item(piece.ItemId).IsStackable && (piece.Owner == ItemInstance.Carried || piece.Owner == S.Ground))
            return BookmarkTarget.Piece(piece);
        if (sel.Kind != SelectionKind.ItemGroup || (sel.Owner != ItemInstance.Carried && sel.Owner != S.Ground) || !E.Item(sel.Id).IsStackable) return null;
        var batches = E.BatchesOf(S, sel.Owner, sel.Id);
        if (CurrentBatch(sel.Owner, sel.Id, batches) is not { } cur) return null;
        var side = E.CardSideOf(cur.Stacks[0]);
        if (sel.Owner == S.Ground && E.GroundDecks(S, sel.Owner).FirstOrDefault(d => d.ItemId == sel.Id && d.Side == side) is { Toggle: true }
            && !(BatchHandPicked && sel.Key == Selected.Key))
            blocked = BookmarkCopy.PickBatchFirst;
        return BookmarkTarget.Stack(sel.Owner, sel.Id, side, GameEngine.BookmarkBatchOf(cur.Stacks[0]));
    }

    /// <summary>「设为书签」：打开／收起这张卡的数字层（再点一次收起）。</summary>
    public void ToggleBookmarkPick(string key, BookmarkTarget target)
    {
        SyncBookmarkMap();
        if (_bmPickKey == key) { _bmPickKey = null; _bmPickTarget = null; }
        else { _bmPickKey = key; _bmPickTarget = target; }
        Notify();
    }

    public void CloseBookmarkPick()
    {
        if (_bmPickKey == null) return;
        _bmPickKey = null;
        _bmPickTarget = null;
        Notify();
    }

    /// <summary>数字层里点数字（或按数字键）：把这一号绑到这张卡（同号显式覆盖，一卡一号，Q1065 A），收起数字层；0 分钟、写进存档。</summary>
    public void SetBookmark(int slot)
    {
        SyncBookmarkMap();
        if (State == null || _bmPickTarget is not { } t) return;
        var r = E.SetBookmark(S, slot, t);
        _bmPickKey = null;
        _bmPickTarget = null;
        Notice = r.Ok ? null : r.Reason;
        if (r.Ok) Commit();
        Notify();
    }

    /// <summary>「移除书签」（详情里或灰卡上）：撤掉当前地图这一号与它的灰卡；0 分钟、写进存档。</summary>
    public void RemoveBookmark(int slot)
    {
        SyncBookmarkMap();
        if (State == null) return;
        if (!E.RemoveBookmark(S, slot).Ok) return;
        if (BookmarkGhostLocated == slot) BookmarkGhostLocated = null;
        _bmPickKey = null;
        _bmPickTarget = null;
        Commit();
        Notify();
    }

    /// <summary>键盘数字 1—9（GameScreen.OnKey，更高层已先拦下）：数字层开着就选号，否则按书签定位。</summary>
    public void BookmarkKey(int slot)
    {
        if (BookmarkPicking) { SetBookmark(slot); return; }
        LocateBookmark(slot);
    }

    /// <summary>
    /// 按书签定位（数字键与书签按钮同一入口，S14 D9）：空位与无法定位写原句反馈；原位灰卡滚到可见并高亮；找到实物时——共享筛选遮住它就先清掉（S14 D9、D10），
    /// 在收叠的牌组里就展开，选中它（右栏显示详情，不弹卡下操作窗），滚到可见。只查看：0 分钟、不移物、不开设施、不提交。
    /// </summary>
    public void LocateBookmark(int slot)
    {
        SyncBookmarkMap();
        if (!BookmarkInputOpen) return;
        var hit = E.FindBookmark(S, slot);
        switch (hit.Find)
        {
            case BookmarkFind.Empty:
                BookmarkToast(BookmarkCopy.Empty(slot));
                break;
            case BookmarkFind.Lost:
                BookmarkToast(BookmarkCopy.Lost(slot));
                break;
            case BookmarkFind.Ghost:
                ClearSelectionSilently();
                Pop = null;
                BookmarkGhostLocated = slot;
                BookmarkReveal = BookmarkGhostSelector(slot);
                break;
            case BookmarkFind.Found when hit.FacilityKey != null:
                // B63a1（02 Q1231 A）：只把真实设施卡滚到可见并高亮、给焦点——不开面板、不弹物品操作窗、不触发设施交互、0 分钟
                ClearSelectionSilently();
                Pop = null;
                BookmarkFacilityLocated = hit.FacilityKey;
                BookmarkReveal = "#" + FacilityCardDomId(hit.FacilityKey);
                break;
            case BookmarkFind.Found when hit.FireId != null:
                Select(new Selection { Kind = SelectionKind.Facility, Id = hit.FireId });
                BookmarkReveal = "#" + FireCardDomId(hit.FireId);
                break;
            case BookmarkFind.Found when hit.Item != null:
                ShowBookmarkItem(hit.Item, hit.Mark!);
                break;
        }
        Notify();
    }

    private void ShowBookmarkItem(ItemInstance item, MapBookmark mark)
    {
        var owner = item.Owner;
        if (ShelfFilter.Count > 0 && !ShelfFilter.Contains(E.ShelfCategory(item.ItemId)))
        {
            _shelfCats.Clear();
            ShelfPop = null;
        }
        var deck = owner == S.Ground
            ? E.GroundDecks(S, owner).FirstOrDefault(d => d.Items.Any(i => i.InstanceId == item.InstanceId))
            : null;
        if (mark.Kind == BookmarkKinds.Piece)
        {
            if (deck is { Toggle: true } && deck.Front.InstanceId != item.InstanceId) _deckOpen.Add(deck.DeckKey);
            Select(new Selection { Kind = SelectionKind.Tool, Id = item.ItemId, Owner = owner, InstanceId = item.InstanceId });
        }
        else if (deck is { Toggle: true })
        {
            _deckOpen.Add(deck.DeckKey);
            PickDeckBatch(owner, item.ItemId, GameEngine.BatchKeyOf(item));
        }
        else PickBatch(owner, item.ItemId, GameEngine.BatchKeyOf(item));
        CardPopCovered = true;   // 02 本批次要问题 A：书签只选中、右栏显示详情，不弹卡下操作窗（再点卡才打开）
        BookmarkReveal = "#card-sel";
    }

    /// <summary>
    /// 开发：B63a1 设施书签组（只造起点）：能建工坊的当前区直接记工作台、锻炉、晾制架已建成；营地外部区另记遮蔽棚与床垫已建成。不设书签、不推进时间。
    /// </summary>
    public string DebugFacilityMarkKit()
    {
        if (State == null) return "";
        var fac = E.FacOf(S, S.Ground);
        if (fac == null || !E.CanBuildWorkshopsHere(S)) return "开发：这里不能建工坊（到临时营地或已建成安全屋屋内再试）。";
        var shelter = S.CurrentZone == GameState.ExteriorZone && E.Location(S.CurrentLocation).CanBuildShelter;
        if (shelter) { fac.ShelterBuilt = true; fac.BedBuilt = true; }
        foreach (var id in new[] { "workbench", "forge", GameEngine.DryingStationId })
            if (!fac.Workshops.Contains(id)) fac.Workshops.Add(id);
        E.UpdateFlags(S);
        return $"开发：{E.ZoneName(S, S.Ground)}记工作台、锻炉、晾制架已建成{(shelter ? "，遮蔽棚、床垫已建成" : "")}";
    }

    /// <summary>书签的反馈句（空位、无法定位）走结果提示条（一般提示，约 8 秒自动收起；不写行动日志）。</summary>
    private void BookmarkToast(string text) =>
        SetToast(new GameEvent { Kind = GameEventKind.Info, Minute = S.GameMinute, Text = text });
}
