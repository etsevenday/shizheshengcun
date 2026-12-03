using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B62：自动填充计划里的一笔——从哪一堆（InstanceId）取几份（Count）什么（ItemId），来自哪一组（Group）。</summary>
    public sealed class SiteFillTake
    {
        public string ItemId { get; set; } = "";
        public int InstanceId { get; set; }
        public int Count { get; set; }
        public SiteFillGroup Group { get; set; }
    }

    /// <summary>B62：材料来源分组（S09 D26“按本人随身、当前地面、可用同伴分组”）。</summary>
    public enum SiteFillGroup { Carried, Ground, Companion }

    /// <summary>B62（S09 D26）：一个材料槽展开的「材料来源」——还缺、当前可补与按组分配（只列有份额的组，按自动填充口径）。</summary>
    public sealed class SiteSourceView
    {
        public string ItemId { get; set; } = "";
        /// <summary>本槽缺口（读工地实际库存）。</summary>
        public int Short { get; set; }
        /// <summary>按自动填充口径（D45：直接计合格同伴）此刻能补的份数，上限为缺口。</summary>
        public int Fillable { get; set; }
        /// <summary>有份额的来源组（随身→地面→同伴），各组相加等于 <see cref="Fillable"/>（Q1051 A）。</summary>
        public List<(SiteFillGroup Group, string Label, int Count)> Groups { get; set; } = new List<(SiteFillGroup, string, int)>();
        /// <summary>「还缺{数量}」（S09 D26 原句）。</summary>
        public string ShortText => GameEngine.SiteSourceShortText(Short);
        /// <summary>「当前可补{数量}」（S09 D26 原句）。</summary>
        public string FillableText => GameEngine.SiteSourceFillableText(Fillable);
    }

    /// <summary>
    /// B62 工地自动填充与来源概况（S09 文首 2026-11-19 D2、2026-11-20 D45、2026-11-24 D26；S08 D2；S07 Q1115／Q1134；S14 D2-01—04、D26-01—03、D45-01／02；
    /// 02 Q1050—Q1052、Q1115、Q1134 答复）：
    /// <list type="bullet">
    /// <item>「自动填充」：按配方材料顺序逐项，目标量＝缺口与合法可投量的较小者；每项先本人随身、再当前区地面（<see cref="SiteSourceStacks"/>），
    /// 最后合格同伴（D45 不必预勾，同伴批次按 Q1016 顺序 <see cref="CompanionBatches"/>）。部分也投。0 分钟、0 AP、无经验、不开工。</item>
    /// <item>提交整笔重验：点击时所见计划签名与提交时重算不同整笔拒「物品已变，请重选。」；工地不在「设施不存在」；忙碌沿工地原句。同一 requestId 只生效一次。</item>
    /// <item>材料槽「材料来源」：同一计划按组分（Q1051 A），只列有份额的组；组名暂用 Q1050 A 句，屋内工地地面组写「屋内地面×{n}」（次要 ③ 按 A）。</item>
    /// <item>材料卡拖到对应材料槽（Q1115 A、Q1134）：普通松手直接投 min(本槽缺口, 所拖来源可投)，Shift 开原数量窗（初值＝本次上限，次要 ④ 按 A）；
    /// 拖错格、格满、同伴物品卡（次要 ⑦）静默拒绝；其余失败沿 B57 原句（次要 ⑥）。</item>
    /// </list>
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 逐字稿 ─────────────

        /// <summary>S09 D2「自动填充」。</summary>
        public const string SiteAutoFillLabel = "自动填充";
        /// <summary>S09 D2 齐料置灰说明「已投齐。」。</summary>
        public const string SiteAutoFillFullText = "已投齐。";
        /// <summary>S09 D2 有缺口但当前合法材料为零的置灰说明「没有可投材料。」。</summary>
        public const string SiteAutoFillNoneText = "没有可投材料。";
        /// <summary>S09 D2 绑定计划已失效「物品已变，请重选。」。</summary>
        public const string SiteAutoFillChangedText = "物品已变，请重选。";
        /// <summary>S09 D45 自动填充旁短说明「可使用当前同伴的材料。」。</summary>
        public const string SiteAutoFillCompanionHint = "可使用当前同伴的材料。";
        /// <summary>S09 D26「材料来源」。</summary>
        public const string SiteSourceTitle = "材料来源";
        /// <summary>S09 D26「还缺{数量}」。</summary>
        public static string SiteSourceShortText(int n) => $"还缺{n}";
        /// <summary>S09 D26「当前可补{数量}」。</summary>
        public static string SiteSourceFillableText(int n) => $"当前可补{n}";
        /// <summary>来源组名：Q1050 暂用 A 句「随身×{n}」「当前地面×{n}」「同伴×{n}」；屋内工地地面组「屋内地面×{n}」（B62 次要 ③ 按 A）。</summary>
        public static string SiteSourceGroupText(SiteFillGroup g, int n, bool indoor) => g switch
        {
            SiteFillGroup.Carried => $"随身×{n}",
            SiteFillGroup.Ground => indoor ? $"屋内地面×{n}" : $"当前地面×{n}",
            _ => $"同伴×{n}",
        };

        // ───────────── 计划 ─────────────

        /// <summary>
        /// 当前区这处工地此刻的自动填充计划（只读）：配方材料顺序逐项，缺口内先本人随身、再当前区地面、最后合格同伴（D45 不看复选框）。
        /// 工地不在当前区为空表。
        /// </summary>
        public List<SiteFillTake> SiteAutoFillPlan(GameState s, int siteId)
        {
            var plan = new List<SiteFillTake>();
            if (SiteHere(s, siteId) is not ConstructionSite site || !_recipes.TryGetValue(site.RecipeId, out var rc)) return plan;
            foreach (var kv in rc.Inputs)
            {
                var left = kv.Value - SiteInvested(s, s.Ground, site.Id, kv.Key);
                foreach (var inst in SiteSourceStacks(s, kv.Key))
                {
                    if (left <= 0) break;
                    var n = Math.Min(left, inst.Count);
                    plan.Add(new SiteFillTake { ItemId = kv.Key, InstanceId = inst.InstanceId, Count = n, Group = inst.IsCarried ? SiteFillGroup.Carried : SiteFillGroup.Ground });
                    left -= n;
                }
                foreach (var inst in CompanionBatches(s, kv.Key))
                {
                    if (left <= 0) break;
                    var n = Math.Min(left, inst.Count);
                    plan.Add(new SiteFillTake { ItemId = kv.Key, InstanceId = inst.InstanceId, Count = n, Group = SiteFillGroup.Companion });
                    left -= n;
                }
            }
            return plan;
        }

        /// <summary>计划签名（实例、份数逐笔）：点击时取一次随请求提交，提交时重算不同即整笔拒。</summary>
        public static string SiteAutoFillKey(IEnumerable<SiteFillTake> plan) => string.Join(",", plan.Select(t => $"{t.InstanceId}x{t.Count}"));

        /// <summary>当前区这处工地此刻的计划签名（网页壳渲染按钮时取）。</summary>
        public string SiteAutoFillKeyNow(GameState s, int siteId) => SiteAutoFillKey(SiteAutoFillPlan(s, siteId));

        /// <summary>
        /// 「自动填充」此刻不能点的原因；可点为 null。顺序（B62 次要 ⑤ 按 A）：工地不在「设施不存在」→ 忙碌等门槛（Q986「行动进行中，暂不能整理物品」）→
        /// 已投齐「已投齐。」→ 没有可投材料「没有可投材料。」。
        /// </summary>
        public string? SiteAutoFillBlocked(GameState s, int siteId)
        {
            if (SiteViewHere(s, siteId) is not SiteView v) return SiteMissingText;
            if (SiteIdleBlocked(s) is string idle) return idle;
            if (v.Complete) return SiteAutoFillFullText;
            if (SiteAutoFillPlan(s, siteId).Count == 0) return SiteAutoFillNoneText;
            return null;
        }

        /// <summary>
        /// 自动填充旁「可使用当前同伴的材料。」此刻是否显示（Q1052 A：本工地还有缺口，且至少有一份合格同伴材料能补某项缺口）。
        /// </summary>
        public bool SiteAutoFillCompanionShown(GameState s, int siteId) =>
            SiteViewHere(s, siteId) is SiteView v && v.Materials.Any(m => m.Shortfall > 0 && CompanionCount(s, m.ItemId) > 0);

        /// <summary>
        /// 某材料槽的「材料来源」（S09 D26）：只在本槽有缺口时给；按自动填充口径（D45）把计划里这一项按组合计，只列有份额的组。
        /// 已投满或工地不在为 null。
        /// </summary>
        public SiteSourceView? SiteSourceOf(GameState s, int siteId, string itemId)
        {
            if (SiteViewHere(s, siteId) is not SiteView v || v.Materials.FirstOrDefault(m => m.ItemId == itemId) is not SiteMaterialView m || m.Shortfall <= 0) return null;
            var mine = SiteAutoFillPlan(s, siteId).Where(t => t.ItemId == itemId).ToList();
            var indoor = s.CurrentZone == GameState.SafehouseZone;
            var view = new SiteSourceView { ItemId = itemId, Short = m.Shortfall, Fillable = mine.Sum(t => t.Count) };
            foreach (var g in new[] { SiteFillGroup.Carried, SiteFillGroup.Ground, SiteFillGroup.Companion })
            {
                var n = mine.Where(t => t.Group == g).Sum(t => t.Count);
                if (n > 0) view.Groups.Add((g, SiteSourceGroupText(g, n, indoor), n));
            }
            return view;
        }

        // ───────────── 提交 ─────────────

        /// <summary>
        /// 「自动填充」（S09 D2／D45）：按点击时所见计划（expectKey，null 不比对）整笔重验后，把计划里每一笔实物移进本工地（保原批次与保质），
        /// 0 世界分钟、0 AP、无经验、不开工；结果只报一次「已投入{物品清单}。」（按配方材料顺序合计）。计划变了整笔拒「物品已变，请重选。」不部分搬入。
        /// 同一 requestId 只生效一次。
        /// </summary>
        public ActionResult AutoFillSite(GameState s, int siteId, string? expectKey = null, string? requestId = null)
        {
            if (SeenRequest(s, requestId)) return ActionResult.Repeated();
            if (SiteHere(s, siteId) is not ConstructionSite site) return ActionResult.Fail(SiteMissingText);
            if (SiteIdleBlocked(s) is string idle) return ActionResult.Fail(idle);
            var plan = SiteAutoFillPlan(s, siteId);
            if (expectKey != null && expectKey != SiteAutoFillKey(plan)) return ActionResult.Fail(SiteAutoFillChangedText);
            if (SiteAutoFillBlocked(s, siteId) is string why) return ActionResult.Fail(why);
            RememberRequest(s, requestId);
            var place = s.Ground;
            var owner = ItemInstance.SiteOwner(place, site.Id);
            var from = new HashSet<string>();
            foreach (var t in plan)
            {
                var inst = FindItem(s, t.InstanceId)!;
                from.Add(inst.Owner);
                var moved = t.Count < inst.Count ? SplitOff(s, inst, t.Count) : inst;
                moved.Owner = owner;
                moved.PlacedOrder = null;
            }
            foreach (var o in from) Normalize(s, o);
            Normalize(s, owner);
            var list = plan.GroupBy(t => t.ItemId).Select(g => (ItemName(g.Key), g.Sum(t => t.Count)));
            Emit(s, GameEventKind.Info, SiteInvestedText(ItemListText(list)));
            UpdateFlags(s);
            return ActionResult.Success(site.Id);
        }

        // ───────────── 材料槽拖放 ─────────────

        /// <summary>材料槽落点键 sitemat:{工地ID}:{物品ID}（S09 D26 每种材料一个卡片槽）。</summary>
        public static string SiteSlotDropKey(int siteId, string itemId) => $"sitemat:{siteId}:{itemId}";

        /// <summary>
        /// 材料卡拖到工地材料槽（Q1115 A、Q1134）：本人随身或当前区地面的同种材料卡，普通松手直接投 min(本槽缺口, 这张卡可投)，
        /// Shift 开原数量窗（初值＝该上限）。拖错格、格满、不是本人随身／当前地面的卡（含同伴物品卡）静默；忙碌、来源不可用沿 B57 原句。
        /// </summary>
        private DropIntent DropOnSiteSlot(GameState s, DropSource src, ItemInstance head, DropTarget dst)
        {
            if (SiteSlotQuiet(s, src, head, dst)) return DropIntent.Quiet();
            var siteId = int.Parse(dst.Id);
            if (SiteIdleBlocked(s) is string idle) return DropIntent.No(idle);
            var shortfall = _recipes[SiteHere(s, siteId)!.RecipeId].Inputs[dst.ItemId] - SiteInvested(s, s.Ground, siteId, dst.ItemId);
            var req = new InstantRequest { Kind = InstantKind.SiteInvest, InstanceId = head.InstanceId, Count = 1, SiteId = siteId, ExpectItemId = dst.ItemId };
            if (Groupable(head)) AsGroup(req, head);
            var max = Math.Min(shortfall, SiteDropStacks(s, req).Sum(i => i.Count));
            if (max < 1) return DropIntent.No(SiteNoSourceText(ItemName(dst.ItemId)));
            req.Count = max;
            var intent = Instant(DropVerb.InvestSite, SiteInvestLabel, req, max);
            intent.DefaultQuantity = max;
            return intent;
        }

        /// <summary>材料槽的静默情形：工地不在当前区、不是普通卡或不在本人随身／当前地面（同伴物品卡，次要 ⑦）、拖错材料、本槽已满。</summary>
        private bool SiteSlotQuiet(GameState s, DropSource src, ItemInstance head, DropTarget dst)
        {
            if (!int.TryParse(dst.Id, out var siteId) || SiteHere(s, siteId) is not ConstructionSite site) return true;
            if (src.Kind != DropSourceKind.Card || head.InFacility || head.InContainer) return true;
            if (!(head.IsCarried || head.Owner == s.Ground)) return true;
            if (head.ItemId != dst.ItemId || !_recipes.TryGetValue(site.RecipeId, out var rc) || !rc.Inputs.TryGetValue(dst.ItemId, out var need)) return true;
            return SiteInvested(s, s.Ground, siteId, dst.ItemId) >= need;
        }
    }
}
