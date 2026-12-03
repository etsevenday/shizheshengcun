using System;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// 新鲜度百分比（B58：S06／S14 文首「2026-11-18 B53b试玩原批」§Q1000、「2026-11-19 B58新鲜度原批」§Q1020—Q1027、Q1039；
    /// 合同 assets/20261118/b53b-q999-q1000-discard-and-freshness.json freshness、assets/20261119/b58-q1020-q1027-freshness-display.json snippets／freshness）。
    /// 按真实物品批次换算：新鲜度＝当下实际剩余保鲜量 ÷ 本批完整保鲜时长（<see cref="ItemInstance.ShelfFullMinutes"/>）。
    /// 剩余保鲜量：暂停保质（生产、晾制、烹饪冻结）的读本份 R，其余为原截止 − 现在。只作展示，腐败判定、批次分组、先到期顺序仍用原精度。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>合同 snippets.freshness：「新鲜度{n}%」（卡面、详情、清单、标签行，S06 Q1000、Q1027、Q1039）。</summary>
        public static string FreshnessText(int percent) => $"新鲜度{percent}%";

        /// <summary>清单括注（S06 Q1000 例句「野果×3（新鲜度75%）」，Q1027「清单括注仍按Q1000“（新鲜度{n}%）”」）。</summary>
        public static string FreshnessSuffix(int percent) => $"（{FreshnessText(percent)}）";

        /// <summary>合同 snippets.corpseFreshness：处理尸体预估「尸体新鲜度{n}%」（S06／S14 Q1027）。</summary>
        public static string CorpseFreshnessText(int percent) => $"尸体新鲜度{percent}%";

        /// <summary>合同 snippets.partialPaused：同一张卡只有部分份数暂停保鲜时的副标「含新鲜度暂停」（S06 Q1000、Q1021）。</summary>
        public const string FreshnessPartlyPausedText = "含新鲜度暂停";

        /// <summary>合同 snippets.newOutputPreview：确会生成新的有保质机制成品时的预估括注「（完成时新鲜度100%）」（S06／S14 Q1023）。</summary>
        public const string NewOutputFreshnessText = "（完成时新鲜度100%）";

        /// <summary>合同 snippets.willSpoilOnTakeout：取出确会解除保护并转换食材时的取出操作区提示「取出后腐败」（S06 Q1022，按 Q1036／Q1039 只用于确有该后果的操作）。</summary>
        public const string WillSpoilOnTakeoutText = "取出后腐败";

        /// <summary>
        /// Q1020 取整（合同 rounding＝floor_remaining_ratio_positive_min_1）：剩余量不少于完整量为 100%，耗尽（≤0）为 0%，
        /// 其间按真实剩余比例向下取整、至少 1%（99.9%→99%，0.1%→1%）。full 不大于 0 时没有可信分母，按 100% 处理之外的调用方应先排除。
        /// </summary>
        public static int FreshnessPercentOf(long remaining, long full)
        {
            if (full <= 0 || remaining >= full) return 100;
            if (remaining <= 0) return 0;
            return (int)Math.Max(1, remaining * 100 / full);
        }

        /// <summary>
        /// 这一实例当下的新鲜度百分比；没有保质机制、已是腐败物、或没有可信的完整保鲜时长（S06 Q1000「实际基准不明时不猜百分比」）时为 null。
        /// 剩余量：有暂停剩余 R 的读 R（冻结期间保持，Q1021／Q1036），否则原截止 − 现在。
        /// </summary>
        public static int? FreshnessPercent(GameState s, ItemInstance i)
        {
            if (IsSpoiledMatter(i) || i.ShelfFullMinutes is not int full || full <= 0) return null;
            if (i.ShelfPausedMinutes is int r) return FreshnessPercentOf(r, full);
            if (i.ExpiresAt is int e) return FreshnessPercentOf((long)e - s.GameMinute, full);
            return null;
        }

        /// <summary>「新鲜度{n}%」；没有新鲜度（无保质机制、腐败物、基准不明）为 null——Q1026：无保质机制的物品省去新鲜度行与“不会腐败”同类行。</summary>
        public static string? FreshnessLine(GameState s, ItemInstance i) =>
            FreshnessPercent(s, i) is int p ? FreshnessText(p) : null;

        /// <summary>清单括注「（新鲜度{n}%）」；没有新鲜度为空串（无期限省括注）。</summary>
        public static string FreshnessSuffixOf(GameState s, ItemInstance i) =>
            FreshnessPercent(s, i) is int p ? FreshnessSuffix(p) : "";

        /// <summary>生成有保质的实例时写本批完整保鲜时长（＝实际分配的截止 − 生成分钟）；没有截止的清空。</summary>
        internal static void StampShelfFull(GameState s, ItemInstance i) =>
            i.ShelfFullMinutes = i.ExpiresAt is int e && e > s.GameMinute ? e - s.GameMinute : (int?)null;
    }
}
