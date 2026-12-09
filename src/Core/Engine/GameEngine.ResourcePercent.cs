using System;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B69b（S05 §2026-11-20 D37、S14 D37-01—D37-03）：定向资源卡与预估里的三句百分比原句。
    /// 卡面只出「资源{p}%」「补给恢复{r}%」，「本次消耗{d}%」只在右栏预估和开始浮窗（02 Q1083 A）。
    /// </summary>
    public static class ResourcePercentCopy
    {
        /// <summary>S05 D37：资源卡角标「资源{p}%」。</summary>
        public static string Stock(string p) => $"资源{p}%";
        /// <summary>S05 D37：补给有实际增量时「补给恢复{r}%」。</summary>
        public static string Refill(string r) => $"补给恢复{r}%";
        /// <summary>S05 D37：可靠算出本次计划扣量时「本次消耗{d}%」。</summary>
        public static string Consume(string d) => $"本次消耗{d}%";
        /// <summary>右栏预估行的左列（与右列「{d}%」连读即 <see cref="Consume"/> 原句）。</summary>
        public const string ConsumeLabel = "本次消耗";
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// S05 D37 取整（纯函数）：100 × part / whole。正值不足 0.1% 写「&lt;0.1」，其余向下取至最多一位小数，去掉尾随 .0；
        /// 真实空为「0」、满为「100」。whole ≤ 0 不计算（null，D37「只有有限且 K 大于 0 才计算百分比」）。返回值不含「%」。
        /// </summary>
        public static string? PercentText(long part, long whole)
        {
            if (whole <= 0) return null;
            if (part <= 0) return "0";
            var tenths = part * 1000 / whole;   // 整数除法即向下取到 0.1%
            if (tenths == 0) return "<0.1";
            return tenths % 10 == 0 ? (tenths / 10).ToString() : $"{tenths / 10}.{tenths % 10}";
        }

        /// <summary>
        /// D37 资源池本代有效上限 K：只有有限的件数资源（日补、不补、地牢本代箱）且 cap &gt; 0 才有；无限、唯一领取、一次性箱（沿原「可搜1次」「已搜空」，Q1082 A）为 null。
        /// </summary>
        private static int? PercentCap(ResourceConfig r) =>
            r.IsUnits && r.Cap is int k && k > 0 ? k : (int?)null;

        /// <summary>
        /// D37 补给恢复量：原补给规则（00:00 跨日 NewDay：补到不超过 cap − 预留）按当前账此刻能加入的实量；不补、满为 0。
        /// 只读，不提前补货、不改账。
        /// </summary>
        public static int RefillUnits(ResourceConfig r, ResourceState rs)
        {
            if (!r.Refills || !r.Cap.HasValue) return 0;
            var avail = rs.Available ?? 0;
            return Math.Max(0, Math.Min(r.Cap.Value - rs.Reserved, avail + r.DailyRefill) - avail);
        }

        /// <summary>
        /// B69b（S05 D37、02 Q1083 A）：资源卡上的「补给恢复{r}%」——可补给的有限资源且原补给此刻能加入实量时才有，满或不补为 null。
        /// </summary>
        public string? ResourceRefillLine(GameState s, ResourceConfig r)
        {
            if (PercentCap(r) is not int k || !r.Refills) return null;
            var add = RefillUnits(r, s.Resources[r.NodeId]);
            return add > 0 && PercentText(add, k) is string t ? ResourcePercentCopy.Refill(t) : null;
        }

        /// <summary>
        /// B69b（S05 D37「本次原行动实际要核销的计划库存量」、02 Q1083 A）：开工计划份数（与 Start 扣的同一 plan.Units，已按实际工具、技能、库存与所选容器裁过）
        /// 占本资源池上限的百分比；不是有限件数资源、一次性箱以外没有计划扣量时为 null。一次性箱确定消耗本代唯一一次时为「本次消耗100%」（S05 D37 表）。
        /// </summary>
        private static string? ConsumeLine(ResourceConfig r, int units)
        {
            if (units <= 0 || r.IsCampaign || r.IsUnlimited) return null;
            var k = PercentCap(r) ?? (r.IsCache && r.Cap is int c && c > 0 ? c : (int?)null);
            return k is int kk && PercentText(units, kk) is string t ? ResourcePercentCopy.Consume(t) : null;
        }
    }
}
