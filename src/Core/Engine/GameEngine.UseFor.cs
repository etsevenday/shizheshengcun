using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B65a（S07 D12）：「用于…」一行办的是哪种事——原卡对卡／卡对槽动作、给同行者喂食喂水、给同行者用药。</summary>
    public enum UseForKind { Drop, Feed, Medicine }

    /// <summary>
    /// B65a（S07 D12、Q1071 B、Q1072 A）：「用于…」清单的一行。只读：打开、浏览不执行；选定时按 <see cref="GameEngine.UseForPick"/> 重验这一行。
    /// </summary>
    public sealed class UseForOption
    {
        public UseForKind Kind { get; set; }
        /// <summary>这一行的身份：原动作 d#{落点键}#{事务键}、喂食喂水 f#{同行者}、用药 m#{同行者}。选定时按它重验，不换别的目标或别人。</summary>
        public string Key { get; set; } = "";
        /// <summary>行文字「{短动作} · {目标名}」，同名目标后加「（第{n}个）」（Q1072 A）。</summary>
        public string Text { get; set; } = "";
        /// <summary>原动作行的落点键（与拖放同一键）；其余为空。</summary>
        public string TargetKey { get; set; } = "";
        /// <summary>喂食喂水、用药行的同行者；其余为空。</summary>
        public string ActorId { get; set; } = "";
        /// <summary>原动作行这一刻的落点解析（合法）；其余为 null。</summary>
        public DropIntent? Intent { get; set; }
    }

    /// <summary>B65a「用于…」的字样。</summary>
    public static class UseForCopy
    {
        /// <summary>入口按钮与选择层标题：S07 D12 入口名逐字；标题沿入口名（Q1072 A）。</summary>
        public const string Title = "用于…";
        /// <summary>行文字「{短动作} · {目标名}」的分隔（Q1072 A）。</summary>
        public const string Sep = " · ";
        /// <summary>同名目标按当前显示顺序加「（第{n}个）」（Q1072 A）。</summary>
        public static string Nth(int n) => $"（第{n}个）";
        /// <summary>设施内的槽「{设施名} · 加工位{序号}」（Q1072 A）。</summary>
        public static string Slot(string facility, int no) => $"{facility}{Sep}加工位{no}";
        /// <summary>同行者行的短动作（派活给定的暂用句：「喂食 · {姓名}」「喂水 · {姓名}」「用药 · {姓名}」）。</summary>
        public const string Feed = "喂食";
        public const string Water = "喂水";
        public const string Medicine = "用药";
        /// <summary>给同行者用药的拒绝原因前缀「{姓名}：」（派活给定的暂用口径）。</summary>
        public static string Patient(string name, string why) => $"{name}：{why}";
        /// <summary>给同行者用药的行动标签与日志开头（暂用，沿自用「使用1份{药名}」）。确认文字「{标签}·5分钟」、结果句「{标签}：{N02 效果分项}。」同自用。</summary>
        public static string MedLabel(string name, string item) => $"给{name}使用1份{item}";
        /// <summary>患者已不在同地同区的同行队伍里（暂用，沿同行食饮 InvalidTarget 冒号后的原句）。</summary>
        public const string PatientAbsent = "目标不在同地点、同区域的同行队伍中。";
        /// <summary>患者已死亡（暂用，沿同行食饮 DeadTarget 冒号后的原句）。</summary>
        public const string PatientDead = "目标已死亡。";
        /// <summary>这件不是可给同行者用的药品／护理品（暂用；清单里不会列出，只在请求本身不对时出现）。</summary>
        public const string NotMedicine = "这件物品不能给同行者使用。";
    }

    public sealed partial class GameEngine
    {
        /// <summary>
        /// 「用于…」只收合法卡对卡、卡对槽用途（S07 D12「普通移动、整理、存取与交接继续用既有拖拽、转移箭头或原入口」）：
        /// 移动、调整位置、合堆、取出不列；D14 的「选择操作」层按它的各项展开。
        /// </summary>
        private static bool UseForVerb(DropVerb v) =>
            v is not (DropVerb.None or DropVerb.Reorder or DropVerb.Transfer or DropVerb.TakeOut or DropVerb.Choose);

        /// <summary>药品（绷带、抗生素、特效药）与护理品（止泻药粉、口服补液、应急恢复剂）可从「用于…」给合格同行者用（S12 Q1117 B，取代 Q167 战外仅本人）。</summary>
        public static bool CompanionMedicine(ItemConfig cfg) => cfg.Use != null && (cfg.Use.IsMedicine || cfg.Use.IsCare);

        /// <summary>
        /// 「用于…」的候选落点（S07 D12「目标只列本地图当前可公开、能按原权限被该卡操作的真实实例及目标位置」），按主界面显示顺序：
        /// 当前区火堆、有燃料需求的工坊、晾制架各位、未完工工地、资源点、当前地点卡、随身与当前地面的物品卡（含本区火堆上的锅）。
        /// 只给键与名，合法性全交原落点解析（<see cref="ResolveDrop"/>）。
        /// </summary>
        private List<(string key, string name)> UseForTargets(GameState s)
        {
            var list = new List<(string, string)>();
            foreach (var fr in FiresIn(s, s.Ground)) list.Add(($"fire:{fr.Key}", CardStates.FireName(fr.Fac)));
            foreach (var v in FacilityCardsHere(s))
                if (v.Workspace is CraftWorkspace w && StationFuelItems(v.StationId).Count > 0) list.Add(($"fac:{w.PublicId ?? w.StationId}", v.Name));
            if (DryingRackHere(s))
            {
                var rack = DryingStation?.Name ?? DryingStationId;
                for (var k = 0; k < DryingSlotCount; k++) list.Add(($"dryslot:{k}", UseForCopy.Slot(rack, k + 1)));
            }
            foreach (var v in SitesHere(s)) list.Add(($"site:{v.Id}", v.Name));
            foreach (var r in ResourceCardsHere(s)) list.Add(($"res:{r.NodeId}", r.Name));
            list.Add(($"loc:{s.CurrentLocation}", LocName(s.CurrentLocation)));
            var seen = new HashSet<string>();
            foreach (var i in s.Items.Where(x => !x.IsWorn && (x.Owner == ItemInstance.Carried || x.Owner == s.Ground)).OrderBy(x => x.Owner == ItemInstance.Carried ? 0 : 1).ThenBy(x => x.InstanceId))
            {
                var key = CardKey(i);
                if (seen.Add(key)) list.Add(($"card:{key}", _items[i.ItemId].IsStackable ? CardTitle(i.ItemId, CardSideOf(i)) : InstanceName(i)));
            }
            foreach (var fr in FiresIn(s, s.Ground))
                foreach (var pot in s.Items.Where(x => x.Owner == fr.Owner && IsPot(x)).OrderBy(x => x.InstanceId))
                    list.Add(($"card:{CardKey(pot)}", InstanceName(pot)));
            return list;
        }

        /// <summary>
        /// S07 D12「用于…」（B65 Q1071 B、Q1117 B、Q1072 A）：这张卡此刻实际可用的候选。只读，不改状态、不抽随机。
        /// <list type="bullet">
        /// <item>原卡对卡／卡对槽用途：对每个候选落点走与拖放同一解析，合法且不是普通移动整理的列出，按实际事务去重；行「{短动作} · {目标名}」。
        /// 材料拖材料或营地地点卡有两条以上候选时拖影写「选择操作」，这里沿一条候选时的「查看可制作的配方」（选中后仍开原候选面板）。</item>
        /// <item>食物、水：卡下原「给同行者食用／饮用」入口可用时，列这一份现在能喂给的每名在场同行者「喂食／喂水 · {姓名}」。</item>
        /// <item>药品、护理品：列这一份现在能给其用药的每名在场同行者「用药 · {姓名}」（S12 Q1117）。</item>
        /// </list>
        /// 同名行按出现顺序加「（第{n}个）」。死亡、战斗中为空。useInstanceId 是卡下自用／食饮入口所用的那一份（组卡为组里最早有效那份，水壶水瓶为本件）。
        /// </summary>
        public List<UseForOption> UseForOptions(GameState s, DropSource src, int? useInstanceId)
        {
            var list = new List<UseForOption>();
            if (s.Progress.Dead || s.Battle != null) return list;
            var tx = new HashSet<string>();
            foreach (var (key, name) in UseForTargets(s))
            {
                var dst = DropTarget.Parse(key);
                if (dst == null) continue;
                var intent = ResolveDrop(s, src, dst);
                if (!intent.Ok) continue;
                foreach (var i in intent.Verb == DropVerb.Choose ? intent.Choices : new List<DropIntent> { intent })
                {
                    if (!i.Ok || !UseForVerb(i.Verb)) continue;
                    var t = DropTxKey(i);
                    if (!tx.Add(t)) continue;
                    var act = i.Verb == DropVerb.PreviewRecipe && i.Short == DropShortCopy.Choose ? DropShortCopy.Recipes : i.Short;
                    list.Add(new UseForOption { Kind = UseForKind.Drop, Key = $"d#{key}#{t}", Text = act + UseForCopy.Sep + name, TargetKey = key, Intent = i });
                }
            }
            if (useInstanceId is int id && FindItem(s, id) is ItemInstance it)
            {
                if (FeedEntry(s, id) is FeedEntryInfo fe && fe.Blocked == null)
                    foreach (var t in FeedTargets(s))
                        if (FeedBlocked(s, UseForFeedRequest(fe, t.ActorId)) == null)
                            list.Add(new UseForOption { Kind = UseForKind.Feed, Key = $"f#{t.ActorId}", ActorId = t.ActorId, Text = (fe.IsWater ? UseForCopy.Water : UseForCopy.Feed) + UseForCopy.Sep + t.Name });
                if (CompanionMedicine(_items[it.ItemId]))
                    foreach (var t in FeedTargets(s))
                        if (CanStart(s, ActionRequest.UseOn(id, t.ActorId)) == null)
                            list.Add(new UseForOption { Kind = UseForKind.Medicine, Key = $"m#{t.ActorId}", ActorId = t.ActorId, Text = UseForCopy.Medicine + UseForCopy.Sep + t.Name });
            }
            foreach (var g in list.GroupBy(o => o.Text).Where(g => g.Count() > 1).ToList())
            {
                var n = 0;
                foreach (var o in g) o.Text += UseForCopy.Nth(++n);
            }
            return list;
        }

        /// <summary>喂食喂水行对应的原食饮请求：出物人为入口所认的物主，所点这一份，饮水默认 1 份（与原食饮盘开盘默认一致）。</summary>
        private static FeedRequest UseForFeedRequest(FeedEntryInfo fe, string actorId) =>
            new FeedRequest { TargetActorId = actorId, SourceActorId = fe.OwnerActorId, InstanceId = fe.InstanceId };

        /// <summary>
        /// 选定一行（S07 D12「选中候选后按原动作默认流程走」「若打开后状态变化导致已选源或目标不可用，按领域原原因退出……失效原因无领域文本时用「物品已变，请重选。」」）：
        /// 按当时状态重算这张卡的候选，只认同一身份那一行并原样返回（壳再走它的原步骤）；找不到就返回 null 与原因——原动作取这一落点此刻的原拒绝原因，
        /// 喂食喂水取原食饮校验原因，用药取用药校验原因，都没有时「物品已变，请重选。」。不改做别的目标、不换别人。只读。
        /// </summary>
        public UseForOption? UseForPick(GameState s, DropSource src, int? useInstanceId, string key, out string reason)
        {
            reason = "";
            var hit = UseForOptions(s, src, useInstanceId).FirstOrDefault(o => o.Key == key);
            if (hit != null) return hit;
            var parts = key.Split('#');
            string? why = null;
            if (parts.Length >= 2)
            {
                switch (parts[0])
                {
                    case "d" when DropTarget.Parse(parts[1]) is DropTarget dst:
                        var i = ResolveDrop(s, src, dst);
                        if (!i.Ok && i.Reason.Length > 0) why = i.Reason;
                        break;
                    case "f" when useInstanceId is int fid:
                        why = FeedEntry(s, fid) is FeedEntryInfo fe ? fe.Blocked ?? FeedBlocked(s, UseForFeedRequest(fe, parts[1])) : null;
                        break;
                    case "m" when useInstanceId is int mid:
                        why = CanStart(s, ActionRequest.UseOn(mid, parts[1]));
                        break;
                }
            }
            reason = string.IsNullOrEmpty(why) ? DropChoiceCopy.Stale : why!;
            return null;
        }

        // ───────────── S12 Q1117 战斗外给同行者用药 ─────────────

        /// <summary>
        /// 给同行者用药的校验（S12 Q1117「按现有用药及同行互动安全规则检查执行者、药品实例、目标状态、权限和效果门槛」）：
        /// 药品实例沿自用（随身或当前地面、腐败物与预留拒绝）；患者须是在场同行者（同行食饮同一目标规则）；效果门槛按患者状态走原自用判定，
        /// 拒绝原因前加「{姓名}：」。全局门槛（战斗、撤出、对白、行动占用）在 Validate 前段已判。
        /// </summary>
        private string? ValidateMedicineOn(GameState s, ActionRequest r, Plan plan, bool allowGround)
        {
            if (!r.InstanceId.HasValue) return "物品不存在";
            var inst = FindItem(s, r.InstanceId.Value);
            if (inst == null) return "物品不存在";
            var place = PlaceOf(s, inst);
            if (!(place == ItemInstance.Carried || (allowGround && place == s.Ground)))
                return plan.TravelPaused ? "移动途中只能使用随身物品" : "只能使用随身或当前地面的物品";
            if (IsSpoiledMatter(inst)) return SpoiledNotEdibleText;
            if (inst.ReservedBy != null) return "该物品已被预留";
            var cfg = _items[inst.ItemId];
            if (!CompanionMedicine(cfg)) return UseForCopy.NotMedicine;
            var patient = r.PatientId!;
            var name = ActorDisplayName(s, patient);
            if (patient == GameState.PlayerId || !s.Actors.ContainsKey(patient)) return UseForCopy.Patient(name, UseForCopy.PatientAbsent);
            if (RosterOf(s, patient)?.Dead == true) return UseForCopy.Patient(name, UseForCopy.PatientDead);
            if (FeedTargets(s).All(t => t.ActorId != patient)) return UseForCopy.Patient(name, UseForCopy.PatientAbsent);
            string? why;
            using (FocusOutOfBattleOn(s, patient))
                why = cfg.Use!.IsMedicine ? MedicineBlocked(s, cfg.Use) : CareBlocked(s, cfg.Use);
            if (why != null) return UseForCopy.Patient(name, why);
            plan.UseItem = inst;
            plan.Patient = patient;
            plan.TargetId = inst.ItemId;
            plan.Planned = Config.ItemActions.UseMinutes;
            plan.Label = UseForCopy.MedLabel(name, cfg.Name);
            return null;
        }

        /// <summary>
        /// 给同行者用药的结算（S12 Q1117）：开始时原子扣 1 份；药效、属性上限、异常与冷却按患者状态计算并写给患者（临时切到患者视角调原自用函数）；
        /// 公式要施药者技能时按主角医疗等级，护理装备加值本来就读主角穿戴；原药品实际有效才给的医疗经验一次发给主角（护理品仍无经验）。
        /// 结果句沿自用「{标签}：{N02 效果分项}。」，濒死脱离句写在患者身上。
        /// </summary>
        private void StartMedicineOn(GameState s, Plan p)
        {
            var inst = p.UseItem!;
            var u = _items[inst.ItemId].Use!;
            var level = SkillLevel(s.Actors[GameState.PlayerId], Medicine);
            ConsumeOne(s, inst);
            if (inst.InContainer || inst.InFacility) SyncFacilities(s);
            var parts = new List<string>();
            var life = new List<string>();
            var effective = false;
            var patient = s.Actors[p.Patient!];
            using (FocusOutOfBattleOn(s, patient.Id))
            {
                ApplyUseEffect(s, patient, u, parts, false);
                if (u.IsMedicine)
                    using (LifeHeal(ItemName(inst.ItemId)))
                        effective = ApplyMedicine(s, u, parts, level, grantXp: false, life: life);
                if (u.IsCare) ApplyCare(s, u, parts);
            }
            if (effective)
            {
                parts.Add(XpText(s, Medicine, Config.Xp.Medical));
                GainXp(s, s.Actors[GameState.PlayerId], Medicine, Config.Xp.Medical);
            }
            Emit(s, GameEventKind.ActionCompleted, $"{p.Label}：{string.Join("，", parts)}。");
            WriteLifeNotes(s, patient, life);
        }

        /// <summary>
        /// 给同行者用药的预估效果（S12 Q1117「预估显示实际患者、原用药耗时和对其实际效果」、S14 D12-04）：按患者状态与主角医疗等级算，
        /// 药品写这一次的实际效果（同自用卡下那句，含冷却与濒死脱离），护理品写原配置效果。只读。
        /// </summary>
        public string MedicineOnEffectText(GameState s, int instanceId, string patientId)
        {
            var it = FindItem(s, instanceId);
            if (it == null || _items[it.ItemId].Use is not ItemUseConfig u || !s.Actors.ContainsKey(patientId)) return "";
            var level = SkillLevel(s.Actors[GameState.PlayerId], Medicine);
            using (FocusOutOfBattleOn(s, patientId))
                return u.IsMedicine ? MedicineEffectText(s, u, level) ?? "" : UseEffectText(u);
        }

        /// <summary>
        /// 开发入口「B65a 用于…试用」：给试玩看「用于…」各类行——林昭入队同行并出血、饱食水分降到 50（可喂可用药）；随身原有的根卡（开局锅、打火器等）先全放到当前区地面，
        /// 再随身放草药绷带 2、烤肉 2、木材 3、装 500 毫升净水的水瓶 1、空水瓶 1（正好 5 张根卡，不弹强制整理）；打火器 1 放当前区地面（随身已满）；
        /// 当前区第一座火堆熄火、燃料清零（木材可添、打火器在添燃料后可点）。不开工、不推进时间。
        /// </summary>
        public string DebugUseForKit(GameState s)
        {
            const string lin = "npc_lin_zhao";
            s.Progress.Flags.Add("hub_registered");
            s.Progress.Flags.Add("church_route_record");
            s.Progress.Flags.Add("academy_safety_record");
            if (!s.Party.Contains(lin)) DebugRecruit(s, lin);
            if (s.Actors.TryGetValue(lin, out var a))
            {
                a.Body.BleedTriggers = Config.Statuses.Bleed.RefreshMaxTriggers;
                a.Body.BleedDamage = Config.Statuses.Bleed.DamagePerOwnActivation;
                a.Stats.Satiety = 50;
                a.Stats.Hydration = 50;
            }
            // B65a 试玩修复 4：随身原有根卡放地面，kit 五张正好放满随身（不再 8/5 弹强制整理）
            foreach (var m in s.Items.Where(i => i.Owner == ItemInstance.Carried).OrderBy(i => i.InstanceId).ToList())
                MoveItems(s, m, m.Count, s.Ground);
            CreateItems(s, "bandage", 2, ItemInstance.Carried);
            CreateItems(s, "cooked_meat", 2, ItemInstance.Carried);
            CreateItems(s, "wood", 3, ItemInstance.Carried);
            CreateItems(s, "lighter", 1, s.Ground);
            var full = CreateItems(s, "water_bottle", 1, ItemInstance.Carried).Single();
            full.LiquidId = "clean_water";
            full.LiquidMl = 500;
            CreateItems(s, "water_bottle", 1, ItemInstance.Carried);
            if (FiresIn(s, s.Ground).FirstOrDefault() is FireRef fr)
            {
                fr.Fac.FireLit = false;
                fr.Fac.FuelMinutes = 0;
            }
            var zone = ZoneName(s, s.Ground);
            var text = $"开发：{ActorDisplayName(s, lin)}同行并出血；随身原有物品放到{zone}地面，随身放草药绷带2、烤肉2、木材3、净水水瓶1、空水瓶1；打火器1放{zone}地面；{zone}火堆熄火、燃料清零";
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }
    }
}
