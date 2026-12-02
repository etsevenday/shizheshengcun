using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B32b 火堆右栏层级路径的一级（逐字稿 §1.2 Q339：「{火堆名} › 加工位{序号} › {锅名} › {内容}」逐级返回）。</summary>
    public sealed class FireCrumb
    {
        /// <summary>fire、slot、pot、content。</summary>
        public string Kind { get; set; } = "";
        public string Label { get; set; } = "";
        /// <summary>pot、content 层的实例号（锅里的水为锅号）。</summary>
        public int? InstanceId { get; set; }
        /// <summary>B57a（Q981）：fire 层是哪一座火堆（火堆设施 ID；同区多座时右栏路径点回这一座）。</summary>
        public string? FireId { get; set; }
    }

    /// <summary>
    /// 开发计划 v1.0 B32b：火堆、晾制架、安全屋卡与右栏的显示口径（逐字稿 §1.2 Q339、Q343、Q350，§1.5 Q362—Q372，§2 P02a—P02f）。
    /// 只读状态与配置，不改玩法；网页壳按这里取副标、角标、加工中样式与固定字样。
    /// </summary>
    public static partial class CardStates
    {
        // ───────────── Q372 三类卡摘要 ─────────────

        /// <summary>Q350：火堆卡名——折叠柴炉为「柴炉」，其余「火堆」。</summary>
        public static string FireName(FacilityState fac) => fac.StoveInstanceId.HasValue ? "柴炉" : "火堆";

        /// <summary>Q372：火堆／柴炉燃烧状态角标「燃烧中」「熄灭」「未点燃」。</summary>
        public static string FireStateText(FacilityState fac) => fac.FireLit ? "燃烧中" : fac.WentOut ? "熄灭" : "未点燃";

        /// <summary>Q372：火堆／柴炉副标「燃料{当前}/{上限}分钟」。</summary>
        public static string FireFuelSub(GameEngine e, FacilityState fac) => $"燃料{fac.FuelMinutes}/{e.FuelCapOf(fac)}分钟";

        /// <summary>Q372：两个加工位均占用时另显示的角标。</summary>
        public const string FireSlotsFull = "加工位满";

        /// <summary>P02a：右栏工位名「加工位{序号}」（序号从 1 起）。</summary>
        public static string FireSlotName(int slotIndex) => $"加工位{slotIndex + 1}";

        /// <summary>P02a、Q343：右栏煅烧规则行标题。</summary>
        public const string CharcoalRuleTitle = "木炭工位";

        /// <summary>Q343：加工位里正在煅烧的那一批，工序名写「煅烧木炭」。</summary>
        public const string CharcoalProcessTitle = "煅烧木炭";

        // ───────────── P02b 锅详情 ─────────────

        /// <summary>P02b：锅详情「水量」行「{水种} {当前}/{容量}毫升」；锅里没有水（没有水种）为 null，按 §2 通用规则省略该行。</summary>
        public static string? PotWaterLine(GameEngine e, GameState s, ItemInstance pot)
        {
            var liquid = e.PotLiquid(s, pot.InstanceId);
            if (liquid == null) return null;
            var c = e.PotConfig(pot);
            return $"{e.ItemName(liquid)} {e.PotUnits(s, pot.InstanceId) * c.UnitMl}/{c.CapacityMl}毫升";
        }

        // ───────────── Q365 煅烧投料盘 ─────────────

        /// <summary>Q365：煅烧盘「耗时」行「投料0分钟 · 需{有效受热分钟}有效受热分钟」。</summary>
        public static string CharcoalTimeText(CharcoalLoadInfo info) => $"投料0分钟 · 需{info.HeatMinutes}有效受热分钟";

        /// <summary>Q365：煅烧盘「工位」行——这一批实际投进的加工位（第一个空位）；没有空位为 null（省略该行）。</summary>
        public static string? CharcoalSlotText(GameEngine e, GameState s, string? fireKey = null)
        {
            var k = e.FireSlots(s, fireKey ?? s.Ground).FindIndex(x => x == null);   // B57a：所选那一座
            return k < 0 ? null : FireSlotName(k);
        }

        // ───────────── Q366 点火盘 ─────────────

        /// <summary>P02e 未选工具时的提示。</summary>
        public const string IgnitePickHint = "请选择打火器。";

        /// <summary>Q366：点火盘「火堆」行「{火堆或柴炉} · 剩余燃料{分钟数}分钟」。</summary>
        public static string IgniteFireLine(FacilityState fac) => $"{FireName(fac)} · 剩余燃料{fac.FuelMinutes}分钟";

        /// <summary>P02e：提交按钮「点火（{时长}）」。</summary>
        public static string IgniteButton(int minutes) => $"点火（{Clock.Duration(minutes)}）";

        // ───────────── P02c 晾制位 ─────────────

        /// <summary>P02c：晾制位名「工位{序号}」。</summary>
        public static string DryingSlotName(int slotIndex) => $"工位{slotIndex + 1}";

        /// <summary>
        /// P02c：晾制位状态「空闲」「晾制中」「可收取」；已实际停止的异常／历史位统一短状态「待取出」（B51c2a2 Q880；原 B53a「待清理」，S11 文首 2026-11-15 §Q765、2026-11-17 §Q861 选 A，逐字稿 dryStopped），
        /// 真实停止原因仍在位内说明与架摘要「缺料{n}／停止{n}／腐败{n}」里分开。
        /// </summary>
        public static string DryingStatusText(string status) => status switch
        {
            "empty" => "空闲",
            DryingSlot.Drying => "晾制中",
            DryingSlot.Done => "可收取",
            DryingSlot.Residual => GameEngine.ResidualText,   // B51c2b（S11 §Q924「短状态可用“余料”」）
            _ => DryingStoppedText,
        };

        /// <summary>逐字稿 dryStopped；B51c2a2（S11／逐字稿 §Q880 映射表「异常停止位“待清理”… → 待取出」）取代原「待清理」。</summary>
        public const string DryingStoppedText = "待取出";

        /// <summary>Q364：晾制收取居中盘标题与两键。</summary>
        public const string HarvestTitle = "收取";
        public const string HarvestToCarried = "取到随身";
        public const string HarvestToGround = "取到地面";

        // ───────────── P02d、Q369 安全屋休息条件 ─────────────

        /// <summary>
        /// Q347、Q369：安全屋面板「休息条件」各行。屋内沿现行「屋内遮蔽，休息时精神每小时额外+2」；屋外先写当前区实际休息遮蔽「遮蔽」或「露天」，
        /// 再写「进入屋内休息精神每小时额外+2」（只说明屋内加成，屋外休息与野营布睡眠判定按原规则）。
        /// </summary>
        public static List<string> SafehouseRestLines(GameEngine e, GameState s)
        {
            var bonus = Fmt.SignedT(e.Config.FacilityEffects.ShelteredCampRestMoralePerHour);
            if (s.CurrentZone == GameState.SafehouseZone) return new List<string> { $"屋内遮蔽，休息时精神每小时额外{bonus}" };
            return new List<string> { e.IsSheltered(s, s.Ground) ? "遮蔽" : "露天", $"进入屋内休息精神每小时额外{bonus}" };
        }

        // ───────────── Q371 主角食饮描边 ─────────────

        /// <summary>Q371：两次左栏数值对比，只列实际变化的项（封顶等无变化的不列）。</summary>
        public static List<StatId> ChangedStats(Stats before, Stats after) =>
            Stats.All.Where(id => System.Math.Abs(before.Get(id) - after.Get(id)) > 1e-9).ToList();

        /// <summary>Q371：这个行动请求是不是食饮（吃、喝；含给同行者食饮）——只有食饮才描边。</summary>
        public static bool IsEatOrDrink(GameEngine e, GameState s, ActionRequest r)
        {
            if (r.Type != ActionType.Use) return false;
            if (r.Feeding != null) return true;
            var it = r.InstanceId.HasValue ? e.FindItem(s, r.InstanceId.Value) : null;
            return it != null && (e.IsLiquid(it) || e.Item(it.ItemId).Kind is "food" or "water");
        }
    }

    public sealed partial class GameEngine
    {
        // ───────────── Q362 加工中 ─────────────

        /// <summary>
        /// Q362：火堆／柴炉某加工位此刻是否实际受热——火堆本段能加热，且该位的物品（锅连同锅里的水与食材）有满足受热条件的加工记录。
        /// 已完成、空位、受热暂停（火灭、燃料不足一段）或没有有效热量（缺水、腐败等）为 false。
        /// </summary>
        public bool FireSlotHeating(GameState s, string place, int slotIndex)
        {
            if (!FireHot(s, place)) return false;
            var slots = FireSlots(s, place);
            if (slotIndex < 0 || slotIndex >= slots.Count) return false;
            var it = slots[slotIndex];
            if (it == null) return false;
            var ids = new HashSet<int> { it.InstanceId };
            if (IsPot(it)) foreach (var c in PotContents(s, it.InstanceId)) ids.Add(c.InstanceId);
            var fac = FireFac(s, place)!;   // B57a：place 为火堆键
            return fac.Processes.Any(p => p.Status != ProcessStatus.Done
                && (ids.Contains(p.TargetInstanceId) || p.PotInstanceId == it.InstanceId || (p.InputInstanceIds?.Any(ids.Contains) ?? false))
                && HeatEligible(s, place, p));
        }

        /// <summary>Q362：火堆／柴炉卡加工中——任一加工位实际受热。</summary>
        public bool FireHeating(GameState s, string place)
        {
            var n = FireSlots(s, place).Count;
            for (var k = 0; k < n; k++) if (FireSlotHeating(s, place, k)) return true;
            return false;
        }

        /// <summary>Q362：当前区晾制架某位正在晾制。</summary>
        public bool DryingSlotBusy(GameState s, int slotIndex) => DryingSlotAt(s, s.Ground, slotIndex)?.Status == DryingSlot.Drying;

        /// <summary>Q362：晾制架卡加工中——任一位晾制中。</summary>
        public bool DryingBusy(GameState s) => (FacOf(s, s.Ground)?.DryingSlots ?? new List<DryingSlot>()).Any(b => b.Status == DryingSlot.Drying);

        /// <summary>
        /// P02a、Q339、Q343：右栏加工位行的状态短句——锅为「{水量} · 食材{n}/{位数} · {加工状态}」，其余为加工状态；
        /// 正在煅烧的一批前加工序名「煅烧木炭 · 」（Q343「煅烧中的工序写『煅烧木炭』」），状态沿原受热进度句。
        /// </summary>
        public string FireSlotStatus(GameState s, ItemInstance it)
        {
            if (IsPot(it)) return $"{PotLabel(s, it)} · 食材{PotFood(s, it.InstanceId).Count}/{PotConfig(it).FoodSlots} · {ContentStatus(s, it)}";
            var st = ContentStatus(s, it);
            var p = ProcessOf(s, it);
            return p != null && Process(p.RecipeId).IsSlotBatch ? $"{CardStates.CharcoalProcessTitle} · {st}" : st;
        }

        // ───────────── Q339 右栏层级路径 ─────────────

        /// <summary>某物品（含锅里的水与食材）在当前区火堆的加工位序号（0 起）；不在当前区火堆里为 -1。</summary>
        public int FireSlotOf(GameState s, ItemInstance item)
        {
            // B57a（Q981）：按物品真实所在的那一座（同区多座各有自己的加工位）
            var top = item.InContainer ? ContainerOf(s, item) : item;
            if (top == null || FireKeyOf(s, top) is not string fk || FireAt(s, fk) is not FireRef fire || fire.Place != s.Ground) return -1;
            return FireSlots(s, fire.Id).FindIndex(x => x != null && x.InstanceId == top.InstanceId);
        }

        /// <summary>
        /// Q339：右栏层级路径「{火堆名} › 加工位{序号} › {锅名} › {内容}」。target 为 null 时只有火堆一级；
        /// liquidId 给锅里的水（选中 PotLiquid 时 target 是锅）。target 不在当前区火堆里为 null。
        /// </summary>
        public List<FireCrumb>? FireCrumbs(GameState s, ItemInstance? target, string? liquidId = null, string? fireKey = null)
        {
            // B57a（Q981）：所选那一座（没给时取目标所在那一座，再没有为当前区第一座）
            var key = fireKey ?? (target == null ? null : FireKeyOf(s, target.InContainer ? ContainerOf(s, target) ?? target : target)) ?? s.Ground;
            var fire = FireAt(s, key);
            if (fire == null || fire.Place != s.Ground) return null;
            var fac = fire.Fac;
            var list = new List<FireCrumb> { new FireCrumb { Kind = "fire", Label = CardStates.FireName(fac), FireId = fire.Id } };
            if (target == null) return list;
            var k = FireSlotOf(s, target);
            if (k < 0) return null;
            list.Add(new FireCrumb { Kind = "slot", Label = CardStates.FireSlotName(k) });
            var pot = target.InContainer ? ContainerOf(s, target) : IsPot(target) ? target : null;
            if (pot != null) list.Add(new FireCrumb { Kind = "pot", Label = ItemName(pot.ItemId), InstanceId = pot.InstanceId });
            if (liquidId != null) list.Add(new FireCrumb { Kind = "content", Label = ItemName(liquidId), InstanceId = pot?.InstanceId });
            else if (pot == null || target.InstanceId != pot.InstanceId)
                list.Add(new FireCrumb { Kind = "content", Label = target.Count > 1 ? $"{ItemName(target.ItemId)}×{target.Count}" : ItemName(target.ItemId), InstanceId = target.InstanceId });
            return list;
        }

        // ───────────── Q368 结果高亮的工位键 ─────────────

        /// <summary>Q368：火堆加工位的高亮键「slot:fire:{区}:{序号}」（序号 0 起）。</summary>
        public static string FireSlotHighlight(string place, int slotIndex) => $"slot:fire:{place}:{slotIndex}";

        /// <summary>Q368：晾制位的高亮键「slot:dry:{区}:{序号}」（序号 0 起）。</summary>
        public static string DryingSlotHighlight(string place, int slotIndex) => $"slot:dry:{place}:{slotIndex}";
    }
}
