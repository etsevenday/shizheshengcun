using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B61a2a 配方用水的玩家可见文字（暂用，12-02／12-07 次要按 A，开发记录 B61a2a「暂用文案」）。</summary>
    public static class CraftWaterCopy
    {
        /// <summary>制作预览逐件「{容器名}（{归属}）取{毫升}毫升」，归属为「随身」「地面」「{同伴名}随身」。</summary>
        public const string TakeLine = "{容器名}（{归属}）取{毫升}毫升";
        /// <summary>不足时「净水不足（{有}/{需}毫升）。」。</summary>
        public const string Short = "净水不足（{有}/{需}毫升）。";

        public static string TakeLineText(string name, string owner, int ml) =>
            TakeLine.Replace("{容器名}", name).Replace("{归属}", owner).Replace("{毫升}", ml.ToString());
        public static string ShortText(int have, int need) => Short.Replace("{有}", have.ToString()).Replace("{需}", need.ToString());
    }

    /// <summary>配方从一只瓶／壶取的一笔净水（预览与开工预留同一计划）。</summary>
    public sealed class CraftWaterTake
    {
        public int ContainerId { get; set; }
        /// <summary>容器名（水瓶三态名）。</summary>
        public string Name { get; set; } = "";
        /// <summary>「随身」「地面」「{同伴名}随身」。</summary>
        public string Owner { get; set; } = "";
        /// <summary>同伴的容器为该同伴角色 ID；本人随身或地面为 null。</summary>
        public string? ActorId { get; set; }
        public int Ml { get; set; }
        public string Text => CraftWaterCopy.TakeLineText(Name, Owner, Ml);
    }

    /// <summary>
    /// B61a2a 手工制作扣净水（S10 B61a2 Q1108、Q1177；S08 文首 Q1177）：消毒液、盐水剂、草药浸膏、应急恢复剂、病毒特效药等配方要的净水，
    /// B61a2b 起水卡撤除（S10 B61a Q1053），只从水瓶、分量水壶与便携滤水器（Q1139 A）的净水自动凑足——本人随身 → 当前区地面 → 已授权且合格的同行同伴随身（按当前队伍顺序）；
    /// 同一范围（同一人）先用余水少的，平手按实例号；锅水不计。只预留／扣液体，容器留在原持有人处，取空也保留（<see cref="WaterHold"/>）。
    /// 开工前预览逐件「{容器名}（{归属}）取{毫升}毫升」；同伴那份进同伴分配签名，开工整单重验。
    /// </summary>
    public sealed partial class GameEngine
    {
        public const string CleanWaterId = "clean_water";

        /// <summary>这种配方输入是否按容器取水（Q1108：配方要的净水；B61a2b 的净水片、滤芯用脏水另走手选，不在这里）。</summary>
        public static bool IsCraftWater(string itemId) => itemId == CleanWaterId;

        /// <summary>能作配方水源的瓶、壶与便携滤水器（不含锅；Q1108、Q1139 A）：装着净水、未被预留或行动占用。</summary>
        private bool CraftWaterContainerOk(GameState s, ItemInstance c) =>
            CanteenOf(c) != null && c.LiquidId == CleanWaterId && c.ReservedBy == null && !IsLocked(s, c) && ContainerFreeMl(s, c) >= WaterUnitMl(CleanWaterId);

        /// <summary>本人随身与当前区地面的配方水源容器，按 Q1108 顺序：随身 → 地面，同一处余水少的在前，平手按实例号。</summary>
        public List<ItemInstance> OwnCraftWaterContainers(GameState s) =>
            s.Items.Where(c => (c.Owner == ItemInstance.Carried || c.Owner == s.Ground) && CraftWaterContainerOk(s, c))
                .OrderBy(c => c.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(c => ContainerFreeMl(s, c)).ThenBy(c => c.InstanceId).ToList();

        /// <summary>合格同伴随身的配方水源容器，按 Q1177 顺序：当前队伍顺序，同一人余水少的在前，平手按实例号。</summary>
        public List<ItemInstance> CompanionCraftWaterContainers(GameState s)
        {
            var order = CompanionSuppliers(s);
            var rank = new Dictionary<string, int>();
            for (var k = 0; k < order.Count; k++) rank[ItemInstance.CarriedOwner(order[k])] = k;
            return s.Items.Where(c => rank.ContainsKey(c.Owner) && CraftWaterContainerOk(s, c))
                .OrderBy(c => rank[c.Owner]).ThenBy(c => ContainerFreeMl(s, c)).ThenBy(c => c.InstanceId).ToList();
        }

        private int WaterUnitsIn(GameState s, IEnumerable<ItemInstance> containers) =>
            containers.Sum(c => ContainerFreeMl(s, c) / WaterUnitMl(CleanWaterId));

        /// <summary>
        /// 配方这种原料的「本人＋地面」可用份数（每份 100 毫升）：配方用水只数本人随身与当前地面瓶、壶、滤水器里的净水整份（B61a2b 撤水卡，Q1053），其余沿原可用份数。
        /// </summary>
        public int CraftOwnCount(GameState s, string itemId) =>
            IsCraftWater(itemId) ? WaterUnitsIn(s, OwnCraftWaterContainers(s)) : AvailableCount(s, itemId, true);

        /// <summary>
        /// 配方缺口等只读统计用的「本人＋地面」可用份数：手工配方的净水加本人随身与当前地面瓶壶（Q1108），固定净水台的水加合格瓶、壶、离火锅（Q1110），其余沿原可用份数。
        /// </summary>
        public int RecipeOwnCount(GameState s, Config.RecipeConfig rc, string itemId) =>
            IsStationBatchRecipe(rc) ? (IsWaterItem(itemId) ? StationContainerUnits(s, itemId) : AvailableCount(s, itemId, true)) : CraftOwnCount(s, itemId);

        /// <summary>按顺序从这些容器里规划 units 份（最后一只只取所需）；不足时只规划能取到的部分。</summary>
        private List<CraftWaterTake> PlanWaterTakes(GameState s, IEnumerable<ItemInstance> containers, int units)
        {
            var list = new List<CraftWaterTake>();
            var unit = WaterUnitMl(CleanWaterId);
            foreach (var c in containers)
            {
                if (units <= 0) break;
                var n = Math.Min(units, ContainerFreeMl(s, c) / unit);
                if (n <= 0) continue;
                string? actor = TryCarriedActor(c.Owner, out var a) && a != GameState.PlayerId ? a : null;
                list.Add(new CraftWaterTake
                {
                    ContainerId = c.InstanceId, Name = InstanceName(c), ActorId = actor, Ml = n * unit,
                    Owner = actor != null ? $"{ActorDisplayName(s, actor)}随身" : c.Owner == ItemInstance.Carried ? "随身" : "地面",
                });
                units -= n;
            }
            return list;
        }

        /// <summary>
        /// 一单配方的净水容器计划：need 份从本人随身、当前地面的瓶、壶、滤水器凑；
        /// 已授权且同伴供料生效时，同伴那份按同伴分配（同伴随身瓶、壶、滤水器，Q1177）。不改状态。
        /// </summary>
        public List<CraftWaterTake> CraftWaterPlan(GameState s, int needUnits, IEnumerable<CompanionTake>? companionTakes)
        {
            var co = (companionTakes ?? Enumerable.Empty<CompanionTake>()).Where(t => IsCraftWater(t.ItemId)).ToList();
            var own = Math.Max(0, needUnits - co.Sum(t => t.Count));
            var list = PlanWaterTakes(s, OwnCraftWaterContainers(s), own);
            foreach (var t in co.Where(t => t.FromContainer))
                if (FindItem(s, t.InstanceId) is ItemInstance c)
                    list.Add(new CraftWaterTake
                    {
                        ContainerId = c.InstanceId, Name = InstanceName(c), ActorId = t.ActorId, Ml = t.Count * WaterUnitMl(CleanWaterId),
                        Owner = $"{t.Name}随身",
                    });
            return list;
        }

        /// <summary>界面用：这单配方的净水逐件来源行（「{容器名}（{归属}）取{毫升}毫升」）；不用净水为空表。</summary>
        public List<string> CraftWaterLines(GameState s, Config.RecipeConfig rc, int batch, CompanionSupplyQuote? quote) =>
            rc.Inputs.TryGetValue(CleanWaterId, out var per)
                ? CraftWaterPlan(s, per * Math.Max(1, batch), quote is { Active: true } ? quote.Takes : null).Select(t => t.Text).ToList()
                : new List<string>();

        /// <summary>
        /// 手工配方这种原料同伴可补的份数（份数上限用）：配方净水只数合格同伴随身瓶、壶、滤水器里的整份（Q1108、Q1177；B61a2b 撤水卡），其余沿原同伴来源。
        /// </summary>
        public int CraftCompanionCount(GameState s, string itemId) =>
            IsCraftWater(itemId) ? CompanionContainerWaterUnits(s) : CompanionCount(s, itemId);

        /// <summary>同伴可供的配方净水（整份）：同伴随身的瓶、壶、滤水器。</summary>
        private int CompanionContainerWaterUnits(GameState s) => WaterUnitsIn(s, CompanionCraftWaterContainers(s));

        /// <summary>同伴那份里从瓶、壶补的规划（Q1177：队伍顺序、同一人余水少的先用），Count 为整份、FromContainer＝true。</summary>
        private List<CompanionTake> PlanCompanionWaterTakes(GameState s, int units) =>
            PlanWaterTakes(s, CompanionCraftWaterContainers(s), units)
                .Select(t => new CompanionTake
                {
                    ActorId = t.ActorId!, Name = ActorDisplayName(s, t.ActorId!), ItemId = CleanWaterId, InstanceId = t.ContainerId,
                    Count = t.Ml / WaterUnitMl(CleanWaterId), FromContainer = true,
                }).ToList();

        /// <summary>
        /// 开工预留配方净水（Q1108／Q1177）：从本人随身、当前地面瓶、壶、滤水器按毫升预留（不挪容器）；
        /// 同伴瓶、壶、滤水器只按毫升预留、留在同伴身上（B61a2b 撤水卡后不再有水卡可预留，返回空表）。
        /// </summary>
        private List<int> ReserveCraftWater(GameState s, ActionState a, int needUnits, IEnumerable<CompanionTake>? takes)
        {
            var co = (takes ?? Enumerable.Empty<CompanionTake>()).Where(t => IsCraftWater(t.ItemId) && t.FromContainer).ToList();
            var own = Math.Max(0, needUnits - co.Sum(t => t.Count));
            var mine = PlanWaterTakes(s, OwnCraftWaterContainers(s), own);
            if (mine.Sum(t => t.Ml) < own * WaterUnitMl(CleanWaterId)) throw new InvalidOperationException("预留净水数量不足");
            foreach (var t in mine) a.WaterHolds.Add(new WaterHold { ContainerId = t.ContainerId, Ml = t.Ml });
            foreach (var t in co)
                a.WaterHolds.Add(new WaterHold { ContainerId = t.InstanceId, Ml = t.Count * WaterUnitMl(CleanWaterId) });
            return new List<int>();
        }

        /// <summary>
        /// 完成时核销配方预留的净水（Q1108／Q1177）：各容器只扣本单预留的毫升，容器留原处、取空也保留。
        /// B61a2c（S10／S08 文首 Q1186 A）：只从原计划里仍可结算的容器扣（<see cref="WaterHoldSettleable"/>），单件扣「本单该件预留」与「实际可用」的较小量；
        /// 原容器失效或已随同伴离开的跳过，缺量不转扣其他容器或同伴；结算后本单预留全部解除。成品照出由调用方照常处理（不因缺水判失败）。
        /// </summary>
        private void ConsumeWaterHolds(GameState s, ActionState a)
        {
            foreach (var h in a.WaterHolds)
            {
                if (FindItem(s, h.ContainerId) is not ItemInstance c || !WaterHoldSettleable(s, c)) continue;
                var ml = Math.Min(h.Ml, c.LiquidMl);
                if (ml > 0) TakeFromContainer(s, c, ml);
            }
            a.WaterHolds.Clear();
        }

        /// <summary>
        /// B61a2c（Q1186 A「原容器随同伴离队或因其他原因失效……跳过」）：预留的这只容器完成时还能不能结算——
        /// 不是锅；不在遗物／认领箱里（同伴死亡、退役带走）；在同伴随身时该同伴仍是合格同行供料者（离队成候补、留守等不再结算）。
        /// 本人随身、地面等原处照常结算。
        /// </summary>
        private bool WaterHoldSettleable(GameState s, ItemInstance c)
        {
            if (IsPot(c) || c.InRemains) return false;
            if (TryCarriedActor(c.Owner, out var actor) && actor != GameState.PlayerId) return IsCompanionSupplyOwner(s, c.Owner, out _);
            return true;
        }
    }
}
