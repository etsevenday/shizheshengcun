using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Survival.Core.State
{
    public enum StatId { Health, Satiety, Hydration, Energy, Wakefulness, Morale }

    /// <summary>
    /// 角色主行动。Butcher 处理动物尸体（v0.5 §14）；Repair 工具维护（v0.6 §05，走配方）；Bypass 旧版绕行敌踪（只存在于旧档，读档采纳新版敌踪时取消，B41e3 起不再产生）；Fuse 饱饱吞噬融合活性物质（R07 §4，固定 5 分钟按 wait 消耗）；
    /// WaitCook 等待本火堆当前全部可加工内容完成（S11 §9、S13 §5，按 wait 消耗，时长由目标动态决定）；
    /// Salvage 拆解装备（A05 §5，B4 H9：走配方 salvage_equipment，15 基础分钟按 craft 消耗，产物落当前地面）。
    /// </summary>
    /// Survey 遗迹勘整（Q55，B7b：四个旧遗迹的搜集训练，30 基础分钟按搜集消耗，不产物、不消耗库存）。
    /// Extract 地牢撤出（R03 D5.2，B21）：终止远征确认后按锁定的 T 分钟逐 5 分钟推进，不可取消、不因阈值暂停，抵达父地点结束远征。
    public enum ActionType { Travel, Explore, Gather, Craft, Build, Wait, Rest, Sleep, Use, Ignite, Clear, Butcher, Repair, Bypass, Fuse, WaitCook, Salvage, Survey, Extract }

    public enum ActionStatus { Running, Paused }

    /// <summary>EnemyApproach：B41b 敌方接近到期打断（R05 Q416、Q444、Q470；原因字段见 ActionState.PauseNote）。</summary>
    /// <summary>Dying：B47a2 可暂停未完多段工作内有人真实进入濒死（R09 Q673；人物快照见 ActionState.PauseNote）。</summary>
    public enum PauseReason { None, StatAlert, StatZero, FireOut, EnemyApproach, ExploreEncounter, Dying }

    /// <summary>整局唯一的可序列化状态。内核不持有其他可变数据。</summary>
    public sealed class GameState
    {
        /// <summary>
        /// 存档结构版本。"0.2-proto-1" 是首版（设计文档里的 schemaVersion 2），"3" 是交互与地图扩展版，读档时按链迁移；
        /// "4" 起锅与直烤食材可以真实归属火堆设施（卡片统一与设施烹饪 v0.4）；
        /// "5" 起健康/体力上限20、随机耐久、技能、免疫病毒、世界敌人与战斗（人物与战斗 v0.6，程序选的未占用版本号，与策划文件名无关）；
        /// "6" 起金属锅无耐久、活性物质来源、人物词条、剧情与饱饱状态（系统策划总册 v1.0 答复）；
        /// "7" 起对话记录（按次分组、逐句快照、游标、待显示队列）与等待烹饪行动状态（策划提交 9fdb44f：S01 §8–9、S11 §9）；
        /// "8" 起设施加工进程带烹饪受热保护标记（策划提交 5493951：Q16、S11 §10），随身最多五张根物品卡（S06 §8）；
        /// "9" 起角色个人状态按 actorId 存在 Actors（主角 "p0"，R08 §2/§5、开发计划 v0.9 B3），装备改为穿戴 owner（七槽，S06 全系统更新目标 §1）；
        /// "10" 起装备实例带品质与附加词条（A05 §4、R02 §2/§3，开发计划 v0.9 B4）；
        /// "11" 起熟练度为十五门、最高 10 级，角色带按世界日的经验计数，记录走过的物理边（A06 §1–§4、R01 §5，开发计划 v0.9 B5）；
        /// "12" 起四对四战斗站位（B6）；"13" 起工作量余额与行动规则版本、设施进程发起者（策划答复 Q53—Q61，开发计划 v0.9 B7b）；
        /// "14" 起战斗双方保持真实 1—4 槽与空位、不再自动压紧（策划答复 Q80，开发计划 v0.9 B7d）；
        /// "15" 起名册与候补、战前编成预设、遗物与借用位，战斗中我方每人一份战斗状态 Fighters（R08，开发计划 v0.9 B8）；
        /// "16" 起战前编队是真实 1—4 槽（可空位、可不连续）并带阵容版本与一次迁移标记，敌人带本轮 AP 账（策划答复 Q86/Q87，开发计划 v0.9 B8a）；
        /// "17" 起记服务地点迁址标记（v3 地图营区公共居所/收容所）与遗物是否公共候补遗物（策划答复 Q88/Q89，开发计划 v0.9 B8b）；
        /// "18" 起记候补照护规则版本与每名候补的自主 rest/sleep 模式（策划答复 Q90，开发计划 v0.9 B8c）；
        /// "29" 起安全屋与分区设施：地点带安全屋（屋内区设施、柜子记录），队伍记当前所在区与收藏的安全屋，设施带屋内火堆与折叠柴炉（开发计划 v0.9 B17）。
        /// "30" 起鉴定交易：物品实例带可空鉴定记录，城市状态带鉴定所世界日报价表，服务事务带报价/样本锁字段（开发计划 v0.9 B18）。
        /// "31" 起周期招募：收容所开放时刻、当前周期候选快照、在办登记与流水号（Recruit），名册条目带随机角色人物档与退役记录，遗物容器带认领箱类别（开发计划 v0.9 B19）。
        /// "32" 起新敌人、固定战与人口区：人口区已进入/节点首次人口、固定战名单、旧精英挑战账（Population），世界敌人带固定实例标记与实例代号，战斗带固定战键（开发计划 v0.9 B20）。
        /// "33" 起地牢远征：实例带状态与远征流水号，进行中的远征（成员快照、来路轨迹、撤出锁定路径/倍率/T/已推进分钟）、已结束远征记录、
        /// 一次性事件去重键，角色带惊魂未定截止（开发计划 v0.9 B21）。
        /// "38" 起晾制架八位：区设施带在用晾制位（DryingSlots），位内物品 owner 为 drying:&lt;place&gt;#&lt;位号&gt;（策划答复 Q170，开发计划 v0.9 B22c）。
        /// "39" 起肉干在制暂停原料保质：晾制位内肉干原料带暂停时快照的剩余保质（ItemInstance.ShelfPausedMinutes，ExpiresAt 暂为空），晾制位带暂停标记（策划答复 Q215，开发计划 v0.9 B22k）。
        /// "40" 起可选地牢核心记录两段续做（ResourceState.ClaimMinutesDone，开发计划 v0.9 B23）。
        /// "41" 起主城鸟瞰按城一次的展示标记与待自动打开（CityState.OverviewShown/OverviewPending，开发计划 v0.9 B24）。
        /// "42" 起代班接续说明按身份一次的已示标记（CityState.SubstituteIntroShown）与服务结束被挡住后的待补播（CityState.SubstituteIntroDeferred，策划答复 Q235、Q243，开发计划 v0.9 B26a）。
        /// "43" 起蓝图来源改写：旧档已登记的五张蓝图写成永久知识（knowledge:id），旧在办登记资格存 CityState.LegacyRegistrationPending（策划答复 Q246、Q247，开发计划 v0.9 B27）。
        /// "44" 起随机资源点掉落按点持久化：资源点状态带可空的本局抽定记录 ResourceState.LootDraw（策划答复 Q271，开发计划 v0.9 B27c）。
        /// "45" 起陶窑与固定净水台多批排队：被动批次带排队标记 StationBatch.Queued，同一座工坊的批次按列表先后为队列顺序（策划答复 Q380，开发计划 B32e）。
        /// "46" 起新版敌踪卡模型：随机组卡与采纳标记 GameState.EnemyCards、世界敌人所属组 WorldEnemy.GroupId、战斗所属卡 BattleState.CardKey
        /// （R05 文首 Q342 定稿与 Q425、Q436—Q438，开发记录 B41a）。
        /// "47" 起敌踪接近时限与撤退保护 EnemyCardsState.Timers、行动的敌方接近原因与战后撤退离地保留标记（ActionState.PauseNote、RetreatKept 等）、
        /// 开工来源 ActionState.ReserveSources、暂存工作 GameState.StashedWork（R05 Q416、Q439—Q443、Q463—Q476，开发记录 B41b；46→47 只补默认值）。
        /// "48" 起小队队长 GameState.SquadLeader、潜行行动快照 ActionState.Stealth、躲避隐藏与种群归属 WorldEnemy.EvadeHiddenUntil／PopAccount、
        /// 现身次数与潜行经验领取 EnemyCardsState.Appearances／StealthXpClaims、先手 BattleState.FirstStrike／FirstStrikeDamage
        /// （R05 Q342、Q420—Q428、Q445、Q503—Q508，开发记录 B41c；47→48 只补默认值）。
        /// "49" 起开工 5 分钟不可中途退出标记 ActionState.NoExit（S01 Q506、Q516、Q524，开发记录 B41c2；48→49 只按原固定计划初始化在办行动）。
        /// "50" 起探索唯一随机检查段与回执 ActionState.EncounterSegment／EncounterChecked／EncounterPending、完成边界待检查快照
        /// GameState.ExploreCheckPending、探索遭遇战标记 BattleState.ExploreEncounter（R05 Q605、Q620—Q624，开发记录 BM5c；
        /// 49→50 不补检查段：旧在办探索缺段即旧开工规则，在实际完成边界检查一次）。
        /// "51" 起物品到期转腐败物（S06 Q610，开发记录 BM5b2）。
        /// "52" 起濒死与意志（R09，开发记录 B47a1）：确实死亡标记 ActorState.Dead、濒死提醒锁 ActorState.DyingNotified、意志经验同敌账／日账
        /// ActorState.WillpowerEnemyAwards／WillpowerXpDay／WillpowerXpToday、第 17 门熟练度 willpower；51→52 按名册与终局补确死标记，
        /// 未确死的 H=0 归濒死（提醒锁置已提醒，不补历史进入事件、不补抽致死），存活者缺意志补 1 级 0 经验。
        /// "53" 起腐败物多来源份数账 ItemInstance.SpoiledOrigins、全部晾制原料暂停保质、晾制位停止原因 DryingSlot.StopReason
        /// （S06／S11 文首 Q666、Q711—Q714，开发记录 B50a）；52→53 旧单一来源字段不转成账（当未知、不显示），在办晾制的合格原料从升级时剩余保护（静默）。
        /// "54" 起生产开工原料暂停保质（制作、建造、维护、拆解、处理尸体实际绑定的有期限输入带 ItemInstance.ShelfPausedMinutes＝R，原截止 ExpiresAt 保留作合堆／批次键）
        /// 与生产工具本单保障 ActionState.ToolGuardId／ToolGuardSpent（S08 文首 Q701、B51 Q720—Q726，开发记录 B51a）；53→54 在办生产的未到期输入从升级时剩余保护、
        /// 在办处理尸体的正耐久刀斧登记本单保障（静默）。
        /// "55" 起陶窑与固定净水台每座最多 10 批全部并行（S08 文首 Q701.2、B51 Q721／Q727，开发记录 B51b）：StationBatch.Queued 不再使用（恒为 false），
        /// 批次输入带暂停保质 R；54→55 旧等候批在升级时刻转为在办、从未来第一个世界段起各自推进（不补等候进度），在办批保留已耗进度，
        /// 各批真实预留且在升级时刻未到期的有期限输入从升级时剩余保护（静默）。
        /// "56" 起已停止晾制位不再有 legacy 原因（B53a，S11 文首 2026-11-15 Q764 选 A）：55→56 一次把缺可信原因的旧停止位按当前可证明实物分为缺料／腐败／未知（静默）。
        /// "57" 起陶窑与固定净水台在办批的原料（配方 Inputs）真实归属本设施该批（B51c2a1，S11 Q872 选 B）：owner 为 ItemInstance.StationOwner(区, 批次ID)，不再留地面预留；
        /// 燃料（配方 Fuel）仍在该区地面以批次 ID 预留（Q921 燃料库存待 B35a2a）。56→57 把在办批仍在该区地面、按本批预留的原料移进设施（暂停保质剩余 R 不变，燃料不动，静默）。
        /// "58" 起水卡与锅水每份 100 毫升（B56，S10 文首 B53a Q929）：57→58 把一切水物品份数、产水资源点库存与在办采集预留、已锁鉴定产水报价与换物输出×5（真实毫升不变），
        /// 水煮／复煮旧 500 毫升预留清零待读档后按 1000 毫升重新预留（静默）。
        /// "59" 起晾制位留位原料（余料、新投未齐、停止位）与烹饪中原料冻结真实剩余保鲜量（ItemInstance.ShelfPausedMinutes；S11 §Q769、§Q1036，开发记录 B59b）：
        /// 58→59 按升级时刻剩余量冻结（静默），升级时已越过原截止的不冻结。
        /// "60" 起未完工的玩家现场建造是持久工地（B57b，S09 文首 Q935 B）。
        /// "61" 起锻炉、陶窑与营区公共锻炉各自持有本座燃料库存（B35a2a，S14 Q799／Q906／Q992，FacilityState.FuelStocks）：配方燃料从本座库存预留、完成核销、取出／退出只解锁；
        /// 60→61 把陶窑在办批仍在地面按批预留的燃料、进行中锻炉制作预留里的燃料份额移进对应设施库存并按原批／原行动预留（静默）。
        /// "62" 起有保质的实例记本批完整保鲜时长（ItemInstance.ShelfFullMinutes，B58，S06 Q1000 新鲜度百分比的分母）：61→62 按该物品配置保质时长补写（静默）。
        /// "63" 起水装在容器里（B61a1，S10 B61a／D6）：散水取水绑定目的容器 ActionState.DrawContainerId／DrawUnits，鉴定所兑换与施济处救助净水绑定所选容器
        /// CityServiceTxn.WaterContainerId，水瓶水量记在实例 LiquidId／LiquidMl。62→63 只升版本：旧水卡原数量保留、不凭空加瓶；
        /// 旧版在办、没有容器记录的取水／兑换／救助沿原兼容（完成时仍把水卡落在当地地面）。
        /// "64" 起水卡撤除（B61a2b，S10 B61a Q1053）、净水片在容器里后台计时（PurifyBatches，Q1127）、便携滤水器实例存水（LiquidId／LiquidMl，Q1107）：
        /// 63→64 把散落的净水／脏水物资卡（随身、同伴随身、各地地面、柜里、封存等，不含锅里与设施批格里的水）就地按同水种、同总毫升装成水瓶（每瓶 500 毫升，最后一瓶按余量），
        /// 被在办行动预留的那几张改成该行动对新水瓶的毫升预留（WaterHold），完成时照扣、取消即释放（开发记录 B61a2b 开发假设）。
        /// "65" 起地图书签（B63b，S14 D9）：每张实际活动地图（当前地面 owner）各自 1—9 号书签 GameState.Bookmarks；64→65 旧档各图九个空位（Bookmarks 为空表）。
        /// </summary>
        public const string CurrentSchema = "65";

        /// <summary>主角的 actorId（R08 §5：旧档主角创建 actorId 一次）。</summary>
        public const string PlayerId = "p0";

        public string SchemaVersion { get; set; } = CurrentSchema;
        public string ConfigVersion { get; set; } = "";
        public int GameMinute { get; set; }
        public uint Seed { get; set; }
        public Rng Rng { get; set; } = new Rng();
        public int NextInstanceId { get; set; } = 1;
        public int NextActionId { get; set; } = 1;
        /// <summary>设施进程编号与放入设施/锅的先后序号（水煮分水按放入顺序，设施与烹饪案 5.2）。</summary>
        public int NextProcessSeq { get; set; } = 1;
        /// <summary>B57 工地与追加火堆实例的流水号（存档 60；旧档从 1 开始）。</summary>
        public int NextSiteId { get; set; } = 1;
        public long SegmentCount { get; set; }

        /// <summary>
        /// 全部角色的个人状态，键为 actorId（schema 9，R08 §2/§5）。本批只有主角 "p0"；队友加入在后续批次。
        /// </summary>
        public Dictionary<string, ActorState> Actors { get; set; } = new Dictionary<string, ActorState> { [PlayerId] = new ActorState { Id = PlayerId } };
        /// <summary>当前同行队伍的 actorId（主角在首位）。世界 tick 对其中每人各结算一次身体，同一个 5 分钟只推进一次世界（R08 §2、COMP04）。</summary>
        public List<string> Party { get; set; } = new List<string> { PlayerId };
        /// <summary>
        /// 名册（R08 §1/§2/§5、A11 §5，开发计划 v0.9 B8）：全部入册角色（不含主角），含在队、候补与已死亡；按加入顺序。
        /// 候补 = 名册里存活且不在 Party 的角色；在营区（替身 camp）接受公共照护。
        /// </summary>
        public List<RosterEntry> Roster { get; set; } = new List<RosterEntry>();
        /// <summary>
        /// 战前编队预设（Q86，R08/S01 本轮章；schema 16 起）：固定 4 格，下标=号位−1，空位为 ""；每名存活当前同行者恰一格、主角必在，
        /// 允许空位与不连续。下一场战斗按它开局（不压紧、不按武器自动改位），战内真实槽另存、不反写。
        /// </summary>
        public List<string> FormationPreset { get; set; } = new List<string> { PlayerId, "", "", "" };
        /// <summary>阵容版本（Q86）：保存编队、成员加入/离开/死亡时 +1；保存请求带打开草稿时的版本，不一致就拒绝。</summary>
        public int FormationVersion { get; set; }
        /// <summary>旧档缺省预设已一次补齐（Q86 迁移标记；新局为 true）。</summary>
        public bool FormationMigrated { get; set; } = true;
        /// <summary>死亡队友的遗物容器（R08 §4、A11 §8）：键为死者 actorId，每人至多一个；容器内物品 owner 为 "remains:&lt;actorId&gt;"。</summary>
        public Dictionary<string, RemainsState> Remains { get; set; } = new Dictionary<string, RemainsState>();
        /// <summary>借用矛位（A11 §7）：loan_1..loan_{C−1} → 当前有效实例 ID；位只增不减。</summary>
        public Dictionary<string, int> LoanSlots { get; set; } = new Dictionary<string, int>();
        /// <summary>通用护送员流水号（“护送员#n”，不复用）。</summary>
        public int NextEscortSeq { get; set; } = 1;
        /// <summary>
        /// 服务地点已迁到 v3 地图（Q88/Q89 选 A，schema 17）：false 时营区公共居所与收容所服务都在替身地点（camp）办理；
        /// 地图导入后由 GameEngine.MigrateServiceLocations 一次置 true（幂等），此后营区服务在 h02_square、收容所服务在 h06_shelter。
        /// </summary>
        public bool ServiceMapMigrated { get; set; }
        /// <summary>
        /// 候补照护规则版本（Q90，schema 18）：2 = 按自身 S/E 自主 rest/sleep、N/W/M 慢速公共补给到 80（取代 22—06 固定作息与 N/W 托底 40）。
        /// 新局与迁移后的旧档都是 2；每名候补的当前模式存在 ActorState.ReserveMode。
        /// </summary>
        public int ReserveCareRule { get; set; } = 2;
        /// <summary>
        /// Q104 旧共享攻击经验计数迁移（schema 19，A06/R03/S01 本轮章）：升级时冻结的“当时名册 actorId + 主角”快照，迁移只执行一次；
        /// 新局（没有旧账）为 null。此后新加入的角色从 0 建个人账，不再套用旧共享数。
        /// </summary>
        public List<string>? AttackXpLegacyRoster { get; set; }

        /// <summary>按 actorId 取角色；不存在时建空角色（只在迁移与测试注入时发生）。</summary>
        public ActorState Actor(string actorId)
        {
            if (!Actors.TryGetValue(actorId, out var a))
            {
                a = new ActorState { Id = actorId };
                Actors[actorId] = a;
            }
            return a;
        }

        /// <summary>主角（p0）；战斗中为当前视角成员（轮到的队友、被结算的我方，B9a，见 BattleState.FocusId）。</summary>
        [JsonIgnore] public ActorState Player => Actor(Battle?.FocusId ?? FocusOutOfBattle ?? PlayerId);

        /// <summary>
        /// 战斗外临时视角（B14 城市服务：医务室换药对指定同行者调用原绷带函数，using 作用域内有效，见 GameEngine.FocusOutOfBattleOn）。不序列化。
        /// </summary>
        [JsonIgnore] public string? FocusOutOfBattle { get; set; }

        /// <summary>同行队伍里的全部角色（主角在前），按 Party 顺序；缺失的 actorId 跳过。</summary>
        [JsonIgnore] public IEnumerable<ActorState> PartyActors => Party.Where(Actors.ContainsKey).Select(id => Actors[id]);

        // 以下为主角个人状态的转发（schema 9 起存在 Actors["p0"]；旧档读入时由 SaveSerializer 预处理搬入），不单独序列化。
        [JsonIgnore] public Stats Stats { get => Player.Stats; set => Player.Stats = value; }
        /// <summary>免疫、病毒、药效与出血（v0.6 §08–§11）。不放进六项 Stats，但走同一显示与 ActiveConditions。</summary>
        [JsonIgnore] public BodyState Body { get => Player.Body; set => Player.Body = value; }
        /// <summary>熟练度，键为技能 ID（v0.6 §03）。</summary>
        [JsonIgnore] public Dictionary<string, SkillState> Skills { get => Player.Skills; set => Player.Skills = value; }
        [JsonIgnore] public int? DiarrheaUntil { get => Player.DiarrheaUntil; set => Player.DiarrheaUntil = value; }
        /// <summary>绷带回血冷却结束时刻（v0.6 bandageHealthReadyAt）。</summary>
        [JsonIgnore] public int BandageReadyAt { get => Player.BandageReadyAt; set => Player.BandageReadyAt = value; }
        [JsonIgnore] public Dictionary<StatId, bool> AlertLatched { get => Player.AlertLatched; set => Player.AlertLatched = value; }
        [JsonIgnore] public Dictionary<StatId, bool> ZeroLatched { get => Player.ZeroLatched; set => Player.ZeroLatched = value; }

        public string CurrentLocation { get; set; } = "";
        /// <summary>
        /// B22h（Q196 选 C，retreat.world）：最近一次已完成的地点移动（移动行动完成到达时写；开发传送清空；撤退、撤出、地牢撤退落点不写）。
        /// 普通主世界战斗撤退成功按开战时快照退回它的来源节点。旧档（存档 35 及以前）没有可信记录，为 null。
        /// </summary>
        public LastMoveRecord? LastMove { get; set; }

        /// <summary>地点外部区（地点默认区域）与安全屋屋内区的区 ID（S09 X2.1 zoneId，B17）。</summary>
        public const string ExteriorZone = "exterior";
        public const string SafehouseZone = "safehouse";

        /// <summary>
        /// 当前地面的 owner（= 当前所在区的 place，B17）：外部区就是地点 ID（旧档不变），安全屋屋内是 safehouseFloor:&lt;safehouseId&gt;。
        /// 放下、拾取、制作产物、取消返料都落在这里。
        /// </summary>
        [JsonIgnore] public string Ground => CurrentZone == SafehouseZone
            ? ItemInstance.SafehouseFloorOwner(ItemInstance.SafehouseIdOf(CurrentLocation)) : CurrentLocation;

        /// <summary>全队当前所在区（S09 X2.5：全部同行一起切区）：exterior 外部区、safehouse 当前地点安全屋屋内。旧档缺省为外部区。</summary>
        public string CurrentZone { get; set; } = ExteriorZone;
        /// <summary>收藏的“常用安全屋”所在地点（S09 X2.5：只是收藏，不改开局点、复活点或地图边）；没有为 null。</summary>
        public string? FavoriteSafehouse { get; set; }
        public Dictionary<string, LocationState> Locations { get; set; } = new Dictionary<string, LocationState>();
        public HashSet<string> UnlockedEdges { get; set; } = new HashSet<string>();
        /// <summary>完整走过（任一方向）的物理边 ID（athletics_10“已访问物理边”，开发计划 v0.9 B5 H7；schema 11 起记录，旧档从空开始）。</summary>
        public HashSet<string> TraveledEdges { get; set; } = new HashSet<string>();
        /// <summary>
        /// v3 地牢实例（B11 R34：门槛 instance_from_explore100 / guardian_defeated / instance_complete 的读取面）：键为地牢 ID，值为当前代的
        /// 实例边锁存与实例事实。B11 只建第 1 代、没有重置与守卫/领取（B21/B22）；schema 20 起记录。
        /// </summary>
        public Dictionary<string, DungeonInstanceState> DungeonInstances { get; set; } = new Dictionary<string, DungeonInstanceState>();
        /// <summary>
        /// 进行中的地牢远征（R03 D2/D3，开发计划 v0.9 B21，schema 33）：全队同地，至多一个；从 01 第一次确认走向危险房间时提交，
        /// 通关离开、撤出抵达父地点或主角终局时结束并移入 <see cref="ExpeditionLog"/>。没有为 null。
        /// </summary>
        public ExpeditionState? Expedition { get; set; }
        /// <summary>已结束的远征（ID、地牢、结束方式、起止分钟；B23 远征界面用）。</summary>
        public List<ExpeditionRecord> ExpeditionLog { get; set; } = new List<ExpeditionRecord>();
        /// <summary>已应用过的一次性事件去重键（R03 D5.1 冷却式去重键 expeditionId+abortPenalty 等）：重试/读档/双击只应用一次。</summary>
        public HashSet<string> AppliedEventKeys { get; set; } = new HashSet<string>();
        /// <summary>
        /// schema 20 的 v3 资源点“揭示标记”（B11）。B12 起 96 条增量资源并入资源表、发现记在 <see cref="Resources"/>，
        /// 本字段只供 20→21 迁移读取，迁移后置空、不再写出（schema 21）。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public HashSet<string>? RevealedResourceMarkers { get; set; }
        /// <summary>
        /// 工作量余额（Q61 选 A，S01 本轮章；开发计划 v0.9 B7b）：键“actorId|动作族”（移动为“travel|同行角色ID排序集合”），值为小于 5 的基础工作分钟。
        /// 开工时整笔锁进行动（从这里移除），成功后写回新余额，取消/中断原样退回。schema 13 起记录，旧档从 0 开始。
        /// </summary>
        public Dictionary<string, double> WorkCarry { get; set; } = new Dictionary<string, double>();
        public Dictionary<string, ResourceState> Resources { get; set; } = new Dictionary<string, ResourceState>();
        public List<ItemInstance> Items { get; set; } = new List<ItemInstance>();
        /// <summary>B61a2b（S10 Q1127、Q1136、Q1179）：在办的净水片批次（绑定容器实例，按世界时间到点净化），存档 64。</summary>
        public List<PurifyBatch> PurifyBatches { get; set; } = new List<PurifyBatch>();

        public ActionState? Main { get; set; }
        public ActionState? Sub { get; set; }
        /// <summary>
        /// B41b（R05 Q472）：战后撤退离地保留的原工作在发起地图移动时完整暂存在这里，移动作为当前主行动；到达或取消移动后放回主行动位、仍暂停。
        /// 只有一份；没有为 null（旧档即无暂存）。
        /// </summary>
        public ActionState? StashedWork { get; set; }

        /// <summary>
        /// BM5c（R05 Q605 §2）：已在实际完成边界提交成果、唯一随机遭遇检查却因强制对白先承接而待处理的那次探索（完成时的快照）；
        /// 对白结束的同一安全边界检查一次后清掉。没有为 null。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ActionState? ExploreCheckPending { get; set; }

        /// <summary>
        /// B41c 小队队长（R05 Q342／R08）：同行人员 ID；null = 主角（旧档读入为 null）。
        /// 队长死亡、离队或不再同行时立即改回主角。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? SquadLeader { get; set; }

        /// <summary>占着主工作位的行动：主行动与 B41b 暂存的原工作（占用、预留、工具锁判定都要算上暂存工作，Q472 第 2 条）。</summary>
        public IEnumerable<ActionState> MainWorks()
        {
            if (Main != null) yield return Main;
            if (StashedWork != null) yield return StashedWork;
        }

        public ProgressState Progress { get; set; } = new ProgressState();
        public List<LogEntry> Log { get; set; } = new List<LogEntry>();

        /// <summary>各区卡片的手工顺序：区为 carried 或地点 ID，值为卡片键（见 GameEngine.CardKey）。不在表中的卡按配置顺序追加尾部。</summary>
        public Dictionary<string, List<string>> Layout { get; set; } = new Dictionary<string, List<string>>();
        /// <summary>
        /// B63b 地图书签（S14 D9，存档 65）：各张实际活动地图（MapBookmark.Map＝当时的当前地面 owner：世界地点、城市建筑、地牢房间、屋内区各自独立）的 1—9 号书签，
        /// 每图每号至多一条；没有的号即空位。旧档读入为空表（各图九个空位）。
        /// </summary>
        public List<MapBookmark> Bookmarks { get; set; } = new List<MapBookmark>();
        /// <summary>最近处理过的请求号：重发同一请求直接返回成功且不改状态（v0.6 起战斗指令较多，保留最近 128 条）。</summary>
        public List<string> RecentRequestIds { get; set; } = new List<string>();

        // ───── 世界敌人与接敌（v0.6 §14、§15） ─────
        /// <summary>持久世界敌人实例（只存活的；死亡即移除，尸体与掉落另行结算）。</summary>
        public List<WorldEnemy> WorldEnemies { get; set; } = new List<WorldEnemy>();
        public int NextWorldEnemyId { get; set; } = 1;
        /// <summary>下次全局刷新检查的绝对分钟（第2日00:00起每120分钟）。</summary>
        public int SpawnNextCheck { get; set; }
        /// <summary>下次巡游检查的绝对分钟（每180分钟）。</summary>
        public int PatrolNextCheck { get; set; }
        /// <summary>
        /// 旧版随机接敌保护期截止（旧版绕行／脱战后写入）。B41e3 起不再写入；旧档已生效的历史保护按原截止生效到期（R05 Q438：期内不形成随机组卡、敌方不主动开战）。
        /// </summary>
        public int EncounterGraceUntil { get; set; }
        /// <summary>
        /// 旧版“待玩家选择接敌／绕行”的敌踪（只存在于旧档）。B41e3 起不再产生；读档时 <see cref="Engine.GameEngine.AdoptEnemyCards"/> 把它转成组卡并清空。
        /// </summary>
        public PendingEncounter? Encounter { get; set; }
        /// <summary>B41a 新版敌踪卡模型（随机组卡、是否已采纳新版）；旧档读入为空结构、ModelVersion 0。</summary>
        public EnemyCardsState EnemyCards { get; set; } = new EnemyCardsState();
        /// <summary>进行中的战斗（v0.5 §17）；没有为 null。</summary>
        public BattleState? Battle { get; set; }
        public int NextBattleId { get; set; } = 1;
        /// <summary>
        /// schema &lt; 9 存档顶层的 EquippedWeaponId（旧“当前武器”随身引用；读档预处理取出，只供 8→9 迁移到武器槽 1，不序列化）。
        /// schema 9 起装备是物品 owner（"equip:p0:weapon1" 等，见 EquipSlots），不再有单独的当前武器引用。
        /// </summary>
        [JsonIgnore] public int? LegacyEquippedWeaponId { get; set; }

        // ───── 系统策划总册 v1.0（R07 吞噬融合、N01/S15 剧情） ─────
        /// <summary>人物词条（R07：首战教学融合的绿色“攻击力+0.1”）。不是物品装备，不随武器丢失。</summary>
        public List<TraitInstance> Traits { get; set; } = new List<TraitInstance>();
        /// <summary>开场、饱饱、首战与教学融合的持久进度（N01 §6、S15 §5、R07 §5）。</summary>
        public StoryState Story { get; set; } = new StoryState();
        /// <summary>新手序章：PRO 任务账、阶段与主目标、来客与系统提示（开发计划 v0.9 B13；schema 22 起）。</summary>
        public PrologueState Prologue { get; set; } = new PrologueState();
        /// <summary>城市岗位 NPC 与服务（开发计划 v0.9 B14；schema 26 起）。</summary>
        public CityState City { get; set; } = new CityState();
        /// <summary>主线与支线任务账（开发计划 v0.9 B15；schema 27 起）。</summary>
        public QuestState Quests { get; set; } = new QuestState();
        /// <summary>收容所周期招募（开发计划 v0.9 B19；schema 31 起）。</summary>
        public RecruitState Recruit { get; set; } = new RecruitState();
        /// <summary>新敌人、固定战与人口区（开发计划 v0.9 B20；schema 32 起）。</summary>
        public PopulationState Population { get; set; } = new PopulationState();

        [JsonIgnore] public List<GameEvent> PendingEvents { get; set; } = new List<GameEvent>();

        /// <summary>
        /// 不存档：这份状态里敌踪不抽接近时限、不扣时、不主动开战（B41b）。预览与估时的模拟副本置 true（不能在模拟里开战），
        /// 测试也可用它冻结接近余量；正式状态恒为 false。
        /// </summary>
        [JsonIgnore] public bool SuppressEnemyApproach { get; set; }
        /// <summary>BM5c：预览／估时等只读模拟副本（不进存档）。新开探索在副本上不为唯一检查段再嵌套估时、不抽签。</summary>
        [JsonIgnore] public bool SimCopy { get; set; }
        /// <summary>
        /// B47a2（R09 §4.1、Q676）：正在进行的完整出手（敌方一次激活／我方一次攻击指令）里，真实敌源正直接伤害的承伤者与来源敌（actorId, worldEnemyId），
        /// 按首次出现顺序、每对一次；出手结束时结账意志经验后清空。只在同一次原子调用内存在，不进存档。null 表示当前不在结账范围内。
        /// </summary>
        [JsonIgnore] public List<(string ActorId, int WorldEnemyId)>? WillpowerPending { get; set; }
        /// <summary>
        /// B47a2（R09 Q673、Q680、Q681）：当前这一个世界推进段里真实从正常进入濒死、且此前未被提醒过的人物 ID（按原触发顺序）。
        /// 只在 Advance 推进一段期间存在，段末阈值提醒边界读完即清；战斗、空闲、已暂停等不经 Advance 的进入濒死不记（只写日志与提醒锁，不补未来暂停）。不进存档。
        /// </summary>
        [JsonIgnore] public List<string>? DyingEntries { get; set; }
        /// <summary>B47a2：意志经验结账范围的嵌套深度（最外层结束才结账）。不进存档。</summary>
        [JsonIgnore] public int WillpowerDepth { get; set; }
        /// <summary>
        /// B47a3（R09 Q682—Q687）：预估副本上的危险记录（首次进入濒死、濒死后确定／可能正伤、仅概率伤可能归零、病毒预计到尸变上限）。
        /// 只在只读预估副本（SimCopy）上由预估循环建立，真实状态恒为 null；不进存档，Clone 不共享。
        /// </summary>
        [JsonIgnore] public SimProbe? SimProbe { get; set; }
        /// <summary>
        /// BM8（R09 Q699）：正在结算的世界推进段的段末分钟 E（段首 S + 5）。只在一次 WorldTick 期间存在，
        /// 这期间写出的生命态普通日志（进入濒死、抵抗致死等）统一记 E；不改真实时钟。不进存档。
        /// </summary>
        [JsonIgnore] public int? LifeLogMinute { get; set; }
        /// <summary>
        /// B69b（S05 D38、02 Q1084 A）：最近一次成功结算的采集／搜集／取水或清理（对象、地点与所在区、取水所用容器）。
        /// 只供界面在推进结束、回到普通场景时决定是否重新选中原对象；开始任何行动即清空。不进存档（读档不补选），只换引用不改内容，Clone 共享无碍。
        /// </summary>
        [JsonIgnore] public SettledWork? LastSettled { get; set; }

        /// <summary>
        /// B47b（R03 §Q617）：战斗播放用的显示快照——只深拷人物（身体、熟练度）、名册、同行、终局标记与战斗（站位、AP、状态、队列、战报），
        /// 其余（物品、地点、世界敌人等）引用原状态。只供界面只读渲染，不能拿它结算或存档。
        /// BM10（R03／S14 文首 2026-11-17 节 Q756 选 B）：人物随身与穿戴的物品实例也深拷（份数、弹仓装弹随该帧定住），
        /// 操作台上医疗／战术品／弹药的随身份数跟结果帧；其余物品仍引用原状态。播放只读，不再次消费。
        /// </summary>
        public GameState DisplayClone()
        {
            var c = (GameState)MemberwiseClone();
            c.Items = Items.Select(i => i.Owner == ItemInstance.Carried || i.Owner.StartsWith(ItemInstance.Carried + ":") || i.IsWorn ? i.Clone() : i).ToList();
            c.Rng = new Rng { State = Rng.State };
            c.Actors = Actors.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
            c.Party = new List<string>(Party);
            c.Roster = Roster.Select(r => r.Clone()).ToList();
            c.Progress = Progress.Clone();
            c.Battle = Battle?.Clone();
            c.WillpowerPending = null;
            c.WillpowerDepth = 0;
            c.DyingEntries = null;
            c.SimProbe = null;
            c.LifeLogMinute = null;
            c.PendingEvents = new List<GameEvent>();
            return c;
        }

        public GameState Clone()
        {
            var c = (GameState)MemberwiseClone();
            c.Rng = new Rng { State = Rng.State };
            c.Actors = Actors.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
            c.Party = new List<string>(Party);
            c.Roster = Roster.Select(r => r.Clone()).ToList();
            c.FormationPreset = new List<string>(FormationPreset);
            c.AttackXpLegacyRoster = AttackXpLegacyRoster == null ? null : new List<string>(AttackXpLegacyRoster);
            c.Remains = Remains.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
            c.LoanSlots = new Dictionary<string, int>(LoanSlots);
            c.Locations = Locations.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
            c.UnlockedEdges = new HashSet<string>(UnlockedEdges);
            c.TraveledEdges = new HashSet<string>(TraveledEdges);
            c.DungeonInstances = DungeonInstances.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
            c.Expedition = Expedition?.Clone();
            c.ExpeditionLog = ExpeditionLog.Select(x => x.Clone()).ToList();
            c.AppliedEventKeys = new HashSet<string>(AppliedEventKeys);
            c.RevealedResourceMarkers = RevealedResourceMarkers == null ? null : new HashSet<string>(RevealedResourceMarkers);
            c.WorkCarry = new Dictionary<string, double>(WorkCarry);
            c.Resources = Resources.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
            c.Items = Items.Select(i => i.Clone()).ToList();
            c.WillpowerPending = null;   // B47a2：结账范围是单次原子调用内的临时账，副本不共享
            c.WillpowerDepth = 0;
            c.DyingEntries = null;
            c.SimProbe = null;
            c.LifeLogMinute = null;
            c.Main = Main?.Clone();
            c.Sub = Sub?.Clone();
            c.StashedWork = StashedWork?.Clone();
            c.PurifyBatches = PurifyBatches.Select(b => b.Clone()).ToList();
            c.ExploreCheckPending = ExploreCheckPending?.Clone();
            c.Progress = Progress.Clone();
            c.Log = new List<LogEntry>(Log);
            c.Layout = Layout.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value));
            c.Bookmarks = (Bookmarks ?? new List<MapBookmark>()).Select(b => b.Clone()).ToList();
            c.RecentRequestIds = new List<string>(RecentRequestIds);
            c.WorldEnemies = WorldEnemies.Select(x => x.Clone()).ToList();
            c.Encounter = Encounter?.Clone();
            c.EnemyCards = EnemyCards.Clone();
            c.Battle = Battle?.Clone();
            c.Traits = Traits.Select(x => x.Clone()).ToList();
            c.Story = Story.Clone();
            c.Prologue = Prologue.Clone();
            c.City = City.Clone();
            c.Quests = Quests.Clone();
            c.Recruit = Recruit.Clone();
            c.Population = Population.Clone();
            c.PendingEvents = new List<GameEvent>();
            return c;
        }
    }

    /// <summary>
    /// 六项求生状态。v0.6 §02 起上限按项：健康、体力上限存在实例里（初始 20，未来附加系统可改），饱食、水分、清醒、精神仍 0—100。
    /// 内部保存原始 double，不按显示精度回算、不在每段舍入。
    /// </summary>
    public sealed class Stats
    {
        public const double DefaultMax = 100;

        public double Health { get; set; }
        public double Satiety { get; set; }
        public double Hydration { get; set; }
        public double Energy { get; set; }
        public double Wakefulness { get; set; }
        public double Morale { get; set; }
        /// <summary>健康上限（v0.6：20）。</summary>
        public double HealthMax { get; set; } = 20;
        /// <summary>体力上限（v0.6：20）。</summary>
        public double EnergyMax { get; set; } = 20;

        public double Max(StatId id) => id switch
        {
            StatId.Health => HealthMax,
            StatId.Energy => EnergyMax,
            _ => DefaultMax,
        };

        public double Get(StatId id) => id switch
        {
            StatId.Health => Health,
            StatId.Satiety => Satiety,
            StatId.Hydration => Hydration,
            StatId.Energy => Energy,
            StatId.Wakefulness => Wakefulness,
            _ => Morale,
        };

        public void Set(StatId id, double v)
        {
            if (v < 0) v = 0;
            var max = Max(id);
            if (v > max) v = max;
            switch (id)
            {
                case StatId.Health: Health = v; break;
                case StatId.Satiety: Satiety = v; break;
                case StatId.Hydration: Hydration = v; break;
                case StatId.Energy: Energy = v; break;
                case StatId.Wakefulness: Wakefulness = v; break;
                default: Morale = v; break;
            }
        }

        public void Add(StatId id, double delta) => Set(id, Get(id) + delta);

        public Stats Clone() => (Stats)MemberwiseClone();

        public static readonly StatId[] All =
            { StatId.Health, StatId.Satiety, StatId.Hydration, StatId.Energy, StatId.Wakefulness, StatId.Morale };
    }

    /// <summary>
    /// 免疫与病毒（v0.6 §08–§11）、药物冷却与出血。免疫 0—100；病毒 0—100，无感染时恒为 0，已感染时药物与自然减量最低 1。
    /// </summary>
    public sealed class BodyState
    {
        public double Immunity { get; set; } = 70;
        public bool Infected { get; set; }
        public double VirusLoad { get; set; }
        /// <summary>连续高免疫时间（分钟）：段首与段末免疫都≥门槛（config naturalCure.consecutiveImmunityAtLeast）才 +5。</summary>
        public int HighImmunityMinutes { get; set; }
        /// <summary>绷带病毒减量的冷却结束时刻（独立于回血冷却）。</summary>
        public int BandageVirusReadyAt { get; set; }
        /// <summary>抗生素作用截止（段首在有效期内的段，病毒正增长×0.5）；无为 null。</summary>
        public int? AntibioticUntil { get; set; }
        /// <summary>抗生素下次可用时刻（给药间隔）。</summary>
        public int AntibioticReadyAt { get; set; }
        /// <summary>出血剩余次数与每次损血（v0.6 bleedTriggers/bleedDamage）：战内自己激活时扣，战外每个世界 tick 扣。</summary>
        public int BleedTriggers { get; set; }
        public double BleedDamage { get; set; }
        /// <summary>已发过的病毒阶段警告（20/50/80）；病毒回落到阶段以下时清除，可再次提醒。</summary>
        public List<double> VirusWarned { get; set; } = new List<double>();

        public BodyState Clone()
        {
            var c = (BodyState)MemberwiseClone();
            c.VirusWarned = new List<double>(VirusWarned);
            return c;
        }
    }

    public sealed class FacilityState
    {
        public bool ShelterBuilt { get; set; }
        public bool BedBuilt { get; set; }
        /// <summary>本地已建成的工坊（workbench/forge/sewing/medical/armory，B10；每类最多一座）；旧存档缺省为空。</summary>
        public List<string> Workshops { get; set; } = new List<string>();
        /// <summary>屋内固定火堆已建成（S09 X2.3；只用于安全屋屋内区，外部火堆仍看地点配置 hasFire）。</summary>
        public bool FireBuilt { get; set; }
        /// <summary>
        /// 当地外部区部署着的折叠柴炉实例（A07 X1.6、S11 X4，B17）：部署后当作本区火堆（燃料上限 60），柴炉实例留在当地地面并被锁定；
        /// 没有为 null。
        /// </summary>
        public int? StoveInstanceId { get; set; }
        /// <summary>当地外部区铺开着的野营遮雨布实例（A07 X1.6）：铺开期间本区睡眠算遮蔽，不给安全屋休息加成、不挡遭遇；没有为 null。</summary>
        public int? TarpInstanceId { get; set; }
        public bool FireLit { get; set; }
        public int FuelMinutes { get; set; }
        /// <summary>火堆点燃后熄灭过（燃尽或手动熄灭）。未燃烧时界面据此写“熄灭”而不是“未点燃”；旧存档缺省为否。</summary>
        public bool WentOut { get; set; }
        /// <summary>schema 3 的“锅位关联”（锅仍归属地面）。只供迁移读取，schema 4 起锅的真实归属是 facility:&lt;火堆ID&gt;。</summary>
        public int? AttachedPotId { get; set; }

        /// <summary>火堆设施 ID（如 camp:fire）；没有火堆的地点为空。物品归属写作 facility:&lt;此ID&gt;。</summary>
        public string FacilityId { get; set; } = "";
        /// <summary>火堆加工位：每格是一件真实物品的实例 ID（锅或一份直烤食材），空位为 null。</summary>
        public List<int?> ProcessingSlots { get; set; } = new List<int?>();
        /// <summary>进行中的设施自动加工（烧水、烤制、水煮），每个目标一条。</summary>
        public List<FacilityProcess> Processes { get; set; } = new List<FacilityProcess>();
        /// <summary>最近完成的加工记录（进程号@完成段号），读档后据此不重复发放。</summary>
        public List<string> Completed { get; set; } = new List<string>();
        /// <summary>
        /// 本区固定工坊的被动批次（陶窑烧陶壳、固定净水台净水，A07 X1.4、S11 X4，B17）。Q380（B32e）原为每座一个加工位＋等待队列；
        /// B51b（Q701.2，存档 55）起同一座（StationId）的批次全部并行加工、最多 10 批，列表先后为创建先后（显示序号按位置，提交认 BatchId）。
        /// </summary>
        public List<StationBatch> StationBatches { get; set; } = new List<StationBatch>();
        /// <summary>
        /// 本区晾制架的在用晾制位（Q170，B22c，存档 38）：每位一批，只记占用中的位（晾制中/已完成待取出/已腐败待清理），空位不记；
        /// 位内物品 owner 为 drying:&lt;place&gt;#&lt;位号&gt;。旧档缺省为空。
        /// </summary>
        public List<DryingSlot> DryingSlots { get; set; } = new List<DryingSlot>();

        /// <summary>
        /// B57a（S09 文首 2026-11-18 Q981，存档 60）：同一外部区除“首座”（本对象自身的火堆字段：营地原火堆、首座野外固定火堆或首个柴炉）外的其余火堆／柴炉实例，
        /// 每座一个 FacilityState，只用火堆字段（FacilityId＝&lt;地点&gt;:fire#n、FireBuilt 或 StoveInstanceId、FireLit、FuelMinutes、WentOut、ProcessingSlots、Processes、Completed）。
        /// 各座独立点火、燃料、锅、加工位与进程；座内物品 owner 为 facility:&lt;该座 FacilityId&gt;。旧档缺省为空。屋内区不用（屋内火堆仍每区一座）。
        /// </summary>
        public List<FacilityState> ExtraFires { get; set; } = new List<FacilityState>();

        /// <summary>
        /// B57b（S09 文首 2026-11-17 Q935 B、2026-11-18 Q980—Q990、2026-11-19 Q1012—Q1015，存档 60）：本区玩家主动放置的未完工工地，按放置先后。
        /// 工地内已投材料 owner 为 site:&lt;工地ID&gt;。拆除或完工即移除。旧档缺省为空。
        /// </summary>
        public List<ConstructionSite> Sites { get; set; } = new List<ConstructionSite>();

        /// <summary>
        /// B35a2a（S14 Q799、Q906 B、Q945 A、Q992 A，存档 61）：本区按座存放的配方燃料库存（锻炉、陶窑；h03 营区工坊公共锻炉存在其地点外部区）。
        /// 每座每种燃料一条（Key：自建工坊为工坊类别 ID，公共设施为公共站配置 Id）；Count 为本座未消耗总份数（含已预留），预留在 Holds。
        /// 投入后不能取回，只供本座配方消耗。旧档缺省为空。
        /// </summary>
        public List<StationFuelStock> FuelStocks { get; set; } = new List<StationFuelStock>();

        public FacilityState Clone()
        {
            var c = (FacilityState)MemberwiseClone();
            c.FuelStocks = FuelStocks.Select(x => x.Clone()).ToList();
            c.ProcessingSlots = new List<int?>(ProcessingSlots);
            c.Workshops = new List<string>(Workshops);
            c.Processes = Processes.Select(p => p.Clone()).ToList();
            c.Completed = new List<string>(Completed);
            c.StationBatches = StationBatches.Select(b => b.Clone()).ToList();
            c.DryingSlots = DryingSlots.Select(b => b.Clone()).ToList();
            c.ExtraFires = ExtraFires.Select(f => f.Clone()).ToList();
            c.Sites = Sites.Select(x => x.Clone()).ToList();
            return c;
        }
    }

    /// <summary>B35a2a（S14 Q799／Q945）：一座设施的一种燃料库存。0 ≤ 预留合计 ≤ Count；可用 = Count − 预留。</summary>
    public sealed class StationFuelStock
    {
        /// <summary>设施键：自建工坊为工坊类别 ID（forge、kiln），公共设施为公共站配置 Id（如 public:h03_workshop:forge）。</summary>
        public string Key { get; set; } = "";
        public string ItemId { get; set; } = "";
        /// <summary>本座未消耗总份数（含已预留未消耗部分）。</summary>
        public int Count { get; set; }
        /// <summary>按批／行动的预留（HolderId 为陶窑批次 ID 或锻炉制作行动 ID，两者同一流水号）。</summary>
        public List<StationFuelHold> Holds { get; set; } = new List<StationFuelHold>();

        public StationFuelStock Clone()
        {
            var c = (StationFuelStock)MemberwiseClone();
            c.Holds = Holds.Select(h => h.Clone()).ToList();
            return c;
        }
    }

    public sealed class StationFuelHold
    {
        public int HolderId { get; set; }
        public int Count { get; set; }
        public StationFuelHold Clone() => (StationFuelHold)MemberwiseClone();
    }

    /// <summary>
    /// B57b 持续工地（S09 文首 2026-11-17 Q935 B）：一处玩家现场建造的未完工工程。稳定工程身份、配方、所在区、实际已投材料（物品 owner site:&lt;Id&gt;）与已完成基础工作量，
    /// 持久保存；不靠“主行动存在”推断施工。完工（终验通过）才核销材料、生成设施、发经验并移除；拆除返还已投材料到本区地面并移除。
    /// </summary>
    public sealed class ConstructionSite
    {
        /// <summary>工地 ID（全局唯一流水号，GameState.NextSiteId）。</summary>
        public int Id { get; set; }
        /// <summary>建造配方 ID（14 条现场建造配方之一）。</summary>
        public string RecipeId { get; set; } = "";
        /// <summary>已完成的基础工作量（分钟，配方基础工作量口径；不含装备与环境倍率，S09 Q935“进度按原建造基础工作量保存”）。</summary>
        public double DoneWork { get; set; }
        /// <summary>放置时刻（世界分钟）。</summary>
        public int PlacedMinute { get; set; }

        public ConstructionSite Clone() => (ConstructionSite)MemberwiseClone();
    }

    public enum ProcessStatus { Waiting, Heating, Done }

    /// <summary>
    /// 固定工坊的一批被动加工（陶窑：黏土×2＋燃料木炭×1→陶壳×2，60 分钟；固定净水台：脏水×4＋过滤材料×1→净水×4，30 分钟）。
    /// 投料时原料移到该区地面并锁定（ReservedBy = BatchId），按世界时间推进、离开也继续；完成一次核销、产物落该区地面；取消释放原料、时间不退。
    /// </summary>
    /// <summary>
    /// 晾制架的一个晾制位（Q170，A07/S11「八位晾架完整定稿」，B22c）：每位一批原配方（果干 野果2→1/120 分钟；肉干 生肉1+盐1→1/180 分钟）。
    /// 投料 0 分钟把原料原子迁入本位（owner drying:&lt;place&gt;#&lt;位号&gt;），按世界 5 分钟段被动推进，离开也继续；原料沿原截止计时，到期即腐败停止；
    /// 完成一次核销原料、成品留在本位占位，直到在当地取出。经验在完成那一刻原子结算一次。
    /// </summary>
    public sealed class DryingSlot
    {
        public const string Drying = "drying";
        public const string Done = "done";
        public const string Spoiled = "spoiled";
        /// <summary>
        /// B51c2b（S11「2026-11-17 B51c2a／B51c2b完整两原批」§Q924 B、§Q870 B）：卡片箭头／数量取出／拖出取走在制位部分原料后，
        /// 同一事务结束这一批，未移余料解锁留本位、恢复正常保质并占位；不计晾制中、不结算；可按本位原配方补投（余料先用），取净才空出。
        /// </summary>
        public const string Residual = "residual";

        /// <summary>位号 0—7（界面显示为第 1—8 位）。</summary>
        public int Slot { get; set; }
        public int BatchId { get; set; }
        public string RecipeId { get; set; } = "";
        /// <summary>drying 晾制中 / done 已完成待取出 / spoiled 原料腐败、停止晾制待清理。</summary>
        public string Status { get; set; } = Drying;
        public int StartMinute { get; set; }
        public int DoneMinutes { get; set; }
        public int RequiredMinutes { get; set; }
        /// <summary>完成或腐败停止的世界分钟。</summary>
        public int? EndMinute { get; set; }
        /// <summary>首次投料的角色（经验归属，不转移）。</summary>
        public string? InitiatorActorId { get; set; }
        /// <summary>投料时快照的这一批完成烹饪经验（clamp(ceil(原分钟/10),1,12)＝12）。</summary>
        public int XpSnapshot { get; set; }
        /// <summary>完成时实际结算的经验说明（只记一次；取出/读档不重发）。</summary>
        public string? XpNote { get; set; }
        /// <summary>
        /// Q215（B22k，存档 39）：这一位是肉干、投料时（旧档为升级时）已暂停食品原料保质计时；位内原料的剩余保质记在 ItemInstance.ShelfPausedMinutes。
        /// 只初始化一次，读档不重算。果干位恒为 false。
        /// </summary>
        public bool ShelfPaused { get; set; }

        /// <summary>停止原因（S11 文首 Q713，B50a，存档 53）：缺料 missing ／原料腐败 spoiled ／未知 unknown；旧档在 53 前已停止的位为 legacy，56 起由 55→56 迁移按 Q764 选 A 改为前三种之一（B53a）；未停止为 null。</summary>
        public string? StopReason { get; set; }

        public const string StopMissing = "missing";
        public const string StopSpoiled = "spoiled";
        public const string StopUnknown = "unknown";
        public const string StopLegacy = "legacy";

        public DryingSlot Clone() => (DryingSlot)MemberwiseClone();
    }

    public sealed class StationBatch
    {
        public int BatchId { get; set; }
        public string StationId { get; set; } = "";
        public string RecipeId { get; set; } = "";
        public List<int> InputInstanceIds { get; set; } = new List<int>();
        public int DoneMinutes { get; set; }
        public int RequiredMinutes { get; set; }
        public int StartMinute { get; set; }
        public string? InitiatorActorId { get; set; }
        /// <summary>
        /// B22d（Q174 选 B）：投料时快照的这一批完成经验（陶窑 6、净水台 3）。旧档在途批次没有这个字段，读出为 0：按原规则不给经验（passiveCraftXp.migration）。
        /// </summary>
        public int XpSnapshot { get; set; }
        /// <summary>
        /// Q380（B32e，存档 45—54）：true = 排队中（尚未开始，进度 0）；false = 加工中。旧档缺这个字段读出 false，即原单批作为加工中续原进度。
        /// B51b（Q701.2，存档 55）起各批全部并行、没有等候批：54→55 迁移把旧等候批转为在办并清为 false，此后恒为 false，仅为读旧档保留。
        /// </summary>
        public bool Queued { get; set; }

        /// <summary>
        /// B51c2b（S11 §Q924 B、§Q870 B）：取走部分批内原料后这一批已结束、只剩余料（批内原料解锁、恢复正常保质，仍计入每座 10 条上限），
        /// 不计「加工中」、不推进不结算、不给经验；补投时被同配方新批复用（先用余料），取净才释放。旧档没有这个字段读出 false。
        /// </summary>
        public bool Residual { get; set; }

        /// <summary>
        /// B61a2a（S10 B61a「固定净水台」、Q1112、B61a-01）：这一批已完成，产出的水留在本批成品格（批内 owner 仍为本批），占原批位置、不计加工中、不推进；
        /// 用合法容器分次接走，取空才释放。旧档没有这个字段读出 false（旧档已完成的批早已把产物落在地面）。
        /// </summary>
        public bool Finished { get; set; }

        public StationBatch Clone()
        {
            var c = (StationBatch)MemberwiseClone();
            c.InputInstanceIds = new List<int>(InputInstanceIds);
            return c;
        }
    }

    /// <summary>
    /// 一个设施自动加工目标（设施与烹饪案第 8 节）：烧水以锅为目标（整锅液体批次），烤制与水煮以单份食材为目标。
    /// 受热分钟随世界 5 分钟段推进；熄火保留，取出对象即删除本记录（进度清零、释放水预留）。
    /// </summary>
    public sealed class FacilityProcess
    {
        public string ProcessId { get; set; } = "";
        /// <summary>processes 配置 ID：boil_water / roast_root / boil_root。</summary>
        public string RecipeId { get; set; } = "";
        public int TargetInstanceId { get; set; }
        /// <summary>目标所在的锅（烧水即目标本身；水煮为装食材的锅；直烤为空）。</summary>
        public int? PotInstanceId { get; set; }
        public int HeatDoneMinutes { get; set; }
        public int RequiredHeatMinutes { get; set; }
        /// <summary>水煮为这一份预留的净水（毫升）；完成时扣除，取出食材即释放。</summary>
        public int ReservedWaterMl { get; set; }
        public ProcessStatus Status { get; set; }
        /// <summary>完成时的世界段号（GameState.SegmentCount），与 ProcessId 一起保证只提交一次。</summary>
        public long? CompletionSerial { get; set; }
        /// <summary>最后一次结算到的世界分钟。</summary>
        public int LastWorldMinute { get; set; }
        /// <summary>
        /// 烹饪受热保护（Q16、S11 §10）：食材段首仍新鲜、本段实际完整受热 5 分钟后置 true；此后原 expiresAt 不再判腐败，
        /// 熄火保留，目标被取出（进程随之移除）即解除。不改写原料的 ExpiresAt；净水批次进程不用。
        /// </summary>
        public bool HeatProtected { get; set; }
        /// <summary>
        /// 烹饪经验归属（Q60）：首次投料、建立本进程的角色 actorId，首次有效受热前锁定；完成时该角色存活才给烹饪经验。
        /// B7b 之前的旧进程没有发起者（null），完成不补经验。
        /// </summary>
        public string? InitiatorActorId { get; set; }
        /// <summary>复合锅食谱（B16）：锁定的主食材实例（每份一个实例，各占一个食材位）；其他进程为 null（存档 28 前的进程都没有）。</summary>
        public List<int>? InputInstanceIds { get; set; }
        /// <summary>复合锅食谱（B16）：锁进锅里、不占食材位的辅料实例（硬饼的盐）。</summary>
        public List<int>? AuxInstanceIds { get; set; }

        public FacilityProcess Clone()
        {
            var c = (FacilityProcess)MemberwiseClone();
            c.InputInstanceIds = InputInstanceIds == null ? null : new List<int>(InputInstanceIds);
            c.AuxInstanceIds = AuxInstanceIds == null ? null : new List<int>(AuxInstanceIds);
            return c;
        }
    }

    public sealed class LocationState
    {
        public bool Discovered { get; set; }
        public bool Visited { get; set; }
        public int Progress { get; set; }
        public HashSet<int> TriggeredMilestones { get; set; } = new HashSet<int>();
        public FacilityState Facility { get; set; } = new FacilityState();
        /// <summary>本地点的玩家安全屋（S09 X2，B17）；没有建成为 null（施工中由进行中的建造行动表示，取消即无）。</summary>
        public SafehouseState? Safehouse { get; set; }

        /// <summary>清理剩余次数、当前恢复累计分钟与上次按世界时间更新的分钟（地图清理案 3.1）。</summary>
        public int ClearCharges { get; set; }
        public int ClearRefillProgress { get; set; }
        public int ClearUpdatedMinute { get; set; }

        public LocationState Clone()
        {
            var c = (LocationState)MemberwiseClone();
            c.TriggeredMilestones = new HashSet<int>(TriggeredMilestones);
            c.Facility = Facility.Clone();
            c.Safehouse = Safehouse?.Clone();
            return c;
        }
    }

    /// <summary>
    /// 一间玩家安全屋（S09 X2.1/X2.3/X2.6）：地点内的固定设施区，不是地图节点；全队共同产权（player_party）。
    /// 完工即有门、遮蔽与 200kg 固定柜；床、火堆、工坊另建在屋内区设施 Interior 上。本期不拆屋、不拆柜。
    /// </summary>
    public sealed class SafehouseState
    {
        /// <summary>安全屋实例 ID：sh_&lt;地点ID&gt;（每地点最多一间、不拆除，全局唯一）。</summary>
        public string Id { get; set; } = "";
        public bool Built { get; set; }
        public int BuiltMinute { get; set; }
        /// <summary>玩家改的名字（只改展示，0 分钟）；空为默认“××安全屋”。</summary>
        public string Name { get; set; } = "";
        /// <summary>屋内区设施：床垫、固定火堆（加工位/燃料/进程）、自建工坊（Q107 每区每类一座）。</summary>
        public FacilityState Interior { get; set; } = new FacilityState();
        /// <summary>柜内容的“上次记录”（S09 X2.6：远处只能看上次记录，不能取放）：最后一次在屋内时的柜内根实例概要。</summary>
        public List<SafehouseRecordLine> LastRecord { get; set; } = new List<SafehouseRecordLine>();
        /// <summary>“上次记录”的世界分钟；从没记录过为 null。</summary>
        public int? LastRecordMinute { get; set; }

        public SafehouseState Clone()
        {
            var c = (SafehouseState)MemberwiseClone();
            c.Interior = Interior.Clone();
            c.LastRecord = LastRecord.Select(x => x.Clone()).ToList();
            return c;
        }
    }

    /// <summary>柜子上次记录的一行：物品、份数、批次说明（只读快照，不是可用材料）。</summary>
    public sealed class SafehouseRecordLine
    {
        public string ItemId { get; set; } = "";
        public string Name { get; set; } = "";
        public int Count { get; set; }
        public int Grams { get; set; }

        public SafehouseRecordLine Clone() => (SafehouseRecordLine)MemberwiseClone();
    }

    /// <summary>一座地牢的当前实例（B11）：代号、实例内边锁存（换代丢弃）与实例事实（guardianDefeated / recordClaimedAndClear，B21 起产生）。</summary>
    public sealed class DungeonInstanceState
    {
        public int Generation { get; set; } = 1;
        public HashSet<string> UnlockedEdges { get; set; } = new HashSet<string>();
        public HashSet<string> Facts { get; set; } = new HashSet<string>();
        /// <summary>
        /// 已知的地牢路线（B12 试玩修复，gate-contract stateRules.instanceLatch“campaign 知识/路线仍保留”）：换代时把旧代已开通或已揭示的路线记在这里，
        /// 新一代仍显示（未开通画红虚线、相邻栏写原因），开通状态要按本代门槛重新满足。旧档没有此字段时为空，等同于没换过代。
        /// </summary>
        public HashSet<string> KnownEdges { get; set; } = new HashSet<string>();
        /// <summary>
        /// 实例状态（R03 D2，B21，schema 33）：UNOPENED / ACTIVE / EXTRACTING / CAMPAIGN_ENDED 存这里；CLEARED 按本代“核心记录已领取/核对”事实叠加，
        /// RESET_READY 由 B22 的重置判定给出，都不单独存。到达任一房间只建实例记录，第一次提交远征才 UNOPENED→ACTIVE；读取请用 GameEngine.DungeonStatus。
        /// </summary>
        public string Status { get; set; } = DungeonStatuses.Unopened;
        /// <summary>本实例已提交过的远征数（expeditionId 序号，同实例每次提交 +1；换代不清零，保证唯一）。</summary>
        public int ExpeditionSeq { get; set; }
        /// <summary>本代实际到过的房间（撤出返程只走两端本代都到过的边，开发假设 B21-4；换代清空）。</summary>
        public HashSet<string> VisitedRooms { get; set; } = new HashSet<string>();
        /// <summary>本代通关时刻（R03 D2/D8：recordNode 领取或核对的 10 分钟事务成功且主角存活时写，Q127）；未通关为 null。换代清空（B22，存档 34）。</summary>
        public int? ClearedAt { get; set; }
        /// <summary>本代可重置时刻 = ClearedAt + 4320 世界分钟（只标“可重置”，不自动换代）；未通关为 null。</summary>
        public int? ResetEligibleAt { get; set; }

        public DungeonInstanceState Clone()
        {
            var c = (DungeonInstanceState)MemberwiseClone();
            c.UnlockedEdges = new HashSet<string>(UnlockedEdges);
            c.Facts = new HashSet<string>(Facts);
            c.KnownEdges = new HashSet<string>(KnownEdges);
            c.VisitedRooms = new HashSet<string>(VisitedRooms);
            return c;
        }
    }

    /// <summary>地牢实例状态名（R03 D2 表）。</summary>
    public static class DungeonStatuses
    {
        public const string Unopened = "UNOPENED";
        public const string Active = "ACTIVE";
        public const string Extracting = "EXTRACTING";
        public const string Cleared = "CLEARED";
        public const string ResetReady = "RESET_READY";
        public const string CampaignEnded = "CAMPAIGN_ENDED";
    }

    /// <summary>
    /// 一次地牢远征（R03 D2/D3/D5，开发计划 v0.9 B21）：从 01 第一次确认走向危险房间时提交，记成员快照与来路轨迹；主动终止后进入撤出阶段，
    /// 锁定返程路径、S01 倍率与总分钟 T，逐 5 分钟推进（读档续剩余，不重扣包）。
    /// </summary>
    public sealed class ExpeditionState
    {
        public const string Committed = "committed";
        public const string Extracting = "extracting";

        /// <summary>expeditionId = instanceId + ":e" + 序号。</summary>
        public string Id { get; set; } = "";
        public string DungeonId { get; set; } = "";
        /// <summary>instanceId = 局种子8位十六进制 + ":" + dungeonId + ":g" + generation（开发假设 B21-1）。</summary>
        public string InstanceId { get; set; } = "";
        public int Generation { get; set; }
        public int StartedMinute { get; set; }
        /// <summary>提交时的同行成员快照（actorId，主角在前）。</summary>
        public List<string> Members { get; set; } = new List<string>();
        /// <summary>来路轨迹：从 01 起，每到一个房间追加，回到轨迹上已有房间时截掉其后部分（开发假设 B21-5）。</summary>
        public List<string> Trail { get; set; } = new List<string>();
        /// <summary>committed 进行中 / extracting 撤出中。</summary>
        public string Phase { get; set; } = Committed;
        /// <summary>迁移/开发补建的远征（"migrated32" 存档 32 人已在危险房间、"dev" 开发传送）；正常提交为 null。</summary>
        public string? Origin { get; set; }

        // ── 撤出（主动终止确认后锁定，R03 D5.2/D10） ──
        public string? AbortRequestId { get; set; }
        public int? AbortMinute { get; set; }
        /// <summary>锁定的返程：起点在前、父地点在末（含 01）。</summary>
        public List<string> ExtractRoute { get; set; } = new List<string>();
        /// <summary>与 ExtractRoute 相邻两点对应的各段基础分钟。</summary>
        public List<int> ExtractLegMinutes { get; set; } = new List<int>();
        /// <summary>锁定的全队最慢 S01 移动倍率 M（确认时，含夜间/负重/低E与封顶）。</summary>
        public double LockedFactor { get; set; } = 1;
        /// <summary>撤出总分钟 T = max(30, 向上取 5(Σ基础分钟×M))。</summary>
        public int TotalMinutes { get; set; }
        /// <summary>已推进的撤出分钟（每 5 分钟段提交后 +5）。</summary>
        public int ElapsedMinutes { get; set; }
        /// <summary>本次终止惩罚包已扣（去重键 Id+":abortPenalty" 同时记在 GameState.AppliedEventKeys）。</summary>
        public bool PenaltyApplied { get; set; }

        [JsonIgnore] public bool IsExtracting => Phase == Extracting;

        public ExpeditionState Clone()
        {
            var c = (ExpeditionState)MemberwiseClone();
            c.Members = new List<string>(Members);
            c.Trail = new List<string>(Trail);
            c.ExtractRoute = new List<string>(ExtractRoute);
            c.ExtractLegMinutes = new List<int>(ExtractLegMinutes);
            return c;
        }
    }

    /// <summary>已结束的远征记录（结束方式：cleared_exit 通关离开 / abort 主动终止抵达 / death 主角终局 / dev 开发结束）。</summary>
    public sealed class ExpeditionRecord
    {
        public string Id { get; set; } = "";
        public string DungeonId { get; set; } = "";
        public int Generation { get; set; }
        public int StartedMinute { get; set; }
        public int EndedMinute { get; set; }
        public string EndKind { get; set; } = "";
        public List<string> Members { get; set; } = new List<string>();

        public ExpeditionRecord Clone()
        {
            var c = (ExpeditionRecord)MemberwiseClone();
            c.Members = new List<string>(Members);
            return c;
        }
    }

    public sealed class ResourceState
    {
        /// <summary>可用库存。不限量资源为 null。</summary>
        public int? Available { get; set; }
        public int Reserved { get; set; }
        public int LastRefillDay { get; set; }
        /// <summary>已发现：整局记（地牢普通箱也按整局记，换代不重新隐藏，开发假设 H3）。</summary>
        public bool Discovered { get; set; }
        /// <summary>地牢普通箱（instanceId）库存所属的地牢实例代号；新一代开始时补满到 cap 并改写（B12 R36）。world_stock 为 0。</summary>
        public int Generation { get; set; }
        /// <summary>
        /// B23（A11 EXQ-A05，存档 40）：可选地牢核心记录（d05—d08）领取/核对的固定等待已提交分钟（5 分钟整段）；中途停下保留，续做只补剩余，
        /// 领取完成或地牢换代清零。其余资源点恒为 0。
        /// </summary>
        public int ClaimMinutesDone { get; set; }
        /// <summary>
        /// Q271 选 B（开发计划 v0.9 B27c，存档 44）：带互斥掉落或独立稀有掉落的资源点本局首次合法开工时抽定的结果。null（缺键）= 未抽定；
        /// 有记录 = 已抽定（独立稀有未命中也记）。之后同局同点开工复制到行动快照、不再推进掉落随机；取消、完成、读档都保留，不刷新。
        /// </summary>
        public GatherLootDraw? LootDraw { get; set; }

        public ResourceState Clone()
        {
            var c = (ResourceState)MemberwiseClone();
            c.LootDraw = LootDraw?.Clone();
            return c;
        }
    }

    /// <summary>
    /// 资源点 Gather 的掉落抽定记录（Q271，q269-q273-display-loot-adjudications.json loot.record）：互斥物品 ID 与数量（无互斥表时为空），
    /// 独立稀有是否命中，命中时的物品 ID 与数量。只在开工（或迁移从原在办快照补写）时写，界面不读。
    /// </summary>
    public sealed class GatherLootDraw
    {
        /// <summary>互斥抽取的物品；资源点没有互斥表时为 null。</summary>
        public string? ExclusiveItemId { get; set; }
        public int ExclusiveCount { get; set; }
        /// <summary>互斥抽取的原掷点 [0,100)（复制回行动快照的 LootRoll；迁移补写时取原快照）。</summary>
        public int ExclusiveRoll { get; set; }
        /// <summary>独立稀有是否命中（false 也是已抽定）；资源点没有独立稀有时恒为 false。</summary>
        public bool RareHit { get; set; }
        /// <summary>命中时的稀有物品与数量；未命中为 null/0。</summary>
        public string? RareItemId { get; set; }
        public int RareCount { get; set; }

        public GatherLootDraw Clone() => (GatherLootDraw)MemberwiseClone();
    }

    public sealed class ItemInstance
    {
        public const string Carried = "carried";
        public const string ContainerPrefix = "pot:";
        public const string FacilityPrefix = "facility:";

        public int InstanceId { get; set; }
        public string ItemId { get; set; } = "";
        public int Count { get; set; }
        public int? ExpiresAt { get; set; }
        /// <summary>当前耐久（v0.6 §05：小数，0—自身最大耐久）；无耐久物品为 null。</summary>
        public double? Durability { get; set; }
        /// <summary>实例最大耐久：生成时按区间以 0.1 精度抽一次并保存，读档、转移、拾取都不重抽；维护不改。</summary>
        public double? MaxDurability { get; set; }
        /// <summary>弹仓内已装弹数与弹药类型（v0.5 §05）：属于武器内容并计重一次；散弹药另为独立实例。</summary>
        public int LoadedAmmo { get; set; }
        public string? LoadedAmmoId { get; set; }
        /// <summary>
        /// 唯一归属：“carried” 随身；“equip:&lt;actorId&gt;:&lt;槽&gt;” 穿戴在该角色该槽（schema 9）；“pot:&lt;实例ID&gt;” 在该锅内；
        /// “facility:&lt;设施ID&gt;” 在该设施（火堆加工位）内；否则为地点 ID（该地点地面）。
        /// </summary>
        public string Owner { get; set; } = Carried;
        public int? ReservedBy { get; set; }
        /// <summary>放入设施或锅的先后序号；水煮分水先按它，再按实例 ID。离开设施与锅时清空。</summary>
        public int? PlacedOrder { get; set; }
        /// <summary>来源（R07 活性物质：来源世界敌人、战斗、发放事件、是否教学奖励）；不同来源不合堆。普通物品为 null。</summary>
        public ItemSource? Source { get; set; }
        /// <summary>
        /// 装备品质（schema 10，A05 §4）：white/green/blue；非装备为 null，旧档装备迁移为 white。生成时抽一次，维修、穿脱、读档都不重抽。
        /// </summary>
        public string? Quality { get; set; }
        /// <summary>借用矛位（A11 §7）：非空时为 RB01 借用物，不能拆解、作配方材料、作燃料或出售。</summary>
        public string? LoanSlot { get; set; }
        /// <summary>附加词条 ID（白 0 条、绿 1 条、蓝 2 条；生成时按兼容池等权抽取、同互斥组最多 1 条）；没有词条为 null。</summary>
        public List<string>? Affixes { get; set; }
        /// <summary>分量水壶里的水种（dirty_water/clean_water）；空壶或不是水壶为 null（B16，存档 28）。</summary>
        public string? LiquidId { get; set; }
        /// <summary>分量水壶里的水量（毫升，250 的整倍数）。</summary>
        public int LiquidMl { get; set; }
        /// <summary>
        /// 鉴定记录（R07 X3.4，存档 30）：只记录、不改物品 ID/品质/重量/owner/来源；未鉴定为 null（旧档一律 null）。
        /// 合堆键含它的结果类别，已鉴定份不与未鉴定份合堆。
        /// </summary>
        public AppraisalRecord? Appraisal { get; set; }
        /// <summary>
        /// 地牢奖励来源（R03 D7.1“封存战利品账”的来源白名单，B22，存档 34）：本实例已核销的普通箱、守卫回收、首通包、旧唯一箱与胜利掉落生成时记
        /// instanceId；只有带本实例来源的物品可以封存（外带物、自制物、候补装备没有）。合堆键含它（不与同名外带物压成一张卡，A07 X1.13）；
        /// 离开地牢（成功抵达父地点）与迁到回收/遗物箱时清掉。普通物品为 null。
        /// </summary>
        public string? RewardOrigin { get; set; }
        /// <summary>
        /// 暂停保质的剩余 R（正整数世界分钟）：非空时不腐败、不倒计时，释放时新截止＝释放世界分钟 C＋R 并清空。原无截止的不记。普通物品为 null。
        /// 晾制位内原料（Q215 肉干，存档 39；B50a Q666 全部晾制，存档 53）：R＝原截止 E − 投料分钟 S，ExpiresAt 暂为空。
        /// 生产开工输入（B51a，S08 文首 Q701.1，存档 54）：R＝E − 成功开工分钟 S，ExpiresAt 保留原截止 E（只作合堆／根卡／批次键，不再判到期），
        /// 预留解除（取消、中止、失效、终局）时恢复 C＋R；完成时原料核销。
        /// </summary>
        public int? ShelfPausedMinutes { get; set; }

        /// <summary>
        /// 本批完整保鲜时长（世界分钟，B58，S06 Q1000「取其原本实际分配的完整保鲜时长为100%的基准」，存档 62）：生成有保质的实例时按当时实际分配的时长写一次
        /// （＝生成分钟起到原截止的分钟数），拆分、移物、暂停／恢复、合堆都随实例保留，不随世界时间改变；只作新鲜度百分比的分母，不参与腐败判定、批次键与合堆键。
        /// 没有保质机制的物品与腐败物为 null。62 前的旧档由迁移按该物品配置保质时长补写（见开发记录 B58）。
        /// </summary>
        public int? ShelfFullMinutes { get; set; }

        /// <summary>
        /// 腐败物来源（Q610，BM5b2，存档 51）：本实例是「腐败物」时记原物品 ID（只供日志、配方完整性与尸体判定使用，不进合堆键）；普通物品为 null。
        /// </summary>
        public string? SpoiledFrom { get; set; }
        /// <summary>腐败物每件克重（Q610 精确克重守恒：沿用原物品单件克重）；普通物品为 null。</summary>
        public int? SpoiledUnitGrams { get; set; }
        /// <summary>腐败物堆叠上限（Q610：沿用原物品堆叠上限，原物不可堆叠的仍为 1）；普通物品为 null。</summary>
        public int? SpoiledStackMax { get; set; }
        /// <summary>
        /// 腐败物多来源份数账（S06 文首 Q711，B50a，存档 53）：原物品 ID → 本堆里可证明来自它的份数；合计不超过 Count，未知量为 Count 减合计（内部，不显示）。
        /// 只作只读追溯，不参与合堆、重量、用途判断（业务仍读 SpoiledFrom）。拆堆、转移按原物 ID 升序先分已知再分未知，留堆减同量，全局守恒；
        /// 旧档（53 前）的腐败物没有账。普通物品与无可信来源的为 null。
        /// </summary>
        public Dictionary<string, int>? SpoiledOrigins { get; set; }

        public bool IsCarried => Owner == Carried;
        /// <summary>
        /// 用过的野外修补包（B22b，Q168 stacking：剩余耐久低于上限的包堆叠上限 1、不与任何包合堆）。合堆键与真实批次键按它带实例号。
        /// </summary>
        [JsonIgnore] public bool IsUsedFieldPatch => ItemId.StartsWith("field_patch") && Durability.HasValue && MaxDurability.HasValue && Durability.Value < MaxDurability.Value - 1e-9;
        /// <summary>穿戴中（任一角色的七槽之一）：不占五张物资卡，重量计入该角色。</summary>
        public bool IsWorn => Owner.StartsWith(EquipPrefix);
        public bool IsWornBy(string actorId) => TryEquip(Owner, out var a, out _) && a == actorId;
        public bool InContainer => Owner.StartsWith(ContainerPrefix);
        public bool InFacility => Owner.StartsWith(FacilityPrefix);

        /// <summary>
        /// 某角色的随身 owner（开发计划 v0.9 B3 H2）：主角仍为 "carried"（不改旧档与现有逻辑）；队友将来为 "carried:&lt;actorId&gt;"（本批只预留）。
        /// </summary>
        public static string CarriedOwner(string actorId) => actorId == GameState.PlayerId ? Carried : Carried + ":" + actorId;

        /// <summary>穿戴 owner 前缀（B3 H2）：完整写法 "equip:&lt;actorId&gt;:&lt;槽ID&gt;"，槽见 EquipSlots。</summary>
        public const string EquipPrefix = "equip:";

        public static string EquipOwner(string actorId, string slot) => EquipPrefix + actorId + ":" + slot;

        /// <summary>拆穿戴 owner；不是穿戴或格式不对返回 false。</summary>
        public static bool TryEquip(string owner, out string actorId, out string slot)
        {
            actorId = "";
            slot = "";
            if (!owner.StartsWith(EquipPrefix)) return false;
            var rest = owner.Substring(EquipPrefix.Length);
            var k = rest.LastIndexOf(':');
            if (k <= 0 || k == rest.Length - 1) return false;
            actorId = rest.Substring(0, k);
            slot = rest.Substring(k + 1);
            return true;
        }

        /// <summary>安全屋屋内地面 owner 前缀（S09 X2.6、S06 X4）："safehouseFloor:&lt;safehouseId&gt;"。</summary>
        public const string SafehouseFloorPrefix = "safehouseFloor:";
        /// <summary>安全屋固定柜 owner 前缀："safehouseStorage:&lt;safehouseId&gt;"（柜内根实例，与角色无关）。</summary>
        public const string SafehouseStoragePrefix = "safehouseStorage:";
        /// <summary>安全屋实例 ID 前缀：每地点最多一间、不拆除，ID 由地点生成且全局唯一（sh_&lt;地点ID&gt;）。</summary>
        public const string SafehouseIdPrefix = "sh_";

        public static string SafehouseIdOf(string locationId) => SafehouseIdPrefix + locationId;
        public static string SafehouseFloorOwner(string safehouseId) => SafehouseFloorPrefix + safehouseId;
        public static string SafehouseStorageOwner(string safehouseId) => SafehouseStoragePrefix + safehouseId;

        public static bool TrySafehouseFloor(string owner, out string safehouseId)
        {
            safehouseId = "";
            if (!owner.StartsWith(SafehouseFloorPrefix) || owner.Length == SafehouseFloorPrefix.Length) return false;
            safehouseId = owner.Substring(SafehouseFloorPrefix.Length);
            return true;
        }

        public static bool TrySafehouseStorage(string owner, out string safehouseId)
        {
            safehouseId = "";
            if (!owner.StartsWith(SafehouseStoragePrefix) || owner.Length == SafehouseStoragePrefix.Length) return false;
            safehouseId = owner.Substring(SafehouseStoragePrefix.Length);
            return true;
        }

        /// <summary>安全屋 ID 对应的地点。</summary>
        public static bool TrySafehouseLocation(string safehouseId, out string locationId)
        {
            locationId = "";
            if (!safehouseId.StartsWith(SafehouseIdPrefix) || safehouseId.Length == SafehouseIdPrefix.Length) return false;
            locationId = safehouseId.Substring(SafehouseIdPrefix.Length);
            return true;
        }

        public bool InSafehouseStorage => Owner.StartsWith(SafehouseStoragePrefix);

        /// <summary>晾制架晾制位 owner 前缀（Q170，B22c）："drying:&lt;place&gt;#&lt;位号&gt;"（place 为外部区地点 ID 或屋内地面 owner）。</summary>
        public const string DryingPrefix = "drying:";
        public static string DryingOwner(string place, int slot) => DryingPrefix + place + "#" + slot;
        public bool InDrying => Owner.StartsWith(DryingPrefix);

        /// <summary>拆晾制位 owner；不是或格式不对返回 false。</summary>
        public static bool TryDrying(string owner, out string place, out int slot)
        {
            place = "";
            slot = -1;
            if (!owner.StartsWith(DryingPrefix)) return false;
            var rest = owner.Substring(DryingPrefix.Length);
            var k = rest.LastIndexOf('#');
            if (k <= 0 || !int.TryParse(rest.Substring(k + 1), out slot)) return false;
            place = rest.Substring(0, k);
            return true;
        }

        /// <summary>
        /// 陶窑／固定净水台在办批原料的 owner 前缀（B51c2a1，S11 Q872 选 B，存档 57）："station:&lt;place&gt;#&lt;批次ID&gt;"（place 为外部区地点 ID 或屋内地面 owner）。
        /// 只放配方 Inputs；燃料仍在该区地面预留（Q921，待 B35a2a 燃料库存）。
        /// </summary>
        public const string StationPrefix = "station:";
        public static string StationOwner(string place, int batchId) => StationPrefix + place + "#" + batchId;
        public bool InStation => Owner.StartsWith(StationPrefix);

        /// <summary>拆设施批 owner；不是或格式不对返回 false。</summary>
        public static bool TryStation(string owner, out string place, out int batchId)
        {
            place = "";
            batchId = -1;
            if (!owner.StartsWith(StationPrefix)) return false;
            var rest = owner.Substring(StationPrefix.Length);
            var k = rest.LastIndexOf('#');
            if (k <= 0 || !int.TryParse(rest.Substring(k + 1), out batchId)) return false;
            place = rest.Substring(0, k);
            return true;
        }

        /// <summary>
        /// B57b 持续工地已投材料的 owner 前缀（S09 Q935 B，存档 60）："site:&lt;place&gt;#&lt;工地ID&gt;"（place 为外部区地点 ID 或屋内地面 owner）。
        /// 工地材料归本工程，不作其他生产、食饮或丢弃的自由物资；拆除才返还到 place 地面。
        /// </summary>
        public const string SitePrefix = "site:";
        public static string SiteOwner(string place, int siteId) => SitePrefix + place + "#" + siteId;
        public bool InSite => Owner.StartsWith(SitePrefix);

        /// <summary>拆工地 owner；不是或格式不对返回 false。</summary>
        public static bool TrySite(string owner, out string place, out int siteId)
        {
            place = "";
            siteId = -1;
            if (!owner.StartsWith(SitePrefix)) return false;
            var rest = owner.Substring(SitePrefix.Length);
            var k = rest.LastIndexOf('#');
            if (k <= 0 || !int.TryParse(rest.Substring(k + 1), out siteId)) return false;
            place = rest.Substring(0, k);
            return true;
        }

        public static string ContainerOwner(int containerInstanceId) => ContainerPrefix + containerInstanceId;
        public static string FacilityOwner(string facilityId) => FacilityPrefix + facilityId;
        /// <summary>死亡队友遗物容器的 owner 前缀（R08 §4）："remains:&lt;actorId&gt;"。</summary>
        public const string RemainsPrefix = "remains:";
        public static string RemainsOwner(string actorId) => RemainsPrefix + actorId;
        public bool InRemains => Owner.StartsWith(RemainsPrefix);

        public static bool TryFacilityId(string owner, out string facilityId)
        {
            facilityId = "";
            if (!owner.StartsWith(FacilityPrefix) || owner.Length == FacilityPrefix.Length) return false;
            facilityId = owner.Substring(FacilityPrefix.Length);
            return true;
        }

        public static bool TryContainerId(string owner, out int containerInstanceId)
        {
            containerInstanceId = 0;
            return owner.StartsWith(ContainerPrefix) && int.TryParse(owner.Substring(ContainerPrefix.Length), out containerInstanceId);
        }

        public ItemInstance Clone()
        {
            var c = (ItemInstance)MemberwiseClone();
            c.Source = Source?.Clone();
            c.Affixes = Affixes == null ? null : new List<string>(Affixes);
            c.Appraisal = Appraisal?.Clone();
            c.SpoiledOrigins = SpoiledOrigins == null ? null : new Dictionary<string, int>(SpoiledOrigins);
            return c;
        }
    }

    /// <summary>名册条目（R08 §2/§5）：命名队友或通用护送员；死亡后保留名称与死亡记录。</summary>
    public sealed class RosterEntry
    {
        public string ActorId { get; set; } = "";
        /// <summary>named（A11 §6 命名角色）/ escort（RB01 通用护送员）。</summary>
        public string Kind { get; set; } = "named";
        public string Name { get; set; } = "";
        public int JoinedMinute { get; set; }
        public bool Dead { get; set; }
        public int? DeathMinute { get; set; }
        public string? DeathLocation { get; set; }
        public string? DeathCause { get; set; }
        /// <summary>护送员绑定的借用矛位（loan_k）；命名角色为 null。</summary>
        public string? LoanSlot { get; set; }

        // ── 周期招募（B19，R08 RC2—RC4/Q62）：Kind = "random" 的随机候选招入者 ──
        /// <summary>招入时的候选 ID 与周期号（退役后同周期不能再招回）。</summary>
        public string? CandidateId { get; set; }
        public int? Cycle { get; set; }
        /// <summary>职业模板 ID（只是初始熟练组合）。</summary>
        public string? TemplateId { get; set; }
        /// <summary>候选快照里的人物档（Q62：控制抗性、闪避、基础甲、基础速度；生成后固定、不重抽）。</summary>
        public double? ControlResist { get; set; }
        public double? Evasion { get; set; }
        public double? BaseArmor { get; set; }
        public double? BaseSpeed { get; set; }
        /// <summary>已退役（RC4：生成角色永久离开名册，保留历史 actorId；不占名额、不结算身体）。</summary>
        public bool Retired { get; set; }
        public int? RetiredMinute { get; set; }
        public int? RetiredCycle { get; set; }

        // ── B22g（Q180 选 C）：随机招入者的性别与文字外观（招入时从候选快照复制；旧档 null，显示“未说明/未记录”） ──
        public string? Gender { get; set; }
        public string? SkinTone { get; set; }
        public string? HairStyle { get; set; }
        public string? HairColor { get; set; }
        public string? FaceDetail { get; set; }

        /// <summary>
        /// B22g（Q183 shelter）：候补所在的安全屋（安全屋所在地点 ID，人在该屋屋内）；null 为营区广场（公共居所）。只对候补有意义，编入同行即清空。
        /// 旧档 null：旧在册候补保持在广场，不自动搬屋。
        /// </summary>
        public string? ReserveSafehouse { get; set; }

        public bool IsEscort => Kind == "escort";
        /// <summary>周期候选招入的随机角色（B19）。</summary>
        public bool IsRandom => Kind == "random";
        /// <summary>生成角色（随机 + RB01 保底）：共享名额 K、可退役；固定六人不是。</summary>
        public bool IsGenerated => IsEscort || IsRandom;
        /// <summary>仍在名册（未死亡、未退役）。</summary>
        public bool Present => !Dead && !Retired;
        public RosterEntry Clone() => (RosterEntry)MemberwiseClone();
    }

    /// <summary>遗物容器（R08 §4、A11 §8）：死亡地点、时刻与原因；物品本身按 owner 归属。</summary>
    public sealed class RemainsState
    {
        public string Name { get; set; } = "";
        public string LocationId { get; set; } = "";
        public int Minute { get; set; }
        public string Cause { get; set; } = "";
        /// <summary>死于这场战斗中：本场战斗结束前不能取（R08 §4）。</summary>
        public int? BattleId { get; set; }
        /// <summary>
        /// 公共候补遗物（Q89：候补在营区公共居所死亡留下的，地图导入时随营区迁址）：true 是、false 不是（同行者死亡的当地遗物，不迁）；
        /// null 为 schema 16 及以前的旧档在替身地点、非战斗中留下的，分不清候补还是同行，按“不迁”处理（开发计划 v0.9 B8b-3）。
        /// </summary>
        public bool? PublicReserve { get; set; }
        /// <summary>
        /// B22g（Q183 death）：遗物所在的区——"safehouse" 为该地点安全屋屋内（驻屋候补死亡，遗物保留实际屋内，只能进屋取）；null 为地点本身（旧口径，屋内外都可见）。
        /// </summary>
        public string? Zone { get; set; }
        /// <summary>容器类别（B19）：null 为死亡遗物；"claim" 为收容所认领箱（生成角色退役时全部个人物品寄存于此，主角实地才能取）。</summary>
        public string? Kind { get; set; }
        public const string ClaimKind = "claim";
        /// <summary>B22：地牢父地点“远征回收箱”（成功撤出带回的封存战利品，R03 D7.1）。</summary>
        public const string RecoveryKind = "recovery";
        /// <summary>B22：地牢父地点“旧实例遗物认领箱”（重置前迁出的旧实例遗留物，R03 D8）。</summary>
        public const string RelicKind = "relic";
        [JsonIgnore] public bool IsClaim => Kind == ClaimKind;
        /// <summary>地牢回收类箱子（远征回收箱或旧实例遗物认领箱）：名字即标题，只能实地取。</summary>
        [JsonIgnore] public bool IsDungeonBox => Kind == RecoveryKind || Kind == RelicKind;
        public RemainsState Clone() => (RemainsState)MemberwiseClone();
    }

    /// <summary>物品来源（R07 §2）：sourceWorldEnemyId、sourceBattleId、grantEventId、tutorialReward。合堆键含 GrantEventId，教学与普通实例不合并。</summary>
    /// <summary>
    /// 活性物质的鉴定记录（R07 X3.4 appraisalRecord）：实际实例号、识别范围版本 r07_white_v1、结果类别
    /// ordinary_no_effect（普通白色详细鉴定）或 fixed_tutorial_attack（教学样本免费说明）、首次记录世界分钟。
    /// </summary>
    public sealed class AppraisalRecord
    {
        public const string OrdinaryNoEffect = "ordinary_no_effect";
        public const string FixedTutorialAttack = "fixed_tutorial_attack";

        public int InstanceId { get; set; }
        public string ScopeVersion { get; set; } = "";
        public string Result { get; set; } = "";
        public int Minute { get; set; }

        public AppraisalRecord Clone() => (AppraisalRecord)MemberwiseClone();
    }

    public sealed class ItemSource
    {
        public int? WorldEnemyId { get; set; }
        public int? BattleId { get; set; }
        public string GrantEventId { get; set; } = "";
        public bool TutorialReward { get; set; }

        public ItemSource Clone() => (ItemSource)MemberwiseClone();
    }

    /// <summary>
    /// 剧情与饱饱的持久状态（S15 §5 阶段表）：awakening → food_water_guidance → tutorial_battle_pending → tutorial_battle_won →
    /// tutorial_fusion_pending → tutorial_fusion_done。各阶段只锁存一次；旧档 Legacy=true，不补开场、首战、教学物质与+0.1，也不启用饱饱输入（T06）。
    /// </summary>
    public sealed class StoryState
    {
        /// <summary>旧档迁移来的局（T06）：不跑本轮新剧情与教学奖励。</summary>
        public bool Legacy { get; set; }
        /// <summary>饱饱在体内（R04 §7.2 baobaoPresent）：新局 true，旧档 false；治愈不移除。</summary>
        public bool BaobaoPresent { get; set; }
        /// <summary>开场唤醒与命名对白已完成（命名标记锁存）。</summary>
        public bool AwakeningDone { get; set; }
        /// <summary>饮食提示已读（不自动吃喝）。</summary>
        public bool FoodWaterRead { get; set; }
        /// <summary>首战保留的游荡尸（新局荒地初始实例）；首战胜利前不巡游、不被其他遭遇征用。</summary>
        public int? TutorialEnemyId { get; set; }
        /// <summary>首次到达荒地已触发首战（重复到达不再触发）。</summary>
        public bool TutorialTriggered { get; set; }
        public int? TutorialBattleId { get; set; }
        /// <summary>首战最终胜利且存活（唯一）。</summary>
        public bool TutorialWon { get; set; }
        /// <summary>首战胜利锁存的世界分钟（B13：判断来客是否“晚到”）；旧档与 B13 以前的局为 null。</summary>
        public int? TutorialWonMinute { get; set; }
        /// <summary>教学活性物质的唯一发放事件 ID；已发过即不再发。</summary>
        public string TutorialGrantEventId { get; set; } = "";
        /// <summary>教学融合完成（绿色“攻击力+0.1”已登记）。</summary>
        public bool TutorialFusionDone { get; set; }
        /// <summary>已提交的融合事务 ID（防重复提交）。</summary>
        public List<string> FusionIds { get; set; } = new List<string>();
        /// <summary>待显示的饱饱对白 ID（按顺序）；显示并确认后移除。对白不推进时间、不发奖励。</summary>
        public List<string> PendingDialogues { get; set; } = new List<string>();
        /// <summary>已显示过的对白 ID（回看与防重复加入）。</summary>
        public List<string> SeenDialogues { get; set; } = new List<string>();
        /// <summary>
        /// 本局对话记录（S01 §8、S14 §10.4，schema 7）：按“一次对话”（触发事件）分组，逐句保存实际展示的发言者/正文快照、左右归属、
        /// 游戏内时间与地点；未结束的那次就是当前对话（输入锁）。新游戏重置；旧档按 SeenDialogues 一次性导入为“旧存档记录”。
        /// PendingDialogues/SeenDialogues 与之同步维护（未读/已读台词 ID）。
        /// </summary>
        public List<DialogueSession> DialogueLog { get; set; } = new List<DialogueSession>();
        public int NextDialogueSessionId { get; set; } = 1;

        public StoryState Clone()
        {
            var c = (StoryState)MemberwiseClone();
            c.FusionIds = new List<string>(FusionIds);
            c.PendingDialogues = new List<string>(PendingDialogues);
            c.SeenDialogues = new List<string>(SeenDialogues);
            c.DialogueLog = DialogueLog.Select(d => d.Clone()).ToList();
            return c;
        }
    }

    /// <summary>台词在对话栏的归属：主角恒左、对方恒右、叙述/场景说明为中性样式（S14 §10.2）。</summary>
    public enum DialogueSide { Left, Right, Narration }

    /// <summary>一次对话（S01 §8）：一个触发事件的一组台词。Lines 为已展示（含当前句），Pending 为尚未展示的台词 ID。</summary>
    public sealed class DialogueSession
    {
        /// <summary>本局内递增编号。</summary>
        public int Id { get; set; }
        /// <summary>触发事件 ID（config story.dialogues[].eventId，如 opening、tutorial_arrive）；同一事件只记一次。</summary>
        public string EventId { get; set; } = "";
        /// <summary>对话对象（非主角的发言者，如“饱饱”）。</summary>
        public string Counterpart { get; set; } = "";
        /// <summary>首句展示时的游戏内绝对分钟；旧档导入为 null（显示“未知”）。</summary>
        public int? Minute { get; set; }
        /// <summary>首句展示时所在地点；旧档导入为 null（显示“未知”）。</summary>
        public string? LocationId { get; set; }
        /// <summary>玩家已明确“结束对话”。</summary>
        public bool Ended { get; set; }
        /// <summary>从旧存档已读台词一次性导入的记录。</summary>
        public bool Legacy { get; set; }
        public List<DialogueLine> Lines { get; set; } = new List<DialogueLine>();
        public List<string> Pending { get; set; } = new List<string>();

        public DialogueSession Clone()
        {
            var c = (DialogueSession)MemberwiseClone();
            c.Lines = Lines.Select(l => l.Clone()).ToList();
            c.Pending = new List<string>(Pending);
            return c;
        }
    }

    /// <summary>一句已展示的台词快照：之后改了配置文案也不倒改本局历史（S01 §8）。</summary>
    public sealed class DialogueLine
    {
        public string LineId { get; set; } = "";
        /// <summary>在本次对话内的顺序（从 1 起）。</summary>
        public int Order { get; set; }
        public string Speaker { get; set; } = "";
        public string Text { get; set; } = "";
        /// <summary>随句的叙述/场景说明（中性样式显示）；没有为空串。</summary>
        public string Note { get; set; } = "";
        /// <summary>
        /// 展示时的显示类型快照（B39，Q305/Q316）：取自配置 kind；旧快照为空串，按原说话方回落（有发言人为人物对白，空发言人为中性旁白）。
        /// </summary>
        public string Kind { get; set; } = "";
        /// <summary>附注显示类型快照（配置 noteKind）；旧快照为空串，按普通附注显示。</summary>
        public string NoteKind { get; set; } = "";
        public DialogueSide Side { get; set; } = DialogueSide.Right;
        public int? Minute { get; set; }
        public string? LocationId { get; set; }

        public DialogueLine Clone() => (DialogueLine)MemberwiseClone();
    }

    /// <summary>人物词条实例（R07 §4）：效果 ID、品质、显示文字、攻击力平加值与发放来源。</summary>
    public sealed class TraitInstance
    {
        public string EffectId { get; set; } = "";
        public string Quality { get; set; } = "";
        public string Label { get; set; } = "";
        public double FlatAttack { get; set; }
        /// <summary>融合事务 ID（同一事务不重复提交）。</summary>
        public string FusionId { get; set; } = "";
        public int Minute { get; set; }

        public TraitInstance Clone() => (TraitInstance)MemberwiseClone();
    }

    public sealed class ActionState
    {
        public int ActionId { get; set; }
        public ActionType Type { get; set; }
        public bool IsSub { get; set; }
        public ActionStatus Status { get; set; } = ActionStatus.Running;
        public PauseReason PauseReason { get; set; }
        public StatId? PauseStat { get; set; }

        /// <summary>移动目标地点 / 资源点 ID / 配方 ID / 物品 ID。</summary>
        public string TargetId { get; set; } = "";
        public string SourceLocation { get; set; } = "";
        public int StartMinute { get; set; }

        /// <summary>
        /// 需求工作量。RuleVersion ≥ 1（B7b 起开工）为开工快照的基础工作分钟×装备与熟练节点倍率（S01 倍率 M 之前），每段推进 5/M；
        /// RuleVersion 0（旧档在途）为原始基础工作分钟，每段推进 5/(M×装备倍率)。
        /// </summary>
        public double BaseWorkMinutes { get; set; }
        public double WorkDone { get; set; }
        /// <summary>行动规则版本：0 = B7b 之前开工（无余额、装备倍率逐段算）；1 = Q61 余额结转（装备倍率开工快照）。</summary>
        public int RuleVersion { get; set; }
        /// <summary>Q61：本行动使用的余额桶与开工时锁住的原余额 C（完成条件 C+已做工作≥需求；取消退回 C）。</summary>
        public string? CarryKey { get; set; }
        public double CarryReserved { get; set; }
        public int ElapsedMinutes { get; set; }
        public int PlannedMinutes { get; set; }

        public int ReservedResourceUnits { get; set; }
        /// <summary>
        /// B61a1（S05 D6、S01 D6）：散水取水／领取绑定的目的容器实例（水瓶、分量水壶或金属锅）；开工锁定，完成时按实际可装量装入。
        /// 不是散水取水为 null。
        /// </summary>
        public int? DrawContainerId { get; set; }
        /// <summary>B61a1（D6a、Q1056 A）：开工时按容器余量、可用库存与 30 公斤裁出的本次计划装水份数（每份 100 毫升）；完成时只会更少不会更多。</summary>
        public int DrawUnits { get; set; }
        public List<int> ReservedItemIds { get; set; } = new List<int>();
        /// <summary>
        /// B61a2a（S10 Q1108、Q1177）：配方从水瓶、分量水壶按毫升预留的净水——容器留在原持有人处、只预留液体；完成时按此扣水，取消、中止即释放。
        /// 旧档没有这个字段读出空表。
        /// </summary>
        public List<WaterHold> WaterHolds { get; set; } = new List<WaterHold>();
        public List<int> LockedItemIds { get; set; } = new List<int>();
        public int? ToolInstanceId { get; set; }
        /// <summary>
        /// 现场修补（B22b，Q168）开工时选中并锁住的修补包实例（整堆锁，完成时拆出一包结算）。旧档进行中的 B16 现场小修为 null，
        /// 按开工快照完成（预留的旧包 1 份、恢复 10%）。
        /// </summary>
        public int? PatchInstanceId { get; set; }
        public bool HazardHit { get; set; }
        /// <summary>移动途中暂停时的子行动按露天结算。</summary>
        public bool ForceOutdoor { get; set; }
        public string Label { get; set; } = "";

        /// <summary>烧水、烹饪所用的锅（开始时锁定）。</summary>
        public int? PotInstanceId { get; set; }
        /// <summary>从 0.2 存档迁移来的烧水：完成仍按旧案在地面生成净水。</summary>
        public bool LegacyGroundOutput { get; set; }
        /// <summary>从 0.2 存档迁移来的探索：完成不生成随机物品。</summary>
        public bool LegacyNoLoot { get; set; }
        /// <summary>玩家显式指定的工具（拖入），失效时不换另一把。</summary>
        public bool ExplicitTool { get; set; }

        /// <summary>清理与探索开始时锁定的隐藏随机结果（00 案 4.1）；完成才公布，读档不重抽。</summary>
        public bool LootPlanned { get; set; }
        public int LootRoll { get; set; }
        public string? LootItemId { get; set; }
        public int LootCount { get; set; }
        public string LootTableVersion { get; set; } = "";
        /// <summary>探索开始时的探索度。</summary>
        public int StartProgress { get; set; }
        /// <summary>清理已在开始时扣除 1 次数（取消、死亡、空结果都不退）。</summary>
        public bool ChargeSpent { get; set; }
        /// <summary>
        /// 制作/建造/维护完成经验的门类（Q110，开工时按配方 xpSkill 快照：医疗台三条材料加工为 medicine，其余 crafting）。
        /// 旧档在途的为 null，按旧规则给制造经验结束一次（不补发、不回收）。
        /// </summary>
        public string? XpSkill { get; set; }
        /// <summary>
        /// 固定等待的处理（B16 R48 fixed_wait：净水片/滤芯净水 20 分钟）：按配方原分钟逐段计时，不吃技能/装备/夜间/负重倍率，
        /// 本段身体按等待计、不给经验；预留与完成仍走制作。
        /// </summary>
        public bool FixedWait { get; set; }
        /// <summary>批量制作件数（同一预留批次一次提交）；普通行动为 1。</summary>
        public int BatchCount { get; set; } = 1;
        /// <summary>箱子的独立稀有附带物（医药补给箱 1% 特效药）是否抽中：开始时锁定，读档不重抽。</summary>
        public bool RareHit { get; set; }
        /// <summary>采集/搜集/勘整开工的世界日（Q55：经验日额按开工日记账，跨午夜完成仍算开工日）；旧档为 null 时按完成日。</summary>
        public int? XpDay { get; set; }
        /// <summary>开始时锁定的随机接敌判定值 [0,1)（v0.6 §15）；完成时与按当时敌密度算出的概率比较。预览里置为 1（不接敌）。</summary>
        public double EncounterRoll { get; set; } = 1;
        /// <summary>
        /// BM5c（R05 Q605 §2）：新开探索在同一开工事务里锁定的唯一随机检查段号 K（只数本次探索实际提交的 5 分钟段）；
        /// 旧开工规则的在办探索（存档 49 及以前开工）与其他行动为 null，旧探索在实际完成边界检查一次。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? EncounterSegment { get; set; }
        /// <summary>BM5c（R05 Q605 §2）：本次探索唯一的随机遭遇检查已做（命中、未中、无资格、无人成组都记），之后不再抽／比。</summary>
        public bool EncounterChecked { get; set; }
        /// <summary>BM5c（R05 Q605 §2）：检查点到时强制对白先承接，检查待处理（与 EncounterChecked 互斥）；对白结束的同一安全边界接续一次。</summary>
        public bool EncounterPending { get; set; }

        /// <summary>等待烹饪：开始时绑定的本火堆进程 ID（FacilityProcess.ProcessId，含净水→食材链）；TargetId 为火堆所在地点。</summary>
        public List<string> CookTargets { get; set; } = new List<string>();
        /// <summary>等待烹饪：绑定目标的物品实例 ID（与 CookTargets 同序，界面展示用）。</summary>
        public List<int> CookTargetItems { get; set; } = new List<int>();
        /// <summary>等待烹饪：已完成的绑定进程。</summary>
        public List<string> CookDone { get; set; } = new List<string>();
        /// <summary>
        /// B66（S11 D7）：单项等待「等这一项」所等那一项的物品名（开工时记下，行动名与完成回执用）；设施级全部等待与旧档为 null（读旧档仍按原全部绑定）。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? CookSingle { get; set; }

        // ───── B41b 新版敌踪（R05 Q416、Q440、Q444、Q463—Q472） ─────

        /// <summary>敌方接近打断时在开战瞬间快照的暂停原因字段「{敌踪名}主动接近」（取不到名为「敌人主动接近」，Q444、Q470）；其他暂停为 null。</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? PauseNote { get; set; }
        /// <summary>开工时所在区（外部区／安全屋屋内）；B41b 前开工（旧档）为 null，按外部区。</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? StartZone { get; set; }
        /// <summary>开工时所在地牢的世代（不在地牢或旧档为 null）。</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? StartGeneration { get; set; }
        /// <summary>Q440／Q463：已暂停后因战斗撤退离开原地点而保留。退出按开工来源返还（Q466），之后走回原处也不改；继续成功也不清。</summary>
        public bool RetreatKept { get; set; }
        /// <summary>Q473：本次战后保留暂停期间，地图合法前往一直放行（回原点也不收回）；成功继续原工作即关闭。</summary>
        public bool RetreatMoveOpen { get; set; }
        /// <summary>Q466：每个预留批次的开工来源（实例 ID → 开工时的真实 owner：物主或地面），随存档保存；旧档缺的在首次采纳时按仍在原处的真实归属补齐。</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<int, string>? ReserveSources { get; set; }
        /// <summary>B41c 潜行接近／躲避／练习潜行开工时的快照（R05 Q342、Q422、Q503—Q508）；其他行动为 null。</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public StealthCheck? Stealth { get; set; }

        /// <summary>
        /// B41c2（S01 Q506、Q516、Q524）：本次开工不可中途退出。成功开工那一刻按同源真实总预计世界分钟（固定时长取真实计划；工作、移动与等待加工
        /// 取与正式预览同源的实际预计）等于 5 认定，之后变慢、暂停、暂存与读档都不重认。存档 48 及以前的在办行动只在迁移时按原固定计划初始化一次。
        /// </summary>
        public bool NoExit { get; set; }

        /// <summary>
        /// B51a（S08 文首 Q701.3、B51 Q726，存档 54）：本单生产工具（处理尸体的刀斧）开工时真实耐久 D＞0 的本单保障所绑定的工具实例 ID；
        /// 只对本单有效（取消、中止、完成即随本单结束），不跨单、不给别的用途。其他行动与旧档无保障为 null。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? ToolGuardId { get; set; }
        /// <summary>B51a（Q701.3）：本单自己的正常生产磨损已把保障工具减到 0（状态「本次生产结束后损坏」），本单仍按原资格走到结束；外部损毁不记。</summary>
        public bool ToolGuardSpent { get; set; }

        /// <summary>
        /// B57b（S09 文首 2026-11-17 Q935 B，存档 60）：本次建造所绑定的持续工地 ID（ConstructionSite.Id）；其他行动与非工地建造为 null。
        /// 工地材料在开工时按本行动预留（owner 仍是工地），退出／中断只解预留、不搬出；完工才核销。
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? SiteId { get; set; }
        /// <summary>B57b：开工那一刻工地已完成的基础工作量（分钟）；每段按本次实际进度把工地 DoneWork 写回为 本值＋本次占比×(配方基础工作量−本值)。</summary>
        public double SiteWorkFrom { get; set; }

        public bool IsWorkType => IsWork(Type);

        /// <summary>工作动作吃工作倍率与 0 体力工作伤害；清理也是工作（00 案第 3 节）。</summary>
        public static bool IsWork(ActionType t) => t == ActionType.Travel || t == ActionType.Explore || t == ActionType.Gather
                                                   || t == ActionType.Craft || t == ActionType.Build || t == ActionType.Clear
                                                   || t == ActionType.Butcher || t == ActionType.Repair || t == ActionType.Salvage
                                                   || t == ActionType.Survey;

        public ActionState Clone()
        {
            var c = (ActionState)MemberwiseClone();
            c.ReservedItemIds = new List<int>(ReservedItemIds);
            c.WaterHolds = WaterHolds.Select(h => h.Clone()).ToList();
            c.LockedItemIds = new List<int>(LockedItemIds);
            c.CookTargets = new List<string>(CookTargets);
            c.CookTargetItems = new List<int>(CookTargetItems);
            c.CookDone = new List<string>(CookDone);
            c.ReserveSources = ReserveSources == null ? null : new Dictionary<int, string>(ReserveSources);
            c.Stealth = Stealth?.Clone();
            return c;
        }
    }

    /// <summary>
    /// B61a2b 一批净水片处理（S10 Q1113、Q1127、Q1136、Q1138、Q1179）：开工即耗 1 片、0 分钟；绑定所选容器实例，从用片时起按世界时间计
    /// （不吃工作加速），到点把各容器里仍在的脏水原位转为等量净水。容器可照常搬动、交给同伴、入柜或封存，计时跟随实例。
    /// </summary>
    public sealed class PurifyBatch
    {
        public int BatchId { get; set; }
        public string RecipeId { get; set; } = "";
        public int StartMinute { get; set; }
        /// <summary>到点的世界分钟（开工时刻＋配方原耗时）。</summary>
        public int DoneMinute { get; set; }
        /// <summary>绑定的容器实例（勾选顺序）。</summary>
        public List<int> ContainerIds { get; set; } = new List<int>();
        /// <summary>完成经验门类（开工快照，沿原配方 xpSkill）。</summary>
        public string? XpSkill { get; set; }
        public PurifyBatch Clone()
        {
            var c = (PurifyBatch)MemberwiseClone();
            c.ContainerIds = new List<int>(ContainerIds);
            return c;
        }
    }

    /// <summary>B61a2a（S10 Q1108、Q1177）：一笔配方用水预留——哪只水瓶／水壶（实例）预留多少毫升净水。</summary>
    public sealed class WaterHold
    {
        public int ContainerId { get; set; }
        public int Ml { get; set; }
        public WaterHold Clone() => (WaterHold)MemberwiseClone();
    }

    /// <summary>
    /// B41c 潜行行动的开工快照（R05 Q342、Q422）：成功率在开始那一刻按队长当时的潜行等级、清醒、精神与敌踪警觉锁定，
    /// 完成时只掷骰不重算；练习潜行只记练习者。
    /// </summary>
    public sealed class StealthCheck
    {
        /// <summary>sneak = 潜行接近；evade = 躲避；practice = 练习潜行。</summary>
        public string Kind { get; set; } = "";
        /// <summary>目标敌踪卡键（练习为空）。</summary>
        public string CardKey { get; set; } = "";
        /// <summary>队长（潜行接近／躲避）或练习者的人员 ID。</summary>
        public string ActorId { get; set; } = "";
        /// <summary>目标敌踪名（开工时快照，用于结果与取消句）。</summary>
        public string CardTitle { get; set; } = "";
        public int Level { get; set; }
        public double Wakefulness { get; set; }
        public double Morale { get; set; }
        public int Vigilance { get; set; }
        /// <summary>锁定的成功率（整数百分比）。</summary>
        public int Rate { get; set; }
        /// <summary>目标敌踪本次现身序号（经验领取按「卡键@序号」去重）。</summary>
        public int Appearance { get; set; }

        public StealthCheck Clone() => (StealthCheck)MemberwiseClone();
    }

    public sealed class DeathInfo
    {
        public string Cause { get; set; } = "";
        /// <summary>尸变结束本局（v0.6 §09，病毒≥100），复用死亡结算但文案区分。</summary>
        public bool Zombified { get; set; }
        public int Minute { get; set; }
        public string LocationId { get; set; } = "";
    }

    public sealed class ProgressState
    {
        public HashSet<string> Flags { get; set; } = new HashSet<string>();
        public bool SevenDayShown { get; set; }
        public bool Dead { get; set; }
        public DeathInfo? Death { get; set; }
        public string LastDamageCause { get; set; } = "";

        public ProgressState Clone()
        {
            var c = (ProgressState)MemberwiseClone();
            c.Flags = new HashSet<string>(Flags);
            return c;
        }
    }

    public sealed class LogEntry
    {
        public int Minute { get; set; }
        public string Kind { get; set; } = "";
        public string Text { get; set; } = "";
    }

    /// <summary>B69b（S05 D38）：一次成功结算的采集／搜集／取水（Gather，TargetId 为资源点）或清理（Clear，TargetId 为地点）。只读快照，不进存档。</summary>
    public sealed class SettledWork
    {
        public ActionType Type { get; }
        public string TargetId { get; }
        /// <summary>结算时的当前地面（地点或安全屋屋内）。</summary>
        public string Ground { get; }
        /// <summary>取水装入的容器实例；其余为 null。</summary>
        public int? ContainerId { get; }

        public SettledWork(ActionType type, string targetId, string ground, int? containerId = null)
        {
            Type = type;
            TargetId = targetId;
            Ground = ground;
            ContainerId = containerId;
        }
    }

    public enum GameEventKind
    {
        ActionStarted, ActionCompleted, ActionCancelled, ActionAborted, ActionPaused,
        Discovery, Hazard, Alert, Death, SevenDay, NewDay, FireOut, Info,
        /// <summary>设施自动加工完成（不暂停、不替换角色主行动）。</summary>
        FacilityDone,
        /// <summary>敌踪事件：探索／清理后形成随机组卡、敌踪到期开战等（v0.6 §15 起；B41e3 起旧版“等待接敌或绕行”已删）。</summary>
        Encounter,
        /// <summary>战斗事件：开始、指令结果、敌方行动、轮末与结束（v0.5 §16）。</summary>
        Battle,
        BattleEnd,
        /// <summary>非阻断短通知（B13：来客在营地等候）：只提示并写日志，不打断行动。</summary>
        Notice
    }

    public sealed class GameEvent
    {
        public GameEventKind Kind { get; set; }
        public int Minute { get; set; }
        public string Text { get; set; } = "";
        public StatId? Stat { get; set; }
        public List<string> HighlightIds { get; set; } = new List<string>();
        /// <summary>
        /// 高亮保持到离开当地或下一批新高亮（B18 试玩修复 M372：鉴定所换物产物“落当前服务区地面并高亮”，R07 X3.4；
        /// 普通高亮只闪两下，完成时常被岗位台词盖住）。
        /// </summary>
        public bool HoldHighlight { get; set; }
        /// <summary>BM5c（R05 Q605 §4）：这条日志对应一次刚锁定的探索遭遇入战——壳在可操作战斗画面前播一次短提示（事件不进存档，读档不重播）。</summary>
        public bool EncounterPrompt { get; set; }
    }

    /// <summary>可序列化的 xorshift32，读档后继续同一序列。</summary>
    public sealed class Rng
    {
        public uint State { get; set; } = 2463534242u;

        public static Rng FromSeed(uint seed) => new Rng { State = seed == 0 ? 0x9E3779B9u : seed };

        public uint NextUInt()
        {
            var x = State;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            State = x;
            return x;
        }

        public double NextDouble() => NextUInt() / 4294967296.0;
    }

    /// <summary>B22h：一次已完成的地点移动（来源、到达、走的边、完成时刻）。</summary>
    public sealed class LastMoveRecord
    {
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string? EdgeId { get; set; }
        public int Minute { get; set; }
    }
}
