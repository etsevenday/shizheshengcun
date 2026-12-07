using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B61a2a 容器之间倒水的玩家可见文字。出处：S10 B61a2 Q1109／Q1142（规则），开发记录 B61a2a「暂用文案」（详情「倒入…」与目标行、结果日志）。
    /// </summary>
    public static class PourCopy
    {
        /// <summary>暂用（12-02 次要按 A）：详情倒水按钮。</summary>
        public const string Open = "倒入…";
        /// <summary>暂用（12-07 次要按 A）：目标行「{容器名}（{随身/地面/火堆}） · 可装{毫升}毫升」。</summary>
        public const string Row = "{容器名}（{位置}） · 可装{毫升}毫升";
        /// <summary>Q978 A 原数量窗标题（水壶倒出专窗动作名「倒出」沿用）。</summary>
        public const string QtyTitle = "倒出";
        /// <summary>暂用（开发记录 B61a2a.6）：倒水结果日志。</summary>
        public const string Result = "从{源容器}倒{水种}{毫升}毫升到{目标容器}。";
        /// <summary>暂用：拖放落点的短动作名（B64b 次要按 A 的「倒水」）。</summary>
        public const string DropLabel = "倒水";

        public static string RowText(string name, string place, int ml) =>
            Row.Replace("{容器名}", name).Replace("{位置}", place).Replace("{毫升}", ml.ToString());
        public static string ResultText(string src, string water, int ml, string dst) =>
            Result.Replace("{源容器}", src).Replace("{水种}", water).Replace("{毫升}", ml.ToString()).Replace("{目标容器}", dst);
    }

    /// <summary>倒水目标行（只列合法目标，Q1109 沿 Q1057 A「不合格的容器不列」）。</summary>
    public sealed class PourTargetRow
    {
        public int InstanceId { get; set; }
        public string Name { get; set; } = "";
        /// <summary>「随身」「地面」「火堆」。</summary>
        public string Place { get; set; } = "";
        /// <summary>这次最多能倒进去的毫升（整百）。</summary>
        public int MaxMl { get; set; }
        public string Text { get; set; } = "";
    }

    /// <summary>
    /// B61a2a 容器互倒（S10 B61a2 Q1109、Q1142；S07 文首 Q1109、Q1138／Q1142 补充）：水瓶、分量水壶、金属锅两两（含同类不同实例）直接转水——
    /// 可转量＝min(源内可转量, 目标余量, 适用负重)，向下取整到 100 毫升，0 分钟；同种水、位置（随身、当前区地面、当前区火堆加工位里的锅）、占用照原规则。
    /// 拖放松手按最大可转量立即倒（不弹数量窗）；详情「倒入…」先选目标、再用 Q978 数量窗定量。锅一侧沿原锅装水／倒水资格（PotBlocked、水煮预留、净化重计时）。
    /// 另含配方用水的毫升预留（<see cref="WaterHold"/>）：被预留的毫升不能再倒出、饮用、丢弃或投料。
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 配方用水预留 ─────────────

        /// <summary>这只瓶／壶被在办行动（主、子、暂存工作）预留的净水毫升（Q1108／Q1177：只预留液体，容器留原处）。</summary>
        public int ContainerHeldMl(GameState s, ItemInstance c) =>
            new[] { s.Main, s.Sub, s.StashedWork }.Where(a => a != null)
                .SelectMany(a => a!.WaterHolds).Where(h => h.ContainerId == c.InstanceId).Sum(h => h.Ml);

        /// <summary>容器里此刻可以拿出来用的水（毫升）：瓶、壶＝实际毫升减配方预留；锅＝未被水煮预留的整份×每份。</summary>
        public int ContainerFreeMl(GameState s, ItemInstance c)
        {
            if (IsPot(c)) return PotFreeWaterUnits(s, c) * PotConfig(c).UnitMl;
            return Math.Max(0, c.LiquidMl - ContainerHeldMl(s, c));
        }

        /// <summary>从瓶、壶或锅里拿走 ml 毫升（调用方已校验）：瓶壶减实例毫升（空了回空容器）；锅按实例号先后减同种水份数，正在净化这份水的锅进度清零（沿原倒出口径）。</summary>
        private void TakeFromContainer(GameState s, ItemInstance c, int ml)
        {
            if (!IsPot(c))
            {
                c.LiquidMl -= ml;
                if (c.LiquidMl <= 0) { c.LiquidMl = 0; c.LiquidId = null; }
                return;
            }
            var liquid = PotLiquid(s, c.InstanceId);
            var batch = ProcessOf(s, c);
            var interrupted = batch != null && batch.HeatDoneMinutes > 0 && liquid != null && liquid == Process(batch.RecipeId).InputId;
            var units = ml / PotConfig(c).UnitMl;
            foreach (var w in PotLiquids(s, c.InstanceId).OrderBy(w => w.InstanceId).ToList())
            {
                if (units <= 0) break;
                var take = Math.Min(units, w.Count);
                w.Count -= take;
                if (w.Count <= 0) s.Items.Remove(w);
                units -= take;
            }
            // 倒出正在净化的水属于明确中断：该锅净化进度清零（设施与烹饪案第 6 节，同 Decant）
            if (interrupted && ProcessOf(s, c) is FacilityProcess still) still.HeatDoneMinutes = 0;
            SyncFacilities(s);
        }

        // ───────────── 互倒 ─────────────

        /// <summary>倒水用的位置名：随身／地面／火堆（锅在当前区火堆加工位）。</summary>
        public string PourPlaceName(GameState s, ItemInstance c) =>
            PlaceOf(s, c) == ItemInstance.Carried ? "随身" : ItemInstance.TryFacilityId(c.Owner, out _) ? "火堆" : "地面";

        /// <summary>
        /// 这件容器此刻能不能参与倒水（作源或作目标）：瓶、壶沿水壶整理门槛（战斗、对白、忙碌、只在随身或当前地面、未预留未占用）；
        /// 锅沿原锅整理门槛（PotBlocked：未被行动锁定、角色空闲、在随身、当前地面或当前区火堆里）。能为 null。
        /// </summary>
        public string? PourContainerBlocked(GameState s, ItemInstance c)
        {
            if (!IsWaterContainer(c)) return Unsupported;
            if (IsPurifying(s, c)) return PurifyCopy.Locked;   // B61a2b（Q1127）：净水片处理中不能加水、倒水
            if (IsPot(c))
            {
                if (s.Battle != null) return "战斗中不能整理物品或饮水";
                if (DialogueLocked(s)) return DialogueLockedReason;
                return PotBlocked(s, c);
            }
            return CanteenHereBlocked(s, c);
        }

        /// <summary>
        /// 从 src 倒进 dst 这次最多能倒多少毫升（整百）：两件都能参与 → 源里有可转的水（不足 100 毫升「水分不足。」）→ 目标接受这种水、没装别的水
        /// （「不能混装不同水种。」）→ 目标余量（「容器已满。」）→ 目标在随身而源不在随身时按 30 公斤硬上限（「装入后携带将超过30公斤」）。
        /// 同一持有人（都在随身）之间转水不增重。不能倒时 reason 非空、返回 0。
        /// </summary>
        public int PourMaxMl(GameState s, ItemInstance src, ItemInstance dst, out string? reason)
        {
            reason = null;
            if (src.InstanceId == dst.InstanceId || !IsWaterContainer(src) || !IsWaterContainer(dst)) { reason = Unsupported; return 0; }
            reason = PourContainerBlocked(s, src) ?? PourContainerBlocked(s, dst);
            if (reason != null) return 0;
            var water = ContainerLiquid(s, src);
            if (water == null) { reason = DrinkCopy.Short; return 0; }
            var unit = WaterUnitMl(water);
            var srcUnits = ContainerFreeMl(s, src) / unit;
            if (srcUnits < 1) { reason = DrinkCopy.Short; return 0; }
            var have = ContainerLiquid(s, dst);
            if (!ContainerAccepts(dst, water) || (have != null && have != water)) { reason = DrawWaterCopy.Mixed; return 0; }
            var room = Math.Max(0, ContainerCapacityMl(dst) - ContainerMl(s, dst)) / unit;
            if (room < 1) { reason = DrawWaterCopy.Full; return 0; }
            var units = Math.Min(room, srcUnits);
            if (PlaceOf(s, dst) == ItemInstance.Carried && PlaceOf(s, src) != ItemInstance.Carried)
            {
                var g = WaterGramsPerUnit(water);
                var byWeight = g <= 0 ? units : Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / g;
                if (byWeight < 1) { reason = DrawWaterCopy.Overweight(Config.Carry.HardGrams / 1000); return 0; }
                units = Math.Min(units, byWeight);
            }
            return units * unit;
        }

        /// <summary>
        /// 详情「倒入…」的目标行（Q1109；暂用「{容器名}（{随身/地面/火堆}） · 可装{毫升}毫升」）：本人随身、当前区地面与当前区火堆里的锅中，
        /// 除自己以外此刻能接的同类或异类容器（不列滤水器、净水片处理中的容器，B61a2b），随身在前、同处按实例号。只列合法的。
        /// </summary>
        public List<PourTargetRow> PourTargets(GameState s, ItemInstance src)
        {
            var rows = new List<PourTargetRow>();
            foreach (var c in PourCandidates(s, src))
            {
                var ml = PourMaxMl(s, src, c, out var why);
                if (why != null) continue;
                var name = InstanceName(c);
                var place = PourPlaceName(s, c);
                rows.Add(new PourTargetRow { InstanceId = c.InstanceId, Name = name, Place = place, MaxMl = ml, Text = PourCopy.RowText(name, place, ml) });
            }
            return rows;
        }

        private IEnumerable<ItemInstance> PourCandidates(GameState s, ItemInstance src) =>
            s.Items.Where(c => c.InstanceId != src.InstanceId && IsWaterContainer(c) && !IsFilter(c) && !IsPurifying(s, c)   // B61a2b：滤水器与处理中容器不作目标
                               && (c.Owner == ItemInstance.Carried || c.Owner == s.Ground || (IsPot(c) && PlaceOf(s, c) == s.Ground && ItemInstance.TryFacilityId(c.Owner, out _))))
                .OrderBy(c => PlaceOf(s, c) == ItemInstance.Carried ? 0 : 1).ThenBy(c => c.InstanceId);

        /// <summary>
        /// 详情「倒入…」为什么没有目标（目标行为空时）：源本身不能倒（门槛、没水）给那条原因；否则按取水同一顺序——没有别的容器「需要可装水的容器。」，
        /// 有因 30 公斤接不了的报超重，再满、再混装。有合法目标为 null。
        /// </summary>
        public string? PourTargetsBlocked(GameState s, ItemInstance src)
        {
            if (PourContainerBlocked(s, src) is string own) return own;
            if (ContainerLiquid(s, src) is not string water || ContainerFreeMl(s, src) < WaterUnitMl(water)) return DrinkCopy.Short;
            var all = PourCandidates(s, src).ToList();
            if (all.Count == 0) return DrawWaterCopy.NeedContainer;
            var whys = new List<string>();
            foreach (var c in all)
            {
                PourMaxMl(s, src, c, out var why);
                if (why == null) return null;
                whys.Add(why);
            }
            foreach (var w in new[] { DrawWaterCopy.Overweight(Config.Carry.HardGrams / 1000), DrawWaterCopy.Full, DrawWaterCopy.Mixed })
                if (whys.Contains(w)) return w;
            return whys[0];
        }

        /// <summary>
        /// 倒水（0 分钟，Q1109／Q1142）：r.InstanceId 源容器、r.TargetInstanceId 目标容器、r.Count 毫升（0＝按当时最大可转量，拖放用）。
        /// 毫升须为整百且不超过当时可转量；源扣、目标加同量，锅一侧照原口径（同种脏水追加整锅净化重新计时，倒出正在净化的水进度清零）。
        /// </summary>
        private ActionResult PourWater(GameState s, InstantRequest r)
        {
            var src = FindItem(s, r.InstanceId);
            var dst = r.TargetInstanceId is int t ? FindItem(s, t) : null;
            if (src == null || dst == null) return ActionResult.Fail(DrawWaterCopy.Changed);
            var max = PourMaxMl(s, src, dst, out var why);
            if (why != null) return ActionResult.Fail(why);
            var water = ContainerLiquid(s, src)!;
            var unit = WaterUnitMl(water);
            var ml = r.Count <= 0 ? max : r.Count;
            if (ml % unit != 0 || ml < unit) return ActionResult.Fail(QtyRangeText(max / unit), max);
            if (ml > max) return ActionResult.Fail(QtyRangeText(max / unit), max);
            var srcName = InstanceName(src);
            var dstName = InstanceName(dst);
            var dirtyRestart = IsPot(dst) && BatchProcess(water) != null && ProcessOf(s, dst) is FacilityProcess bp && bp.HeatDoneMinutes > 0;
            TakeFromContainer(s, src, ml);
            PourIntoContainer(s, dst, water, ml);
            Emit(s, GameEventKind.Info, PourCopy.ResultText(srcName, ItemName(water), ml, dstName));
            if (dirtyRestart && ProcessOf(s, dst) is FacilityProcess p)
            {
                // 同种脏水追加：整批净化重新计时（设施与烹饪案 5.2，同水卡装锅原句）
                p.HeatDoneMinutes = 0;
                Emit(s, GameEventKind.Info, $"{ItemName(dst.ItemId)}追加{ItemName(water)}，整锅净化进度清零。");
            }
            SyncFacilities(s);
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>
        /// 拖放倒水（S07 Q1109：普通合法松手即按最大可转量倒，不弹数量窗）：合法给即时请求（Count＝0 即按提交时最大可转量），不合法为 null（调用方决定静默或回落）。
        /// </summary>
        private DropIntent? PourDrop(GameState s, ItemInstance src, ItemInstance dst)
        {
            var ml = PourMaxMl(s, src, dst, out var why);
            if (why != null) return null;
            return Instant(DropVerb.Pour, PourCopy.DropLabel, InstantRequest.PourWater(src.InstanceId, dst.InstanceId, 0));
        }

        /// <summary>拖动来源代表的「倒水源容器」：瓶、壶、锅整卡为它自己，锅里的水为那口锅；其余为 null。</summary>
        private ItemInstance? PourSourceOf(GameState s, DropSource src, ItemInstance head)
        {
            if (src.Kind == DropSourceKind.PotChild) return IsLiquid(head) ? ContainerOf(s, head) : null;
            return IsWaterContainer(head) && !head.InStation ? head : null;
        }
    }
}
