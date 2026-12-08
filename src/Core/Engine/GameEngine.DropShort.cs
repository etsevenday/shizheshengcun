namespace Survival.Core.Engine
{
    /// <summary>
    /// B64b1（S07 D11「合法目标的动作写在拖动卡面」2026-11-24 补充、S14 D11-02／D11-03、02 Q1068 暂用 A 句、Q1070 A）：
    /// 拖动中的卡面写本次实际将执行的短动作。S07 D11 给出的逐字：「投入加工」「添燃料」「投入材料」「取水」「移动」「调整位置」「合堆」「选择操作」；
    /// 其余按 02 Q1068 A 表（暂用 A 句，文案策划回来后可统一改）：「点火」「装水」「放入食材」「移入锅」「取出」「查看采集」「查看可制作的配方」「指定材料」「比较装备」；
    /// 后来补充的「放上火堆」（锅拖到火堆）、「倒水」（B61a2a 已用）、「领取」（配给处，S05 D6、Q1054 A）；晾制位保留「投入{物名}×{n}」（B59a 暂用）。
    /// </summary>
    public static class DropShortCopy
    {
        public const string Move = "移动";
        public const string Reorder = "调整位置";
        public const string Merge = "合堆";
        public const string AddFuel = "添燃料";
        public const string Ignite = "点火";
        public const string FillPot = "装水";
        /// <summary>可加工食材拖到火堆空加工位（S14 D11-02 逐字）。</summary>
        public const string PutInFire = "投入加工";
        /// <summary>锅拖到火堆空加工位（Q1068 后来补充）。</summary>
        public const string PotOnFire = "放上火堆";
        public const string PutFood = "放入食材";
        public const string MoveToPot = "移入锅";
        public const string TakeOut = "取出";
        public const string GatherTool = "查看采集";
        /// <summary>材料拖到材料卡或营地地点卡，候选只有一条（Q1068 A「只有一个候选时同此」）。</summary>
        public const string Recipes = "查看可制作的配方";
        /// <summary>同一合法配对有两条及以上候选（S07 D11「有多种候选动作时，拖动卡写「选择操作」」、Q1070 A）。</summary>
        public const string Choose = "选择操作";
        public const string RecipeSlot = "指定材料";
        public const string CompareGear = "比较装备";
        public const string InvestSite = "投入材料";
        public const string Pour = PourCopy.DropLabel;
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// 合法落点的短动作（B64b1）：构造时已写明的（合堆、锅放上火堆、配方候选、材料槽、晾制位、取水／领取）保留，其余按动词取 <see cref="DropShortCopy"/>。
        /// 不合法落点为空串（S07 D11「满槽、拒收或无权限目标依然静默，既无高亮也无动作字样」）。
        /// </summary>
        public static string DropShortOf(DropIntent i)
        {
            if (!i.Ok) return "";
            if (i.Short.Length > 0) return i.Short;
            return i.Verb switch
            {
                DropVerb.Reorder => DropShortCopy.Reorder,
                DropVerb.Transfer => DropShortCopy.Move,
                DropVerb.AddFuel => DropShortCopy.AddFuel,
                DropVerb.AddStationFuel => DropShortCopy.AddFuel,
                DropVerb.Ignite => DropShortCopy.Ignite,
                DropVerb.FillPot => DropShortCopy.FillPot,
                DropVerb.PutInFire => DropShortCopy.PutInFire,
                DropVerb.PutFood => DropShortCopy.PutFood,
                DropVerb.MoveToPot => DropShortCopy.MoveToPot,
                DropVerb.TakeOut => DropShortCopy.TakeOut,
                DropVerb.PreviewGatherTool => DropShortCopy.GatherTool,
                DropVerb.PreviewRecipe => DropShortCopy.Recipes,
                DropVerb.InvestSite => DropShortCopy.InvestSite,
                DropVerb.Pour => DropShortCopy.Pour,
                // 晾制位（B59a 暂用「投入{物名}×{n}」）与取水／领取（BulkVerb）原落点句本身就是短动作
                DropVerb.LoadDrying or DropVerb.DrawWater => i.Label,
                _ => "",
            };
        }
    }
}
