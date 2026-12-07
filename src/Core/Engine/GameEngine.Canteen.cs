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
    public sealed partial class GameEngine
    {
        public CanteenConfig? CanteenOf(ItemInstance i) => _items.TryGetValue(i.ItemId, out var c) ? c.Canteen : null;

        public bool IsCanteen(ItemInstance i) => CanteenOf(i) != null;

        /// <summary>
        /// B61a2b：便携滤水器（配置 toolTag water_filter；读配置时按 Q1107 挂上只出不进的液体字段，见 ConfigLoader.AttachFilterVessel）。
        /// 存水可喝、给同行者喝、作倒水源、丢弃水、作配方水源与计数（Q1128 B、Q1139 A），不作倒水／取水／接水的目标（Q1142）。
        /// </summary>
        public bool IsFilter(ItemInstance i) => _items.TryGetValue(i.ItemId, out var c) && c.ToolTag == Survival.Core.Config.ConfigLoader.FilterToolTag;

        // B61a2b（S10 B61a Q1053「撤除独立净水／脏水物资卡及装倒路径」）：水壶「装入{水名}」（水卡装壶）与「倒出到随身／地面」（倒成水卡）连同来源行撤下，
        // 瓶、壶、锅之间只走 Q1109 直接互倒（GameEngine.WaterPour）。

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
    }
}
