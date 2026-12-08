using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B63b 地图书签的玩家可见文字。原句出处：S14 D9「设为书签」「移除书签」「书签{n}未设置。」「书签{n}的对象当前无法定位。」、读屏「书签{n}，{对象名}」、
    /// 帮助「在当前地图按 1—9，可选中对应书签里的卡片。」；「书签{n}」为 02 Q1065 文案子项暂用 A 句；<see cref="PickBatchFirst"/> 为本批暂用句（开发记录 B63b「暂用文案」）。
    /// </summary>
    public static class BookmarkCopy
    {
        public const string Set = "设为书签";
        public const string Remove = "移除书签";
        public const string Help = "在当前地图按 1—9，可选中对应书签里的卡片。";

        public static string Empty(int n) => $"书签{n}未设置。";
        public static string Lost(int n) => $"书签{n}的对象当前无法定位。";
        public static string Aria(int n, string name) => $"书签{n}，{name}";
        /// <summary>02 Q1065 暂用 A 句：已设的卡在详情里写「书签{n}」（灰卡同写）。</summary>
        public static string Tag(int n) => $"书签{n}";
        /// <summary>暂用（开发记录 B63b 暂用文案）：地面多批合组收叠时「设为书签」不可用的原因（S14 D9「可枚举多批的合组先选择具体实卡」）。</summary>
        public const string PickBatchFirst = "先展开这一组，点选其中一批再设书签。";
    }

    /// <summary>要设书签的对象（右栏详情里正在看的那张卡）：单件按实例、可堆叠物按区＋物品＋卡侧＋原批、火堆按设施 ID。</summary>
    public sealed class BookmarkTarget
    {
        public string Kind { get; private set; } = BookmarkKinds.Piece;
        public string Zone { get; private set; } = "";
        public int? InstanceId { get; private set; }
        public string ItemId { get; private set; } = "";
        public string? Side { get; private set; }
        public string? Batch { get; private set; }
        public string? FireId { get; private set; }
        /// <summary>B63a1（02 Q1231 A）：设施实例键（<see cref="GameEngine.FacilityMarksHere"/>）。</summary>
        public string? FacilityKey { get; private set; }

        public static BookmarkTarget Piece(ItemInstance i) =>
            new BookmarkTarget { Kind = BookmarkKinds.Piece, Zone = i.Owner, InstanceId = i.InstanceId, ItemId = i.ItemId };

        public static BookmarkTarget Stack(string zone, string itemId, string? side, string batch) =>
            new BookmarkTarget { Kind = BookmarkKinds.Stack, Zone = zone, ItemId = itemId, Side = side, Batch = batch };

        public static BookmarkTarget Fire(string fireId) => new BookmarkTarget { Kind = BookmarkKinds.Fire, FireId = fireId };

        /// <summary>B63a1（02 Q1231 A）：从设施面板标题设书签的已建成设施（键见 <see cref="GameEngine.FacilityMarksHere"/>）。</summary>
        public static BookmarkTarget Facility(string key) => new BookmarkTarget { Kind = BookmarkKinds.Facility, FacilityKey = key };
    }

    /// <summary>按书签号查找的结果种类（S14 D9）。</summary>
    public enum BookmarkFind { Empty, Lost, Ghost, Found }

    /// <summary>按书签号查找的结果：Found 时 Item（物品书签：单件本身，或原批里优先未预留的一堆）／FireId（火堆）是要选中的实际对象。</summary>
    public sealed class BookmarkHit
    {
        public BookmarkFind Find { get; set; }
        public MapBookmark? Mark { get; set; }
        public ItemInstance? Item { get; set; }
        public string? FireId { get; set; }
        /// <summary>B63a1：设施书签找到时为该设施实例键。</summary>
        public string? FacilityKey { get; set; }
    }

    /// <summary>
    /// B63b 地图书签（S14 D9 及 B63b Q1063、Q1064 裁定；02 Q1065、Q1066 按 A）：每张实际活动地图（当前地面 owner）各自 1—9 号；
    /// 入口只对当前地面、随身物品里的合法物品与已建成火堆／柴炉开放；书签匹配实际稳定身份（单件按实例、堆叠物按原区原批、火堆按设施 ID），
    /// 跨区或失效不跳同名新卡；地面单件被拾入随身后在原位留灰卡。设、移除、查找都是 0 分钟、只改书签表（查找只读）。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>S14 D9：每张地图 1—9 号。</summary>
        public const int BookmarkSlots = 9;

        /// <summary>可堆叠物的原批身份：真实批次键去掉预留段（到期、来源、鉴定、战利品、腐败物分批等，同 <see cref="DiscardBatchKeyOf"/>）。</summary>
        public static string BookmarkBatchOf(ItemInstance i) => DiscardBatchKeyOf(i);

        private static List<MapBookmark> Marks(GameState s) => s.Bookmarks ??= new List<MapBookmark>();

        /// <summary>当前实际活动地图的书签（按号）。</summary>
        public List<MapBookmark> BookmarksHere(GameState s) => Marks(s).Where(b => b.Map == s.Ground).OrderBy(b => b.Slot).ToList();

        /// <summary>当前地图某号书签（没有为 null）。</summary>
        public MapBookmark? BookmarkAt(GameState s, int slot) => Marks(s).FirstOrDefault(b => b.Map == s.Ground && b.Slot == slot);

        /// <summary>
        /// 这个对象此刻能不能设书签（B63b Q1063 B）：物品须在随身或当前地面（单件按实例、堆叠物原批仍在该区），火堆须是当前地面所在区已建成的一座。能设为 null。
        /// </summary>
        public string? BookmarkBlocked(GameState s, BookmarkTarget t)
        {
            switch (t.Kind)
            {
                case BookmarkKinds.Piece:
                {
                    var i = t.InstanceId is int id ? FindItem(s, id) : null;
                    if (i == null || _items[i.ItemId].IsStackable) return "没有这件物品";
                    return i.Owner == ItemInstance.Carried || i.Owner == s.Ground ? null : "只能给随身或当前地面的物品设书签";
                }
                case BookmarkKinds.Stack:
                    if (t.Zone != ItemInstance.Carried && t.Zone != s.Ground) return "只能给随身或当前地面的物品设书签";
                    return StackOf(s, t.Zone, t.ItemId, t.Side, t.Batch).Count > 0 ? null : "没有这件物品";
                case BookmarkKinds.Fire:
                    return t.FireId != null && FireAt(s, t.FireId) is { } f && f.Place == s.Ground ? null : "这里没有这座火堆";
                case BookmarkKinds.Facility:
                    return t.FacilityKey != null && FacilityMarkHere(s, t.FacilityKey) ? null : "这里没有这座设施";
            }
            return "不能设书签";
        }

        /// <summary>同区同物品同卡侧同原批的全部堆（未预留在前、再按实例号）。</summary>
        private List<ItemInstance> StackOf(GameState s, string zone, string itemId, string? side, string? batch) =>
            s.Items.Where(i => i.Owner == zone && i.ItemId == itemId && CardSideOf(i) == side && BookmarkBatchOf(i) == batch)
                .OrderBy(i => i.ReservedBy == null ? 0 : 1).ThenBy(i => i.InstanceId).ToList();

        /// <summary>书签是否指着这个对象（灰卡不再指着实物：只表示原位）。</summary>
        public static bool BookmarkMatches(MapBookmark b, BookmarkTarget t)
        {
            if (b.Ghost || b.Kind != t.Kind) return false;
            return t.Kind switch
            {
                BookmarkKinds.Piece => b.InstanceId == t.InstanceId && b.Zone == t.Zone,
                BookmarkKinds.Stack => b.Zone == t.Zone && b.ItemId == t.ItemId && b.Side == t.Side && b.Batch == t.Batch,
                BookmarkKinds.Fire => b.FireId == t.FireId,
                BookmarkKinds.Facility => b.FacilityKey == t.FacilityKey,
                _ => false,
            };
        }

        /// <summary>当前地图里指着这个对象的书签号（02 Q1065 A：一张卡只占一个号）；没有为 null。</summary>
        public int? BookmarkSlotOf(GameState s, BookmarkTarget t) =>
            Marks(s).FirstOrDefault(b => b.Map == s.Ground && BookmarkMatches(b, t))?.Slot;

        /// <summary>
        /// 「设为书签」再点数字（S14 D9）：在当前实际活动地图把 slot 号绑到这个对象。同号已有的显式覆盖（灰卡一并撤下）；这张卡原来占的号自动移走（02 Q1065 A 一卡一号）。
        /// 别的地图同号不动。0 分钟，只改书签表。
        /// </summary>
        public ActionResult SetBookmark(GameState s, int slot, BookmarkTarget t)
        {
            if (slot < 1 || slot > BookmarkSlots) return ActionResult.Fail("书签号无效");
            if (BookmarkBlocked(s, t) is string why) return ActionResult.Fail(why);
            var map = s.Ground;
            var marks = Marks(s);
            marks.RemoveAll(b => b.Map == map && (b.Slot == slot || BookmarkMatches(b, t)));
            var m = new MapBookmark
            {
                Map = map, Slot = slot, Kind = t.Kind, Zone = t.Zone, InstanceId = t.InstanceId, ItemId = t.ItemId,
                Side = t.Side, Batch = t.Batch, FireId = t.FireId, FacilityKey = t.FacilityKey,
            };
            if (m.Kind == BookmarkKinds.Piece && m.Zone == map && FindItem(s, m.InstanceId!.Value) is { } it)
                m.At = OrderedCards(s, map).IndexOf(CardKey(it));
            marks.Add(m);
            return ActionResult.Success();
        }

        /// <summary>「移除书签」：撤掉当前地图这一号（含它的灰卡）。0 分钟。</summary>
        public ActionResult RemoveBookmark(GameState s, int slot)
        {
            var removed = Marks(s).RemoveAll(b => b.Map == s.Ground && b.Slot == slot);
            return removed > 0 ? ActionResult.Success() : ActionResult.Fail(BookmarkCopy.Empty(slot));
        }

        /// <summary>
        /// 按号查找（S14 D9，只读）：空位 Empty；地面单件已拾入随身为 Ghost（定位原位灰卡，取代「无法定位」）；物品仍在绑定的区（单件同实例、堆叠物同原批）
        /// 或火堆仍在本区为 Found；其余（跨区、用完、移出、拆除）为 Lost，不找同名替代。
        /// </summary>
        public BookmarkHit FindBookmark(GameState s, int slot)
        {
            var b = BookmarkAt(s, slot);
            if (b == null) return new BookmarkHit { Find = BookmarkFind.Empty };
            if (b.Ghost) return new BookmarkHit { Find = BookmarkFind.Ghost, Mark = b };
            switch (b.Kind)
            {
                case BookmarkKinds.Piece:
                    if (b.InstanceId is int id && FindItem(s, id) is { } i && i.Owner == b.Zone && (b.Zone == ItemInstance.Carried || b.Zone == s.Ground))
                        return new BookmarkHit { Find = BookmarkFind.Found, Mark = b, Item = i };
                    break;
                case BookmarkKinds.Stack:
                    if (b.Zone == ItemInstance.Carried || b.Zone == s.Ground)
                    {
                        var stacks = StackOf(s, b.Zone, b.ItemId, b.Side, b.Batch);
                        if (stacks.Count > 0) return new BookmarkHit { Find = BookmarkFind.Found, Mark = b, Item = stacks[0] };
                    }
                    break;
                case BookmarkKinds.Fire:
                    if (b.FireId != null && FireAt(s, b.FireId) is { } f && f.Place == s.Ground)
                        return new BookmarkHit { Find = BookmarkFind.Found, Mark = b, FireId = f.Id };
                    break;
                case BookmarkKinds.Facility:
                    if (b.FacilityKey != null && FacilityMarkHere(s, b.FacilityKey))
                        return new BookmarkHit { Find = BookmarkFind.Found, Mark = b, FacilityKey = b.FacilityKey };
                    break;
            }
            return new BookmarkHit { Find = BookmarkFind.Lost, Mark = b };
        }

        /// <summary>书签对象的名称（数字层号键、读屏「书签{n}，{对象名}」、灰卡）：单件读卡面名（水瓶三态名），堆叠物读卡面标题，火堆／柴炉读设施名；对象已不在时用设签时的物品名。</summary>
        public string BookmarkName(GameState s, MapBookmark b)
        {
            if (b.Kind == BookmarkKinds.Fire)
                return b.FireId != null && FireAt(s, b.FireId) is { } f ? CardStates.FireName(f.Fac) : "火堆";
            if (b.Kind == BookmarkKinds.Facility) return FacilityMarkName(s, b.FacilityKey ?? "");
            if (b.Kind == BookmarkKinds.Piece && !b.Ghost && b.InstanceId is int id && FindItem(s, id) is { } i)
                return BottleName(i) ?? ItemName(i.ItemId);
            return b.Kind == BookmarkKinds.Stack ? CardTitle(b.ItemId, b.Side) : ItemName(b.ItemId);
        }

        /// <summary>
        /// 每个变更边界（<see cref="UpdateFlags"/>，先于 SyncLayout 剪掉手排里已不在的卡）：地面单件书签仍在该地面时记下它在卡片顺序里的位置；
        /// 被拾入随身的转成原位灰卡（S14 D9 B63b Q1064），原位取手排里它原来的位置（没有手排时取最近一次记下的位置）；
        /// 灰卡对应的那件又放回设签地面时恢复指向实物（02 本批次要问题按 A）。其余书签不动（失效与否在查找时按实际判定）。
        /// </summary>
        public void SyncBookmarks(GameState s)
        {
            var marks = s.Bookmarks;
            if (marks == null || marks.Count == 0) return;
            foreach (var b in marks)
            {
                if (b.Kind != BookmarkKinds.Piece || b.Zone != b.Map || b.InstanceId is not int id) continue;
                var i = FindItem(s, id);
                if (i != null && i.Owner == b.Zone)
                {
                    b.Ghost = false;
                    var at = OrderedCards(s, b.Zone).IndexOf(CardKey(i));
                    if (at >= 0) b.At = at;
                    continue;
                }
                if (b.Ghost || i == null || i.Owner != ItemInstance.Carried) continue;
                b.Ghost = true;
                var key = $"{b.Zone}|{i.ItemId}|{i.InstanceId}";
                if (s.Layout.TryGetValue(b.Zone, out var saved) && saved.Contains(key))
                {
                    var live = new HashSet<string>(NaturalCards(s, b.Zone)) { key };
                    b.At = saved.Where(live.Contains).Distinct().ToList().IndexOf(key);
                }
            }
        }

        // ───────────── B63a1：已建成设施的书签（02 Q1231 A） ─────────────

        /// <summary>遮蔽棚的设施书签键（每区一座）。</summary>
        public static string ShelterMarkKey(string ground) => "shelter|" + ground;
        /// <summary>床垫的设施书签键（每区一张）。</summary>
        public static string BedMarkKey(string ground) => "bed|" + ground;
        /// <summary>晾制架的设施书签键（每区一座）。</summary>
        public static string DryingMarkKey(string ground) => "drying|" + ground;
        /// <summary>安全屋的设施书签键（每个地点一座）。</summary>
        public static string SafehouseMarkKey(string location) => "safehouse|" + location;

        /// <summary>
        /// B63a1（02 Q1231 A；S14 B63a1「已建成设施从面板标题设书签」）：当前地图上点卡就开自身面板、可从面板标题设书签的已建成设施（键, 卡名），按设施栏顺序：
        /// 已建成的遮蔽棚、床垫（<see cref="FacilityCardsHere"/>）、安全屋（当前地点已建成）、每座自建工坊与公共设施（键沿 <see cref="CraftWorkspace.Key"/>，
        /// 含工作台、锻炉、陶窑、固定净水台等；两座同名设施按各自实例键区分）、晾制架。火堆／柴炉沿右栏入口（<see cref="BookmarkKinds.Fire"/>），未完工工地不在内（Q1063）。只读。
        /// 卡名：遮蔽棚、床垫、晾制架、安全屋沿 Q1012 设施名（<see cref="SiteFacilityNames"/>；安全屋有玩家改的名字时用它，同设施栏卡名），工坊与公共设施沿工作区名。
        /// </summary>
        public List<(string Key, string Name)> FacilityMarksHere(GameState s)
        {
            var list = new List<(string, string)>();
            var cards = FacilityCardsHere(s);
            foreach (var c in cards.Where(c => c.Kind is "shelter" or "bed" && c.Stage == FacilityStage.Built))
                list.Add((c.Kind == "bed" ? BedMarkKey(s.Ground) : ShelterMarkKey(s.Ground), SiteFacilityNames[c.Kind]));
            if (SafehouseBuilt(s, s.CurrentLocation))
                list.Add((SafehouseMarkKey(s.CurrentLocation), SafehouseCardName(s, s.CurrentLocation)));
            foreach (var c in cards.Where(c => c.Workspace != null))
                list.Add((c.Workspace!.Key, c.Workspace.Name));
            if (DryingRackHere(s)) list.Add((DryingMarkKey(s.Ground), SiteFacilityNames["build_drying_rack"]));
            return list;
        }

        /// <summary>这座设施此刻在当前地图（按实例键）。</summary>
        public bool FacilityMarkHere(GameState s, string key) => FacilityMarksHere(s).Any(m => m.Key == key);

        /// <summary>安全屋卡名：玩家改的名字，否则「安全屋」（Q1012）。</summary>
        private string SafehouseCardName(GameState s, string location) =>
            s.Locations.TryGetValue(location, out var l) && !string.IsNullOrWhiteSpace(l.Safehouse?.Name) ? l.Safehouse!.Name! : SiteFacilityNames["safehouse_base"];

        /// <summary>设施书签的对象名：设施此刻在本图时取卡名；已不在时按键的种类取原设施名（工坊按工坊名，公共设施按配置卡名）。</summary>
        public string FacilityMarkName(GameState s, string key)
        {
            foreach (var (k, n) in FacilityMarksHere(s)) if (k == key) return n;
            var parts = key.Split('|');
            switch (parts[0])
            {
                case "shelter": return SiteFacilityNames["shelter"];
                case "bed": return SiteFacilityNames["bed"];
                case "drying": return SiteFacilityNames["build_drying_rack"];
                case "safehouse": return parts.Length > 1 ? SafehouseCardName(s, parts[1]) : SiteFacilityNames["safehouse_base"];
                case "ws": return StationName(parts[parts.Length - 1]);
                case "pub": return Config.City.PublicStations.FirstOrDefault(p => p.Id == parts[parts.Length - 1])?.Name ?? key;
            }
            return key;
        }

        // ───────────── 开发：试玩起点 ─────────────

        /// <summary>
        /// 开发：B63b 书签组（只造起点，不设任何书签）。当前地面放一把简易斧（单件，验收「给地面的一把斧头设 2 号」）、两把石刀（同名单件牌组）、
        /// 野果两批（新鲜度 25%、100%，成牌组，验收「可枚举多批的合组先选择具体实卡」）、木材 3；随身放打火器 1。
        /// </summary>
        public string DebugBookmarkKit(GameState s)
        {
            CreateItems(s, "hatchet", 1, s.Ground);
            CreateItems(s, "stone_knife", 2, s.Ground);
            var early = CreateItems(s, "berry", 3, s.Ground).Single();
            early.ExpiresAt = s.GameMinute + 360;
            early.ShelfFullMinutes = 1440;
            CreateItems(s, "berry", 5, s.Ground);
            CreateItems(s, "wood", 3, s.Ground);
            CreateItems(s, "lighter", 1, ItemInstance.Carried);
            Normalize(s, s.Ground);
            Normalize(s, ItemInstance.Carried);
            UpdateFlags(s);
            var text = "开发：书签组——地面简易斧1、石刀2、野果两批（新鲜度25%、100%）、木材3；随身打火器1";
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }
    }
}
