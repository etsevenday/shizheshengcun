using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B61a2a 固定净水台接水的玩家可见文字（暂用，开发记录 B61a2a「暂用文案」；选容器沿 Q1057 A）。</summary>
    public static class StationWaterCopy
    {
        /// <summary>12-07 次要按 A：投料／补投预览的原格余水行。</summary>
        public const string Residual = "原格余水{毫升}毫升";
        /// <summary>12-07 次要按 A：格内待接回脏水标签。</summary>
        public const string Pending = "{水种}{毫升}毫升（待接回）";
        /// <summary>暂用：格内水（加工中原料、成品）的标签。</summary>
        public const string InGrid = "{水种}{毫升}毫升";
        /// <summary>暂用：接水结果「{水种}{毫升}毫升装入{容器名}。」。</summary>
        public const string Into = "{水种}{毫升}毫升装入{容器名}。";
        /// <summary>暂用：批次行状态「成品」（S10 B61a「完成后净水留在该批的成品槽」）。</summary>
        public const string Finished = "成品";
        /// <summary>暂用：净水台完成日志「{区}{设施}：{水种}{毫升}毫升已完成，留在成品格；{经验}。」。</summary>
        public const string Done = "{区}{设施}：{产物}已完成，留在成品格；{经验}。";
        /// <summary>暂用：净水台批次明细的落点句（替换原「完成后放在{区域}地面。」）。</summary>
        public const string OutputStays = "完成后留在本批成品格，用容器接取。";

        public static string ResidualText(int ml) => Residual.Replace("{毫升}", ml.ToString());
        public static string PendingText(string water, int ml) => Pending.Replace("{水种}", water).Replace("{毫升}", ml.ToString());
        public static string InGridText(string water, int ml) => InGrid.Replace("{水种}", water).Replace("{毫升}", ml.ToString());
        public static string IntoText(string water, int ml, string container) =>
            Into.Replace("{水种}", water).Replace("{毫升}", ml.ToString()).Replace("{容器名}", container);
    }

    /// <summary>格内一种水（界面一行）：本批、水种、毫升与标签。</summary>
    public sealed class StationWaterRow
    {
        public int BatchId { get; set; }
        public string WaterId { get; set; } = "";
        public int Ml { get; set; }
        /// <summary>「脏水1500毫升（待接回）」「净水2000毫升」「脏水2000毫升」。</summary>
        public string Text { get; set; } = "";
    }

    /// <summary>
    /// B61a2a 固定净水台的水（S10 B61a2 Q1110—Q1112、Q1141、Q1178；S11 文首同节；验收 B61a-01、B61a2-04—06）：
    /// <list type="bullet">
    /// <item>投料（Q1110）：每批脏水（B61a2b 撤水卡后只用容器）从本人随身 → 当前区地面的合格水瓶、分量水壶与离火的锅里自动凑，同一处余水少的先用，平手按实例号，最后一只只取所需。</item>
    /// <item>补投（Q1141）：同配方余料条目里的脏水先用，只从来源补本格到 2,000 毫升的缺口；预览「原格余水{毫升}毫升」＋各来源行。</item>
    /// <item>完成：净水留在本批成品格（<see cref="StationBatch.Finished"/>），占原批位置，用合法容器分次接，取空才释放。</item>
    /// <item>取出（Q1111／Q1112）：脏水、净水都不落地面——先选合法容器接，只接实际可装的整百毫升（随身按 30 公斤），没接走的留在原格；别的原料沿原流程回地面。0 分钟。</item>
    /// <item>全部取出（Q1178）：每种水各最多一只容器，同种水按批格当前从上到下顺序接到容器可接量用完；同一容器不能同时接两种水。</item>
    /// </list>
    /// 格内水的表示沿批内原料：水物品（每份 100 毫升）物主为本批（station:{区}#{批次ID}）。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>这一批是否真实在加工（不是余料条目、不是成品格）。</summary>
        public static bool IsProcessing(StationBatch b) => !b.Residual && !b.Finished;

        /// <summary>批次行状态「成品」（暂用）。</summary>
        public const string StationFinishedText = StationWaterCopy.Finished;

        /// <summary>这一批里的水（按水种合计，按首次出现先后）。</summary>
        public List<StationWaterRow> StationWaterRows(GameState s, string place, StationBatch b)
        {
            var rows = new List<StationWaterRow>();
            foreach (var g in StationBatchInputs(s, place, b).Where(i => IsWaterItem(i.ItemId)).GroupBy(i => i.ItemId))
            {
                var ml = g.Sum(i => i.Count) * WaterUnitMl(g.Key);
                var text = b.Residual ? StationWaterCopy.PendingText(ItemName(g.Key), ml) : StationWaterCopy.InGridText(ItemName(g.Key), ml);
                rows.Add(new StationWaterRow { BatchId = b.BatchId, WaterId = g.Key, Ml = ml, Text = text });
            }
            return rows;
        }

        /// <summary>这座设施（全部批，或 batchId 那一批）里有水的水种，按批格从上到下首次出现先后（「全部取出」逐种选容器用）。</summary>
        public List<string> StationWaterKinds(GameState s, string place, string stationId, int? batchId = null) =>
            StationList(FacOf(s, place), stationId).Where(b => batchId == null || b.BatchId == batchId)
                .SelectMany(b => StationBatchInputs(s, place, b)).Where(i => IsWaterItem(i.ItemId)).Select(i => i.ItemId).Distinct().ToList();

        /// <summary>这座设施（全部批，或一批）里某种水的合计毫升。</summary>
        public int StationWaterMl(GameState s, string place, string stationId, string waterId, int? batchId = null) =>
            StationList(FacOf(s, place), stationId).Where(b => batchId == null || b.BatchId == batchId)
                .SelectMany(b => StationBatchInputs(s, place, b)).Where(i => i.ItemId == waterId).Sum(i => i.Count) * WaterUnitMl(waterId);

        /// <summary>净水台接水选容器层的合格容器（Q1057 A：只列合格的）：上限为格内这种水的毫升。</summary>
        public List<WaterTargetRow> StationWaterTargets(GameState s, string place, string stationId, string waterId, int? batchId = null) =>
            WaterTargets(s, waterId, StationWaterMl(s, place, stationId, waterId, batchId));

        /// <summary>净水台接水没有合格容器时的原因（Q1057 A 顺序）；有为 null。</summary>
        public string? StationWaterTargetsBlocked(GameState s, string place, string stationId, string waterId, int? batchId = null) =>
            WaterTargetsBlocked(s, waterId, StationWaterMl(s, place, stationId, waterId, batchId));

        // ───────────── 投料来源（Q1110） ─────────────

        /// <summary>
        /// 能给固定净水台供某种水的容器（Q1110）：本人随身或当前区地面的合格水瓶、分量水壶与离火的锅（WaterContainerUsable：不在火堆、未预留未占用），
        /// 装着这种水；按 随身 → 地面、同一处余水少的在前、平手按实例号。
        /// </summary>
        public List<ItemInstance> StationWaterContainers(GameState s, string waterId) =>
            s.Items.Where(c => WaterContainerUsable(s, c) && ContainerLiquid(s, c) == waterId && ContainerFreeMl(s, c) >= WaterUnitMl(waterId))
                .OrderBy(c => c.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(c => ContainerFreeMl(s, c)).ThenBy(c => c.InstanceId).ToList();

        /// <summary>容器可供的这种水整份数（投料用）。</summary>
        private int StationContainerUnits(GameState s, string waterId) =>
            StationWaterContainers(s, waterId).Sum(c => ContainerFreeMl(s, c) / WaterUnitMl(waterId));

        /// <summary>按投料顺序规划从容器取 units 份（最后一只只取所需）；返回（容器, 毫升）。不改状态。</summary>
        private List<(ItemInstance Box, int Ml)> PlanStationWater(GameState s, string waterId, int units)
        {
            var list = new List<(ItemInstance, int)>();
            var unit = WaterUnitMl(waterId);
            foreach (var c in StationWaterContainers(s, waterId))
            {
                if (units <= 0) break;
                var n = Math.Min(units, ContainerFreeMl(s, c) / unit);
                if (n <= 0) continue;
                list.Add((c, n * unit));
                units -= n;
            }
            return list;
        }

        /// <summary>从容器里取出 units 份这种水（投料，调用方已校验）：按规划从各容器扣毫升，生成同量的水物品（临时物主，调用方改归属进本批）。</summary>
        private List<ItemInstance> TakeStationWaterFromContainers(GameState s, string waterId, int units)
        {
            var made = new List<ItemInstance>();
            var unit = WaterUnitMl(waterId);
            foreach (var (box, ml) in PlanStationWater(s, waterId, units))
            {
                TakeFromContainer(s, box, ml);
                made.AddRange(CreateItems(s, waterId, ml / unit, $"pour:{s.NextInstanceId}"));
            }
            return made;
        }

        /// <summary>
        /// Q1141 补投预览（暂用「原格余水{毫升}毫升」＋来源行「{容器名}（{归属}）取{毫升}毫升」）：投 batches 批时复用余料条目里的水各一行，
        /// 再列从容器补水的逐件来源（水卡部分沿原「再从随身与当前地面取…」句）。不涉及水为空表。
        /// </summary>
        public List<string> StationWaterLines(GameState s, RecipeConfig rc, int batches)
        {
            var lines = new List<string>();
            foreach (var b in StationReusable(s, rc).Take(Math.Max(0, batches)))
                foreach (var w in StationWaterRows(s, s.Ground, b))
                    lines.Add(StationWaterCopy.ResidualText(w.Ml));
            foreach (var kv in StationNeeds(s, rc, Math.Max(1, batches)).Where(kv => IsWaterItem(kv.Key) && kv.Value > 0))
            {
                var fromBoxes = kv.Value;   // B61a2b：水全部从容器补（撤水卡）
                foreach (var g in PlanStationWater(s, kv.Key, fromBoxes).GroupBy(x => x.Box.InstanceId))
                {
                    var box = g.First().Box;
                    lines.Add(CraftWaterCopy.TakeLineText(InstanceName(box), box.Owner == ItemInstance.Carried ? "随身" : "地面", g.Sum(x => x.Ml)));
                }
            }
            return lines;
        }

        /// <summary>原投料来源里这种物品的未锁份数（不含容器）；水只从容器投（B61a2b 撤水卡，Q1053），恒为 0。</summary>
        private int StationCardCount(GameState s, string itemId) =>
            IsWaterItem(itemId) ? 0 : UsableBatches(s, itemId, true).Where(i => !IsLocked(s, i)).Sum(i => i.Count);

        // ───────────── 接水（Q1111、Q1112、Q1178） ─────────────

        /// <summary>
        /// 把这一批（或整座）某种水接进容器 c：按批格从上到下依次取，接到容器此刻可接量（同种水、余量、随身 30 公斤，整百）用完为止；只扣实际接走的。
        /// 返回接到的毫升。调用方已校验容器合法。
        /// </summary>
        private int PourStationWater(GameState s, string place, IEnumerable<StationBatch> batches, string waterId, ItemInstance c)
        {
            var unit = WaterUnitMl(waterId);
            var got = 0;
            foreach (var b in batches.ToList())
            {
                foreach (var w in StationBatchInputs(s, place, b).Where(i => i.ItemId == waterId).ToList())
                {
                    var room = WaterIntakeMl(s, c, waterId, w.Count * unit, out var why);
                    if (why != null || room < unit) return got;
                    var n = room / unit;
                    w.Count -= n;
                    if (w.Count <= 0) s.Items.Remove(w);
                    PourIntoContainer(s, c, waterId, n * unit);
                    got += n * unit;
                }
            }
            return got;
        }

        /// <summary>这次涉及的批里已空（没有任何物品）的删掉记录（Q1112「原格里的水取空且没有其他占位内容后才释放」）；不涉及的批不动。</summary>
        private void DropEmptyStationBatches(GameState s, string place, IEnumerable<StationBatch> touched)
        {
            var fac = FacOf(s, place);
            if (fac == null) return;
            foreach (var b in touched.ToList())
                if (StationBatchInputs(s, place, b).Count == 0) fac.StationBatches.Remove(b);
        }

        /// <summary>
        /// 在办批因取出而结束（Q870 B 原口径）：燃料预留只解锁、批内余下的原料解锁并恢复保质，标为余料条目；成品格与余料条目不变。
        /// </summary>
        private void EndStationBatchForTake(GameState s, string place, StationBatch b)
        {
            if (!IsProcessing(b)) return;
            ReleaseStationFuel(s, b);
            b.Residual = true;
            foreach (var it in StationBatchInputs(s, place, b)) ResumeReleased(s, it);
        }

        /// <summary>
        /// 净水台格内某种水接进所选容器现在不能做的原因：取出门槛 → 批已不在／没有这种水 → 容器不在随身或当前地面或被占用「容器已变，请重选。」→ 容器装不下（Q1057 A 原因）。能为 null。
        /// </summary>
        public string? StationWaterTakeBlocked(GameState s, string place, string stationId, int? batchId, string waterId, int? containerId)
        {
            if (StationTakeBlocked(s, place) is string gate) return gate;
            if (StationWaterMl(s, place, stationId, waterId, batchId) <= 0) return TakeChangedText;
            if (containerId is not int cid) return StationWaterTargetsBlocked(s, place, stationId, waterId, batchId) ?? DrawWaterCopy.NeedContainer;
            var c = FindItem(s, cid);
            if (c == null || !WaterContainerUsable(s, c)) return DrawWaterCopy.Changed;
            WaterIntakeMl(s, c, waterId, StationWaterMl(s, place, stationId, waterId, batchId), out var why);
            return why;
        }

        /// <summary>
        /// 单格接水（Q1111／Q1112，格内水的「取出」）：把这一批的这种水接进所选容器（0 分钟），只接实际可装的整百毫升，余水留在原格。
        /// 在办批被接走脏水即同一事务结束（Q870 B：剩下的原料成余料条目、燃料只解锁）；格里取空即释放。stamp 为渲染时的 <see cref="StationTakeStamp"/>（本批）。
        /// </summary>
        public ActionResult TakeStationWater(GameState s, string place, string stationId, int batchId, string waterId, int containerId, string stamp, string? requestId = null)
        {
            if (SeenRequest(s, requestId)) return ActionResult.Repeated();
            if (StationTakeStamp(s, place, stationId, batchId) != stamp) return ActionResult.Fail(TakeChangedText);
            if (StationWaterTakeBlocked(s, place, stationId, batchId, waterId, containerId) is string why) return ActionResult.Fail(why);
            var b = StationBatchAt(s, place, batchId)!;
            var c = FindItem(s, containerId)!;
            var name = InstanceName(c);
            var ml = PourStationWater(s, place, new[] { b }, waterId, c);
            if (ml > 0) EndStationBatchForTake(s, place, b);
            DropEmptyStationBatches(s, place, new[] { b });
            RememberRequest(s, requestId);
            Emit(s, GameEventKind.Info, StationWaterCopy.IntoText(ItemName(waterId), ml, name));
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>
        /// 取出／全部取出的计划执行（B61a2a 版）：所涉各批的非水原料沿原流程放回设施所在区地面；在办批同一事务结束（剩水留格成余料条目）；
        /// 各水种按 picks（水种 → 容器）从上到下接进所选容器，没选或接不下的留在原格（Q1111、Q1112、Q1178）。0 分钟。
        /// 先整单校验：所选容器须合法、不同水种不能用同一容器；什么都不会移动时拒绝。
        /// </summary>
        private ActionResult CommitStationTakeWithWater(GameState s, string place, List<StationBatch> batches, IDictionary<string, int?> picks, string? requestId)
        {
            var waterKinds = batches.SelectMany(b => StationBatchInputs(s, place, b)).Where(i => IsWaterItem(i.ItemId)).Select(i => i.ItemId).Distinct().ToList();
            var chosen = waterKinds.Where(w => picks.TryGetValue(w, out var id) && id != null).ToDictionary(w => w, w => picks[w]!.Value);
            if (chosen.Values.Distinct().Count() < chosen.Count) return ActionResult.Fail(DrawWaterCopy.Mixed);   // Q1178：同一容器不能同时承接两个水种
            foreach (var (w, cid) in chosen)
            {
                var c = FindItem(s, cid);
                if (c == null || !WaterContainerUsable(s, c)) return ActionResult.Fail(DrawWaterCopy.Changed);
                WaterIntakeMl(s, c, w, null, out var why);
                if (why != null) return ActionResult.Fail(why);
            }
            var others = batches.SelectMany(b => StationBatchInputs(s, place, b)).Any(i => !IsWaterItem(i.ItemId));
            if (!others && chosen.Count == 0)
            {
                var w0 = waterKinds.FirstOrDefault();
                return ActionResult.Fail(w0 == null ? TakeEmptyText : WaterTargetsBlocked(s, w0, null) ?? DrawWaterCopy.NeedContainer);
            }
            var moved = new List<(string Name, int Count)>();
            foreach (var b in batches)
            {
                EndStationBatchForTake(s, place, b);
                foreach (var it in StationBatchInputs(s, place, b).Where(i => !IsWaterItem(i.ItemId)).ToList())
                {
                    it.Owner = place;
                    it.PlacedOrder = null;
                    it.ReservedBy = null;
                    ResumeReleased(s, it);
                    moved.Add((ItemName(it.ItemId), it.Count));
                }
            }
            Normalize(s, place);
            var into = new List<string>();
            foreach (var w in waterKinds)
            {
                if (!chosen.TryGetValue(w, out var cid) || FindItem(s, cid) is not ItemInstance c) continue;
                var name = InstanceName(c);
                var ml = PourStationWater(s, place, batches, w, c);
                if (ml > 0) into.Add(StationWaterCopy.IntoText(ItemName(w), ml, name));
            }
            DropEmptyStationBatches(s, place, batches);
            RememberRequest(s, requestId);
            var text = (moved.Count > 0 ? TakeResultText(ZoneName(s, place), moved) : "") + string.Concat(into);
            if (text.Length > 0) Emit(s, GameEventKind.Info, text);
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>完成的一批：水产物留在本批成品格（Finished），其余产物沿原落地面。返回是否留了水。</summary>
        private bool KeepStationWaterOutputs(GameState s, string place, StationBatch b, RecipeConfig rc, List<string> made)
        {
            var kept = false;
            foreach (var kv in rc.Outputs)
            {
                if (IsWaterItem(kv.Key))
                {
                    CreateItems(s, kv.Key, kv.Value, ItemInstance.StationOwner(place, b.BatchId));
                    made.Add($"{ItemName(kv.Key)}{kv.Value * WaterUnitMl(kv.Key)}毫升");
                    kept = true;
                }
                else
                {
                    CreateItems(s, kv.Key, kv.Value, place);
                    made.Add($"{ItemName(kv.Key)}×{kv.Value}");
                }
            }
            return kept;
        }
    }
}
