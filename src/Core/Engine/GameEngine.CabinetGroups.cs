using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B50b1 安全屋柜子按组存取的正式文字。逐字出处：《重墨 V2 开工裁定与界面逐字稿》「2026-11-15 B50b Q757—Q762」键表（carried／ground／cabinet／deck／groupRow／
    /// quantity／store／takeCarried／takeGround／plan／planDetails／changed／current／batchPhysical／batchAvailable／batchReserved／batchOccupied／expand／collapse／
    /// expandAria／collapseAria／noQuantity／someRoomPortions／someRoomPieces／batchPhysicalPiece）、「2026-11-15 Q711—Q719」表（最近到期、批次明细／收起明细、
    /// 全预留／全占用／混合、柜子放不下）、「Q666—Q671」表（数量越界、来源组不足）、「2026-11-16 B50b Q848—Q855」表（Q853 最多可取{n}件／份）；
    /// 合同 assets/20261115/inventory-provenance-and-decks-q711-q719.json（copy、q757ToQ762.copy、q848ToQ855.copy）。
    /// 带「暂用」注明的是开发方按 Q1024 授权暂用的写法（时长改新鲜度），登记在开发记录 B50b1「暂用文案」。
    /// </summary>
    public static class CabinetCopy
    {
        public const string Carried = "随身";
        public const string Ground = "屋内地面";
        public const string Quantity = "数量";
        public const string Store = "放进柜子";
        public const string TakeCarried = "取到随身";
        public const string TakeGround = "取到屋内地面";
        public const string PlanDetails = "存取明细";
        public const string Changed = "物品已变，请重选。";
        public const string BatchExpand = "批次明细";
        public const string BatchHide = "收起明细";
        public const string NoQuantity = "当前没有可转移的数量。";
        public const string Reserved = "该物品已被预留";
        public const string Occupied = "行动占用：该物品正被当前行动使用";
        public const string HeldMixed = "该组物品均被预留或占用。";
        public const string GroupShort = "该来源组可用数量不足，请重新选择数量。";
        public const string Expand = "展开";
        public const string Collapse = "堆叠";

        public static string CabinetTitle(int groups) => $"柜内（{groups}组）";
        public static string Deck(int cards) => $"牌组 · {cards}张";
        public static string GroupRow(int total, int movable, long grams) => $"×{total} · 可移{movable} · {Fmt.KgValue(grams)}公斤";
        public static string Plan(string name, int n) => $"本次：{name}×{n}";
        public static string Current(string name, string summary) => string.IsNullOrEmpty(summary) ? $"当前：{name}" : $"当前：{name} · {summary}";
        public static string BatchPhysical(int total, long unitGrams) => $"×{total} · {Fmt.KgValue(unitGrams)}公斤/份";
        public static string BatchPhysicalPiece(int total, long unitGrams) => $"×{total} · {Fmt.KgValue(unitGrams)}公斤/件";
        public static string BatchAvailable(int n) => $"可用×{n}";
        public static string BatchReserved(int n) => $"预留×{n}";
        public static string BatchOccupied(int n) => $"占用×{n}";
        /// <summary>Q716「最近到期：{时长}」——暂用（Q1024）：{时长}换成可移集合最早到期那批的「新鲜度{n}%」（S06 Q1000 玩家界面不显示剩余时长）。</summary>
        public static string Nearest(int percent) => $"最近到期：{GameEngine.FreshnessText(percent)}";
        public static string ExpandAria(string name, int cards) => $"展开{name}（{cards}张）";
        public static string CollapseAria(string name, int cards) => $"堆叠同组{name}（{cards}张）";
        public static string InvalidQuantity(int max) => $"请输入1到{max}之间的整数。";
        public static string NoRoom(string name, long cabinetGrams, long capGrams) => $"柜子放不下{name}（{Fmt.KgValue(cabinetGrams)}/{Fmt.KgValue(capGrams)}公斤）。";
        public static string SomeRoom(int max, string name, long capGrams, bool pieces) =>
            $"最多还能放{max}{(pieces ? "件" : "份")}{name}（柜子容量{Fmt.KgValue(capGrams)}公斤）。";
        /// <summary>Q853：随身五卡／30 公斤限制的最大数提示，独立件「最多可取{n}件」，普通按份物「最多可取{n}份」。</summary>
        public static string MaxTake(int n, bool pieces) => $"最多可取{n}{(pieces ? "件" : "份")}";
    }

    /// <summary>柜子面板的三个来源区（S06 Q760 A：「随身」「屋内地面」两个小标题，柜内独立）。</summary>
    public enum CabinetSource { Cabinet, Carried, Floor }

    /// <summary>组级按钮的去向：来源区「放进柜子」，柜内「取到随身」「取到屋内地面」。</summary>
    public enum CabinetTarget { Store, TakeCarried, TakeFloor }

    /// <summary>
    /// 牌组的一个展示成员（S06／S14 Q759 A）：普通按份物一个真实批次一个成员（批次键含预留段，预留拆出的另算一张；同批跨满堆的多个实例合成一个成员）；
    /// 不可堆叠的独立件每个实例一个成员。只读、不改实物。
    /// </summary>
    public sealed class DeckMember
    {
        public string Key { get; set; } = "";
        /// <summary>本成员的全部真实实例（牌组顺序）。</summary>
        public List<ItemInstance> Stacks { get; set; } = new List<ItemInstance>();
        public ItemInstance Head => Stacks[0];
        /// <summary>本成员自己的数量（Q855 展开成员只写自己的「×{数量}」）。</summary>
        public int Count => Stacks.Sum(i => i.Count);
        /// <summary>本成员里带行动预留标记的份数。</summary>
        public int Reserved => Stacks.Where(i => i.ReservedBy != null).Sum(i => i.Count);
        /// <summary>是不是单个独立实例（不可堆叠：工具、装备、锅、水壶、水瓶、尸体等）。</summary>
        public bool Single { get; set; }
    }

    /// <summary>柜子面板一个组行的只读数据（S06 Q670／Q716／Q757／Q759—Q762、Q1195—Q1198）。</summary>
    public sealed class CabinetGroupView
    {
        public CabinetSource Source { get; set; }
        public string Owner { get; set; } = "";
        public string ItemId { get; set; } = "";
        /// <summary>组的卡侧（<see cref="GameEngine.CabinetSideOf"/>：同品阶修补包的满包与用过的包同侧，Q1195）。</summary>
        public string? Side { get; set; }
        /// <summary>组名（Q1197：水瓶、滤水器等组级用基础物名；其余沿卡片标题）。</summary>
        public string Name { get; set; } = "";
        /// <summary>数量单位是「件」（独立件与修补包，Q757／Q853／Q1195）；否则「份」。</summary>
        public bool Pieces { get; set; }
        /// <summary>组内全部真实实物份数／件数（含预留与占用，Q716）。</summary>
        public int Total { get; set; }
        /// <summary>当前可移动数（未预留、未被行动占用、未部署、未到期待转换）。</summary>
        public int Movable { get; set; }
        public int Reserved { get; set; }
        /// <summary>行动占用（未预留但被当前行动锁定）的份数。</summary>
        public int Occupied { get; set; }
        /// <summary>组内全部实物连同容器内容的克重，每件只计一次（Q716）。</summary>
        public long Grams { get; set; }
        /// <summary>可移集合里最早到期那批的新鲜度（Q716 最近到期；没有可移的有期限物为 null）。</summary>
        public int? NearestFreshness { get; set; }
        /// <summary>可移数为 0 时的具体原因（Q719）；有可移时为 null。</summary>
        public string? Held { get; set; }
        /// <summary>组内全部实物（牌组顺序，Q717）。</summary>
        public List<ItemInstance> Items { get; set; } = new List<ItemInstance>();
        /// <summary>可移实物，按本区组级操作的取用顺序（柜内修补包按 Q1195 剩余耐久低到高）。</summary>
        public List<ItemInstance> Order { get; set; } = new List<ItemInstance>();
        /// <summary>展示成员（Q759）。</summary>
        public List<DeckMember> Members { get; set; } = new List<DeckMember>();

        /// <summary>会话里数量草稿、明细收展的键（来源区＋owner＋物品＋卡侧）。</summary>
        public string Key => $"{Source}|{Owner}|{ItemId}|{Side}";
        /// <summary>牌组收展的会话键（S14 Q717：真实 owner＋itemId＋卡侧）。</summary>
        public string DeckKey => $"{Owner}|{ItemId}|{Side}";
    }

    /// <summary>组级一次存取的只读计划（S06 Q757「同份只读计划算出实际所取批次／独立实例」）。</summary>
    public sealed class CabinetPlanView
    {
        public List<(ItemInstance inst, int n)> Picks { get; set; } = new List<(ItemInstance, int)>();
        /// <summary>「本次：{物名}×{数量}」。</summary>
        public string PlanText { get; set; } = "";
        /// <summary>「存取明细」下各行：独立件逐件「当前：{物名} · {原实例摘要}」；普通按份物逐批「{物名}×{数量}（新鲜度{n}%）」（Q1000 清单写法）。</summary>
        public List<string> Details { get; set; } = new List<string>();
        /// <summary>独立件计划的快照（提交时比对，变了整次拒「物品已变，请重选。」）；按份物为 null（Q606 实时重配）。</summary>
        public string? Stamp { get; set; }
    }

    /// <summary>
    /// B50b1 安全屋柜子按组存取（S06 文首 2026-12-08 B50b1 节 Q1195—Q1198、Q670、Q716—Q719、Q757—Q762、Q848—Q855 柜内部分；S09／S14 同名节）。
    /// 柜内、本人随身、屋内地面三区各按真实 owner＋物品＋原卡侧归组（同品阶修补包满包与用过的包同组，Q1195）；每组可选数量 N，
    /// 普通按份物沿 Q606 早到期优先配批、末批只拆缺额，独立件按 Q757 组内顺序取前 N 件可移物，柜内修补包取出按 Q1195 剩余耐久低到高。
    /// 每个去向按同一计划前缀逐项预演容量；提交时先做到期转换、重算同一计划，全部通过才原子移动、只写一条日志，失败整次不动、不缩量、不换来源。
    /// 原单件路径（<see cref="InstantRequest.StoreCabinet"/>／<see cref="InstantRequest.TakeCabinet"/> 不带组）保留，供随身平铺件与展开成员的单件按钮使用。
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 牌组纯函数（B50b2 地面／箱栏复用） ─────────────

        /// <summary>
        /// 牌组内顺序（S14 Q717 总控落实）：真实有效到期近→远、无期限在后；同到期品质白→绿→蓝；再稳定实例 ID。受保护原料按暂停后的有效到期（C＋R），
        /// 不拿冻结前旧截止冒充仍会到期。只读。
        /// </summary>
        public List<ItemInstance> DeckOrder(GameState s, IEnumerable<ItemInstance> items) =>
            items.OrderBy(i => EffectiveExpiry(s, i) ?? int.MaxValue).ThenBy(QualityRank).ThenBy(i => i.InstanceId).ToList();

        /// <summary>
        /// 牌组展示成员（S06／S14 Q759 A）：不可堆叠的独立件每实例一个成员；可堆叠物按真实批次键（含预留段、修补包用过的包各自一批）合成一个成员，
        /// 同批跨满堆的多个实例合计一个成员。成员按牌组顺序里首次出现的先后。张数＝成员数，不是份数或随身占格。
        /// </summary>
        public List<DeckMember> DeckMembers(GameState s, IEnumerable<ItemInstance> items)
        {
            var members = new List<DeckMember>();
            var byKey = new Dictionary<string, DeckMember>();
            foreach (var i in DeckOrder(s, items))
            {
                var single = !IsStackableInst(i) && !IsSpoiledMatter(i);
                var key = single ? "#" + i.InstanceId : "b|" + BatchKeyOf(i);
                if (!byKey.TryGetValue(key, out var m))
                {
                    m = new DeckMember { Key = key, Single = single };
                    byKey[key] = m;
                    members.Add(m);
                }
                m.Stacks.Add(i);
            }
            return members;
        }

        /// <summary>牌组只有一个展示成员时隐藏收展键（S14 Q717、Q759-A02）。</summary>
        public static bool DeckToggleShown(IReadOnlyCollection<DeckMember> members) => members.Count >= 2;

        /// <summary>收叠正面数量「×{总数}（预留{n}）」（Q855 A：总数含预留，真实预留＞0 才括注）。</summary>
        public static string DeckFrontQty(IEnumerable<ItemInstance> items)
        {
            var list = items.ToList();
            return CardStates.ItemQtyText(list.Sum(i => i.Count), list.Where(i => i.ReservedBy != null).Sum(i => i.Count));
        }

        // ───────────── 当前件摘要（Q762、Q1196、Q1197） ─────────────

        /// <summary>
        /// 具体件的「{原实例摘要}」（S06 Q762 A、Q1196 A、Q1197 A）：非白品质公开名（白色省略）＋原一行适用状态——锅「{水名}{毫升}毫升」或「空锅」接「食材{已占}/{槽数}」
        /// （沿火堆旁锅的水况与食材槽用语）；分量水壶、滤水器沿原水况「{水名} {毫升}/{容量}毫升」；水瓶有水写「{毫升}毫升」（名字已是三态名）；
        /// 耐久「耐久{当前}/{上限}」或「已损坏」、弹仓「弹{n}」、有期限「新鲜度{n}%」（B58 取代保质时长）。缺项省略，项间「 · 」，不留悬空分隔符。
        /// 永久丢弃确认的逐件项复用它（Q1196「永久丢弃清单复用同一摘要」）。
        /// </summary>
        public string InstanceSummary(GameState s, ItemInstance i)
        {
            var parts = new List<string>();
            if (_items.TryGetValue(i.ItemId, out var cfg) && cfg.IsEquipment && (i.Quality ?? "white") != "white") parts.Add(QualityName(i));
            if (IsPot(i))
            {
                var liquid = PotLiquid(s, i.InstanceId);
                parts.Add(liquid == null ? "空锅" : $"{ItemName(liquid)}{PotUnits(s, i.InstanceId) * PotConfig(i).UnitMl}毫升");
                parts.Add($"食材{PotFood(s, i.InstanceId).Count}/{PotConfig(i).FoodSlots}");
            }
            else if (IsBottle(i))
            {
                if (i.LiquidMl > 0 && i.LiquidId != null) parts.Add($"{i.LiquidMl}毫升");
            }
            else if (CanteenOf(i) != null) parts.Add(CanteenLabel(i));
            if (i.Durability.HasValue && i.MaxDurability.HasValue) parts.Add(i.Durability.Value <= 0 ? "已损坏" : $"耐久{DurabilityText(i)}");
            if (i.LoadedAmmoId != null) parts.Add($"弹{i.LoadedAmmo}");
            if (FreshnessPercent(s, i) is int fp) parts.Add(FreshnessText(fp));
            return string.Join(" · ", parts);
        }

        /// <summary>「当前：{物名} · {原实例摘要}」（逐字稿 current）；摘要为空时只写「当前：{物名}」。</summary>
        public string CurrentLine(GameState s, ItemInstance i) => CabinetCopy.Current(InstanceName(i), InstanceSummary(s, i));

        // ───────────── 归组 ─────────────

        /// <summary>
        /// 柜子面板的归组卡侧：同品阶修补包的满包与用过的包同组（S06 Q1195「同品阶满包和使用过的包在同一组级行」），用过的包不再按「pu&lt;实例号&gt;」各自成侧；
        /// 其余沿 <see cref="CardSideOf"/>（地牢战利品、教学、已鉴定等原分侧）。
        /// </summary>
        public string? CabinetSideOf(ItemInstance i) =>
            i.IsUsedFieldPatch ? (i.RewardOrigin != null ? RewardCardSuffix : null) : CardSideOf(i);

        /// <summary>本组数量单位是「件」：不可堆叠的独立件与修补包（Q757 独立件 N 为件数；Q1195 修补包每包计 1 件、Q853 用「件」）。腐败物按份。</summary>
        public bool CabinetPieces(string itemId) =>
            itemId != SpoiledMatterId && _items.TryGetValue(itemId, out var c) && (!c.IsStackable || c.FieldPatch != null);

        /// <summary>组名（Q1197 A：水瓶、滤水器等组级用基础物名，逐件仍各自三态名；其余沿卡片标题）。</summary>
        public string CabinetGroupName(string itemId, string? side) => CardTitle(itemId, side);

        /// <summary>柜子面板某来源区的 owner：柜内为这间柜子，随身为本人，屋内地面为本屋地面。</summary>
        public string? CabinetSourceOwner(GameState s, CabinetSource src) => src switch
        {
            CabinetSource.Cabinet => CabinetOwnerOf(s, s.CurrentLocation),
            CabinetSource.Carried => ItemInstance.Carried,
            _ => s.CurrentZone == SafehouseZone ? s.Ground : null,
        };

        /// <summary>这件实物能否作为柜子组级存取的候选（未预留、未被行动占用、未部署、未到期待转换）。</summary>
        private bool CabinetMovable(GameState s, ItemInstance i) => i.ReservedBy == null && !IsLocked(s, i) && !IsDeployed(s, i) && !DueToSpoil(s, i);

        /// <summary>柜子面板某区的全部组（物品配置顺序、同物品按卡侧；随身与屋内地面不含锅里的东西）。</summary>
        public List<CabinetGroupView> CabinetGroups(GameState s, CabinetSource src)
        {
            var owner = CabinetSourceOwner(s, src);
            if (owner == null) return new List<CabinetGroupView>();
            int Order(string id) => Config.Items.FindIndex(c => c.Id == id);
            return s.Items.Where(i => i.Owner == owner)
                .GroupBy(i => (i.ItemId, Side: CabinetSideOf(i)))
                .OrderBy(g => Order(g.Key.ItemId)).ThenBy(g => g.Key.Side ?? "")
                .Select(g => BuildCabinetGroup(s, src, owner, g.Key.ItemId, g.Key.Side, g.ToList()))
                .ToList();
        }

        /// <summary>某区某组（提交时按实时实物重建）；组里已无实物为 null。</summary>
        public CabinetGroupView? CabinetGroupOf(GameState s, CabinetSource src, string itemId, string? side)
        {
            var owner = CabinetSourceOwner(s, src);
            if (owner == null) return null;
            var items = s.Items.Where(i => i.Owner == owner && i.ItemId == itemId && CabinetSideOf(i) == side).ToList();
            return items.Count == 0 ? null : BuildCabinetGroup(s, src, owner, itemId, side, items);
        }

        private CabinetGroupView BuildCabinetGroup(GameState s, CabinetSource src, string owner, string itemId, string? side, List<ItemInstance> items)
        {
            var ordered = DeckOrder(s, items);
            var movable = ordered.Where(i => CabinetMovable(s, i)).ToList();
            // Q1195：柜内修补包组级取出按实际剩余耐久低到高，同耐久沿原稳定实例顺序（OrderBy 稳定）；其余区与其他物品沿牌组顺序（Q606／Q757）
            if (src == CabinetSource.Cabinet && FieldPatchOf(itemId) != null) movable = movable.OrderBy(PatchRemaining).ToList();
            var g = new CabinetGroupView
            {
                Source = src, Owner = owner, ItemId = itemId, Side = side,
                Name = CabinetGroupName(itemId, side), Pieces = CabinetPieces(itemId),
                Items = ordered, Order = movable,
                Total = items.Sum(i => i.Count),
                Movable = movable.Sum(i => i.Count),
                Reserved = items.Where(i => i.ReservedBy != null).Sum(i => i.Count),
                Occupied = items.Where(i => i.ReservedBy == null && IsLocked(s, i)).Sum(i => i.Count),
                Grams = items.Sum(i => (long)ItemGrams(s, i)),
                Members = DeckMembers(s, items),
            };
            var nearest = movable.Where(i => EffectiveExpiry(s, i).HasValue).OrderBy(i => EffectiveExpiry(s, i)).ThenBy(i => i.InstanceId).FirstOrDefault();
            g.NearestFreshness = nearest != null ? FreshnessPercent(s, nearest) : null;
            if (g.Movable <= 0) g.Held = HeldReason(g);
            return g;
        }

        /// <summary>
        /// Q719：真实组总数＞0 但可移 0 时保留具体原因——全预留「该物品已被预留」、全行动占用「行动占用：该物品正被当前行动使用」、
        /// 两者混合「该组物品均被预留或占用。」；只有没有这些具体原因时才「当前没有可转移的数量。」。
        /// </summary>
        private static string HeldReason(CabinetGroupView g)
        {
            if (g.Total > 0 && g.Reserved == g.Total) return CabinetCopy.Reserved;
            if (g.Total > 0 && g.Occupied == g.Total) return CabinetCopy.Occupied;
            if (g.Reserved > 0 && g.Occupied > 0 && g.Reserved + g.Occupied == g.Total) return CabinetCopy.HeldMixed;
            return CabinetCopy.NoQuantity;
        }

        // ───────────── 计划与去向容量 ─────────────

        /// <summary>
        /// 组级 N 的只读计划（Q757）：按本区组级顺序取前 N（按份物末批只拆缺额，修补包满包堆只拆所需包数）。
        /// N 不在 1..可移数之间为 null。独立件给快照，并在「存取明细」逐件列「当前：…」；按份物逐批列「{物名}×{数量}（新鲜度{n}%）」。
        /// </summary>
        public CabinetPlanView? CabinetPlan(GameState s, CabinetGroupView g, int count)
        {
            if (count < 1 || count > g.Movable) return null;
            var picks = PlanGroup(g.Order, count);
            var v = new CabinetPlanView { Picks = picks, PlanText = CabinetCopy.Plan(g.Name, count) };
            foreach (var (inst, n) in picks)
            {
                // 独立件逐件列（修补包满包堆拆出几包就列几行，每包 1 件）；按份物逐批合计本次份数
                if (g.Pieces) for (var k = 0; k < n; k++) v.Details.Add(CurrentLine(s, inst));
                else v.Details.Add($"{InstanceName(inst)}×{n}{FreshnessSuffixOf(s, inst)}");
            }
            if (g.Pieces) v.Stamp = CabinetStamp(s, picks);
            return v;
        }

        /// <summary>独立件计划快照：实选各件的稳定 ID、归属、数量、本次份额与状态（品质、耐久、水、弹仓、期限、预留）及锅内容。</summary>
        private string CabinetStamp(GameState s, List<(ItemInstance inst, int n)> picks) =>
            string.Join(";", picks.Select(x => StampOf(x.inst, x.n) + $":{x.inst.LoadedAmmo}"
                + (IsPot(x.inst) ? "{" + string.Join(",", PotContents(s, x.inst.InstanceId).Select(c => StampOf(c, c.Count))) + "}" : "")));

        /// <summary>按同一计划前缀逐项预演：前 n 件／份放进柜子后不超柜容量（容器连内容、每件只计一次，Q757／Q718）。</summary>
        private bool CabinetRoomOk(GameState s, List<ItemInstance> order, int n) =>
            n <= 0 || CabinetGrams(s, s.CurrentLocation) + PlanGrams(s, PlanGroup(order, n)) <= CabinetCapacityGrams;

        /// <summary>
        /// 某去向此刻最多能移多少（同一计划前缀，不跳过前面的重物去挑后面的轻物），以及想移 want 时超限的具体原因（Q718、Q853）；不超限原因为 null。
        /// 放进柜子：0 时「柜子放不下{物名}（{柜内重量}/{容量}公斤）。」，部分时「最多还能放{最大值}份／件{物名}（柜子容量{容量}公斤）。」；
        /// 取到随身：先五卡再 30 公斤，原句后接「最多可取{n}件／份」；取到屋内地面不限。
        /// </summary>
        public (int max, string? why) CabinetTargetLimit(GameState s, CabinetGroupView g, CabinetTarget t, int want)
        {
            var upTo = Math.Min(Math.Max(0, want), g.Movable);
            switch (t)
            {
                case CabinetTarget.Store:
                {
                    var max = MaxMonotone(g.Movable, n => CabinetRoomOk(s, g.Order, n));
                    if (want <= max) return (max, null);
                    return (max, max <= 0
                        ? CabinetCopy.NoRoom(g.Name, CabinetGrams(s, s.CurrentLocation), CabinetCapacityGrams)
                        : CabinetCopy.SomeRoom(max, g.Name, CabinetCapacityGrams, g.Pieces));
                }
                case CabinetTarget.TakeCarried:
                {
                    var max = MaxMonotone(g.Movable, n => GroupCardsOk(s, g.Order, n) && GroupWeightOk(s, g.Order, n));
                    if (want <= max) return (max, null);
                    var byCards = MaxMonotone(upTo, n => GroupCardsOk(s, g.Order, n));
                    if (byCards < upTo) return (max, byCards <= 0 ? RootCardsFullText(s) : $"{RootCardsFullText(s)}；{CabinetCopy.MaxTake(byCards, g.Pieces)}");
                    var hard = Config.Carry.HardGrams / 1000;
                    return (max, max <= 0 ? $"携带后将超过{hard}公斤，拿不动了" : $"携带后将超过{hard}公斤，{CabinetCopy.MaxTake(max, g.Pieces)}");
                }
                default:
                    return (g.Movable, null);
            }
        }

        /// <summary>
        /// 组级某个去向按钮此刻的禁用原因（null＝可用）：柜子门槛（屋内、战斗、行动）→ 可移为 0 的具体原因（Q719）→ 数量非法「请输入1到{最大值}之间的整数。」
        /// → 本去向容量（Q718／Q853）。各去向分别判断，不拿一个去向的容量套另一个。
        /// </summary>
        public string? CabinetButtonBlocked(GameState s, CabinetGroupView g, CabinetTarget t, string quantityText)
        {
            if (CabinetBlocked(s) is string why) return why;
            if (g.Held != null) return g.Held;
            var text = (quantityText ?? "").Trim();
            if (!int.TryParse(text, out var n) || n < 1 || n > g.Movable) return CabinetCopy.InvalidQuantity(g.Movable);
            return CabinetTargetLimit(s, g, t, n).why;
        }

        // ───────────── 提交 ─────────────

        /// <summary>
        /// 组级存取（InstantKind.StoreCabinet／TakeCabinet 带 Group）：门槛 → 先做到期转换 → 按实时实物重建该组 → 具体原因（Q719）→ 数量（不足「该来源组可用数量不足，
        /// 请重新选择数量。」）→ 去向容量（Q718／Q853）→ 独立件快照（变了「物品已变，请重选。」）→ 全部原子移动、只写一条日志、0 世界分钟。失败什么都不变。
        /// </summary>
        private ActionResult CabinetGroupTransfer(GameState s, InstantRequest r, bool store)
        {
            if (CabinetBlocked(s) is string blocked) return ActionResult.Fail(blocked);
            var here = s.CurrentLocation;
            var cab = CabinetOwnerOf(s, here)!;
            var owner = r.GroupOwner ?? "";
            CabinetSource src;
            if (store)
            {
                if (owner == ItemInstance.Carried) src = CabinetSource.Carried;
                else if (owner == s.Ground) src = CabinetSource.Floor;
                else return ActionResult.Fail("只能把随身或屋内地面的物品放进柜子");
            }
            else
            {
                if (owner != cab) return ActionResult.Fail("不是这间安全屋柜子里的物品");
                src = CabinetSource.Cabinet;
            }
            var zone = string.IsNullOrEmpty(r.Zone) ? ItemInstance.Carried : r.Zone;
            if (!store && zone != ItemInstance.Carried && zone != s.Ground) return ActionResult.Fail("只能取到随身或屋内地面");
            var target = store ? CabinetTarget.Store : zone == ItemInstance.Carried ? CabinetTarget.TakeCarried : CabinetTarget.TakeFloor;

            ConvertDueSpoilage(s);   // Q606-A02：确认前已到期的早批先按 Q610 转换，再用同组其余合格批次配够
            var g = CabinetGroupOf(s, src, r.GroupItemId ?? "", r.GroupSide);
            if (g == null) return ActionResult.Fail(CabinetCopy.NoQuantity);
            if (g.Held != null) return ActionResult.Fail(g.Held);
            if (r.Count < 1) return ActionResult.Fail(CabinetCopy.InvalidQuantity(g.Movable));
            if (r.Count > g.Movable) return ActionResult.Fail(CabinetCopy.GroupShort, g.Movable);
            var (max, why) = CabinetTargetLimit(s, g, target, r.Count);
            if (why != null) return ActionResult.Fail(why, max);
            var plan = CabinetPlan(s, g, r.Count)!;
            if (g.Pieces && r.PlanStamp != null && r.PlanStamp != plan.Stamp) return ActionResult.Fail(CabinetCopy.Changed);

            var dest = store ? cab : zone;
            foreach (var (inst, n) in plan.Picks) MoveItems(s, inst, n, dest);
            RecordSafehouse(s, here);
            if (store)
                Emit(s, GameEventKind.Info, $"把{(src == CabinetSource.Carried ? CabinetCopy.Carried : CabinetCopy.Ground)}的{g.Name}×{r.Count}放进{SafehouseName(s, here)}的柜子（柜内{Fmt.Kg(CabinetGrams(s, here))}/{Fmt.Kg(CabinetCapacityGrams)}）。");
            else
            {
                Emit(s, GameEventKind.Info, $"从{SafehouseName(s, here)}的柜子取出{g.Name}×{r.Count}到{(zone == ItemInstance.Carried ? CabinetCopy.Carried : CabinetCopy.Ground)}。");
                NoteTransfer(s);
            }
            UpdateFlags(s);
            return ActionResult.Success();
        }

        // ───────────── 开发：试玩起点 ─────────────

        /// <summary>
        /// 开发：B50b1 柜子按组存取试用组（只造起点；须人在已建安全屋屋内）。柜内：野果两批（2份2小时后到期、3份按原保质）、白色修补包（用过的剩30、用过的剩65、
        /// 满包一堆3）、金属锅（净水300毫升、生肉1）、水瓶三只（空、脏水500毫升、净水500毫升）、石刀两把（耐久不同）；随身：简易斧1把；屋内地面：木材3。
        /// </summary>
        public string DebugCabinetKit(GameState s)
        {
            if (CabinetOwnerOf(s, s.CurrentLocation) is not string cab || s.CurrentZone != SafehouseZone) return "开发：先在已建安全屋屋内再放柜子试用组";
            var berries = CreateItems(s, "berry", 5, cab).Single();
            SplitOff(s, berries, 2).ExpiresAt = s.GameMinute + 120;
            var used30 = CreateItems(s, "field_patch", 1, cab).Single();
            used30.Durability = 30;
            var used65 = CreateItems(s, "field_patch", 1, cab).Single();
            used65.Durability = 65;
            CreateItems(s, "field_patch", 3, cab);
            var pot = CreateItems(s, "pot", 1, cab).Single();
            CreateItems(s, "clean_water", 3, ItemInstance.ContainerOwner(pot.InstanceId));
            CreateItems(s, "raw_meat", 1, ItemInstance.ContainerOwner(pot.InstanceId));
            if (BottleItemId is string bottle)
            {
                CreateItems(s, bottle, 1, cab);
                CreateBottles(s, "dirty_water", 500 / WaterUnitMl("dirty_water"), cab);
                CreateBottles(s, "clean_water", 500 / WaterUnitMl("clean_water"), cab);
            }
            var knives = CreateItems(s, "stone_knife", 2, cab);
            if (knives[0].MaxDurability is double m) knives[0].Durability = Math.Round(m * 0.4, 1);
            CreateItems(s, "hatchet", 1, ItemInstance.Carried);
            CreateItems(s, "wood", 3, s.Ground);
            Normalize(s, cab);
            UpdateFlags(s);
            var text = "开发：柜内野果2（2小时后到期）＋野果3、修补包（白）用过的剩30与剩65＋满包3、金属锅（净水300毫升、生肉1）、空水瓶＋瓶装脏水＋瓶装净水、石刀2；随身简易斧1；屋内地面木材3";
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }
    }
}
