using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    public sealed class ActionRequest
    {
        public ActionType Type { get; set; }
        /// <summary>地点 ID / 资源点 ID / 配方 ID / 物品 ID（Use 未指定实例时按物品取最早到期批次）。</summary>
        public string TargetId { get; set; } = "";
        public int? InstanceId { get; set; }
        public int Minutes { get; set; }
        /// <summary>烧水、烹饪指定的锅；为空时按锅位 → 随身 → 地面自动选。</summary>
        public int? PotInstanceId { get; set; }
        /// <summary>采集时玩家拖入的工具；为空时自动用随身耐久最高的一件。</summary>
        public int? ToolInstanceId { get; set; }
        /// <summary>采集/搜集明确徒手：不自动候选随身合格工具（Q121，S05 本轮章“可明确改徒手”）。显式 ToolInstanceId 优先。</summary>
        public bool BareHands { get; set; }
        /// <summary>现场修补（B22b，Q168）选用的野外修补包实例；为空时默认选能恢复最多、消耗最少的一包。</summary>
        public int? PatchInstanceId { get; set; }

        /// <summary>
        /// 预估缓存键（网页 GameSession.Preview 按它缓存）：凡是会改变预估结果的请求字段都要在内。
        /// B13b 试玩修复：原键漏了 BareHands，“改用徒手开始”按钮读到带工具的缓存预估，显示了用工具后的工时。
        /// </summary>
        public string PreviewKey =>
            $"{Type}|{TargetId}|{InstanceId}|{Minutes}|{ToolInstanceId}|{PotInstanceId}|{BatchCount}|{string.Join(",", PreferredInstanceIds)}|{(BareHands ? "bare" : "")}|{(ConfirmExpedition ? "exp" : "")}|{PatchInstanceId}|{Feeding?.Key}|{WaterUnits}|{(UseCompanions ? "co:" + SupplyKey : "")}|{ContainerInstanceId}|{PatientId}";
        /// <summary>
        /// B35a2b（S14 Q596）：玩家已勾选“允许使用同伴的材料”且该入口此刻显示复选框——本人随身与当前地面仍缺的部分由合格同伴补足（只补缺口）。
        /// 不带时沿原本人／地面来源。
        /// </summary>
        public bool UseCompanions { get; set; }
        /// <summary>B35a2b（Q596）：玩家看到的同伴分配签名（<see cref="GameEngine.CompanionTakeKey"/>）；开工时重算不同整次拒“材料来源已变化，请重新确认。”。null 不比对。</summary>
        public string? SupplyKey { get; set; }
        /// <summary>
        /// 移动时确认开始地牢远征（R03 D3，B21）：在入口缓冲 01 第一次走向危险房间必须带它，移动开始时原子提交远征；其他移动忽略。
        /// </summary>
        public bool ConfirmExpedition { get; set; }
        /// <summary>配方材料槽里手工指定的批次，先于自动补齐使用。</summary>
        public List<int> PreferredInstanceIds { get; set; } = new List<int>();
        /// <summary>批量制作件数（v0.6 §03 同一预留批次结转余工作量）；建造与维护只能 1。</summary>
        public int BatchCount { get; set; } = 1;
        /// <summary>幂等请求号：同一请求重复提交只生效一次。</summary>
        public string? RequestId { get; set; }
        /// <summary>给同行者吃喝（B28，Q232）：非空时这次 Use 的效果落到目标本人，校验与文字走 FeedRequest 一路。</summary>
        public FeedRequest? Feeding { get; set; }
        /// <summary>B56（S10／S12 文首 B53a Q929）：饮水选的整数单位 N（每单位 100 毫升）；默认 1。非饮水的 Use 忽略。</summary>
        public int WaterUnits { get; set; } = 1;

        public static ActionRequest Travel(string locationId, bool confirmExpedition = false) => new ActionRequest { Type = ActionType.Travel, TargetId = locationId, ConfirmExpedition = confirmExpedition };
        public static ActionRequest Explore() => new ActionRequest { Type = ActionType.Explore };
        public static ActionRequest Clear() => new ActionRequest { Type = ActionType.Clear };
        /// <summary>遗迹勘整（Q55）：在当前地点做搜集训练。</summary>
        public static ActionRequest Survey() => new ActionRequest { Type = ActionType.Survey };
        public static ActionRequest Gather(string nodeId, int? toolInstanceId = null, bool bareHands = false) =>
            new ActionRequest { Type = ActionType.Gather, TargetId = nodeId, ToolInstanceId = toolInstanceId, BareHands = bareHands };
        /// <summary>
        /// B61a1（S05 D6、Q1054 A）：散水源（溪水、取水口、营门蓄水渠、蓄水池、营区净水配给处）取水／领取，装进这一件容器（水瓶、分量水壶或金属锅）。
        /// </summary>
        public static ActionRequest DrawWater(string nodeId, int containerInstanceId) =>
            new ActionRequest { Type = ActionType.Gather, TargetId = nodeId, ContainerInstanceId = containerInstanceId };
        /// <summary>B61a1：散水取水的目的容器实例；其他行动忽略。</summary>
        public int? ContainerInstanceId { get; set; }
        public static ActionRequest Craft(string recipeId, int? potInstanceId = null, IEnumerable<int>? preferredInstanceIds = null, int batchCount = 1) =>
            new ActionRequest
            {
                Type = ActionType.Craft, TargetId = recipeId, PotInstanceId = potInstanceId,
                PreferredInstanceIds = preferredInstanceIds == null ? new List<int>() : new List<int>(preferredInstanceIds),
                BatchCount = batchCount,
            };
        /// <summary>B61a2b（S10 B61a2 Q1107 B、Q1130 B、Q1137 A）：滤芯处理脏水——所选脏水来源容器、所选滤水器（只有一只合法空滤水器时可省）。</summary>
        public static ActionRequest FilterWater(int sourceContainerId, int? filterInstanceId = null, bool useCompanions = false, string? supplyKey = null)
        {
            var r = Craft(Survival.Core.Config.ConfigLoader.FilterRecipeId);
            r.ContainerInstanceId = sourceContainerId;
            r.ToolInstanceId = filterInstanceId;
            r.UseCompanions = useCompanions;
            r.SupplyKey = supplyKey;
            return r;
        }
        public static ActionRequest Wait(int minutes) => new ActionRequest { Type = ActionType.Wait, Minutes = minutes };
        public static ActionRequest Rest(int minutes) => new ActionRequest { Type = ActionType.Rest, Minutes = minutes };
        public static ActionRequest Sleep(int minutes) => new ActionRequest { Type = ActionType.Sleep, Minutes = minutes };
        public static ActionRequest UseInstance(int instanceId, int waterUnits = 1) => new ActionRequest { Type = ActionType.Use, InstanceId = instanceId, WaterUnits = waterUnits };
        public static ActionRequest UseItem(string itemId, int waterUnits = 1) => new ActionRequest { Type = ActionType.Use, TargetId = itemId, WaterUnits = waterUnits };
        /// <summary>给同行者吃喝一份（B28）：与主角食饮同一 5 分钟事务，开始时原子扣一份并给效果。</summary>
        public static ActionRequest FeedCompanion(FeedRequest f) => new ActionRequest { Type = ActionType.Use, Feeding = f, RequestId = f.RequestId };
        /// <summary>
        /// B65a（S12 Q1117 B、S07 D12）：主角战斗外给一名在场同行者用这一份药品／护理品——同一 5 分钟事务、用量与耗时沿自用，药效与冷却写给患者，医疗经验归主角。
        /// </summary>
        public static ActionRequest UseOn(int instanceId, string patientId) => new ActionRequest { Type = ActionType.Use, InstanceId = instanceId, PatientId = patientId };
        /// <summary>B65a（S12 Q1117 B）：给同行者用药的患者（同行者 actorId）；为空是主角自用。</summary>
        public string? PatientId { get; set; }
        /// <summary>饱饱吞噬融合指定的活性物质实例（R07 §4）。</summary>
        public static ActionRequest Fuse(int instanceId) => new ActionRequest { Type = ActionType.Fuse, InstanceId = instanceId };
        /// <summary>等待当前地点火堆里全部当前可加工内容完成（S11 §9）：时长由目标动态决定，按 wait 消耗。</summary>
        public static ActionRequest WaitCook(string? fireKey = null) => new ActionRequest { Type = ActionType.WaitCook, FireId = fireKey };
        /// <summary>B66（S11 D7）：「等这一项」——只等本火源上这一个加工进程（FacilityProcess.ProcessId）完成；同一类等待加工主行动。</summary>
        public static ActionRequest WaitCookOne(string? fireKey, string processId) =>
            new ActionRequest { Type = ActionType.WaitCook, FireId = fireKey, CookProcessId = processId };
        /// <summary>处理一具随身或当前地面的动物尸体（v0.5 §14）。</summary>
        public static ActionRequest Butcher(int carcassInstanceId) => new ActionRequest { Type = ActionType.Butcher, InstanceId = carcassInstanceId };

        public ActionRequest WithRequestId(string? id)
        {
            var c = (ActionRequest)MemberwiseClone();
            c.PreferredInstanceIds = new List<int>(PreferredInstanceIds);
            c.RequestId = id;
            return c;
        }
        /// <summary>点火；指定打火器实例时用它（随身或当前地面），否则自动选。</summary>
        public static ActionRequest Ignite(int? lighterInstanceId = null, string? fireKey = null) => new ActionRequest { Type = ActionType.Ignite, InstanceId = lighterInstanceId, FireId = fireKey };

        /// <summary>
        /// B57a（S09 文首 Q981）：点火、等待加工所针对的那一座火堆／柴炉（火堆键：首座为区 place，其余为火堆设施 ID）；null 为当前区第一座（旧调用）。
        /// 所选这一座失效时按真实原因拒绝，不改到同区另一座。
        /// </summary>
        public string? FireId { get; set; }

        /// <summary>B66（S11 D7）：单项等待所绑定的加工进程 ID；null 为设施级「等待加工」（等本火源全部既定合法目标）。</summary>
        public string? CookProcessId { get; set; }

        /// <summary>B57b（S09 文首 Q935、Q990）：开始／继续建造所针对的工地 ID；null 为旧开工请求（没有工地则拒绝“先放置工地并投齐材料。”）。</summary>
        public int? SiteId { get; set; }

        /// <summary>B57b：开始或继续建造这一处工地。</summary>
        public static ActionRequest BuildSite(string recipeId, int siteId) => new ActionRequest { Type = ActionType.Build, TargetId = recipeId, SiteId = siteId };
    }

    /// <summary>
    /// 给同行者吃喝的请求（开发计划 v0.9 B28，合同 feeding、carriedPotQ233）：一次一目标一份。出物人只能是主角或目标本人，不自动换人、不自动换批次。
    /// 选中的物品用 InstanceId（食物、水卡、水壶、锅内食物或锅内水）；锅水也可写 PotInstanceId + WaterItemId。
    /// </summary>
    public sealed class FeedRequest
    {
        /// <summary>吃喝的同行者 actorId。</summary>
        public string TargetActorId { get; set; } = "";
        /// <summary>出物人 actorId：主角 "p0" 或目标本人。</summary>
        public string SourceActorId { get; set; } = "";
        public int? InstanceId { get; set; }
        /// <summary>出物的随身锅；带 InstanceId 时重验内容确实在这口锅里。</summary>
        public int? PotInstanceId { get; set; }
        /// <summary>不带 InstanceId 时，从 PotInstanceId 这口锅里取这种水（dirty_water/clean_water）。</summary>
        public string? WaterItemId { get; set; }
        /// <summary>预览给出的 FeedSourceInfo.Stamp：带上时确认前重验 owner/份数/水量，有变化整条拒绝。null = 不比对。</summary>
        public string? ConfirmStamp { get; set; }
        /// <summary>幂等请求号：连点、读档只结算一次。</summary>
        public string? RequestId { get; set; }
        /// <summary>B56（S12 文首 B53a Q929）：饮水选的整数单位 N（每单位 100 毫升，与主角自饮同一选择量）；默认 1，食物忽略。</summary>
        public int WaterUnits { get; set; } = 1;

        internal string Key => $"{TargetActorId}|{SourceActorId}|{InstanceId}|{PotInstanceId}|{WaterItemId}|{ConfirmStamp}|{WaterUnits}";
    }

    public enum FeedSourceKind { Food, Water, Canteen, PotFood, PotWater }

    /// <summary>一个合法出物批次（FeedSources 的一行，也是预览的来源字段）。</summary>
    public sealed class FeedSourceInfo
    {
        public string SourceActorId { get; set; } = "";
        /// <summary>“你”或同行显示名。</summary>
        public string SourceName { get; set; } = "";
        public int InstanceId { get; set; }
        public string ItemId { get; set; } = "";
        /// <summary>物品或水种原名；水壶为壶内水种名。</summary>
        public string ItemName { get; set; } = "";
        public FeedSourceKind Kind { get; set; }
        /// <summary>出物的随身锅实例号；不在锅里为 null。</summary>
        public int? PotInstanceId { get; set; }
        /// <summary>可用份数：食物为堆叠数；水卡、锅水、水壶为 floor(合法未锁未预留水量／100) 的可饮份数（B56 Q929）。</summary>
        public int Portions { get; set; }
        /// <summary>每份毫升（水卡、锅水、水壶都按水种每份 100，B56 Q929）；食物为 0。</summary>
        public int PortionMl { get; set; }
        /// <summary>现有水量毫升（水卡为这一堆的总量，锅水为未预留水量，水壶为壶内水量）；食物为 0。</summary>
        public int LiquidMl { get; set; }
        /// <summary>保质截止世界分钟；无截止为 null。</summary>
        public int? ExpiresAt { get; set; }
        /// <summary>确认用快照：放进 FeedRequest.ConfirmStamp。</summary>
        public string Stamp { get; set; } = "";
    }

    /// <summary>合法目标（FeedTargets 的一行）。</summary>
    public sealed class FeedTargetInfo
    {
        public string ActorId { get; set; } = "";
        public string Name { get; set; } = "";
        public Stats Stats { get; set; } = new Stats();
    }

    /// <summary>给同行者吃喝的预览字段；耗时、确认文字、溢出在 ActionPreview 的 BaseMinutes/EstimatedMinutes/ConfirmText/Overflow。</summary>
    public sealed class FeedPreviewInfo
    {
        public string TargetActorId { get; set; } = "";
        public string TargetName { get; set; } = "";
        public FeedSourceInfo Source { get; set; } = new FeedSourceInfo();
        /// <summary>结算后的现有水量毫升（规则同 FeedSourceInfo.LiquidMl）；食物为 0。</summary>
        public int LiquidMlAfter { get; set; }
        public Stats TargetBefore { get; set; } = new Stats();
        /// <summary>确认那一刻效果给完（裁上限）后的目标状态。</summary>
        public Stats TargetAfterImmediate { get; set; } = new Stats();
        /// <summary>5 分钟走完后的目标状态（含自然消耗）。</summary>
        public Stats TargetAfter { get; set; } = new Stats();
        /// <summary>结果句里的{变化}：目标实际生效并裁上限后的变化与风险反馈。</summary>
        public string ChangeText { get; set; } = "";
        /// <summary>成功后的完整结果句。</summary>
        public string ResultText { get; set; } = "";
    }

    public enum InstantKind { Pickup, Drop, AddFuel, Extinguish, FillPot, PutInFire, PutFoodInPot, TakeOut, Reorder, LoadCharcoal, LoadPotRecipe, StoreCabinet, TakeCabinet, MoveToPot, FacilityTake, DryingDrop, SiteInvest, StationFuel, PourWater, UseTablet, CancelTablet }

    public sealed class InstantRequest
    {
        public InstantKind Kind { get; set; }
        /// <summary>来源实例：拾取/放下的物品、投料的木材（0 表示自动选）、装水的水卡、倒出的锅内水、放进或取出设施的锅与食材。</summary>
        public int InstanceId { get; set; }
        public int Count { get; set; } = 1;
        /// <summary>目标锅（装水、放食材）。</summary>
        public int? TargetInstanceId { get; set; }
        /// <summary>目标区域：carried 或当前地点 ID（倒出、取出、排序）。</summary>
        public string Zone { get; set; } = "";
        /// <summary>排序：被移动的卡片键与插入位置（在去掉该卡后的列表里的下标）。</summary>
        public string CardKey { get; set; } = "";
        /// <summary>B50b2（Q1200）：整组排序时本组全部卡片键（null＝单卡排序，用 <see cref="CardKey"/>）。</summary>
        public List<string>? CardKeys { get; set; }
        public int Index { get; set; }
        /// <summary>幂等请求号：同一请求重复提交只生效一次（拖拽与容器案 9）。</summary>
        public string? RequestId { get; set; }
        /// <summary>Q113 煅烧投料：玩家在浮窗里看到并确认的逐堆明细；带上时确认前重验，来源有任何变化整条拒绝。null = 内部/旧调用，按当时自动分配。</summary>
        public CharcoalPlan? CharcoalPlan { get; set; }
        /// <summary>B45（S14 Q557）：放进火堆时明确的加工位（0 起）。带上时只放这一位、最多 1 份／1 口锅，被占用整单拒绝；null = 整卡原规则（自动第一空位）。</summary>
        public int? Slot { get; set; }
        /// <summary>BM5b1（S14 Q601）：同火堆明确移入锅的目标加工位（0 起；锅所在那一位）。</summary>
        public int? TargetSlot { get; set; }
        /// <summary>BM5b1（S14 Q601）：提交时绑定的预期食材种类；源实例已变成别的物品（如生肉已烤成烤肉）整次拒绝。</summary>
        public string? ExpectItemId { get; set; }

        /// <summary>
        /// BM5b2（S06 Q606、S14 Q643）：按物品组自动配批——来源 owner（随身或当前地面）、物品与卡侧（CardSideOf：已鉴定／教学／地牢战利品等，普通为 null）
        /// 一起认定一组；提交时按同组实时实物最早有效到期在前重新配够 Count 份，全量与最终容量校验后一次原子执行，不足或放不下整次拒绝。
        /// 拾取／放下、锅食材与火堆加工位的投放都可带组（Group=true 时 InstanceId 只是提交时看到的组首，失效时同组其他合格批次接替）。
        /// </summary>
        public bool Group { get; set; }
        public string? GroupOwner { get; set; }
        public string? GroupItemId { get; set; }
        public string? GroupSide { get; set; }
        /// <summary>
        /// B57a（S09 文首 Q981）：投燃料、熄火、放进加工位、煅烧所针对的那一座火堆／柴炉（火堆键：首座为区 place，其余为火堆设施 ID）；null 为当前区第一座（旧调用）。
        /// 所选这一座失效时按真实原因拒绝，不改投同区另一座。
        /// </summary>
        public string? FireId { get; set; }
        /// <summary>B57b（S09 文首 Q935）：拖卡投料（InstantKind.SiteInvest）所针对的工地 ID。</summary>
        public int? SiteId { get; set; }
        /// <summary>
        /// B35a2a（S14 Q941 A）：添加燃料（InstantKind.StationFuel）打开数量窗时看到的合法来源余量快照；确认时余量不同整次拒「物品已变，请重选。」（不换源、不缩量）。
        /// null 为不带快照的调用。设施键放 CardKey、燃料物品放 ExpectItemId。
        /// </summary>
        public int? Expect { get; set; }
        /// <summary>
        /// B35a2b（S14 Q939 C、Q991 A、Q1016 A）：玩家已勾选“允许使用同伴的材料”——工地投料按钮可从合格同伴补（本人随身→当前地面→同伴最临期批次）；
        /// 火堆／柴炉锅食谱与煅烧按 Q596 只补缺口；手动放物允许所选来源组是合格同伴的随身。
        /// </summary>
        public bool UseCompanions { get; set; }
        /// <summary>B35a2b：玩家看到的同伴分配签名；确认时重算不同整次拒“材料来源已变化，请重新确认。”。null 不比对。</summary>
        public string? SupplyKey { get; set; }
        /// <summary>B61a2b 净水片：勾选的脏水容器实例（Q1136）。</summary>
        public List<int> ContainerIds { get; set; } = new List<int>();
        /// <summary>
        /// B50b1（S06 Q757「具体单件草稿绑定稳定ID……计划失效“物品已变，请重选。”」）：柜子组级存取时玩家看到的独立件计划快照（<see cref="CabinetPlanView.Stamp"/>）；
        /// 提交重算不同整次拒绝。null 不比对（按份物沿 Q606 实时重配）。
        /// </summary>
        public string? PlanStamp { get; set; }

        /// <summary>B57b（S09 Q935、Q987）：材料卡拖到灰工地卡投 count 份（只取这一张卡；可堆叠卡另经 AsGroup 按同组配批）。</summary>
        public static InstantRequest SiteInvest(int headInstanceId, int siteId, int count) =>
            new InstantRequest { Kind = InstantKind.SiteInvest, InstanceId = headInstanceId, SiteId = siteId, Count = count };

        /// <summary>
        /// B35a2a（S14 Q799／Q941 A）：向当前区设施键 key 的这座设施添加 count 份燃料 itemId。instanceId＝0 为按钮路径（随身→当前地面合法来源），
        /// 非 0 为拖卡路径（只取这张卡）；expect 为打开数量窗时的合法余量快照（变了整次拒「物品已变，请重选。」）。
        /// </summary>
        public static InstantRequest StationFuel(string key, string itemId, int count, int instanceId = 0, int? expect = null) =>
            new InstantRequest { Kind = InstantKind.StationFuel, CardKey = key, ExpectItemId = itemId, Count = count, InstanceId = instanceId, Expect = expect };

        /// <summary>B57a：同一请求改投指定火堆（火堆键）。</summary>
        public InstantRequest AtFire(string? fireKey) { FireId = fireKey; return this; }

        /// <summary>BM5b2（Q606）：同组自动配批的拾取（地面 → 随身）。</summary>
        public static InstantRequest PickupGroup(string owner, string itemId, string? side, int count, int headInstanceId = 0) =>
            new InstantRequest { Kind = InstantKind.Pickup, InstanceId = headInstanceId, Count = count, Group = true, GroupOwner = owner, GroupItemId = itemId, GroupSide = side };
        /// <summary>BM5b2（Q606）：同组自动配批的放下（随身 → 当前地面）。</summary>
        public static InstantRequest DropGroup(string owner, string itemId, string? side, int count, int headInstanceId = 0) =>
            new InstantRequest { Kind = InstantKind.Drop, InstanceId = headInstanceId, Count = count, Group = true, GroupOwner = owner, GroupItemId = itemId, GroupSide = side };

        public static InstantRequest Pickup(int instanceId, int count) => new InstantRequest { Kind = InstantKind.Pickup, InstanceId = instanceId, Count = count };
        public static InstantRequest Drop(int instanceId, int count) => new InstantRequest { Kind = InstantKind.Drop, InstanceId = instanceId, Count = count };
        public static InstantRequest AddFuel(int count = 1, int woodInstanceId = 0) => new InstantRequest { Kind = InstantKind.AddFuel, Count = count, InstanceId = woodInstanceId };
        public static InstantRequest Extinguish() => new InstantRequest { Kind = InstantKind.Extinguish };
        public static InstantRequest FillPot(int waterInstanceId, int potInstanceId, int count = 1) =>
            new InstantRequest { Kind = InstantKind.FillPot, InstanceId = waterInstanceId, TargetInstanceId = potInstanceId, Count = count };
        /// <summary>锅或直烤食材放进当前火堆的空加工位（食材每份占一位）。</summary>
        public static InstantRequest PutInFire(int instanceId, int count = 1) => new InstantRequest { Kind = InstantKind.PutInFire, InstanceId = instanceId, Count = count };
        /// <summary>B45（Q557）：放进当前火堆指定加工位（0 起），数量必须是 1。</summary>
        public static InstantRequest PutInFireSlot(int instanceId, int slot, int count = 1) => new InstantRequest { Kind = InstantKind.PutInFire, InstanceId = instanceId, Count = count, Slot = slot };
        /// <summary>食材放进指定锅的食材区。</summary>
        public static InstantRequest PutFoodInPot(int foodInstanceId, int potInstanceId, int count = 1) =>
            new InstantRequest { Kind = InstantKind.PutFoodInPot, InstanceId = foodInstanceId, TargetInstanceId = potInstanceId, Count = count };
        /// <summary>
        /// BM5b1（S14 Q601）：同一火堆加工位{fromSlot}里的这一份食材原子移入加工位{toSlot}里的锅（0 分钟，等价“取到当前地面再放入该锅”）。
        /// 绑定源实例／源位／预期种类与目标锅实例／目标位，任一失效整次拒绝。
        /// </summary>
        public static InstantRequest MoveToPot(int foodInstanceId, int fromSlot, string expectItemId, int potInstanceId, int toSlot) =>
            new InstantRequest { Kind = InstantKind.MoveToPot, InstanceId = foodInstanceId, Slot = fromSlot, ExpectItemId = expectItemId, TargetInstanceId = potInstanceId, TargetSlot = toSlot };
        /// <summary>从火堆取下锅（整锅）或取出火堆/锅里的一份食材，到随身或当前地面。</summary>
        public static InstantRequest TakeOut(int instanceId, string zone) => new InstantRequest { Kind = InstantKind.TakeOut, InstanceId = instanceId, Zone = zone };
        /// <summary>Q111 火堆煅烧木炭：从随身与当前地面未预留的木材凑足一批（4份）原子放进当前火堆一个空加工位；0 世界分钟。</summary>
        /// <summary>Q113：plan 为浮窗展示的明细（<see cref="CharcoalLoadInfo.Plan"/>），确认时内核逐堆重验。</summary>
        public static InstantRequest LoadCharcoal(CharcoalPlan? plan = null) =>
            new InstantRequest { Kind = InstantKind.LoadCharcoal, CharcoalPlan = plan?.Clone() };
        /// <summary>B61a2a（S10 Q1109／Q1142）：从瓶、壶或锅 src 倒 ml 毫升进另一件容器 dst（0 分钟）；ml＝0 按提交时最大可转量（拖放）。</summary>
        public static InstantRequest PourWater(int srcInstanceId, int dstInstanceId, int ml) =>
            new InstantRequest { Kind = InstantKind.PourWater, InstanceId = srcInstanceId, TargetInstanceId = dstInstanceId, Count = ml };
        /// <summary>B61a2b（S10 Q1136／Q1127）：手工制作「净水片处理脏水」——对勾选的这些容器用 1 片净水片（0 分钟），容器随后各自计 20 世界分钟。</summary>
        public static InstantRequest UseTablet(IEnumerable<int> containerIds, bool useCompanions = false, string? supplyKey = null) =>
            new InstantRequest { Kind = InstantKind.UseTablet, ContainerIds = containerIds.ToList(), UseCompanions = useCompanions, SupplyKey = supplyKey };
        /// <summary>B61a2b（S10 Q1127）：从处理中容器的详情取消它所在的整批净水片处理（净水片不退）。</summary>
        public static InstantRequest CancelTablet(int containerInstanceId) =>
            new InstantRequest { Kind = InstantKind.CancelTablet, InstanceId = containerInstanceId };
        /// <summary>B16 复合锅食谱：在当前火堆里的锅中投料开做（ProcessId 为锅食谱进程，如 pot_hardtack；TargetInstanceId 为锅）。</summary>
        public static InstantRequest LoadPotRecipe(string processId, int potInstanceId) =>
            new InstantRequest { Kind = InstantKind.LoadPotRecipe, CardKey = processId, TargetInstanceId = potInstanceId };
        /// <summary>B17 安全屋柜子：随身/屋内地面 → 柜子（0 分钟）。</summary>
        public static InstantRequest StoreCabinet(int instanceId, int count = 1) => new InstantRequest { Kind = InstantKind.StoreCabinet, InstanceId = instanceId, Count = count };
        /// <summary>B17 安全屋柜子：柜子 → 随身（zone 为空或 carried）或屋内地面（zone = 屋内地面 owner）。</summary>
        public static InstantRequest TakeCabinet(int instanceId, int count = 1, string? zone = null) =>
            new InstantRequest { Kind = InstantKind.TakeCabinet, InstanceId = instanceId, Count = count, Zone = zone ?? "" };
        /// <summary>B50b1（S06 Q670、Q757）：随身／屋内地面某组（owner＋物品＋柜子归组卡侧）取前 count 份／件放进柜子；stamp 为独立件计划快照。</summary>
        public static InstantRequest StoreCabinetGroup(string owner, string itemId, string? side, int count, string? stamp = null) =>
            new InstantRequest { Kind = InstantKind.StoreCabinet, Count = count, Group = true, GroupOwner = owner, GroupItemId = itemId, GroupSide = side, PlanStamp = stamp };
        /// <summary>B50b1（S06 Q670、Q757、Q1195）：柜内某组取前 count 份／件到随身（zone 空或 carried）或屋内地面（zone＝屋内地面 owner）。</summary>
        public static InstantRequest TakeCabinetGroup(string owner, string itemId, string? side, int count, string? zone, string? stamp = null) =>
            new InstantRequest { Kind = InstantKind.TakeCabinet, Count = count, Zone = zone ?? "", Group = true, GroupOwner = owner, GroupItemId = itemId, GroupSide = side, PlanStamp = stamp };
        /// <summary>
        /// B51c2b（S11 §Q870 B、§Q925 B）：从晾制位／陶窑净水台批内取出这一张设施物品卡的 count 份到随身或当前地面（卡片箭头、数量取出、拖出同一事务）。
        /// stamp 为按下／打开数量窗时的 <see cref="GameEngine.FacilityItemStamp"/>（设施位／批与卡实例），放在 CardKey。
        /// </summary>
        public static InstantRequest FacilityTake(int instanceId, int count, string zone, string stamp) =>
            new InstantRequest { Kind = InstantKind.FacilityTake, InstanceId = instanceId, Count = count, Zone = zone, CardKey = stamp };
        /// <summary>
        /// B59a（S11 §Q1029、§Q1033 A）：材料卡拖到当前区晾制位 slot 即投 count 份（只用手中这一堆；可堆叠卡另挂同组）。recipeId 为解析落点时这一位接收的配方，放在 CardKey。
        /// </summary>
        public static InstantRequest DryingDrop(int headInstanceId, int slot, string recipeId, int count) =>
            new InstantRequest { Kind = InstantKind.DryingDrop, InstanceId = headInstanceId, Slot = slot, CardKey = recipeId, Count = count };
        public static InstantRequest Reorder(string zone, string cardKey, int index) =>
            new InstantRequest { Kind = InstantKind.Reorder, Zone = zone, CardKey = cardKey, Index = index };
        /// <summary>
        /// B50b2（S14 Q1200 A）：地面收叠牌组整组改手排位置——keys 为本组全部卡片键，index 为去掉这些键后的列表里的插入下标（<see cref="GameEngine.DeckDropIndex"/>）。
        /// </summary>
        public static InstantRequest ReorderDeck(string zone, IEnumerable<string> keys, int index) =>
            new InstantRequest { Kind = InstantKind.Reorder, Zone = zone, CardKey = keys.FirstOrDefault() ?? "", CardKeys = keys.ToList(), Index = index };

        public InstantRequest WithRequestId(string? id)
        {
            RequestId = id;
            return this;
        }
    }

    public sealed class ActionResult
    {
        public bool Ok { get; set; }
        public string Reason { get; set; } = "";
        /// <summary>超重拾取时可取的最大数量。</summary>
        public int? MaxCount { get; set; }
        public int? ActionId { get; set; }
        /// <summary>同一 requestId 重复到达：返回成功但不再改状态（v0.7 第 4.3 节“重复请求不重复点火”）。</summary>
        public bool Duplicate { get; set; }
        /// <summary>退出请求（RequestExit）：单段事务已开始结算，本段完成后才结束（不退还、不撤销）。</summary>
        public bool Deferred { get; set; }
        /// <summary>B41c2（S01 Q514、Q523）：这次真实「继续行动」或例外拾取复核后，锁定行动因永久失效已按原取消规则自动中止。</summary>
        public bool Aborted { get; set; }

        public static ActionResult Success(int? actionId = null) => new ActionResult { Ok = true, ActionId = actionId };
        public static ActionResult Repeated() => new ActionResult { Ok = true, Duplicate = true };
        public static ActionResult Fail(string reason, int? max = null) => new ActionResult { Ok = false, Reason = reason, MaxCount = max };
    }

    /// <summary>Dialogue：有未读对话，本段没有开始（不 tick、不改行动），读完后从这里继续（S01 §8）。</summary>
    public enum SegmentStatus { Idle, Running, Completed, Paused, Aborted, Dead, Dialogue }

    public sealed class SegmentResult
    {
        public SegmentStatus Status { get; set; }
        public SegmentResult(SegmentStatus status) { Status = status; }
    }

    public sealed class OutputLine
    {
        public string ItemId { get; set; } = "";
        public string Name { get; set; } = "";
        public int Count { get; set; }
        /// <summary>B61a2b 试玩修复 3：整行改写（净水片原位变净水、滤芯存入滤水器）；有值时显示它，不写「{名}×{数}」与落点。</summary>
        public string? Text { get; set; }
    }

    /// <summary>掉落表的一行：物品（null 为未获得）与概率百分比。</summary>
    public sealed class LootOddsLine
    {
        public string? ItemId { get; set; }
        public string Name { get; set; } = "";
        public int Percent { get; set; }
    }

    /// <summary>行动预览：内核的只读估算，供界面在确认前展示。</summary>
    public sealed class ActionPreview
    {
        public bool Ok { get; set; }
        public string Reason { get; set; } = "";
        public string Label { get; set; } = "";
        public string ConfirmText { get; set; } = "";
        public ActionType Type { get; set; }
        public bool AsSubAction { get; set; }
        /// <summary>B41c2（S01 Q516、逐字稿 Q517）：按此刻条件真实开工会被认定为开工 5 分钟、不可中途退出（只读，不建标记）。</summary>
        public bool NoExit { get; set; }

        public int BaseMinutes { get; set; }
        /// <summary>需求工作量：基础分钟×装备与熟练节点倍率（Q61 开工快照，S01 倍率 M 之前）；非工作行动等于 BaseMinutes。</summary>
        public double WorkMinutes { get; set; }
        /// <summary>Q61：开工时可用的同类余量与完成后的新余量（基础工作分钟；非工作行动为 0/null）。</summary>
        public double CarryBefore { get; set; }
        public double? CarryAfter { get; set; }
        /// <summary>完成后获得的经验，如“制造+3”；没有为空。</summary>
        public List<string> XpGains { get; set; } = new List<string>();
        public int EstimatedMinutes { get; set; }
        public int StartMinute { get; set; }
        public int EstimatedEndMinute { get; set; }
        public bool IsWork { get; set; }
        public double FactorAtStart { get; set; } = 1;
        public List<string> FactorReasons { get; set; } = new List<string>();

        public List<OutputLine> Outputs { get; set; } = new List<OutputLine>();
        /// <summary>B61a1（S05 D6、Q1057 A 暂用）：散水取水的预估行「装入{容器名}：预计{毫升}毫升」；不是散水取水或不能开始为 null。</summary>
        public string? WaterFillLine { get; set; }
        /// <summary>
        /// B69b（S05 D37、02 Q1083 A）：「本次消耗{d}%」——能开工的有限资源采集／搜集／取水按开工计划份数（实际工具、技能、库存与所选容器）算；
        /// 无限水源、唯一领取、不能开工或缺完整选择（散水源未选容器）为 null。只在右栏预估与开始浮窗显示，卡面不显示。
        /// </summary>
        public string? ConsumeText { get; set; }
        /// <summary>B69b：<see cref="ConsumeText"/> 的数值部分「{d}%」（右栏左列「本次消耗」、右列这一段）；无为 null。</summary>
        public string? ConsumePercent { get; set; }
        /// <summary>
        /// B61a1 修复：散水取水装进随身容器时，装入预计整百毫升（Q1056 A）后的随身重量（克），右栏「负重」行沿原「{公斤}公斤」写法显示；
        /// 地面容器、不是散水取水或不能开始为 null（地面容器沿原「采集后不自动增加」）。
        /// </summary>
        public int? CarriedGramsAfter { get; set; }
        public string OutputPlace { get; set; } = "";
        public string? ToolName { get; set; }
        /// <summary>B13a2（Q137）：本次实际使用的工具物品 ID（界面据此列出“改用其他合格工具”）。</summary>
        public string? ToolItemId { get; set; }
        /// <summary>工具是玩家拖入指定的那一把（不自动换）。</summary>
        public bool ToolExplicit { get; set; }
        /// <summary>Q121：本行有合格工具可选——界面给“改用徒手/用随身工具”切换（徒手始终可用）。</summary>
        public bool ToolChoice { get; set; }
        /// <summary>本次预估是明确徒手（不自动候选工具）。</summary>
        public bool BareHands { get; set; }
        public double? ToolDurabilityBefore { get; set; }
        public double? ToolDurabilityAfter { get; set; }
        public double? ToolMaxDurability { get; set; }
        /// <summary>
        /// B51c1（S08／R02 B51 Q772，Q875 A 暂用）：本单生产工具按本单用量完成后归 0（开工前正耐久、预估后值 0）；只在完成计划可信时为真（后值未预估不接损坏后缀）。
        /// </summary>
        public bool ToolBreaksAfterOrder { get; set; }
        public double HazardProbability { get; set; }
        public double HazardHealthLoss { get; set; }
        public string HazardLabel { get; set; } = "";

        public Stats StatsBefore { get; set; } = new Stats();
        public Stats StatsAfter { get; set; } = new Stats();
        public bool WouldDie { get; set; }
        /// <summary>
        /// 期间设施变化（设施与烹饪案第 8 节）：从副本模拟得到，例如“生块根#21烤成烤熟块根”“临时营地火堆燃料55→25分钟”。
        /// 只是对当前状态的预测；角色身体只按本行动结算。
        /// </summary>
        public List<string> FacilityChanges { get; set; } = new List<string>();
        public List<StatId> AlertsExpected { get; set; } = new List<StatId>();
        public List<string> Notes { get; set; } = new List<string>();
        /// <summary>
        /// 全部提示摊平的一列（就近浮窗、制作／休息摘要等紧凑位置读它）：计划提示、计划求不出完成、身体截止与风险、各人风险、阈值提醒、尸变风险、概率限定。
        /// 右栏完整预估改按下面分类字段分区显示（B47a3）。
        /// </summary>
        public List<string> Warnings { get; set; } = new List<string>();

        // ───── B47a3（R09 Q682—Q687）：身体预估截断与完成计划分区 ─────
        /// <summary>完成计划区的提示：教学首战预告、工作倍率变化及其时刻、点火燃尽等（不含身体与生死风险）。</summary>
        public List<string> PlanWarnings { get; set; } = new List<string>();
        /// <summary>B69a2（S02 §D4、Q1242 C）：完成计划区里「预计{时刻}起…工作倍率变为×…」提醒的条数（入夜、低体力或合并都算）。</summary>
        public int FactorChanges { get; set; }
        /// <summary>B69a2（S02 §D4、Q1077 A）：完成计划区有首战预告（「第一次到达{地点}会遇到一只{敌人}（首战）」）。</summary>
        public bool FirstBattle { get; set; }
        /// <summary>身体区：截止范围内的阈值提醒句（“途中{属性}将越过提醒阈值，行动会暂停”）。</summary>
        public List<string> BodyAlerts { get; set; } = new List<string>();
        /// <summary>有身体危险时：从现在起到共同截止段末的分钟（身体值 StatsAfter 取该时刻）；无危险为 null（原完整预估）。</summary>
        public int? BodyCutoffMinutes { get; set; }
        /// <summary>共同截止段内健康取决于致死判定结果的人物（健康后值写“未预估”）。</summary>
        public HashSet<string> HealthUnknown { get; set; } = new HashSet<string>();
        /// <summary>共同截止段内各人的 Q675 风险句（按同行顺序）。</summary>
        public List<string> BodyRisks { get; set; } = new List<string>();
        /// <summary>晚于共同截止的各人首个风险（“各人风险”组）。</summary>
        public List<string> LaterRisks { get; set; } = new List<string>();
        /// <summary>有抵抗风险时附一次的单次抵抗含义说明；没有为 null。</summary>
        public string? ResistanceNote { get; set; }
        /// <summary>Q684：按本人已知状态推到计划结束、病毒预计到尸变上限的人物风险句。</summary>
        public List<string> VirusRisks { get; set; } = new List<string>();
        /// <summary>Q687：尚未濒死者仅概率伤可能归零、不截断时附的限定句；不适用为 null。</summary>
        public string? ProbabilityNote { get; set; }
        /// <summary>Q682：按当前条件求不出可信完成（中止、暂停无法继续、算不完）；耗时与完成时刻写“未预估”。</summary>
        public bool PlanFailed { get; set; }
        /// <summary>求不出完成的已有真实原因；没有为 null。</summary>
        public string? PlanFailReason { get; set; }
        /// <summary>B51c1（Q775、Q873 A 暂用）：由 PlanFailReason 派生的括号短原因（续做原因去句末标点；中止日志取「原因：」后正文）；没有为 null。</summary>
        public string? PlanFailShort { get; set; }
        /// <summary>身体预估在危险段截断（右栏分“预估至危险段”与“完成计划”两区）。</summary>
        public bool BodyCut => BodyCutoffMinutes.HasValue;

        /// <summary>清理与探索：本地掉落表（含未获得物资），只列可能结果，不泄露本次抽签。</summary>
        public List<LootOddsLine> LootOdds { get; set; } = new List<LootOddsLine>();
        /// <summary>清理：开始前的次数、上限与距下一次恢复的世界分钟（已满为 null）。</summary>
        public int? ClearCharges { get; set; }
        public int? ClearCap { get; set; }
        public int? NextRefillMinutes { get; set; }

        // ───── 点火（基础UI修订 v0.7 第 4.1 节：拖拽悬停与工具菜单的结构化预测） ─────
        /// <summary>点火前火堆燃料（分钟）。</summary>
        public int? FuelBefore { get; set; }
        /// <summary>开始点火后（含自动投木）的燃料。</summary>
        public int? FuelAfterStart { get; set; }
        /// <summary>点火完成时的燃料。</summary>
        public int? FuelAtEnd { get; set; }
        /// <summary>燃料为 0 时自动投入 1 份木材。</summary>
        public bool AutoWood { get; set; }
        /// <summary>自动投入的那一堆木材实例。</summary>
        public int? AutoWoodInstanceId { get; set; }
        /// <summary>点火完成即燃尽熄灭（例如只剩 5 分钟燃料）。</summary>
        public bool DiesOutAtEnd { get; set; }
        /// <summary>点火绑定的打火器实例与所在（随身 / 当前地面）。</summary>
        public int? LighterInstanceId { get; set; }
        public string LighterPlace { get; set; } = "";

        // ───── 自用（v0.7 第 7 节：按钮附近写明效果与溢出） ─────
        /// <summary>即时效果结算后、5 分钟自然消耗之前的属性。</summary>
        public Stats? StatsAfterImmediate { get; set; }
        /// <summary>临近上限的溢出，如“饱食溢出12”。</summary>
        public List<string> Overflow { get; set; } = new List<string>();
        /// <summary>给同行者吃喝（B28）的结构化预览；其他行动与不能开始时为 null。Overflow 此时按目标本人算。</summary>
        public FeedPreviewInfo? Feed { get; set; }
        /// <summary>B56 自选饮水（主角自饮）：所选毫升、理论补水、耗时三行；不是饮水或不能开始时为 null。</summary>
        public DrinkPreviewInfo? Drink { get; set; }
        /// <summary>“接近上限：饱食溢出12，溢出部分浪费。”；没有溢出为 null。</summary>
        public string? OverflowText => Overflow.Count > 0 ? $"接近上限：{string.Join("，", Overflow)}，溢出部分浪费。" : null;
    }

    /// <summary>点火工具菜单的一行（v0.7 第 4.2 节）：随身与当前地面的每把打火器，含可用/不可用原因。</summary>
    public sealed class IgniteToolOption
    {
        public int InstanceId { get; set; }
        public string ItemId { get; set; } = "";
        /// <summary>“打火器”（B32a Q349：不带物品内部编号，同名靠来源与耐久区分）。</summary>
        public string Name { get; set; } = "";
        /// <summary>“随身”或“当前地面”。</summary>
        public string Source { get; set; } = "";
        public bool Usable { get; set; }
        /// <summary>不可用原因（内核点火校验原文）；可用为 null。</summary>
        public string? Reason { get; set; }
        public double? Durability { get; set; }
        public double? MaxDurability { get; set; }
    }

    /// <summary>取出设施或锅里的物品会清零的加工（v0.7 第 3.3 节：操作条提前显示后果）。</summary>
    public sealed class TakeOutConsequence
    {
        /// <summary>会清零的加工，如“生块根#21水煮受热10分钟”。</summary>
        public List<string> Resets { get; set; } = new List<string>();
        /// <summary>受烹饪保护且已过原保质期、取出后会立即腐败的食材（Q16）。</summary>
        public List<string> Spoils { get; set; } = new List<string>();
        /// <summary>取到随身后的随身根卡数（S06 §8）。</summary>
        public int RootCardsAfter { get; set; }
        /// <summary>该物品连同内容的克重。</summary>
        public int Grams { get; set; }
        /// <summary>拾取到随身后的随身总重（克）。</summary>
        public int CarriedGramsAfter { get; set; }
        /// <summary>“取出后生块根#21水煮受热10分钟清零”或“当前没有已受热的加工进度”。</summary>
        public string Text { get; set; } = "";
    }

    /// <summary>当前状态异常（v0.7 第 6.1 节人物页与左栏共用一个数据源）。</summary>
    public sealed class ActiveCondition
    {
        /// <summary>diarrhea / bandageCooldown。</summary>
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int RemainingMinutes { get; set; }
        public string Effect { get; set; } = "";
        /// <summary>是否属于不利状态（界面用警示色）。</summary>
        public bool Harmful { get; set; }
    }

    /// <summary>同一位置同一物品的一个真实批次（Q24，GameEngine.BatchesOf）：到期 + 来源 + 预留状态相同的若干堆。</summary>
    public sealed class ItemBatch
    {
        public string Key { get; set; } = "";
        public string ItemId { get; set; } = "";
        public string Owner { get; set; } = "";
        public int? ExpiresAt { get; set; }
        public string? GrantEventId { get; set; }
        public bool Reserved { get; set; }
        public bool Spoiled { get; set; }
        public int Count { get; set; }
        public List<ItemInstance> Stacks { get; set; } = new List<ItemInstance>();
        /// <summary>未预留、未腐败：可食用与转移的合法批次。</summary>
        public bool Usable => !Reserved && !Spoiled;
    }
}
