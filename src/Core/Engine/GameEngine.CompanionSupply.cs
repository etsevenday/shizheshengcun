using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B35a2b：一笔同伴供料——从哪位同伴（ActorId）的哪一堆（InstanceId）取几份（Count）什么（ItemId）。</summary>
    public sealed class CompanionTake
    {
        public string ActorId { get; set; } = "";
        public string Name { get; set; } = "";
        public string ItemId { get; set; } = "";
        public int InstanceId { get; set; }
        public int Count { get; set; }
        /// <summary>
        /// B61a2a（S10 Q1177）：这一笔是从同伴随身的水瓶／分量水壶取净水——InstanceId 为容器、Count 为整份（每份 100 毫升）；
        /// 开工只按毫升预留、容器留在同伴身上（不走 Q596 转到工作地面）。
        /// </summary>
        public bool FromContainer { get; set; }
    }

    /// <summary>B35a2b：一种材料的供料情况（本人随身＋当前地面可用、合格同伴可用、需求）。</summary>
    public sealed class SupplyLine
    {
        public string ItemId { get; set; } = "";
        public int Need { get; set; }
        /// <summary>本人随身与当前地面（各入口原合法来源）可用份数。</summary>
        public int Own { get; set; }
        /// <summary>合格同伴随身可用份数（未授权时也算出来，只用于判定显示，不计入可选）。</summary>
        public int Companion { get; set; }
        /// <summary>本人与地面补完后仍缺的份数。</summary>
        public int Short => Math.Max(0, Need - Own);
    }

    /// <summary>
    /// B35a2b：一单材料的同伴供料预估（只读）。<see cref="Show"/>＝该入口此刻应显示“允许使用同伴的材料”；<see cref="Active"/>＝已授权且显示，
    /// 此时 <see cref="Takes"/> 为本次真实分配（只补缺口，按同伴批次顺序），<see cref="Key"/> 为分配签名（提交时重验）。
    /// </summary>
    public sealed class CompanionSupplyQuote
    {
        public List<SupplyLine> Lines { get; set; } = new List<SupplyLine>();
        public bool Show { get; set; }
        public bool Active { get; set; }
        public List<CompanionTake> Takes { get; set; } = new List<CompanionTake>();
        public string Key { get; set; } = "";
        /// <summary>Q596／Q994「取用{姓名}的{材料名}×{数量}」，按材料与分配顺序，同人同材料合计。</summary>
        public List<string> TakeTexts { get; set; } = new List<string>();

        /// <summary>某材料此刻可选份数（Q598 分子）：本人＋地面，已授权且显示时再加同伴可用（开发假设：框隐藏时不计同伴）。</summary>
        public int Selectable(string itemId)
        {
            var l = Lines.FirstOrDefault(x => x.ItemId == itemId);
            return l == null ? 0 : l.Own + (Active ? l.Companion : 0);
        }

        /// <summary>某材料这次从同伴取的份数。</summary>
        public int TakenFor(string itemId) => Takes.Where(t => t.ItemId == itemId).Sum(t => t.Count);

        /// <summary>按材料分的分配句（Q596：材料行下按分配顺序列出）。</summary>
        public Dictionary<string, List<string>> TakeTextsByItem { get; set; } = new Dictionary<string, List<string>>();

        /// <summary>某材料的分配句（没有为空表）。</summary>
        public List<string> CompanionTakeTextsFor(string itemId) => TakeTextsByItem.TryGetValue(itemId, out var l) ? l : new List<string>();
    }

    /// <summary>
    /// B35a2b 同伴补料内核（S14 文首 2026-11-13 Q596、2026-11-15 Q794／Q800、2026-11-17 Q939 C、2026-11-18 Q991／Q993／Q994、2026-11-19 Q1016／Q1018／Q1019；
    /// 合同 assets/20261117/b35a2-primary-q938-q939.json fireCompanionInputs、20261118/b35a2-q991-q992-companion-source-public-forge.json directPlacement、
    /// 20261118/b35a2-q993-q995-companion-fuel-copy.json snippets、20261119/b35a2-q1017-q1019-fuel-companion-copy.json、20261119/b35a2b-q1016-site-companion-supply.json）：
    /// <list type="bullet">
    /// <item>供料者：当前同行、存活（含濒死）的成员（<see cref="ActiveCompanions"/>，按编队 Party 顺序），不含主角、候补、留守、离队、死亡与 NPC。</item>
    /// <item>来源：其随身根卡（owner carried:{同伴}）里该用途原合格形态——不取穿戴、借用、设施／锅／其他容器内容、腐败、已预留、行动锁定、部署物。</item>
    /// <item>顺序：到期升序（无期限最后）→ 同期限按编队顺序 → 同人同期限按实例号；先用本人随身与当前地面，同伴只补缺口、不多取。</item>
    /// <item>显示：Q596 固定配方——仍有缺口且同伴合计能补齐全部缺口才显示；Q1016 工地——任一尚缺材料有至少一份合格同伴来源即显示；Q991 手动放物——本次目标有合格同伴候选即显示。</item>
    /// <item>提交：确认时原子重验整单（供料者、批次、数量），与所见分配不同整次拒“材料来源已变化，请重新确认。”，不部分转移。</item>
    /// </list>
    /// 偏好“允许使用同伴的材料”是本机长期界面偏好，由网页壳保存；内核只看请求里的授权标记（<see cref="ActionRequest.UseCompanions"/>、<see cref="InstantRequest.UseCompanions"/>）。
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 逐字稿（合同／策划案原句） ─────────────

        /// <summary>Q596／Q939 copy.checkbox／Q1016 consentLabel。</summary>
        public const string CompanionSupplyLabel = "允许使用同伴的材料";
        /// <summary>Q596 原子重验失败句。</summary>
        public const string CompanionSupplyChangedText = "材料来源已变化，请重新确认。";
        /// <summary>Q596 材料行补充“同伴可用{数量}”。</summary>
        public static string CompanionAvailText(int n) => $"同伴可用{n}";
        /// <summary>Q596／Q994 snippets.companionSupply“取用{姓名}的{材料名}×{数量}”。</summary>
        public static string CompanionTakeText(string name, string material, int n) => $"取用{name}的{material}×{n}";
        /// <summary>Q993 snippets.companionGroup／Q1019 companionPatchKitLocation“{姓名}的随身物品”。</summary>
        public static string CompanionGroupTitle(string name) => $"{name}的随身物品";
        /// <summary>Q800 晾架只读批次小片“{姓名}×{n} · {保质}”。</summary>
        public static string CompanionBatchChip(string name, int n, string fresh) => string.IsNullOrEmpty(fresh) ? $"{name}×{n}" : $"{name}×{n} · {fresh}";   // B58（Q1026）：无保质机制省去保质段
        /// <summary>Q1019 selectPatchKitHint。</summary>
        public const string PatchKitHintText = "选择修补包（不选则默认用能恢复最多、消耗最少的一包）";
        /// <summary>Q596 系统说明新增句（原样）。</summary>
        public const string CompanionSupplyHelpText = "在手工制作或设施工作区，若同伴材料能补齐缺口，可勾选‘允许使用同伴的材料’。优先使用你和当前地面的材料，同伴只补不足部分，先取最快到期的有效批次。实际开工才转移并预留同伴材料；取消或中止后，未消耗的同伴材料留在原工作地点地面。勾选会长期保留，直到手动取消。";

        // ───────────── 供料者与来源 ─────────────

        /// <summary>当前可供料的同伴（编队 Party 顺序）：同行、在场、存活（含濒死），不含主角与候补。</summary>
        public List<string> CompanionSuppliers(GameState s)
        {
            var active = new HashSet<string>(ActiveCompanions(s).Select(r => r.ActorId));
            return s.Party.Where(id => id != GameState.PlayerId && active.Contains(id) && s.Actors.TryGetValue(id, out var a) && !IsDead(s, a)).ToList();
        }

        /// <summary>某 owner 是否为一位合格供料同伴的随身根卡位；是则给出角色 ID。</summary>
        public bool IsCompanionSupplyOwner(GameState s, string owner, out string actorId)
        {
            actorId = "";
            if (!TryCarriedActor(owner, out var a) || a == GameState.PlayerId) return false;
            if (!CompanionSuppliers(s).Contains(a)) return false;
            actorId = a;
            return true;
        }

        /// <summary>同伴这一堆是否为合格供料（不论物品种类）：未预留、未锁、未部署、未借用、未腐败、未到期待转换、不是腐败物。</summary>
        public bool CompanionItemUsable(GameState s, ItemInstance i) =>
            i.ReservedBy == null && !IsLocked(s, i) && !IsDeployed(s, i) && i.LoanSlot == null && !IsSpoiled(s, i) && !DueToSpoil(s, i) && !IsSpoiledMatter(i);

        /// <summary>
        /// 合格同伴随身里某物品的可用批次（Q596 顺序：到期升序、无期限最后 → 编队顺序 → 实例号）。只看随身根卡（锅里等容器内容的 owner 是锅，天然不在内）。
        /// </summary>
        public List<ItemInstance> CompanionBatches(GameState s, string itemId)
        {
            var order = CompanionSuppliers(s);
            var rank = new Dictionary<string, int>();
            for (var k = 0; k < order.Count; k++) rank[ItemInstance.CarriedOwner(order[k])] = k;
            // B61a2b（S10 B61a Q1053）：水卡撤除——同伴随身的散水（旧档残留）不作任何供料来源，水只从容器出
            if (IsWaterItem(itemId)) return new List<ItemInstance>();
            return s.Items.Where(i => i.ItemId == itemId && rank.ContainsKey(i.Owner) && CompanionItemUsable(s, i))
                .OrderBy(i => EffectiveExpiry(s, i) ?? int.MaxValue).ThenBy(i => rank[i.Owner]).ThenBy(i => i.InstanceId).ToList();
        }

        /// <summary>合格同伴随身里某物品的可用合计。</summary>
        public int CompanionCount(GameState s, string itemId) => CompanionBatches(s, itemId).Sum(i => i.Count);

        /// <summary>按同伴批次顺序为 count 份规划供料（不改状态）；不足时只规划能取到的部分。</summary>
        public List<CompanionTake> PlanCompanionTakes(GameState s, string itemId, int count)
        {
            var list = new List<CompanionTake>();
            var left = count;
            foreach (var b in CompanionBatches(s, itemId))
            {
                if (left <= 0) break;
                var n = Math.Min(left, b.Count);
                TryCarriedActor(b.Owner, out var actor);
                list.Add(new CompanionTake { ActorId = actor, Name = ActorDisplayName(s, actor), ItemId = itemId, InstanceId = b.InstanceId, Count = n });
                left -= n;
            }
            return list;
        }

        /// <summary>分配签名（同伴、实例、份数逐笔）：提交时与所见不同即“材料来源已变化，请重新确认。”。</summary>
        public static string CompanionTakeKey(IEnumerable<CompanionTake> takes) =>
            string.Join(",", takes.Select(t => $"{t.ActorId}:{(t.FromContainer ? "c" : "")}{t.InstanceId}x{t.Count}"));

        /// <summary>Q596／Q994 分配分句：同人同材料合计，按首次出现先后。</summary>
        public List<string> CompanionTakeTexts(IEnumerable<CompanionTake> takes) =>
            takes.Where(t => !t.FromContainer)   // B61a2a（Q1177）：同伴瓶壶的净水另按「{容器名}（{同伴名}随身）取{毫升}毫升」逐件列（CraftWaterLines）
                .GroupBy(t => (t.ActorId, t.ItemId)).Select(g => CompanionTakeText(g.First().Name, ItemName(g.Key.ItemId), g.Sum(t => t.Count))).ToList();

        /// <summary>
        /// Q596 固定配方供料预估：lines 为（物品, 需求, 本人＋地面可用）。仍有缺口且同伴合计能补齐全部缺口时显示复选框；
        /// 已授权（consent）且显示时给出逐笔分配。不改状态。
        /// </summary>
        public CompanionSupplyQuote QuoteCompanionSupply(GameState s, IEnumerable<(string ItemId, int Need, int Own)> lines, bool consent) =>
            QuoteCompanionSupply(s, lines, consent, false);

        /// <summary>
        /// 同上；craftWater 为手工制作配方用水（B61a2a，S10 Q1108／Q1177）：净水的同伴可用另加合格同伴随身瓶、壶里的净水整份，
        /// 分配先同伴水卡（原批次顺序）、再同伴瓶壶（队伍顺序、同一人余水少的先用）。
        /// </summary>
        public CompanionSupplyQuote QuoteCompanionSupply(GameState s, IEnumerable<(string ItemId, int Need, int Own)> lines, bool consent, bool craftWater)
        {
            var q = new CompanionSupplyQuote();
            foreach (var (item, need, own) in lines)
            {
                if (need <= 0) continue;
                var existing = q.Lines.FirstOrDefault(l => l.ItemId == item);
                if (existing != null) { existing.Need += need; continue; }
                q.Lines.Add(new SupplyLine { ItemId = item, Need = need, Own = own, Companion = craftWater ? CraftCompanionCount(s, item) : CompanionCount(s, item) });
            }
            var anyShort = q.Lines.Any(l => l.Short > 0);
            q.Show = anyShort && q.Lines.All(l => l.Short <= l.Companion);
            q.Active = consent && q.Show;
            if (q.Active)
                foreach (var l in q.Lines.Where(l => l.Short > 0))
                {
                    if (!(craftWater && IsCraftWater(l.ItemId))) { q.Takes.AddRange(PlanCompanionTakes(s, l.ItemId, l.Short)); continue; }
                    q.Takes.AddRange(PlanCompanionWaterTakes(s, l.Short));   // B61a2b（Q1053 撤水卡）：同伴那份净水只从同伴随身瓶、壶、滤水器补
                }
            q.Key = CompanionTakeKey(q.Takes);
            q.TakeTexts = CompanionTakeTexts(q.Takes);
            foreach (var g in q.Takes.GroupBy(t => t.ItemId)) q.TakeTextsByItem[g.Key] = CompanionTakeTexts(g);
            return q;
        }

        /// <summary>
        /// 制作／维护（顶栏与设施工作区的主动配方）batch 份的同伴供料预估（Q596）：本人随身＋当前地面按 AvailableCount 计（与开工预留同口径）。
        /// 燃料另看本座设施库存（Q799／Q940），不在此补。
        /// </summary>
        public CompanionSupplyQuote CraftCompanionQuote(GameState s, Config.RecipeConfig rc, int batch, bool consent) =>
            QuoteCompanionSupply(s, rc.Inputs.Where(kv => !(IsFilterRecipe(rc) && IsWaterItem(kv.Key)))   // B61a2b 修复（Q1137 A）：滤芯处理的脏水来自所选单只容器，不走同伴补料，报价只含滤芯（同 ValidateFilterCraft）
                .Select(kv => (kv.Key, kv.Value * Math.Max(1, batch), CraftOwnCount(s, kv.Key))), consent, true);   // B61a2a（Q1108）：净水含瓶壶

        /// <summary>
        /// 执行同伴供料（调用方已整单重验）：逐笔从同伴那一堆拆出实际份数改到 newOwner；reserveBy 非空时立即按该行动预留（Q596：开工时转到本次工作地面并预留）。
        /// 拆堆保留到期、品质、来源等原实例属性；返回移出的实例。
        /// </summary>
        private List<ItemInstance> ExecuteCompanionTakes(GameState s, IEnumerable<CompanionTake> takes, string newOwner, int? reserveBy = null)
        {
            var moved = new List<ItemInstance>();
            foreach (var t in takes.ToList())
            {
                var inst = FindItem(s, t.InstanceId);
                if (inst == null || t.Count < 1) throw new InvalidOperationException("同伴供料来源已变化");
                var m = t.Count < inst.Count ? SplitOff(s, inst, t.Count) : inst;
                m.Owner = newOwner;
                m.PlacedOrder = null;
                if (reserveBy.HasValue) m.ReservedBy = reserveBy;
                moved.Add(m);
            }
            return moved;
        }

        /// <summary>开工预留：先按原顺序从本人随身与当前地面预留 own 份，再把这份材料的同伴供料转到当前地面并按本行动预留（Q596）。</summary>
        private List<int> ReserveWithCompanions(GameState s, string itemId, int need, int actionId, IEnumerable<CompanionTake>? takes)
        {
            var ids = new List<int>();
            var mine = (takes ?? Enumerable.Empty<CompanionTake>()).Where(t => t.ItemId == itemId).ToList();
            var fromCompanions = mine.Sum(t => t.Count);
            var own = need - fromCompanions;
            if (own > 0) ids.AddRange(Reserve(s, itemId, own, actionId));
            if (mine.Count > 0) ids.AddRange(ExecuteCompanionTakes(s, mine, s.Ground, actionId).Select(i => i.InstanceId));
            return ids;
        }

        /// <summary>
        /// 固定配方（制作／维护）请求的同伴供料校验：lines 为本单（物品, 需求, 本人＋地面可用）。请求带授权时按 Q596 重算分配：
        /// 能补齐且与所见签名（<see cref="ActionRequest.SupplyKey"/>）一致返回 null 并给出分配；不能补齐或签名变了返回“材料来源已变化，请重新确认。”。
        /// 不带授权返回 null、无分配（沿原本人／地面校验）。
        /// </summary>
        private string? CompanionSupplyCheck(GameState s, bool consent, string? expectKey, IEnumerable<(string ItemId, int Need, int Own)> lines, out List<CompanionTake> takes, bool craftWater = false)
        {
            takes = new List<CompanionTake>();
            if (!consent) return null;
            var q = QuoteCompanionSupply(s, lines, true, craftWater);
            if (q.Lines.Any(l => l.Short > 0) && !q.Active) return CompanionSupplyChangedText;
            if (expectKey != null && expectKey != q.Key) return CompanionSupplyChangedText;
            takes = q.Takes;
            return null;
        }
    }
}
