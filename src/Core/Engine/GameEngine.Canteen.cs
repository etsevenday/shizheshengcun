using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// 分量水壶（开发计划 v0.9 B16，R49；S10「X4 分量水壶、水处理与当前zone容器」、A07 X1.5）：容量 2000 毫升、空重 400 克、一根物资卡、无嵌套子物；
    /// 只装同一种脏/净水，不装食材、不受热、不放火堆。B56（S10 文首 B53a Q929）起装入／倒出按水卡每份 100 毫升整份、可选多份；
    /// 壶内饮用走自选饮水（GameEngine.Drink：N×100 毫升一次 5 分钟、补水 6N；脏水同样必定腹泻 12 小时；战斗中不能喝），不再有固定一口 250 毫升。
    /// 水量按真实毫升等量转移，重量按 1 克/毫升计入，不凭空增减。水量存在实例 LiquidId/LiquidMl 上（存档 28）。
    /// </summary>
    /// <summary>水壶装水专窗的来源行（BM13；02 Q1011 A 定稿，合同 assets/20261119/b56-q1010-q1011-drink-delta-fill-source.json fillSource.label）。</summary>
    public static class CanteenCopy
    {
        /// <summary>「装水」标题下：实际归属为「随身」或「地面」，份数为所选这一堆的可用整份数（不是本次上限）。</summary>
        public const string FillSource = "来源：{实际归属}{水名} {该堆可用份数}份";
    }

    public sealed partial class GameEngine
    {
        public CanteenConfig? CanteenOf(ItemInstance i) => _items.TryGetValue(i.ItemId, out var c) ? c.Canteen : null;

        /// <summary>
        /// 水壶「装入{水名}」按钮取的那一堆（沿 B16 原取堆：随身优先、其次当前地面，同处按实例号先后；未被预留）；没有为 null。
        /// BM13（02 Q1011 A）：一次只从这一堆取，数量上限仍按 MaxFillCanteen（这堆整份数与壶内空余）。
        /// </summary>
        public ItemInstance? CanteenFillSource(GameState s, string waterId) =>
            s.Items.Where(i => i.ItemId == waterId && (i.IsCarried || i.Owner == s.Ground) && i.ReservedBy == null)
                .OrderBy(i => i.IsCarried ? 0 : 1).ThenBy(i => i.InstanceId).FirstOrDefault();

        /// <summary>BM13（02 Q1011 A）：「来源：随身净水 5份」——归属按这一堆现在的真实位置，份数为这一堆的整份数。</summary>
        public string FillSourceText(ItemInstance water) => CanteenCopy.FillSource
            .Replace("{实际归属}", water.IsCarried ? "随身" : "地面")
            .Replace("{水名}", ItemName(water.ItemId))
            .Replace("{该堆可用份数}", water.Count.ToString());

        public bool IsCanteen(ItemInstance i) => CanteenOf(i) != null;

        /// <summary>“分量水壶#12（净水 750/2000毫升）”。</summary>
        public string CanteenLabel(ItemInstance c)
        {
            var cfg = CanteenOf(c)!;
            return c.LiquidId == null || c.LiquidMl <= 0
                ? $"空 0/{cfg.CapacityMl}毫升"
                : $"{ItemName(c.LiquidId)} {c.LiquidMl}/{cfg.CapacityMl}毫升";
        }

        /// <summary>水壶只能在随身或当前地面操作（不在火堆、锅里，未被预留或占用）。</summary>
        private string? CanteenHereBlocked(GameState s, ItemInstance c)
        {
            if (s.Battle != null) return "战斗中不能整理物品或饮水";
            if (DialogueLocked(s)) return DialogueLockedReason;
            if (IsBusy(s)) return "行动进行中，不能整理物品";
            if (!(c.IsCarried || c.Owner == s.Ground)) return "只能操作随身或当前地面的水壶";
            if (c.ReservedBy != null || IsLocked(s, c)) return "行动占用：这个水壶正被使用";
            return null;
        }

        /// <summary>这份水卡最多能装几份（每份 100 毫升）进这个水壶；不能装时给原因。</summary>
        public int MaxFillCanteen(GameState s, ItemInstance water, ItemInstance canteen, out string? reason)
        {
            var cfg = CanteenOf(canteen);
            // B61a1（S10 B61a、Q1053）：新水瓶不接水卡的装倒路径
            reason = cfg == null || IsBottle(canteen) ? "这不是水壶" : CanteenHereBlocked(s, canteen);
            if (reason != null) return 0;
            if (!IsLiquid(water) || !cfg!.Accepts.Contains(water.ItemId)) { reason = $"{ItemName(water.ItemId)}不能装进水壶（只装脏水或净水）"; return 0; }
            if (water.InContainer || water.InFacility) { reason = "锅里的水请先倒出成水卡再装进水壶"; return 0; }
            if (!(water.IsCarried || water.Owner == s.Ground)) { reason = "只能用随身或当前地面的水卡"; return 0; }
            if (water.ReservedBy != null || IsLocked(s, water)) { reason = "该物品已被预留"; return 0; }
            if (canteen.LiquidId != null && canteen.LiquidMl > 0 && canteen.LiquidId != water.ItemId)
            { reason = $"水壶里是{ItemName(canteen.LiquidId)}，不能再装{ItemName(water.ItemId)}（不混装）"; return 0; }
            var unit = _items[water.ItemId].UnitVolumeMl ?? cfg.TransferMl;
            var room = (cfg.CapacityMl - canteen.LiquidMl) / unit;
            if (room < 1) { reason = $"水壶已满（{CanteenLabel(canteen)}），装不下{unit}毫升"; return 0; }
            var max = Math.Min(room, water.Count);
            // 地面的水装进随身的水壶：重量增加（水卡离开地面、进入随身的壶），按 30 公斤硬上限截断
            if (canteen.IsCarried && !water.IsCarried)
            {
                var g = _items[water.ItemId].WeightGrams;
                var byWeight = g <= 0 ? max : Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / g;
                if (byWeight < 1) { reason = $"装入后携带将超过{Config.Carry.HardGrams / 1000}公斤"; return 0; }
                max = Math.Min(max, byWeight);
            }
            return max;
        }

        /// <summary>装水：count 份水卡（每份 100 毫升）→ 水壶（0 分钟）。整份等量转移，不改水种、不改重量总和。</summary>
        private ActionResult FillCanteen(GameState s, InstantRequest r)
        {
            var water = FindItem(s, r.InstanceId);
            var canteen = r.TargetInstanceId.HasValue ? FindItem(s, r.TargetInstanceId.Value) : null;
            if (water == null) return ActionResult.Fail("水卡已不在");
            if (canteen == null || !IsCanteen(canteen)) return ActionResult.Fail("没有这个水壶");
            var max = MaxFillCanteen(s, water, canteen, out var why);
            if (why != null) return ActionResult.Fail(why);
            if (r.Count < 1 || r.Count > water.Count) return ActionResult.Fail("数量无效", max);
            if (r.Count > max) return ActionResult.Fail($"最多可装{max}份", max);
            var unit = _items[water.ItemId].UnitVolumeMl ?? CanteenOf(canteen)!.TransferMl;
            var id = water.ItemId;
            var from = water.IsCarried ? "随身" : "地面";
            water.Count -= r.Count;
            if (water.Count <= 0) s.Items.Remove(water);
            canteen.LiquidId = id;
            canteen.LiquidMl += r.Count * unit;
            Emit(s, GameEventKind.Info, $"把{from}{ItemName(id)}{r.Count * unit}毫升装进{ItemName(canteen.ItemId)}（{CanteenLabel(canteen)}）。");
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>最多能倒出几份水卡（每份 100 毫升）到 zone（随身/当前地面）；不能倒时给原因。不足 100 毫升的尾水为「水分不足。」（B56 Q929）。</summary>
        public int MaxPourCanteen(GameState s, ItemInstance canteen, string zone, out string? reason)
        {
            var cfg = CanteenOf(canteen);
            reason = cfg == null || IsBottle(canteen) ? "这不是水壶" : CanteenHereBlocked(s, canteen);   // B61a1（Q1053）：水瓶不倒成水卡
            if (reason != null) return 0;
            if (zone != ItemInstance.Carried && zone != s.Ground) { reason = "只能倒到随身或当前地面"; return 0; }
            if (canteen.LiquidId == null || canteen.LiquidMl <= 0) { reason = "水壶是空的"; return 0; }
            var unit = _items[canteen.LiquidId].UnitVolumeMl ?? cfg!.TransferMl;
            var n = canteen.LiquidMl / unit;
            if (n < 1) { reason = DrinkCopy.Short; return 0; }
            if (zone == ItemInstance.Carried)
            {
                // 进随身成为水卡：重量不变时（壶在随身）只看卡位；壶在地面时还要看重量
                if (!canteen.IsCarried)
                {
                    var g = _items[canteen.LiquidId].WeightGrams;
                    n = Math.Min(n, g <= 0 ? n : Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / g);
                    if (n < 1) { reason = $"携带将超过{Config.Carry.HardGrams / 1000}公斤"; return 0; }
                }
                var probe = new ItemInstance { ItemId = canteen.LiquidId, Count = 1, Owner = "", ExpiresAt = null };
                var k = n;
                while (k > 0 && !RootCardsAllow(s, RootCardsAfter(s, probe, k, null, 0))) k--;
                if (k < 1) { reason = $"{RootCardsFullText(s)}，整次拒绝"; return 0; }
                n = k;
            }
            return n;
        }

        /// <summary>倒出：水壶 → count 份水卡（每份 100 毫升）到随身/当前地面（0 分钟）。</summary>
        private ActionResult PourCanteen(GameState s, InstantRequest r)
        {
            var canteen = FindItem(s, r.InstanceId);
            if (canteen == null || !IsCanteen(canteen)) return ActionResult.Fail("没有这个水壶");
            var zone = string.IsNullOrEmpty(r.Zone) ? s.Ground : r.Zone;
            var max = MaxPourCanteen(s, canteen, zone, out var why);
            if (why != null) return ActionResult.Fail(why);
            if (r.Count < 1) return ActionResult.Fail("数量无效", max);
            if (r.Count > max) return ActionResult.Fail($"最多可倒出{max}份", max);
            var id = canteen.LiquidId!;
            var unit = _items[id].UnitVolumeMl ?? CanteenOf(canteen)!.TransferMl;
            if (zone == ItemInstance.Carried)
            {
                var probe = new ItemInstance { ItemId = id, Count = 1, Owner = "", ExpiresAt = null };
                if (!RootCardsAllow(s, RootCardsAfter(s, probe, r.Count, null, 0))) return ActionResult.Fail($"{RootCardsFullText(s)}，整次拒绝");
            }
            canteen.LiquidMl -= r.Count * unit;
            if (canteen.LiquidMl <= 0) { canteen.LiquidMl = 0; canteen.LiquidId = null; }
            CreateItems(s, id, r.Count, zone);
            var to = zone == ItemInstance.Carried ? "随身" : $"{LocName(zone)}地面";
            Emit(s, GameEventKind.Info, $"从{ItemName(canteen.ItemId)}倒出{ItemName(id)}{r.Count * unit}毫升到{to}（剩{CanteenLabel(canteen)}）。");
            UpdateFlags(s);
            return ActionResult.Success();
        }
    }
}
