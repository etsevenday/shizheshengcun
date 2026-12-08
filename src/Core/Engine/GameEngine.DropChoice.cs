using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B64b2（S07 D14 2026-11-24 补充、S14 D14-01／D14-02）：同一配对的另一条可执行动作来源。
    /// 返回的意图按 <see cref="GameEngine.ResolveDrop"/> 同一口径（合法带 Instant／Action，不合法带原因）；引擎另套忙碌表与短动作。
    /// 按 Q1116 A 现有拖法都不改，游戏里没有登记任何来源；实际出现两种以上做法时在这里登记，D14 即按 <see cref="GameEngine.ResolveDrop"/> 触发。
    /// </summary>
    public delegate IEnumerable<DropIntent> DropActionSource(GameState s, DropSource src, ItemInstance head, DropTarget dst);

    /// <summary>B64b2（S07 D14）「选择操作」层的字样。</summary>
    public static class DropChoiceCopy
    {
        /// <summary>选择层标题（S07 D14「打开「选择操作」」逐字，与拖动卡面短动作同一词）。</summary>
        public const string Title = DropShortCopy.Choose;
        /// <summary>
        /// 选定的动作在提交时已失效、且该动作此刻没有领域原因（如满位静默）时的提示。暂用：D14 没给原句，沿 S07 D12「失效原因无领域文本时用「物品已变，请重选。」」
        /// （开发记录 B64b2 暂用文案）。
        /// </summary>
        public const string Stale = "物品已变，请重选。";
    }

    /// <summary>B64b2（S07 D25、S14 D25-02 与该节 UI 条目）：拖动卡面的预计产物行。</summary>
    public static class DropProductCopy
    {
        /// <summary>S07 D25「在拖动中的卡片牌面补「预计产物：{产物清单}」」逐字。</summary>
        public const string Prefix = "预计产物：";
        /// <summary>一个结果有多种产物时的分隔（次要缺口按 A：用「、」）。</summary>
        public const string Separator = "、";
        public static string Line(string products) => Prefix + products;
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// B64b2（S07 D14）：除原单一落点解析外，同一配对另可执行的动作来源（登记顺序即选择层顺序，排在原动作之后）。
        /// 游戏里为空（Q1116 A：现有拖法不改）；测试登记两条语义不同的真实动作来验证通用选择窗（S07 D14 Q1116 段末、S14 D14-03）。
        /// </summary>
        public List<DropActionSource> DropActionSources { get; } = new List<DropActionSource>();

        /// <summary>
        /// S07 D14「明确的专用热区或已经选定的动作直接走其原流程」：只有泛化的整卡落点（物品卡、火堆卡面、资源点、地点卡、灰工地卡、燃料设施卡）
        /// 才收集同一配对的其他动作；燃料区、加工位、锅水量区与食材区、材料槽、晾制位、工地材料格与区域插入线是专用热区，只走原单一解析（开发记录 B64b2.4 假设 2）。
        /// </summary>
        public static bool GenericDropTarget(DropTargetKind k) =>
            k is DropTargetKind.Card or DropTargetKind.FireCard or DropTargetKind.Resource or DropTargetKind.Location or DropTargetKind.Site or DropTargetKind.FuelStation;

        /// <summary>
        /// 这一配对的全部候选：原单一解析（来源 0）在前，登记来源（1 起）依次在后；登记来源的合法意图另过忙碌表（与原落点同一张），并补短动作。
        /// 前置门槛（死亡、战斗、卡已不在、穿着、异地实物）挡住时不问登记来源，只剩原解析（它会给出原拒绝）。
        /// </summary>
        private List<(int origin, DropIntent intent)> DropCandidates(GameState s, DropSource src, DropTarget dst)
        {
            var list = new List<(int, DropIntent)> { (0, ResolveSingleDrop(s, src, dst)) };
            if (DropActionSources.Count == 0 || !GenericDropTarget(dst.Kind)) return list;
            if (s.Progress.Dead || s.Battle != null) return list;
            var head = CardHead(s, src);
            if (head == null || head.IsWorn) return list;
            var place = PlaceOf(s, head);
            if (!IsFacilityItem(head) && place != ItemInstance.Carried && place != s.Ground) return list;
            for (var k = 0; k < DropActionSources.Count; k++)
                foreach (var raw in DropActionSources[k](s, src, head, dst) ?? Enumerable.Empty<DropIntent>())
                {
                    var i = raw.Ok ? Busy(s, raw) ?? raw : raw;
                    i.Short = DropShortOf(i);
                    list.Add((k + 1, i));
                }
            return list;
        }

        /// <summary>
        /// S07 D14「按实际事务语义去掉重复项……两个名字指向同一实际事务时不额外制造选择」：合法候选按事务键去重（先到的留下），
        /// 每条记下身份 <see cref="DropIntent.ChoiceKey"/>（来源序号#事务键）。single 为原单一解析的结果（没有合法候选时由它给原拒绝）。
        /// </summary>
        private List<DropIntent> DropOptions(GameState s, DropSource src, DropTarget dst, out DropIntent single)
        {
            var cands = DropCandidates(s, src, dst);
            single = cands[0].intent;
            return Distinct(cands);
        }

        private static List<DropIntent> Distinct(List<(int origin, DropIntent intent)> cands)
        {
            var list = new List<DropIntent>();
            var seen = new HashSet<string>();
            foreach (var (origin, i) in cands)
            {
                if (!i.Ok) continue;
                var tx = DropTxKey(i);
                if (!seen.Add(tx)) continue;
                i.ChoiceKey = $"{origin}#{tx}";
                list.Add(i);
            }
            return list;
        }

        /// <summary>
        /// 事务键：同一实际事务（同一种即时请求作用于同一来源与目标，或同一行动请求，或同一组配方预览）得同一个键。
        /// 数量与请求号不算（同一事务的不同份数）；按组配批的请求只认组（组首实例换了仍是同一事务）。
        /// </summary>
        public static string DropTxKey(DropIntent i)
        {
            if (i.Instant is InstantRequest r)
            {
                var from = r.Group ? $"g:{r.GroupOwner}|{r.GroupItemId}|{r.GroupSide}" : r.InstanceId.ToString();
                var keys = r.CardKeys == null ? "" : string.Join(",", r.CardKeys);
                return $"I|{r.Kind}|{from}|{r.TargetInstanceId}|{r.Zone}|{r.CardKey}|{keys}|{r.Index}|{r.Slot}|{r.TargetSlot}|{r.FireId}|{r.SiteId}|{r.ExpectItemId}";
            }
            if (i.Action is ActionRequest a) return $"A|{a.PreviewKey}";
            return $"V|{i.Verb}|{string.Join(",", i.Recipes)}";
        }

        /// <summary>
        /// S07 D14「同一配对剩两个或以上可见可执行动作时……打开「选择操作」」：拖动卡面写「选择操作」（D11），不报预计产物（D25「拖影维持……「选择操作」」），
        /// 没有原整句（右栏不显示），默认无选中项由壳负责。
        /// </summary>
        private static DropIntent ChooseIntent(List<DropIntent> options) => new DropIntent
        {
            Ok = true, Verb = DropVerb.Choose, Short = DropShortCopy.Choose, Choices = options,
        };

        /// <summary>
        /// 选择层提交（S07 D14「选择一项后只进入该动作原步骤」「选法前及最终提交重验绑定的真实源、目标和选定动作。若动作失效则终止本次，不能自动改为另一项合法动作」、
        /// S14 D14-02）：按当时状态重算这一配对，只认同一身份（来源序号#事务键）的那条合法动作并原样返回（壳再走它的原流程）；
        /// 找不到就拒绝——原因取该来源此刻给出的领域原因，没有时「物品已变，请重选。」（<see cref="DropChoiceCopy.Stale"/>）。只读，不改状态。
        /// </summary>
        public DropIntent ResolveDropChoice(GameState s, DropSource src, DropTarget dst, string choiceKey)
        {
            var cands = DropCandidates(s, src, dst);
            var hit = Distinct(cands).FirstOrDefault(o => o.ChoiceKey == choiceKey);
            if (hit != null)
            {
                hit.Products = DropProductsOf(s, hit);
                return hit;
            }
            var origin = int.TryParse(choiceKey.Split('#')[0], out var o0) ? o0 : -1;
            var why = cands.Where(c => c.origin == origin && !c.intent.Ok && c.intent.Reason.Length > 0).Select(c => c.intent.Reason).FirstOrDefault();
            return DropIntent.No(why ?? DropChoiceCopy.Stale);
        }

        // ───────────── D25 预计产物 ─────────────

        /// <summary>
        /// S07 D25：合法单一动作能通过真实配方明确得出的、当前可公开的最终物品或建成设施（不搬实物、不抽随机，只读配置）。
        /// <list type="bullet">
        /// <item>材料拖到材料卡／营地地点卡只有一条 Q904 候选、材料拖到制作材料槽：该配方的产物，后接建成设施名；批数在面板里才选，只列名（「数量仍待选择时先列能确定的产物名」）。</item>
        /// <item>可直烤食材进火堆加工位：直烤进程的成品；松手份数已定（不可选数量）时写原数量格式「{名}×{n}」，可按 Shift 选数量时只列名。</item>
        /// <item>拖入晾制位：这一位所定晾制配方的产物，按配方每批产量写「{名}×{n}」（一位一批，份数选择不改产量）。</item>
        /// </list>
        /// 其余（选择操作、移动、添燃料、点火、装水、倒水、取水、锅放上火堆、放入锅里、取出、查看采集、投入工地材料等）为空：无可靠产物、只导航或普通移物，
        /// 灰工地卡与工地材料格不显示建成设施（次要缺口按 A）。不合法为空。
        /// </summary>
        public string DropProductsOf(GameState s, DropIntent i)
        {
            if (!i.Ok) return "";
            var parts = new List<string>();
            switch (i.Verb)
            {
                case DropVerb.PreviewRecipe when i.Recipes.Count == 1 && _recipes.TryGetValue(i.Recipes[0], out var rc):
                    parts.AddRange(rc.Outputs.Keys.Select(ItemName));
                    if (rc.FacilityResult != null) parts.Add(BuiltFacilityName(rc));
                    break;
                case DropVerb.PutInFire when i.Instant is InstantRequest r && FindItem(s, r.InstanceId) is ItemInstance food && !IsPot(food)
                                             && FireFoodProcess(food.ItemId) is ProcessConfig p:
                    var fixedQty = !i.Quantifiable && !i.AskQuantity;
                    var n = (i.DefaultQuantity > 0 ? i.DefaultQuantity : 1) * p.OutputCount;
                    parts.Add(fixedQty ? $"{ItemName(p.OutputId)}×{n}" : ItemName(p.OutputId));
                    break;
                case DropVerb.LoadDrying when i.Instant is InstantRequest d && _recipes.TryGetValue(d.CardKey, out var dry):
                    parts.AddRange(dry.Outputs.Select(kv => $"{ItemName(kv.Key)}×{kv.Value}"));
                    break;
            }
            return string.Join(DropProductCopy.Separator, parts);
        }

        /// <summary>
        /// 开发入口「B64b2 选择操作试用」：只给试玩看通用选择层——本引擎（本页会话，不存档、刷新页面即失效）登记一条测试来源「物品卡拖到火堆卡面时另可拾取到随身」
        /// （与 S14 D14-01 自动测试同一对），当前地面放生肉 2。不开工、不推进时间。重复点不重复登记。
        /// </summary>
        public string DebugDropChoiceKit(GameState s)
        {
            if (!_devDropChoice)
            {
                _devDropChoice = true;
                DropActionSources.Add((st, src, head, dst) => dst.Kind == DropTargetKind.FireCard
                    ? new[] { ResolveDrop(st, src, DropTarget.Parse("zone:carried")!) } : Enumerable.Empty<DropIntent>());
            }
            CreateItems(s, "raw_meat", 2, s.Ground);
            var text = $"开发：本页登记「物品卡拖到火堆卡面另可拾取到随身」（刷新页面失效）；{ZoneName(s, s.Ground)}地面放生肉2";
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }

        private bool _devDropChoice;

        /// <summary>建成设施的名称：与建成日志「{设施}已完成」同一取法（配方名去掉「建」「铺」，见 GameEngine.Segment 完成文字）。</summary>
        public static string BuiltFacilityName(RecipeConfig rc) => rc.Name.Replace("建", "").Replace("铺", "");
    }
}
