using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// 内核对外唯一入口。所有方法只读写传入的 GameState，引擎本身只持有只读配置。
    /// 规则来源：基础系统 v0.2 三份系统案与 doc/实施方案 v0.1.md。
    /// </summary>
    public sealed partial class GameEngine
    {
        public GameConfig Config { get; }
        private readonly Dictionary<string, ItemConfig> _items;
        private readonly Dictionary<string, LocationConfig> _locs;
        private readonly Dictionary<string, EdgeConfig> _edges;
        private readonly Dictionary<string, ResourceConfig> _res;
        private readonly Dictionary<string, RecipeConfig> _recipes;
        private readonly Dictionary<string, WeaponConfig> _weapons;
        private readonly Dictionary<string, EnemyConfig> _enemies;

        private const double Eps = 1e-6;

        public GameEngine(GameConfig config)
        {
            Config = config;
            _items = config.Items.ToDictionary(i => i.Id);
            _locs = config.Locations.ToDictionary(l => l.Id);
            _edges = config.Edges.ToDictionary(e => e.Id);
            _res = config.Resources.ToDictionary(r => r.NodeId);
            _recipes = config.Recipes.ToDictionary(r => r.Id);
            _weapons = config.Weapons.ToDictionary(w => w.Id);
            _enemies = config.Enemies.ToDictionary(x => x.Id);
            _nodes = config.SkillNodes.ToDictionary(n => n.Id);
            _exec = config.SkillExec.ToDictionary(x => x.Id);
            foreach (var n in config.SkillNodes) SkillNames[n.Id] = n.Name;
        }

        /// <summary>该物品（或 "fists"）的武器定义；不是武器为 null。</summary>
        public WeaponConfig? Weapon(string id) => _weapons.TryGetValue(id, out var w) ? w : null;
        public EnemyConfig Enemy(string id) => _enemies[id];

        private int Tick => Config.Time.TickMinutes;

        // ───────────────────────── 查询 ─────────────────────────

        public ItemConfig Item(string id) => _items[id];
        public LocationConfig Location(string id) => _locs[id];
        public EdgeConfig Edge(string id) => _edges[id];
        public ResourceConfig Resource(string id) => _res[id];
        public RecipeConfig Recipe(string id) => _recipes[id];
        public bool HasItem(string id) => _items.ContainsKey(id);

        public string ItemName(string id) => _items.TryGetValue(id, out var i) ? i.Name : id;
        /// <summary>地点名；安全屋屋内地面（place）写“××安全屋”。</summary>
        public string LocName(string id) => _locs.TryGetValue(id, out var l) ? l.Name : PlaceName(id);

        public bool IsDaylight(int minute) => Clock.IsDaylight(minute, Config.Time.DaylightStartMinute, Config.Time.DaylightEndMinute);

        /// <summary>
        /// 营地建造（遮蔽棚、床垫、工坊等）在非营地的拒绝原因：一律“只能在临时营地建造”（Q134 选 B，S09/S14 本轮 Q134 章）；
        /// 棚/床/工坊不是住宅，不挂“不可建设私人住宅”——那句（<see cref="LocationConfig.PrivateBuildForbidden"/>）留给 B17 住宅入口。
        /// 预览即拒绝，不扣材料、不花时间。
        /// </summary>
        private static string BuildOnlyAtCamp(LocationConfig lc) => "只能在临时营地建造";

        /// <summary>
        /// 该地点现在是否遮蔽：天然完整室内（exposure=indoor，Q118 补充选 A 只给 S13 基础睡眠遮蔽），或营地已建成遮蔽棚。
        /// 室内不另给棚休息 M+2（只认营地棚）、床垫（只认已建床）、储物柜、遭遇安全或建屋权限；按当前位置每段实时判定（读档后下一段即按新标签）。
        /// </summary>
        public bool IsSheltered(GameState s, string locationId)
        {
            // B17：安全屋屋内区（place）——完工即遮蔽（S09 X2.7、S13）
            if (!_locs.ContainsKey(locationId)) return TryPlace(locationId, out var shLoc, out var zone) && zone == SafehouseZone && SafehouseBuilt(s, shLoc);
            var cfg = _locs[locationId];
            var fac = s.Locations[locationId].Facility;
            return cfg.IsIndoor || (cfg.CanBuildShelter && fac.ShelterBuilt);
        }

        /// <summary>
        /// 主角恢复面板的模块（Q90 PTY-Q90a，S13/S14 本轮章）：只有休息（rest）与睡眠（sleep），全天可用、效果不按钟点限制。
        /// 普通“等待30/60分钟”模块已取消；作为结算费率的 wait（RB01 登记、同行非执行者、敌方等待）与火堆“等待烹饪”照旧，
        /// 内核的 ActionRequest.Wait 只作这类内部等待与旧档在办 wait 的完成/取消，界面不再提供入口。
        /// </summary>
        public static readonly IReadOnlyList<string> RecoveryModules = new[] { "rest", "sleep" };

        public static bool IsRecoveryModule(string? kind) => kind != null && RecoveryModules.Contains(kind);

        /// <summary>角色忙碌：有主/子行动、战斗中或敌踪待选（世界交互、拖拽、即时操作统一拒绝）。</summary>
        public bool IsBusy(GameState s) => s.Main != null || s.Sub != null || s.Battle != null;

        /// <summary>
        /// 当前状态异常（v0.7 第 6.1 节）：腹泻剩余时间、绷带冷却剩余。右栏人物页与左栏 HUD 读同一份数据，不各自维护。
        /// </summary>
        public List<ActiveCondition> ActiveConditions(GameState s)
        {
            var list = new List<ActiveCondition>();
            if (s.DiarrheaUntil.HasValue && s.DiarrheaUntil.Value > s.GameMinute)
            {
                var extra = -Config.ItemActions.DiarrheaExtraHydrationPerHour;
                list.Add(new ActiveCondition
                {
                    Id = "diarrhea", Name = "腹泻", RemainingMinutes = s.DiarrheaUntil.Value - s.GameMinute,
                    Effect = $"每小时额外失水{Fmt.T(extra)}", Harmful = true,
                });
            }
            var bandage = Config.Items.FirstOrDefault(i => i.Use != null && i.Use.IsBandage)?.Name ?? "绷带";
            if (s.BandageReadyAt > s.GameMinute)
            {
                list.Add(new ActiveCondition
                {
                    Id = "bandageCooldown", Name = "绷带冷却", RemainingMinutes = s.BandageReadyAt - s.GameMinute,
                    Effect = $"冷却结束前{bandage}不回血（仍可止血或压病毒）",
                });
            }
            var b = s.Body;
            if (b.BleedTriggers > 0)
                list.Add(new ActiveCondition
                {
                    Id = "bleed", Name = "出血", RemainingMinutes = 0, Harmful = true,
                    Effect = $"还要流血{b.BleedTriggers}次，每次健康−{Fmt.T(b.BleedDamage)}；{bandage}可止血",
                });
            if (s.Story.BaobaoPresent && s.Player.IsPlayer)   // B49：饱饱只在主角体内，同伴视角不列
            {
                var input = BaobaoInput(s, b.Immunity);
                var bi = Config.Infection.BaobaoInput;
                list.Add(new ActiveCondition
                {
                    Id = "baobao", Name = "饱饱持续影响", RemainingMinutes = 0, Harmful = input > 0,
                    Effect = input > 0
                        ? $"体内病毒每小时+{Fmt.T(input)}（免疫越高越慢，免疫≥{Fmt.T(bi.FullSuppressImmunityAtLeast)}完全压制）；治愈只清当前感染，饱饱仍在"
                        : $"免疫≥{Fmt.T(bi.FullSuppressImmunityAtLeast)}，饱饱的病毒输入被完全压制；免疫跌下来后会重新积累",
                });
            }
            if (b.Infected)
            {
                var (_, vr, _) = CurrentBodyRates(s);
                list.Add(new ActiveCondition
                {
                    Id = "infected", Name = "病毒感染", RemainingMinutes = 0, Harmful = true,
                    Effect = $"病毒{Fmt.N(b.VirusLoad)}，每小时{Fmt.SignedT(vr)}；达到{Fmt.T(Config.Infection.ZombificationAtLoad)}尸变。高免疫已持续{Clock.Duration(b.HighImmunityMinutes)}/{Clock.Duration(Config.Infection.NaturalCure.Minutes)}",
                });
            }
            if (b.AntibioticUntil.HasValue && b.AntibioticUntil.Value > s.GameMinute)
                list.Add(new ActiveCondition
                {
                    Id = "antibiotic", Name = "抗生素作用中", RemainingMinutes = b.AntibioticUntil.Value - s.GameMinute,
                    Effect = $"病毒正增长×{Fmt.T(Config.Infection.Antibiotics.PositiveProgressFactor)}",
                });
            if (b.AntibioticReadyAt > s.GameMinute)
                list.Add(new ActiveCondition
                {
                    Id = "antibioticCooldown", Name = "抗生素给药间隔", RemainingMinutes = b.AntibioticReadyAt - s.GameMinute,
                    Effect = "间隔结束前不能再用抗生素",
                });
            // B21：惊魂未定（R03 D5.1，开发假设 B21-6）
            if (s.Player.ShakenUntil is int shakenUntil && shakenUntil > s.GameMinute)
                list.Add(new ActiveCondition
                {
                    Id = "shaken", Name = "惊魂未定", RemainingMinutes = shakenUntil - s.GameMinute, Harmful = true,
                    Effect = $"至{Clock.DayTime(shakenUntil)}；下一次入战恐慌初值+{Fmt.T(Config.DungeonExpedition.ShakenPanic)}（只一场，用掉即消失），不持续扣属性",
                });
            if (b.Infected && b.BandageVirusReadyAt > s.GameMinute)
                list.Add(new ActiveCondition
                {
                    Id = "bandageVirusCooldown", Name = "绷带病毒减量冷却", RemainingMinutes = b.BandageVirusReadyAt - s.GameMinute,
                    Effect = $"冷却结束前{bandage}不压病毒",
                });
            return list;
        }

        // ───────────────────────── 新游戏 ─────────────────────────

        public GameState NewGame(uint seed)
        {
            var c = Config;
            var s = new GameState
            {
                ConfigVersion = c.Version,
                GameMinute = c.Time.StartAbsoluteMinute,
                Seed = seed,
                Rng = Rng.FromSeed(seed),
            };
            s.Stats = new Stats
            {
                Health = c.InitialStats.Health,
                Satiety = c.InitialStats.Satiety,
                Hydration = c.InitialStats.Hydration,
                Energy = c.InitialStats.Energy,
                Wakefulness = c.InitialStats.Wakefulness,
                Morale = c.InitialStats.Morale,
                HealthMax = c.StateScale.HealthMax,
                EnergyMax = c.StateScale.EnergyMax,
            };
            s.Body = new BodyState
            {
                Immunity = c.Immunity.Initial,
                Infected = c.Infection.InitialInfected,
                VirusLoad = c.Infection.InitialLoad,
            };
            foreach (var st in Stats.All)
            {
                s.AlertLatched[st] = false;
                s.ZeroLatched[st] = false;
            }

            foreach (var l in c.Locations)
            {
                // 未访问地点也从开局起维护清理次数，只是界面不展示（开发计划 v0.2 A6）
                s.Locations[l.Id] = new LocationState
                {
                    Discovered = l.InitiallyDiscovered || l.InitiallyVisited,
                    Visited = l.InitiallyVisited,
                    Progress = l.InitialProgress,
                    ClearCharges = l.Clear.InitialCharges,
                    ClearRefillProgress = 0,
                    ClearUpdatedMinute = s.GameMinute,
                };
                if (l.InitiallyVisited) s.CurrentLocation = l.Id;
            }

            foreach (var e in c.Edges.Where(e => e.InitiallyUnlocked))
            {
                s.UnlockedEdges.Add(e.Id);
                s.Locations[e.A].Discovered = true;
                s.Locations[e.B].Discovered = true;
            }

            var day0 = s.GameMinute / Clock.MinutesPerDay;
            foreach (var r in c.Resources)
            {
                s.Resources[r.NodeId] = new ResourceState
                {
                    Available = r.IsUnlimited ? (int?)null : r.Cap,
                    Reserved = 0,
                    LastRefillDay = day0,
                    Discovered = false,
                };
            }

            // B41a：新局直接是新版敌踪卡模型（不需要旧档采纳）
            s.EnemyCards.ModelVersion = EnemyCardsModelV2;
            Visit(s, s.CurrentLocation);
            InitSkills(s);
            InitWorldEnemies(s);
            InitStory(s);

            // B61a1（S15 D6）：开局原净水份数换成同总量的瓶装净水（营地地面原 10 份＝1000 毫升 → 两瓶各 500 毫升）
            foreach (var kv in c.StartingCarried) if (GrantPackaged(s, kv.Key, kv.Value, ItemInstance.Carried, null) == null) CreateItems(s, kv.Key, kv.Value, ItemInstance.Carried);
            foreach (var kv in c.StartingCampGround) if (GrantPackaged(s, kv.Key, kv.Value, s.Ground, null) == null) CreateItems(s, kv.Key, kv.Value, s.Ground);
            // 有火堆的地点初始化设施 ID 与空加工位（营地 camp:fire）
            SyncFacilities(s);

            Emit(s, GameEventKind.Info, $"{Clock.DayTime(s.GameMinute)}，你在{LocName(s.CurrentLocation)}醒来。");   // B13：七日目标退役（S15 §7），开场不再写“目标：活过七天”
            UpdateFlags(s);
            s.PendingEvents.Clear();
            // Q89（B8b）：地图已有 v3 营区公共居所与收容所时，新档直接用新址服务，不保留替身入口
            s.ServiceMapMigrated = ServiceMapV3Available;
            return s;
        }

        // ───────────────────────── 事件 ─────────────────────────

        private void Emit(GameState s, GameEventKind kind, string text, StatId? stat = null, IEnumerable<string>? highlight = null, int? at = null)
        {
            var minute = at ?? s.GameMinute;   // BM8（Q699）：世界段生命态日志可指定段末分钟
            var ev = new GameEvent { Kind = kind, Minute = minute, Text = text, Stat = stat };
            if (highlight != null) ev.HighlightIds.AddRange(highlight);
            s.PendingEvents.Add(ev);
            if (!string.IsNullOrEmpty(text))
            {
                s.Log.Add(new LogEntry { Minute = minute, Kind = kind.ToString(), Text = text });
                if (s.Log.Count > 500) s.Log.RemoveRange(0, s.Log.Count - 500);
            }
        }

        public List<GameEvent> DrainEvents(GameState s)
        {
            var list = new List<GameEvent>(s.PendingEvents);
            s.PendingEvents.Clear();
            return list;
        }

        // ───────────────────────── 行动计划与校验 ─────────────────────────

        private sealed class Plan
        {
            public ActionType Type;
            public bool IsSub;
            public bool TravelPaused;
            public string TargetId = "";
            public string Label = "";
            public double BaseWork;
            /// <summary>B16 fixed_wait 配方：固定等待计时。</summary>
            public bool FixedWait;
            public int Planned;
            public ItemInstance? Tool;
            /// <summary>B22b 现场修补选用的修补包。</summary>
            public ItemInstance? Patch;
            public bool ExplicitTool;
            public int Units;
            /// <summary>B61a1（S05 D6）：散水取水的目的容器（校验通过后）。</summary>
            public ItemInstance? DrawContainer;
            /// <summary>B61a1（Q1057 A 暂用）：散水取水预估行「装入{容器名}：预计{毫升}毫升」。</summary>
            public string? FillLine;
            public ResourceConfig? Res;
            public RecipeConfig? Recipe;
            public List<ItemInstance> Catalysts = new List<ItemInstance>();
            /// <summary>B61a2b（Q1137）：滤芯处理用的滤水器与脏水来源容器。</summary>
            public ItemInstance? Filter;
            public ItemInstance? FilterSource;
            public ItemInstance? UseItem;
            /// <summary>B56：本次饮水所选单位 N（每单位 100 毫升）；非饮水为 0。</summary>
            public int WaterUnits;
            public bool IgniteConsumesWood;
            public ItemInstance? Lighter;
            public List<OutputLine> Outputs = new List<OutputLine>();
            public List<string> Notes = new List<string>();
            public int Batch = 1;
            public List<string> CookTargets = new List<string>();
            /// <summary>B17 部署/收起的野营布或柴炉（开工锁定）。</summary>
            public ItemInstance? CampingItem;
            public List<int> CookTargetItems = new List<int>();
            /// <summary>B66（S11 D7）：单项等待那一项的物品名；设施级等待为 null。</summary>
            public string? CookSingle;
            /// <summary>B21：本次移动开始时提交远征的地牢（R03 D3）。</summary>
            public string? CommitDungeon;
            /// <summary>B28：给同行者吃喝（校验通过后的目标、出物人与真实对象）。</summary>
            public FeedPlan? Feed;
            /// <summary>B65a（S12 Q1117 B）：给同行者用药的患者（校验通过后）；主角自用为 null。</summary>
            public string? Patient;
            /// <summary>B57b：本次建造绑定的工地（校验通过后）。</summary>
            public ConstructionSite? Site;
            /// <summary>B57b（Q980）：建造的失败来自工地开工校验（知识、技能、地点许可、前置），Start 失败句按“{配方名}未完成：{实际原因}。无经验。”。</summary>
            public bool SiteCheck;
            /// <summary>B35a2b（Q596）：本单已授权的同伴供料分配（只补本人随身与当前地面缺口）；开工时转到当前地面并按本行动预留。</summary>
            public List<CompanionTake> CompanionTakes = new List<CompanionTake>();
        }

        private string? Validate(GameState s, ActionRequest r, out Plan plan)
        {
            plan = new Plan { Type = r.Type, TargetId = r.TargetId };
            if (s.Progress.Dead) return "角色已死亡";
            if (DialogueLocked(s)) return DialogueLockedReason;
            if (s.Battle != null) return r.Feeding != null ? FeedCopy.Battle : "战斗中：请使用战斗指令";
            // B21-9：撤出一旦开始一直走到父地点，途中不能做别的事（R03 D5.2、S13 B4）
            if (s.Expedition?.IsExtracting == true) return r.Feeding != null ? FeedCopy.Extracting : ExtractingBusyReason(s);

            if (s.Main == null)
            {
                plan.IsSub = false;
            }
            else if (s.Main.Status == ActionStatus.Paused && s.Sub == null)
            {
                plan.IsSub = true;
                if (r.Type == ActionType.WaitCook) return LockedMainPaused(s) ? LockedPausedBusy : "主行动暂停中：请先退出原行动再等待加工";   // B41c2（Q526）
                if (r.Type != ActionType.Use && r.Type != ActionType.Rest && r.Type != ActionType.Ignite)
                    return "暂停中只能补给、休息或点火维护";
                plan.TravelPaused = s.Main.Type == ActionType.Travel;
            }
            else
            {
                return "已有进行中的行动";
            }

            var here = s.CurrentLocation;
            var hereCfg = _locs[here];
            var hereState = s.Locations[here];
            // B17：当前所在区（外部区或安全屋屋内）的地面与设施；火堆、地面物品、打火器都按区取
            var ground = s.Ground;
            var groundFac = FacOf(s, ground) ?? hereState.Facility;
            var allowGround = !plan.TravelPaused;
            // B17（S09 X2.5）：屋内不做外部探索、采集、搜集、清理与移动，要先出门
            if (InsideSafehouseBlocked(s, r.Type) is string insideWhy) return insideWhy;

            switch (r.Type)
            {
                case ActionType.Travel:
                {
                    if (!_locs.ContainsKey(r.TargetId)) return "目标地点不存在";
                    if (r.TargetId == here) return "已在此地";
                    var edge = EdgeBetween(here, r.TargetId);
                    if (edge == null || !EdgeOpen(s, edge))
                    {
                        var target = s.Locations[r.TargetId];
                        // 单向出口（B11：8 条地牢出口）不能反走
                        if (edge == null && EdgesAt(here).Any(e => e.Other(here) == r.TargetId) && target.Discovered) return "这是单向出口，不能从这边走";
                        if (edge == null && target.Discovered) return "请先前往相邻地点";
                        // 已揭示但门槛未满足（B11 R34）：写明原因，不耗时
                        if (edge != null && EdgeRevealed(s, edge)) return "路线未开通，" + GateBlockedReason(s, edge);
                        return "尚未发现路线";
                    }
                    // B21（R03 D3/D4）：01→危险房间要确认开始远征；未通关不能直接离开地牢
                    if (ExpeditionTravelBlock(s, here, r.TargetId, r.ConfirmExpedition, out var commitDungeon) is string expWhy) return expWhy;
                    plan.CommitDungeon = commitDungeon;
                    plan.BaseWork = edge.BaseMinutes;
                    plan.Label = $"前往{LocName(r.TargetId)}";
                    return null;
                }

                case ActionType.Explore:
                {
                    if (!hereCfg.ExploreEnabled) return "公开地点到达即已全部知晓，不需要探索";
                    if (hereState.Progress >= 100) return "已充分探索，可清理或搜集已发现资源";
                    if (FixedBlockHere(s) is string fbE) return fbE;   // B20：固定战敌人还在（Q187/Q193）
                    plan.TargetId = here;
                    plan.BaseWork = ExploreMinutesAt(here);
                    plan.Label = "探索周边";
                    return null;
                }

                case ActionType.Clear:
                {
                    if (!hereCfg.ClearEnabled) return "这里不能清理";
                    if (!hereState.Visited) return "只能清理已访问的当前地点";
                    if (FixedBlockHere(s) is string fbC) return fbC;
                    var cap = hereCfg.Clear.Cap;
                    var (charges, progress) = ClearChargesAt(s, here);
                    if (charges < 1)
                        return hereCfg.ClearPerGeneration
                            ? $"本次地牢这里的{ClearLabelAt(here)}已用完（每代{cap}次，地牢换代后恢复）"
                            : $"清理次数0/{cap}，{Clock.Duration(hereCfg.Clear.RefillIntervalMinutes - progress)}后恢复1次";
                    plan.TargetId = here;
                    plan.BaseWork = ClearMinutesAt(here);
                    plan.Label = ClearLabelAt(here);
                    return null;
                }

                case ActionType.Gather:
                    return ValidateGather(s, r, plan);

                case ActionType.Craft:
                case ActionType.Build:
                {
                    if (!_recipes.TryGetValue(r.TargetId, out var rc)) return "配方不存在";
                    // B35a1（Q600）：未显现的秘密配方直接请求统一拒绝，不回显名称、材料或门槛
                    if (!RecipeVisible(s, rc)) return RecipeNotFoundText;
                    plan.Recipe = rc;
                    plan.Type = rc.IsBuild ? ActionType.Build : rc.IsRepair ? ActionType.Repair : rc.IsSalvage ? ActionType.Salvage : ActionType.Craft;
                    // Q112（S08 本轮章）：N 是合法正整数配方份数，N≤0 拒绝，不静默改成 1；上限沿原规则（材料够几份）
                    if (r.BatchCount < 1) return "配方份数须为正整数（至少1份）";
                    var batch = r.BatchCount;
                    if (batch > 1 && (rc.IsBuild || rc.IsRepair || rc.IsSalvage)) return "建造、维护与拆解每次只能做1件";
                    // B57b（S09 Q935 B、Q990）：建造一律从工地开工——须当前区真实工地且材料投齐
                    if (IsSiteRecipe(rc)) return ValidateSiteBuild(s, r, rc, plan);
                    // B16（A07 X1.3/X1.5、S10 X4）：火堆锅食谱在锅卡上投料；固定等待的净水每次一批 2L
                    if (rc.IsPot) return $"{rc.Name}在火堆里的锅中做：把锅放进燃烧的火堆、装好净水，在锅卡“锅食谱”里投料";
                    // B22c（Q170）：晾制在晾制架卡上选位投料（0 分钟，被动晾制），不在制作面板开工
                    if (rc.IsDrying) return $"{rc.Name}在晾制架上做：在设施栏“晾制架”卡上选空位投料（0分钟，被动晾制）";
                    if (rc.IsFixedWait && batch > 1) return "固定等待的处理每次只做1批";
                    plan.Batch = batch;
                    if (RecipeUnknownReason(s, rc) is string unknown) return unknown;
                    foreach (var kv in rc.MinSkills)
                    {
                        var lv = SkillLevel(s, kv.Key);
                        if (lv < kv.Value) return $"需要{SkillName(kv.Key)}{kv.Value}级（当前{lv}级）";
                    }
                    if (rc.IsRepair && IsFieldPatchRecipe(rc))
                    {
                        // B22b（Q168）：品阶野外修补包——目标与包一起校验，包未指定时默认选恢复最多、消耗最少的一包
                        var why = FieldPatchBlocked(s, r.InstanceId, r.PatchInstanceId, r.UseCompanions, out var target, out var pack, out var quote);   // B35a2b（Q1019）
                        if (why != null) return why;
                        plan.Tool = target;
                        plan.Patch = pack;
                        plan.Notes.AddRange(FieldPatchNotes(target!, pack!, quote));
                    }
                    else if (rc.IsRepair)
                    {
                        var why = RepairBlocked(s, r.InstanceId, out var target, rc);
                        if (why != null) return why;
                        plan.Tool = target;
                    }
                    if (rc.IsSalvage)
                    {
                        var why = SalvageBlocked(s, r.InstanceId, out var target);
                        if (why != null) return why;
                        plan.Tool = target;
                        foreach (var (oid, n) in SalvageYield(s, target!)) plan.Outputs.Add(Line(oid, n));
                        var (_, expertNote) = SalvageExpertBonus(s, target!);   // Q46：同材料追加，可自制件受 80% 预算
                        if (expertNote != null) plan.Notes.Add(expertNote);
                    }
                    if (rc.NeedsExplicitPot)
                    {
                        // v0.6 §11：须明确指定一口取下并清空的锅（不消耗）；净水作为原料消耗，不自动装锅
                        var why = ExplicitPotBlocked(s, r.PotInstanceId, out var pot);
                        if (why != null) return why;
                        plan.Catalysts.Add(pot!);
                    }
                    // 建造（棚/床/工坊/安全屋/屋内床与火）：按当前地点与所在区判位置与唯一性（S09 X2.2/X2.7、Q107、Q134）
                    if (IsWildFireRecipe(rc)) { if (WildFireStartBlocked(s, rc) is string wild) return wild; }   // Q173（B22e）：地点、火源与材料一次列全
                    else if (rc.FacilityResult != null && BuildSiteBlocked(s, rc) is string site) return site;
                    if (StationBlocked(s, rc) is string station) return station;
                    if (IsStationBatchRecipe(rc)) return StationBatchBlocked(s, rc, Math.Max(1, r.BatchCount), r.UseCompanions) ?? $"{StationName(rc.Station)}是被动加工：在‘本次制作’区点‘{StationLoadText(rc, r.BatchCount)}’开始（0分钟、不占行动）";   // B32e Q380：按所选投料批数整次校验；B35b（Q593、Q597）：位置改“本次制作”区、按钮带时长
                    if (rc.IsPassive) return $"{StationName(rc.Station)}的被动加工在后续版本开放";
                    if (rc.Requirement != null)
                    {
                        switch (rc.Requirement.Facility)
                        {
                            case "fire":
                                if (!HasFireAt(s, ground)) return "只能在营地火堆操作";
                                if (!groundFac.FireLit) return "需要燃烧的火堆";
                                if (groundFac.FuelMinutes < Tick) return "火堆燃料不足，请先投入木材";
                                break;
                            case "camp":
                                if (rc.Group == "workshop" && rc.FacilityResult != null) break;   // 工坊建造的位置已由 BuildSiteBlocked 判（camp 外部或安全屋屋内）
                                if (!hereCfg.CanBuildShelter) return rc.IsBuild ? BuildOnlyAtCamp(hereCfg) : "只能在营地制作";
                                break;
                            case "shelter":
                                if (!hereCfg.CanBuildShelter) return BuildOnlyAtCamp(hereCfg);
                                if (!hereState.Facility.ShelterBuilt) return "需要先建成遮蔽棚";
                                break;
                        }
                    }
                    // B61a2b（S10 Q1136 A）：净水片在制作面板勾选容器后走即时请求 UseTablet（0 分钟），不作行动开工；（Q1137 A）滤芯处理改为选滤水器与单只脏水来源
                    if (IsTabletRecipe(rc)) return PurifyCopy.PickTitle;
                    if (IsFilterRecipe(rc)) return ValidateFilterCraft(s, r, rc, plan);
                    // 催化工具可以在随身或当前地面（拖拽与容器案 5）；烧水、烤制、水煮已改为设施自动加工，不再是配方
                    foreach (var tag in rc.Catalysts)
                    {
                        var cat = AccessibleProductionTool(s, tag);   // B51a Q701.3：生产催化工具按 D>0（点火打火器仍原 AccessibleTool）
                        if (cat == null)
                        {
                            var name = Config.Items.First(i => i.ToolTag == tag).Name;
                            return $"缺少{name}（需随身或在当前地面）";
                        }
                        plan.Catalysts.Add(cat);
                    }
                    // B35a2a（S14 Q799，取代 Q112／Q400 原料与燃料合计）：原料只从随身＋当前地面取；燃料只认本座设施库存的未预留部分，
                    // 不足「燃料不足，先添加{燃料名}。」（Q905 B／Q940 A 燃料独立拦开工），不从随身／地面暗补
                    // B35a2b（S14 Q596）：已授权同伴供料时，本人随身＋当前地面仍缺的部分须由合格同伴补齐全部缺口，签名与所见不同整次拒
                    // 「材料来源已变化，请重新确认。」；未授权沿原缺料原因
                    // B61a2a（S10 Q1108／Q1177）：配方净水另从本人随身、当前地面与已授权同伴的瓶、壶自动凑（只扣液体）；不足写「净水不足（{有}/{需}毫升）。」
                    if (CompanionSupplyCheck(s, r.UseCompanions, r.SupplyKey,
                            rc.Inputs.Select(kv => (kv.Key, kv.Value * batch, CraftOwnCount(s, kv.Key))), out var coTakes, true) is string coWhy) return coWhy;
                    plan.CompanionTakes = coTakes;
                    foreach (var kv in rc.Inputs)
                    {
                        var have = CraftOwnCount(s, kv.Key) + coTakes.Where(t => t.ItemId == kv.Key).Sum(t => t.Count);
                        var need = kv.Value * batch;
                        if (have < need)
                            return IsCraftWater(kv.Key) ? CraftWaterCopy.ShortText(have * WaterUnitMl(kv.Key), need * WaterUnitMl(kv.Key)) : $"缺少{ItemName(kv.Key)}（{have}/{need}）";
                        if (IsCraftWater(kv.Key)) plan.Notes.AddRange(CraftWaterPlan(s, need, coTakes).Select(t => t.Text));
                    }
                    if (StationFuelShort(s, rc, batch) is string fuelLack) return fuelLack;
                    // BM5b2（S06／S08 Q606）：取消手工指定材料批次，旧请求里的 PreferredInstanceIds 一律忽略，按同一合格来源级内早到期自动配够
                    foreach (var kv in rc.Outputs) plan.Outputs.Add(Line(kv.Key, kv.Value * batch));
                    // Q57 选 B：取消制造等级工作量倍率 1/(1+0.025L)，制造/建造/维修/拆解只用配方基础工作量（再乘装备与节点效果）；
                    // 同批次多件合并成一个工作量。已在进行中的旧动作按开工时保存的工作量结束（BaseWorkMinutes 已存档）
                    plan.BaseWork = rc.BaseMinutes * batch;
                    plan.FixedWait = rc.IsFixedWait;
                    if (rc.IsFixedWait) { plan.Label = $"{rc.Name}（固定等待{Clock.Duration(rc.BaseMinutes)}）"; return null; }
                    plan.Label = rc.IsBuild ? rc.Name : plan.Patch != null ? $"{rc.Name}{ItemName(plan.Tool!.ItemId)}"
                        : rc.IsRepair ? $"维修{ItemName(plan.Tool!.ItemId)}"   // BM11（Q874 A／Q882）：普通维修行动名与暂停标题统一“维修{物名}”，配方名工具维护不动
                        : rc.IsSalvage ? $"拆解{ItemName(plan.Tool!.ItemId)}"
                        : batch > 1 ? $"制作{rc.Name}×{batch}份" : $"制作{rc.Name}";
                    return null;
                }

                case ActionType.Butcher:
                    if (plan.IsSub) return "暂停中只能补给、休息或点火维护";
                    return ValidateButcher(s, r, plan);

                case ActionType.Survey:
                    return ValidateSurvey(s, plan);

                case ActionType.Fuse:
                    return ValidateFuse(s, r, plan, allowGround);

                case ActionType.WaitCook:
                    return ValidateCookWait(s, plan, r);

                case ActionType.Wait:
                    if (plan.IsSub) return "暂停中只能补给、休息或点火维护";
                    // B14 城市计时服务（换药 10、施济 5 分钟等）：工时取服务表，由 StartCityService 校验后发起
                    if (r.TargetId.StartsWith(CityServicePrefix) && r.Minutes > 0 && r.Minutes % 5 == 0)
                    {
                        plan.Planned = r.Minutes;
                        plan.Label = $"办理事项{Clock.Duration(r.Minutes)}";
                        return null;
                    }
                    // B19 收容所周期登记（10 分钟，两段）：由 StartRecruit 校验名额与候选后发起
                    if (r.TargetId.StartsWith(RecruitTargetPrefix) && r.Minutes > 0 && r.Minutes % 5 == 0)
                    {
                        plan.Planned = r.Minutes;
                        plan.Label = $"登记同行{Clock.Duration(r.Minutes)}";
                        return null;
                    }
                    // B17 野营布/折叠柴炉部署与收起（A07 X1.6）：按等待结算身体消耗
                    if (IsCampingTarget(r.TargetId)) return ValidateCamping(s, r, plan);
                    // B41c 潜行接近／躲避（5 分钟）与练习潜行（30 分钟）：由 StartStealth／StartPractice 校验后发起，按等待结算身体
                    if (IsStealthTarget(r.TargetId)) return ValidateStealth(s, r, plan);
                    if (!Config.Actions.WaitMinutes.Contains(r.Minutes)) return "等待时长无效";
                    plan.Planned = r.Minutes;
                    plan.Label = $"等待{Clock.Duration(r.Minutes)}";
                    return null;

                case ActionType.Rest:
                    // B71（S13 D39）：提交前按实际所在区有无可用床位重验档位（有床 / 无床两张表）
                    if (!RestTierValid(s, ActionType.Rest, r.Minutes)) return "休息时长无效";
                    plan.Planned = r.Minutes;
                    plan.Label = $"休息{Clock.Duration(r.Minutes)}";
                    return null;

                case ActionType.Sleep:
                    if (plan.IsSub) return "暂停中只能补给、休息或点火维护";
                    if (!RestTierValid(s, ActionType.Sleep, r.Minutes)) return "睡眠时长无效";
                    plan.Planned = r.Minutes;
                    plan.Label = $"睡眠{Clock.Duration(r.Minutes)}";
                    return null;

                case ActionType.Use:
                {
                    if (r.Feeding != null) return ValidateFeed(s, r.Feeding, plan);
                    if (r.PatientId != null) return ValidateMedicineOn(s, r, plan, allowGround);   // B65a（S12 Q1117 B）：给同行者用药
                    ItemInstance? inst;
                    if (r.InstanceId.HasValue)
                    {
                        inst = s.Items.FirstOrDefault(i => i.InstanceId == r.InstanceId.Value);
                        if (inst == null) return "物品不存在";
                        var place = PlaceOf(s, inst);
                        if (!(place == ItemInstance.Carried || (allowGround && place == ground)))
                            return plan.TravelPaused ? "移动途中只能使用随身物品" : "只能使用随身或当前地面的物品";
                    }
                    else
                    {
                        if (!_items.ContainsKey(r.TargetId)) return "物品不存在";
                        // 锅内水也可按物品饮用（开发计划 v0.2 A7）；B61b（撤水卡回归修复，S12 D6）：按水种饮用时也找装着这种水的瓶、壶、滤水器
                        inst = (IsWaterItem(r.TargetId) ? DrinkSourcesFor(s, r.TargetId, allowGround) : UsableBatches(s, r.TargetId, allowGround, true)).FirstOrDefault();
                        if (inst == null)
                        {
                            var any = Accessible(s, allowGround, true).FirstOrDefault(i => i.ItemId == r.TargetId);
                            if (any == null) return $"没有可用的{ItemName(r.TargetId)}";
                            inst = any;
                        }
                    }
                    var cfg = _items[inst.ItemId];
                    if (IsSpoiledMatter(inst)) return SpoiledNotEdibleText;   // BM5b2（Q610）：腐败物不能食用、治疗；B53a（S12 文首 Q767）：食饮拒绝用「腐败物不可食用。」
                    if (inst.ReservedBy != null) return "该物品已被预留";
                    // B16 分量水壶；B56（S10／S12 文首 B53a Q929）：壶内按所选 N×100 毫升饮用（一次 5 分钟、补水 6N；脏水同样腹泻），不再固定一口 250
                    if (cfg.Canteen != null)
                    {
                        if (inst.LiquidId == null || inst.LiquidMl <= 0) return cfg.Bottle != null ? DrinkCopy.Short : "水壶是空的";   // B61a1：空水瓶沿饮水「水分不足。」
                        if (DrinkUnitsBlocked(s, inst, r.WaterUnits) is string cWhy) return cWhy;
                        plan.UseItem = inst;
                        plan.WaterUnits = r.WaterUnits;
                        plan.TargetId = inst.ItemId;
                        plan.Planned = Config.ItemActions.UseMinutes;
                        plan.Label = DrinkCopy.LogLabelText(ItemName(inst.LiquidId!), r.WaterUnits * DrinkSource(s, inst)!.UnitMl);
                        return null;
                    }
                    if (inst.InContainer && IsLiquid(inst) && PotFreeWaterUnits(s, inst) < 1) return ReservedWaterText(s, inst);
                    if (cfg.Use == null)
                        return cfg.RequiresCooking ? $"{cfg.Name}需先烹饪，不可直接食用" : "该物品不能直接使用";
                    if (IsSpoiled(s, inst)) return "已腐败，不能食用";
                    // Q23 选 B（S11 X4、S10 X4、S01 2026-10-30 裁定）：仍在本次有效受热保护中、原物本来可食的实例，过了原保质期也可直接食用，
                    // 按原物类型结算；食用即终止它自己的加工、释放它自己的预留，见 Start 的 Use 分支与 UseCookNote。
                    if (cfg.Use.IsMedicine && MedicineBlocked(s, cfg.Use) is string medWhy) return medWhy;
                    // B16 护理品（止泻药粉、口服补液、应急恢复剂）：无收益或冷却中拒绝
                    if (cfg.Use.IsCare && CareBlocked(s, cfg.Use) is string careWhy) return careWhy;
                    // B56：水卡与锅水按所选 N 单位（每单位 100 毫升）一次饮用；超过这一来源可饮量为「水分不足。」，不改饮别的来源
                    if (IsDrinkSource(inst))
                    {
                        if (DrinkUnitsBlocked(s, inst, r.WaterUnits) is string wWhy) return wWhy;
                        plan.UseItem = inst;
                        plan.WaterUnits = r.WaterUnits;
                        plan.TargetId = inst.ItemId;
                        plan.Planned = Config.ItemActions.UseMinutes;
                        plan.Label = DrinkCopy.LogLabelText(cfg.Name, r.WaterUnits * DrinkSource(s, inst)!.UnitMl);
                        return null;
                    }
                    plan.UseItem = inst;
                    plan.TargetId = inst.ItemId;
                    plan.Planned = Config.ItemActions.UseMinutes;
                    plan.Label = UseVerb(cfg) + "1份" + cfg.Name;
                    return null;
                }

                case ActionType.Ignite:
                {
                    if (plan.TravelPaused) return "移动途中无法点火";
                    // B57a（Q981）：点所选那一座（r.FireId；没给为当前区第一座），失效按真实原因拒绝、不改点另一座
                    var igFire = FireAt(s, r.FireId ?? ground);
                    if (igFire == null) return "这里没有火堆";
                    if (igFire.Place != ground) return "异地不能操作火堆";
                    var igFac = igFire.Fac;
                    plan.TargetId = igFire.Key;
                    if (igFac.FireLit) return "火堆已在燃烧";
                    // 点火必须指定一把打火器：拖到火堆即指定，按钮点火也要先选（策划答复 2026-10-24 第 1 条）
                    if (!r.InstanceId.HasValue)
                        return AccessibleTool(s, "lighter") == null ? "缺少打火器（需随身或在当前地面）" : "请选择要使用的打火器";
                    // 选中的工具失效时提示重新选择，不暗换另一把（v0.7 第 4.3 节）
                    var lighter = FindItem(s, r.InstanceId.Value);
                    if (lighter == null) return "这把打火器已不在，请重新选择";
                    if (_items[lighter.ItemId].ToolTag != "lighter") return "这不是打火器";
                    if (!(lighter.IsCarried || lighter.Owner == ground)) return "只能使用随身或当前地面的打火器";
                    if (lighter.ReservedBy != null || IsLocked(s, lighter)) return "行动占用：打火器正被使用";
                    // v0.6 §05：每次成功点火磨损1，耐久不足一次磨损时拒绝（可维护或换一把）
                    if (!HasWear(lighter, LighterWear)) return $"这把打火器耐久不足（{DurabilityText(lighter)}），请维护或换一把";
                    plan.Lighter = lighter;
                    var fuel = igFac.FuelMinutes;
                    if (fuel < Config.Fire.MinFuelToIgnite)
                    {
                        if (fuel == 0 && AvailableCount(s, "wood", true) > 0) plan.IgniteConsumesWood = true;
                        else return "请先投入木材";
                    }
                    plan.Planned = Config.Fire.IgniteMinutes;
                    plan.Label = "点燃火堆";
                    return null;
                }
            }
            return "未知行动";
        }

        /// <summary>采集/搜集/领取目标本身的校验（Validate 的 Gather 分支），不看对白、战斗、在办行动这些全局锁；Q252 资源卡第二行也用它读资源自身状态。</summary>
        private string? ValidateGather(GameState s, ActionRequest r, Plan plan, int heldUnits = 0)
        {
            var here = s.CurrentLocation;
            if (!_res.TryGetValue(r.TargetId, out var res)) return "资源点不存在";
            if (res.LocationId != here) return "该资源点不在当前地点";
            var rs = s.Resources[res.NodeId];
            if (!rs.Discovered) return "该资源点尚未发现";
            if (FixedBlockHere(s) is string fbG) return fbG;
            plan.Res = res;
            if (res.IsCampaign)
            {
                // 核心记录（campaignClaimId，B12 R36）：单局永久一次；新一代只补写本代实例事实，不重发（H4）
                // Q137（TOOL-Q137-05）：唯一领取/核心记录保持无工具，显式指定工具（含消防斧）整次拒绝，不借破门加速
                if (r.ToolInstanceId.HasValue) return "这件工具对该资源点没有加成";
                var why = ClaimBlocked(s, res);
                if (why != null) return why;
                plan.Notes.AddRange(ClaimNotes(s, res));
                plan.BaseWork = res.BaseMinutes;
                plan.Label = CampaignClaimed(s, res.NodeId) ? $"核对{res.Name}" : $"领取{res.Name}";
                if (StagedRecord(res))
                {
                    // B23（A11 EXQ-A05）：可选地牢记录固定 wait10、两段 5 分钟，中断只续剩余（与地图搜集同一事务，不另叠任务工时）
                    plan.FixedWait = true;
                    plan.BaseWork = StagedLeft(s, res);
                    plan.Label += $"（固定等待{Clock.Duration((int)plan.BaseWork)}）";
                }
                return null;
            }

            ItemInstance? tool = null;
            if (r.ToolInstanceId.HasValue)
            {
                // 显式拖入的工具：必须随身、标签匹配、未损坏；失效时不暗中换另一把（拖拽与容器案 5）
                tool = FindItem(s, r.ToolInstanceId.Value);
                if (tool == null) return "这件工具已不在，请重新选择";
                if (!ToolQualifies(res, tool)) return "这件工具对该资源点没有加成";
                if (!OnPlayer(tool)) return "先拾取工具";
                if (tool.ReservedBy != null || IsLocked(s, tool)) return "行动占用：这件工具正被使用";
                if (!HasWear(tool, GatherWear)) return tool.Durability <= 0 ? "这件工具已损坏，请重新选择" : $"这件工具耐久不足（{DurabilityText(tool)}），请维护或重新选择";
                plan.ExplicitTool = true;
            }
            else if (res.ToolBonus != null && !r.BareHands) tool = BestToolFor(s, res);   // Q121：可明确改徒手，徒手始终可用
            plan.Tool = tool;

            var stock = (rs.Available ?? 0) + heldUnits;   // heldUnits 只有卡面读法传，开工校验恒为 0
            // B61a1（S05 D6／D6a、Q1054 A）：散水源取水／领取必须装进所选容器，按容器余量、有限库存与 30 公斤裁量，替代原单次固定产量与加量
            if (res.BulkWater) return ValidateBulkWater(s, r, plan, res, stock);
            if (res.IsInstance && stock <= 0) return "本代已搜空（地牢换代后恢复）";
            if (res.IsCache)
            {
                if (stock <= 0) return "该容器已搜空，不再补充";
                plan.Units = 1;
                foreach (var kv in res.Outputs) plan.Outputs.Add(Line(kv.Key, kv.Value));
                if (res.ExclusiveLoot != null)
                    plan.Notes.Add("随机得到其一：" + string.Join("；", res.ExclusiveLoot.Select(x => $"{ItemName(x.ItemId)}×{x.Count}（{x.Weight}%）")));
                if (res.IndependentRare != null)
                    plan.Notes.Add($"另有{Fmt.Pct(res.IndependentRare.Chance)}独立概率附带{ItemName(res.IndependentRare.ItemId)}×{res.IndependentRare.Count}");
            }
            else if (res.IsUnlimited)
            {
                foreach (var kv in res.Outputs) plan.Outputs.Add(Line(kv.Key, kv.Value));
            }
            else
            {
                var avail = stock;
                if (avail <= 0)
                    return res.Refills ? $"库存为0，下次00:00补充{res.DailyRefill}" : "已采尽，不再补充";
                var kv = res.Outputs.First();
                var per = kv.Value * (tool != null && res.ToolBonus != null ? res.ToolBonus.OutputMultiplier : 1);
                per += PassiveGatherBonus(s, s.Player, res, kv.Key, plan.Notes);   // B5 合理取材/精取，仍受库存限制
                plan.Units = Math.Min(avail, per);
                plan.Outputs.Add(Line(kv.Key, plan.Units));
                if (plan.Units < per) plan.Notes.Add($"库存不足，本次产出{plan.Units}{ItemName(kv.Key)}，耗时不减少");
            }

            var minutes = res.BaseMinutes;
            if (tool != null && res.ToolBonus?.BaseMinutesOverride != null) minutes = res.ToolBonus.BaseMinutesOverride.Value;
            if (tool != null && res.ToolBonus != null && res.ToolBonus.ItemIds.Count > 0)
                plan.Notes.Add($"使用合格工具{ItemName(tool.ItemId)}：基础工时{res.BaseMinutes}→{minutes}分钟，产量不变；完成后耐久−{Fmt.T(GatherWear)}，取消不磨损");
            if (res.ToolBonus != null && res.ToolBonus.LockedSearch)
            {
                // Q137（S05/S14/A08 本轮章）：锁闭储物点标签、合格工具与破门条件；只有实际选用消防斧才写“本次生效”
                var cond = res.ToolBonus.ConditionalToolWorkFactors;
                plan.Notes.Add($"锁闭储物点：合格工具{QualifiedToolNames(res)}；{ConditionalToolHint(res)}（仅实际选用时，与熟练、装备相乘，合成下限×{Fmt.T(Config.Equipment.Limits.SurvivalWorkFloor)}）");
                if (tool != null && cond.TryGetValue(tool.ItemId, out var tf))
                    plan.Notes.Add($"本次实际使用{ItemName(tool.ItemId)}：{ToolTraitName(tool.ItemId)}生效，工作量×{Fmt.T(tf)}");
            }
            plan.BaseWork = minutes;
            plan.Label = $"{GatherVerb(res)}{res.Name}";
            return null;
        }

        private OutputLine Line(string itemId, int count) => new OutputLine { ItemId = itemId, Name = ItemName(itemId), Count = count };

        /// <summary>自用物品的健康恢复量：绷带按医疗公式（v0.6 §03），其他物品为配置值。</summary>
        public double UseHealthAmount(GameState s, ItemUseConfig u) => u.IsBandage ? BandageHeal(s) : u.Health;

        /// <summary>“水分+5”“水分−2”：正负号如实显示，避免“水分+-2”。</summary>
        public static string Signed(string stat, double v) => stat + Fmt.SignedT(v);

        /// <summary>食用说明，如“饱食+25，水分−2，精神+2”。</summary>
        public static string UseEffectText(ItemUseConfig u)
        {
            var parts = new List<string>();
            if (u.Satiety != 0) parts.Add(Signed("饱食", u.Satiety));
            if (u.Hydration != 0) parts.Add(Signed("水分", u.Hydration));
            if (u.Morale != 0) parts.Add(Signed("精神", u.Morale));
            if (u.Health != 0) parts.Add(Signed("健康", u.Health));
            if (u.IsAntibiotic) parts.Add("抑制病毒");
            if (u.IsAntiviral) parts.Add("清除感染");
            return string.Join("，", parts);
        }

        public static string UseVerb(ItemConfig cfg) =>
            cfg.Use != null && (cfg.Use.IsMedicine || cfg.Use.IsCare) ? "使用" : cfg.Kind == "water" ? "饮用" : "食用";

        /// <summary>自用带既有风险（配置 causesDiarrhea，脏水）：按钮写“饮用1份（风险）”（v0.7 第 7 节）。</summary>
        public static bool UseRisky(ItemConfig cfg) => cfg.Use != null && cfg.Use.CausesDiarrhea;

        /// <summary>是否在玩法白名单内可对自身使用（配置 use 不为空）；材料、工具、空锅、生块根为否。</summary>
        public static bool CanSelfUse(ItemConfig cfg) => cfg.Use != null;

        /// <summary>卡下自用按钮文案：“食用1份”“使用1份”；B56（02 Q975 A 定稿）水卡／锅水为“饮用”“饮用（风险）”（水量在饮水窗里选）。</summary>
        public static string UseButtonText(ItemConfig cfg) =>
            cfg.Kind == "water" ? DrinkEntryText(cfg) : UseVerb(cfg) + "1份" + (UseRisky(cfg) ? "（风险）" : "");

        /// <summary>风险后果，写在按钮旁：“必定腹泻12小时：期间每小时额外失水3”；无风险为 null。</summary>
        public string? UseRiskText(ItemConfig cfg)
        {
            if (!UseRisky(cfg)) return null;
            var extra = -Config.ItemActions.DiarrheaExtraHydrationPerHour;
            return $"必定腹泻{Clock.Duration(Config.ItemActions.DiarrheaMinutes)}：期间每小时额外失水{Fmt.T(extra)}";
        }

        private static bool FacilityFlag(FacilityState f, string key) => key switch
        {
            "shelterBuilt" => f.ShelterBuilt,
            "bedBuilt" => f.BedBuilt,
            "fireBuilt" => f.FireBuilt,
            _ when key.StartsWith(WorkshopPrefix) => f.Workshops.Contains(key.Substring(WorkshopPrefix.Length)),
            _ => false,
        };

        private static void SetFacility(FacilityState f, string key)
        {
            if (key == "shelterBuilt") f.ShelterBuilt = true;
            else if (key == "bedBuilt") f.BedBuilt = true;
            else if (key == "fireBuilt") f.FireBuilt = true;
            else if (key.StartsWith(WorkshopPrefix) && !f.Workshops.Contains(key.Substring(WorkshopPrefix.Length)))
                f.Workshops.Add(key.Substring(WorkshopPrefix.Length));
        }

        // ───────────────────────── 开始 / 取消 / 继续 ─────────────────────────

        /// <summary>只做开始前校验，不模拟、不改状态。返回 null 表示可以开始，否则为不能开始的原因。</summary>
        public string? CanStart(GameState s, ActionRequest r) => Validate(s, r, out _);

        /// <summary>
        /// 资源卡第二行写的原因（Q252 选 A）：行动进行中/暂停中、请先读完对话是全局状态，由中央行动层和对白层表达，不占卡面，也不盖住资源自身状态；
        /// 这时只读资源自身（已搜空、已领取、库存为0等），本次在办行动占着的预留算作还在，不写成空。其余 CanStart 原因照旧。busy 是壳的“按钮已被在办行动锁住”，按钮锁与悬停原因不在这里。
        /// </summary>
        public string? ResourceCardReason(GameState s, ActionRequest r, bool busy)
        {
            if (!busy)
            {
                var why = CanStart(s, r);
                if (why == WaterPickPending) return null;   // B61a1：散水源有合格容器时卡面不写原因（按钮打开选容器层）
                if (why != DialogueLockedReason) return why;
            }
            var own = ValidateGather(s, r, new Plan { Type = r.Type, TargetId = r.TargetId }, OwnGatherHeld(s, r.TargetId));
            return IsDrawContainerReason(own) ? null : own;   // B61a1：在办时卡面只写资源自身状态，容器是否合格不算
        }

        /// <summary>本次 Main 在这个资源点搜集时占着的预留（Q252、Q260）；别的行动和旧档残留的 Reserved 不算。只给卡面读法，不改账。</summary>
        private static int OwnGatherHeld(GameState s, string nodeId) =>
            s.MainWorks().FirstOrDefault(m => m.Type == ActionType.Gather && m.TargetId == nodeId)?.ReservedResourceUnits ?? 0;   // B41b Q472：暂存的原采集仍算在办

        /// <summary>空闲时开始主行动；主行动暂停时开始子行动（补给、休息、点火）。</summary>
        public ActionResult Start(GameState s, ActionRequest r)
        {
            // 重发同一开始请求不再扣次数、不再抽签（清理案 C15、探索案 E05）；点火同一 requestId 不重复点火（v0.7 第 4.3 节）
            if (SeenRequest(s, r.RequestId)) return ActionResult.Repeated();
            var err = Validate(s, r, out var p);
            // B57b（S09 Q980）：工地开工／继续时的实际校验没通过，工地、材料与进度不动，提示“{配方名}未完成：{实际原因}。无经验。”
            if (err != null) return ActionResult.Fail(p.SiteCheck && p.Recipe != null ? SiteFailText(p.Recipe.Name, err) : err);
            RememberRequest(s, r.RequestId);
            s.LastSettled = null;   // B69b（S05 D38）：开始任何行动即不再保留上一次结算的对象

            var a = new ActionState
            {
                ActionId = s.NextActionId++,
                Type = p.Type,
                IsSub = p.IsSub,
                TargetId = p.TargetId,
                SourceLocation = s.CurrentLocation,
                StartMinute = s.GameMinute,
                BaseWorkMinutes = p.BaseWork,
                PlannedMinutes = p.Planned,
                Label = p.Label,
                ForceOutdoor = p.TravelPaused,
            };

            switch (p.Type)
            {
                case ActionType.Explore:
                    a.StartProgress = s.Locations[s.CurrentLocation].Progress;
                    // Q31：地牢 01 缓冲房等 explorationLootEnabled=false 的节点探索不抽物资（不扣也不显示空结果）
                    if (_locs[s.CurrentLocation].ExplorationLootEnabled) PlanLoot(s, a, s.CurrentLocation);
                    else a.LegacyNoLoot = true;
                    // 随机接敌判定开始时锁定（v0.6 §15），完成时按当时的本地敌对密度比较；读档不重抽
                    a.EncounterRoll = s.Rng.NextDouble();
                    break;
                case ActionType.Travel:
                    if (p.CommitDungeon != null) StartExpeditionOnTravel(s, p.CommitDungeon);   // B21：确认即提交（B21-3）
                    break;
                case ActionType.Butcher:
                    StartButcher(s, a, p);
                    break;
                case ActionType.Clear:
                {
                    // 先按世界时间更新再扣 1 次；取消、死亡、空结果都不退（地图清理案 3.1、6）
                    UpdateClearCharges(s, s.CurrentLocation);
                    s.Locations[s.CurrentLocation].ClearCharges -= 1;
                    a.ChargeSpent = true;
                    PlanLoot(s, a, s.CurrentLocation);
                    a.EncounterRoll = s.Rng.NextDouble();
                    break;
                }
                case ActionType.Gather:
                {
                    var res = p.Res!;
                    var rs = s.Resources[res.NodeId];
                    a.FixedWait = p.FixedWait;   // B23：可选地牢记录固定等待
                    a.XpDay = Clock.Day(s.GameMinute);   // Q55：经验日额按开工日记账
                    if (!res.IsUnlimited)
                    {
                        rs.Available = (rs.Available ?? 0) - p.Units;
                        rs.Reserved += p.Units;
                        a.ReservedResourceUnits = p.Units;
                    }
                    if (p.DrawContainer != null)
                    {
                        // B61a1（S05 D6、S01 D6）：绑定并锁定目的容器，记开工计划份数（完成时只会更少）
                        a.DrawContainerId = p.DrawContainer.InstanceId;
                        a.DrawUnits = p.Units;
                        a.LockedItemIds.Add(p.DrawContainer.InstanceId);
                    }
                    if (p.Tool != null)
                    {
                        a.ToolInstanceId = p.Tool.InstanceId;
                        a.LockedItemIds.Add(p.Tool.InstanceId);
                        a.ExplicitTool = p.ExplicitTool;
                    }
                    if (res.Hazard != null && res.Hazard.Probability > 0)
                        a.HazardHit = s.Rng.NextDouble() < HazardChance(s, res);
                    // 箱子的随机部分开始时锁定，完成才公布，读档不重抽（v0.6 §11）；
                    // Q271 选 B：本局首次开工抽定并记在资源点上，之后同点开工复制原结果、不再推进掉落随机
                    PlanGatherLoot(s, a, res, rs);
                    break;
                }
                case ActionType.Craft:
                case ActionType.Build:
                case ActionType.Repair:
                case ActionType.Salvage:
                {
                    var rc = p.Recipe!;
                    a.BatchCount = p.Batch;
                    a.FixedWait = p.FixedWait;
                    // Q110：完成经验门类开工即快照（医疗台三材料→医疗，其余→制造）；拆解另按拆解经验
                    if (!rc.IsSalvage) a.XpSkill = rc.XpSkill ?? Crafting;
                    // B57b（S09 Q935 B）：工地建造不从随身／地面预留，改为按本行动预留本工地已投材料（owner 仍是工地）
                    if (p.Site != null) BindSiteOnStart(s, a, p.Site, s.Ground);
                    else
                    {
                        // B35a2b（Q596）：先本人随身与当前地面，同伴只补缺口——同伴那份转到本次工作地点及区域的地面并立即按本行动预留
                        // B61a2b（Q1107／Q1137）：滤芯处理的脏水不从散水取，只按毫升预留所选来源容器（完成时扣），滤水器作锁定工具
                        if (p.FilterSource != null) a.WaterHolds.Add(new WaterHold { ContainerId = p.FilterSource.InstanceId, Ml = FilterBatchMl });
                        if (p.Filter != null) a.ToolInstanceId = p.Filter.InstanceId;
                        foreach (var kv in rc.Inputs.Where(kv => !(p.Filter != null && IsWaterItem(kv.Key))))
                            a.ReservedItemIds.AddRange(IsCraftWater(kv.Key)
                                ? ReserveCraftWater(s, a, kv.Value * p.Batch, p.CompanionTakes)   // B61a2a（Q1108／Q1177）：瓶壶只按毫升预留
                                : ReserveWithCompanions(s, kv.Key, kv.Value * p.Batch, a.ActionId, p.CompanionTakes));
                        HoldStationFuel(s, rc, p.Batch, a.ActionId);   // B35a2a（Q799）：本座燃料库存按本行动预留，完成一次核销、退出只解锁
                    }
                    foreach (var c in p.Catalysts) a.LockedItemIds.Add(c.InstanceId);
                    if ((rc.IsRepair || rc.IsSalvage) && p.Tool != null)
                    {
                        a.ToolInstanceId = p.Tool.InstanceId;
                        a.LockedItemIds.Add(p.Tool.InstanceId);
                    }
                    if (p.Patch != null)
                    {
                        // B35a2b（Q596／Q1019）：同伴的修补包开工时只拆出这一包转到本次工作地点地面再锁定（不进主角背包）；用剩或取消都留在该地面
                        if (IsCompanionSupplyOwner(s, p.Patch.Owner, out var mate))
                            p.Patch = ExecuteCompanionTakes(s, new[] { new CompanionTake { ActorId = mate, ItemId = p.Patch.ItemId, InstanceId = p.Patch.InstanceId, Count = 1 } }, s.Ground)[0];
                        // B22b（Q168）：选中的包（整堆）锁到提交，完成时才拆出一包结算；取消只解锁
                        a.PatchInstanceId = p.Patch.InstanceId;
                        a.LockedItemIds.Add(p.Patch.InstanceId);
                    }
                    break;
                }
                case ActionType.Use:
                {
                    if (p.Feed != null) { StartFeed(s, p.Feed); break; }
                    if (p.Patient != null) { StartMedicineOn(s, p); break; }   // B65a（S12 Q1117 B）
                    var inst = p.UseItem!;
                    var cfg = _items[inst.ItemId];
                    if (p.WaterUnits > 0)
                    {
                        // B56：自选饮水一次结清 N 单位（补水 6N、脏水腹泻一次），整次只这一个 5 分钟动作
                        // BM13（02 Q1010 A）：日志写本次补水前后的实际水分差（按真实上限截断），沿同行饮水结果句的数值格式与零值「水分无变化」；
                        // 补水在开始时一次结清，之后 5 分钟的自然失水不算进本句
                        var sip = new List<string>();
                        var sb = s.Stats.Satiety;
                        var hb = s.Stats.Hydration;
                        ApplyDrink(s, inst, s.Player, p.WaterUnits, sip, true);
                        if (cfg.Canteen != null && cfg.Bottle == null) sip.Add($"壶里剩{CanteenLabel(inst)}");   // B61a1：水瓶饮后余量见卡面毫升，不另写壶句
                        Emit(s, GameEventKind.ActionCompleted, $"{p.Label}：{string.Join("，", sip)}。");
                        NoteUse(s, a, sb, hb);
                        break;
                    }
                    var u = cfg.Use!;
                    // Q23：设施/锅里正在加工的实例被吃掉 = 原子地扣它的真实份额并终止它自己的进程（同锅其他食材的进程不动）；
                    // 水预留随进程移除释放，已烧掉的燃料与已扣的水不退；进程不在了，不会再产出成品
                    var cookNote = UseCookNote(s, inst);
                    ConsumeOne(s, inst);
                    if (inst.InContainer || inst.InFacility) SyncFacilities(s);
                    var parts = new List<string>();
                    // 即时效果先应用并夹紧 0—100，再按 wait 推进 5 分钟；负数如实写“水分−2”（设施与烹饪案 5.3）
                    var satBefore = s.Stats.Satiety;
                    var hydBefore = s.Stats.Hydration;
                    ApplyUseEffect(s, s.Player, u, parts, false);
                    // 绷带、抗生素、特效药：效果在确认时应用，各自冷却只在对应效果实际生效时启动（v0.6 §11）
                    var life = new List<string>();   // B47a1：脱离濒死句接在本条用药结果之后
                    if (u.IsMedicine)
                        using (LifeHeal(ItemName(inst.ItemId)))   // B52b（R09 Q733）：战外用药脱离濒死的镜头标题为本次实际物品名
                            ApplyMedicine(s, u, parts, life: life);
                    if (u.IsCare) ApplyCare(s, u, parts);
                    // 效果在开始时一次结清、不可取消，所以按“行动完成”发事件，界面的结果提示条才会跟着更新
                    Emit(s, GameEventKind.ActionCompleted, $"{p.Label}：{string.Join("，", parts)}。{(cookNote != null ? cookNote + "。" : "")}");
                    WriteLifeNotes(s, s.Player, life);
                    NoteUse(s, a, satBefore, hydBefore);   // B13 PRO02
                    break;
                }
                case ActionType.Fuse:
                    StartFuse(s, a, p);
                    break;
                case ActionType.Survey:
                    StartSurvey(s, a);
                    break;
                case ActionType.WaitCook:
                    a.CookTargets = new List<string>(p.CookTargets);
                    a.CookTargetItems = new List<int>(p.CookTargetItems);
                    a.CookSingle = p.CookSingle;
                    break;
                case ActionType.Ignite:
                {
                    var fac = FireFac(s, p.TargetId)!;   // B57a（Q981）：点的是校验时选定的那一座
                    if (p.IgniteConsumesWood)
                    {
                        var wood = UsableBatches(s, "wood", true).First();
                        ConsumeOne(s, wood);
                        fac.FuelMinutes += Config.Fire.BurnMinutesPerWood;
                    }
                    fac.FireLit = true;
                    a.LockedItemIds.Add(p.Lighter!.InstanceId);
                    a.ToolInstanceId = p.Lighter.InstanceId;
                    break;
                }
            }

            if (p.Type == ActionType.Gather && p.Res != null && p.Res.IsCampaign && p.BaseWork == 0)
            {
                // 工坊首次支援包（Q120 RES-Q120-04）：0 分钟明确领取，当场一次事务完成，不推进时间
                s.Main = a;
                CompleteClaim(s, a, p.Res);
                UpdateFlags(s);
                return ActionResult.Success(a.ActionId);
            }
            // B16 fixed_wait：固定等待不吃装备/节点倍率，也不用工作量余额（需求就是配方原分钟）
            if (p.CampingItem != null) a.LockedItemIds.Add(p.CampingItem.InstanceId);
            if (a.IsWorkType && !a.FixedWait) ReserveCarry(s, a, p.BaseWork);
            // B51a（S08 文首 Q701.1）：成功开工的同一事务里暂停本单实际绑定输入的保质（R＝E−S；工具、维修目标、未投入余料不动）
            if (ShelfPauseWork(a.Type)) PauseWorkInputs(s, a);
            if (!p.IsSub) RecordWorkOrigin(s, a);   // B41b（R05 Q440、Q466）：开工所在区、地牢世代与预留来源
            if (p.IsSub) s.Sub = a; else s.Main = a;
            a.NoExit = StartLocks(s, a);   // B41c2（S01 Q506、Q516）：成功开工同一事务认定，之后不重认
            if (a.Type == ActionType.Explore && !a.IsSub) LockExploreCheck(s, a);   // BM5c（R05 Q605 §2）：同一开工事务锁唯一检查段
            if (p.Type != ActionType.Use && p.Type != ActionType.Fuse && !IsStealthCheck(a))   // B41c：潜行接近／躲避只写判定结果句
                Emit(s, GameEventKind.ActionStarted, $"开始{a.Label}。");
            // Q128：PRO12 引导在打开恢复面板/选睡眠时（提交前），开始睡眠时不再播
            if (p.Type == ActionType.Use) PrologueBoundary(s);
            return ActionResult.Success(a.ActionId);
        }

        /// <summary>在当前时间段边界取消：先取消子行动，否则取消主行动。已流逝的时间与身体消耗不返还。</summary>
        public ActionResult Cancel(GameState s)
        {
            if (s.Progress.Dead) return ActionResult.Fail("角色已死亡");
            if (DialogueLocked(s)) return ActionResult.Fail(DialogueLockedReason);
            var a = s.Sub ?? s.Main;
            if (a == null) return ActionResult.Fail("没有进行中的行动");
            if (NotCancellable(a)) return ActionResult.Fail("该行动不可中途取消");
            if (a.Type == ActionType.Extract) return ActionResult.Fail("撤出已经开始，不能取消（会一直走到外部入口）");   // B21（R03 D5.2）

            // B14 城市计时服务：预留的材料原物原处（不搬到地面）、配额预留随事务作废（city-services common.cancel）
            var apTxn = s.City.Pending is CityServiceTxn cp && cp.ActionId == a.ActionId && cp.AppraisalMode != null ? cp : null;   // B18
            if (a.TargetId.StartsWith(CityServicePrefix)) ReleaseCityService(s, a);
            if (a.TargetId.StartsWith(RecruitTargetPrefix)) ReleaseRecruit(s, a);   // B19：只释放候选与名额锁，已耗时间不退
            var stagedNote = _stagedCancelNote = new List<string>();
            // B41b（R05 Q466、Q471）：撤退离地保留的制作／建造／维护／拆解／处理尸体退出时按开工来源返还，结果用单套完整句
            var keptExit = KeptExitApplies(s, a);
            var keptSrc = keptExit ? KeptSources(s, a) : default;
            var hadReserved = a.ReservedItemIds.Any(id => FindItem(s, id) is ItemInstance ri && ri.ReservedBy == a.ActionId);
            var keptParts = _keptReturnSink = new List<KeptReturnPart>();   // B54（Q787）：本次按来源返还的实际去向
            try { Release(s, a, s.Ground); }
            finally { _stagedCancelNote = null; _keptReturnSink = null; }
            // BM11（S08 Q882 用户新裁定）：返料保质变化不另说明——撤 Q722／Q723／Q789 恢复分句，保留实际去向与后果
            if (a.IsSub) s.Sub = null; else s.Main = null;
            // B41b（R05 Q472 第 5 条）：退出暂存期间的当前移动只取消移动；原工作随后放回主行动位、仍暂停，预留不被移动取消释放
            var keptWork = a.IsSub ? null : RestoreStashedWork(s);
            if (a.SiteId != null)
            {
                // B57b（S09 Q984 用户定）：施工退出（含撤退离地保留后的退出）省去“已停止建造。”等结果提示；工地、材料与累计进度保留
                UpdateFlags(s);
                EnemyApproachBoundary(s);
                return ActionResult.Success(a.ActionId);
            }

            string text = keptExit ? KeptExitText(s, a, keptSrc, true, keptParts) : a.Type switch
            {
                ActionType.Travel => $"已取消移动，留在{LocName(a.SourceLocation)}；已经流逝的时间与身体消耗保留。",
                ActionType.Explore => "已取消探索，探索度不变，未获得物资；已消耗的时间保留。",
                ActionType.Clear => "已取消清理，未获得物资；已扣除的1次清理机会不返还，已消耗的时间保留。",
                ActionType.Gather => $"已取消{GatherVerbOf(a.TargetId)}，未获得产物，预留库存已释放。",
                // B51c1（S08 B51 Q771）：制作／建造／维修／现场修补／拆解普通取消按实际动作分句；处理尸体沿 Q722 引句与返还分支
                ActionType.Craft or ActionType.Build or ActionType.Repair or ActionType.Salvage or ActionType.Butcher =>
                    PlainExitText(s, a, true, hadReserved),
                ActionType.Sleep => "已提前醒来。",
                ActionType.Survey => "已取消遗迹勘整，未获得经验，不占今日勘整次数；已消耗的时间保留。",
                ActionType.WaitCook => $"已退出等待加工（已完成{a.CookDone.Count}项）：火堆、锅与受热进度原样保留，成品留在原位。",
                // B15 试玩修复 M333：城市事项/委托工作写实际进行的时长，不写计划工时
                _ when apTxn != null => AppraisalCancelText(a, apTxn),
                _ when a.TargetId.StartsWith(RecruitTargetPrefix) => RecruitCancelText(a),
                _ when IsStealthPractice(a) => PracticeEndText(s, a),   // B41c（Q508）：主动退出练习沿中止句
                _ when a.TargetId.StartsWith(CityServicePrefix) =>
                    $"已停止{CityService(a.TargetId.Substring(CityServicePrefix.Length))?.Title ?? a.Label}（实际进行了{Clock.Duration(a.ElapsedMinutes)}）。",
                _ => $"已结束{a.Label}。",
            };
            if (stagedNote.Count > 0) text += string.Join("", stagedNote);   // B23 试玩修复：记录领取保留的段写进取消提示
            if (keptWork != null) text += StillPausedText(keptWork);
            Emit(s, GameEventKind.ActionCancelled, text);
            if (apTxn != null) AppraisalServiceEnd(s, apTxn.NpcId);   // B22d Q177：鉴定/换物开工后取消，播一次陶岑原结束句
            UpdateFlags(s);
            EnemyApproachBoundary(s);   // B41b（R05 Q416、Q467）：主动合法退出也是行动结束边界
            return ActionResult.Success(a.ActionId);
        }

        /// <summary>
        /// 资源点 Gather 的互斥掉落与独立稀有（Q271 选 B，q269-q273-display-loot-adjudications.json loot.lifecycle）：资源点已有抽定记录时
        /// 原样复制到这次行动快照，不碰随机序列；没有记录时沿原概率抽（先独立稀有、后互斥，同原顺序），写进快照并记到资源点，
        /// 和快照、库存预留、随机状态同在这次开工提交。取消、完成、读档都不清记录。没有这两种表的资源点什么都不做。
        /// </summary>
        private void PlanGatherLoot(GameState s, ActionState a, ResourceConfig res, ResourceState rs)
        {
            var hasExclusive = res.ExclusiveLoot != null && res.ExclusiveLoot.Count > 0;
            if (!hasExclusive && res.IndependentRare == null) return;
            var d = rs.LootDraw;
            if (d == null)
            {
                d = new GatherLootDraw();
                if (res.IndependentRare != null && s.Rng.NextDouble() < res.IndependentRare.Chance)
                {
                    d.RareHit = true;
                    d.RareItemId = res.IndependentRare.ItemId;
                    d.RareCount = res.IndependentRare.Count;
                }
                if (hasExclusive)
                {
                    var roll = (int)Math.Floor(s.Rng.NextDouble() * 100);
                    var acc = 0;
                    var pick = res.ExclusiveLoot![res.ExclusiveLoot.Count - 1];
                    foreach (var x in res.ExclusiveLoot) { acc += x.Weight; if (roll < acc) { pick = x; break; } }
                    d.ExclusiveRoll = roll;
                    d.ExclusiveItemId = pick.ItemId;
                    d.ExclusiveCount = pick.Count;
                }
                rs.LootDraw = d;
            }
            a.RareHit = d.RareHit;
            if (hasExclusive && d.ExclusiveItemId != null)
            {
                a.LootPlanned = true;
                a.LootRoll = d.ExclusiveRoll;
                a.LootItemId = d.ExclusiveItemId;
                a.LootCount = d.ExclusiveCount;
            }
        }

        /// <summary>暂停中的主行动继续推进。</summary>
        public ActionResult Resume(GameState s) => ResumeCore(s, true);

        /// <summary>
        /// 继续推进；commit 为 false 用于预览／估算副本：B41c2 锁定行动的永久失效与等待加工全完成只拒绝、不收束。
        /// </summary>
        private ActionResult ResumeCore(GameState s, bool commit)
        {
            // B41c2（S01 Q514、Q515）：锁定行动按分类复核——暂时保持暂停、永久自动中止、等待加工全完成正常结束
            if (LockedResumeCommit(s, commit) is ActionResult locked) return locked;
            // B41b（R05 Q465、Q474）：检查与正式提交共用同一只读判定；失败不改任何状态
            if (!LockedMainPaused(s) && ResumeBlockReason(s) is string why) return ActionResult.Fail(why);
            // B46（S01 Q536）：非锁定与 Q524 旧在办的等待加工过了原前置后，原绑定目标全部有完成回执即走原正常完成，不进推进循环、不再加 5 分钟
            if (!LockedMainPaused(s) && CookWaitAllDone(s, s.Main!) && HasFireAt(s, s.Main!.TargetId))
            {
                if (!commit) return ActionResult.Fail("原等待目标已全部完成");
                var done = s.Main!;
                FinishCookWaitNow(s, done);
                return ActionResult.Success(done.ActionId);
            }
            s.Main!.Status = ActionStatus.Running;
            s.Main.PauseReason = PauseReason.None;
            s.Main.PauseStat = null;
            s.Main.PauseNote = null;
            return ActionResult.Success(s.Main.ActionId);
        }

        /// <summary>释放行动的全部预留：资源库存归还，预留的物品返还指定地点地面。</summary>
        /// <param name="bySource">
        /// B41b（R05 Q466）：撤退离地保留的行动退出／终局时按开工来源返还（默认）；运行中段前腐败中止、完工位置失效等原真实结算传 false，沿原返还当前地面。
        /// </param>
        private void Release(GameState s, ActionState a, string groundLocation, bool bySource = true)
        {
            RestoreCarry(s, a);   // Q61：取消/中断/死亡退回原锁余额，本次不结新余额
            ReleaseStationFuelHolds(s, a.ActionId);   // B35a2a（Q906 B）：锻炉制作退出／中止／失败只解锁本座燃料预留，燃料留在本座
            KeepStagedClaim(s, a);   // B23（EXQ-A05）：可选地牢记录保留已提交的整段
            if (a.Type == ActionType.Gather && a.ReservedResourceUnits > 0)
            {
                var rs = s.Resources[a.TargetId];
                rs.Reserved -= a.ReservedResourceUnits;
                rs.Available = (rs.Available ?? 0) + a.ReservedResourceUnits;
                a.ReservedResourceUnits = 0;
            }
            if (a.SiteId != null)
            {
                // B57b（S09 Q935 B、Q984）：工地建造中断／退出／失败只解开本行动预留，材料留在工地（不搬回地面或来源），恢复真实保质
                foreach (var id in a.ReservedItemIds)
                {
                    if (FindItem(s, id) is not ItemInstance inst) continue;
                    if (inst.ReservedBy == a.ActionId) inst.ReservedBy = null;
                    ResumeReleased(s, inst);
                }
                a.ReservedItemIds.Clear();
            }
            else if (a.ReservedItemIds.Count > 0 && bySource && a.RetreatKept)
            {
                ReleaseToSources(s, a);   // B41b（R05 Q466）：本批因撤退离地保留的行动按开工来源返还
            }
            else if (a.ReservedItemIds.Count > 0)
            {
                var owners = new HashSet<string> { groundLocation };
                foreach (var id in a.ReservedItemIds)
                {
                    var inst = s.Items.FirstOrDefault(i => i.InstanceId == id);
                    if (inst == null) continue;
                    inst.ReservedBy = null;
                    inst.Owner = groundLocation;
                    ResumeReleased(s, inst);   // B51a（Q701.1）：真实释放 C＋R
                }
                a.ReservedItemIds.Clear();
                foreach (var o in owners) Normalize(s, o);
            }
            a.LockedItemIds.Clear();
        }

        /// <summary>当前可从该地面堆拾取的最大数量（30公斤上限与随身五张根卡同时约束；锅按锅加内容计、算1张）。</summary>
        public int MaxPickup(GameState s, ItemInstance inst) => MaxPickupBatch(s, inst, inst.Count);

        /// <summary>
        /// 整批 batch 份（同物品同到期，可能分几堆）最多能拾取几份：重量与根卡数（按操作后最终根数预演，S06 §8、开发假设 H2）同时校验。
        /// </summary>
        public int MaxPickupBatch(GameState s, ItemInstance head, int batch)
        {
            var unit = head.Count > 0 ? ItemGrams(s, head) / head.Count : UnitGrams(head);
            var room = Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s));
            var byWeight = Math.Min(batch, unit > 0 ? room / unit : batch);
            return Math.Min(byWeight, MaxIntoCarriedByCards(s, head, batch));
        }

        /// <summary>想拾取 want 份但超限时的原因：先报根卡（第六张），再报重量；都满足为 null。</summary>
        public string? PickupBlockedText(GameState s, ItemInstance head, int want)
        {
            var byCards = MaxIntoCarriedByCards(s, head, want);
            if (byCards < want) return byCards <= 0 ? RootCardsFullText(s) : $"{RootCardsFullText(s)}；最多可取{byCards}份";
            var max = MaxPickupBatch(s, head, want);
            if (max < want) return max <= 0 ? $"携带后将超过{Config.Carry.HardGrams / 1000}公斤，拿不动了" : $"携带后将超过{Config.Carry.HardGrams / 1000}公斤，最多可取{max}份";
            return null;
        }
    }
}
