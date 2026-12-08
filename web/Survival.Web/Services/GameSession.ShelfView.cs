using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B63a2 卡行分类筛选与排序的会话状态（S14 D10「切换当前活动地图及加载时共享筛选回「全部」；同一地图在合法页间返回且本次界面状态仍有效时保留。该筛选不写入存档」，
/// S06 D19「排序只在当前地图本次界面会话保留……切地图或读档恢复「原顺序」，不另写存档」）。
/// 当前地面与随身共用一套类别（S14 D10、S06 D18），两行各自排序。地图＝当前地面 owner（换地点、进出屋内即换），读档／新局／回标题清空。
/// 只改两行的可见范围与显示顺序，不改手排、实物、存档。
/// </summary>
public sealed partial class GameSession
{
    private readonly HashSet<string> _shelfCats = new();
    private ShelfSort _sortGround;
    private ShelfSort _sortCarried;
    /// <summary>上面这套状态属于哪张地图（当前地面 owner）；换了就回「全部」「原顺序」。</summary>
    private string? _shelfMap;

    /// <summary>打开着的卡行小菜单：「filter」共享筛选，「sort:ground」「sort:carried」各行排序；都关为 null。</summary>
    public string? ShelfPop { get; private set; }

    public const string FilterPop = "filter";
    public static string SortPop(string owner) => owner == ItemInstance.Carried ? "sort:carried" : "sort:ground";

    private void ResetShelfView()
    {
        _shelfCats.Clear();
        _sortGround = ShelfSort.Manual;
        _sortCarried = ShelfSort.Manual;
        ShelfPop = null;
        _shelfMap = State == null ? null : S.Ground;
    }

    /// <summary>换了地图（当前地面 owner 变了）就清筛选与两行排序（S14 D10、S06 D19）。</summary>
    private void SyncShelfMap()
    {
        if (State == null || _shelfMap == S.Ground) return;
        ResetShelfView();
    }

    /// <summary>当前共享筛选所选类别（空＝全部）。</summary>
    public IReadOnlyCollection<string> ShelfFilter
    {
        get { SyncShelfMap(); return _shelfCats; }
    }

    public bool ShelfFilterOn(string category) { SyncShelfMap(); return _shelfCats.Contains(category); }

    /// <summary>某行（随身或当前地面）当前排序。</summary>
    public ShelfSort ShelfSortOf(string owner)
    {
        SyncShelfMap();
        return owner == ItemInstance.Carried ? _sortCarried : _sortGround;
    }

    /// <summary>某行此刻显示的单元（先共享筛选、再本行排序，内核 ShelfView）。</summary>
    public List<ShelfUnit> ShelfVisible(string owner) => GameEngine.ShelfView(E.ShelfUnits(S, owner), ShelfFilter, ShelfSortOf(owner));

    /// <summary>开／关某个卡行小菜单（同一时间只开一个）。</summary>
    public void ToggleShelfPop(string pop)
    {
        SyncShelfMap();
        ShelfPop = ShelfPop == pop ? null : pop;
        Notify();
    }

    public void CloseShelfPop()
    {
        if (ShelfPop == null) return;
        ShelfPop = null;
        Notify();
    }

    /// <summary>勾选／取消一个类别（S14 D10 多选，零个类别视为全部）；地面与随身同时更新。</summary>
    public void ToggleShelfCategory(string category)
    {
        SyncShelfMap();
        if (!_shelfCats.Remove(category)) _shelfCats.Add(category);
        DropHiddenSelection();
        Notify();
    }

    /// <summary>「重置筛选」：清同一组类别，两行恢复全部（S14 D10）；只重置筛选，不动两行排序（S14 D19）。</summary>
    public void ResetShelfFilter()
    {
        SyncShelfMap();
        _shelfCats.Clear();
        Notify();
    }

    /// <summary>改本行排序（S06 D19：只重排这一行的显示，不改另一行）；选好即收起菜单。</summary>
    public void SetShelfSort(string owner, ShelfSort sort)
    {
        SyncShelfMap();
        if (owner == ItemInstance.Carried) _sortCarried = sort;
        else _sortGround = sort;
        ShelfPop = null;
        Notify();
    }

    /// <summary>
    /// 02 Q1211 A（S07 D10「筛选中如当前选中卡被主动隐藏，结束该卡的临时候选或预览并回归合法焦点」）：选中的地面／随身卡（含其中锅里的水）被这次筛选隐藏时，
    /// 关卡下操作条、清选中与手选批次，右栏回默认页；焦点留在筛选控件（玩家刚点的那个）。
    /// M1341 试玩修复 S1：悬停／聚焦留下的右栏临时预览（含点过后 × 关掉操作窗、指针移去点筛选时仍停着的那张）同样结束；仍可见的卡的预览不动。
    /// </summary>
    private void DropHiddenSelection()
    {
        if (State == null || _shelfCats.Count == 0) return;
        if (ShelfHides(Selected))
        {
            SelectedBatchKey = null;
            _handBatch = null;
            ClearSelection();
        }
        if (PeekSelection is Selection ps && ShelfHides(ps)) PeekClear();
    }

    /// <summary>这个主界面物品对象（地面／随身卡，或其中容器里的东西、锅里的水）是否正被共享筛选隐藏。</summary>
    private bool ShelfHides(Selection sel)
    {
        string? owner = null, itemId = null;
        if (sel.Kind is SelectionKind.ItemGroup or SelectionKind.Tool)
        {
            owner = sel.Owner;
            itemId = sel.Id;
            if (sel.Owner.StartsWith(ItemInstance.ContainerPrefix) && int.TryParse(sel.Owner.Substring(ItemInstance.ContainerPrefix.Length), out var cid)
                && E.FindItem(S, cid) is { } box)
            {
                owner = box.Owner;
                itemId = box.ItemId;
            }
        }
        else if (sel.Kind == SelectionKind.PotLiquid && sel.InstanceId is int pid && E.FindItem(S, pid) is { } pot)
        {
            owner = pot.Owner;
            itemId = pot.ItemId;
        }
        if (owner == null || itemId == null) return false;
        if (owner != ItemInstance.Carried && owner != S.Ground) return false;
        return !_shelfCats.Contains(E.ShelfCategory(itemId));
    }

    /// <summary>
    /// 同区拖到插入线（D19-03、S07 D19）：该行不是「原顺序」时不处理纯手排（静默，不画插入线）。
    /// </summary>
    public bool ShelfReorderBlocked(string zone) => (zone == ItemInstance.Carried || zone == S.Ground) && ShelfSortOf(zone) != ShelfSort.Manual;

    /// <summary>
    /// 随身行筛选中「原顺序」的同区插入线：网页插入线下标按画出的可见卡算，换算成手排下标（被筛掉的卡原位不动，S14 D10）。
    /// 地面在 <see cref="GroundDeckReorder"/> 里按每组画出的张数（被筛掉的组 0 张）换算。
    /// </summary>
    private InstantRequest CarriedFilteredReorder(InstantRequest r)
    {
        if (r.Zone != ItemInstance.Carried || ShelfFilter.Count == 0 || r.CardKeys != null) return r;
        var visible = ShelfVisible(ItemInstance.Carried).Select(u => u.Lead).ToList();
        r.Index = GameEngine.ShelfDropIndex(E.OrderedCards(S, r.Zone), r.CardKey, visible, r.Index);
        return r;
    }
}
