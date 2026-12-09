using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B65b 对象检查层导航的玩家可见文字。出处：S10「2026-11-19 D15、D16」§D16「上一件」「下一件」；
    /// R06「2026-11-20 D44」「可用工具」「预计产物」、原「处理尸体」动作（S14 D39–D45 节同名）。
    /// </summary>
    public static class InspectNavCopy
    {
        public const string Prev = "上一件";
        public const string Next = "下一件";
        public const string Tools = "可用工具";
        public const string Outputs = "预计产物";
    }

    /// <summary>
    /// B65b（R06 D44、02 Q1075 A）：尸体检查层的只读视图——这次处理会用的那把工具（原 <see cref="GameEngine.ButcherTool"/>，没有时为 null 并带原缺工具原因）
    /// 与配置固定的产物和数量（R06 §2 主表）。只读，不预留、不抽取、不推进时间。
    /// </summary>
    public sealed class CarcassInspect
    {
        public CarcassConfig Carcass { get; set; } = new CarcassConfig();
        /// <summary>这次会用的那把（随身合格刀斧中成色最高者）；没有为 null。</summary>
        public ItemInstance? Tool { get; set; }
        /// <summary>没有可用工具时的原缺工具原因（「需要随身有效的…」或「这件工具已损坏，请更换或维修。」）；有工具为 null。</summary>
        public string? ToolWhy { get; set; }
        /// <summary>配置固定产物（物品 ID、数量），按配置顺序。</summary>
        public List<KeyValuePair<string, int>> Outputs { get; set; } = new List<KeyValuePair<string, int>>();
    }

    /// <summary>
    /// B65b 对象检查层导航（S10「2026-11-19 D15、D16」、R06「2026-11-20 D44」；02 Q1073 A、Q1074 A、Q1075 A、Q1119 A、Q1120 A）：
    /// D15 火堆、火堆里的锅、锅内内容检查层的实际归属路径（不含「加工位」段）；D16 同一真实父层、同一物品定义的容器按原显示顺序的「上一件」「下一件」候选；
    /// D44 尸体检查层的工具与产物。全部只读，不改存档、不推进时间。
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── D15 检查层路径 ─────────────

        /// <summary>
        /// D15（Q1073 A）：中央加工菜单检查层标题区的路径——「{火堆名}」起，依次为实际的锅与内容（例「火堆 › 金属锅 › 生肉」），不含「加工位」段（右栏 Q339 原路径另见 <see cref="FireCrumbs"/>）。
        /// fireKey 为菜单绑定的那一座；target 为当前对象（锅、直烤内容、锅里的食材；锅里的水给锅并带 liquidId），null 为火堆本身。
        /// 火堆不在当前区、或 target 不在这一座火堆里（含锅里的东西不在这口锅里）时为 null——不存在的父层不进路径，不改认同名的另一座或另一口锅。
        /// </summary>
        public List<FireCrumb>? InspectPath(GameState s, string fireKey, ItemInstance? target, string? liquidId = null)
        {
            var fire = FireAt(s, fireKey);
            if (fire == null || fire.Place != s.Ground) return null;
            var list = new List<FireCrumb> { new FireCrumb { Kind = "fire", Label = CardStates.FireName(fire.Fac), FireId = fire.Id } };
            if (target == null) return list;
            var holder = target.InContainer ? ContainerOf(s, target) : target;
            if (holder == null || FireKeyOf(s, holder) != fire.Id || holder.InContainer) return null;
            var pot = IsPot(holder) ? holder : null;
            if (target.InContainer && pot == null) return null;
            if (pot != null) list.Add(new FireCrumb { Kind = "pot", Label = ItemName(pot.ItemId), InstanceId = pot.InstanceId, FireId = fire.Id });
            if (liquidId != null)
            {
                if (pot == null) return null;
                list.Add(new FireCrumb { Kind = "content", Label = ItemName(liquidId), InstanceId = pot.InstanceId, FireId = fire.Id });
            }
            else if (pot == null || target.InstanceId != pot.InstanceId)
                list.Add(new FireCrumb { Kind = "content", Label = target.Count > 1 ? $"{ItemName(target.ItemId)}×{target.Count}" : ItemName(target.ItemId), InstanceId = target.InstanceId, FireId = fire.Id });
            return list;
        }

        // ───────────── D16 同一父层的上一件／下一件 ─────────────

        /// <summary>
        /// D16 本批可切换的容器（Q1119 A「只在已有详情且确有候选时启用」、Q1120 A 地面／随身的锅不新做详情）：有卡下操作窗详情的储水容器（分量水壶、水瓶、便携滤水器等带水壶配置的物品）。
        /// 锅只在火堆加工菜单的锅页（见 <see cref="FirePotPeers"/>）。
        /// </summary>
        public bool PeerSwitchable(ItemInstance it) => CanteenOf(it) != null && !IsPot(it);

        /// <summary>
        /// D16（Q1074 A 同类＝同一物品定义、Q1119 A）：随身或当前地面这一行里与 it 同一物品定义的可切换容器，按该行此刻的显示顺序（本行排序 sort 之后；
        /// 地面收叠或展开的牌组按牌组顺序）绑定真实实例。不跨父层（不混入另一行、火堆或别处），不是可切换容器、不在随身或当前地面时为空。
        /// 普通柜接入时在这里按柜内显示顺序另给一支（S10 D16「普通柜在其功能批次启用」）。
        /// </summary>
        public List<ItemInstance> RowPeers(GameState s, ItemInstance it, ShelfSort sort)
        {
            var none = new List<ItemInstance>();
            if (!PeerSwitchable(it) || it.InFacility || it.InContainer) return none;
            var zone = it.Owner;
            if (zone != ItemInstance.Carried && zone != s.Ground) return none;
            var decks = zone == ItemInstance.Carried ? new Dictionary<string, ListDeck>()
                : GroundDecks(s, zone).Where(d => d.Toggle).ToDictionary(d => d.DeckKey);
            var order = new List<ItemInstance>();
            foreach (var u in ShelfView(ShelfUnits(s, zone), null, sort))
            {
                if (u.DeckKey != null && decks.TryGetValue(u.DeckKey, out var d))
                {
                    order.AddRange(d.Items);
                    continue;
                }
                foreach (var key in u.Keys)
                {
                    var parts = key.Split('|');
                    if (parts.Length != 3 || !int.TryParse(parts[2], out var id)) continue;
                    if (FindItem(s, id) is ItemInstance x) order.Add(x);
                }
            }
            return order.Where(x => x.Owner == zone && x.ItemId == it.ItemId && PeerSwitchable(x)).ToList();
        }

        /// <summary>
        /// D16（Q1119 A「同一火堆的原加工范围……火堆仍最多一口锅」）：这一座火堆加工位里与 pot 同一物品定义的锅，按加工位次序。火堆原规则最多一口锅，所以至多一件、不出切换。
        /// </summary>
        public List<ItemInstance> FirePotPeers(GameState s, string fireKey, ItemInstance pot) =>
            FireSlots(s, fireKey).Where(x => x != null && IsPot(x) && x.ItemId == pot.ItemId).Select(x => x!).ToList();

        /// <summary>
        /// D16：在候选里当前件的前一件与后一件（不循环：首件没有上一件、末件没有下一件）。当前件不在候选里、或只有一件时两者都为 null（S10 D16「仅有一件省略按钮」）。
        /// </summary>
        public static void PeerSteps(IReadOnlyList<ItemInstance> peers, int currentId, out ItemInstance? prev, out ItemInstance? next)
        {
            prev = null;
            next = null;
            var k = -1;
            for (var i = 0; i < peers.Count; i++)
                if (peers[i].InstanceId == currentId) { k = i; break; }
            if (k < 0 || peers.Count < 2) return;
            if (k > 0) prev = peers[k - 1];
            if (k < peers.Count - 1) next = peers[k + 1];
        }

        // ───────────── D44 尸体检查层 ─────────────

        /// <summary>
        /// D44（Q1075 A）：尸体检查层的工具与产物。「可用工具」只给这次会用的那把（原 <see cref="ButcherTool"/>：随身合格刀斧中成色最高者），没有时带原缺工具原因；
        /// 「预计产物」为配置固定产物与数量。不是尸体为 null。只读。
        /// </summary>
        public CarcassInspect? InspectCarcass(GameState s, ItemInstance it)
        {
            var c = CarcassOf(it.ItemId);
            if (c == null) return null;
            var tool = ButcherTool(s, c);
            return new CarcassInspect
            {
                Carcass = c,
                Tool = tool,
                ToolWhy = tool == null ? ButcherToolMissingText(s, c) : null,
                Outputs = c.Outputs.ToList(),
            };
        }

        /// <summary>
        /// 开发（只造起点，供试玩）：B65b 检查层导航试用——随身原有物品放到当前区地面；当前区地面放两只分量水壶（净水 500 毫升、脏水 1200 毫升）与一具狼尸体，
        /// 随身放一只空分量水壶与一把石刀；当前区第一座火堆上放一口锅、锅里一份生肉（火堆已有锅就用那口）。不推进时间。
        /// </summary>
        public string DebugInspectNavKit(GameState s)
        {
            foreach (var m in s.Items.Where(i => i.Owner == ItemInstance.Carried).OrderBy(i => i.InstanceId).ToList())
                MoveItems(s, m, m.Count, s.Ground);
            var c1 = CreateItems(s, "ration_canteen", 1, s.Ground).Single();
            c1.LiquidId = "clean_water";
            c1.LiquidMl = 500;
            var c2 = CreateItems(s, "ration_canteen", 1, s.Ground).Single();
            c2.LiquidId = "dirty_water";
            c2.LiquidMl = 1200;
            CreateItems(s, "ration_canteen", 1, ItemInstance.Carried);
            CreateItems(s, "stone_knife", 1, ItemInstance.Carried);
            CreateItems(s, "carcass_wolf", 1, s.Ground);
            var pot = FirePot(s, s.Ground);
            if (pot == null && FiresIn(s, s.Ground).Any())
            {
                var p = s.Items.FirstOrDefault(i => IsPot(i) && i.Owner == s.Ground) ?? CreateItems(s, "pot", 1, s.Ground).Single();
                if (DoInstant(s, InstantRequest.PutInFire(p.InstanceId)).Ok) pot = p;
            }
            if (pot != null)
            {
                var meat = CreateItems(s, "raw_meat", 1, s.Ground).Single();
                DoInstant(s, InstantRequest.PutFoodInPot(meat.InstanceId, pot.InstanceId, 1));
            }
            var zone = ZoneName(s, s.Ground);
            var text = $"开发：随身原有物品放到{zone}地面；{zone}地面放分量水壶2（净水500毫升、脏水1200毫升）与狼尸体1，随身放空分量水壶1与石刀1"
                + (pot != null ? "；火堆上的锅里放生肉1" : "");
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }
    }
}
