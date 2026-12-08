using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B50b2 地面与清单容器的一个牌组（S14／S06 Q717、Q758、Q759、Q849、Q855、Q1200、Q1201）：同一真实 owner 内同物品＋同原卡侧（<see cref="GameEngine.CardSideOf"/>）。
    /// 只读视图，不改实物、不改存档；收展状态由界面会话按 <see cref="DeckKey"/> 记。
    /// </summary>
    public sealed class ListDeck
    {
        /// <summary>真实 owner（地面为地点／区，遗物箱、封存栏为各自容器 owner）。</summary>
        public string Owner { get; set; } = "";
        public string ItemId { get; set; } = "";
        /// <summary>原卡侧（地牢战利品 dr、教学、已鉴定、用过的修补包各包一侧等；普通为 null）。</summary>
        public string? Side { get; set; }
        /// <summary>组内全部实物，牌组顺序（<see cref="GameEngine.DeckOrder"/>）。</summary>
        public List<ItemInstance> Items { get; set; } = new List<ItemInstance>();
        /// <summary>展示成员（Q759：按份物一真实批次一成员，独立件一实例一成员）。</summary>
        public List<DeckMember> Members { get; set; } = new List<DeckMember>();
        /// <summary>地面：本组的卡片键，按当前手排顺序（第一个是锚点，Q1200）；清单容器为空。</summary>
        public List<string> Keys { get; set; } = new List<string>();

        /// <summary>收展会话键（S14 Q717：真实 owner＋itemId＋卡侧）。</summary>
        public string DeckKey => $"{Owner}|{ItemId}|{Side}";
        /// <summary>两个及以上展示成员才有「展开」／「堆叠」（Q717、Q759-A02）。</summary>
        public bool Toggle => GameEngine.DeckToggleShown(Members);
        /// <summary>收叠正面（牌组顺序第一件）。</summary>
        public ItemInstance Front => Items[0];
        /// <summary>收叠正面数量「×{总数}（预留{n}）」（Q855）。</summary>
        public string FrontQty => GameEngine.DeckFrontQty(Items);
        /// <summary>组内全部份数（含预留与占用）。</summary>
        public int Total => Items.Sum(i => i.Count);
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// 某地面（随身不用）的牌组，按手排顺序里每组最靠前的成员排（S14 Q1200 A：收叠在当前实际手排中该组最靠前的原成员位置）。
        /// 可堆叠物沿原卡片键（owner|itemId 或带卡侧）一组；不可堆叠的工具、装备、锅等按同物品＋同原卡侧把各自的卡片键合成一组（Q717）。只读。
        /// </summary>
        public List<ListDeck> GroundDecks(GameState s, string zone)
        {
            var decks = new List<ListDeck>();
            var byGroup = new Dictionary<(string id, string? side), ListDeck>();
            var items = s.Items.Where(i => i.Owner == zone).ToList();
            foreach (var key in OrderedCards(s, zone))
            {
                var parts = key.Split('|');
                if (parts.Length < 2) continue;
                string id;
                string? side;
                List<ItemInstance> members;
                if (parts.Length == 2 || CardSideOfKey(parts) != null)
                {
                    id = parts[1];
                    side = CardSideOfKey(parts);
                    members = items.Where(i => i.ItemId == id && CardSideOf(i) == side).ToList();
                }
                else
                {
                    var inst = items.FirstOrDefault(i => i.InstanceId.ToString() == parts[2]);
                    if (inst == null) continue;
                    id = inst.ItemId;
                    side = CardSideOf(inst);
                    members = new List<ItemInstance> { inst };
                }
                if (members.Count == 0) continue;
                if (!byGroup.TryGetValue((id, side), out var d))
                {
                    d = new ListDeck { Owner = zone, ItemId = id, Side = side };
                    byGroup[(id, side)] = d;
                    decks.Add(d);
                }
                d.Keys.Add(key);
                d.Items.AddRange(members);
            }
            foreach (var d in decks)
            {
                d.Items = DeckOrder(s, d.Items);
                d.Members = DeckMembers(s, d.Items);
            }
            return decks;
        }

        /// <summary>
        /// 清单容器（遗物／认领箱、远征回收箱、封存栏、远征物资窗当前节点地面）的牌组（S14 Q758、Q1201）：rows 为该清单原顺序的真实实物，
        /// 按同 owner＋物品＋原卡侧分组，组按原顺序里最靠前的成员排（组间沿原排列）；不同 owner 不混。只读。
        /// </summary>
        public List<ListDeck> ListDecks(GameState s, IEnumerable<ItemInstance> rows)
        {
            var decks = new List<ListDeck>();
            var byGroup = new Dictionary<(string owner, string id, string? side), ListDeck>();
            foreach (var i in rows)
            {
                var k = (i.Owner, i.ItemId, CardSideOf(i));
                if (!byGroup.TryGetValue(k, out var d))
                {
                    d = new ListDeck { Owner = i.Owner, ItemId = i.ItemId, Side = k.Item3 };
                    byGroup[k] = d;
                    decks.Add(d);
                }
                d.Items.Add(i);
            }
            foreach (var d in decks)
            {
                d.Items = DeckOrder(s, d.Items);
                d.Members = DeckMembers(s, d.Items);
            }
            return decks;
        }

        /// <summary>
        /// 地面拖动收叠牌组改手排位置（S14 Q1200 A：整组作为一个手排单位移动，其余组相对位置保持）：把界面插入线位置换算成「去掉本组全部卡片键后的手排列表」里的下标。
        /// units 为地面按显示顺序的各组（组键、该组卡片键按手排顺序、此刻画出的可拖卡数：收叠 1，展开为成员数）；dragged 为被拖那张卡所在组；
        /// visibleIndex 为网页插入线在「除被拖那一张以外的可拖卡」中的位置（drag.js indexIn）。插入线落在别组中间按该组之后，落在本组自身算原位。
        /// </summary>
        public static int DeckDropIndex(IReadOnlyList<(string deckKey, IReadOnlyList<string> keys, int visible)> units, string dragged, int visibleIndex, IReadOnlyList<string> layout)
        {
            var draggedKeys = new HashSet<string>(units.Where(u => u.deckKey == dragged).SelectMany(u => u.keys));
            var rest = layout.Where(k => !draggedKeys.Contains(k)).ToList();
            var entries = new List<int>();
            for (var u = 0; u < units.Count; u++)
            {
                var n = units[u].visible - (units[u].deckKey == dragged ? 1 : 0);
                for (var k = 0; k < n; k++) entries.Add(u);
            }
            int target;
            if (visibleIndex < 0) target = 0;
            else if (visibleIndex >= entries.Count) target = units.Count;
            else
            {
                var u = entries[visibleIndex];
                var first = visibleIndex == 0 || entries[visibleIndex - 1] != u;
                target = first ? u : u + 1;
            }
            // 落在本组（展开时本组其余成员）前：就是原位，插到本组之后第一个别组之前
            while (target < units.Count && units[target].deckKey == dragged) target++;
            if (target >= units.Count) return rest.Count;
            var anchor = units[target].keys.FirstOrDefault(k => !draggedKeys.Contains(k));
            var at = anchor == null ? -1 : rest.IndexOf(anchor);
            return at < 0 ? rest.Count : at;
        }

        /// <summary>收叠牌组整组改位（<see cref="InstantRequest.ReorderDeck"/>）：去掉这些卡片键后按原相对顺序整块插到 index；有键已不在该区整次拒绝。</summary>
        private ActionResult ReorderBlock(GameState s, InstantRequest r)
        {
            var list = OrderedCards(s, r.Zone);
            var keys = r.CardKeys!;
            if (keys.Any(k => !list.Contains(k))) return ActionResult.Fail("这张卡已不在该区域");
            var block = list.Where(keys.Contains).ToList();
            list.RemoveAll(keys.Contains);
            var index = r.Index < 0 ? 0 : r.Index > list.Count ? list.Count : r.Index;
            list.InsertRange(index, block);
            s.Layout[r.Zone] = list;
            return ActionResult.Success();
        }
    }
}
