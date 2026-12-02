using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B35a2a「设施燃料库存」（S14／S08／S09／S11 2026-11-16 Q799、2026-11-17 Q905 B／Q906 B、Q938 B、Q940—Q945、2026-11-18 Q992 A／Q995 A、2026-11-19 Q1017 A；
    /// 合同 assets/20261117 b35a2-primary-q938-q939.json facilityFuel、b35a2-secondary-q940-q945-fuel-ui.json、assets/20261118 b35a2-q991-q992…publicForgeFuel、
    /// b35a2-q993-q995…fuelDropHint、assets/20261119 b35a2-q1017-q1019…fuel）：
    /// <list type="bullet">
    /// <item>锻炉、陶窑（自建，每区每类一座）与 h03 营区工坊公共锻炉各自持有本座燃料库存（<see cref="FacilityState.FuelStocks"/>），按座保存、不跨设施共用、投入后不能取回。</item>
    /// <item>“添加燃料”按钮与把合法燃料卡拖到设施卡两条路径同一判定：先开数量窗（默认1），确认才转入；必须完全空闲，0 世界分钟、0 AP、无经验。</item>
    /// <item>配方燃料（Fuel）只从本座未预留库存预留（开工／投料时），完成一次核销；取出、退出、失败只解锁，留在本座。原料（Inputs）照原来源取。</item>
    /// </list>
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 逐字稿 ─────────────

        /// <summary>Q799 用户批准、Q941 A 数量窗与按钮动作名。</summary>
        public const string StationFuelAddLabel = "添加燃料";
        /// <summary>Q941 A／Q995 A：数量窗标题与拖到设施卡的提示「添加燃料 · {燃料名}」。</summary>
        public static string StationFuelTitle(string fuelName) => $"{StationFuelAddLabel} · {fuelName}";
        /// <summary>Q941 A：确认键「确认{数量}」。</summary>
        public static string StationFuelConfirm(int n) => $"确认{n}";
        /// <summary>Q942 B：原合法来源无可用燃料。</summary>
        public static string StationFuelNoneText(string fuelName) => $"无{fuelName}。";
        /// <summary>Q942 B：请求量超过当前可投数量。</summary>
        public static string StationFuelShortText(string fuelName) => $"{fuelName}不足。";
        /// <summary>Q942 B：来源不符合原投入资格。</summary>
        public const string StationFuelBadSource = "来源不可用。";
        /// <summary>Q799／Q905／Q944：设施库存不足以开本配方。</summary>
        public static string StationFuelLackText(string fuelName) => $"燃料不足，先添加{fuelName}。";
        /// <summary>Q799：添加成功「已向{设施名}添加{燃料名}×{数量}。」。</summary>
        public static string StationFuelAddedText(string facilityName, string fuelName, int n) => $"已向{facilityName}添加{fuelName}×{n}。";
        /// <summary>Q799 库存行；Q1017 A：预留为 0 时只写「燃料：{燃料名}×{数量}」，有预留接「（预留{n}）」。</summary>
        public static string StationFuelLine(string fuelName, int total, int reserved) =>
            reserved > 0 ? $"燃料：{fuelName}×{total}（预留{reserved}）" : $"燃料：{fuelName}×{total}";
        /// <summary>Q943 C（用户精简 C）：系统说明燃料规则两句。</summary>
        public const string StationFuelHelp = "锻炉每份、陶窑每批耗木炭1。燃料须先投入本设施，不能取回。";

        // ───────────── 设施身份 ─────────────

        /// <summary>这类工坊的配方用到的燃料（配方 Fuel 表的并集，配置顺序）；没有燃料需求为空（Q799「无燃料需求设施不伪造燃料0」）。</summary>
        public List<string> StationFuelItems(string stationId) =>
            Config.Recipes.Where(r => r.Station == stationId).SelectMany(r => r.Fuel.Keys).Distinct().ToList();

        /// <summary>
        /// 当前区给 stationId 类配方供燃料的真实设施键（与 <see cref="StationBlocked"/> 同一顺序）：本区已建自建工坊 → 工坊类别 ID；
        /// 否则当前地点外部区已开放的同类公共站 → 公共站配置 Id（Q992）；都没有为 null。
        /// </summary>
        public string? FuelStationKey(GameState s, string stationId)
        {
            if (WorkshopBuilt(s, s.Ground, stationId)) return stationId;
            if (s.CurrentZone != ExteriorZone) return null;
            return PublicStationsAt(s.CurrentLocation).FirstOrDefault(p => p.StationId == stationId && PublicStationBlocked(s, p) == null)?.Id;
        }

        /// <summary>设施键对应的工坊类别（公共站取其 StationId）。</summary>
        private string FuelStationType(string key) =>
            Config.City.PublicStations.FirstOrDefault(p => p.Id == key)?.StationId ?? key;

        /// <summary>设施键的显示名（自建工坊为工坊名，公共站为卡名，如「营区工坊锻炉」）。</summary>
        public string FuelStationName(string key) =>
            Config.City.PublicStations.FirstOrDefault(p => p.Id == key)?.Name ?? StationName(key);

        /// <summary>某区某座某种燃料的库存条（没有为 null）。</summary>
        private static StationFuelStock? FuelStockOf(FacilityState? fac, string key, string itemId) =>
            fac?.FuelStocks.FirstOrDefault(x => x.Key == key && x.ItemId == itemId);

        /// <summary>Q945：本座该燃料未消耗总库存（含已预留）。</summary>
        public int StationFuelTotal(GameState s, string place, string key, string itemId) => FuelStockOf(FacOf(s, place), key, itemId)?.Count ?? 0;

        /// <summary>Q945：本座该燃料真实已预留份数。</summary>
        public int StationFuelReserved(GameState s, string place, string key, string itemId) =>
            FuelStockOf(FacOf(s, place), key, itemId)?.Holds.Sum(h => h.Count) ?? 0;

        /// <summary>Q945：可供新配方使用 = 总数 − 预留。</summary>
        public int StationFuelFree(GameState s, string place, string key, string itemId) =>
            Math.Max(0, StationFuelTotal(s, place, key, itemId) - StationFuelReserved(s, place, key, itemId));

        /// <summary>工作区左侧燃料行（Q945／Q1017）：当前区这座设施每种燃料一行；设施没有燃料需求为空。</summary>
        public List<(string ItemId, string Text)> StationFuelLines(GameState s, string key)
        {
            var list = new List<(string, string)>();
            foreach (var f in StationFuelItems(FuelStationType(key)))
                list.Add((f, StationFuelLine(ItemName(f), StationFuelTotal(s, s.Ground, key, f), StationFuelReserved(s, s.Ground, key, f))));
            return list;
        }

        // ───────────── 配方燃料：校验、预留、释放、核销 ─────────────

        /// <summary>
        /// Q799／Q905／Q940 A／Q992：在当前区为 rc 做 batches 份／批时本座燃料是否不足；不足给「燃料不足，先添加{燃料名}。」，够或配方无燃料为 null。
        /// 只认本座未预留库存，不看随身／地面／同伴的同名物，不跨设施。当前区没有对应设施时为 null（由设施原因拦）。
        /// </summary>
        public string? StationFuelShort(GameState s, RecipeConfig rc, int batches)
        {
            if (rc.Fuel.Count == 0 || FuelStationKey(s, rc.Station) is not string key) return null;
            foreach (var kv in rc.Fuel)
                if (StationFuelFree(s, s.Ground, key, kv.Key) < kv.Value * Math.Max(1, batches)) return StationFuelLackText(ItemName(kv.Key));
            return null;
        }

        /// <summary>开工／投料同一事务里从本座库存按批／行动预留燃料（调用前已校验够）。</summary>
        private void HoldStationFuel(GameState s, RecipeConfig rc, int batches, int holderId)
        {
            if (rc.Fuel.Count == 0 || FuelStationKey(s, rc.Station) is not string key) return;
            var fac = FacOf(s, s.Ground)!;
            foreach (var kv in rc.Fuel)
            {
                var stock = FuelStockOf(fac, key, kv.Key)!;
                stock.Holds.Add(new StationFuelHold { HolderId = holderId, Count = kv.Value * Math.Max(1, batches) });
            }
        }

        /// <summary>Q906 B：取出／退出／失败只解除这一批或这一行动的燃料预留，燃料留在本座（不回地面、不回随身）。</summary>
        private void ReleaseStationFuelHolds(GameState s, int holderId)
        {
            foreach (var (_, fac) in AllFacilityStates(s))
                foreach (var stock in fac.FuelStocks)
                    stock.Holds.RemoveAll(h => h.HolderId == holderId);
        }

        /// <summary>这一批／行动在各座库存里的预留合计（按燃料）。</summary>
        private Dictionary<string, int> StationFuelHeld(GameState s, int holderId)
        {
            var d = new Dictionary<string, int>();
            foreach (var (_, fac) in AllFacilityStates(s))
                foreach (var stock in fac.FuelStocks)
                    foreach (var h in stock.Holds.Where(h => h.HolderId == holderId))
                        d[stock.ItemId] = (d.TryGetValue(stock.ItemId, out var n) ? n : 0) + h.Count;
            return d;
        }

        /// <summary>完成时一次核销这一批／行动的燃料预留（库存总数减去预留量、移除预留）。</summary>
        private void ConsumeStationFuelHolds(GameState s, int holderId)
        {
            foreach (var (_, fac) in AllFacilityStates(s))
                foreach (var stock in fac.FuelStocks)
                {
                    var used = stock.Holds.Where(h => h.HolderId == holderId).Sum(h => h.Count);
                    if (used == 0) continue;
                    stock.Holds.RemoveAll(h => h.HolderId == holderId);
                    stock.Count = Math.Max(0, stock.Count - used);
                }
        }

        // ───────────── 添加燃料（按钮与拖卡同一判定） ─────────────

        /// <summary>
        /// Q938 B：添加燃料的空闲门槛——死亡、对白、战斗原句；主／子行动进行或暂停（含移动途中）一律「行动进行中，暂不能整理物品」。可办为 null。
        /// </summary>
        private string? StationFuelIdleBlocked(GameState s)
        {
            if (s.Progress.Dead) return "角色已死亡";
            if (DialogueLocked(s)) return DialogueLockedReason;
            if (s.Battle != null) return "战斗中不能整理物品";
            if (s.Main != null || s.Sub != null) return SiteBusyText;
            return null;
        }

        /// <summary>设施键在当前区是否是一座可添燃料的真实设施；不是给原因（公共站未开放沿 BM12「{卡名}未开放。{原因}」，其余「设施不存在」）。</summary>
        private string? StationFuelTargetBlocked(GameState s, string key, string itemId)
        {
            var pub = Config.City.PublicStations.FirstOrDefault(p => p.Id == key);
            if (pub != null)
            {
                if (s.CurrentZone != ExteriorZone || pub.LocationId != s.CurrentLocation) return SiteMissingText;
                if (PublicStationBlocked(s, pub) is string why) return LockedPublicTooltip(pub.Name, why);
            }
            else if (!WorkshopBuilt(s, s.Ground, key)) return SiteMissingText;
            return StationFuelItems(FuelStationType(key)).Contains(itemId) ? null : Unsupported;
        }

        /// <summary>按钮路径的合法来源（Q938「原合法来源」：本人随身、再当前区地面；未预留、未锁、不在容器／设施里、未部署、非借用）。</summary>
        private List<ItemInstance> StationFuelSources(GameState s, string itemId) =>
            UsableBatches(s, itemId, true).Where(i => StationFuelSourceOk(s, i))
                .OrderBy(i => i.IsCarried ? 0 : 1).ThenBy(i => i.InstanceId).ToList();

        private bool StationFuelSourceOk(GameState s, ItemInstance i) =>
            (i.IsCarried || i.Owner == s.Ground) && !i.InFacility && !i.InContainer && i.ReservedBy == null
            && !IsLocked(s, i) && !IsDeployed(s, i) && !IsSpoiledMatter(i) && i.LoanSlot == null;

        /// <summary>
        /// 工作区“添加燃料”按钮此刻不能点的原因（Q938 B 空闲门槛 → 设施 → Q942 B「无{燃料名}。」）；可点为 null。
        /// </summary>
        public string? StationFuelAddBlocked(GameState s, string key, string itemId)
        {
            if (StationFuelIdleBlocked(s) is string idle) return idle;
            if (StationFuelTargetBlocked(s, key, itemId) is string t) return t;
            if (StationFuelSources(s, itemId).Sum(i => i.Count) < 1) return StationFuelNoneText(ItemName(itemId));
            return null;
        }

        /// <summary>按钮路径数量窗上限：随身＋当前地面合法可投份数（设施库存不设上限，Q941「不新增设施库存上限」）；不能添为 0。</summary>
        public int StationFuelAddMax(GameState s, string key, string itemId) =>
            StationFuelAddBlocked(s, key, itemId) != null ? 0 : StationFuelSources(s, itemId).Sum(i => i.Count);

        /// <summary>
        /// Q941 A：点“添加燃料”先开数量窗——给壳的同一种待确认意图（与拖卡松手同一窗口）：标题「添加燃料 · {燃料名}」、默认 1、上限为按钮路径合法余量；
        /// 打开时的余量记为确认重验的快照。不能添为 null。
        /// </summary>
        public DropIntent? StationFuelButtonIntent(GameState s, string key, string itemId)
        {
            var max = StationFuelAddMax(s, key, itemId);
            if (max < 1) return null;
            var req = new InstantRequest { Kind = InstantKind.StationFuel, CardKey = key, ExpectItemId = itemId, Count = 1, Expect = max };
            return new DropIntent
            {
                Ok = true, Verb = DropVerb.AddStationFuel, Label = StationFuelTitle(ItemName(itemId)), Instant = req,
                Quantifiable = true, MaxQuantity = max, AskQuantity = true,
            };
        }

        /// <summary>
        /// Q995 A／Q941 A：合法燃料卡拖到锻炉／陶窑／公共锻炉卡——提示「添加燃料 · {燃料名}」，松手先开同名数量窗（不快投、Shift 不跳过）。
        /// 不是这座设施燃料的物品不高亮、不提示；忙碌给原忙碌句（Q938 B），来源不合资格给「来源不可用。」（Q942 B）；公共站未开放给原开放原因。
        /// 只取被拖的这一张卡（可堆叠卡按同组），上限为这张卡合法可投份数。
        /// </summary>
        private DropIntent DropOnFuelStation(GameState s, DropSource src, ItemInstance head, string key)
        {
            var type = FuelStationType(key);
            if (!StationFuelItems(type).Contains(head.ItemId)) return DropIntent.Quiet();
            if (StationFuelIdleBlocked(s) is string idle) return DropIntent.No(idle);
            if (StationFuelTargetBlocked(s, key, head.ItemId) is string t) return DropIntent.No(t);
            if (src.Kind != DropSourceKind.Card || !StationFuelSourceOk(s, head)) return DropIntent.No(StationFuelBadSource);
            var req = new InstantRequest { Kind = InstantKind.StationFuel, CardKey = key, ExpectItemId = head.ItemId, InstanceId = head.InstanceId, Count = 1 };
            if (Groupable(head)) AsGroup(req, head);
            var max = StationFuelDropStacks(s, req).Sum(i => i.Count);
            if (max < 1) return DropIntent.No(StationFuelBadSource);
            req.Expect = max;
            return new DropIntent
            {
                Ok = true, Verb = DropVerb.AddStationFuel, Label = StationFuelTitle(ItemName(head.ItemId)), Instant = req,
                Quantifiable = true, MaxQuantity = max, AskQuantity = true,
            };
        }

        /// <summary>拖卡路径的真实来源：被拖的这一张卡（同组或这一实例），只认合法来源。</summary>
        private List<ItemInstance> StationFuelDropStacks(GameState s, InstantRequest r)
        {
            List<ItemInstance> raw;
            if (r.Group && GroupKeyOf(s, r) is var (gOwner, gItem, gSide)) raw = GroupStacks(s, gOwner, gItem, gSide);
            else raw = FindItem(s, r.InstanceId) is ItemInstance one ? new List<ItemInstance> { one } : new List<ItemInstance>();
            return raw.Where(i => i.ItemId == r.ExpectItemId && StationFuelSourceOk(s, i)).ToList();
        }

        /// <summary>
        /// 确认添加燃料（InstantKind.StationFuel；按钮 InstanceId＝0，拖卡绑定那张卡）：确认时整笔重验——空闲（Q938 B，不能先开窗再开行动绕过）→ 设施仍在当前区且已建成／开放 →
        /// 燃料属于本座 → 来源（拖卡那张卡已不合格「来源不可用。」，打开时快照的余量变了「物品已变，请重选。」，无来源「无{燃料名}。」，超量「{燃料名}不足。」）；
        /// 不换源、不缩量。成功原子扣来源、本座库存加一次，0 世界分钟、0 AP、无经验，日志「已向{设施名}添加{燃料名}×{数量}。」。
        /// </summary>
        private ActionResult AddStationFuel(GameState s, InstantRequest r)
        {
            if (StationFuelIdleBlocked(s) is string idle) return ActionResult.Fail(idle);
            var key = r.CardKey;
            var itemId = r.ExpectItemId ?? "";
            if (StationFuelTargetBlocked(s, key, itemId) is string t) return ActionResult.Fail(t);
            var name = ItemName(itemId);
            List<ItemInstance> sources;
            if (r.InstanceId != 0 || r.Group)
            {
                sources = StationFuelDropStacks(s, r);
                if (sources.Count == 0)
                    return ActionResult.Fail(FindItem(s, r.InstanceId) is ItemInstance gone && gone.ItemId == itemId ? StationFuelBadSource : DiscardCopy.Changed);
            }
            else sources = StationFuelSources(s, itemId);
            var have = sources.Sum(i => i.Count);
            if (r.Expect is int expect && expect != have) return ActionResult.Fail(DiscardCopy.Changed);
            if (have < 1) return ActionResult.Fail(StationFuelNoneText(name));
            if (r.Count < 1) return ActionResult.Fail("数量无效");
            if (r.Count > have) return ActionResult.Fail(StationFuelShortText(name), have);
            var fac = FacOf(s, s.Ground)!;
            var stock = FuelStockOf(fac, key, itemId);
            if (stock == null) fac.FuelStocks.Add(stock = new StationFuelStock { Key = key, ItemId = itemId });
            var from = new HashSet<string>();
            foreach (var (inst, n) in PlanGroup(sources, r.Count))
            {
                from.Add(inst.Owner);
                inst.Count -= n;
                if (inst.Count <= 0) s.Items.Remove(inst);
            }
            stock.Count += r.Count;
            foreach (var o in from) Normalize(s, o);
            Emit(s, GameEventKind.Info, StationFuelAddedText(FuelStationName(key), name, r.Count));
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>开发入口：给当前区这座设施直接放 n 份燃料（只造起点）。</summary>
        public string DebugStationFuel(GameState s, string key, string itemId, int n)
        {
            var fac = FacOf(s, s.Ground)!;
            var stock = FuelStockOf(fac, key, itemId);
            if (stock == null) fac.FuelStocks.Add(stock = new StationFuelStock { Key = key, ItemId = itemId });
            stock.Count += n;
            return $"开发：{FuelStationName(key)}燃料{ItemName(itemId)}+{n}";
        }
    }
}
