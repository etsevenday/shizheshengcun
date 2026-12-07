using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B61a2b 净水片的玩家可见文字。规则出处 S10 B61a2 Q1113、Q1127、Q1136、Q1138、Q1179；文字为 12-02／12-07 次要按 A 的暂用句
    /// （开发记录 B61a2b「暂用文案」），开工结果句为本批暂用（策划案未给）。
    /// </summary>
    public static class PurifyCopy
    {
        /// <summary>暂用（12-02 次要按 A）：选容器层标题。</summary>
        public const string PickTitle = "选择脏水容器";
        /// <summary>暂用（12-07 次要按 A）：选容器行「{容器名}（{随身/地面}） · 脏水{毫升}毫升」，整只勾选。</summary>
        public const string Row = "{容器名}（{位置}） · 脏水{毫升}毫升";
        /// <summary>暂用（12-02 次要按 A）：已选合计「已选{毫升}/2000毫升」。</summary>
        public const string Picked = "已选{毫升}/{需}毫升";
        /// <summary>暂用（12-07 次要按 A）：确认按钮「用净水片（20分钟后变净水）」。</summary>
        public const string Confirm = "用净水片（{分钟}分钟后变净水）";
        /// <summary>暂用（12-02 次要按 A）：合计不正好一批时。</summary>
        public const string NotExact = "所选脏水须正好{需}毫升。";
        /// <summary>暂用（12-02 次要按 A）：处理中状态。</summary>
        public const string Status = "净水片处理中 · 还剩{分钟}分钟";
        /// <summary>暂用（12-02 次要按 A）：详情取消按钮。</summary>
        public const string Cancel = "取消净化";
        /// <summary>暂用（12-02 次要按 A）：取消说明。</summary>
        public const string CancelHint = "取消后水仍是脏水，净水片不退。";
        /// <summary>暂用（12-02 次要按 A）：处理中容器的加水／倒水／弃水置灰句。</summary>
        public const string Locked = "净水片处理中，不能加水、倒水或丢弃水。";
        /// <summary>暂用（12-02 次要按 A）：到点日志。</summary>
        public const string Done = "净水片处理完成：{容器名}等{n}件，{毫升}毫升脏水变为净水。";
        /// <summary>暂用（12-02 次要按 A）：取消日志。</summary>
        public const string Cancelled = "已取消净水片处理，水仍是脏水。";
        /// <summary>暂用（本批，策划案未给开工结果句）：开工日志。</summary>
        public const string Started = "放入净水片：{容器名}等{n}件，共{毫升}毫升脏水，{分钟}分钟后变为净水。";
        /// <summary>暂用（12-02 次要按 A）：制作面板配方标签。</summary>
        public const string RowLabel = "（放片后{分钟}分钟，可做别的事）";
        /// <summary>暂用（12-07 次要按 A）：制作列表材料行「脏水 {可凑}/2000毫升」。</summary>
        public const string Material = "脏水 {可凑}/{需}毫升";
        /// <summary>暂用（B61a2b 试玩修复 3，02 Q1113 暂用登记）：配方产物、右栏与「本次制作」的产物写法（原「净水×20」，撤水卡后净水不另出）。</summary>
        public const string Output = "所选容器内脏水{毫升}毫升原位变为净水";
        public static string OutputText(int ml) => Output.Replace("{毫升}", ml.ToString());

        public static string RowText(string name, string place, int ml) => Row.Replace("{容器名}", name).Replace("{位置}", place).Replace("{毫升}", ml.ToString());
        public static string PickedText(int ml, int need) => Picked.Replace("{毫升}", ml.ToString()).Replace("{需}", need.ToString());
        public static string ConfirmText(int minutes) => Confirm.Replace("{分钟}", minutes.ToString());
        public static string NotExactText(int need) => NotExact.Replace("{需}", need.ToString());
        public static string StatusText(int minutes) => Status.Replace("{分钟}", minutes.ToString());
        public static string DoneText(string name, int n, int ml) => Done.Replace("{容器名}", name).Replace("{n}", n.ToString()).Replace("{毫升}", ml.ToString());
        public static string StartedText(string name, int n, int ml, int minutes) =>
            Started.Replace("{容器名}", name).Replace("{n}", n.ToString()).Replace("{毫升}", ml.ToString()).Replace("{分钟}", minutes.ToString());
        public static string RowLabelText(int minutes) => RowLabel.Replace("{分钟}", minutes.ToString());
        public static string MaterialText(int have, int need) => Material.Replace("{可凑}", have.ToString()).Replace("{需}", need.ToString());
    }

    /// <summary>净水片选容器层的一行（只列合格的，Q1136）。</summary>
    public sealed class TabletPickRow
    {
        public int InstanceId { get; set; }
        public string Name { get; set; } = "";
        /// <summary>「随身」「地面」。</summary>
        public string Place { get; set; } = "";
        /// <summary>整只现存脏水毫升（勾选即全用）。</summary>
        public int Ml { get; set; }
        public string Text { get; set; } = "";
    }

    /// <summary>
    /// B61a2b 净水片在原容器里净化（S10 B61a「净水片原容器净化，所选容器脏水合计恰好一批」；B61a2 Q1113、Q1127、Q1136、Q1138、Q1179；S08 文首）：
    /// <list type="bullet">
    /// <item>开工（Q1136 A）：手工制作「净水片处理脏水」，勾选本人随身与当前区地面只装脏水的水瓶、分量水壶、离火的锅（已占用、预留、处理中、同伴随身、火堆上的不列），
    /// 整只现存脏水合计正好一批（配方原用量 20 份×100 毫升＝2,000 毫升）才可确认；确认耗 1 片（沿原取料，可经授权由同伴补），0 分钟。</item>
    /// <item>计时（Q1127 A、Q1113）：绑定所选容器实例，从用片时起按世界时间计配方原耗时（不吃工作加速），人物照常行动、可带着容器走。</item>
    /// <item>处理中（Q1127、Q1138 A、Q1179 A）：按原饮水资格仍可喝（脏水结算）；不能添水、倒水、丢弃水、再次参与净化，整件永久丢弃沿「物品被占用，不能丢弃。」，
    /// 锅拖到火堆静默；可在随身与地面间搬、交给同伴、入柜、封存，计时跟随实例。详情可取消整批，取消不退片、不给经验。</item>
    /// <item>到点（Q1113、Q1179）：各容器实际余下的脏水在实际位置原位转为等量净水，空的保持空，不在了的跳过；经验按实际转化毫升走原净化日额。</item>
    /// </list>
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>净水片配方（S08「净水片处理脏水」）。</summary>
        public const string TabletRecipeId = "ex_tablet_water";
        public const string DirtyWaterId = "dirty_water";

        public bool IsTabletRecipe(RecipeConfig rc) => rc.Id == TabletRecipeId;

        /// <summary>一批净水片要的脏水毫升（配方原用量：脏水份数×每份毫升）。</summary>
        public int TabletBatchMl => _recipes.TryGetValue(TabletRecipeId, out var rc) && rc.Inputs.TryGetValue(DirtyWaterId, out var n) ? n * WaterUnitMl(DirtyWaterId) : 0;

        /// <summary>净水片批次的计时分钟（配方原耗时）。</summary>
        public int TabletMinutes => _recipes.TryGetValue(TabletRecipeId, out var rc) ? rc.BaseMinutes : 0;

        /// <summary>这件容器所在的在办净水片批次；不在处理中为 null。</summary>
        public PurifyBatch? PurifyBatchOf(GameState s, ItemInstance c) => s.PurifyBatches.FirstOrDefault(b => b.ContainerIds.Contains(c.InstanceId));

        /// <summary>这件容器是否正在净水片处理中（Q1127：不能添水、倒水、弃水、再次参与净化）。</summary>
        public bool IsPurifying(GameState s, ItemInstance c) => PurifyBatchOf(s, c) != null;

        /// <summary>处理中容器详情的状态句「净水片处理中 · 还剩{分钟}分钟」；不在处理中为 null。</summary>
        public string? PurifyStatus(GameState s, ItemInstance c) =>
            PurifyBatchOf(s, c) is PurifyBatch b ? PurifyCopy.StatusText(Math.Max(0, b.DoneMinute - s.GameMinute)) : null;

        /// <summary>
        /// 能勾选的脏水容器（Q1136 A）：本人随身或当前区地面（WaterContainerUsable：不在火堆、柜里、同伴身上，未预留未占用）的瓶、壶、锅，
        /// 只装脏水、整只现存脏水都可用（没有预留），不在处理中；不含滤水器。随身在前，同处按实例号。
        /// </summary>
        public List<TabletPickRow> TabletCandidates(GameState s)
        {
            var rows = new List<TabletPickRow>();
            foreach (var c in s.Items.Where(c => WaterContainerUsable(s, c) && !IsFilter(c) && ContainerLiquid(s, c) == DirtyWaterId)
                         .OrderBy(c => c.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(c => c.InstanceId))
            {
                var ml = ContainerMl(s, c);
                if (ml <= 0 || ContainerFreeMl(s, c) != ml) continue;
                var name = InstanceName(c);
                var place = c.Owner == ItemInstance.Carried ? "随身" : "地面";
                rows.Add(new TabletPickRow { InstanceId = c.InstanceId, Name = name, Place = place, Ml = ml, Text = PurifyCopy.RowText(name, place, ml) });
            }
            return rows;
        }

        /// <summary>制作列表材料行「脏水 {可凑}/2000毫升」的{可凑}：可勾选容器的脏水合计（暂用口径：本人随身＋当前区地面）。</summary>
        public int TabletDirtyAvailableMl(GameState s) => TabletCandidates(s).Sum(r => r.Ml);

        /// <summary>净水片同伴供料报价（Q596：只就净水片这一项；脏水只用本人勾选的容器）。</summary>
        public CompanionSupplyQuote TabletCompanionQuote(GameState s, bool consent) =>
            QuoteCompanionSupply(s, TabletMaterialLines(s), consent, false);

        private IEnumerable<(string ItemId, int Need, int Own)> TabletMaterialLines(GameState s) =>
            _recipes.TryGetValue(TabletRecipeId, out var rc)
                ? rc.Inputs.Where(kv => !IsWaterItem(kv.Key)).Select(kv => (kv.Key, kv.Value, AvailableCount(s, kv.Key, true)))
                : Enumerable.Empty<(string, int, int)>();

        /// <summary>
        /// 用净水片能不能确认（Q1136 A）：门槛（战斗、对白、忙碌）→ 配方显现、知识与技能 → 所选容器仍合格（否则「容器已变，请重选。」）→ 整只脏水合计正好一批
        /// （「所选脏水须正好2000毫升。」）→ 净水片（本人随身＋当前地面，授权时同伴补；不足沿原「缺少{物}（{有}/{需}）」）。能为 null。
        /// </summary>
        public string? TabletBlocked(GameState s, IReadOnlyCollection<int> ids, bool useCompanions, string? supplyKey, out List<CompanionTake> takes)
        {
            takes = new List<CompanionTake>();
            if (!_recipes.TryGetValue(TabletRecipeId, out var rc)) return "配方不存在";
            if (s.Battle != null) return "战斗中不能整理物品或饮水";
            if (DialogueLocked(s)) return DialogueLockedReason;
            if (IsBusy(s)) return "行动进行中，不能整理物品";
            if (!RecipeVisible(s, rc)) return RecipeNotFoundText;
            if (RecipeUnknownReason(s, rc) is string unknown) return unknown;
            foreach (var kv in rc.MinSkills)
            {
                var lv = SkillLevel(s, kv.Key);
                if (lv < kv.Value) return $"需要{SkillName(kv.Key)}{kv.Value}级（当前{lv}级）";
            }
            var rows = TabletCandidates(s);
            var picked = ids.Distinct().ToList();
            if (picked.Count == 0) return PurifyCopy.NotExactText(TabletBatchMl);
            if (picked.Any(id => rows.All(r => r.InstanceId != id))) return DrawWaterCopy.Changed;
            var ml = rows.Where(r => picked.Contains(r.InstanceId)).Sum(r => r.Ml);
            if (ml != TabletBatchMl) return PurifyCopy.NotExactText(TabletBatchMl);
            var lines = TabletMaterialLines(s).ToList();
            if (CompanionSupplyCheck(s, useCompanions, supplyKey, lines, out takes) is string coWhy) return coWhy;
            foreach (var (item, need, own) in lines)
            {
                var have = own + takes.Where(t => t.ItemId == item).Sum(t => t.Count);
                if (have < need) return $"缺少{ItemName(item)}（{have}/{need}）";
            }
            return null;
        }

        /// <summary>用净水片（0 分钟）：耗 1 片（先本人随身、当前地面，再同伴分配），建一批绑定所选容器，从现在起计时。</summary>
        private ActionResult UseTablet(GameState s, InstantRequest r)
        {
            var why = TabletBlocked(s, r.ContainerIds, r.UseCompanions, r.SupplyKey, out var takes);
            if (why != null) return ActionResult.Fail(why);
            var rc = _recipes[TabletRecipeId];
            foreach (var kv in rc.Inputs.Where(kv => !IsWaterItem(kv.Key)))
            {
                var ids = ReserveWithCompanions(s, kv.Key, kv.Value, -1, takes);
                s.Items.RemoveAll(i => ids.Contains(i.InstanceId));
            }
            var rows = TabletCandidates(s).Where(x => r.ContainerIds.Contains(x.InstanceId)).ToList();
            var batch = new PurifyBatch
            {
                BatchId = s.NextInstanceId++, RecipeId = rc.Id, StartMinute = s.GameMinute, DoneMinute = s.GameMinute + rc.BaseMinutes,
                ContainerIds = r.ContainerIds.Distinct().ToList(), XpSkill = rc.XpSkill ?? Crafting,
            };
            s.PurifyBatches.Add(batch);
            Emit(s, GameEventKind.Info, PurifyCopy.StartedText(rows[0].Name, rows.Count, rows.Sum(x => x.Ml), rc.BaseMinutes));
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>从处理中容器的详情取消整批（Q1127：取消后水仍是脏水，净水片不退，不给经验）。门槛只看战斗与对白（容器在哪都能取消）。</summary>
        private ActionResult CancelTablet(GameState s, InstantRequest r)
        {
            var c = FindItem(s, r.InstanceId);
            var b = c == null ? null : PurifyBatchOf(s, c);
            if (b == null) return ActionResult.Fail(DrawWaterCopy.Changed);
            if (s.Battle != null) return ActionResult.Fail("战斗中不能整理物品或饮水");
            if (DialogueLocked(s)) return ActionResult.Fail(DialogueLockedReason);
            s.PurifyBatches.Remove(b);
            Emit(s, GameEventKind.Info, PurifyCopy.Cancelled);
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>
        /// 每个世界 5 分钟段：到点的净水片批次在各容器实际位置把余下脏水原位转为等量净水（Q1113、Q1179）；容器不在了或已空的跳过（Q1138）。
        /// 经验按实际转化毫升（Q1113），走原净化日额。读档沿原完成时刻，不重复结算。
        /// </summary>
        private void AdvancePurifyBatches(GameState s)
        {
            foreach (var b in s.PurifyBatches.Where(b => s.GameMinute >= b.DoneMinute).ToList())
            {
                s.PurifyBatches.Remove(b);
                var names = new List<string>();
                var total = 0;
                foreach (var id in b.ContainerIds)
                {
                    if (FindItem(s, id) is not ItemInstance c || ContainerLiquid(s, c) != DirtyWaterId) continue;
                    var name = InstanceName(c);
                    var ml = ContainerMl(s, c);
                    if (ml <= 0) continue;
                    if (IsPot(c))
                        foreach (var w in PotLiquids(s, c.InstanceId)) w.ItemId = CleanWaterId;
                    else c.LiquidId = CleanWaterId;
                    names.Add(name);
                    total += ml;
                }
                if (names.Count == 0) continue;
                SyncFacilities(s);
                var xp = PurifiedWaterXp(s, b.XpSkill, total);
                Emit(s, GameEventKind.FacilityDone, PurifyCopy.DoneText(names[0], names.Count, total) + xp + "。");
                UpdateFlags(s);
            }
        }
    }
}
