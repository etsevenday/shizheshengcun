using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Survival.Core.Config
{
    public sealed class ConfigException : Exception
    {
        public IReadOnlyList<string> Errors { get; }

        public ConfigException(IReadOnlyList<string> errors)
            : base("配置校验失败：" + string.Join("；", errors))
        {
            Errors = errors;
        }
    }

    public static class ConfigLoader
    {
        public static GameConfig FromJson(string json, bool validate = true)
        {
            var cfg = JsonConvert.DeserializeObject<GameConfig>(json)
                      ?? throw new ConfigException(new[] { "配置为空" });
            AttachFilterVessel(cfg);
            if (validate)
            {
                var errors = Validate(cfg);
                if (errors.Count > 0) throw new ConfigException(errors);
            }
            return cfg;
        }

        /// <summary>
        /// B61a2b（S10 B61a2 Q1107、Q1128、Q1139）：便携滤水器自身存水——一批滤芯的净水留在该实例里分次接、可直接喝、给同行者喝、丢弃水、作配方水源与计数。
        /// 按水壶同一套液体字段（实例 LiquidId／LiquidMl、按 1 克/毫升计重）记水：容量取「滤芯处理脏水」配方一批的净水毫升（Q1107 每批 2,000 毫升），
        /// 不接受任何水装入（Q1128／Q1142「滤水器仍只能作为倒水源」，存水只来自它自己的过滤结算）。配置里已写 canteen 的不覆盖。
        /// </summary>
        public const string FilterToolTag = "water_filter";
        public const string FilterRecipeId = "ex_cartridge_water";

        private static void AttachFilterVessel(GameConfig cfg)
        {
            var rc = cfg.Recipes?.FirstOrDefault(r => r.Id == FilterRecipeId);
            if (rc == null || cfg.Items == null) return;
            var outs = rc.Outputs.Where(kv => cfg.Items.Any(i => i.Id == kv.Key && i.Kind == "water" && i.UnitVolumeMl.HasValue)).ToList();
            if (outs.Count != 1) return;
            var unit = cfg.Items.First(i => i.Id == outs[0].Key).UnitVolumeMl!.Value;
            foreach (var it in cfg.Items.Where(i => i.ToolTag == FilterToolTag && i.Canteen == null))
                it.Canteen = new CanteenConfig { CapacityMl = outs[0].Value * unit, SipMl = unit, TransferMl = unit, Accepts = new List<string>(), GramsPerMl = 1 };
        }

        /// <summary>v3 地图门槛（B11）：门槛谓词只用表达式语言 v1 的已知 op，变量只能是 $authoredFrom/$dungeonParent/$dungeonId，节点必须存在。</summary>
        private static void ValidateMap(GameConfig c, HashSet<string> locs, List<string> e)
        {
            var known = new HashSet<string> { "literal", "and", "or", "fact", "visited", "exploreAtLeast", "instanceFact", "contextEquals", "if" };
            void Check(string gate, GatePredicate? p)
            {
                if (p == null) { e.Add($"门槛 {gate} 缺少谓词"); return; }
                if (!known.Contains(p.Op)) e.Add($"门槛 {gate} 有未知运算 {p.Op}");
                if (p.Node != null && !p.Node.StartsWith("$") && !locs.Contains(p.Node)) e.Add($"门槛 {gate} 引用了不存在的地点 {p.Node}");
                if (p.Node != null && p.Node.StartsWith("$") && p.Node != "$authoredFrom" && p.Node != "$dungeonParent") e.Add($"门槛 {gate} 有未知变量 {p.Node}");
                if ((p.Op == "fact" || p.Op == "instanceFact" || p.Op == "contextEquals") && string.IsNullOrEmpty(p.Key)) e.Add($"门槛 {gate} 的 {p.Op} 缺少 key");
                if ((p.Op == "visited" || p.Op == "exploreAtLeast") && string.IsNullOrEmpty(p.Node)) e.Add($"门槛 {gate} 的 {p.Op} 缺少 node");
                foreach (var a in p.Args) Check(gate, a);
                if (p.Op == "if") { Check(gate, p.Condition); Check(gate, p.Then); Check(gate, p.Else); }
            }
            foreach (var g in c.Map.Gates.GroupBy(g => g.Id).Where(g => g.Count() > 1)) e.Add($"门槛 ID 重复：{g.Key}");
            foreach (var g in c.Map.Gates)
            {
                Check(g.Id, g.Predicate);
                if (g.UnlockScope != GateScopes.Campaign && g.UnlockScope != GateScopes.CurrentInstance && g.UnlockScope != GateScopes.RevalidateCurrentInstance)
                    e.Add($"门槛 {g.Id} 的解锁生命周期 {g.UnlockScope} 未知");
            }
            var dungeons = new HashSet<string>(c.Map.Dungeons.Select(d => d.Id));
            foreach (var ed in c.Edges)
            {
                if (ed.DungeonId != null && !dungeons.Contains(ed.DungeonId)) e.Add($"连接 {ed.Id} 的地牢 {ed.DungeonId} 未定义");
                if (ed.DungeonParent != null && !locs.Contains(ed.DungeonParent)) e.Add($"连接 {ed.Id} 的地牢父地点 {ed.DungeonParent} 不存在");
            }
            foreach (var l in c.Locations.Where(l => l.DungeonId != null && !dungeons.Contains(l.DungeonId)))
                e.Add($"地点 {l.Id} 的地牢 {l.DungeonId} 未定义");
            foreach (var kv in c.Map.ArrivalFacts) if (!locs.Contains(kv.Key)) e.Add($"到达事实地点 {kv.Key} 不存在");
            foreach (var lc in c.Map.LegacyClaims) if (!locs.Contains(lc.Node)) e.Add($"旧唯一箱 {lc.ClaimId} 的新节点 {lc.Node} 不存在");
            foreach (var kv in c.Map.LegacyCoreNodes) if (!locs.Contains(kv.Value)) e.Add($"旧核心节点 {kv.Key} 的新节点 {kv.Value} 不存在");
            // Q124（B13c）：有分区名表时，世界层每个地点的分区都要有名字
            if (c.Map.RegionNames.Count > 0)
                foreach (var z in c.Locations.Where(l => l.NodeKind != "dungeon").Select(l => l.Zone).Distinct())
                    if (!c.Map.RegionNames.ContainsKey(z)) e.Add($"分区 {z} 没有正式名");
        }

        public static List<string> Validate(GameConfig c)
        {
            var e = new List<string>();
            void Dup<T>(IEnumerable<T> list, Func<T, string> key, string what)
            {
                foreach (var g in list.GroupBy(key).Where(g => g.Count() > 1))
                    e.Add($"{what} ID 重复：{g.Key}");
            }

            Dup(c.Items, i => i.Id, "物品");
            Dup(c.Locations, l => l.Id, "地点");
            Dup(c.Edges, x => x.Id, "连接");
            Dup(c.Resources, r => r.NodeId, "资源点");
            Dup(c.Recipes, r => r.Id, "配方");

            var items = new HashSet<string>(c.Items.Select(i => i.Id));
            var locs = new HashSet<string>(c.Locations.Select(l => l.Id));
            var tick = c.Time.TickMinutes;
            var milestoneSet = new HashSet<int> { 25, 50, 75, 100 };

            foreach (var it in c.Items)
            {
                if (it.WeightGrams <= 0) e.Add($"物品 {it.Id} 重量必须为正");
                if (it.StackMax < 1) e.Add($"物品 {it.Id} 堆叠上限必须≥1");
                if (it.ShelfLifeMinutes.HasValue && it.ShelfLifeMinutes.Value % tick != 0)
                    e.Add($"物品 {it.Id} 保质期须为{tick}的倍数");
                if (Array.IndexOf(ItemConfig.Kinds, it.Kind) < 0) e.Add($"物品 {it.Id} 的类别 {it.Kind} 未知");
                if (it.Edible && it.Use == null) e.Add($"物品 {it.Id} 可食用却没有使用效果");
            }

            foreach (var ed in c.Edges)
            {
                if (!locs.Contains(ed.A) || !locs.Contains(ed.B)) e.Add($"连接 {ed.Id} 引用了不存在的地点");
                if (ed.BaseMinutes <= 0 || ed.BaseMinutes % tick != 0) e.Add($"连接 {ed.Id} 时长须为{tick}的正倍数");
                if (!ed.InitiallyUnlocked && ed.UnlockAny.Count == 0 && string.IsNullOrEmpty(ed.Gate)) e.Add($"连接 {ed.Id} 既非开局解锁也无解锁条件");
                if (!string.IsNullOrEmpty(ed.Gate) && !c.Map.Gates.Any(g => g.Id == ed.Gate)) e.Add($"连接 {ed.Id} 的门槛 {ed.Gate} 未定义");
                if (ed.A == ed.B) e.Add($"连接 {ed.Id} 两端相同");
                foreach (var u in ed.UnlockAny)
                {
                    if (!locs.Contains(u.Location)) e.Add($"连接 {ed.Id} 解锁条件引用了不存在的地点 {u.Location}");
                    if (!milestoneSet.Contains(u.Progress)) e.Add($"连接 {ed.Id} 解锁阈值 {u.Progress} 不在 25/50/75/100 中");
                }
            }

            foreach (var g in c.Edges.GroupBy(x => string.CompareOrdinal(x.A, x.B) < 0 ? x.A + "|" + x.B : x.B + "|" + x.A).Where(g => g.Count() > 1))
                e.Add($"地点对 {g.Key} 之间有多条连接");
            ValidateMap(c, locs, e);

            foreach (var r in c.Resources)
            {
                if (!locs.Contains(r.LocationId)) e.Add($"资源点 {r.NodeId} 地点不存在");
                // 工坊首次支援包是 0 分钟明确领取（Q120 RES-Q120-04）；其余资源点须为 5 的正倍数
                if (r.BaseMinutes < 0 || r.BaseMinutes % tick != 0 || (r.BaseMinutes == 0 && !(r.IsCampaign && !r.IsRecord)))
                    e.Add($"资源点 {r.NodeId} 时长须为{tick}的正倍数");
                if (r.RevealAt.HasValue && !milestoneSet.Contains(r.RevealAt.Value)) e.Add($"资源点 {r.NodeId} revealAt 不在 25/50/75/100 中");
                if (!r.RevealAt.HasValue && !r.RevealOnVisit && r.RevealInstanceFact == null) e.Add($"资源点 {r.NodeId} 没有发现条件");
                if (r.RevealInstanceFact != null && (!r.IsCampaign || c.Locations.FirstOrDefault(l => l.Id == r.LocationId)?.DungeonId == null))
                    e.Add($"资源点 {r.NodeId} 的实例事实条件只用于地牢里的唯一领取");
                if (r.IsCampaign)
                {
                    // 核心记录不是物品（不发物资卡当凭证，S05 四生命周期）
                    // 实物包/知识包（B13b）没有记录 ID：实物包产物须存在，知识包靠 knowledge grantedByFacts claim:&lt;id&gt;
                    if (string.IsNullOrEmpty(r.RecordId) && r.Outputs.Count == 0 && !c.Knowledge.Any(k => k.GrantedByFacts.Contains("claim:" + r.NodeId)))
                        e.Add($"资源点 {r.NodeId} 是唯一领取却没有记录 ID、实物或知识");
                    if (r.Scope != ResourceScopes.Campaign) e.Add($"资源点 {r.NodeId} 唯一领取的 scope 须为 campaignClaimId");
                    // 核心记录的 outputs 只是记录 ID（不发物资卡）；实物包的产物须是物品
                    if (!r.IsRecord)
                        foreach (var o in r.Outputs.Keys)
                            if (!items.Contains(o)) e.Add($"资源点 {r.NodeId} 产出物品 {o} 不存在");
                }
                else foreach (var o in r.Outputs.Keys)
                    if (!items.Contains(o)) e.Add($"资源点 {r.NodeId} 产出物品 {o} 不存在");
                if (r.IsInstance && (r.Refills || !locs.Contains(r.LocationId) || c.Locations.First(l => l.Id == r.LocationId).DungeonId == null))
                    e.Add($"资源点 {r.NodeId} 是地牢普通箱，须在地牢房间且不日补");
                if (r.IsUnits && r.Outputs.Count != 1) e.Add($"资源点 {r.NodeId} 按件数计库存时只能有一种产物");
                if (!r.IsUnlimited && !r.Cap.HasValue) e.Add($"资源点 {r.NodeId} 缺少上限");
                if (r.ToolBonus != null)
                {
                    if (r.ToolBonus.ItemIds.Count > 0)
                    {
                        foreach (var t in r.ToolBonus.ItemIds)
                            if (!items.Contains(t)) e.Add($"资源点 {r.NodeId} 合格工具 {t} 不存在");
                    }
                    else if (!c.Items.Any(i => i.ToolTag == r.ToolBonus.ToolTag))
                        e.Add($"资源点 {r.NodeId} 工具标签 {r.ToolBonus.ToolTag} 无对应工具");
                    if (r.IsCampaign) e.Add($"资源点 {r.NodeId} 唯一领取不能有工具加成");
                    // Q137：条件工具倍率只能给本行已列出的合格工具，且是 (0,1] 的折减
                    foreach (var kv in r.ToolBonus.ConditionalToolWorkFactors)
                    {
                        if (!r.ToolBonus.ItemIds.Contains(kv.Key)) e.Add($"资源点 {r.NodeId} 条件工具 {kv.Key} 不在合格工具里");
                        if (kv.Value <= 0 || kv.Value > 1) e.Add($"资源点 {r.NodeId} 条件工具 {kv.Key} 倍率须在 (0,1]");
                    }
                }
            }

            foreach (var rc in c.Recipes)
            {
                if (rc.BaseMinutes <= 0 || rc.BaseMinutes % tick != 0) e.Add($"配方 {rc.Id} 时长须为{tick}的正倍数");
                foreach (var k in rc.Inputs.Keys.Concat(rc.Outputs.Keys))
                    if (!items.Contains(k)) e.Add($"配方 {rc.Id} 引用了不存在的物品 {k}");
                foreach (var cat in rc.Catalysts)
                    if (!c.Items.Any(i => i.ToolTag == cat)) e.Add($"配方 {rc.Id} 催化工具 {cat} 不存在");
            }

            foreach (var k in c.StartingCarried.Keys.Concat(c.StartingCampGround.Keys))
                if (!items.Contains(k)) e.Add($"开局物品 {k} 不存在");

            foreach (var a in c.Actions.RateAliases.Values.Distinct())
                if (!c.HourlyRates.ContainsKey(a)) e.Add($"速率别名指向不存在的类别 {a}");
            foreach (var k in new[] { "sleep_sheltered", "sleep_exposed" })
                if (!c.HourlyRates.ContainsKey(k)) e.Add($"缺少速率类别 {k}");

            foreach (var k in new[] { "satiety", "hydration", "wakefulness", "energy", "morale", "health" })
                if (!c.Thresholds.ContainsKey(k)) e.Add($"缺少阈值 {k}");

            foreach (var m in c.Actions.WaitMinutes.Concat(c.Actions.RestMinutes).Concat(c.Actions.SleepMinutes)
                         .Concat(c.Actions.RestMinutesNoBed).Concat(c.Actions.SleepMinutesNoBed))
                if (m <= 0 || m % tick != 0) e.Add($"行动时长 {m} 须为{tick}的正倍数");
            // B71（S13 D39）：有床／无床两张休息与睡眠档位表都要有
            if (c.Actions.RestMinutes.Count == 0 || c.Actions.SleepMinutes.Count == 0
                || c.Actions.RestMinutesNoBed.Count == 0 || c.Actions.SleepMinutesNoBed.Count == 0)
                e.Add("休息与睡眠须有有床、无床两张档位表");

            if (c.Locations.Count(l => l.InitiallyVisited) != 1) e.Add("必须恰好有一个开局所在地点");
            if (c.Actions.ClearMinutes <= 0 || c.Actions.ClearMinutes % tick != 0) e.Add($"清理时长须为{tick}的正倍数");

            // 清理与共享掉落表（地图清理案 5.1、探索收获案 7）
            foreach (var l in c.Locations)
            {
                if (string.IsNullOrEmpty(l.LootTableId)) e.Add($"地点 {l.Id} 缺少 lootTableId");
                else if (!c.LootTables.ContainsKey(l.LootTableId)) e.Add($"地点 {l.Id} 的掉落表 {l.LootTableId} 不存在");
                if (l.ExploreMinutes.HasValue && (l.ExploreMinutes.Value <= 0 || l.ExploreMinutes.Value % tick != 0)) e.Add($"地点 {l.Id} 探索时长须为{tick}的正倍数");
                if (l.ExploreIncrement.HasValue && (l.ExploreIncrement.Value <= 0 || l.ExploreIncrement.Value > 100)) e.Add($"地点 {l.Id} 探索增量须在1到100之间");
                if (!l.ClearEnabled) continue;
                var cl = l.Clear;
                if (cl.Cap < 1) e.Add($"地点 {l.Id} 清理次数上限须≥1");
                if (l.ClearPerGeneration) { if (l.DungeonId == null) e.Add($"地点 {l.Id} 每代清理只用于地牢房间"); }
                else if (cl.RefillIntervalMinutes <= 0 || cl.RefillIntervalMinutes % tick != 0) e.Add($"地点 {l.Id} 清理恢复间隔须为{tick}的正倍数");
                if (l.ClearMinutes.HasValue && (l.ClearMinutes.Value <= 0 || l.ClearMinutes.Value % tick != 0)) e.Add($"地点 {l.Id} 清理时长须为{tick}的正倍数");
                if (cl.InitialCharges < 0 || cl.InitialCharges > cl.Cap) e.Add($"地点 {l.Id} 初始清理次数须在0到上限之间");
            }
            foreach (var kv in c.LootTables)
            {
                var t = kv.Value;
                if (string.IsNullOrEmpty(t.Version)) e.Add($"掉落表 {kv.Key} 缺少版本");
                if (t.Entries.Count == 0) e.Add($"掉落表 {kv.Key} 没有条目");
                foreach (var en in t.Entries)
                {
                    if (en.Weight < 0) e.Add($"掉落表 {kv.Key} 权重不能为负");
                    if (en.ItemId == null)
                    {
                        if (en.Count != 0) e.Add($"掉落表 {kv.Key} 的空结果不能带数量");
                    }
                    else
                    {
                        if (!items.Contains(en.ItemId)) e.Add($"掉落表 {kv.Key} 引用了不存在的物品 {en.ItemId}");
                        if (en.Count != 1) e.Add($"掉落表 {kv.Key} 物品 {en.ItemId} 数量须为1");
                    }
                }
                if (t.Entries.Sum(x => x.Weight) != 100) e.Add($"掉落表 {kv.Key} 权重合计须为100");
            }

            // 容器（拖拽与容器案 6.1）
            foreach (var kv in c.Containers)
            {
                var ct = kv.Value;
                if (ct.UnitMl <= 0 || ct.CapacityMl <= 0 || ct.CapacityMl % ct.UnitMl != 0) e.Add($"容器 {kv.Key} 容量须为每份体积的整数倍");
                foreach (var a in ct.Accepts)
                {
                    var it = c.Items.FirstOrDefault(i => i.Id == a);
                    if (it == null) e.Add($"容器 {kv.Key} 可装物品 {a} 不存在");
                    else if (it.UnitVolumeMl != ct.UnitMl) e.Add($"容器 {kv.Key} 可装物品 {a} 的每份体积须为{ct.UnitMl}毫升");
                }
            }
            foreach (var it in c.Items.Where(i => i.ContainerId != null))
                if (!c.Containers.ContainsKey(it.ContainerId!)) e.Add($"物品 {it.Id} 的容器定义 {it.ContainerId} 不存在");
            // B56（S10 文首 Q929）：水壶装／倒／饮按水卡每份体积（100 毫升）计，容量须为整数倍；可装物品须是有每份体积的液体
            foreach (var it in c.Items.Where(i => i.Canteen != null))
            {
                var cn = it.Canteen!;
                if (cn.TransferMl <= 0 || cn.CapacityMl <= 0 || cn.CapacityMl % cn.TransferMl != 0) e.Add($"水壶 {it.Id} 容量须为转移单位的整数倍");
                foreach (var a in cn.Accepts)
                {
                    var w = c.Items.FirstOrDefault(i => i.Id == a);
                    if (w == null || w.UnitVolumeMl == null) e.Add($"水壶 {it.Id} 可装物品 {a} 须是有每份体积的液体");
                    else if (w.UnitVolumeMl != cn.TransferMl) e.Add($"水壶 {it.Id} 可装物品 {a} 的每份体积须为{cn.TransferMl}毫升");
                }
            }
            if (c.SkillPassiveRules.GatherFirstDailyLiquidUnits < 1) e.Add("每日首次采集对水的折算份数须≥1");
            foreach (var o in c.Appraisal?.Offers ?? new List<AppraisalOfferConfig>())
                if (o.Step < 1 || o.Max < o.Min || (o.Max - o.Min) % o.Step != 0) e.Add($"鉴定报价档 {o.Id} 的份数区间须为档距 step 的整数倍");
            foreach (var kv in c.Containers)
            {
                if (kv.Value.FoodSlots < 0) e.Add($"容器 {kv.Key} 食材位不能为负");
                foreach (var f in kv.Value.StoredFoodIds)
                {
                    if (!items.Contains(f)) e.Add($"容器 {kv.Key} 可存放食材 {f} 不存在");
                    else if (kv.Value.Accepts.Contains(f)) e.Add($"容器 {kv.Key} 食材 {f} 不能同时是液体");
                }
                foreach (var f in kv.Value.StoreOnlyFoodIds)
                    if (!kv.Value.StoredFoodIds.Contains(f)) e.Add($"容器 {kv.Key} 只存放食材 {f} 须在可存放白名单内");
            }

            // 火堆加工位与设施进程（设施与烹饪案第 2、5 节）
            var fire = c.Fire;
            if (fire.ProcessingSlots < 1) e.Add("火堆加工位须≥1");
            if (fire.MaxPots < 0 || fire.MaxPots > fire.ProcessingSlots) e.Add("火堆锅数上限须在0到加工位数之间");
            foreach (var f in fire.DirectFoodInputIds)
                if (!items.Contains(f)) e.Add($"火堆直烤食材 {f} 不存在");
            Dup(c.Processes, p => p.Id, "设施进程");
            var potCt = c.Items.Where(i => i.ContainerId != null).Select(i => c.Containers.TryGetValue(i.ContainerId!, out var x) ? x : null)
                .FirstOrDefault(x => x != null);
            foreach (var p in c.Processes)
            {
                if (!p.IsPotRecipe && !items.Contains(p.InputId)) e.Add($"设施进程 {p.Id} 的输入物品 {p.InputId} 不存在");
                if (!items.Contains(p.OutputId)) e.Add($"设施进程 {p.Id} 的输出物品 {p.OutputId} 不存在");
                if (p.HeatMinutes <= 0 || p.HeatMinutes % tick != 0) e.Add($"设施进程 {p.Id} 受热分钟须为{tick}的正倍数");
                if (p.Target != ProcessTargets.PotLiquidBatch && p.Target != ProcessTargets.SingleFood && p.Target != ProcessTargets.FireSlotBatch && p.Target != ProcessTargets.PotRecipe) e.Add($"设施进程 {p.Id} 目标类型未知");
                if (p.InputCount < 1 || p.OutputCount < 1) e.Add($"设施进程 {p.Id} 每批投入与产出份数须≥1");
                if (p.RequiredOwner != ProcessOwners.FireSlot && p.RequiredOwner != ProcessOwners.PotInFire) e.Add($"设施进程 {p.Id} 位置要求未知");
                if (p.WaterCostMl < 0) e.Add($"设施进程 {p.Id} 耗水不能为负");
                if (p.IsPotRecipe)
                {
                    // B16 复合锅食谱：主食材份数合计不超过锅食材位、辅料与主食材都存在、耗水为整份、对应 kind=pot 配方存在
                    if (p.RequiredOwner != ProcessOwners.PotInFire) e.Add($"设施进程 {p.Id} 锅食谱须在火堆里的锅中");
                    if (p.FoodInputs.Count == 0) e.Add($"设施进程 {p.Id} 锅食谱须有主食材");
                    foreach (var k in p.FoodInputs.Keys.Concat(p.AuxInputs.Keys)) if (!items.Contains(k)) e.Add($"设施进程 {p.Id} 的食材 {k} 不存在");
                    if (potCt != null && p.FoodInputs.Values.Sum() > potCt.FoodSlots) e.Add($"设施进程 {p.Id} 主食材超过锅食材位");
                    if (potCt != null && p.WaterCostMl % potCt.UnitMl != 0) e.Add($"设施进程 {p.Id} 耗水须为每份体积的整数倍");
                    if (potCt != null && p.OutputCount > potCt.FoodSlots) e.Add($"设施进程 {p.Id} 成品份数超过锅食材位");
                    if (p.RecipeId == null || !c.Recipes.Any(r => r.Id == p.RecipeId && r.IsPot)) e.Add($"设施进程 {p.Id} 的锅食谱配方 {p.RecipeId} 不存在");
                }
                else if (p.IsSlotBatch)
                {
                    // Q111 火堆煅烧：占火堆一个加工位的整批非食物加工；投料走显式入口，不能与直烤白名单（拖入加工位）混用
                    if (p.RequiredOwner != ProcessOwners.FireSlot) e.Add($"设施进程 {p.Id} 整批加工须在火堆加工位");
                    if (fire.DirectFoodInputIds.Contains(p.InputId)) e.Add($"设施进程 {p.Id} 整批加工的原料不能同时是直烤食材");
                    if (c.Items.FirstOrDefault(i => i.Id == p.InputId) is ItemConfig ic && ic.StackMax < p.InputCount) e.Add($"设施进程 {p.Id} 每批原料超过堆叠上限");
                    if (c.Items.FirstOrDefault(i => i.Id == p.OutputId) is ItemConfig oc && oc.StackMax < p.OutputCount) e.Add($"设施进程 {p.Id} 每批产物超过堆叠上限");
                }
                else if (p.IsPotBatch)
                {
                    if (potCt == null || !potCt.Accepts.Contains(p.InputId) || !potCt.Accepts.Contains(p.OutputId))
                        e.Add($"设施进程 {p.Id} 的锅内输入输出须是容器可装物品");
                    // B56（S10 Q929 补问 A）：单纯烧水可处理量为每份体积的整数倍、至锅容量
                    else if (p.AllowedBatchMl.Any(ml => ml <= 0 || ml % potCt.UnitMl != 0 || ml > potCt.CapacityMl))
                        e.Add($"设施进程 {p.Id} 可处理水量须为每份体积的正整数倍且不超过容量");
                }
                else if (p.InPot)
                {
                    if (potCt == null || !potCt.StoredFoodIds.Contains(p.InputId) || !potCt.StoredFoodIds.Contains(p.OutputId))
                        e.Add($"设施进程 {p.Id} 的食材须在锅白名单内");
                    if (p.RequiredLiquid != null && (potCt == null || !potCt.Accepts.Contains(p.RequiredLiquid)))
                        e.Add($"设施进程 {p.Id} 所需液体须是容器可装物品");
                    if (p.WaterCostMl > 0 && potCt != null && p.WaterCostMl % potCt.UnitMl != 0)
                        e.Add($"设施进程 {p.Id} 耗水须为每份体积的整数倍");
                }
                else if (!fire.DirectFoodInputIds.Contains(p.InputId))
                    e.Add($"设施进程 {p.Id} 的直烤食材须在火堆直烤白名单内");
            }

            ValidateCombat(c, e, items, locs);
            return e;
        }

        /// <summary>公式形状（数字换成 #）。策划改了公式结构时这里报错，提醒同步改代码。</summary>
        public static readonly IReadOnlyDictionary<string, string> FormulaShapes = new Dictionary<string, string>
        {
            ["skillGrowth.damageFactor"] = "#+#*L",
            ["skillGrowth.accuracyRating"] = "weaponBase+#*L",
            ["skillGrowth.energyCost"] = "baseEnergy/(#+#*L)",
            ["skillGrowth.medicalHeal"] = "#*(#+#*L)",
            ["crafting.workFactor"] = "#/(#+#*L)",
            ["combatMath.critRating"] = "baseCritRating+#*L",
            ["combatMath.critProbability"] = "critRating/(critRating+#)",
            ["combatMath.initiative"] = "max(#,base+gear+status-[E<#]-[S<#])",
            ["combatMath.guardAppliedAfterArmor"] = "damage*#",
            ["skills.nextLevelXpFormula"] = "#*(L+#)",
            ["xp.craft"] = "clamp(ceil(originalBaseMinutes/#),#,#)",
            ["panic.initial"] = "(#-morale)/#",
            ["panic.directDamageGain"] = "actualDamage*#",
            ["panic.postBattleMoraleLoss"] = "min(#,panic/#)",
            ["retreat.chance"] = "sigmoid((playerEffectiveSpeed-maxEnemyEffectiveSpeed)/#+#)*panicFactor*lowEnergyFactor",
            ["infection.exposureProbability"] = "#+#*(#-immunity/#)",
            ["infection.bandage.loadReduction"] = "#*(#+#*medicineLevel)",
        };

        private static void Shape(List<string> e, string key, string? formula)
        {
            if (Formula.Shape(formula) != FormulaShapes[key]) e.Add($"公式 {key} 的结构变了（{formula}），需要同步修改内核");
        }

        /// <summary>人物与战斗 v0.6 各段的引用与范围校验（Newtonsoft 会静默丢弃未映射字段，这里兜底检查关键段非空）。</summary>
        private static void ValidateCombat(GameConfig c, List<string> e, HashSet<string> items, HashSet<string> locs)
        {
            var tick = c.Time.TickMinutes;
            if (!c.CombatEnabled) return;
            if (c.StateScale.HealthMax <= 0 || c.StateScale.EnergyMax <= 0) e.Add("健康与体力上限须为正");
            if (c.InitialStats.Health > c.StateScale.HealthMax || c.InitialStats.Energy > c.StateScale.EnergyMax) e.Add("初始健康/体力不能超过上限");
            if (c.Weapons.Count == 0) e.Add("战斗已启用但缺少 weapons");
            if (c.Skills.Count == 0) e.Add("战斗已启用但缺少 skills");
            if (c.Enemies.Count == 0) e.Add("战斗已启用但缺少 enemies");
            if (c.CombatActions.Count == 0) e.Add("战斗已启用但缺少 combatActions");
            var skills = new HashSet<string>(c.Skills.Select(x => x.Id));
            var enemies = c.Enemies.GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());
            Dup(c.Skills, x => x.Id, "技能", e);
            // A06 §1/§4、验收 SK01/RG01：每门恰好 1/3/5/7/10 五个专属节点，等级上限 10
            if (c.SkillNodes.Count > 0)
            {
                Dup(c.SkillNodes, x => x.Id, "技能节点", e);
                foreach (var n in c.SkillNodes.Where(n => !skills.Contains(n.SkillId))) e.Add($"技能节点 {n.Id} 的门类 {n.SkillId} 不存在");
                foreach (var sk in c.Skills.Where(x => !x.TrackOnly))
                {
                    var lv = c.SkillNodes.Where(n => n.SkillId == sk.Id).Select(n => n.Level).OrderBy(x => x).ToList();
                    if (!lv.SequenceEqual(new[] { 1, 3, 5, 7, 10 })) e.Add($"技能 {sk.Id} 须恰好有 1/3/5/7/10 级五个节点（现有 {string.Join("/", lv)}）");
                }
                foreach (var n in c.SkillNodes.Where(n => n.IsSurvival && n.Kind != "survival")) e.Add($"技能节点 {n.Id} 类型无效");
                // B7（A06 §2、SK01）：每个战斗/医疗节点恰好一条执行口径，物品与状态有效
                if (c.SkillExec.Count > 0)
                {
                    Dup(c.SkillExec, x => x.Id, "技能执行", e);
                    var execIds = new HashSet<string>(c.SkillExec.Select(x => x.Id));
                    foreach (var n in c.SkillNodes.Where(n => !n.IsSurvival && !execIds.Contains(n.Id))) e.Add($"战斗技能 {n.Id} 缺少执行口径（skillExec）");
                    foreach (var x in c.SkillExec)
                    {
                        var node = c.SkillNodes.FirstOrDefault(n => n.Id == x.Id);
                        if (node == null || node.IsSurvival) e.Add($"技能执行 {x.Id} 不是战斗/医疗技能节点");
                        if (!new[] { "attack", "guard", "buff", "ally", "medical", "reload" }.Contains(x.Type)) e.Add($"技能执行 {x.Id} 的类型 {x.Type} 无效");
                        if (!new[] { "single", "suffix", "pair", "self", "ally" }.Contains(x.TargetMode)) e.Add($"技能执行 {x.Id} 的目标方式 {x.TargetMode} 无效");
                        if (x.Hits < 1) e.Add($"技能执行 {x.Id} 的段数须≥1");
                        foreach (var kv in x.Items) if (!items.Contains(kv.Key) || kv.Value <= 0) e.Add($"技能执行 {x.Id} 的物品 {kv.Key} 无效");
                        foreach (var fx in x.Effects)
                            if (!new[] { "stagger", "slow", "weak", "mark", "armor_break", "knockback", "cancel_charge", "bleed" }.Contains(fx.Status)) e.Add($"技能执行 {x.Id} 的状态 {fx.Status} 无效");
                        foreach (var w in x.AreaWeapons) if (c.Weapons.All(v => v.Id != w)) e.Add($"技能执行 {x.Id} 的武器 {w} 不存在");
                    }
                }
            }
            foreach (var sk in c.Skills.Where(x => x.LevelCap is int cap && cap < x.InitialLevel)) e.Add($"技能 {sk.Id} 的初始等级超过上限");
            Dup(c.Weapons, x => x.Id, "武器", e);
            Dup(c.Enemies, x => x.Id, "敌人", e);
            Dup(c.CombatActions, x => x.Id, "战斗动作", e);

            foreach (var it in c.Items.Where(i => i.DurabilityMaxRange != null))
            {
                var r = it.DurabilityMaxRange!;
                if (r.Length != 2 || r[0] <= 0 || r[1] < r[0]) e.Add($"物品 {it.Id} 最大耐久区间无效");
            }
            foreach (var w in c.Weapons)
            {
                if (!w.IsFists && !items.Contains(w.Id)) e.Add($"武器 {w.Id} 没有对应物品");
                // 盾、指挥器具的熟练度在 B5（十五门），B4 不能攻击，允许留空（开发假设 H2）
                if (!skills.Contains(w.SkillId) && !(w.SkillId == "" && !w.CanAttack)) e.Add($"武器 {w.Id} 的技能 {w.SkillId} 不存在");
                if (w.AmmoId != null && !items.Contains(w.AmmoId)) e.Add($"武器 {w.Id} 的弹药 {w.AmmoId} 不存在");
                if (w.DamageMin < 0 || w.DamageMax < w.DamageMin) e.Add($"武器 {w.Id} 伤害区间无效");
                if (w.AccuracyRating <= 0 && w.CanAttack) e.Add($"武器 {w.Id} 命中能力须为正");   // 指挥/医疗器具命中 0（A05 §1，不可直接攻击）
                if (w.IsFists && w.WeaponKind != null) e.Add("拳不占武器槽，不能有 weaponKind");
                if (!w.IsFists && !State.WeaponKinds.IsValid(w.WeaponKind)) e.Add($"武器 {w.Id} 的 weaponKind {w.WeaponKind ?? "（缺）"} 不是九种武器类型之一");
                if (!w.IsFists)
                {
                    var it = c.Items.FirstOrDefault(i => i.Id == w.Id);
                    if (it != null && !(it.DurabilityMaxRange ?? new double[0]).SequenceEqual(w.DurabilityMaxRange ?? new double[0]))
                        e.Add($"武器 {w.Id} 的最大耐久区间与物品不一致");
                    if (it != null && it.WeightGrams != w.WeightGrams) e.Add($"武器 {w.Id} 的重量与物品不一致");
                }
            }
            ValidateEquipment(c, e, items);
            ValidateExposure(c, e);
            foreach (var a in c.CombatActions)
            {
                foreach (var sk in a.Skills) if (!skills.Contains(sk)) e.Add($"战斗动作 {a.Id} 的技能 {sk} 不存在");
                if (a.ItemId != null && !items.Contains(a.ItemId)) e.Add($"战斗动作 {a.Id} 的物品 {a.ItemId} 不存在");
                if (a.WeaponId != null && c.Weapons.All(w => w.Id != a.WeaponId)) e.Add($"战斗动作 {a.Id} 的武器 {a.WeaponId} 不存在");
                // 切换武器页 0AP（A10 §4.2、A05 §5，B3 H6）；其余动作至少 1AP
                if ((a.ApCost == 0 && a.Id != "switch_weapon") || a.ApCost > c.Scope.ApCap) e.Add($"战斗动作 {a.Id} 的行动点无效");
            }
            foreach (var en in c.Enemies)
            {
                if (en.Hp <= 0 || en.Dodge <= 0 || en.AttackRating <= 0) e.Add($"敌人 {en.Id} 的健康、闪避与攻击能力须为正");
                if (!c.WorldEnemies.RarityWeights.ContainsKey(en.Rarity)) e.Add($"敌人 {en.Id} 的稀有层级 {en.Rarity} 不在刷新权重里");
                // B7（A09 §1、R03 敌方资源接口）：AP 普通3/精英4、己位/目标位 1—4、意图循环非空、附加掉落物品存在
                if (en.Ap != (en.Elite ? 4 : 3)) e.Add($"敌人 {en.Id} 的行动点须为普通3/精英4");
                bool Slots(string? t) => !string.IsNullOrEmpty(t) && t!.All(ch => ch >= '1' && ch <= '4');
                if (!Slots(en.OwnSlots) || !Slots(en.TargetSlots)) e.Add($"敌人 {en.Id} 的己位/目标位无效");
                if (en.Intents.Cycle.Count == 0) e.Add($"敌人 {en.Id} 缺少意图循环");
                var kinds = new[] { "attack", "bite", "charge", "charge_prepare", "guard", "howl", "protect", "signal", "buff", "sweep", "spit", "pull", "shoot", "reload", "rally", "mark" };
                foreach (var st in en.Intents.Opening.Concat(en.Intents.Cycle))
                {
                    if (!kinds.Contains(st.Kind)) e.Add($"敌人 {en.Id} 的意图 {st.Kind} 无效");
                    // B20：鼓动的下一击倍率须 >1；标记须写选人规则；“打被标记者”的步骤前面须有标记步骤
                    if (st.Kind == "rally" && st.NextHitFactor <= 1) e.Add($"敌人 {en.Id} 的鼓动倍率须大于 1");
                    if (st.Kind == "mark" && st.MarkRule is not ("random" or "rearmost")) e.Add($"敌人 {en.Id} 的标记规则无效");
                    if (st.TargetMarked && !en.Intents.Opening.Concat(en.Intents.Cycle).Any(x => x.Kind == "mark")) e.Add($"敌人 {en.Id} 打标记目标却没有标记意图");
                    if ((st.OwnSlots != null && !Slots(st.OwnSlots)) || (st.TargetSlots != null && !Slots(st.TargetSlots))) e.Add($"敌人 {en.Id} 的意图站位无效");
                }
                if (en.ControlResist < 0 || en.ControlResist > 100) e.Add($"敌人 {en.Id} 的控制抗性须在 0—100");
                if (en.ExtraDrop != null && (!items.Contains(en.ExtraDrop.ItemId) || en.ExtraDrop.Count <= 0 || en.ExtraDrop.Chance <= 0 || en.ExtraDrop.Chance > 1))
                    e.Add($"敌人 {en.Id} 的附加掉落无效");
            }
            if (c.Scope.BasePlayerDodge <= 0) e.Add("玩家闪避能力须为正");
            if (c.ActorBaseDefense.Profile("p0") is ActorDefenseProfileConfig p0
                && (p0.ControlResist != c.Scope.BasePlayerControlResist || p0.Evasion != c.Scope.BasePlayerDodge || p0.BaseArmor != c.Scope.BasePlayerArmor || p0.BaseSpeed != c.Scope.BasePlayerSpeed))
                e.Add("主角基础防御档（actorBaseDefense p0）与 scope 的主角基准不一致");
            var cap = c.Scope.Capacity;
            if (cap.NewGame < 1 || cap.Max > c.Scope.Slots.Count || cap.NewGame > cap.Max) e.Add("队伍容量（scope.capacity）新局值或上限无效");
            foreach (var u in cap.Unlocks)
                if (u.Capacity <= cap.NewGame || u.Capacity > cap.Max || (u.AllOf.Count == 0 && u.AnyOf.Count == 0)) e.Add($"队伍容量解锁档 C{u.Capacity} 无效");
            // B8（A11 §6/§7）：六名命名队友两件武器 ID 存在、kind 不同；技能 ID 合法；护送员借用武器存在
            var skillIds = new HashSet<string>(c.Skills.Select(k => k.Id));
            var weaponKinds = c.Weapons.ToDictionary(w => w.Id, w => w.WeaponKind);
            foreach (var n in c.Party.NamedCompanions)
            {
                if (!weaponKinds.ContainsKey(n.Weapon1) || !weaponKinds.ContainsKey(n.Weapon2)) e.Add($"队友 {n.ActorId} 的初始武器不存在");
                else if (weaponKinds[n.Weapon1] == weaponKinds[n.Weapon2]) e.Add($"队友 {n.ActorId} 的两件初始武器类型相同");
                foreach (var kv in n.Skills)
                    if (!skillIds.Contains(kv.Key) || kv.Value < 1 || kv.Value > 10) e.Add($"队友 {n.ActorId} 的初始技能 {kv.Key}{kv.Value} 无效");
                if (c.ActorBaseDefense.Profile(n.ActorId) == null) e.Add($"队友 {n.ActorId} 缺少人物基础防御档");
            }
            if (c.Party.NamedCompanions.Count > 0 && !weaponKinds.ContainsKey(c.Party.EscortTemplate.LoanWeapon)) e.Add("护送员借用武器不存在");
            if (c.Party.NamedCompanions.Count > 0 && !locs.Contains(c.Party.HubStandIn)) e.Add($"营区替身地点 {c.Party.HubStandIn} 不存在");
            if (c.Party.NamedCompanions.Count > 0 && !locs.Contains(c.Party.ShelterStandIn)) e.Add($"收容所替身地点 {c.Party.ShelterStandIn} 不存在");
            if (c.Scope.ApByTier.Count == 0 || c.Scope.ApByTier.Any(x => x <= 0 || x > c.Scope.ApCap)) e.Add("战术训练阶位的行动点（scope.apByTier）无效");

            var we = c.WorldEnemies;
            foreach (var k in we.LocalCaps.Keys) if (!locs.Contains(k)) e.Add($"世界敌人上限引用了不存在的地点 {k}");
            foreach (var kv in we.Initial)
            {
                if (!locs.Contains(kv.Key)) e.Add($"世界敌人初始分布引用了不存在的地点 {kv.Key}");
                foreach (var id in kv.Value) if (!enemies.ContainsKey(id)) e.Add($"世界敌人初始分布引用了不存在的敌人 {id}");
                if (kv.Value.Count > we.CapOf(kv.Key)) e.Add($"{kv.Key} 的初始敌人超过本地上限");
            }
            if (we.Initial.Values.Sum(v => v.Count) > we.GlobalCap) e.Add("初始世界敌人超过全局上限");
            foreach (var kv in we.Pools)
            {
                if (!locs.Contains(kv.Key)) e.Add($"刷新池引用了不存在的地点 {kv.Key}");
                foreach (var tier in kv.Value)
                {
                    if (!we.RarityWeights.ContainsKey(tier.Key)) e.Add($"刷新池 {kv.Key} 的层级 {tier.Key} 未知");
                    foreach (var w in tier.Value)
                    {
                        if (!enemies.TryGetValue(w.EnemyId, out var en)) e.Add($"刷新池 {kv.Key} 引用了不存在的敌人 {w.EnemyId}");
                        else if (en.Rarity != tier.Key) e.Add($"刷新池 {kv.Key} 的 {w.EnemyId} 不属于 {tier.Key} 层");
                        if (w.Weight <= 0) e.Add($"刷新池 {kv.Key} 的权重须为正");
                    }
                }
            }
            if (we.SpawnCheckIntervalMinutes <= 0 || we.SpawnCheckIntervalMinutes % tick != 0) e.Add($"刷新检查间隔须为{tick}的正倍数");
            if (we.PatrolCheckIntervalMinutes <= 0 || we.PatrolCheckIntervalMinutes % tick != 0) e.Add($"巡游检查间隔须为{tick}的正倍数");
            foreach (var sl in c.Encounters.SafeLocations) if (!locs.Contains(sl)) e.Add($"安全地点 {sl} 不存在");
            // B41b：接近时间候选与同卡撤退保护（R05 Q416）
            if (c.Encounters.ApproachMinutes.Count == 0 || c.Encounters.ApproachMinutes.Any(m => m <= 0 || m % tick != 0)) e.Add($"敌踪接近时间候选须非空且都是{tick}的正倍数");
            if (c.Encounters.CardRetreatGuardMinutes <= 0 || c.Encounters.CardRetreatGuardMinutes % tick != 0) e.Add($"敌踪撤退保护时长须为{tick}的正倍数");
            // B41c：潜行判定、练习与躲避隐藏（R05 Q342 定稿）
            var stl = c.Encounters.Stealth;
            if (stl.CheckMinutes <= 0 || stl.CheckMinutes % tick != 0) e.Add($"潜行判定时长须为{tick}的正倍数");
            if (stl.PracticeMinutes <= 0 || stl.PracticeMinutes % tick != 0) e.Add($"练习潜行时长须为{tick}的正倍数");
            if (stl.SneakMin > stl.SneakMax || stl.EvadeMin > stl.EvadeMax || stl.SneakMin < 0 || stl.EvadeMax > 100) e.Add("潜行／躲避成功率上下限无效");
            if (stl.XpSuccess < 0 || stl.XpFail < 0 || stl.PracticeXp < 0) e.Add("潜行经验不能为负");
            if (stl.HideStepMinutes <= 0 || stl.HideStepMinutes % tick != 0 || stl.HideMinMinutes <= 0 || stl.HideMaxMinutes < stl.HideMinMinutes
                || (stl.HideMaxMinutes - stl.HideMinMinutes) % stl.HideStepMinutes != 0 || stl.HideMinMinutes % tick != 0) e.Add("躲避隐藏时长档位无效");
            if (c.Encounters.FirstStrike.SpeedFactor <= 0 || c.Encounters.FirstStrike.DamageFactor <= 0) e.Add("先手倍率须为正");
            if (c.BattleTime.RoundWorldMinutes != tick) e.Add("战斗每回合世界分钟须等于时间段长度");

            foreach (var en in c.ZombieLoot.Entries)
                if (en.ItemId != null && !items.Contains(en.ItemId)) e.Add($"丧尸掉落引用了不存在的物品 {en.ItemId}");
            if (c.ZombieLoot.Entries.Sum(x => x.Weight) != 100) e.Add("丧尸掉落权重合计须为100");
            foreach (var cc in c.AnimalCarcasses)
            {
                if (!enemies.ContainsKey(cc.EnemyId)) e.Add($"尸体配置引用了不存在的敌人 {cc.EnemyId}");
                if (!items.Contains(cc.CarcassItemId)) e.Add($"尸体物品 {cc.CarcassItemId} 不存在");
                foreach (var t in cc.RequiredCarriedTools) if (!items.Contains(t)) e.Add($"处理尸体工具 {t} 不存在");
                foreach (var o in cc.Outputs.Keys) if (!items.Contains(o)) e.Add($"处理尸体产物 {o} 不存在");
                if (cc.ButcherBaseMinutes <= 0 || cc.ButcherBaseMinutes % tick != 0) e.Add($"处理尸体时长须为{tick}的正倍数");
            }
            foreach (var rc in c.Recipes)
            {
                foreach (var k in rc.MinSkills.Keys) if (!skills.Contains(k)) e.Add($"配方 {rc.Id} 的技能门槛 {k} 不存在");
                if (rc.Knowledge != null && c.Knowledge.All(k => k.Id != rc.Knowledge)) e.Add($"配方 {rc.Id} 需要的知识 {rc.Knowledge} 不存在");
                if (rc.IsRepair && !rc.TargetInstanceRequired) e.Add($"维护配方 {rc.Id} 须指定目标实例");
                if (rc.Station != "hand" && !rc.IsPot && c.Workshops.Stations.All(x => x.Id != rc.Station)) e.Add($"配方 {rc.Id} 的工坊 {rc.Station} 不存在");
                foreach (var k in rc.Fuel.Keys) if (!items.Contains(k)) e.Add($"配方 {rc.Id} 的燃料 {k} 不存在");
                if (rc.XpSkill != null && !skills.Contains(rc.XpSkill)) e.Add($"配方 {rc.Id} 的经验门类 {rc.XpSkill} 不存在");
                if (rc.Mode != null && rc.Mode != RecipeConfig.ModeActive && !rc.IsFixedWait && !rc.IsPassive) e.Add($"配方 {rc.Id} 的模式 {rc.Mode} 未知");
                if (rc.IsPot && !c.Processes.Any(p => p.IsPotRecipe && p.RecipeId == rc.Id)) e.Add($"锅食谱 {rc.Id} 没有对应的锅进程");
                // B22c（Q170）：晾制配方须在有处理位的工坊、单一产物、分钟为段长正倍数
                if (rc.IsDrying && (c.Workshops.Stations.FirstOrDefault(x => x.Id == rc.Station)?.Slots ?? 0) <= 0) e.Add($"晾制配方 {rc.Id} 的工坊 {rc.Station} 没有处理位");
                if (rc.IsDrying && (rc.Outputs.Count != 1 || rc.BaseMinutes <= 0 || rc.BaseMinutes % tick != 0)) e.Add($"晾制配方 {rc.Id} 须单一产物、时长为{tick}的正倍数");
                foreach (var k in rc.Inputs.Keys) if (!items.Contains(k)) e.Add($"配方 {rc.Id} 的原料 {k} 不存在");
            }
            foreach (var st in c.Workshops.Stations)
                if (st.BuildRecipe != null && c.Recipes.All(r => r.Id != st.BuildRecipe)) e.Add($"工坊 {st.Id} 的建造配方 {st.BuildRecipe} 不存在");
            // B14b（Q141）：公共工坊站的工坊类型与地点必须存在，同一地点同类站只有一个
            foreach (var ps in c.City.PublicStations)
            {
                if (ps.StationId == "hand" || c.Workshops.Stations.All(x => x.Id != ps.StationId)) e.Add($"公共站 {ps.Id} 的工坊 {ps.StationId} 不存在");
                if (c.Locations.All(l => l.Id != ps.LocationId)) e.Add($"公共站 {ps.Id} 的地点 {ps.LocationId} 不存在");
            }
            if (c.City.PublicStations.GroupBy(p => (p.LocationId, p.StationId)).Any(g => g.Count() > 1)) e.Add("同一地点同类公共站重复");
            // B15：任务的地点、对白组、工作服务与工时（5 分钟段）
            var dialogueEvents = new HashSet<string>(c.Story.Dialogues.Select(d => d.Event));
            foreach (var q in c.Quests.List)
            {
                if (c.Locations.All(l => l.Id != q.LocationId)) e.Add($"任务 {q.Id} 的地点 {q.LocationId} 不存在");
                foreach (var d in new[] { q.OfferDialogue, q.WorkDialogue, q.TurninDialogue, q.RepeatDialogue, q.CompleteDialogue, q.HubTurninDialogue, q.NoteDialogue })
                    if (!string.IsNullOrEmpty(d) && !dialogueEvents.Contains(d!)) e.Add($"任务 {q.Id} 的对白组 {d} 没有台词");
                foreach (var sv in q.WorkServiceIds) if (c.City.Services.All(x => x.Id != sv)) e.Add($"任务 {q.Id} 的工作服务 {sv} 不存在");
                if (q.WorkMinutes < 0 || q.WorkMinutes % 5 != 0) e.Add($"任务 {q.Id} 的工时须为 5 分钟的整数倍");
                if (q.RecordFacts.Count > 0 && (q.Accept != "talk" || q.WorkMinutes != 0 || string.IsNullOrEmpty(q.StepTurnin)))
                    e.Add($"任务 {q.Id} 记录类任务须交谈接取、0 分钟回报并有回报步骤");
            }
            // B27（Q219、Q251）：十句线索齐全，类别映射与优先顺序只用这十类，按 ID 定类别的物品存在
            var hintCats = c.SourceHints.Hints.Keys.ToHashSet();
            if (hintCats.Count > 0)
            {
                if (!hintCats.SetEquals(c.SourceHints.Priority)) e.Add("来源线索的优先顺序与线索类别不一致");
                if (!hintCats.Contains("fallback")) e.Add("来源线索缺少 fallback");
                foreach (var kv in c.SourceHints.Hints) if (string.IsNullOrEmpty(kv.Value)) e.Add($"来源线索 {kv.Key} 没有原句");
                foreach (var kv in c.SourceHints.Kinds) if (!hintCats.Contains(kv.Value)) e.Add($"物品类别 {kv.Key} 映射到不存在的线索 {kv.Value}");
                foreach (var kv in c.SourceHints.Items)
                {
                    if (!items.Contains(kv.Key)) e.Add($"来源线索物品 {kv.Key} 不存在");
                    if (!hintCats.Contains(kv.Value)) e.Add($"物品 {kv.Key} 映射到不存在的线索 {kv.Value}");
                }
            }
            // B27（Q216）：旧档专用的五张蓝图须存在，且不再是登记默认知识
            foreach (var k in c.City.Registration.LegacyKnowledge)
                if (c.Knowledge.FirstOrDefault(x => x.Id == k) is not KnowledgeConfig kc) e.Add($"旧登记知识 {k} 不存在");
                else if (kc.GrantedByFacts.Contains(c.City.Registration.RegisteredFact)) e.Add($"旧登记知识 {k} 不应再由 {c.City.Registration.RegisteredFact} 授予");
            // B23：可选地牢知识包（A11 §3）
            foreach (var p in c.ExpansionQuests.Packs)
            {
                foreach (var k in p.Knowledge)
                    if (c.Knowledge.FirstOrDefault(x => x.Id == k) is not KnowledgeConfig kc) e.Add($"知识包 {p.Id} 的知识 {k} 不存在");
                    else if (!kc.GrantedByFacts.Contains("claim:" + p.ClaimResourceId) || !kc.GrantedByFacts.Contains(p.CopyFact)) e.Add($"知识 {k} 缺少知识包 {p.Id} 的授予事实");
                if (c.Resources.FirstOrDefault(r => r.NodeId == p.ClaimResourceId) is not ResourceConfig pr || !pr.IsRecord) e.Add($"知识包 {p.Id} 的核心记录 {p.ClaimResourceId} 不存在");
                if (c.Quests.List.All(q => q.Id != p.QuestId)) e.Add($"知识包 {p.Id} 的任务 {p.QuestId} 不存在");
                if (c.Locations.All(l => l.Id != p.CopyLocationId) || c.City.Npcs.All(n => n.NpcId != p.CopyNpcId || n.LocationId != p.CopyLocationId)) e.Add($"知识包 {p.Id} 的抄录地点/岗位无效");
                if (p.CopyMinutes <= 0 || p.CopyMinutes % 5 != 0 || string.IsNullOrEmpty(p.CopyFact) || string.IsNullOrEmpty(p.CopyServiceId)) e.Add($"知识包 {p.Id} 的抄录工时/事实/服务无效");
            }
            foreach (var t in c.Scope.Training.Tiers)
            {
                foreach (var k in t.Inputs.Keys) if (!items.Contains(k)) e.Add($"战术训练阶位{t.Tier} 的材料 {k} 不存在");
                if (t.Tier <= 0 || t.Tier >= c.Scope.ApByTier.Count || t.Minutes <= 0 || t.Minutes % 5 != 0) e.Add($"战术训练阶位{t.Tier} 无效");
            }
            foreach (var r in c.Resources)
            {
                if (r.IndependentRare != null && !items.Contains(r.IndependentRare.ItemId)) e.Add($"资源点 {r.NodeId} 稀有附带物不存在");
                if (r.ExclusiveLoot != null)
                {
                    foreach (var x in r.ExclusiveLoot) if (!items.Contains(x.ItemId)) e.Add($"资源点 {r.NodeId} 互斥抽取物品 {x.ItemId} 不存在");
                    if (r.ExclusiveLoot.Sum(x => x.Weight) != 100) e.Add($"资源点 {r.NodeId} 互斥抽取权重合计须为100");
                }
            }
            foreach (var k in c.DevKit.Items.Keys) if (!items.Contains(k)) e.Add($"开发测试箱物品 {k} 不存在");
            // v1.0 P02：金属锅没有耐久，只校验打火器
            if (!c.Durability.Tools.ContainsKey("lighter")) e.Add("缺少 lighter 的耐久配置");
            foreach (var it in c.Items.Where(i => i.ContainerId != null && i.HasDurability))
                e.Add($"容器 {it.Id} 不应有耐久（P02 锅无耐久）");
            foreach (var en in c.Enemies)
            {
                if (en.FearChance < 0 || en.FearChance > 1) e.Add($"敌人 {en.Id} 基础惊吓概率须在0—1");
                if (en.FearValue < 0) e.Add($"敌人 {en.Id} 惊吓值不能为负");
            }
            // B41a（R05 Q423）：每个敌种四列警惕都在 1–10；固定战成员≥3、守卫本体≥5、可选强敌≥6；缺种或越界是配置错误
            foreach (var en in c.Enemies)
            {
                if (en.Vigilance is not EnemyVigilanceConfig vg) { e.Add($"敌人 {en.Id} 缺少警惕等级"); continue; }
                foreach (var (label, v, floor) in new[] { ("普通常驻", vg.Resident, 1), ("固定战成员", vg.FixedMember, 3), ("守卫本体", vg.GuardianBody, 5), ("可选强敌", vg.OptionalElite, 6) })
                {
                    if (v < 1 || v > 10) e.Add($"敌人 {en.Id} 的{label}警惕等级须在 1—10");
                    else if (v < floor) e.Add($"敌人 {en.Id} 的{label}警惕等级不能低于 {floor}");
                }
            }
            foreach (var k in we.RarityOpenAbsoluteMinute.Keys)
                if (!we.RarityWeights.ContainsKey(k)) e.Add($"开放时间的层级 {k} 未知");
            var sub = c.ActiveSubstance;
            if (!string.IsNullOrEmpty(sub.ItemId) && !items.Contains(sub.ItemId)) e.Add($"活性物质 {sub.ItemId} 不存在");
            if (sub.NormalDrop.ChancePerEnemy < 0 || sub.NormalDrop.ChancePerEnemy > 1) e.Add("活性物质普通掉率须在0—1");
            if (sub.Fusion.Minutes < 0 || sub.Fusion.Minutes % tick != 0) e.Add($"吞噬融合时长须为{tick}的倍数");
            if (!string.IsNullOrEmpty(sub.Fusion.RateKey) && !c.HourlyRates.ContainsKey(sub.Fusion.RateKey)) e.Add($"吞噬融合速率类别 {sub.Fusion.RateKey} 不存在");
            var tb = c.Story.TutorialBattle;
            if (!string.IsNullOrEmpty(tb.EnemyId) && !enemies.ContainsKey(tb.EnemyId)) e.Add($"首战敌人 {tb.EnemyId} 不存在");
            if (!string.IsNullOrEmpty(tb.LocationId) && !locs.Contains(tb.LocationId)) e.Add($"首战地点 {tb.LocationId} 不存在");
            if (!string.IsNullOrEmpty(tb.EnemyId) && (tb.Vigilance < 1 || tb.Vigilance > 10)) e.Add("首战敌人的警惕等级须在 1—10");
            Dup(c.Story.Dialogues, d => d.Id, "对白", e);
            if (c.Infection.ProgressPerHour.Count == 0) e.Add("缺少病毒进展速率");

            Shape(e, "skillGrowth.damageFactor", c.SkillGrowth.DamageFactor);
            Shape(e, "skillGrowth.accuracyRating", c.SkillGrowth.AccuracyRating);
            Shape(e, "skillGrowth.energyCost", c.SkillGrowth.EnergyCost);
            Shape(e, "skillGrowth.medicalHeal", c.SkillGrowth.MedicalHeal);
            Shape(e, "crafting.workFactor", c.Crafting.WorkFactor);
            Shape(e, "combatMath.critRating", c.CombatMath.CritRating);
            Shape(e, "combatMath.critProbability", c.CombatMath.CritProbability);
            Shape(e, "combatMath.initiative", c.CombatMath.Initiative);
            Shape(e, "combatMath.guardAppliedAfterArmor", c.CombatMath.GuardAppliedAfterArmor);
            foreach (var sk in c.Skills) Shape(e, "skills.nextLevelXpFormula", sk.NextLevelXpFormula);
            Shape(e, "xp.craft", c.Xp.Craft);
            Shape(e, "panic.initial", c.Panic.Initial);
            Shape(e, "panic.directDamageGain", c.Panic.DirectDamageGain);
            Shape(e, "panic.postBattleMoraleLoss", c.Panic.PostBattleMoraleLoss);
            Shape(e, "retreat.chance", c.Retreat.Chance);
            Shape(e, "infection.exposureProbability", c.Infection.ExposureProbability);
            Shape(e, "infection.bandage.loadReduction", c.Infection.Bandage.LoadReduction);
        }

        /// <summary>B4 装备静态表（A05 §1、§2、§4、§5）：装备槽、武器/防具与物品一致、词条兼容池、品质概率与拆解产出。</summary>
        private static void ValidateEquipment(GameConfig c, List<string> e, HashSet<string> items)
        {
            Dup(c.Gear, x => x.Id, "装备", e);
            Dup(c.Affixes, x => x.Id, "词条", e);
            var weapons = c.Weapons.Where(w => !w.IsFists).ToDictionary(w => w.Id);
            var gear = c.Gear.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First());
            var eq = c.Equipment;
            foreach (var it in c.Items.Where(i => i.EquipSlot != null))
            {
                if (Array.IndexOf(ItemConfig.EquipSlotKinds, it.EquipSlot) < 0) { e.Add($"物品 {it.Id} 的装备槽 {it.EquipSlot} 未知"); continue; }
                if (it.IsStackable) e.Add($"装备 {it.Id} 不能堆叠");
                if (it.EquipSlot == "weapon")
                {
                    if (!weapons.ContainsKey(it.Id)) e.Add($"物品 {it.Id} 能进武器槽却没有武器定义");
                }
                else if (!gear.TryGetValue(it.Id, out var g)) e.Add($"物品 {it.Id} 能进{it.EquipSlot}槽却没有装备定义");
                else if (g.Slot != it.EquipSlot) e.Add($"物品 {it.Id} 的装备槽与装备定义不一致");
            }
            foreach (var w in weapons.Values)
                if (c.Items.FirstOrDefault(i => i.Id == w.Id) is ItemConfig wi && wi.EquipSlot != "weapon") e.Add($"武器 {w.Id} 的物品须写 equipSlot weapon");
            foreach (var g in c.Gear)
            {
                var it = c.Items.FirstOrDefault(i => i.Id == g.Id);
                if (it == null) { e.Add($"装备 {g.Id} 没有对应物品"); continue; }
                if (it.WeightGrams != g.WeightGrams) e.Add($"装备 {g.Id} 的重量与物品不一致");
                if (!(it.DurabilityMaxRange ?? new double[0]).SequenceEqual(g.DurabilityMaxRange ?? new double[0])) e.Add($"装备 {g.Id} 的最大耐久区间与物品不一致");
                if (it.EquipSlot != g.Slot) e.Add($"装备 {g.Id} 的物品须写 equipSlot {g.Slot}");
            }
            // Q46 拆解表：回收材料须有物品定义与材料价值；可自制件每档品质基础产出须 5R≤4I，不可自制件不写 I
            foreach (var (id, s) in c.Gear.Select(g => (g.Id, g.Salvage)).Concat(c.Weapons.Select(w => (w.Id, w.Salvage))).Where(x => x.Salvage != null))
            {
                if (!items.Contains(s!.ItemId) || !items.Contains(s.ExpertMaterial)) { e.Add($"装备 {id} 的拆解材料无效"); continue; }
                if (!eq.Salvage.MaterialValues.TryGetValue(s.ItemId, out var v) || v <= 0) { e.Add($"装备 {id} 的拆解材料 {s.ItemId} 没有材料价值"); continue; }
                if (s.NonCraftable == s.RecipeValue.HasValue) e.Add($"装备 {id} 的拆解表须二选一：可自制写标准配方材料价值，不可自制不写");
                foreach (var q in eq.QualityOrder)
                {
                    if (!s.Counts.TryGetValue(q, out var n) || n <= 0) { e.Add($"装备 {id} 的拆解表缺少品质 {q}"); continue; }
                    if (s.RecipeValue is int i && n * v * eq.Salvage.CapDenominator > i * eq.Salvage.CapNumerator)
                        e.Add($"装备 {id} 的{q}拆解产出超过标准配方材料价值上限");
                }
            }
            if (c.Gear.Count == 0) return;
            foreach (var a in c.Affixes)
            {
                if (string.IsNullOrEmpty(a.Group)) e.Add($"词条 {a.Id} 缺少互斥组");
                if (a.Pools.Count == 0) e.Add($"词条 {a.Id} 没有兼容池");
                foreach (var kv in a.SlotGroups ?? new Dictionary<string, string>())
                    if (!a.Pools.Contains("slot:" + kv.Key) || string.IsNullOrEmpty(kv.Value)) e.Add($"词条 {a.Id} 的槽专用互斥组 {kv.Key} 无效");
                foreach (var p in a.Pools)
                {
                    var ok = p == "durable"
                             || p.StartsWith("kind:") && State.WeaponKinds.IsValid(p.Substring(5))
                             || p.StartsWith("slot:") && Array.IndexOf(ItemConfig.EquipSlotKinds, p.Substring(5)) > 0;
                    if (!ok) e.Add($"词条 {a.Id} 的兼容池 {p} 未知");
                }
            }
            foreach (var q in eq.QualityOrder)
                if (!eq.AffixCounts.ContainsKey(q) || !eq.QualityNames.ContainsKey(q)) e.Add($"品质 {q} 缺少词条数或名称");
            foreach (var kv in eq.QualityOrigins)
            {
                foreach (var q in kv.Value.Keys) if (!eq.QualityOrder.Contains(q)) e.Add($"品质来源 {kv.Key} 的品质 {q} 未知");
                if (Math.Abs(kv.Value.Values.Sum() - 1) > 1e-9) e.Add($"品质来源 {kv.Key} 的概率合计须为1");
            }
            if (eq.ScavengedResourceOrigin != "" && !eq.QualityOrigins.ContainsKey(eq.ScavengedResourceOrigin)) e.Add("拾荒箱品质来源未定义");
            if (eq.CraftOrigin != "" && !eq.QualityOrigins.ContainsKey(eq.CraftOrigin)) e.Add("制造品质来源未定义");
            if (eq.DurabilityRounding <= 0) e.Add("最大耐久取整精度须为正");
            if (!c.Recipes.Any(r => r.Id == eq.Salvage.RecipeId && r.IsSalvage)) e.Add($"拆解配方 {eq.Salvage.RecipeId} 不存在");
            if (eq.Salvage.CapNumerator <= 0 || eq.Salvage.CapDenominator <= 0) e.Add("拆解价值上限比例须为正");

            // B7b（Q54/Q55）：拆解许可阶梯须按制造等级升序、阶不降；资源点熟练归属只能是采集/搜集或不发经验
            var pr = c.Progression;
            var st = pr.Dismantle.Stages;
            for (var k = 1; k < st.Count; k++)
                if (st[k].CraftingLevel <= st[k - 1].CraftingLevel || st[k].MaxTier < st[k - 1].MaxTier) e.Add("拆解许可阶梯须按制造等级升序且阶不降");
            foreach (var r in c.Resources)
                if (r.ProficiencyId != null && r.ProficiencyId != "gathering" && r.ProficiencyId != "scavenging") e.Add($"资源点 {r.NodeId} 的熟练归属 {r.ProficiencyId} 未知");
            foreach (var id in pr.Survey.NodeIds)
                if (!c.Locations.Any(l => l.Id == id)) e.Add($"遗迹勘整地点 {id} 不存在");
            foreach (var id in pr.Cooking.FoodProcesses.Append(pr.Cooking.WaterProcess).Where(x => x != ""))
                if (!c.Processes.Any(p => p.Id == id)) e.Add($"烹饪经验进程 {id} 不存在");
        }

        /// <summary>
        /// B49（R04 Q652 验收 A01、Q740）：五类病毒暴露表与 42 敌种逐步骤映射——每个 opening／cycle 步骤、咬击替换、普通物理回退与死亡喷溅都须写明类型
        /// （五类之一或 none），缺失或写错报错，不在运行时按动作名猜；咬伤沿原首次／再次值与概率（倍率1）。
        /// </summary>
        private static void ValidateExposure(GameConfig c, List<string> e)
        {
            var inf = c.Infection;
            if (inf.ExposureProfiles.Count == 0) { e.Add("infection.exposureProfiles 缺失（病毒暴露类型表）"); return; }
            Dup(inf.ExposureProfiles, x => x.Id, "病毒暴露类型", e);
            var ids = new HashSet<string>(inf.ExposureProfiles.Select(x => x.Id));
            foreach (var p in inf.ExposureProfiles)
            {
                if (p.Id == "" || p.Id == "none") e.Add($"病毒暴露类型 ID 无效：{p.Id}");
                if (p.Name == "") e.Add($"病毒暴露类型 {p.Id} 缺少名称");
                if (p.Factor <= 0 || p.FirstLoad <= 0 || p.RepeatDelta <= 0) e.Add($"病毒暴露类型 {p.Id} 的倍率、首次与再次病毒量须为正");
            }
            var bite = inf.ExposureProfiles.FirstOrDefault(x => x.Id == "bite");
            if (bite == null) e.Add("病毒暴露类型缺少 bite（咬伤）");
            else if (Math.Abs(bite.Factor - 1) > 1e-9 || Math.Abs(bite.FirstLoad - inf.OnFirstSuccessfulExposure.Load) > 1e-9 || Math.Abs(bite.RepeatDelta - inf.OnRepeatedSuccessfulExposure.LoadDelta) > 1e-9)
                e.Add("咬伤须沿原概率（倍率1）与首次／再次病毒量");
            bool Known(string? x) => x == "none" || (x != null && ids.Contains(x));
            foreach (var en in c.Enemies)
            {
                if (!Known(en.DefaultPhysicalExposure)) e.Add($"敌人 {en.Id} 的 defaultPhysicalExposure 缺失或无效（{en.DefaultPhysicalExposure ?? "缺"}）");
                if (!Known(en.DeathSplashExposure)) e.Add($"敌人 {en.Id} 的 deathSplashExposure 缺失或无效（{en.DeathSplashExposure ?? "缺"}）");
                else if (en.DeathSplash <= 0 && en.DeathSplashExposure != "none") e.Add($"敌人 {en.Id} 没有死亡喷溅，deathSplashExposure 须为 none");
                foreach (var (part, list) in new[] { ("opening", en.Intents.Opening), ("cycle", en.Intents.Cycle) })
                    for (var i = 0; i < list.Count; i++)
                    {
                        var st = list[i];
                        if (!Known(st.Exposure)) e.Add($"敌人 {en.Id} 的 {part}[{i}]（{st.Kind}）exposure 缺失或无效（{st.Exposure ?? "缺"}）");
                        if (st.BitePct > 0 && (!Known(st.BiteReplacementExposure) || st.BiteReplacementExposure == "none"))
                            e.Add($"敌人 {en.Id} 的 {part}[{i}] 可改判咬击，须写 biteReplacementExposure");
                        if (st.BitePct <= 0 && st.BiteReplacementExposure != null) e.Add($"敌人 {en.Id} 的 {part}[{i}] 不会改判咬击，不能写 biteReplacementExposure");
                    }
            }
        }

        private static void Dup<T>(IEnumerable<T> list, Func<T, string> key, string what, List<string> e)
        {
            foreach (var g in list.GroupBy(key).Where(g => g.Count() > 1))
                e.Add($"{what} ID 重复：{g.Key}");
        }

    }
}
