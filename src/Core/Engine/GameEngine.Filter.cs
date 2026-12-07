using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B61a2b 便携滤水器的玩家可见文字。规则出处 S10 B61a2 Q1107、Q1128—Q1132、Q1137、Q1139；文字为 12-02／12-07 次要按 A 的暂用句（开发记录 B61a2b「暂用文案」），
    /// 缺单源句与存入句为本批暂用（策划案未给）。
    /// </summary>
    public static class FilterCopy
    {
        /// <summary>暂用（12-02 次要按 A）：两只以上合法空滤水器时的选择标题。</summary>
        public const string PickFilter = "选择滤水器";
        /// <summary>暂用（12-02 次要按 A）：只有带水的滤水器时。</summary>
        public const string HasWater = "滤水器里还有净水，取空后才能再用。";
        /// <summary>暂用（12-07 次要按 A）：确认时显示所用滤水器。</summary>
        public const string FilterLine = "滤水器：{名}（{位置}）";
        /// <summary>暂用（12-07 次要按 A）：确认时显示脏水来源。</summary>
        public const string SourceLine = "脏水来源：{名}（{位置}） {毫升}毫升";
        /// <summary>暂用（12-02 次要按 A）：滤水器卡面水量。</summary>
        public const string CardLine = "净水{毫升}毫升";
        /// <summary>暂用（12-02 次要按 A）：滤水器详情接水入口（走「倒入…」同一选去向与 Q978 数量窗）。</summary>
        public const string TakeOut = "接出…";
        /// <summary>暂用（12-07 次要按 A）：制作列表材料行。</summary>
        public const string MaterialSource = "单只容器脏水{毫升}毫升";
        /// <summary>暂用（12-07 次要按 A）：制作列表材料行。</summary>
        public const string MaterialFilter = "空滤水器";
        /// <summary>暂用（本批）：没有能独自供足一批的脏水容器。</summary>
        public const string NeedSource = "缺少单只容器脏水{毫升}毫升";
        /// <summary>暂用（本批）：完成句里净水进滤水器的那一段。</summary>
        public const string Into = "净水{毫升}毫升存入{滤水器}";

        public static string FilterLineText(string name, string place) => FilterLine.Replace("{名}", name).Replace("{位置}", place);
        public static string SourceLineText(string name, string place, int ml) => SourceLine.Replace("{名}", name).Replace("{位置}", place).Replace("{毫升}", ml.ToString());
        public static string CardLineText(int ml) => CardLine.Replace("{毫升}", ml.ToString());
        public static string MaterialSourceText(int ml) => MaterialSource.Replace("{毫升}", ml.ToString());
        public static string NeedSourceText(int ml) => NeedSource.Replace("{毫升}", ml.ToString());
        public static string IntoText(int ml, string filter) => Into.Replace("{毫升}", ml.ToString()).Replace("{滤水器}", filter);
        /// <summary>暂用（B61a2b 试玩修复 6，02 Q1131 暂用登记）：「接出…」数量窗标题（与入口同名；瓶、壶、锅「倒入…」仍是 Q978 A「倒出」）。</summary>
        public const string QtyTitle = "接出";
    }

    /// <summary>
    /// B61a2b 便携滤水器（S10 B61a「滤水器从脏水容器过滤到另一合法容器」；B61a2 Q1107、Q1128—Q1132、Q1137、Q1139；S06／S07／S08／S12 文首同节）：
    /// <list type="bullet">
    /// <item>开工（Q1137 A、Q1130 B）：手工制作「滤芯处理脏水」。本人随身或当前区地面有多只合法空滤水器时由玩家点选一只，只有一只时直接用它；
    /// 再由玩家选一只能独自供足一批（配方原用量 2,000 毫升）脏水的瓶、壶、锅（Q1107 B）。滤芯沿原取料（可经授权由同伴补）。沿原 20 分钟固定等待行动。</item>
    /// <item>有余水的滤水器不能开下一批（Q1107），取空后恢复。</item>
    /// <item>完成（Q1107、Q1129 B）：从所选来源扣本批脏水、耗 1 滤芯，全量净水存进所选滤水器，即使随身超过 30 公斤也完整结算。</item>
    /// <item>存水（Q1128 B、Q1131 A、Q1132 A、Q1139 A）：可直接喝、给同行者喝、拖到瓶壶锅倒水或在详情「接出…」（0 分钟）、丢弃水、作配方水源与计数；
    /// 永久丢弃连水移除；不能作装水目标。</item>
    /// </list>
    /// 液体记在滤水器实例上（同分量水壶，见 ConfigLoader.AttachFilterVessel）。
    /// </summary>
    public sealed partial class GameEngine
    {
        public bool IsFilterRecipe(RecipeConfig rc) => rc.Id == ConfigLoader.FilterRecipeId;

        /// <summary>一批滤芯处理要的脏水毫升（配方原用量）。</summary>
        public int FilterBatchMl => _recipes.TryGetValue(ConfigLoader.FilterRecipeId, out var rc) && rc.Inputs.TryGetValue(DirtyWaterId, out var n) ? n * WaterUnitMl(DirtyWaterId) : 0;

        /// <summary>本人随身与当前区地面、未预留未占用的滤水器（不论有没有水），随身在前、同处按实例号。</summary>
        private List<ItemInstance> FiltersHere(GameState s) =>
            s.Items.Where(f => IsFilter(f) && (f.Owner == ItemInstance.Carried || f.Owner == s.Ground) && f.ReservedBy == null && !IsLocked(s, f))
                .OrderBy(f => f.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(f => f.InstanceId).ToList();

        /// <summary>能用来开下一批的空滤水器（Q1130 B「合法空滤水器」、Q1107「有净水不得开下一批」）。</summary>
        public List<ItemInstance> FilterChoices(GameState s) => FiltersHere(s).Where(f => f.LiquidMl <= 0 && ContainerHeldMl(s, f) == 0).ToList();

        /// <summary>
        /// 能独自供足一批脏水的来源容器（Q1107 B、Q1137 A）：本人随身或当前区地面的合格瓶、壶、离火锅（不在处理中、未占用），
        /// 装脏水且未预留的水不少于一批；不含滤水器。随身在前、同处按实例号。
        /// </summary>
        public List<ItemInstance> FilterSources(GameState s) =>
            s.Items.Where(c => WaterContainerUsable(s, c) && !IsFilter(c) && ContainerLiquid(s, c) == DirtyWaterId && ContainerFreeMl(s, c) >= FilterBatchMl)
                .OrderBy(c => c.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(c => c.InstanceId).ToList();

        private static string HerePlace(ItemInstance c) => c.Owner == ItemInstance.Carried ? "随身" : "地面";

        /// <summary>确认区「滤水器：{名}（{位置}）」。</summary>
        public string FilterLineOf(ItemInstance f) => FilterCopy.FilterLineText(InstanceName(f), HerePlace(f));

        /// <summary>确认区「脏水来源：{名}（{位置}） 2000毫升」。</summary>
        public string FilterSourceLineOf(ItemInstance c) => FilterCopy.SourceLineText(InstanceName(c), HerePlace(c), FilterBatchMl);

        /// <summary>滤水器卡面「净水{毫升}毫升」；不是滤水器或没水为 null。</summary>
        public string? FilterCardLine(ItemInstance i) => IsFilter(i) && i.LiquidMl > 0 ? FilterCopy.CardLineText(i.LiquidMl) : null;

        /// <summary>
        /// B61a2b 试玩修复 3（Q1113、Q1107；02 暂用登记）：净水片与滤芯两条配方的产物不写「净水×20」——净水片「所选容器内脏水2000毫升原位变为净水」，
        /// 滤芯同完成句「净水2000毫升存入{滤水器}」（滤水器：所选的那只；没选时只有一只空的就写它，否则写物品名）。其余配方为 null（沿原「{名}×{数}」）。
        /// </summary>
        public string? TreatOutputText(GameState s, RecipeConfig rc, int? filterId = null)
        {
            if (IsTabletRecipe(rc)) return PurifyCopy.OutputText(TabletBatchMl);
            if (!IsFilterRecipe(rc)) return null;
            var choices = FilterChoices(s);
            var f = filterId is int id ? FindItem(s, id) : choices.Count == 1 ? choices[0] : null;
            var name = f != null && IsFilter(f) ? InstanceName(f) : Config.Items.First(i => i.ToolTag == ConfigLoader.FilterToolTag).Name;
            return FilterCopy.IntoText(FilterBatchMl, name);
        }

        /// <summary>
        /// 滤芯处理脏水的开工校验（替代原「脏水卡＋滤水器催化」）：滤水器（所选／唯一一只空的；只有带水的报「滤水器里还有净水…」，一只都没有沿原缺工具句，
        /// 多只没选为「选择滤水器」）→ 脏水来源（所选须仍合格，否则「容器已变，请重选。」；一只合格的都没有为「缺少单只容器脏水2000毫升」，没选为「选择容器」）→
        /// 其余原料（滤芯）沿原取料与同伴补料。通过时写好计划（滤水器作锁定工具、来源按毫升预留）。
        /// </summary>
        private string? ValidateFilterCraft(GameState s, ActionRequest r, RecipeConfig rc, Plan plan)
        {
            var choices = FilterChoices(s);
            ItemInstance? f;
            if (r.ToolInstanceId is int fid)
            {
                f = choices.FirstOrDefault(x => x.InstanceId == fid);
                if (f == null) return FindItem(s, fid) is ItemInstance had && IsFilter(had) && had.LiquidMl > 0 ? FilterCopy.HasWater : DrawWaterCopy.Changed;
            }
            else if (choices.Count == 1) f = choices[0];
            else if (choices.Count == 0)
                return FiltersHere(s).Any(x => x.LiquidMl > 0) ? FilterCopy.HasWater
                    : $"缺少{Config.Items.First(i => i.ToolTag == ConfigLoader.FilterToolTag).Name}（需随身或在当前地面）";
            else return FilterCopy.PickFilter;
            var sources = FilterSources(s);
            ItemInstance? src;
            if (r.ContainerInstanceId is int sid)
            {
                src = sources.FirstOrDefault(x => x.InstanceId == sid);
                if (src == null) return DrawWaterCopy.Changed;
            }
            else if (sources.Count == 0) return FilterCopy.NeedSourceText(FilterBatchMl);
            else return DrawWaterCopy.PickTitle;
            var lines = rc.Inputs.Where(kv => !IsWaterItem(kv.Key)).Select(kv => (kv.Key, kv.Value, CraftOwnCount(s, kv.Key))).ToList();
            if (CompanionSupplyCheck(s, r.UseCompanions, r.SupplyKey, lines, out var coTakes) is string coWhy) return coWhy;
            plan.CompanionTakes = coTakes;
            foreach (var (item, need, own) in lines)
            {
                var have = own + coTakes.Where(t => t.ItemId == item).Sum(t => t.Count);
                if (have < need) return $"缺少{ItemName(item)}（{have}/{need}）";
            }
            plan.Catalysts.Add(f);
            plan.Filter = f;
            plan.FilterSource = src;
            plan.Notes.Add(FilterLineOf(f));
            plan.Notes.Add(FilterSourceLineOf(src));
            foreach (var kv in rc.Outputs) plan.Outputs.Add(Line(kv.Key, kv.Value));
            plan.BaseWork = rc.BaseMinutes;
            plan.FixedWait = true;
            plan.Label = $"{rc.Name}（固定等待{Clock.Duration(rc.BaseMinutes)}）";
            return null;
        }

        /// <summary>
        /// 滤芯处理完成时的净水去向（Q1107、Q1129 B）：本行动绑定的滤水器仍在且是空的（或装着同种水）就全量存进去，返回产物句片段；
        /// 不是滤芯配方、产物不是水或没有绑定滤水器（旧档在办）为 null，由调用方按水瓶兜底。
        /// </summary>
        private string? FilterOutput(GameState s, ActionState a, RecipeConfig rc, string itemId, int units)
        {
            if (!IsFilterRecipe(rc) || !IsWaterItem(itemId) || a.ToolInstanceId is not int fid) return null;
            if (FindItem(s, fid) is not ItemInstance f || !IsFilter(f) || (f.LiquidMl > 0 && f.LiquidId != itemId)) return null;
            var ml = units * WaterUnitMl(itemId);
            f.LiquidId = itemId;
            f.LiquidMl += ml;
            return FilterCopy.IntoText(ml, InstanceName(f));
        }
    }
}
