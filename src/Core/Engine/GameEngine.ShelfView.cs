using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B63a2 每行浏览顺序（S06／S14 D19：「原顺序」「按名称」「按新鲜度」）。</summary>
    public enum ShelfSort { Manual, Name, Fresh }

    /// <summary>
    /// B63a2 卡行筛选与排序的玩家可见文字。原句出处：S14 D10「筛选」「重置筛选」「没有符合筛选的物品。」，S06 D10 八类筛选名称表，
    /// S06／S14 D19「排序」「原顺序」「按名称」「按新鲜度」。读屏名为 02 Q1210 按 A 的暂用句（开发记录 B63a2「暂用文案」）。
    /// </summary>
    public static class ShelfViewCopy
    {
        public const string Filter = "筛选";
        public const string ResetFilter = "重置筛选";
        public const string NoMatch = "没有符合筛选的物品。";
        public const string Sort = "排序";
        public const string Manual = "原顺序";
        public const string ByName = "按名称";
        public const string ByFresh = "按新鲜度";

        public const string Food = "食物";
        public const string Water = "水与容器";
        public const string Material = "材料";
        public const string Tool = "工具";
        public const string Gear = "装备";
        public const string Weapon = "武器与弹药";
        public const string Medical = "医疗";
        public const string Other = "其他";

        /// <summary>S06 D10 表的顺序。</summary>
        public static readonly string[] Categories = { Food, Water, Material, Tool, Gear, Weapon, Medical, Other };

        public static string SortName(ShelfSort s) => s switch { ShelfSort.Name => ByName, ShelfSort.Fresh => ByFresh, _ => Manual };

        /// <summary>暂用（02 Q1210 A）：筛选按钮读屏名「筛选，已选{n}类」。</summary>
        public static string FilterAria(int n) => $"筛选，已选{n}类";

        /// <summary>暂用（02 Q1210 A）：排序按钮读屏名「{行名}排序：{选项}」。</summary>
        public static string SortAria(string row, ShelfSort s) => $"{row}排序：{SortName(s)}";
    }

    /// <summary>
    /// 卡行上的一个排序／筛选单元（S06 D19「各行再各自对剩余可见根卡或卡组排序」）：随身一张根卡；地面一张卡，或一个有收展键的牌组（02 Q1212 A：
    /// 展开的牌组也整组当一个单元，成员在组内按牌组顺序连排）。只读视图，不改手排、实物或存档。
    /// </summary>
    public sealed class ShelfUnit
    {
        /// <summary>界面上画这个单元的卡片键（牌组为本组手排最靠前的卡片键，同 ItemShelf 原锚点）。</summary>
        public string Lead { get; set; } = "";
        /// <summary>本单元全部卡片键（手排顺序）。</summary>
        public List<string> Keys { get; set; } = new List<string>();
        public string ItemId { get; set; } = "";
        /// <summary>有收展键的地面牌组的会话键；单卡为 null。</summary>
        public string? DeckKey { get; set; }
        /// <summary>S06 D10 八类之一。</summary>
        public string Category { get; set; } = "";
        /// <summary>卡面公开名称（牌组读收叠正面）。</summary>
        public string Name { get; set; } = "";
        /// <summary>名称的拼音排序键（<see cref="ShelfPinyin.Key"/>）。</summary>
        public string NameKey { get; set; } = "";
        /// <summary>卡面公开的新鲜度整数百分比；没有可公开百分比为 null。</summary>
        public int? Fresh { get; set; }
        /// <summary>随身占的卡位数（02 Q1062 A：被筛掉时画同样多的暗格）；地面为 1。</summary>
        public int Slots { get; set; } = 1;
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// 物品属于 S06 D10 八类筛选里的哪一类：锅、水壶、水瓶等水用容器优先归「水与容器」（配置 containerId／canteen／bottle，便携滤水器载入时带 canteen，02 Q1215 A），
        /// 再按物品类别 food／material／tool／gear／weapon、ammo／medical；未匹配的（尸体、活性物质）归「其他」。腐败物 kind=material 归「材料」，随行医疗包等 kind=weapon 归「武器与弹药」（按表字面）。
        /// </summary>
        public string ShelfCategory(string itemId)
        {
            if (!_items.TryGetValue(itemId, out var c)) return ShelfViewCopy.Other;
            if (c.Kind == "water" || c.ContainerId != null || c.Canteen != null || c.Bottle != null) return ShelfViewCopy.Water;
            return c.Kind switch
            {
                "food" => ShelfViewCopy.Food,
                "material" => ShelfViewCopy.Material,
                "tool" => ShelfViewCopy.Tool,
                "gear" => ShelfViewCopy.Gear,
                "weapon" or "ammo" => ShelfViewCopy.Weapon,
                "medical" => ShelfViewCopy.Medical,
                _ => ShelfViewCopy.Other,
            };
        }

        /// <summary>
        /// 某行（随身或某地面）按原手排顺序的全部单元（S06 D19「默认原顺序，读玩家原手排」）。地面有收展键的牌组整组一个单元，落在本组手排最靠前成员处（S14 Q1200）。
        /// </summary>
        public List<ShelfUnit> ShelfUnits(GameState s, string zone)
        {
            var carried = zone == ItemInstance.Carried;
            var items = s.Items.Where(i => i.Owner == zone).ToList();
            var decks = carried ? null : GroundDecks(s, zone);
            var deckOf = decks?.SelectMany(d => d.Keys.Select(k => (k, d))).ToDictionary(x => x.k, x => x.d);
            var units = new List<ShelfUnit>();
            foreach (var key in OrderedCards(s, zone))
            {
                var deck = deckOf != null && deckOf.TryGetValue(key, out var dk) ? dk : null;
                if (deck != null && deck.Toggle)
                {
                    if (key != deck.Keys[0]) continue;
                    units.Add(DeckUnit(s, deck));
                    continue;
                }
                var parts = key.Split('|');
                if (parts.Length < 2) continue;
                var side = CardSideOfKey(parts);
                if (parts.Length == 2 || side != null)
                {
                    var id = parts[1];
                    var list = items.Where(i => i.ItemId == id && CardSideOf(i) == side).ToList();
                    if (list.Count == 0) continue;
                    units.Add(new ShelfUnit
                    {
                        Lead = key, Keys = new List<string> { key }, ItemId = id, Category = ShelfCategory(id),
                        Name = CardTitle(id, side), NameKey = ShelfPinyin.Key(CardTitle(id, side)),
                        Fresh = StackFresh(s, zone, id, side, list),
                        Slots = carried ? Math.Max(1, RootCardsOf(s, list.Select(i => i.InstanceId))) : 1,
                    });
                }
                else
                {
                    var t = items.FirstOrDefault(i => i.InstanceId.ToString() == parts[2]);
                    if (t == null) continue;
                    units.Add(PieceUnit(s, t, key));
                }
            }
            return units;
        }

        private ShelfUnit DeckUnit(GameState s, ListDeck d)
        {
            var u = _items[d.ItemId].IsStackable
                ? new ShelfUnit { ItemId = d.ItemId, Name = CardTitle(d.ItemId, d.Side), Fresh = StackFresh(s, d.Owner, d.ItemId, d.Side, d.Items) }
                : PieceUnit(s, d.Front, d.Keys[0]);
            u.Lead = d.Keys[0];
            u.Keys = d.Keys.ToList();
            u.DeckKey = d.DeckKey;
            u.Category = ShelfCategory(d.ItemId);
            u.NameKey = ShelfPinyin.Key(u.Name);
            u.Slots = 1;
            return u;
        }

        /// <summary>独立件（工具、装备、水瓶、尸体、锅等）：名称读卡面（水瓶三态名），新鲜度读本件（已腐败没有百分比）。</summary>
        private ShelfUnit PieceUnit(GameState s, ItemInstance t, string key)
        {
            var name = BottleName(t) ?? ItemName(t.ItemId);
            return new ShelfUnit
            {
                Lead = key, Keys = new List<string> { key }, ItemId = t.ItemId, Category = ShelfCategory(t.ItemId),
                Name = name, NameKey = ShelfPinyin.Key(name),
                Fresh = IsSpoiled(s, t) ? null : FreshnessPercent(s, t),
                Slots = 1,
            };
        }

        /// <summary>
        /// 可堆叠物卡面公开的新鲜度（S06 D19「按卡面当前公开的整数百分比……合组用原正面批次公开值」）：正面批次＝按到期近→远（无期限在后）、实例号排好的
        /// 有期限未腐败份里第一份未预留的（都预留取第一份），同 ItemShelf 第二行与 CardStates.PausedCardLine 的正面；随身多批占多格铺成叠卡时取最前一批。
        /// 整张卡都腐败、腐败物、无保质机制的没有百分比。卡面写「含新鲜度暂停」的也按这一正面批次的百分比（02 Q1214 A）。
        /// </summary>
        private int? StackFresh(GameState s, string zone, string id, string? side, IEnumerable<ItemInstance> all)
        {
            if (id == SpoiledMatterId) return null;
            var list = all.OrderBy(i => i.ExpiresAt ?? int.MaxValue).ThenBy(i => i.InstanceId).ToList();
            if (zone == ItemInstance.Carried)
            {
                var kb = BatchesOf(s, zone, id).Where(b => CardSideOf(b.Stacks[0]) == side).ToList();
                if (kb.Count > 1 && RootCardsOf(s, list.Select(i => i.InstanceId)) > 1)
                {
                    if (kb[0].Spoiled) return null;
                    list = kb[0].Stacks;
                }
            }
            var live = list.Where(i => (i.ExpiresAt.HasValue || i.ShelfPausedMinutes.HasValue) && !IsSpoiled(s, i)).ToList();
            if (live.Count == 0) return null;
            var front = live.FirstOrDefault(i => i.ReservedBy == null) ?? live[0];
            return FreshnessPercent(s, front);
        }

        /// <summary>单元是否命中所选类别（S14 D10「零个类别视为全部」，多选命中任一）。</summary>
        public static bool ShelfMatches(ShelfUnit u, IReadOnlyCollection<string>? categories) =>
            categories == null || categories.Count == 0 || categories.Contains(u.Category);

        /// <summary>
        /// 某行此刻显示的单元：先按共享筛选留下命中的，再按本行排序重排（S06 D19「先应用 D10 的同一组筛选，各行再各自对剩余可见根卡或卡组排序」）。
        /// 名称按拼音键升序；新鲜度由低到高、无百分比的排在后面；同名或同值、以及无百分比的之间都按原手排稳定排列。只返回新列表，不改手排、实物或存档。
        /// </summary>
        public static List<ShelfUnit> ShelfView(IEnumerable<ShelfUnit> units, IReadOnlyCollection<string>? categories, ShelfSort sort)
        {
            var shown = units.Where(u => ShelfMatches(u, categories)).ToList();
            return sort switch
            {
                ShelfSort.Name => shown.OrderBy(u => u.NameKey, StringComparer.Ordinal).ToList(),
                ShelfSort.Fresh => shown.OrderBy(u => u.Fresh.HasValue ? 0 : 1).ThenBy(u => u.Fresh ?? 0).ToList(),
                _ => shown,
            };
        }

        /// <summary>
        /// 筛选中「原顺序」行的同区插入线（S14 D10 筛选不改原摆放；随身行）：网页插入线下标按画出的可见卡（不含被拖那张）算，换算成去掉被拖卡后的手排下标——
        /// 落在某张可见卡前就插在它前面，落在最后就接在最后一张可见卡之后（被隐藏的卡原相对位置不变）。
        /// </summary>
        public static int ShelfDropIndex(IReadOnlyList<string> layout, string dragged, IReadOnlyList<string> visible, int visibleIndex)
        {
            var rest = layout.Where(k => k != dragged).ToList();
            var shown = visible.Where(k => k != dragged && rest.Contains(k)).ToList();
            if (shown.Count == 0) return visibleIndex <= 0 ? 0 : rest.Count;
            if (visibleIndex < 0) visibleIndex = 0;
            if (visibleIndex < shown.Count) return rest.IndexOf(shown[visibleIndex]);
            return rest.IndexOf(shown[shown.Count - 1]) + 1;
        }

        // ───────────── 开发：试玩起点 ─────────────

        /// <summary>
        /// 开发：B63a2 卡行整理组（只造起点）。当前地面放齐八类：野果两批（一批新鲜度25%、一批100%，成牌组）、空水瓶＋瓶装净水（水瓶牌组）、木材（无保质）、
        /// 石刀、衬垫护具、砍刀、9mm弹、草药、狼尸体（新鲜度50%）；随身野果22（同批超堆叠占两格）、烤肉1（新鲜度50%）、打火器1，共 3 张卡占 4 格。
        /// </summary>
        public string DebugShelfViewKit(GameState s)
        {
            var early = CreateItems(s, "berry", 3, s.Ground).Single();
            early.ExpiresAt = s.GameMinute + 360;
            early.ShelfFullMinutes = 1440;
            CreateItems(s, "berry", 5, s.Ground);
            if (BottleItemId is string bottle)
            {
                CreateItems(s, bottle, 1, s.Ground);
                CreateBottles(s, "clean_water", 500 / WaterUnitMl("clean_water"), s.Ground);
            }
            CreateItems(s, "wood", 4, s.Ground);
            CreateItems(s, "stone_knife", 1, s.Ground);
            CreateItems(s, "padded_vest", 1, s.Ground);
            CreateItems(s, "machete", 1, s.Ground);
            CreateItems(s, "ammo_9mm", 6, s.Ground);
            CreateItems(s, "herb", 2, s.Ground);
            var wolf = CreateItems(s, "carcass_wolf", 1, s.Ground).Single();
            if (wolf.ExpiresAt.HasValue && wolf.ShelfFullMinutes is int wf && wf > 1) wolf.ExpiresAt = s.GameMinute + wf / 2;
            CreateItems(s, "berry", 22, ItemInstance.Carried);
            var meat = CreateItems(s, "cooked_meat", 1, ItemInstance.Carried).Single();
            if (meat.ShelfFullMinutes is int mf && mf > 1) meat.ExpiresAt = s.GameMinute + mf / 2;
            CreateItems(s, "lighter", 1, ItemInstance.Carried);
            Normalize(s, s.Ground);
            Normalize(s, ItemInstance.Carried);
            UpdateFlags(s);
            var text = "开发：卡行整理组——地面野果两批（新鲜度25%、100%）、空水瓶＋瓶装净水、木材4、石刀、衬垫护具、砍刀、9mm弹6、草药2、狼尸体（新鲜度50%）；随身野果22（占两格）、烤肉1（新鲜度50%）、打火器1";
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }
    }
}
