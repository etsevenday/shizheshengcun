using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B61a1 水装在容器里的玩家可见文字。逐字出处：S05 D6（四句门槛句与结果句）、Q1056 A（沿水壶「装入后携带将超过30公斤」）；
    /// 选容器层、预估、报价／救助与装入行为开发记录「暂用文案」（Q1057 A、Q1106 B 暂用）。
    /// </summary>
    public static class DrawWaterCopy
    {
        /// <summary>S05 D6：按钮无候选。</summary>
        public const string NeedContainer = "需要可装水的容器。";
        /// <summary>S05 D6：所选空余不足一个单位。</summary>
        public const string Full = "容器已满。";
        /// <summary>S05 D6：已有另一水种。</summary>
        public const string Mixed = "不能混装不同水种。";
        /// <summary>S05 D6：提交所选已失效。</summary>
        public const string Changed = "容器已变，请重选。";
        /// <summary>S05 D6 成功句。Q1058 A：{容器名}用装水前的名字。</summary>
        public const string Result = "已从{水源名}取{水种}{毫升}毫升，装入{容器名}。";

        /// <summary>Q1057 A（暂用）：选容器层标题。</summary>
        public const string PickTitle = "选择容器";
        /// <summary>Q1057 A（暂用）：选容器层每行。</summary>
        public const string PickRow = "{容器名} · 可装{毫升}毫升";
        /// <summary>Q1057 A（暂用）：确认按钮；{动作}为取水，营区净水配给处为领取（开发记录暂用文案）。</summary>
        public const string PickConfirm = "{动作}（{耗时}）";
        /// <summary>Q1057 A（暂用）：预估行。</summary>
        public const string Estimate = "装入{容器名}：预计{毫升}毫升";
        /// <summary>Q1106 B（暂用）：报价／救助选项「净水{毫升}毫升」。</summary>
        public const string Offer = "{水种}{毫升}毫升";
        /// <summary>Q1106 B（暂用）：确认时显示所选容器的实际可领量。</summary>
        public const string IntoLine = "装入{容器名}：{毫升}毫升";

        /// <summary>Q1056 A：沿水壶「装入后携带将超过30公斤」。</summary>
        public static string Overweight(int hardKg) => $"装入后携带将超过{hardKg}公斤";
        public static string ResultText(string source, string water, int ml, string container) =>
            Result.Replace("{水源名}", source).Replace("{水种}", water).Replace("{毫升}", ml.ToString()).Replace("{容器名}", container);
        public static string PickRowText(string container, int ml) => PickRow.Replace("{容器名}", container).Replace("{毫升}", ml.ToString());
        public static string PickConfirmText(string verb, string duration) => PickConfirm.Replace("{动作}", verb).Replace("{耗时}", duration);
        public static string EstimateText(string container, int ml) => Estimate.Replace("{容器名}", container).Replace("{毫升}", ml.ToString());
        public static string OfferText(string water, int ml) => Offer.Replace("{水种}", water).Replace("{毫升}", ml.ToString());
        public static string IntoLineText(string container, int ml) => IntoLine.Replace("{容器名}", container).Replace("{毫升}", ml.ToString());
    }

    /// <summary>选容器层的一行（只列合格容器，Q1057 A「不合格的容器不列」）。</summary>
    public sealed class WaterTargetRow
    {
        public int InstanceId { get; set; }
        public string ItemId { get; set; } = "";
        /// <summary>装水前的实例名（水瓶三态）。</summary>
        public string Name { get; set; } = "";
        /// <summary>本人随身为 true，当前区地面为 false。</summary>
        public bool Carried { get; set; }
        /// <summary>本次实际可装毫升（整百）。</summary>
        public int IntakeMl { get; set; }
        /// <summary>「{容器名} · 可装{毫升}毫升」。</summary>
        public string Text { get; set; } = "";
    }

    /// <summary>
    /// B61a1 水瓶与「水装进容器」（S10 B61a、D6；S05 D6／D6a；S06 D6；S12 D6；S15 D6；Q1054—Q1056、Q1106、Q1114）：
    /// 水瓶（容量 500 毫升、空重 30 克）水量沿分量水壶记在实例上，按真实状态显示「空水瓶」「瓶装脏水」「瓶装净水」；
    /// 散水源取水／领取装进玩家选的水瓶、分量水壶或金属锅，开始按容器余量、有限库存与 30 公斤裁到整百毫升，完成时按仍合法的量装；
    /// 包装补给（瓶装净水点、物资箱、任务补给、开局物资）原发水卡的改发同水种同总量的水瓶，每瓶 500 毫升、最后一瓶按余量。
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 水瓶 ─────────────

        public BottleConfig? BottleOf(ItemInstance i) => _items.TryGetValue(i.ItemId, out var c) ? c.Bottle : null;
        public bool IsBottle(ItemInstance i) => BottleOf(i) != null;
        /// <summary>水瓶的物品定义 ID（配置里唯一带 bottle 的物品）。</summary>
        public string? BottleItemId => Config.Items.FirstOrDefault(i => i.Bottle != null)?.Id;

        /// <summary>
        /// 水瓶按真实状态的名字「空水瓶」「瓶装脏水」「瓶装净水」（S10 D6、S12 D6）；不是水瓶为 null。<see cref="InstanceName"/> 先读它。
        /// </summary>
        public string? BottleName(ItemInstance i)
        {
            var b = BottleOf(i);
            if (b == null) return null;
            return i.LiquidMl > 0 && i.LiquidId != null && b.Names.TryGetValue(i.LiquidId, out var n) ? n : b.EmptyName;
        }

        /// <summary>Q1058 A（暂用）：水瓶卡面名称下一行「{毫升}毫升」，空瓶不写；不是水瓶为 null。</summary>
        public string? BottleCardLine(ItemInstance i) => IsBottle(i) && i.LiquidMl > 0 ? $"{i.LiquidMl}毫升" : null;

        /// <summary>
        /// 水瓶详情说明：空瓶只显示 D13 短句「好想用来装点什么。」（S07 D13、S14 D13-01）；有水用 S10 目录句（Q1058 A 暂用：放在瓶装净水、瓶装脏水详情）。
        /// 不是水瓶为 null。
        /// </summary>
        public string? BottleHint(ItemInstance i)
        {
            var b = BottleOf(i);
            if (b == null) return null;
            return i.LiquidMl > 0 && i.LiquidId != null ? _items[i.ItemId].Desc : b.EmptyHint;
        }

        /// <summary>
        /// 生成装好水的水瓶（S10 B61a「每瓶按原容量 500 毫升分装，最后一瓶按实际余量」；S15 D6 开局两瓶）：总毫升按水种每份体积×份数。
        /// 返回新瓶（按生成先后）。
        /// </summary>
        public List<ItemInstance> CreateBottles(GameState s, string waterId, int units, string owner, string? rewardOrigin = null)
        {
            var made = new List<ItemInstance>();
            var bottleId = BottleItemId;
            if (bottleId == null || units <= 0) return made;
            var cap = _items[bottleId].Canteen!.CapacityMl;
            var left = units * WaterUnitMl(waterId);
            while (left > 0)
            {
                var b = CreateItems(s, bottleId, 1, owner, rewardOrigin: rewardOrigin).Single();
                b.LiquidId = waterId;
                b.LiquidMl = Math.Min(cap, left);
                left -= b.LiquidMl;
                made.Add(b);
            }
            return made;
        }

        /// <summary>水种每份毫升（现 100）。</summary>
        public int WaterUnitMl(string waterId) => _items.TryGetValue(waterId, out var w) && w.UnitVolumeMl is int u && u > 0 ? u : 100;

        /// <summary>是否净水、脏水这类可装进容器的水物品。</summary>
        public bool IsWaterItem(string itemId) => _items.TryGetValue(itemId, out var c) && c.Kind == "water" && c.UnitVolumeMl.HasValue;

        /// <summary>
        /// 原发水卡的包装补给改发水瓶（S10 B61a「物资箱、任务奖励和原瓶装补给点凡是原本发水卡的，改发同水种、同总毫升数的实物水瓶」）：
        /// 水物品按水瓶生成，其余物品沿原 CreateItems。返回结果句片段：水为「{瓶装净水}×{n}」（暂用），其余为 null（调用方沿原写法）。
        /// </summary>
        private string? GrantPackaged(GameState s, string itemId, int count, string owner, string? rewardOrigin, List<ItemInstance>? made = null)
        {
            if (!IsWaterItem(itemId) || BottleItemId == null)
            {
                return null;
            }
            var bottles = CreateBottles(s, itemId, count, owner, rewardOrigin);
            made?.AddRange(bottles);
            return bottles.Count == 0 ? null : $"{InstanceName(bottles[0])}×{bottles.Count}";
        }

        /// <summary>
        /// 第 3 天补给检查与远行准备的容器净水份数（S10 B61a「净水计数与负重」、Q1055 A）：根位置符合 inPlace 的水瓶与分量水壶，
        /// 各件内净水每满 100 毫升计 1 份（逐件向下取整）。锅水与水卡由调用方沿原口径另计。B61a2b（Q1139 A）：便携滤水器的存水同样计入（同一套液体字段）。
        /// </summary>
        public int CleanWaterPortionsIn(GameState s, Func<string, bool> inPlace) =>
            s.Items.Where(i => CanteenOf(i) != null && i.LiquidId == "clean_water" && i.LiquidMl > 0 && inPlace(PlaceOf(s, i)))
                .Sum(i => i.LiquidMl / WaterUnitMl("clean_water"));

        // ───────────── 容器内的水 ─────────────

        /// <summary>能装水的容器：水瓶、分量水壶、金属锅（S05 D6、Q1114 A）。</summary>
        public bool IsWaterContainer(ItemInstance i) => IsPot(i) || CanteenOf(i) != null;

        /// <summary>容器里的水种：锅读锅里的水，瓶与壶读实例；空为 null。</summary>
        public string? ContainerLiquid(GameState s, ItemInstance c) =>
            IsPot(c) ? PotLiquid(s, c.InstanceId) : c.LiquidMl > 0 ? c.LiquidId : null;

        /// <summary>容器里现有水量（毫升）。</summary>
        public int ContainerMl(GameState s, ItemInstance c) =>
            IsPot(c) ? PotLiquids(s, c.InstanceId).Sum(w => w.Count * WaterUnitMl(w.ItemId)) : c.LiquidMl;

        public int ContainerCapacityMl(ItemInstance c) => IsPot(c) ? PotConfig(c).CapacityMl : CanteenOf(c)?.CapacityMl ?? 0;

        private bool ContainerAccepts(ItemInstance c, string waterId) =>
            IsPot(c) ? PotConfig(c).Accepts.Contains(waterId) : CanteenOf(c)?.Accepts.Contains(waterId) ?? false;

        /// <summary>
        /// 容器此刻能不能作为取水／领取的目的容器：本人随身或当前区地面（不在火堆、锅里、柜里或同伴身上），未被预留或行动占用。
        /// 不满足即不是候选（点选层不列、拖放静默、提交时为「容器已变，请重选。」）。
        /// </summary>
        public bool WaterContainerUsable(GameState s, ItemInstance c)
        {
            if (!IsWaterContainer(c)) return false;
            if (!(c.Owner == ItemInstance.Carried || c.Owner == s.Ground)) return false;
            if (c.ReservedBy != null || IsLocked(s, c)) return false;
            if (IsPot(c) && PotContents(s, c.InstanceId).Any(i => i.ReservedBy != null)) return false;
            if (IsPurifying(s, c)) return false;   // B61a2b（Q1127／Q1138）：净水片处理中不能添水、取水或再参与净化
            return true;
        }

        /// <summary>每 100 毫升该水种的克重（水卡每份 100 克）。</summary>
        private int WaterGramsPerUnit(string waterId) => Math.Max(0, _items.TryGetValue(waterId, out var w) ? w.WeightGrams : 0);

        /// <summary>
        /// 这件容器这次能装进多少毫升（整百）：同种水（Q1053／S10 D6 不混装）→ 余量（不足 100 毫升「容器已满。」）→ 来源可取上限 limitMl（有限水源库存、
        /// 报价／救助额度；null 为不限）→ 随身容器按 30 公斤硬上限（Q1056 A，连 100 毫升也装不下「装入后携带将超过30公斤」）。
        /// 不能装时 reason 非空、返回 0。不判位置与占用（见 <see cref="WaterContainerUsable"/>）。
        /// </summary>
        public int WaterIntakeMl(GameState s, ItemInstance c, string waterId, int? limitMl, out string? reason)
        {
            reason = null;
            var unit = WaterUnitMl(waterId);
            var have = ContainerLiquid(s, c);
            if (!ContainerAccepts(c, waterId) || (have != null && have != waterId)) { reason = DrawWaterCopy.Mixed; return 0; }
            var room = Math.Max(0, ContainerCapacityMl(c) - ContainerMl(s, c)) / unit;
            if (room < 1) { reason = DrawWaterCopy.Full; return 0; }
            var units = room;
            if (limitMl is int lim) units = Math.Min(units, Math.Max(0, lim) / unit);
            if (units < 1) { reason = DrawWaterCopy.Full; return 0; }
            if (c.Owner == ItemInstance.Carried)
            {
                var g = WaterGramsPerUnit(waterId);
                var byWeight = g <= 0 ? units : Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / g;
                if (byWeight < 1) { reason = DrawWaterCopy.Overweight(Config.Carry.HardGrams / 1000); return 0; }
                units = Math.Min(units, byWeight);
            }
            return units * unit;
        }

        /// <summary>把 ml 毫升水装进容器（调用方已校验）：锅里生成同种水份数（同锅合堆），瓶与壶加实例水量。</summary>
        private void PourIntoContainer(GameState s, ItemInstance c, string waterId, int ml)
        {
            var unit = WaterUnitMl(waterId);
            if (IsPot(c))
            {
                CreateItems(s, waterId, ml / unit, ItemInstance.ContainerOwner(c.InstanceId));
                SyncFacilities(s);
                return;
            }
            c.LiquidId = waterId;
            c.LiquidMl += ml / unit * unit;
        }

        /// <summary>
        /// 本人随身与当前区地面的可用容器（随身在前，同处按实例号）。只作候选的来源，是否合格看 <see cref="WaterIntakeMl"/>。
        /// </summary>
        private List<ItemInstance> WaterContainersHere(GameState s) =>
            s.Items.Where(i => WaterContainerUsable(s, i) && !IsFilter(i))   // B61a2b（Q1128／Q1142）：滤水器只作水源，不作装水目标
                .OrderBy(i => i.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(i => i.InstanceId).ToList();

        /// <summary>
        /// 合格容器清单（Q1057 A：只列合格的）：每件写装水前的名字与本次实际可装毫升。
        /// </summary>
        public List<WaterTargetRow> WaterTargets(GameState s, string waterId, int? limitMl)
        {
            var rows = new List<WaterTargetRow>();
            foreach (var c in WaterContainersHere(s))
            {
                var ml = WaterIntakeMl(s, c, waterId, limitMl, out var why);
                if (why != null) continue;
                var name = InstanceName(c);
                rows.Add(new WaterTargetRow { InstanceId = c.InstanceId, ItemId = c.ItemId, Name = name, Carried = c.Owner == ItemInstance.Carried, IntakeMl = ml, Text = DrawWaterCopy.PickRowText(name, ml) });
            }
            return rows;
        }

        /// <summary>
        /// 一个合格容器都没有时的原因（Q1057 A 暂用顺序：一个容器都没有→「需要可装水的容器。」，有容器但都满了→「容器已满。」，
        /// 都装着别的水→「不能混装不同水种。」）。B61a1 试玩修复 B1（Q1056 A）：只要有容器是因为 30 公斤装不下，就写「装入后携带将超过30公斤」，
        /// 不被别的满／混装容器盖掉（Q1057 A 的「都满了」「都装着别的水」此时不成立）；满与混装并存且无超重时沿原先满后混装。有合格容器为 null。
        /// </summary>
        public string? WaterTargetsBlocked(GameState s, string waterId, int? limitMl)
        {
            var all = WaterContainersHere(s);
            if (all.Count == 0) return DrawWaterCopy.NeedContainer;
            var whys = new List<string>();
            foreach (var c in all)
            {
                WaterIntakeMl(s, c, waterId, limitMl, out var why);
                if (why == null) return null;
                whys.Add(why);
            }
            foreach (var w in new[] { DrawWaterCopy.Overweight(Config.Carry.HardGrams / 1000), DrawWaterCopy.Full, DrawWaterCopy.Mixed })
                if (whys.Contains(w)) return w;
            return whys[0];
        }

        // ───────────── 散水源 ─────────────

        /// <summary>散水源的水种（配置唯一产出）。</summary>
        public string BulkWaterOf(ResourceConfig res) => res.Outputs.Keys.First();

        /// <summary>散水源这次的可取上限（毫升）：无限水源为 null，有限水源为可用库存×每份。</summary>
        private int? BulkLimitMl(ResourceConfig res, int stockUnits) =>
            res.IsUnlimited ? (int?)null : Math.Max(0, stockUnits) * WaterUnitMl(BulkWaterOf(res));

        /// <summary>
        /// 散水源选容器层（界面）的合格容器：与开工校验同一水种与有限库存上限（可用库存×每份毫升；无限水源不限）。不是散水源为空表。
        /// </summary>
        public List<WaterTargetRow> DrawWaterTargets(GameState s, string nodeId) =>
            _res.TryGetValue(nodeId, out var res) && res.BulkWater && s.Resources.TryGetValue(nodeId, out var rs)
                ? WaterTargets(s, BulkWaterOf(res), BulkLimitMl(res, rs.Available ?? 0))
                : new List<WaterTargetRow>();

        /// <summary>
        /// B61a1 试玩修复 B2：散水取水确认按钮「取水（{耗时}）」「领取（{耗时}）」，{耗时} 与耗时行同源（预估完成分钟）；
        /// 求不出可信完成时沿开工按钮写法「{动作}（未预估：{短原因}）」。
        /// </summary>
        public static string DrawWaterConfirmText(ResourceConfig res, ActionPreview p)
        {
            if (!p.PlanFailed) return DrawWaterCopy.PickConfirmText(BulkVerb(res), Clock.Duration(p.EstimatedMinutes));
            return p.PlanFailShort is string why ? $"{BulkVerb(res)}（{NotEstimated}：{why}）" : $"{BulkVerb(res)}（{NotEstimated}）";
        }

        /// <summary>散水源的动作名：营区净水配给处「领取」（Q1054 A、S05 D6），其余「取水」（S05 D6、S07 D11）。</summary>
        public static string BulkVerb(ResourceConfig res) => !res.XpAllowed && !res.IsUnlimited ? "领取" : "取水";

        /// <summary>
        /// 资源卡上散水源「需要选容器」的占位原因（不是给玩家看的门槛：卡面与按钮据此改为打开选容器层）。
        /// </summary>
        public const string WaterPickPending = DrawWaterCopy.PickTitle;

        /// <summary>是不是取水容器方面的原因（不是资源自身状态）：选容器占位、无候选、满、混装、失效、30 公斤。</summary>
        private bool IsDrawContainerReason(string? why) =>
            why == WaterPickPending || why == DrawWaterCopy.NeedContainer || why == DrawWaterCopy.Full || why == DrawWaterCopy.Mixed
            || why == DrawWaterCopy.Changed || why == DrawWaterCopy.Overweight(Config.Carry.HardGrams / 1000);

        /// <summary>
        /// 散水取水的开工校验（S05 D6／D6a、Q1056 A；ValidateGather 散水分支）：库存不足沿原句；未带容器时给合格容器缺失的原因或 <see cref="WaterPickPending"/>；
        /// 所选容器失效「容器已变，请重选。」；否则按容器余量、有限库存与 30 公斤裁出整百毫升，至少 100 毫升才开始。
        /// </summary>
        private string? ValidateBulkWater(GameState s, ActionRequest r, Plan plan, ResourceConfig res, int stock)
        {
            if (!res.IsUnlimited && stock <= 0)
                return res.Refills ? $"库存为0，下次00:00补充{res.DailyRefill}" : "已采尽，不再补充";
            var water = BulkWaterOf(res);
            var limit = BulkLimitMl(res, stock);
            if (r.ContainerInstanceId is not int cid) return WaterTargetsBlocked(s, water, limit) ?? WaterPickPending;
            var c = FindItem(s, cid);
            if (c == null || !WaterContainerUsable(s, c)) return DrawWaterCopy.Changed;
            var ml = WaterIntakeMl(s, c, water, limit, out var why);
            if (why != null) return why;
            plan.Units = ml / WaterUnitMl(water);
            plan.DrawContainer = c;
            plan.FillLine = DrawWaterCopy.EstimateText(InstanceName(c), ml);
            plan.BaseWork = res.BaseMinutes;
            plan.Label = $"{GatherVerb(res)}{res.Name}";
            return null;
        }

        /// <summary>
        /// 散水取水完成（S05 D6「开始及完成分别重验水种、空余、位置、可用库存和锁定」；Q1056 A「完成时限制变紧则只装仍合法的整百毫升」）：
        /// 按开工计划份数与此刻仍合法的量取小，装进同一件容器并只扣同量库存；一份都装不了则不产水、不扣水、不发经验。
        /// </summary>
        private bool CompleteDraw(GameState s, ActionState a, ResourceConfig res)
        {
            var rs = s.Resources[res.NodeId];
            var water = BulkWaterOf(res);
            var unit = WaterUnitMl(water);
            var c = a.DrawContainerId is int cid ? FindItem(s, cid) : null;
            var planned = res.IsUnlimited ? a.DrawUnits : a.ReservedResourceUnits;
            string? why = null;
            var ml = 0;
            if (c == null || !IsWaterContainer(c) || !(c.Owner == ItemInstance.Carried || c.Owner == s.Ground) || (c.ReservedBy != null && c.ReservedBy != a.ActionId))
                why = DrawWaterCopy.Changed;
            else ml = WaterIntakeMl(s, c, water, planned * unit, out why);
            var units = why == null ? ml / unit : 0;
            if (!res.IsUnlimited)
            {
                // 只扣实际装入的份数，计划多出的预留退回库存
                rs.Reserved -= a.ReservedResourceUnits;
                rs.Available = (rs.Available ?? 0) + a.ReservedResourceUnits - units;
                a.ReservedResourceUnits = 0;
            }
            if (units < 1)
            {
                ClearAction(s, a);
                Emit(s, GameEventKind.ActionCompleted, $"{GatherVerb(res)}{res.Name}未完成。{Sentence(why ?? DrawWaterCopy.Changed)}未获得产物。");
                return true;
            }
            var before = InstanceName(c!);
            PourIntoContainer(s, c!, water, units * unit);
            var text = DrawWaterCopy.ResultText(res.Name, ItemName(water), units * unit, before) + AwardGatherXp(s, res, a) + "。";
            ClearAction(s, a);
            Emit(s, GameEventKind.ActionCompleted, text, null, res.Outputs.Keys);
            s.LastSettled = new SettledWork(ActionType.Gather, res.NodeId, s.Ground, c!.InstanceId);   // B69b（S05 D38）：成功装水，界面可保留原水源
            NoteGather(s, res);   // B13 PRO06：装到水也算取水
            UpdateFlags(s);
            return true;
        }
    }
}
