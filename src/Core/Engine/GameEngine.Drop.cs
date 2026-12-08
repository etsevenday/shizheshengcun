using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    public enum DropSourceKind { Card, PotChild }

    /// <summary>拖拽来源：一张卡（堆叠物品组 owner+itemId，或工具/锅/设施内物品实例）或锅里的一份水或食材。</summary>
    public sealed class DropSource
    {
        public DropSourceKind Kind { get; set; }
        /// <summary>卡片所在区：carried、地点 ID 或 facility:&lt;设施ID&gt;；锅内物品为 pot:&lt;锅ID&gt;。</summary>
        public string Owner { get; set; } = "";
        public string ItemId { get; set; } = "";
        public int? InstanceId { get; set; }
        /// <summary>B22 M408：拖的是本实例战利品卡（键 owner|itemId|dr）。</summary>
        public bool Reward => Side == GameEngine.RewardCardSuffix;
        /// <summary>卡片侧：dr 本实例战利品、apr 已鉴定白色（B22d Q178），普通卡为 null。</summary>
        public string? Side { get; set; }

        /// <summary>解析网页来源键：card:owner|item[|inst]（owner 可以是 facility:camp:fire）、potchild:inst。</summary>
        public static DropSource? Parse(string key)
        {
            if (key.StartsWith("potchild:") && int.TryParse(key.Substring(9), out var child))
                return new DropSource { Kind = DropSourceKind.PotChild, InstanceId = child };
            if (!key.StartsWith("card:")) return null;
            var parts = key.Substring(5).Split('|');
            if (parts.Length < 2) return null;
            int? inst = parts.Length > 2 && int.TryParse(parts[2], out var n) ? n : (int?)null;
            return new DropSource { Kind = DropSourceKind.Card, Owner = parts[0], ItemId = parts[1], InstanceId = inst, Side = GameEngine.CardSideOfKey(parts) };
        }
    }

    /// <summary>
    /// 落点种类。基础UI修订 v0.7 第 6.2 节取消了左栏“自身”投放卡：不再有 Self 落点，拖到左栏、右栏或人物页签一律无效，
    /// 对自身使用统一走选中物品后的卡下按钮。
    /// </summary>
    public enum DropTargetKind { Zone, Card, FireFuel, FirePotSlot, FireSlot, FireCard, PotFill, PotFood, Resource, Location, RecipeSlot, DryingSlot, Site, FuelStation, SiteSlot }

    /// <summary>拖拽落点。Id：区 ID / 卡片键 / 地点 ID / 锅实例 ID / 资源点 ID / 配方 ID；ItemId 只给配方材料槽。</summary>
    public sealed class DropTarget
    {
        public DropTargetKind Kind { get; set; }
        public string Id { get; set; } = "";
        public string ItemId { get; set; } = "";
        public int Index { get; set; }
        /// <summary>B45（Q557）：fslot: 落点的明确加工位（0 起）；其余落点为 null。</summary>
        public int? Slot { get; set; }

        /// <summary>
        /// 解析网页落点键：zone:、card:、fuel:、potslot:（火堆加工位放锅）、fireslot:（火堆空加工位）、fire: 与 facility:（火堆卡面）、
        /// fslot:{序号0起}:{地点}（B45 中央加工菜单的明确加工位）、
        /// potfill:（锅水量区）、potfood:（锅食材区）、res:、loc:、slot:recipe:item。旧的 self 已取消，解析为 null（无效落点）。
        /// </summary>
        public static DropTarget? Parse(string key, int index = 0)
        {
            var i = key.IndexOf(':');
            var head = i < 0 ? key : key.Substring(0, i);
            var rest = i < 0 ? "" : key.Substring(i + 1);
            switch (head)
            {
                case "zone": return new DropTarget { Kind = DropTargetKind.Zone, Id = rest, Index = index };
                case "card": return new DropTarget { Kind = DropTargetKind.Card, Id = rest, Index = index };
                case "fuel": return new DropTarget { Kind = DropTargetKind.FireFuel, Id = rest };
                case "potslot": return new DropTarget { Kind = DropTargetKind.FirePotSlot, Id = rest };
                case "fireslot": return new DropTarget { Kind = DropTargetKind.FireSlot, Id = rest };
                case "fslot":
                {
                    // 地点 ID 可含冒号（安全屋屋内区），序号放在前面
                    var j = rest.IndexOf(':');
                    return j > 0 && int.TryParse(rest.Substring(0, j), out var k)
                        ? new DropTarget { Kind = DropTargetKind.FireSlot, Id = rest.Substring(j + 1), Slot = k } : null;
                }
                case "fire":
                case "facility": return new DropTarget { Kind = DropTargetKind.FireCard, Id = rest };
                case "potfill": return new DropTarget { Kind = DropTargetKind.PotFill, Id = rest };
                case "potfood": return new DropTarget { Kind = DropTargetKind.PotFood, Id = rest };
                case "res": return new DropTarget { Kind = DropTargetKind.Resource, Id = rest };
                // B51c2b：晾制架面板的晾制位（位号 0 起）；B59a（§Q1029）起合法拖入即投料
                case "dryslot": return new DropTarget { Kind = DropTargetKind.DryingSlot, Id = rest };
                // B57b（S09 Q935、Q987）：灰工地卡（工地 ID）
                case "site": return new DropTarget { Kind = DropTargetKind.Site, Id = rest };
                // B62（S09 D26、Q1115 A）：工地页材料槽 sitemat:{工地ID}:{物品ID}
                case "sitemat":
                {
                    var j = rest.IndexOf(':');
                    return j > 0 ? new DropTarget { Kind = DropTargetKind.SiteSlot, Id = rest.Substring(0, j), ItemId = rest.Substring(j + 1) } : null;
                }
                case "fac": return new DropTarget { Kind = DropTargetKind.FuelStation, Id = rest };   // B35a2a（Q995）：锻炉／陶窑／公共锻炉卡（设施键）
                case "loc": return new DropTarget { Kind = DropTargetKind.Location, Id = rest };
                case "slot":
                {
                    var p = rest.Split(':');
                    return p.Length == 2 ? new DropTarget { Kind = DropTargetKind.RecipeSlot, Id = p[0], ItemId = p[1] } : null;
                }
            }
            return null;
        }
    }

    /// <summary>拖拽动词，与拖拽与容器案第 4 节白名单一一对应（合堆在按物品分组的界面里即转移）。</summary>
    /// <summary>
    /// 拖拽动词。Ignite 是 v0.7 第 4.1 节的点火专用修订：打火器松手即开始点火（不再打开需要再按“开始”的预览），
    /// 其余耗时交互（指定工具采集、配方）仍是预览类。
    /// </summary>
    /// <summary>B64b2（S07 D14）：Choose＝同一配对有两条及以上可执行动作，松手先开「选择操作」层（各项在 <see cref="DropIntent.Choices"/>）。</summary>
    public enum DropVerb { None, Reorder, Transfer, AddFuel, Ignite, FillPot, PutInFire, PutFood, TakeOut, PreviewGatherTool, PreviewRecipe, MoveToPot, LoadDrying, InvestSite, AddStationFuel, DrawWater, Pour, Choose }

    /// <summary>落点解析结果：即时类带 Instant（壳直接提交），开始类带 Action（壳松手即开始），预览类带 Action 或候选配方（壳打开面板预选）。</summary>
    public sealed class DropIntent
    {
        public bool Ok { get; set; }
        public DropVerb Verb { get; set; }
        /// <summary>落点原整句（动词与结果），如“投放1木材，燃料+60分钟”；B64b1（02 Q1069 A）起拖影改写 <see cref="Short"/>，整句在右栏悬停预估原样显示。</summary>
        public string Label { get; set; } = "";
        /// <summary>
        /// B64b1（S07 D11、Q1068）：拖动卡面写的短动作。构造时只给需要区分的（合堆、锅放上火堆、配方候选、材料槽）；
        /// <see cref="GameEngine.ResolveDrop"/> 返回前对合法落点按 <see cref="GameEngine.DropShortOf"/> 补齐，不合法为空串。
        /// </summary>
        public string Short { get; set; } = "";
        public string Reason { get; set; } = "";
        public InstantRequest? Instant { get; set; }
        public ActionRequest? Action { get; set; }
        /// <summary>预览配方候选（配置顺序）。</summary>
        public List<string> Recipes { get; set; } = new List<string>();
        /// <summary>B35a1（Q904／Q934）：材料／营地地点卡拖拽候选的明细，需设施的配方带所去的真实设施工作区；材料槽等其他预览为空。</summary>
        public List<RecipeCandidate> Candidates { get; set; } = new List<RecipeCandidate>();
        /// <summary>按住 Shift 松手可选数量；MaxQuantity 已综合可用量、容量、燃料空位与 30 公斤。</summary>
        public bool Quantifiable { get; set; }
        public int MaxQuantity { get; set; }
        /// <summary>卡面上没有语义组合：界面应改落到所在区域的插入线（热区 → 卡面 → 插入线的优先级）。</summary>
        public bool FallThrough { get; set; }
        /// <summary>
        /// B59a（S11／S07／S14 §Q1028、§Q1029）：静默拒绝——满位、不接受该物的槽、不满足空锅条件或无操作资格的目标不高亮、松手不转移、不弹提示（Reason 为空）。
        /// </summary>
        public bool Silent { get; set; }
        /// <summary>B59a（S11 2026-11-24 §Q1033 A）：普通松手（不按 Shift）提交的份数；0 为原默认 1 份。</summary>
        public int DefaultQuantity { get; set; }
        /// <summary>B35a2a（S14 Q941 A）：普通松手也先开数量窗（不快投，Shift 不跳过）。</summary>
        public bool AskQuantity { get; set; }

        /// <summary>B64b2（S07 D14）：<see cref="DropVerb.Choose"/> 的各项（去重后的可执行动作，原顺序）；其余落点为空。</summary>
        public List<DropIntent> Choices { get; set; } = new List<DropIntent>();
        /// <summary>B64b2（S07 D14「选法前及最终提交重验绑定的真实源、目标和选定动作」）：本条动作在这一配对里的身份（来源序号#事务键），选择层提交时按它重验。</summary>
        public string ChoiceKey { get; set; } = "";
        /// <summary>B64b2（S07 D25、S14 D25-02）：拖动卡面「预计产物：」后面的产物清单（按原配方顺序以「、」分隔）；无可靠产物为空串。</summary>
        public string Products { get; set; } = "";

        /// <summary>预览类：只打开面板预选，不提交。B59a（S11 §Q1029 取代 Q926 A）：拖到晾制位不再是预览（原 PreviewDrying 撤下），改为即时投料 LoadDrying。</summary>
        public bool IsPreview => Verb == DropVerb.PreviewGatherTool || Verb == DropVerb.PreviewRecipe;

        /// <summary>松手即开始的耗时行动（点火）：Action 已通过开始校验，壳用起拖时的 requestId 提交。</summary>
        public bool StartsAction => Verb == DropVerb.Ignite || Verb == DropVerb.DrawWater;   // B61a1（S05 D6、Q1114 A）：容器拖到散水源松手即开始取水／领取

        public static DropIntent No(string reason, bool fallThrough = false) => new DropIntent { Ok = false, Reason = reason, FallThrough = fallThrough };

        /// <summary>B59a（§Q1028／§Q1029）：静默拒绝（不高亮、不转移、不提示）。</summary>
        public static DropIntent Quiet() => new DropIntent { Ok = false, Silent = true, Reason = "" };

        /// <summary>B59a：拒绝原因为空串（<see cref="GameEngine.SlotQuietReason"/>）或调用方判定为静默时给静默拒绝，否则原拒绝。</summary>
        public static DropIntent NoOrQuiet(string reason, bool quiet = false) => quiet || reason.Length == 0 ? Quiet() : No(reason);
    }

    /// <summary>“什么能拖到什么”的白名单放在内核，网页壳与将来的 UGUI 共用（开发计划 v0.2 第 4.6 节）。</summary>
    public sealed partial class GameEngine
    {
        public const string Unsupported = "暂不支持此组合";

        /// <summary>某物品是否是任一配方的材料。</summary>
        public bool IsRecipeMaterial(string itemId) => Config.Recipes.Any(r => r.Inputs.ContainsKey(itemId));

        /// <summary>候选预览：明细与配方 Id 一起给壳（没有候选为 null）。B64b1（Q1070 A）：两条及以上候选拖动卡面写「选择操作」（松手仍开原候选面板），一条写「查看可制作的配方」（Q1068 A）。</summary>
        private static DropIntent? CandidatePreview(List<RecipeCandidate> list, string label) => list.Count == 0 ? null
            : new DropIntent
            {
                Ok = true, Verb = DropVerb.PreviewRecipe, Label = label, Recipes = list.Select(c => c.RecipeId).ToList(), Candidates = list,
                Short = list.Count >= 2 ? DropShortCopy.Choose : DropShortCopy.Recipes,
            };

        /// <summary>卡片代表的实例：工具/锅就是该实例；堆叠组取最早到期、未预留的一堆（与点击转移同一顺序）。</summary>
        public ItemInstance? CardHead(GameState s, DropSource src)
        {
            if (src.Kind == DropSourceKind.PotChild || src.InstanceId.HasValue)
                return src.InstanceId.HasValue ? FindItem(s, src.InstanceId.Value) : null;
            return s.Items.Where(i => i.Owner == src.Owner && i.ItemId == src.ItemId && i.ReservedBy == null && CardSideOf(i) == src.Side)
                .OrderBy(i => i.ExpiresAt ?? int.MaxValue).ThenBy(i => i.InstanceId).FirstOrDefault();
        }

        /// <summary>BM5b2（Q606）：可按组自动配批的卡——随身或当前地面上的可堆叠物品（工具、锅、设施与锅里的内容仍按实例）。</summary>
        public bool Groupable(ItemInstance head) => IsStackableInst(head) && !IsPot(head) && !head.InFacility && !head.InContainer;

        /// <summary>给即时请求挂上这一实例所在的组（提交时按组实时配批）。</summary>
        public InstantRequest AsGroup(InstantRequest r, ItemInstance head)
        {
            r.Group = true;
            r.GroupOwner = head.Owner;
            r.GroupItemId = head.ItemId;
            r.GroupSide = CardSideOf(head);
            return r;
        }

        /// <summary>该卡当前批次（同物品、同到期、同区、未预留）的总数。</summary>
        public int CardBatchCount(GameState s, ItemInstance head) =>
            s.Items.Where(i => i.Owner == head.Owner && i.ItemId == head.ItemId && i.ExpiresAt == head.ExpiresAt && i.ReservedBy == null && i.RewardOrigin == head.RewardOrigin && CardSideOf(i) == CardSideOf(head))
                .Sum(i => i.Count);

        /// <summary>
        /// 解析一次拖放。B59a（S11／S07／S14 §Q1029「非法物品、无容量或无操作资格的目标不高亮，松手不投放、不扣物、不弹提示」）：
        /// 落在晾制位上的任何拒绝（含死亡、战斗、忙碌等前置门槛）一律静默。
        /// </summary>
        public DropIntent ResolveDrop(GameState s, DropSource src, DropTarget dst)
        {
            // B64b2（S07 D14）：同一配对去重后两条及以上可执行动作时先选动作；只有一条照原流程；没有按原拒绝。D25：合法单一动作补预计产物
            var options = DropOptions(s, src, dst, out var single);
            if (options.Count >= 2) return ChooseIntent(options);
            var intent = options.Count == 1 ? options[0] : single;
            intent.Products = DropProductsOf(s, intent);
            return intent;
        }

        /// <summary>原有的单一落点解析（B64b2 前的 ResolveDrop 本体）：每个落点只出一个结果。</summary>
        private DropIntent ResolveSingleDrop(GameState s, DropSource src, DropTarget dst)
        {
            // B62（Q1115 A、次要 ⑦ 按 A）：拖到工地材料槽——拖错格、格满、同伴物品卡等先静默，其余失败沿 B57 原句（不整体静默）
            if (dst.Kind == DropTargetKind.SiteSlot && CardHead(s, src) is ItemInstance slotHead && SiteSlotQuiet(s, src, slotHead, dst)) return DropIntent.Quiet();
            var intent = ResolveDropCore(s, src, dst);
            // B57b（S09 Q987）：拖到灰工地卡的任何拒绝也一律静默（不高亮、不提示、物品留原处）
            if ((dst.Kind == DropTargetKind.DryingSlot || dst.Kind == DropTargetKind.Site) && !intent.Ok) return DropIntent.Quiet();
            // B64b1（S07 D11）：合法落点补上拖动卡面的短动作
            intent.Short = DropShortOf(intent);
            return intent;
        }

        private DropIntent ResolveDropCore(GameState s, DropSource src, DropTarget dst)
        {
            if (s.Progress.Dead) return DropIntent.No("角色已死亡");
            if (s.Battle != null) return DropIntent.No("战斗中不能整理或投放物品");
            var head = CardHead(s, src);
            if (head == null)
                return DropIntent.No(src.Kind == DropSourceKind.Card && s.Items.Any(i => i.Owner == src.Owner && i.ItemId == src.ItemId)
                    ? "该物品已被预留" : "物品已不在");
            var here = s.Ground;
            if (head.IsWorn) return DropIntent.No(WornMoveBlocked);
            // B51c2b（S11 §Q925 B）：晾制位、陶窑／净水台批内的物品卡只能拖到随身或当前地面（取出），门槛与容量同卡片箭头
            if (IsFacilityItem(head)) return FacilityItemDrop(s, head, dst);
            var srcPlace = PlaceOf(s, head);
            if (srcPlace != ItemInstance.Carried && srcPlace != here) return DropIntent.No("其他地点的物品不能操作");

            DropIntent intent;
            switch (dst.Kind)
            {
                case DropTargetKind.Zone: intent = DropOnZone(s, src, head, dst.Id, dst.Index); break;
                case DropTargetKind.Card: intent = DropOnCard(s, src, head, dst); break;
                case DropTargetKind.FireFuel: intent = DropOnFuel(s, head, dst.Id); break;
                case DropTargetKind.FireCard: intent = DropOnFire(s, src, head, dst.Id); break;
                case DropTargetKind.FirePotSlot:
                case DropTargetKind.FireSlot: intent = DropOnFire(s, src, head, dst.Id, dst.Slot); break;
                case DropTargetKind.PotFill: intent = DropOnPot(s, src, head, int.TryParse(dst.Id, out var pid) ? FindItem(s, pid) : null); break;
                case DropTargetKind.PotFood: intent = DropOnPotFood(s, src, head, int.TryParse(dst.Id, out var fid) ? FindItem(s, fid) : null); break;
                case DropTargetKind.Resource: intent = DropOnResource(s, src, head, dst.Id); break;
                case DropTargetKind.Location: intent = DropOnLocation(s, src, head, dst.Id); break;
                case DropTargetKind.RecipeSlot: intent = DropOnSlot(s, src, head, dst.Id, dst.ItemId); break;
                case DropTargetKind.DryingSlot: intent = DropOnDryingSlot(s, src, head, dst.Id); break;
                case DropTargetKind.Site: intent = DropOnSite(s, src, head, dst.Id); break;
                case DropTargetKind.SiteSlot: intent = DropOnSiteSlot(s, src, head, dst); break;
                case DropTargetKind.FuelStation: intent = DropOnFuelStation(s, src, head, dst.Id); break;
                default: intent = DropIntent.No(Unsupported); break;
            }
            return intent.Ok ? Busy(s, intent) ?? intent : intent;
        }

        /// <summary>
        /// 落在左栏、右栏、人物页签等非落点处时拖动标签的提示（v0.7 第 6.2 节：原自身投放取消，原物归位）。
        /// </summary>
        public const string NoSelfDropHint = "选中物品后在卡片下方使用";

        /// <summary>忙碌表（拖拽与容器案 8）：执行中与子行动中只允许排序；暂停中另允许投料与点火维护（补给走卡下按钮或暂停层）。</summary>
        private DropIntent? Busy(GameState s, DropIntent intent)
        {
            if (intent.Verb == DropVerb.Reorder) return null;
            if (s.Sub != null || (s.Main != null && s.Main.Status == ActionStatus.Running))
                return DropIntent.No("行动进行中，只能整理卡片顺序");
            if (s.Main != null && s.Main.Status == ActionStatus.Paused
                && intent.Verb != DropVerb.AddFuel && intent.Verb != DropVerb.Ignite)
                return DropIntent.No("行动暂停中，只能补给、休息或维护火堆");
            return null;
        }

        private static DropIntent Instant(DropVerb verb, string label, InstantRequest r, int max = 0) => new DropIntent
        {
            Ok = true, Verb = verb, Label = label, Instant = r, Quantifiable = max > 1, MaxQuantity = Math.Max(max, 1),
        };

        /// <summary>耗时交互只打开预览：能否开始以内核校验为准，不能时直接给出原因。</summary>
        private DropIntent PreviewFor(GameState s, DropVerb verb, string label, ActionRequest r)
        {
            var why = CanStart(s, r);
            return why != null ? DropIntent.No(why) : new DropIntent { Ok = true, Verb = verb, Label = label, Action = r };
        }

        private DropIntent DropOnZone(GameState s, DropSource src, ItemInstance head, string zone, int index)
        {
            var here = s.Ground;
            if (zone != ItemInstance.Carried && zone != here) return DropIntent.No("只能放到随身或当前地面");
            var name = InstanceName(head);   // B22d Q178：已鉴定白色写“活性物质（白色·已鉴定）”
            // 设施与锅里的物品拖到随身/地面：取出（整锅连同内容），与点击转移箭头同一校验（统一卡片案第 5 节）
            if (head.InFacility || (head.InContainer && !IsLiquid(head)))
            {
                var why = TakeOutBlocked(s, head, zone);
                if (why != null) return DropIntent.No(why);
                var to = zone == ItemInstance.Carried ? "随身" : "地面";
                var what = IsPot(head) ? $"{name}（含内容{Fmt.Kg(ItemGrams(s, head))}）" : $"1份{name}";
                var verb = zone == ItemInstance.Carried ? "拾取" : IsPot(head) ? "取下" : "取出";
                return Instant(DropVerb.TakeOut, $"{verb}{what}到{to}", InstantRequest.TakeOut(head.InstanceId, zone));
            }
            // B61a2b（S10 B61a Q1053 撤水卡；B61a2a 次要按 A「锅水拖到随身／地面静默」）：锅里的水不再倒出成水卡，拖到随身或地面静默
            if (src.Kind == DropSourceKind.PotChild) return DropIntent.Quiet();
            if (head.Owner == zone)
                return new DropIntent { Ok = true, Verb = DropVerb.Reorder, Label = "调整顺序", Instant = InstantRequest.Reorder(zone, CardKey(head), index) };
            if (IsLocked(s, head)) return DropIntent.No("行动占用：该物品正被当前行动使用");
            // BM5b2（Q606）：可堆叠物品按同组（同来源／物品／卡侧）自动配批，Shift 数量上限按跨批最终根卡与重量预演
            if (Groupable(head))
            {
                var side = CardSideOf(head);
                var total = GroupCount(s, head);
                if (zone == ItemInstance.Carried)
                {
                    var gmax = MaxGroupPickup(s, head.Owner, head.ItemId, side);
                    if (gmax < 1) return DropIntent.No(GroupPickupBlockedText(s, head.Owner, head.ItemId, side, 1) ?? $"携带后将超过{Config.Carry.HardGrams / 1000}公斤");
                    return Instant(DropVerb.Transfer, $"拾取1{name}到随身", InstantRequest.PickupGroup(head.Owner, head.ItemId, side, 1, head.InstanceId), gmax);
                }
                return Instant(DropVerb.Transfer, $"放下1{name}到地面", InstantRequest.DropGroup(head.Owner, head.ItemId, side, 1, head.InstanceId), total);
            }
            var batch = CardBatchCount(s, head);
            if (zone == ItemInstance.Carried)
            {
                var max = MaxPickupBatch(s, head, batch);
                if (max < 1) return DropIntent.No(PickupBlockedText(s, head, 1) ?? $"携带后将超过{Config.Carry.HardGrams / 1000}公斤");
                var extra = IsPot(head) ? $"（{PotLabel(s, head)}）" : "";
                return Instant(DropVerb.Transfer, $"拾取1{name}{extra}到随身", InstantRequest.Pickup(head.InstanceId, 1), max);
            }
            return Instant(DropVerb.Transfer, $"放下1{name}到地面", InstantRequest.Drop(head.InstanceId, 1), batch);
        }

        private DropIntent DropOnCard(GameState s, DropSource src, ItemInstance head, DropTarget dst)
        {
            var parts = dst.Id.Split('|');
            if (parts.Length < 2) return DropIntent.No(Unsupported);
            var zone = parts[0];
            var targetItem = parts[1];
            var targetInst = parts.Length > 2 && int.TryParse(parts[2], out var n) ? FindItem(s, n) : null;

            // 落到锅卡：等同锅的装水区；生块根拖到空锅看烹饪
            if (targetInst != null && IsPot(targetInst)) return DropOnPot(s, src, head, targetInst);
            // B61a2a（S07／S10 Q1109、Q1142）：瓶、壶、锅（整卡或锅里的水）落到另一只水瓶／分量水壶卡上＝倒水，合法松手按最大可转量即倒；
            // 不合法时锅里的水静默（不回落成倒出水卡），瓶壶整卡回落原整理（排序、跨区移动）
            if (targetInst != null && IsWaterContainer(targetInst) && PourSourceOf(s, src, head) is ItemInstance pourSrc && pourSrc.InstanceId != targetInst.InstanceId)
            {
                if (PourDrop(s, pourSrc, targetInst) is DropIntent pour) return pour;
                if (src.Kind == DropSourceKind.PotChild) return DropIntent.Quiet();
            }

            if (src.Kind == DropSourceKind.Card && targetItem != head.ItemId
                && IsRecipeMaterial(head.ItemId) && IsRecipeMaterial(targetItem))
            {
                // B35a1（Q904 B、Q933②）：原手工制作／设施建造／维护与修补，另加当前同地同区真实已有设施的相关配方；锅食谱与晾制不列（安全屋三项走“建设”入口，B17）
                if (CandidatePreview(DropRecipeCandidates(s, new[] { head.ItemId, targetItem }, false), "查看可制作的配方") is DropIntent pv) return pv;
            }
            // 同类卡：跨区即合堆（先转移再合堆）
            if (src.Kind == DropSourceKind.Card && targetItem == head.ItemId && zone != head.Owner)
            {
                var z = DropOnZone(s, src, head, zone, 0);
                if (z.Ok) z.Label = z.Label.Replace("到随身", "，与随身同类合堆").Replace("到地面", "，与地面同类合堆");
                if (z.Ok && z.Verb == DropVerb.Transfer) z.Short = DropShortCopy.Merge;   // B64b1（S07 D11「合法合堆用「合堆」」）
                return z;
            }
            return DropIntent.No(Unsupported, fallThrough: true);
        }

        private DropIntent DropOnFuel(GameState s, ItemInstance head, string loc)
        {
            // B57a（Q981）：loc 为火堆键（首座为区 place，其余为火堆设施 ID），只投这一座
            if (IsWaterContainer(head) && !IsPot(head)) return DropIntent.Quiet();   // B61a2a（次要按 A）：瓶、壶拖到火堆卡面静默
            if (FireAt(s, loc) is not FireRef fr || fr.Place != s.Ground) return DropIntent.No("只能给当前营地的火堆投料");
            // 燃料区与加工位都是火堆的一部分：打火器落在上面同样是点火
            if (IsLighter(head)) return DropOnFire(s, new DropSource { Kind = DropSourceKind.Card }, head, loc);
            if (IsLiquid(head)) return DropIntent.No($"{ItemName(head.ItemId)}不能直接倒进火堆（不会产生净水，也不会灭火），请拖进锅里");
            // 燃料区只收木材；可加工的食材写明该拖到哪里（统一卡片案第 5 节：落点失败显示原因）
            if (head.ItemId != "wood" && (CanRoast(head.ItemId) || Config.Containers.Values.Any(c => c.StoredFoodIds.Contains(head.ItemId))))
                return DropIntent.No($"{ItemName(head.ItemId)}请拖到火堆的空加工位或锅的食材区；燃料区只收木材");
            if (head.ItemId != "wood" || head.InContainer || head.InFacility) return DropIntent.No(Unsupported);
            if (head.ReservedBy != null) return DropIntent.No("该物品已被预留");
            var fac = fr.Fac;
            var room = MaxWoodForFire(fac);
            if (room < 1) return DropIntent.No(FuelRoomText(fac));
            var max = Math.Min(room, CardBatchCount(s, head));
            return Instant(DropVerb.AddFuel, $"投放1木材，燃料+{Config.Fire.BurnMinutesPerWood}分钟",
                InstantRequest.AddFuel(1, head.InstanceId).AtFire(NullIfPlace(loc)), max);
        }

        /// <summary>
        /// 打火器落到火堆：松手重新校验，通过即开始绑定该实例的点火（v0.7 第 4.1 节），不再打开二次“开始”的预览。
        /// 校验与按钮入口是同一个 ActionRequest.Ignite(实例)，失败直接给出原因。
        /// </summary>
        private DropIntent IgniteFor(GameState s, ItemInstance lighter, string? fireKey = null)
        {
            var r = ActionRequest.Ignite(lighter.InstanceId, NullIfPlace(fireKey));
            var why = CanStart(s, r);
            return why != null
                ? DropIntent.No(why)
                : new DropIntent { Ok = true, Verb = DropVerb.Ignite, Label = $"松开后开始点火·{Config.Fire.IgniteMinutes}分钟", Action = r };
        }

        /// <summary>
        /// 火堆卡面与加工位：打火器 → 松手即点火；木材 → 投料；锅 → 放进空加工位；可直烤食材 → 放进空加工位烤制；
        /// 水 → 提示拖进锅（不产生净水、不灭火）；熟食 → 无处理配方。失败给原因，不回落成别的目标（统一卡片案第 5 节）。
        /// </summary>
        private DropIntent DropOnFire(GameState s, DropSource src, ItemInstance head, string loc, int? slot = null)
        {
            if (IsWaterContainer(head) && !IsPot(head) && !head.InStation) return DropIntent.Quiet();   // B61a2a（次要按 A）：瓶、壶拖到火堆卡面与加工位静默
            if (FireAt(s, loc) is not FireRef fr || fr.Place != s.Ground) return DropIntent.No("异地不能操作火堆");   // B57a（Q981）：只这一座
            if (src.Kind == DropSourceKind.Card && IsLighter(head) && !head.InFacility) return IgniteFor(s, head, loc);
            if (head.ItemId == "wood" && src.Kind == DropSourceKind.Card && !head.InFacility)
                // Q111：木材落在火堆／柴炉卡任何位置都是添加燃料，不默默改成煅烧。B32f（逐字稿 §1.5 Q393，取代 Q377、Q392 的煅烧附句）：
                // 不论两个加工位空闲、加工中或待取，落点预览、成功日志与容量拒绝都只说燃料；煅烧从中央加工菜单空加工位的「煅烧木炭」进入（B45 Q546）
                return DropOnFuel(s, head, loc);
            // B45（Q557）：明确加工位（中央加工菜单的工位落点）只看这一位、最多 1 份，真实落在该位；整卡落点仍原规则
            // B59a（§Q1028）：满位、明确位被占、已有锅、不接受该物（液体、木材、不可加工物、腐败物）静默；忙碌、异地、预留等原拒绝句保持
            var max = MaxPutInFireCore(s, head, out var why, slot, out var quiet, loc);
            if (why != null) return DropIntent.NoOrQuiet(why, quiet);
            var name = ItemName(head.ItemId);
            var req = (slot is int k ? InstantRequest.PutInFireSlot(head.InstanceId, k) : InstantRequest.PutInFire(head.InstanceId)).AtFire(NullIfPlace(loc));
            if (IsPot(head))
            {
                var dirty = PotLiquid(s, head.InstanceId) == "dirty_water";
                var food = PotFood(s, head.InstanceId).Count;
                var hint = dirty ? "，燃烧时自动烧水" : food > 0 ? $"，锅内食材{food}份{(PotLiquid(s, head.InstanceId) == null ? "（缺水，不加工）" : "")}" : "";
                var potIn = Instant(DropVerb.PutInFire, $"把{name}放进火堆加工位{hint}", req);
                potIn.Short = DropShortCopy.PotOnFire;   // B64b1（Q1068 后来补充：锅拖火堆「放上火堆」）
                return potIn;
            }
            var p = FireFoodProcess(head.ItemId)!;
            if (Groupable(head))
            {
                // BM5b2（Q606）：同组自动配批；明确加工位仍只放 1 份（组里最早有效到期那份）
                AsGroup(req, head);
                var gmax = slot.HasValue ? Math.Min(1, max) : Math.Min(FireFreeSlots(s, loc), GroupCount(s, head));
                return Instant(DropVerb.PutInFire, $"放1份{name}进火堆加工位直接{p.Name}（{p.HeatMinutes}分钟）", req, gmax);
            }
            return Instant(DropVerb.PutInFire, $"放1份{name}进火堆加工位直接{p.Name}（{p.HeatMinutes}分钟）",
                req, Math.Min(max, CardBatchCount(s, head)));
        }

        private bool IsLighter(ItemInstance i) => _items[i.ItemId].ToolTag == "lighter";

        /// <summary>锅的食材区：只收食材；水请拖到水量区。</summary>
        private DropIntent DropOnPotFood(GameState s, DropSource src, ItemInstance head, ItemInstance? pot)
        {
            if (pot == null || !IsPot(pot)) return DropIntent.No(Unsupported);
            if (head.InstanceId == pot.InstanceId) return DropIntent.No(Unsupported, fallThrough: true);
            // B61a2a（次要按 A）：水瓶、分量水壶拖到锅的食材区＝倒水（合法即倒，不合法静默）；
            // B61a2a 试玩修复 3（S10 Q1109／Q1142「普通合法松手即倒」）：整口锅拖到另一口锅的食材区同样倒水（原只认瓶壶，锅落这里无反应）
            if (src.Kind == DropSourceKind.Card && IsWaterContainer(head)) return PourDrop(s, head, pot) ?? DropIntent.Quiet();
            // B59a（§Q1028「不接受该物的槽」）：液体拖到食材区静默
            if (IsLiquid(head)) return DropIntent.Quiet();
            if (head.Owner == ItemInstance.ContainerOwner(pot.InstanceId)) return DropIntent.No(Unsupported, fallThrough: true);
            return DropFoodOnPot(s, head, pot);
        }

        private DropIntent DropOnPot(GameState s, DropSource src, ItemInstance head, ItemInstance? pot)
        {
            if (pot == null || !IsPot(pot)) return DropIntent.No(Unsupported);
            if (head.InstanceId == pot.InstanceId || head.Owner == ItemInstance.ContainerOwner(pot.InstanceId))
                return DropIntent.No(Unsupported, fallThrough: true);
            // B61a2a（S10 Q1142）：撤下「暂不支持锅与锅之间倒水」——锅里的水拖到另一口锅、瓶壶或整口锅拖到锅＝倒水（合法即倒，不合法静默）
            if (PourSourceOf(s, src, head) is ItemInstance pourSrc) return PourDrop(s, pourSrc, pot) ?? DropIntent.Quiet();
            if (src.Kind == DropSourceKind.PotChild) return DropIntent.No("先把它从原来的锅里取出来");
            if (!IsLiquid(head)) return DropFoodOnPot(s, head, pot);
            if (!PotConfig(pot).Accepts.Contains(head.ItemId)) return DropIntent.No(Unsupported);
            var grouped = Groupable(head);   // BM5b2（Q606）：拖放与按钮同一配批，可堆叠的水按同组合计
            var max = MaxFill(s, head, pot, out var reason, grouped ? GroupCount(s, head) : null);
            if (reason != null) return DropIntent.No(reason);
            var cfg = PotConfig(pot);
            var before = PotUnits(s, pot.InstanceId) * cfg.UnitMl * 100 / cfg.CapacityMl;
            var after = (PotUnits(s, pot.InstanceId) + 1) * cfg.UnitMl * 100 / cfg.CapacityMl;
            // 同种脏水追加会让整锅净化重新计时，预览写明（设施与烹饪案 5.2）
            var restart = BatchProcess(head.ItemId) != null && ProcessOf(s, pot) is FacilityProcess bp && bp.HeatDoneMinutes > 0
                ? $"；整锅净化进度{bp.HeatDoneMinutes}分钟清零重新计时" : "";
            return Instant(DropVerb.FillPot, $"装入1份{ItemName(head.ItemId)}，水量{before}%→{after}%{restart}",
                grouped ? AsGroup(InstantRequest.FillPot(head.InstanceId, pot.InstanceId), head) : InstantRequest.FillPot(head.InstanceId, pot.InstanceId), max);
        }

        /// <summary>食材落到锅（锅卡或锅食材区）：即时放进该锅的真实内容，不冒泡成火堆烤制（统一卡片案第 5 节）。</summary>
        private DropIntent DropFoodOnPot(GameState s, ItemInstance head, ItemInstance pot)
        {
            // BM5b1（S14 Q601）：已实际在火堆加工位里的食材拖到同一火源另一加工位的锅——明确移入锅（原子、0 分钟），其余仍按原“先取出再放进锅”
            if (head.InFacility && pot.InFacility && MoveToPotRequest(s, head, pot) is InstantRequest mv)
            {
                var block = MoveToPotBlocked(s, mv);
                if (block != null) return DropIntent.NoOrQuiet(block);
                return Instant(DropVerb.MoveToPot, MoveToPotLabel(mv.TargetSlot!.Value + 1), mv);   // BM7a（Q644）：落点只写同一短动作与真实目标
            }
            var group = Groupable(head);
            // B59a（§Q1028）：锅的食材槽已满、不接受该物（锅、腐败物、不能放进锅的物品）静默；忙碌、异地、预留、负重等原拒绝句保持
            var max = MaxPutFoodCore(s, head, pot, out var why, group ? GroupCount(s, head) : (int?)null, out var quiet);
            if (why != null) return DropIntent.NoOrQuiet(why, quiet);
            var req = InstantRequest.PutFoodInPot(head.InstanceId, pot.InstanceId);
            if (group) AsGroup(req, head);   // BM5b2（Q606）：同组自动配批
            return Instant(DropVerb.PutFood, $"放进{ItemName(pot.ItemId)}食材区（{PotFoodHint(s, pot)}）", req, max);
        }

        private DropIntent DropOnResource(GameState s, DropSource src, ItemInstance head, string nodeId)
        {
            if (!_res.TryGetValue(nodeId, out var res) || res.LocationId != s.CurrentLocation || !s.Resources[nodeId].Discovered)
                return IsWaterContainer(head) ? DropIntent.Quiet() : DropIntent.No("只能对当前地点已发现的资源点使用");
            // B61a1（S05 D6、S07 D6、Q1114 A）：空的或同种水且仍能装 100 毫升以上的水瓶、分量水壶、金属锅拖到可用散水源或营区净水配给处，
            // 合法松手直接开始原取水／领取行动（不再选容器、不二次确认）；只发瓶装水的补给点、满容器、水种不符、超 30 公斤等一律静默
            if (src.Kind == DropSourceKind.Card && IsWaterContainer(head))
            {
                if (!res.BulkWater) return DropIntent.Quiet();
                var draw = ActionRequest.DrawWater(nodeId, head.InstanceId);
                if (CanStart(s, draw) != null) return DropIntent.Quiet();
                return new DropIntent { Ok = true, Verb = DropVerb.DrawWater, Label = BulkVerb(res), Action = draw };
            }
            // Q137（S05 本轮章）：消防斧这类只在名单点合格的条件工具，拖到名单外的资源点明确提示没有加成（可用原工具或徒手），不暗换撬棍
            if (src.Kind == DropSourceKind.Card && !ToolQualifies(res, head) && IsConditionalTool(head.ItemId))
                return DropIntent.No("这件工具对该资源点没有加成");
            if (src.Kind != DropSourceKind.Card || !ToolQualifies(res, head))
                return DropIntent.No(Unsupported);
            if (!OnPlayer(head)) return DropIntent.No("先拾取工具");
            return PreviewFor(s, DropVerb.PreviewGatherTool, $"查看采集（使用这把{ItemName(head.ItemId)}）",
                ActionRequest.Gather(nodeId, head.InstanceId));
        }

        private DropIntent DropOnLocation(GameState s, DropSource src, ItemInstance head, string loc)
        {
            if (loc != s.CurrentLocation) return DropIntent.No("只能对当前地点操作");
            if (src.Kind != DropSourceKind.Card || !_locs[loc].CanBuildShelter) return DropIntent.No(Unsupported);
            // 原料拖至营地地点卡：列出营地设施配方（遮蔽棚、床垫、工坊）
            // B22e：野外固定火堆（group wild）在手工制作“设施建造”里选，营地本身已有火堆，不列在这里
            // B35a1（Q933①）：另加当前同地同区真实已有设施的相关配方，不另加徒手制造；提示句 Q969 A 定稿（R305）「查看可制作的配方」（原「查看营地设施」）
            return CandidatePreview(DropRecipeCandidates(s, new[] { head.ItemId }, true), "查看可制作的配方") ?? DropIntent.No(Unsupported);
        }

        private DropIntent DropOnSlot(GameState s, DropSource src, ItemInstance head, string recipeId, string itemId)
        {
            if (!_recipes.TryGetValue(recipeId, out var rc) || !rc.Inputs.ContainsKey(itemId)) return DropIntent.No(Unsupported);
            if (src.Kind != DropSourceKind.Card || head.ItemId != itemId) return DropIntent.No($"这个材料槽需要{ItemName(itemId)}");
            // 设施与锅里的物资是独立来源，普通制作不自动从加工中的内容物抽料，要先手动取出（统一卡片案第 6 节）
            if (head.InFacility) return DropIntent.No("火堆里的物品要先取出才能用于制作");
            if (head.InContainer || head.ReservedBy != null || IsSpoiled(s, head)) return DropIntent.No("这批材料不可用");
            return new DropIntent
            {
                Ok = true, Verb = DropVerb.PreviewRecipe, Label = $"指定这批{ItemName(itemId)}", Recipes = new List<string> { recipeId },
                Action = ActionRequest.Craft(recipeId), Short = DropShortCopy.RecipeSlot,   // B64b1（Q1068 A）

            };
        }
    }
}
