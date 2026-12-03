using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    public sealed partial class GameEngine
    {
        // ───────────────────────── 物品（搜集案 05） ─────────────────────────

        /// <summary>
        /// 已到期且不在受热保护中（Q16、S11 §10）：设施/锅里的新鲜食材实际完整受热一段后受本次加工保护，原 expiresAt 不再判腐败；
        /// 取出（进程移除）即按原 expiresAt 立即判断。保护不改写 ExpiresAt。
        /// </summary>
        public bool IsSpoiled(GameState s, ItemInstance i) =>
            IsSpoiledMatter(i) || i.ExpiresAt.HasValue && i.ExpiresAt.Value <= s.GameMinute && i.ShelfPausedMinutes == null && !IsHeatProtected(s, i);   // B51a：暂停保质的按 R，不按原截止

        /// <summary>该物品正受本次烹饪加工保护（只可能在火堆加工位或火堆里的锅中）。</summary>
        public bool IsHeatProtected(GameState s, ItemInstance i) =>
            (i.InFacility || i.InContainer) && AllProcesses(s).Any(p => p.HeatProtected && (p.TargetInstanceId == i.InstanceId || (p.InputInstanceIds?.Contains(i.InstanceId) ?? false)));

        /// <summary>
        /// 受保护且原保质期已过：取出后会立即腐败（界面提前写明后果）。
        /// B59b（S11 §Q1036、S06／S10 Q770 的 2026-11-24 补正「判定不采用开工前的旧到期时刻」）：实际开工即冻结真实余量（有 R）的原料越过旧截止仍是正余量，不在此列；
        /// 只剩 B59b 之前已在旧规则下越过原截止、迁移时没有正余量可冻结的旧档受热食材（沿原办法，见开发记录 B59b 遗留）。
        /// </summary>
        public bool PastExpiryButProtected(GameState s, ItemInstance i) =>
            i.ShelfPausedMinutes == null && i.ExpiresAt.HasValue && i.ExpiresAt.Value <= s.GameMinute && IsHeatProtected(s, i);

        public ItemInstance? FindItem(GameState s, int instanceId) => s.Items.FirstOrDefault(i => i.InstanceId == instanceId);

        /// <summary>
        /// 物品实际所在的根位置：随身或某地点。锅内物品取锅所在，设施内物品取设施所在地点（火堆 → 锅 → 水/食材，最多两层）。
        /// </summary>
        public string PlaceOf(GameState s, ItemInstance i)
        {
            var owner = i.Owner;
            for (var depth = 0; depth < 4; depth++)
            {
                if (ItemInstance.TryContainerId(owner, out var potId))
                {
                    var pot = FindItem(s, potId);
                    if (pot == null) return "";
                    owner = pot.Owner;
                    continue;
                }
                if (ItemInstance.TryFacilityId(owner, out var fid)) return FacilityLocation(fid) ?? "";
                // B51c2a1（Q872 B）：陶窑／净水台批内原料的根位置为设施所在区（不是地面 owner，不算地面来源）
                if (ItemInstance.TryStation(owner, out var splace, out _)) return splace;
                // 穿戴物在本人身上：根位置同该角色的随身（不占五卡，B3 H3）
                if (ItemInstance.TryEquip(owner, out var actorId, out _)) return ItemInstance.CarriedOwner(actorId);
                return owner;
            }
            return "";
        }

        /// <summary>一件物品连同全部后代（锅里的水与食材）的克重，每件只计一次。</summary>
        public int ItemGrams(GameState s, ItemInstance i)
        {
            var g = UnitGrams(i) * i.Count;   // BM5b2（Q610）：腐败物沿原物每份精确克重
            if (IsPot(i)) g += PotContents(s, i.InstanceId).Sum(c => ItemGrams(s, c));
            // B16 分量水壶：壶内水按 1 克/毫升计入，满壶 2.40 公斤（S10 X4“所有后代与水重量计一次”）
            if (i.LiquidMl > 0 && _items[i.ItemId].Canteen is CanteenConfig cc) g += (int)Math.Round(i.LiquidMl * cc.GramsPerMl);
            // 弹仓内弹药属于武器内容，计重一次（v0.5 §05）
            if (i.LoadedAmmo > 0 && i.LoadedAmmoId != null && _items.TryGetValue(i.LoadedAmmoId, out var ammo)) g += ammo.WeightGrams * i.LoadedAmmo;
            return g;
        }

        /// <summary>
        /// 主角本人的携重：随身物品与穿戴物（七槽）连同后代全部相加（S06 全系统更新目标 §1“穿戴与随身及后代重量全部相加”、B3 H3）。
        /// 20/30 公斤线按它判断；N/5 张卡另按 RootCardCount（不含穿戴）。
        /// </summary>
        public int CarriedGrams(GameState s) => CarriedGramsOf(s, GameState.PlayerId);

        /// <summary>某角色本人的携重：该角色随身 owner 与穿戴 owner 的物品连同后代（队友随身为 "carried:&lt;actorId&gt;"，本批没有队友物品）。</summary>
        public int CarriedGramsOf(GameState s, string actorId)
        {
            var carried = ItemInstance.CarriedOwner(actorId);
            return s.Items.Where(i => i.Owner == carried || i.IsWornBy(actorId)).Sum(i => ItemGrams(s, i));
        }

        /// <summary>主角身上的穿戴物合计克重（左栏悬停“含穿戴 x kg”）。</summary>
        public int WornGrams(GameState s, string actorId = GameState.PlayerId) =>
            s.Items.Where(i => i.IsWornBy(actorId)).Sum(i => ItemGrams(s, i));

        /// <summary>在主角身上：随身或主角穿戴（工具查找、维护对象等“本人可用”判断用，B3 H3）。</summary>
        public static bool OnPlayer(ItemInstance i) => i.IsCarried || i.IsWornBy(GameState.PlayerId);

        public bool IsOverweight(GameState s) => CarriedGrams(s) > Config.Carry.SoftGrams;

        // ───────────────────────── 随身五张根物品卡（S06 §8） ─────────────────────────

        /// <summary>随身最多几张根物品卡（配置 carry.maxRootCards，策划定 5）。</summary>
        public int MaxRootCards => Config.Carry.MaxRootCards;

        /// <summary>合堆键：同物品、同到期、同来源事件（与 Normalize 一致）。</summary>
        private static (string, int?, string?) StackKey(ItemInstance i) => (i.ItemId, i.ExpiresAt, MergeTag(i));

        /// <summary>
        /// 合堆键的来源部分：发放事件 ID；已鉴定的再带鉴定结果（R07 X3.4“合堆键纳入有效鉴定状态”，B18），已鉴定份不并回未鉴定的堆。
        /// 未鉴定时与原来完全相同（旧档、旧用例不变）。
        /// </summary>
        private static string? MergeTag(ItemInstance i)
        {
            var tag = i.Appraisal == null ? i.Source?.GrantEventId : (i.Source?.GrantEventId ?? "") + "|apr:" + i.Appraisal.Result;
            // B22：地牢奖励来源（封存白名单）不与同名外带物合堆；没有来源时与原来完全相同
            if (i.RewardOrigin != null) tag = (tag ?? "") + "|dr:" + i.RewardOrigin;
            // BM5b2（Q610）：腐败物合堆须同每份克重与继承的原单堆上限
            if (i.SpoiledUnitGrams.HasValue) tag = (tag ?? "") + $"|sp:{i.SpoiledUnitGrams.Value}:{i.SpoiledStackMax ?? 1}";
            // B22b（Q168）：用过的修补包单独成堆（堆叠上限 1），满包仍按原键合堆
            return i.IsUsedFieldPatch ? (tag ?? "") + "|pu:" + i.InstanceId : tag;
        }

        /// <summary>
        /// 真实批次键（Q24，S06 X4）：到期 + 来源（发放事件，与合堆键同一字段）+ 预留状态 + 鉴定状态（B18 存档 30 起有 appraisalRecord；
        /// 未鉴定的不带这一段，与 B1-H2 时的键相同）。形如“1500|grant:7|”“-||r”“-|substance-b3-w9||apr:ordinary_no_effect”。
        /// </summary>
        public static string BatchKeyOf(ItemInstance i) =>
            $"{(i.ExpiresAt.HasValue ? i.ExpiresAt.Value.ToString() : "-")}|{i.Source?.GrantEventId ?? ""}|{(i.ReservedBy != null ? "r" : "")}"
            + (i.Appraisal != null ? "|apr:" + i.Appraisal.Result : "")   // B18：鉴定状态进真实批次键（S06 X4、R07 X3.4）
            + (i.RewardOrigin != null ? "|dr:" + i.RewardOrigin : "")   // B22：地牢奖励来源（R03 D7.1）
            + (i.SpoiledUnitGrams.HasValue ? $"|sp:{i.SpoiledUnitGrams.Value}:{i.SpoiledStackMax ?? 1}" : "")   // BM5b2（Q610）：腐败物按每份克重与原单堆上限分批
            + (i.IsUsedFieldPatch ? "|pu:" + i.InstanceId : "")   // B22b（Q168）：用过的修补包各自一批
            + (i.ShelfPausedMinutes is int r ? "|p:" + r : "");   // B51a（S08 B51 Q724）：保护份额按各自 R 分批（只读明细边界，不改合堆与卡位）

        /// <summary>
        /// 某处同一物品的真实批次（Q24）：最早到期在前、无保质在后，同期限按批内最小实例号稳定排序。每批列出全部堆、合计份数、
        /// 是否预留、是否已腐败；只读，不合并、不改占格（占格仍按 RootCardsOf 的合堆键计）。
        /// </summary>
        public List<ItemBatch> BatchesOf(GameState s, string owner, string itemId) =>
            s.Items.Where(i => i.Owner == owner && i.ItemId == itemId)
                .GroupBy(BatchKeyOf)
                .Select(g =>
                {
                    var stacks = g.OrderBy(i => i.InstanceId).ToList();
                    var head = stacks[0];
                    return new ItemBatch
                    {
                        Key = g.Key,
                        ItemId = itemId,
                        Owner = owner,
                        ExpiresAt = head.ExpiresAt,
                        GrantEventId = head.Source?.GrantEventId,
                        Reserved = head.ReservedBy != null,
                        Spoiled = stacks.All(i => IsSpoiled(s, i)),
                        Count = stacks.Sum(i => i.Count),
                        Stacks = stacks,
                    };
                })
                .OrderBy(b => b.ExpiresAt ?? int.MaxValue)
                .ThenBy(b => b.Stacks[0].InstanceId)
                .ToList();

        /// <summary>默认批次（Q24“默认指向最前合法可用批次”）：最前一个未预留、未腐败的批；都不可用时取最前未预留的，再不行取最前一批。</summary>
        public static ItemBatch? DefaultBatch(IList<ItemBatch> batches) =>
            batches.FirstOrDefault(b => b.Usable) ?? batches.FirstOrDefault(b => !b.Reserved) ?? batches.FirstOrDefault();

        /// <summary>
        /// 随身根物品卡数（开发假设 H1）：可堆叠物品按合堆键分批，每批 ceil(数量/堆叠上限) 张；工具/武器/锅每件 1 张（锅连同内容、
        /// 武器连同弹仓都只算 1 张）。制作预留临时拆出的堆仍按所在批次合计，不算新卡。
        /// </summary>
        public int RootCardCount(GameState s) => RootCardsAfter(s, null, 0, null, 0);

        /// <summary>
        /// 一次转移后的随身根卡数（只读预演，H2）：add 为将进入随身的物品（addCount 份；锅/工具等整件进入时按 1 张），
        /// remove 为将离开随身的物品（removeCount 份）。
        /// </summary>
        public int RootCardsAfter(GameState s, ItemInstance? add, int addCount, ItemInstance? remove, int removeCount) =>
            RootCardsAfterOf(s, GameState.PlayerId, add, addCount, remove, removeCount);

        /// <summary>某角色（队友随身 owner 为 carried:&lt;id&gt;）一次转移后的随身根卡数；口径同主角（B10 交接与队友换装）。</summary>
        public int RootCardsAfterOf(GameState s, string actorId, ItemInstance? add, int addCount, ItemInstance? remove, int removeCount)
        {
            var owner = ItemInstance.CarriedOwner(actorId);
            var stacks = new Dictionary<(string, int?, string?), (int n, int cap)>();
            var singles = 0;
            foreach (var i in s.Items.Where(i => i.Owner == owner))
            {
                var n = i.Count;
                if (remove != null && i.InstanceId == remove.InstanceId) n -= Math.Min(n, removeCount);
                if (n <= 0) continue;
                if (StacksAsBatch(i)) AddStack(stacks, i, n);
                else singles++;
            }
            if (add != null && addCount > 0 && add.Owner != owner)
            {
                if (StacksAsBatch(add)) AddStack(stacks, add, addCount);
                else singles++;
            }
            return singles + CardsOfStacks(stacks);
        }

        /// <summary>根卡计数用：按合堆键累加份数，并记该键的单堆上限（腐败物为实例继承的原上限，BM5b2 Q610）。</summary>
        private void AddStack(Dictionary<(string, int?, string?), (int n, int cap)> stacks, ItemInstance i, int n)
        {
            var k = StackKey(i);
            var had = stacks.TryGetValue(k, out var c) ? c.n : 0;
            stacks[k] = (had + n, StackMaxOf(i));
        }

        private static int CardsOfStacks(Dictionary<(string, int?, string?), (int n, int cap)> stacks) =>
            stacks.Values.Sum(v => (v.n + Math.Max(1, v.cap) - 1) / Math.Max(1, v.cap));

        private bool StacksAsBatch(ItemInstance i) => IsStackableInst(i) && !IsPot(i);

        /// <summary>这次进入随身后根卡数是否允许：不超过上限；旧档已超限时不得再增加（S06 §8）。</summary>
        public bool RootCardsAllow(GameState s, int after) => after <= Math.Max(MaxRootCards, RootCardCount(s));

        /// <summary>某角色随身根卡数（B10）。</summary>
        public int RootCardCountOf(GameState s, string actorId) => RootCardsAfterOf(s, actorId, null, 0, null, 0);

        /// <summary>某角色这次进入随身后根卡数是否允许（旧档已超限时不得再增加）。</summary>
        public bool RootCardsAllowOf(GameState s, string actorId, int after) => after <= Math.Max(MaxRootCards, RootCardCountOf(s, actorId));

        /// <summary>“随身卡位已满（5/5张），……”拒绝原因。</summary>
        public string RootCardsFullText(GameState s) =>
            $"随身卡位已满（{RootCardCount(s)}/{MaxRootCards}张）：会多出一张新卡，请先放下或用掉一张";

        /// <summary>
        /// 从某处取 1..upTo 份进随身时，按根卡上限最多能取几份（单调：份数越多卡数不减）。整件物品（锅、工具、武器）为 0 或 1。
        /// </summary>
        public int MaxIntoCarriedByCards(GameState s, ItemInstance inst, int upTo)
        {
            if (upTo <= 0) return 0;
            if (!StacksAsBatch(inst)) return RootCardsAllow(s, RootCardsAfter(s, inst, 1, null, 0)) ? Math.Min(1, upTo) : 0;
            var lo = 0;
            var hi = upTo;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (RootCardsAllow(s, RootCardsAfter(s, inst, mid, null, 0))) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>随身根卡超过上限（旧档或调试物资）：需要在安全空闲时整理（S06 §8、开发假设 H3）。</summary>
        public bool CarriedOverflow(GameState s) => RootCardCount(s) > MaxRootCards;

        /// <summary>
        /// 现在能否做超额整理：安全空闲——未死亡、无战斗/敌踪、无主/子行动（含暂停）、无未读对白。战斗/移动/子行动中先保留原状，
        /// 等安全空闲再整理（S06 §8）。
        /// </summary>
        public bool OverflowResolvable(GameState s) =>
            !s.Progress.Dead && s.Battle == null && s.Main == null && s.Sub == null && !DialogueLocked(s);

        /// <summary>超额整理窗列出的随身根物品（未预留的随身实例，按卡片顺序）。</summary>
        public List<ItemInstance> CarriedRootItems(GameState s) =>
            s.Items.Where(i => i.IsCarried && i.ReservedBy == null).OrderBy(i => i.InstanceId).ToList();

        /// <summary>只保留这些随身实例时的根卡数（同批多堆合计、按堆叠上限折算）。</summary>
        public int RootCardsOf(GameState s, IEnumerable<int> instanceIds)
        {
            var ids = new HashSet<int>(instanceIds);
            var stacks = new Dictionary<(string, int?, string?), (int n, int cap)>();
            var singles = 0;
            foreach (var i in s.Items.Where(i => i.IsCarried && ids.Contains(i.InstanceId)))
            {
                if (StacksAsBatch(i)) AddStack(stacks, i, i.Count);
                else singles++;
            }
            return singles + CardsOfStacks(stacks);
        }

        /// <summary>
        /// 超额整理（S06 §8、开发假设 H3）：玩家明确选择保留的随身实例（合计不超过上限），其余一次性原子移到当前地面；
        /// 不删除、不自动合错批次、不随机丢物。仅安全空闲、确实超额时可用；校验失败什么都不变。带 requestId 幂等。
        /// </summary>
        public ActionResult ResolveCarriedOverflow(GameState s, IList<int> keepInstanceIds, string? requestId = null)
        {
            if (SeenRequest(s, requestId)) return ActionResult.Repeated();
            if (!CarriedOverflow(s)) return ActionResult.Fail($"随身没有超过{MaxRootCards}张卡，不需要整理");
            if (!OverflowResolvable(s)) return ActionResult.Fail("现在不能整理随身物品：请先结束战斗、行动或对话");
            var roots = CarriedRootItems(s);
            var keep = new HashSet<int>(keepInstanceIds);
            if (keep.Any(id => roots.All(i => i.InstanceId != id))) return ActionResult.Fail("选择的物品已不在随身");
            var cards = RootCardsOf(s, keep);
            if (cards > MaxRootCards) return ActionResult.Fail($"保留{cards}张，超过{MaxRootCards}张上限");
            var here = s.Ground;
            var moved = roots.Where(i => !keep.Contains(i.InstanceId)).ToList();
            if (moved.Any(i => IsLocked(s, i))) return ActionResult.Fail("行动占用：有物品正被行动使用");
            foreach (var i in moved) i.Owner = here;
            Normalize(s, here);
            Normalize(s, ItemInstance.Carried);
            RememberRequest(s, requestId);
            var names = moved.GroupBy(i => i.ItemId).Select(g => $"{ItemName(g.Key)}×{g.Sum(i => i.Count)}");
            Emit(s, GameEventKind.Info, $"整理随身：保留{RootCardCount(s)}张卡，{string.Join("、", names)}放到{ZoneName(s, here)}地面。");
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>
        /// 随身与（可选）当前地面的物品；includeContainers 时也包括这些位置（含当前火堆里）锅中的水（饮用、引导统计用）。
        /// 设施与锅里的食材是独立来源，不在这里自动取用（统一卡片案第 6 节）。
        /// </summary>
        public IEnumerable<ItemInstance> Accessible(GameState s, bool allowGround, bool includeContainers = false) =>
            s.Items.Where(i =>
            {
                if (i.InFacility) return false;
                if (i.InContainer)
                {
                    if (!includeContainers || !IsLiquid(i)) return false;
                    var place = PlaceOf(s, i);
                    return place == ItemInstance.Carried || (allowGround && place == s.Ground);
                }
                return i.IsCarried || (allowGround && i.Owner == s.Ground);
            });

        /// <summary>
        /// 可消耗批次：到期时间升序 → 同批次随身优先（锅内水按锅所在） → 实例 ID 升序。配方与投料不取锅内物品；
        /// 锅里的水已全部被水煮预留时不可取。
        /// </summary>
        public List<ItemInstance> UsableBatches(GameState s, string itemId, bool allowGround, bool includeContainers = false) =>
            Accessible(s, allowGround, includeContainers)
                .Where(i => i.ItemId == itemId && i.ReservedBy == null && !IsSpoiled(s, i))
                .Where(i => i.LoanSlot == null)   // 借用矛不能作配方材料或燃料（A11 §7）
                .Where(i => !i.InContainer || PotFreeWaterUnits(s, i) > 0)
                .OrderBy(i => EffectiveExpiry(s, i) ?? int.MaxValue)   // B51a：暂停保质的按 C＋R（实际可用批次本就不含预留中的保护份）
                .ThenBy(i => PlaceOf(s, i) == ItemInstance.Carried ? 0 : 1)
                .ThenBy(i => i.InstanceId)
                .ToList();

        public int AvailableCount(GameState s, string itemId, bool allowGround, bool includeContainers = false) =>
            UsableBatches(s, itemId, allowGround, includeContainers).Sum(i => i.Count);

        public bool IsLocked(GameState s, ItemInstance i) =>
            (s.Main != null && s.Main.LockedItemIds.Contains(i.InstanceId)) || (s.Sub != null && s.Sub.LockedItemIds.Contains(i.InstanceId))
            || (s.StashedWork != null && s.StashedWork.LockedItemIds.Contains(i.InstanceId));   // B41b Q472：暂存原工作的工具锁仍生效

        // ───────────────────────── 金属锅（拖拽与容器案 6） ─────────────────────────

        public bool IsPot(ItemInstance i) => _items[i.ItemId].ContainerId != null;

        public ContainerConfig PotConfig(ItemInstance pot) => Config.Containers[_items[pot.ItemId].ContainerId!];

        /// <summary>锅里的全部直接内容（水与食材）。</summary>
        public List<ItemInstance> PotContents(GameState s, int potId)
        {
            var owner = ItemInstance.ContainerOwner(potId);
            return s.Items.Where(i => i.Owner == owner).OrderBy(i => i.InstanceId).ToList();
        }

        public bool IsLiquidItem(string itemId) => _items.TryGetValue(itemId, out var c) && c.UnitVolumeMl.HasValue;
        public bool IsLiquid(ItemInstance i) => IsLiquidItem(i.ItemId);

        /// <summary>锅里的水（液体与食材是两个容量维度）。</summary>
        public List<ItemInstance> PotLiquids(GameState s, int potId) => PotContents(s, potId).Where(IsLiquid).ToList();

        /// <summary>锅里的食材：按放入顺序、再按实例 ID；每份单独一个实例，各占一个食材位。</summary>
        public List<ItemInstance> PotFood(GameState s, int potId) =>
            PotContents(s, potId).Where(i => !IsLiquid(i) && !IsPotAux(s, i)).OrderBy(i => i.PlacedOrder ?? int.MaxValue).ThenBy(i => i.InstanceId).ToList();

        /// <summary>锅里水的份数（每份 500 毫升）。</summary>
        public int PotUnits(GameState s, int potId) => PotLiquids(s, potId).Sum(i => i.Count);

        /// <summary>锅内液体种类；无水为 null。同一锅只允许一种水。</summary>
        public string? PotLiquid(GameState s, int potId) => PotLiquids(s, potId).FirstOrDefault()?.ItemId;

        /// <summary>水量标签，如“脏水50%·500/1000毫升”；空锅为“空锅0%·0/1000毫升”。</summary>
        public string PotLabel(GameState s, ItemInstance pot)
        {
            var c = PotConfig(pot);
            var units = PotUnits(s, pot.InstanceId);
            var liquid = PotLiquid(s, pot.InstanceId);
            var ml = units * c.UnitMl;
            var pct = c.CapacityMl > 0 ? ml * 100 / c.CapacityMl : 0;
            return $"{(liquid == null ? "空锅" : ItemName(liquid))}{pct}%·{ml}/{c.CapacityMl}毫升";
        }

        /// <summary>
        /// 随身、成色（当前/最大）最高且耐久足够一次磨损的指定标签工具，平手取实例 ID 小者（v0.6 起各实例最大耐久不同，按比例比较）。
        /// </summary>
        public ItemInstance? BestTool(GameState s, string toolTag) =>
            s.Items.Where(i => OnPlayer(i) && i.ReservedBy == null && _items[i.ItemId].ToolTag == toolTag && HasWear(i, ToolWear(toolTag)))
                .OrderByDescending(Condition)
                .ThenBy(i => i.InstanceId)
                .FirstOrDefault();

        /// <summary>
        /// 资源点的自动候选工具（Q121，S05 本轮章“未显式选时沿原合法随身工具自动候选规则”）：本人随身或已装备、未预留、够一次磨损、
        /// 对本行合格（新表按物品 ID：石刀/简易斧/撬棍；旧 20 条按原标签）的实例里成色最高者，平手取实例 ID 小者。没有合格工具或本行无工具为 null。
        /// </summary>
        public ItemInstance? BestToolFor(GameState s, ResourceConfig res) => res.ToolBonus == null ? null :
            s.Items.Where(i => OnPlayer(i) && i.ReservedBy == null && ToolQualifies(res, i) && HasWear(i, GatherWear))
                .OrderByDescending(Condition)
                .ThenBy(i => i.InstanceId)
                .FirstOrDefault();

        /// <summary>
        /// 本人随身或已装备、对该资源点合格且现在可用的工具，每种物品取自动候选同序的第一件（B13a2，Q137：界面“改用消防斧开始”，
        /// 已装备在武器页的消防斧也能明确指定）。
        /// </summary>
        public List<ItemInstance> QualifiedToolChoices(GameState s, ResourceConfig res) => res.ToolBonus == null ? new List<ItemInstance>() :
            s.Items.Where(i => OnPlayer(i) && i.ReservedBy == null && !IsLocked(s, i) && ToolQualifies(res, i) && HasWear(i, GatherWear))
                .OrderByDescending(Condition)
                .ThenBy(i => i.InstanceId)
                .GroupBy(i => i.ItemId)
                .Select(g => g.First())
                .ToList();

        /// <summary>这件实例对该资源点是否是合格工具（只看物品 ID/旧标签，不按类别猜）。</summary>
        public bool ToolQualifies(ResourceConfig res, ItemInstance it) =>
            res.ToolBonus != null && res.ToolBonus.Qualifies(it.ItemId, _items[it.ItemId].ToolTag);

        /// <summary>资源点合格工具的显示名（“石刀”“撬棍”“石刀或撬棍”）；本行无工具为 null。</summary>
        public string? QualifiedToolNames(ResourceConfig res)
        {
            if (res.ToolBonus == null) return null;
            var ids = res.ToolBonus.ItemIds.Count > 0 ? res.ToolBonus.ItemIds
                : Config.Items.Where(i => i.ToolTag == res.ToolBonus.ToolTag).Select(i => i.Id).ToList();
            return ids.Count == 0 ? null : string.Join("或", ids.Select(ItemName));
        }

        /// <summary>该标签工具一次成功使用的磨损：打火器按点火磨损，锅不按次磨损（按加工），其余按采集磨损。</summary>
        public double ToolWear(string toolTag) => toolTag == "lighter" ? LighterWear : toolTag == "pot" ? 0 : GatherWear;

        public ItemInstance? CarriedTool(GameState s, string toolTag) => BestTool(s, toolTag);

        /// <summary>同地全部可用的某标签工具（随身在前，再按实例 ID），供界面让玩家选定。</summary>
        public List<ItemInstance> AccessibleTools(GameState s, string toolTag) =>
            s.Items.Where(i => (OnPlayer(i) || i.Owner == s.Ground) && i.ReservedBy == null && !IsLocked(s, i)
                               && _items[i.ItemId].ToolTag == toolTag && HasWear(i, ToolWear(toolTag)))
                .OrderBy(i => OnPlayer(i) ? 0 : 1)
                .ThenBy(i => i.InstanceId)
                .ToList();

        /// <summary>
        /// B51a（Q701.3）生产催化工具：同 AccessibleTool 的来源与排序，但耐久资格为真实 D&gt;0（不要求够一次磨损）；点火等非生产用途仍用 AccessibleTool。
        /// </summary>
        public ItemInstance? AccessibleProductionTool(GameState s, string toolTag) =>
            s.Items.Where(i => (OnPlayer(i) || i.Owner == s.Ground) && i.ReservedBy == null && !IsLocked(s, i)
                               && _items[i.ItemId].ToolTag == toolTag && ProductionToolUsable(i))
                .OrderBy(i => OnPlayer(i) ? 0 : 1)
                .ThenByDescending(Condition)
                .ThenBy(i => i.InstanceId)
                .FirstOrDefault();

        /// <summary>同地可用的催化工具：随身优先，其次当前地面（锅位视为地面）；未预留、未被锁定、耐久足够。</summary>
        public ItemInstance? AccessibleTool(GameState s, string toolTag) =>
            s.Items.Where(i => (OnPlayer(i) || i.Owner == s.Ground) && i.ReservedBy == null && !IsLocked(s, i)
                               && _items[i.ItemId].ToolTag == toolTag && HasWear(i, ToolWear(toolTag)))
                .OrderBy(i => OnPlayer(i) ? 0 : 1)
                .ThenByDescending(Condition)
                .ThenBy(i => i.InstanceId)
                .FirstOrDefault();

        /// <summary>按消耗顺序（UsableBatches：最早有效到期、随身优先、实例号）预留指定数量，必要时拆堆，返回预留实例 ID。BM5b2（Q606）起不再有手工指定批次。</summary>
        private List<int> Reserve(GameState s, string itemId, int count, int actionId)
        {
            var ids = new List<int>();
            var left = count;
            var batches = UsableBatches(s, itemId, true);
            foreach (var b in batches)
            {
                if (left <= 0) break;
                var take = Math.Min(left, b.Count);
                if (take == b.Count)
                {
                    b.ReservedBy = actionId;
                    ids.Add(b.InstanceId);
                }
                else
                {
                    var n = SplitOff(s, b, take);
                    n.ReservedBy = actionId;
                    ids.Add(n.InstanceId);
                }
                left -= take;
            }
            if (left > 0) throw new InvalidOperationException($"预留 {itemId} 数量不足");
            return ids;
        }

        /// <summary>
        /// 从一堆拆出 take 份成为新实例（全部拆堆点共用，B50a Q711-A02）：新实例沿原实例全部字段、换新实例号、份数 take，留堆减同量；
        /// 腐败物来源账按原物 ID 升序先分已知再分未知，子堆只拿到本次份额，不复制整张账。返回新实例（已加入物品表，未改归属、未合堆）。
        /// </summary>
        public ItemInstance SplitOff(GameState s, ItemInstance donor, int take)
        {
            var part = TakeOrigins(donor, take);
            donor.Count -= take;
            var n = donor.Clone();
            n.InstanceId = s.NextInstanceId++;
            n.Count = take;
            n.SpoiledOrigins = part;
            s.Items.Add(n);
            return n;
        }

        private void ConsumeOne(GameState s, ItemInstance inst)
        {
            TakeOrigins(inst, 1);   // B50a（Q711）：消耗的那份先按已知扣账，余下账不超过余下份数
            inst.Count -= 1;
            if (inst.Count <= 0) s.Items.Remove(inst);
        }

        private void MoveItems(GameState s, ItemInstance inst, int count, string newOwner)
        {
            // 锅内物品的归属是锅本身，随锅一起走；离开设施与锅的物品清掉放入序号
            var intoHolder = newOwner.StartsWith(ItemInstance.ContainerPrefix) || newOwner.StartsWith(ItemInstance.FacilityPrefix);
            if (count >= inst.Count)
            {
                inst.Owner = newOwner;
                if (!intoHolder) inst.PlacedOrder = null;
            }
            else
            {
                var n = SplitOff(s, inst, count);
                n.Owner = newOwner;
                if (!intoHolder) n.PlacedOrder = null;
            }
            Normalize(s, newOwner);
        }

        /// <summary>把一份（数量 1）移入设施或锅：整堆只剩 1 份时直接改归属，否则拆出新实例。返回移入的实例。</summary>
        private ItemInstance MoveOne(GameState s, ItemInstance inst, string newOwner)
        {
            ItemInstance moved;
            if (inst.Count <= 1)
            {
                inst.Owner = newOwner;
                moved = inst;
            }
            else
            {
                moved = SplitOff(s, inst, 1);
                moved.Owner = newOwner;
            }
            moved.PlacedOrder = s.NextProcessSeq++;
            return moved;
        }

        /// <summary>
        /// 生成物品到指定位置。工具与武器逐件生成：最大耐久按区间以 0.1 精度抽一次（v0.6 §05），新制品当前=最大，
        /// scavenged（拾荒箱子产出）再乘 0.6—1.0 成色；易腐品按生成时刻记录 expiresAt。
        /// 装备另按来源 origin 抽品质与附加词条（A05 §4，B4 H4）：scavenged 且未指定来源时按 equipment.scavengedResourceOrigin；
        /// 没写概率的来源（开局、开发箱、掉落、剧情等）为白色。返回新生成的实例。
        /// </summary>
        public List<ItemInstance> CreateItems(GameState s, string itemId, int count, string owner, bool scavenged = false, ItemSource? source = null, string? origin = null,
            int? expiresCap = null, string? rewardOrigin = null)
        {
            var made = new List<ItemInstance>();
            if (count <= 0) return made;
            var cfg = _items[itemId];
            if (scavenged && origin == null && Config.Equipment.ScavengedResourceOrigin != "") origin = Config.Equipment.ScavengedResourceOrigin;
            // 设施与锅里的食材每份各占一位，逐份生成，不合堆
            var single = !cfg.IsStackable || ItemInstance.TryFacilityId(owner, out _) || (owner.StartsWith(ItemInstance.ContainerPrefix) && !cfg.UnitVolumeMl.HasValue);
            if (single)
            {
                for (var k = 0; k < count; k++) made.Add(NewSingle(s, itemId, owner, scavenged, source, origin, null));
                foreach (var m in made) { m.ExpiresAt = CapExpiry(m.ExpiresAt, expiresCap); m.RewardOrigin = rewardOrigin; StampShelfFull(s, m); }   // B58（Q1000）：本批完整保鲜时长
                return made;
            }
            var stack = new ItemInstance
            {
                InstanceId = s.NextInstanceId++,
                ItemId = itemId,
                Count = count,
                Owner = owner,
                ExpiresAt = CapExpiry(cfg.ShelfLifeMinutes.HasValue ? s.GameMinute + cfg.ShelfLifeMinutes.Value : (int?)null, expiresCap),
                Source = source?.Clone(),
                RewardOrigin = rewardOrigin,
            };
            StampShelfFull(s, stack);   // B58（S06 Q1000）：新生成可腐败批次从100%开始，记本批实际分配的完整保鲜时长
            InitFieldPatch(stack, cfg);   // B22b：新包满耐久
            s.Items.Add(stack);
            made.Add(stack);
            Normalize(s, owner);
            return made;
        }

        /// <summary>
        /// 成品保质“不晚于最早原料截止”（B16，S11 X4、R06 X4：口粮棒、应急恢复剂）：有上限时取 min(自身保质, 上限)；
        /// 自身无保质但原料有截止时取原料截止（不让非热组装把临期原料变新）。
        /// </summary>
        private static int? CapExpiry(int? own, int? cap) => cap == null ? own : own == null ? cap : Math.Min(own.Value, cap.Value);

        /// <summary>逐件生成一个实例：随机最大耐久 → 拾荒成色 → 品质与词条（durable 调整最大耐久）。抽随机数顺序固定，读档不重抽。</summary>
        private ItemInstance NewSingle(GameState s, string itemId, string owner, bool scavenged, ItemSource? source, string? origin, string? forcedQuality)
        {
            var cfg = _items[itemId];
            var inst = new ItemInstance
            {
                InstanceId = s.NextInstanceId++,
                ItemId = itemId,
                Count = 1,
                Owner = owner,
                ExpiresAt = cfg.ShelfLifeMinutes.HasValue ? s.GameMinute + cfg.ShelfLifeMinutes.Value : (int?)null,
                PlacedOrder = cfg.IsStackable ? s.NextProcessSeq++ : (int?)null,
                Source = source?.Clone(),
            };
            StampShelfFull(s, inst);   // B58（S06 Q1000）：本批完整保鲜时长
            double condition = 1;
            if (cfg.HasDurability)
            {
                inst.MaxDurability = RollMaxDurability(s, cfg);
                if (scavenged) condition = RollCondition(s);
                inst.Durability = scavenged ? inst.MaxDurability * condition : inst.MaxDurability;
            }
            InitFieldPatch(inst, cfg);
            ApplyQuality(s, inst, cfg, origin, condition, forcedQuality);
            var w = Weapon(itemId);
            if (w != null && w.UsesMagazine) inst.LoadedAmmoId = w.AmmoId;
            s.Items.Add(inst);
            return inst;
        }

        /// <summary>
        /// 同物品、同到期时间且同来源（R07 活性物质的发放事件）、未预留的实例合堆，超过堆叠上限分为新堆。
        /// 设施里的物品与锅里的食材每份占一个位，不合堆（否则两根会合成“一堆占一位”）；锅里的水照常合堆。
        /// </summary>
        private void Normalize(GameState s, string owner)
        {
            if (ItemInstance.TryFacilityId(owner, out _)) return;
            var inPot = owner.StartsWith(ItemInstance.ContainerPrefix);
            var groups = s.Items
                .Where(i => i.Owner == owner && i.ReservedBy == null && !IsLocked(s, i) && IsStackableInst(i) && (!inPot || IsLiquid(i)))   // B22b：行动锁住的堆（修补包）不参与合堆
                .GroupBy(i => (i.ItemId, i.ExpiresAt, MergeTag(i), i.ShelfPausedMinutes))   // B51a：剩余 R 不同的保护份不合堆（不丢 R）
                .ToList();
            foreach (var g in groups)
            {
                var list = g.OrderBy(i => i.InstanceId).ToList();
                var max = StackMaxOf(list[0]);   // BM5b2：腐败物按继承的原单堆上限（同键必同上限）
                var total = list.Sum(i => i.Count);
                var needed = (total + max - 1) / max;
                if (list.Count == needed && list.Take(needed - 1).All(i => i.Count == max)) continue;
                // B50a（Q711-A02）：同组来源账先汇总（每堆只计不超过本堆份数的已知量），重排后按堆序逐堆先分已知再分未知
                Dictionary<string, int>? pool = null;
                foreach (var inst in list)
                {
                    pool = MergeOrigins(pool, TakeOriginsFrom(inst.SpoiledOrigins, inst.Count));
                    inst.SpoiledOrigins = null;
                }
                foreach (var inst in list)
                {
                    var take = Math.Min(max, total);
                    inst.Count = take;
                    total -= take;
                }
                foreach (var inst in list.Where(i => i.Count <= 0)) s.Items.Remove(inst);
                foreach (var inst in list.Where(i => i.Count > 0)) inst.SpoiledOrigins = TakeOriginsFrom(pool, inst.Count);
                while (total > 0)
                {
                    var take = Math.Min(max, total);
                    var tmpl = list[0];
                    s.Items.Add(new ItemInstance
                    {
                        SpoiledOrigins = TakeOriginsFrom(pool, take),
                        InstanceId = s.NextInstanceId++,
                        ItemId = tmpl.ItemId,
                        Count = take,
                        Owner = owner,
                        ExpiresAt = tmpl.ExpiresAt,
                        Source = tmpl.Source?.Clone(),
                        Appraisal = tmpl.Appraisal?.Clone(),
                        RewardOrigin = tmpl.RewardOrigin,
                        Durability = tmpl.Durability,   // B22b：满修补包的包耐久随堆复制
                        MaxDurability = tmpl.MaxDurability,
                        SpoiledFrom = tmpl.SpoiledFrom,   // BM5b2：腐败物元数据随堆复制
                        SpoiledUnitGrams = tmpl.SpoiledUnitGrams,
                        SpoiledStackMax = tmpl.SpoiledStackMax,
                        ShelfPausedMinutes = tmpl.ShelfPausedMinutes,   // B51a：同组同 R
                        ShelfFullMinutes = tmpl.ShelfFullMinutes,   // B58：本批完整保鲜时长随堆复制
                    });
                    total -= take;
                }
            }
        }

        // ───────────────────────── 世界（地图案 04–07） ─────────────────────────

        /// <summary>
        /// 到达地点：标记已访问；先做 v3 地图到达事务（公开地点自动 100、c02/r02 接触事实、门槛重判，B11），再揭示进入即显示
        /// 与揭示度已到的资源点（B12：96 条增量资源与旧 20 条同一张资源表；公开地点到访 100 时揭它 100% 的资源点，H6）。
        /// 返回新发现的资源点 ID；mapNotes 收集给日志的地图短语。
        /// </summary>
        private List<string> Visit(GameState s, string locationId, List<string>? mapNotes = null)
        {
            var ls = s.Locations[locationId];
            ls.Visited = true;
            ls.Discovered = true;
            var notes = ArriveMap(s, locationId);
            var revealed = new List<string>();
            foreach (var r in Config.Resources.Where(r => r.LocationId == locationId))
            {
                var rs = s.Resources[r.NodeId];
                if (rs.Discovered || !ResourceUnlocked(s, r)) continue;   // B13b：有领取资格才显示（工坊首次支援包）
                // B13c（Q122）：守卫战利品箱在本代守卫胜利后到这里即显示
                if (r.RevealOnVisit || (r.RevealAt.HasValue && r.RevealAt.Value <= ls.Progress) || (r.RevealInstanceFact != null && InstanceConditionMet(s, r)))
                {
                    rs.Discovered = true;
                    revealed.Add(r.NodeId);
                }
            }
            mapNotes?.AddRange(notes);
            return revealed;
        }

        /// <summary>
        /// 探索完成：按地点增量（旧 8 地点 +25；新区普通 +25、地牢房间 +50，S03/Q31）推进探索度，按 25→50→75→100 顺序处理新跨过的里程碑，
        /// 每个只触发一次。v3 新节点：25/50 揭对应资源点（B12 起可采集）、75 给安全线索（不发物资）、100 揭出边（门槛也要满足）。
        /// </summary>
        private (int old, int now, List<string> found, List<string> ids) ApplyExplore(GameState s, string locationId) => ApplyExplore(s, locationId, out _);

        /// <param name="clue">本次实际触发的安全线索整句（B38b Q290：不再夹进“发现……”，由完成日志接在最后）；没有为 null。</param>
        private (int old, int now, List<string> found, List<string> ids) ApplyExplore(GameState s, string locationId, out string? clue)
        {
            var ls = s.Locations[locationId];
            var lc = _locs[locationId];
            var old = ls.Progress;
            var now = Math.Min(100, old + ExploreIncrementAt(locationId));
            ls.Progress = now;

            var found = new List<string>();
            var ids = new List<string>();
            clue = null;
            foreach (var t in new[] { 25, 50, 75, 100 })
            {
                if (t <= old || t > now) continue;
                if (!ls.TriggeredMilestones.Add(t)) continue;
                foreach (var r in Config.Resources.Where(r => r.LocationId == locationId && r.RevealAt.HasValue && r.RevealAt.Value <= t))
                {
                    var rs = s.Resources[r.NodeId];
                    if (rs.Discovered || !ResourceUnlocked(s, r)) continue;
                    rs.Discovered = true;
                    found.Add(r.Name);
                    ids.Add(r.NodeId);
                }
                if (t == 75 && HasClue(lc)) clue = ClueLine(lc);
            }
            var r2 = RefreshGates(s);
            found.AddRange(RouteNotes(s, r2, locationId));
            ids.AddRange(r2.Unlocked.Select(e => e.Id));

            return (old, now, found, ids);
        }

        /// <summary>
        /// 75% 安全线索只给有逐点文案的 45 个新普通野外（Q117 选 B：旧 8 地点、公开自动 100 节点、地牢房间都没有）。
        /// 跟着原 75% 里程碑只记一次（TriggeredMilestones），取消、重复请求、读档不重播；旧档已过 75% 的不补。
        /// </summary>
        private static bool HasClue(Config.LocationConfig lc) => !string.IsNullOrEmpty(lc.Clue) && !lc.IsStarter && !lc.IsDungeon;

        /// <summary>日志末尾的线索句：“安全线索：&lt;线索原文&gt;”（B38b Q290：保留线索自身标点）。</summary>
        private string ClueLine(Config.LocationConfig lc) => Config.Map.ClueText + lc.Clue!;

        /// <summary>重判门槛并返回本次新开通的边（v3 门槛求值器，B11；旧式 unlockAny 边同样处理）。</summary>
        private List<Config.EdgeConfig> UnlockEdges(GameState s) => RefreshGates(s).Unlocked;

        /// <summary>每次探索的基础分钟：v3 新节点按逐点配置（普通 30、地牢房间 15），旧 8 地点用全局 actions.exploreMinutes。</summary>
        public int ExploreMinutesAt(string locationId) => _locs[locationId].ExploreMinutes ?? Config.Actions.ExploreMinutes;

        /// <summary>每次探索的增量：v3 新节点按逐点配置（普通 +25、地牢房间 +50），旧 8 地点用全局 actions.exploreProgress。</summary>
        public int ExploreIncrementAt(string locationId) => _locs[locationId].ExploreIncrement ?? Config.Actions.ExploreProgress;

        /// <summary>某地点下一次探索将跨过的里程碑是否有新内容（不泄露具体内容）。</summary>
        public bool NextMilestoneHasContent(GameState s, string locationId)
        {
            var ls = s.Locations[locationId];
            var lc = _locs[locationId];
            var next = Math.Min(100, ls.Progress + ExploreIncrementAt(locationId));
            foreach (var t in new[] { 25, 50, 75, 100 })
            {
                if (t <= ls.Progress || t > next || ls.TriggeredMilestones.Contains(t)) continue;
                if (Config.Resources.Any(r => r.LocationId == locationId && r.RevealAt == t && !s.Resources[r.NodeId].Discovered)) return true;
                if (t == 75 && HasClue(lc)) return true;
                // 100% 揭出边：还有从这里出发、远端尚未发现的边
                if (t == 100 && EdgesAt(locationId).Any(e => e.TraversableFrom(locationId) && !EdgeOpen(s, e) && !s.Locations[e.Other(locationId)].Discovered)) return true;
                // 门槛是“本地探索度≥t”的未开通边（field25 等、旧式 unlockAny）
                if (EdgesAt(locationId).Any(e => !EdgeOpen(s, e) && LocalThreshold(e, locationId) == t)) return true;
            }
            return false;
        }

        /// <summary>门槛只看“本地探索度≥t”时返回 t（预告是否可能发现新路线用，不泄露内容）；否则 null。</summary>
        private int? LocalThreshold(Config.EdgeConfig e, string locationId)
        {
            var u = e.UnlockAny.FirstOrDefault(x => x.Location == locationId);
            if (string.IsNullOrEmpty(e.Gate)) return u?.Progress;
            int? Find(Config.GatePredicate p)
            {
                if (p.Op == "exploreAtLeast")
                {
                    var node = p.Node == "$authoredFrom" ? e.A : p.Node == "$dungeonParent" ? e.DungeonParent : p.Node;
                    if (node == locationId) return p.Value?.Value<int>();
                }
                foreach (var a in p.Args) { var v = Find(a); if (v != null) return v; }
                return null;
            }
            var g = GateOf(e);
            return g == null ? null : Find(g.Predicate);
        }
    }
}
