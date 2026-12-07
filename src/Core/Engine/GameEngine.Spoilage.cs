using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// 独立腐败物（BM5b2，S06 文首 Q610、Q640、Q641）：有保质截止的物品到期且不在既有烹饪保护中时，原实例原位改为「腐败物」
    /// （份数、每份精确克重、原单堆上限、归属、来源、地牢奖励身份都保留），不再以原物名混在原堆里。
    /// 随身已满（转换前快照 ≥5 张或旧档超额）时该持有者本次腐败的根物品落到其真实所在区地面；未满时转换后仍超 5 张的只把放不下的新腐败物落地。
    /// 锅内子物不算根物品、不外扔。日志只写身边（主角随身、同区在场同伴随身、当前区地面／柜／设施／锅）；远处静默转换。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>腐败物物品 ID（策划 ID，S06 Q610）。</summary>
        public const string SpoiledMatterId = "spoiled_matter";

        /// <summary>腐败物拒绝原用途（逐字稿「拒绝原用途」）。</summary>
        public const string SpoiledMatterRejectText = "腐败物不能用于此操作。";

        /// <summary>
        /// 腐败物食饮拒绝（B53a，逐字稿 2026-11-15 B50a 表 rotNotEdible；S12／S06 文首 Q767）：本人食用与给同伴喂食的真实提交都用这句；
        /// 屠宰、投料等其他原用途仍用 <see cref="SpoiledMatterRejectText"/>。
        /// </summary>
        public const string SpoiledNotEdibleText = "腐败物不可食用。";

        /// <summary>输入腐败停工分句（逐字稿「输入腐败停工分句」）。</summary>
        public const string SpoiledWorkClause = "腐败部分已变为腐败物。";

        /// <summary>旧档一次迁移提示（逐字稿「旧档一次迁移提示」）。</summary>
        public const string SpoiledMigrationNote = "已将存档中过期的物品转换为腐败物。";

        /// <summary>
        /// 取出确会腐败的后果（B58，S06／S14 Q1022 用户指定「取出后腐败」，保留导致后果的真实食材清单「生肉×1」；取代 Q712「已过原保质期：{清单}。」
        /// 与「取出后失去烹饪保护，过期食材将变为腐败物。」）。「取出后腐败」与清单之间用全角冒号、清单顿号连接、句末句号是暂用拼法（策划未给整句，见开发记录 B58 暂用文案）。
        /// 只用于取出事务确会解除保护并转换的食材（Q1036 后只剩 59 前旧档越过原截止的受热食材）。
        /// </summary>
        public static string TakeOutSpoilText(IEnumerable<string> list) => $"{WillSpoilOnTakeoutText}：{string.Join("、", list)}。";

        public static bool IsSpoiledMatter(ItemInstance i) => i.ItemId == SpoiledMatterId;

        /// <summary>
        /// 清单里已腐败的同义后缀（B50a，S06 文首 Q671／Q715）：腐败物名称已说明状态，不再接「，已腐败」「 · 已腐败」；
        /// 尚未转换的其他过期原物仍按原句标出，不全局删词。
        /// </summary>
        public string SpoiledListSuffix(GameState s, ItemInstance i, string suffix) => !IsSpoiledMatter(i) && IsSpoiled(s, i) ? suffix : "";

        /// <summary>重置窗腐败统计（逐字稿 2026-11-15 Q711—Q719 表，Q715）：腐败物堆数一句、其他已过期原物堆数另一句；为 0 不出。</summary>
        public static List<string> ResetSpoiledLines(int spoiledMatterStacks, int otherStacks)
        {
            var l = new List<string>();
            if (spoiledMatterStacks > 0) l.Add($"腐败物{spoiledMatterStacks}堆（照常迁出，不可食用）。");
            if (otherStacks > 0) l.Add($"另有{otherStacks}堆物品已腐败（照常迁出，不可食用）。");
            return l;
        }

        /// <summary>原物品 ID：腐败物取转换前的原物（日志原名、锅食谱完整性、尸体判定），其余为本身。</summary>
        public static string OriginItemId(ItemInstance i) => i.SpoiledFrom ?? i.ItemId;

        /// <summary>每份克重：腐败物沿原物单件克重（实例属性），其余按配置。</summary>
        public int UnitGrams(ItemInstance i) => i.SpoiledUnitGrams ?? _items[i.ItemId].WeightGrams;

        /// <summary>单堆上限：腐败物沿原物单堆上限（实例属性），其余按配置。</summary>
        public int StackMaxOf(ItemInstance i) => Math.Max(1, i.SpoiledStackMax ?? _items[i.ItemId].StackMax);

        /// <summary>这一实例是否可堆叠：腐败物按继承的原单堆上限（原不可堆叠的尸体仍为 1），其余按配置。</summary>
        public bool IsStackableInst(ItemInstance i) => IsSpoiledMatter(i) ? StackMaxOf(i) > 1 : _items[i.ItemId].IsStackable;

        /// <summary>本实例此刻应转为腐败物：有截止、截止不晚于当前分钟、不在本次有效烹饪保护中、没有暂停保质（晾制与 B51a 生产输入按 R，不按原截止）。</summary>
        private bool DueToSpoil(GameState s, ItemInstance i) =>
            !IsSpoiledMatter(i) && i.ExpiresAt is int e && e <= s.GameMinute && i.ShelfPausedMinutes == null && _items.ContainsKey(i.ItemId) && !IsHeatProtected(s, i);

        /// <summary>原位改为腐败物：记原物、每份克重与单堆上限；不再有保质期限。其余字段（份数、归属、预留、来源、奖励身份、放入序号）不动。</summary>
        private void ToSpoiledMatter(ItemInstance i)
        {
            var cfg = _items[i.ItemId];
            i.SpoiledFrom = i.ItemId;
            i.SpoiledOrigins = new Dictionary<string, int> { [i.ItemId] = i.Count };   // B50a（Q711）：合堆前记下本次真实转换的原物与份数
            i.SpoiledUnitGrams = cfg.WeightGrams;
            i.SpoiledStackMax = cfg.IsStackable ? cfg.StackMax : 1;
            i.ItemId = SpoiledMatterId;
            i.ExpiresAt = null;
            i.ShelfFullMinutes = null;   // B58：腐败物没有新鲜度（Q1000「已转换的腐败物沿原样式」）
        }

        /// <summary>
        /// 一次到期转换事务（每个世界段末、每个变更边界 UpdateFlags、读档迁移、取出解除保护、停工结算前调用；无到期物时什么都不做）。
        /// only 非空时只转换这些实例（停工结算、取出事务）；cardSnapshot 给出事务前各持有者的根卡数（取出事务在搬动前快照），缺省为此刻。
        /// 返回身边应写的腐败句（emit 为 true 时已逐句写入日志）。
        /// </summary>
        internal List<string> ConvertDueSpoilage(GameState s, ICollection<int>? only = null, IDictionary<string, int>? cardSnapshot = null, bool emit = true, bool dropWhenFull = true)
        {
            var lines = new List<string>();
            var due = s.Items.Where(i => (only == null || only.Contains(i.InstanceId)) && DueToSpoil(s, i)).ToList();
            if (due.Count == 0) return lines;

            // 1. 事务前快照各随身持有者的根卡数（S06 Q610「先在同一到期事务前快照该持有者根卡数」）
            var carriers = due.Select(i => CarrierOf(i.Owner)).Where(a => a != null).Select(a => a!).Distinct().ToList();
            var before = carriers.ToDictionary(a => a, a => cardSnapshot != null && cardSnapshot.TryGetValue(a, out var n) ? n : RootCardCountOf(s, a));
            var work = new HashSet<int>(due.Where(i => WorkOwned(s, i)).Select(i => i.InstanceId));
            // 原物、原归属与本次实际转换份数在合堆（Normalize）前记下：合进同地已有腐败物的实例会被并掉或改份数
            var origin = due.ToDictionary(i => i.InstanceId, i => (Item: i.ItemId, Owner: i.Owner, Count: i.Count));

            // 2. 原位转换
            foreach (var i in due) ToSpoiledMatter(i);
            var touched = new HashSet<string>(due.Select(i => i.Owner));

            // 3. 随身满：快照已满／超额的整批落地；未满但转换后超 5 张的只把放不下的新腐败物（实例号大的先）落地
            var dropped = new Dictionary<int, string>();
            if (dropWhenFull)
                foreach (var actor in carriers)
                {
                    var owner = ItemInstance.CarriedOwner(actor);
                    var place = ActorPlaceOf(s, actor);
                    if (place == null) continue;
                    var roots = due.Where(i => i.Owner == owner && i.ReservedBy == null && !IsLocked(s, i)).OrderBy(i => i.InstanceId).ToList();
                    if (roots.Count == 0) continue;
                    if (before[actor] >= MaxRootCards)
                    {
                        foreach (var i in roots) { i.Owner = place; dropped[i.InstanceId] = place; }
                    }
                    else
                    {
                        for (var k = roots.Count - 1; k >= 0 && RootCardCountOf(s, actor) > MaxRootCards; k--)
                        {
                            roots[k].Owner = place;
                            dropped[roots[k].InstanceId] = place;
                        }
                    }
                    if (dropped.Values.Contains(place)) touched.Add(place);
                }
            foreach (var o in touched) Normalize(s, o);

            // 4. 身边日志：按原名与地点／归属聚合；在办工作的输入（预留、晾制中）不写普通句，由该工作的停工结果接分句
            var inPlace = new List<(string owner, string name, int n)>();
            var drops = new List<(string actor, string name, string place, int n)>();
            foreach (var i in due)
            {
                if (work.Contains(i.InstanceId)) continue;
                var (item, owner, count) = origin[i.InstanceId];
                if (NearPlaceOf(s, owner) != s.Ground) continue;
                var name = ItemName(item);
                if (dropped.TryGetValue(i.InstanceId, out var place))
                {
                    var actor = CarrierOf(owner)!;
                    var k = drops.FindIndex(x => x.actor == actor && x.name == name && x.place == place);
                    if (k < 0) drops.Add((actor, name, place, count)); else drops[k] = (actor, name, place, drops[k].n + count);
                }
                else
                {
                    var k = inPlace.FindIndex(x => x.owner == owner && x.name == name);
                    if (k < 0) inPlace.Add((owner, name, count)); else inPlace[k] = (owner, name, inPlace[k].n + count);
                }
            }
            foreach (var x in inPlace) lines.Add($"{x.name}×{x.n}已腐败，变为腐败物×{x.n}。");
            foreach (var x in drops) lines.Add($"{ActorDisplayName(s, x.actor)}的{x.name}×{x.n}已腐败，变为腐败物并放在{GroundPlaceText(s, x.place)}地面。");
            if (emit) foreach (var l in lines) Emit(s, GameEventKind.Info, l);
            return lines;
        }

        // ───────────── B50a（S06 文首 Q711）：腐败物多来源份数账 ─────────────

        /// <summary>
        /// 从来源账里取出 take 份（拆堆、部分转移、消耗共用）：按原物 ID 序数升序先分已知，已知不够的部分即未知；账内减同量、减到 0 的项删除。
        /// 返回取出的已知部分（没有为 null）。不会把整张账复制给子堆，全局已知份数守恒。
        /// </summary>
        internal static Dictionary<string, int>? TakeOriginsFrom(Dictionary<string, int>? pool, int take)
        {
            if (pool == null || pool.Count == 0 || take <= 0) return null;
            Dictionary<string, int>? got = null;
            foreach (var k in pool.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
            {
                if (take <= 0) break;
                var n = Math.Min(take, pool[k]);
                if (n <= 0) { pool.Remove(k); continue; }
                (got ??= new Dictionary<string, int>())[k] = n;
                if ((pool[k] -= n) <= 0) pool.Remove(k);
                take -= n;
            }
            return got;
        }

        /// <summary>从一堆的来源账取出 take 份（见 TakeOriginsFrom）；这堆账取空后置 null。</summary>
        internal static Dictionary<string, int>? TakeOrigins(ItemInstance donor, int take)
        {
            var got = TakeOriginsFrom(donor.SpoiledOrigins, take);
            if (donor.SpoiledOrigins is { Count: 0 }) donor.SpoiledOrigins = null;
            return got;
        }

        /// <summary>两份来源账合并（同原物相加）；都没有为 null。</summary>
        internal static Dictionary<string, int>? MergeOrigins(Dictionary<string, int>? a, Dictionary<string, int>? b)
        {
            if (b == null || b.Count == 0) return a;
            var r = a ?? new Dictionary<string, int>();
            foreach (var kv in b.Where(kv => kv.Value > 0))
                r[kv.Key] = (r.TryGetValue(kv.Key, out var n) ? n : 0) + kv.Value;
            return r.Count == 0 ? null : r;
        }

        /// <summary>这堆可证明的已知份数（内部未知量 = Count − 它；不显示）。</summary>
        public static int KnownOriginCount(ItemInstance i) => i.SpoiledOrigins?.Values.Where(v => v > 0).Sum() ?? 0;

        /// <summary>
        /// 一组腐败物实物的已知来源（同原物合计，按原物 ID 序数升序）：只计这组自身的账，不跨卡拼接；没有已知项为空表。
        /// </summary>
        public List<(string OriginId, int Count)> KnownOrigins(IEnumerable<ItemInstance> items)
        {
            Dictionary<string, int>? sum = null;
            foreach (var i in items.Where(IsSpoiledMatter)) sum = MergeOrigins(sum, i.SpoiledOrigins);
            return sum == null ? new List<(string, int)>() : sum.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)).ToList();
        }

        /// <summary>腐败物已知来源标题（逐字稿 Q711「腐败物已知来源标题，无已知项整段隐藏」）。</summary>
        public const string OriginTitle = "来源";

        /// <summary>
        /// 腐败物已知来源各项「{原物名}×{已知份数}」（逐字稿 Q711「已知来源单项」）：同原物只一次、按原物 ID 稳定升序、公开名；
        /// 只计传入这组实物自身的账（整卡传整卡、单批传单批），没有已知项为空表——不写未知、不补满额。
        /// </summary>
        public List<string> OriginEntries(IEnumerable<ItemInstance> items)
        {
            var named = new List<(string Name, int Count)>();
            foreach (var (id, n) in KnownOrigins(items))
            {
                var name = _items.ContainsKey(id) ? ItemName(id) : id;
                var k = named.FindIndex(x => x.Name == name);
                if (k < 0) named.Add((name, n)); else named[k] = (name, named[k].Count + n);
            }
            return named.Select(x => $"{x.Name}×{x.Count}").ToList();
        }

        /// <summary>紧凑来源清单「来源：{来源清单}」（逐字稿 Q711，各项顿号连接）；没有已知项为 null（连标题也不显示）。</summary>
        public string? OriginListText(IEnumerable<ItemInstance> items)
        {
            var e = OriginEntries(items);
            return e.Count == 0 ? null : $"{OriginTitle}：{string.Join("、", e)}";
        }

        /// <summary>
        /// 腐败物物理明细「×{总份数} · 每份{重量}公斤」（逐字稿 Q711，无来源也保留）；needCap 时接「 · 每堆最多{上限}份」（Q669／Q711 必要时附真实继承上限）。
        /// 重量按这批实物的每份精确克重转两位小数公斤（配置占位 1 克／2 份不参与）。
        /// </summary>
        public string SpoiledPhysicalText(IReadOnlyCollection<ItemInstance> stacks, bool needCap) =>
            $"×{stacks.Sum(i => i.Count)} · " + SpoiledUnitText(stacks, needCap);

        /// <summary>物理明细去掉份数的部分「每份{重量}公斤」（needCap 时接「 · 每堆最多{上限}份」），供已写份数的后层悬停接在后面。</summary>
        public string SpoiledUnitText(IReadOnlyCollection<ItemInstance> stacks, bool needCap)
        {
            var head = stacks.First();
            return $"每份{Fmt.KgValue(UnitGrams(head))}公斤" + (needCap ? $" · 每堆最多{StackMaxOf(head)}份" : "");
        }

        /// <summary>腐败物叠卡后层角标／悬停「第{序号}批×{数量}」（逐字稿 Q715，不再重复已腐败）。</summary>
        public static string SpoiledLayerText(int ordinal, int count) => $"第{ordinal}批×{count}";

        /// <summary>当前物品详情里腐败物的说明（逐字稿 Q715；B53b 按 S06／S12 文首 2026-11-17 §Q867 B 定稿，区分「放下」与「永久丢弃」）。</summary>
        public const string SpoiledMatterDetailText = "不可食用或用于配方。可放下或永久丢弃。";

        /// <summary>当前物品详情里尚未转换的过期原物的说明（B53b，S06／S12 文首 2026-11-17 §Q867 B 定稿；原写在 ItemDetail.razor）。</summary>
        public const string ExpiredOriginalDetailText = "已腐败，不能食用或用于配方。仍有重量，可放下或永久丢弃。";

        /// <summary>这一批在同一列明细里是否要附上限：另有每份克重相同而继承上限不同的腐败物批（否则两行无法区分）。</summary>
        public bool NeedsStackCapNote(IEnumerable<ItemBatch> all, ItemBatch b)
        {
            var h = b.Stacks[0];
            if (!IsSpoiledMatter(h)) return false;
            return all.Any(o => o != b && o.Stacks.Count > 0 && IsSpoiledMatter(o.Stacks[0]) && UnitGrams(o.Stacks[0]) == UnitGrams(h) && StackMaxOf(o.Stacks[0]) != StackMaxOf(h));
        }

        /// <summary>旧档迁移（存档 50→51）：一次转换全部到期物、不写逐物句；有转换时写一次迁移提示。返回是否有转换。</summary>
        internal bool MigrateSpoilage(GameState s)
        {
            if (!s.Items.Any(i => DueToSpoil(s, i))) return false;
            ConvertDueSpoilage(s, emit: false);
            Emit(s, GameEventKind.Info, SpoiledMigrationNote);
            return true;
        }

        /// <summary>转换一项工作的输入（停工结算前，静默）：只转这些实例里已到期的；返回其中是否有腐败物（用于接「腐败部分已变为腐败物。」）。</summary>
        private bool SpoilWorkInputs(GameState s, ICollection<int> ids)
        {
            ConvertDueSpoilage(s, ids, emit: false, dropWhenFull: false);
            return s.Items.Any(i => ids.Contains(i.InstanceId) && IsSpoiledMatter(i));
        }

        /// <summary>随身 owner 的持有者（主角 carried、同伴 carried:&lt;id&gt;）；不是随身为 null。</summary>
        private static string? CarrierOf(string owner)
        {
            if (owner == ItemInstance.Carried) return GameState.PlayerId;
            const string prefix = ItemInstance.Carried + ":";
            return owner.StartsWith(prefix) ? owner.Substring(prefix.Length) : null;
        }

        /// <summary>在办工作的输入：行动预留，或晾制中（含已腐败停止待清理）那一位里的原料，或陶窑／净水台在办批内的原料（B51c2a1）。</summary>
        private bool WorkOwned(GameState s, ItemInstance i)
        {
            if (i.ReservedBy != null) return true;
            // B51c2b（S11 §Q870 B／§Q924 B）：余料条目／余料位的余料已解锁、恢复正常保质，不再是在办工作的输入
            if (ItemInstance.TryStation(i.Owner, out var splace, out var sbid)) return StationBatchAt(s, splace, sbid) is StationBatch sb && IsProcessing(sb);
            if (!ItemInstance.TryDrying(i.Owner, out var place, out var slot)) return false;
            var b = DryingSlotAt(s, place, slot);
            return b != null && b.Status != DryingSlot.Done && b.Status != DryingSlot.Residual;
        }

        /// <summary>
        /// 角色此刻真实所在的区（place）：主角为当前地面；同行同伴随主角；候补在其居所区；都不是（不在名册）为 null。
        /// </summary>
        private string? ActorPlaceOf(GameState s, string actorId)
        {
            if (actorId == GameState.PlayerId) return s.Ground;
            if (IsReserve(s, actorId)) return ReservePlace(s, actorId);
            if (s.Party.Contains(actorId)) return s.Ground;
            return null;
        }

        /// <summary>物品所在的区（place），用于判定是否在玩家身边：锅取锅所在；随身／穿戴取持有者所在；设施、晾制位、陶窑／净水台批取其区；屋柜取屋内；遗物箱等为 null。</summary>
        private string? NearPlaceOf(GameState s, string owner)
        {
            for (var depth = 0; depth < 4; depth++)
            {
                if (ItemInstance.TryContainerId(owner, out var potId))
                {
                    var pot = FindItem(s, potId);
                    if (pot == null) return null;
                    owner = pot.Owner;
                    continue;
                }
                if (CarrierOf(owner) is string actor) return ActorPlaceOf(s, actor);
                if (ItemInstance.TryEquip(owner, out var wearer, out _)) return ActorPlaceOf(s, wearer);
                if (ItemInstance.TryFacilityId(owner, out var fid)) return FacilityLocation(fid);
                if (ItemInstance.TryDrying(owner, out var dplace, out _)) return dplace;
                if (ItemInstance.TryStation(owner, out var splace, out _)) return splace;
                if (ItemInstance.TrySafehouseStorage(owner, out var shid)) return ItemInstance.SafehouseFloorOwner(shid);
                return IsGroundOwner(owner) ? owner : null;
            }
            return null;
        }

        /// <summary>「{地点}{区域后缀}」：已建安全屋分区的地点接「屋内」「屋外」，无分区省略（S06 Q610 随身满落地句）。</summary>
        private string GroundPlaceText(GameState s, string place)
        {
            if (!TryPlace(place, out var loc, out var zone)) return LocName(place);
            if (zone == SafehouseZone) return LocName(loc) + "屋内";
            return SafehouseBuilt(s, loc) ? LocName(loc) + "屋外" : LocName(loc);
        }
    }
}
