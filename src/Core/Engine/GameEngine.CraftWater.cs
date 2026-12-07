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
    /// 先沿原取料用水卡（过渡期水卡与容器并存，开发假设），再从水瓶、分量水壶自动凑足——本人随身 → 当前区地面 → 已授权且合格的同行同伴随身（按当前队伍顺序）；
    /// 同一范围（同一人）先用余水少的，平手按实例号；锅水不计。只预留／扣液体，容器留在原持有人处，取空也保留（<see cref="WaterHold"/>）。
    /// 开工前预览逐件「{容器名}（{归属}）取{毫升}毫升」；同伴那份进同伴分配签名，开工整单重验。
    /// </summary>
    public sealed partial class GameEngine
    {
        public const string CleanWaterId = "clean_water";

        /// <summary>这种配方输入是否按容器取水（Q1108：配方要的净水；B61a2b 的净水片、滤芯用脏水另走手选，不在这里）。</summary>
        public static bool IsCraftWater(string itemId) => itemId == CleanWaterId;

        /// <summary>能作配方水源的瓶、壶（不含锅）：装着净水、未被预留或行动占用。</summary>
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
        /// 配方这种原料的「本人＋地面」可用份数（每份 100 毫升）：原可用份数（水卡）＋配方用水时本人随身与当前地面瓶、壶里的净水整份。
        /// </summary>
        public int CraftOwnCount(GameState s, string itemId) =>
            AvailableCount(s, itemId, true) + (IsCraftWater(itemId) ? WaterUnitsIn(s, OwnCraftWaterContainers(s)) : 0);

        /// <summary>
        /// 配方缺口等只读统计用的「本人＋地面」可用份数：手工配方的净水加本人随身与当前地面瓶壶（Q1108），固定净水台的水加合格瓶、壶、离火锅（Q1110），其余沿原可用份数。
        /// </summary>
        public int RecipeOwnCount(GameState s, Config.RecipeConfig rc, string itemId) =>
            IsStationBatchRecipe(rc) ? AvailableCount(s, itemId, true) + (IsWaterItem(itemId) ? StationContainerUnits(s, itemId) : 0) : CraftOwnCount(s, itemId);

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
        /// 一单配方的净水容器计划（只列容器，水卡沿原批次小片）：need 份里先扣本人与地面水卡，再本人随身、当前地面的瓶壶；
        /// 已授权且同伴供料生效时，同伴那份按同伴分配（先同伴水卡、再同伴瓶壶）。不改状态。
        /// </summary>
        public List<CraftWaterTake> CraftWaterPlan(GameState s, int needUnits, IEnumerable<CompanionTake>? companionTakes)
        {
            var co = (companionTakes ?? Enumerable.Empty<CompanionTake>()).Where(t => IsCraftWater(t.ItemId)).ToList();
            var own = Math.Max(0, needUnits - co.Sum(t => t.Count));
            var fromContainers = Math.Max(0, own - AvailableCount(s, CleanWaterId, true));
            var list = PlanWaterTakes(s, OwnCraftWaterContainers(s), fromContainers);
            foreach (var t in co.Where(t => t.FromContainer))
                if (FindItem(s, t.InstanceId) is ItemInstance c)
                    list.Add(new CraftWaterTake
                    {
                        ContainerId = c.InstanceId, Name = InstanceName(c), ActorId = t.ActorId, Ml = t.Count * WaterUnitMl(CleanWaterId),
                        Owner = $"{t.Name}随身",
                    });
            return list;
        }

        /// <summary>界面用：这单配方的净水逐件来源行（「{容器名}（{归属}）取{毫升}毫升」）；不用净水或只用水卡为空表。</summary>
        public List<string> CraftWaterLines(GameState s, Config.RecipeConfig rc, int batch, CompanionSupplyQuote? quote) =>
            rc.Inputs.TryGetValue(CleanWaterId, out var per)
                ? CraftWaterPlan(s, per * Math.Max(1, batch), quote is { Active: true } ? quote.Takes : null).Select(t => t.Text).ToList()
                : new List<string>();

        /// <summary>
        /// 手工配方这种原料同伴可补的份数（份数上限用）：同伴水卡等原同伴来源，配方净水另加合格同伴随身瓶、壶里的整份（Q1108、Q1177）。
        /// </summary>
        public int CraftCompanionCount(GameState s, string itemId) =>
            CompanionCount(s, itemId) + (IsCraftWater(itemId) ? CompanionContainerWaterUnits(s) : 0);

        /// <summary>同伴可供的配方净水（整份）：同伴水卡沿原口径另计，这里只数同伴随身的瓶、壶。</summary>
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
        /// 开工预留配方净水（Q1108／Q1177）：本人与地面水卡沿原顺序预留（Reserve），不够的从本人随身、当前地面瓶壶按毫升预留（不挪容器）；
        /// 同伴水卡沿 Q596 转到工作地面并预留，同伴瓶壶只按毫升预留、留在同伴身上。返回预留的水卡实例。
        /// </summary>
        private List<int> ReserveCraftWater(GameState s, ActionState a, int needUnits, IEnumerable<CompanionTake>? takes)
        {
            var ids = new List<int>();
            var co = (takes ?? Enumerable.Empty<CompanionTake>()).Where(t => IsCraftWater(t.ItemId)).ToList();
            var own = Math.Max(0, needUnits - co.Sum(t => t.Count));
            var cards = Math.Min(own, AvailableCount(s, CleanWaterId, true));
            if (cards > 0) ids.AddRange(Reserve(s, CleanWaterId, cards, a.ActionId));
            var rest = own - cards;
            var mine = PlanWaterTakes(s, OwnCraftWaterContainers(s), rest);
            if (mine.Sum(t => t.Ml) < rest * WaterUnitMl(CleanWaterId)) throw new InvalidOperationException("预留净水数量不足");
            foreach (var t in mine) a.WaterHolds.Add(new WaterHold { ContainerId = t.ContainerId, Ml = t.Ml });
            var coCards = co.Where(t => !t.FromContainer).ToList();
            if (coCards.Count > 0) ids.AddRange(ExecuteCompanionTakes(s, coCards, s.Ground, a.ActionId).Select(i => i.InstanceId));
            foreach (var t in co.Where(t => t.FromContainer))
                a.WaterHolds.Add(new WaterHold { ContainerId = t.InstanceId, Ml = t.Count * WaterUnitMl(CleanWaterId) });
            return ids;
        }

        /// <summary>
        /// 完成时核销配方预留的净水（Q1108／Q1177）：各容器只扣本单预留的毫升，容器留原处、取空也保留。
        /// 容器已不在或水已不够时只扣实有的（开发假设：预留期间别的入口都不能动这部分水，只有容器随离队同伴消失这类情形）。
        /// </summary>
        private void ConsumeWaterHolds(GameState s, ActionState a)
        {
            foreach (var h in a.WaterHolds)
            {
                if (FindItem(s, h.ContainerId) is not ItemInstance c || IsPot(c)) continue;
                var ml = Math.Min(h.Ml, c.LiquidMl);
                if (ml > 0) TakeFromContainer(s, c, ml);
            }
            a.WaterHolds.Clear();
        }
    }
}
