using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B57b：一处持续工地的一项材料（工地页材料行与灰卡悬停“{材料名} {已投}/{需求}”）。</summary>
    public sealed class SiteMaterialView
    {
        public string ItemId { get; set; } = "";
        public string Name { get; set; } = "";
        public int Invested { get; set; }
        public int Need { get; set; }
        public bool Full => Invested >= Need;
        public int Shortfall => Math.Max(0, Need - Invested);
        /// <summary>Q935／Q982 逐字“{材料名} {已投}/{需求}”。</summary>
        public string Line => GameEngine.SiteMaterialLine(Name, Invested, Need);
    }

    /// <summary>B57b：一处持续工地的只读视图（灰工地卡、工地页、右栏、候选列表共用同一工程状态，Q935-10）。</summary>
    public sealed class SiteView
    {
        public int Id { get; set; }
        /// <summary>工地所在区（外部区为地点 ID，屋内为屋内地面 owner）。</summary>
        public string Place { get; set; } = "";
        public string RecipeId { get; set; } = "";
        /// <summary>配方名（建遮蔽棚……；Q980 失败句“{配方名}未完成：…”用）。</summary>
        public string RecipeName { get; set; } = "";
        /// <summary>Q1012 设施名（灰卡卡名）。</summary>
        public string Name { get; set; } = "";
        /// <summary>Q983 工地页标题“{设施名}工地”。</summary>
        public string Title { get; set; } = "";
        /// <summary>本人主施工绑定这处工地且未退出（自动暂停也算，Q985）。</summary>
        public bool Working { get; set; }
        /// <summary>角标“未完工”／“施工中”。</summary>
        public string Badge { get; set; } = "";
        /// <summary>累计进度 0—1（已做基础工作量÷配方基础工作量）。</summary>
        public double Fraction { get; set; }
        /// <summary>Q982：向下取整的百分数。</summary>
        public int Percent { get; set; }
        /// <summary>Q982 副标“进度{n}%”。</summary>
        public string ProgressText { get; set; } = "";
        public List<SiteMaterialView> Materials { get; set; } = new List<SiteMaterialView>();
        /// <summary>全部材料已投齐。</summary>
        public bool Complete => Materials.All(m => m.Full);
        /// <summary>已有累计施工进度（按钮写“继续建造”）。</summary>
        public bool Started { get; set; }
    }

    /// <summary>
    /// B57b 持续工地与分次投料建造（S09 文首 2026-11-17 Q935 B 新设计、2026-11-18 Q980／Q982—Q990、2026-11-19 Q1012—Q1015；
    /// 合同 assets/20261117/b35a1-secondary-q932-q937-construction.json construction／copy、assets/20261118/b57-q980-q981-construction-multiple-fires.json、
    /// assets/20261118/b57-q982-q990-construction-ui.json、assets/20261119/b57-q1012-q1015-construction-names-entry-copy.json）：
    /// <list type="bullet">
    /// <item>14 条现场建造配方一律先在当前区“放置工地”（0 材料、0 分钟、0 AP、无经验），工地有稳定 ID、配方、所在区、实际已投材料（owner site:）与已做基础工作量，随存档保存。</item>
    /// <item>投料 0 分钟：按配方缺口封顶，只取随身与当前地面（同伴补料归 B35a2b），超出缺口整笔拒“最多可投{n}份。”、已投齐“已满”，工地不在当前区“设施不存在”。</item>
    /// <item>齐料后玩家点“开始建造／继续建造”才建立单人建造主行动（<see cref="ActionRequest.BuildSite"/>），按原速度推进并逐段写回工地进度；中断只停工，工地、材料、进度保留且不出提示（Q984）。</item>
    /// <item>完工终验通过才一次核销本工地材料、生成设施、发原经验并移除工地；开工／完工校验失败保留工地，写“{配方名}未完成：{实际原因}。无经验。”（Q980）。</item>
    /// <item>拆除 0 分钟：本工地实际已投材料全部退至工地所在区地面并移除工地（空工地只移除）。</item>
    /// <item>每区每类原唯一限额由工地与已建成共同占用（野外火堆按 Q981 不限）；同类工地已存在写“这里已有{设施名}工地。”（Q1015①）。</item>
    /// </list>
    /// </summary>
    public sealed partial class GameEngine
    {
        // ───────────── 逐字稿（合同原句） ─────────────

        /// <summary>b35a1-secondary copy.place／b57-q1012 snippets.placeSite。</summary>
        public const string SitePlaceLabel = "放置工地";
        /// <summary>copy.input。</summary>
        public const string SiteInvestLabel = "投入材料";
        /// <summary>copy.start／copy.resume。</summary>
        public const string SiteStartLabel = "开始建造";
        public const string SiteResumeLabel = "继续建造";
        /// <summary>copy.demolish。</summary>
        public const string SiteDemolishLabel = "拆除设施";
        /// <summary>construction.stageLabels（未完工／施工中）。</summary>
        public const string SiteIdleBadge = "未完工";
        public const string SiteWorkingBadge = "施工中";
        /// <summary>b57-q1012 snippets.full／materialDisabledReasons.full。</summary>
        public const string SiteFullText = "已满";
        /// <summary>b57-q1012 snippets.missingOrOutOfZone。</summary>
        public const string SiteMissingText = "设施不存在";
        /// <summary>b57-q982 materialDisabledReasons.busy。</summary>
        public const string SiteBusyText = "行动进行中，暂不能整理物品";
        /// <summary>b57-q982 missingProjectReason（Q990）。</summary>
        public const string SiteNeedSiteText = "先放置工地并投齐材料。";

        /// <summary>copy.quantityTitle“投入材料 · {物名}”。</summary>
        public static string SiteInvestTitle(string itemName) => $"投入材料 · {itemName}";
        /// <summary>copy.quantityConfirm“确认{数量}”。</summary>
        public static string SiteInvestConfirm(int n) => $"确认{n}";
        /// <summary>copy.placed“已放置{设施名}工地。”。</summary>
        public static string SitePlacedText(string facility) => $"已放置{facility}工地。";
        /// <summary>copy.invested“已投入{物品清单}。”。</summary>
        public static string SiteInvestedText(string list) => $"已投入{list}。";
        /// <summary>copy.demolishedWithMaterials“已拆除{设施名}，材料退至{地点}地面：{物品清单}。”。</summary>
        public static string SiteDemolishedText(string facility, string place, string list) => $"已拆除{facility}，材料退至{place}地面：{list}。";
        /// <summary>copy.demolishedEmpty“已拆除{设施名}。”。</summary>
        public static string SiteDemolishedEmptyText(string facility) => $"已拆除{facility}。";
        /// <summary>b57-q982 card.progress“进度{n}%”。</summary>
        public static string SiteProgressText(int percent) => $"进度{percent}%";
        /// <summary>b57-q982 card.material“{材料名} {已投}/{需求}”。</summary>
        public static string SiteMaterialLine(string name, int invested, int need) => $"{name} {invested}/{need}";
        /// <summary>b57-q982 navigation.title／b57-q1012 snippets.siteTitle“{设施名}工地”。</summary>
        public static string SiteTitle(string facility) => $"{facility}工地";
        /// <summary>b57-q1012 snippets.duplicateSite“这里已有{设施名}工地。”。</summary>
        public static string SiteDuplicateText(string facility) => $"这里已有{facility}工地。";
        /// <summary>b57-q1012 snippets.tooMany“最多可投{n}份。”。</summary>
        public static string SiteTooManyText(int n) => $"最多可投{n}份。";
        /// <summary>b57-q982 materialDisabledReasons.noSource“没有可用的{物名}”。</summary>
        public static string SiteNoSourceText(string itemName) => $"没有可用的{itemName}";
        /// <summary>b57-q980 failedConstruction.failureText“{配方名}未完成：{实际原因}。无经验。”（原因末尾的句号去掉，免得两个句号）。</summary>
        public static string SiteFailText(string recipeName, string reason) => $"{recipeName}未完成：{reason.TrimEnd('。', '；')}。无经验。";

        /// <summary>
        /// Q1012（b57-q1012 buildingDisplayNames）：14 条建造配方的设施名（灰卡卡名、工地页“{设施名}工地”、放置／拆除句）。
        /// 野外与屋内火堆都写“火堆”，屋内床垫写“床垫”。
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> SiteFacilityNames = new Dictionary<string, string>
        {
            ["shelter"] = "遮蔽棚", ["bed"] = "床垫", ["build_workbench"] = "工作台", ["build_forge"] = "锻炉", ["build_sewing"] = "缝纫台",
            ["build_medical"] = "医疗台", ["build_armory"] = "军械台", ["safehouse_base"] = "安全屋", ["safehouse_bed"] = "床垫",
            ["safehouse_fire"] = "火堆", ["wild_fixed_fire"] = "火堆", ["build_kiln"] = "陶窑", ["build_water_station"] = "固定净水台",
            ["build_drying_rack"] = "晾制架",
        };

        /// <summary>某建造配方的设施名（Q1012 表）；表外配方去掉配方名里的“建／铺”。</summary>
        public static string SiteFacilityName(RecipeConfig rc) =>
            SiteFacilityNames.TryGetValue(rc.Id, out var n) ? n : rc.Name.Replace("建", "").Replace("铺", "");

        /// <summary>走持续工地流程的建造配方（全部有设施产物的现场建造；Q935“all_player_on_site_build_recipes”，公共既有设施与直接部署物不在内）。</summary>
        public static bool IsSiteRecipe(RecipeConfig rc) => rc.IsBuild && rc.FacilityResult != null;

        // ───────────── 查找 ─────────────

        /// <summary>某区（place）的全部未完工工地（放置先后）。</summary>
        public List<ConstructionSite> SitesIn(GameState s, string place) => FacOf(s, place)?.Sites ?? new List<ConstructionSite>();

        /// <summary>按 ID 找工地（全部区）；不在为 null。</summary>
        public (string Place, FacilityState Fac, ConstructionSite Site)? FindSite(GameState s, int siteId)
        {
            foreach (var (place, fac) in AllFacilityStates(s))
                if (fac.Sites.FirstOrDefault(x => x.Id == siteId) is ConstructionSite site) return (place, fac, site);
            return null;
        }

        /// <summary>当前所在区（当前可操作区）里的这处工地；不在或不在当前区为 null（Q1015③“设施不存在”）。</summary>
        public ConstructionSite? SiteHere(GameState s, int siteId) => SitesIn(s, s.Ground).FirstOrDefault(x => x.Id == siteId);

        /// <summary>工地里实际已投的物品（owner site:{place}#{id}）。</summary>
        public List<ItemInstance> SiteItems(GameState s, string place, int siteId)
        {
            var owner = ItemInstance.SiteOwner(place, siteId);
            return s.Items.Where(i => i.Owner == owner).OrderBy(i => i.InstanceId).ToList();
        }

        /// <summary>工地里某材料已投份数。</summary>
        public int SiteInvested(GameState s, string place, int siteId, string itemId) =>
            SiteItems(s, place, siteId).Where(i => i.ItemId == itemId).Sum(i => i.Count);

        /// <summary>本人主施工（含暂停、撤退离地暂存）绑定这处工地且未退出。</summary>
        public bool SiteWorking(GameState s, int siteId) => s.MainWorks().Any(a => a.Type == ActionType.Build && a.SiteId == siteId);

        /// <summary>累计进度 0—1（已做基础工作量÷配方基础工作量，Q982）。</summary>
        public double SiteFraction(ConstructionSite site) =>
            _recipes.TryGetValue(site.RecipeId, out var rc) && rc.BaseMinutes > 0 ? Math.Min(1, Math.Max(0, site.DoneWork / rc.BaseMinutes)) : 0;

        /// <summary>Q982：百分数向下取整（40.8%→40）。</summary>
        public static int SitePercent(double fraction) => (int)Math.Floor(fraction * 100 + 1e-9);

        /// <summary>某区一处工地的只读视图。</summary>
        public SiteView SiteViewOf(GameState s, string place, ConstructionSite site)
        {
            var rc = _recipes[site.RecipeId];
            var name = SiteFacilityName(rc);
            var frac = SiteFraction(site);
            var working = SiteWorking(s, site.Id);
            return new SiteView
            {
                Id = site.Id, Place = place, RecipeId = rc.Id, RecipeName = rc.Name, Name = name, Title = SiteTitle(name),
                Working = working, Badge = working ? SiteWorkingBadge : SiteIdleBadge,
                Fraction = frac, Percent = SitePercent(frac), ProgressText = SiteProgressText(SitePercent(frac)),
                Started = site.DoneWork > 1e-9,
                Materials = rc.Inputs.Select(kv => new SiteMaterialView
                {
                    ItemId = kv.Key, Name = ItemName(kv.Key), Need = kv.Value, Invested = SiteInvested(s, place, site.Id, kv.Key),
                }).ToList(),
            };
        }

        /// <summary>当前区全部工地的视图（设施栏灰卡，放置先后）。</summary>
        public List<SiteView> SitesHere(GameState s) => SitesIn(s, s.Ground).Select(x => SiteViewOf(s, s.Ground, x)).ToList();

        /// <summary>当前区这处工地的视图；不在为 null。</summary>
        public SiteView? SiteViewHere(GameState s, int siteId) => SiteHere(s, siteId) is ConstructionSite site ? SiteViewOf(s, s.Ground, site) : null;

        /// <summary>当前区这条配方的全部工地（Q983 候选导航：一处直开、多处先选）。</summary>
        public List<SiteView> SitesForRecipeHere(GameState s, string recipeId) => SitesHere(s).Where(v => v.RecipeId == recipeId).ToList();

        /// <summary>行动绑定的工地（找不到为 null）。</summary>
        private (string Place, FacilityState Fac, ConstructionSite Site)? SiteOfAction(GameState s, ActionState a) =>
            a.SiteId is int id ? FindSite(s, id) : null;

        // ───────────── 放置 ─────────────

        /// <summary>
        /// 当前状态下放置这条配方工地的拒绝原因；可放为 null（Q935：原地点、知识、技能、建造许可与每区每类唯一限额照验，只豁免“必须齐料”；
        /// 放置也要在可开始本地操作的空闲状态）。不验材料。
        /// </summary>
        public string? PlaceSiteBlocked(GameState s, RecipeConfig rc)
        {
            if (!IsSiteRecipe(rc)) return "配方不存在";
            if (s.Progress.Dead) return "角色已死亡";
            if (DialogueLocked(s)) return DialogueLockedReason;
            if (s.Battle != null) return "战斗中：请使用战斗指令";
            if (s.Expedition?.IsExtracting == true) return ExtractingBusyReason(s);
            if (s.Main != null || s.Sub != null) return "已有进行中的行动";
            if (!RecipeVisible(s, rc)) return RecipeNotFoundText;
            if (RecipeUnknownReason(s, rc) is string unknown) return unknown;
            foreach (var kv in rc.MinSkills)
            {
                var lv = SkillLevel(s, kv.Key);
                if (lv < kv.Value) return $"需要{SkillName(kv.Key)}{kv.Value}级（当前{lv}级）";
            }
            if (SiteLocationBlocked(s, rc) is string where) return where;
            // Q1015①：同类工地按原资格只能有一个且已存在；Q981 野外火堆不限
            if (!IsWildFireRecipe(rc) && SitesIn(s, s.Ground).Any(x => x.RecipeId == rc.Id)) return SiteDuplicateText(SiteFacilityName(rc));
            return null;
        }

        /// <summary>
        /// 建造配方在当前区的位置／许可／已建成重复原因与原设施前置（遮蔽棚→床垫），放置、开工、继续共用；可建为 null。
        /// 野外火堆只看地点许可（Q981 不再看已有火源），其余沿 <see cref="BuildSiteBlocked"/>。
        /// </summary>
        private string? SiteLocationBlocked(GameState s, RecipeConfig rc)
        {
            if (IsWildFireRecipe(rc))
            {
                var wild = WildFireSiteReasons(s);
                if (wild.Count > 0) return string.Join("；", wild);
            }
            else if (BuildSiteBlocked(s, rc) is string site) return site;
            if (rc.Requirement?.Facility == "shelter")
            {
                if (!_locs[s.CurrentLocation].CanBuildShelter) return BuildOnlyAtCamp(_locs[s.CurrentLocation]);
                if (!s.Locations[s.CurrentLocation].Facility.ShelterBuilt) return "需要先建成遮蔽棚";
            }
            return null;
        }

        /// <summary>
        /// 放置工地（0 世界分钟、0 AP、无经验，不投料、不开工、不预扣材料）：在当前区新增一张灰工地，结果“已放置{设施名}工地。”。
        /// 同一 requestId 只生效一次。成功返回工地 ID（ActionResult.ActionId）。
        /// </summary>
        public ActionResult PlaceSite(GameState s, string recipeId, string? requestId = null)
        {
            if (SeenRequest(s, requestId)) return ActionResult.Repeated();
            if (!_recipes.TryGetValue(recipeId, out var rc)) return ActionResult.Fail("配方不存在");
            if (PlaceSiteBlocked(s, rc) is string why) return ActionResult.Fail(why);
            RememberRequest(s, requestId);
            var fac = FacOf(s, s.Ground) ?? s.Locations[s.CurrentLocation].Facility;
            var site = new ConstructionSite { Id = s.NextSiteId++, RecipeId = rc.Id, PlacedMinute = s.GameMinute };
            fac.Sites.Add(site);
            Emit(s, GameEventKind.Info, SitePlacedText(SiteFacilityName(rc)));
            UpdateFlags(s);
            return ActionResult.Success(site.Id);
        }

        // ───────────── 投料 ─────────────

        /// <summary>投料与拆除的共同门槛（Q935：角色完全空闲才可办理；Q986 忙碌句）。可办为 null。</summary>
        private string? SiteIdleBlocked(GameState s)
        {
            if (s.Progress.Dead) return "角色已死亡";
            if (DialogueLocked(s)) return DialogueLockedReason;
            if (s.Battle != null) return "战斗中不能整理物品";
            if (s.Main != null || s.Sub != null) return SiteBusyText;
            return null;
        }

        /// <summary>按钮路径的可投实物（配批顺序：先本人随身、再当前区地面，各自最早到期在前；未预留、未锁、未腐败、非借用）。</summary>
        private List<ItemInstance> SiteSourceStacks(GameState s, string itemId) =>
            UsableBatches(s, itemId, true).Where(i => !i.InContainer && !IsLocked(s, i) && !IsDeployed(s, i) && !IsSpoiledMatter(i))
                .OrderBy(i => i.IsCarried ? 0 : 1).ThenBy(i => EffectiveExpiry(s, i) ?? int.MaxValue).ThenBy(i => i.InstanceId).ToList();

        /// <summary>
        /// 工地页某项材料“投入材料”此刻不能点的原因（Q986：已投齐“已满”，有缺口没来源“没有可用的{物名}”，行动占用“行动进行中，暂不能整理物品”）；可点为 null。
        /// </summary>
        public string? SiteInvestBlocked(GameState s, int siteId, string itemId) => SiteInvestBlocked(s, siteId, itemId, false);

        /// <summary>同上；companions 为玩家已勾选“允许使用同伴的材料”（B35a2b Q1016：勾选且该工地显示复选框时把合格同伴数量加到对应材料）。</summary>
        public string? SiteInvestBlocked(GameState s, int siteId, string itemId, bool companions)
        {
            if (SiteHere(s, siteId) is not ConstructionSite site || !_recipes.TryGetValue(site.RecipeId, out var rc)) return SiteMissingText;
            if (!rc.Inputs.TryGetValue(itemId, out var need)) return Unsupported;
            if (SiteInvested(s, s.Ground, site.Id, itemId) >= need) return SiteFullText;
            if (SiteIdleBlocked(s) is string idle) return idle;
            if (SiteInvestSources(s, siteId, itemId, companions).Sum(i => i.Count) < 1) return SiteNoSourceText(ItemName(itemId));
            return null;
        }

        /// <summary>按钮路径数量窗上限：min(本项缺口, 随身＋当前地面可投)；不能投为 0。</summary>
        public int SiteInvestMax(GameState s, int siteId, string itemId) => SiteInvestMax(s, siteId, itemId, false);

        /// <summary>B35a2b（Q1016 max）：min(该材料需求−已投, 本人随身＋当前地面＋已授权合格同伴可投)。</summary>
        public int SiteInvestMax(GameState s, int siteId, string itemId, bool companions)
        {
            if (SiteInvestBlocked(s, siteId, itemId, companions) != null) return 0;
            var site = SiteHere(s, siteId)!;
            var need = _recipes[site.RecipeId].Inputs[itemId] - SiteInvested(s, s.Ground, site.Id, itemId);
            return Math.Min(need, SiteInvestSources(s, siteId, itemId, companions).Sum(i => i.Count));
        }

        /// <summary>
        /// B35a2b（S14 Q1016 A，合同 b35a2b-q1016-site-companion-supply.json siteInput）：工地页材料列表上方显示“允许使用同伴的材料”——
        /// 该工地任一尚缺材料有至少一份合格同伴来源（不要求凑齐全部缺口）。
        /// </summary>
        public bool SiteCompanionShown(GameState s, int siteId) =>
            SiteViewHere(s, siteId) is SiteView v && v.Materials.Any(m => m.Shortfall > 0 && CompanionCount(s, m.ItemId) > 0);

        /// <summary>
        /// B35a2b（Q1016 buttonOrder）：按钮路径的真实来源——本人随身 → 当前地面（<see cref="SiteSourceStacks"/>），已授权且显示复选框时再接合格同伴批次（同伴最临期批次在前）。
        /// </summary>
        private List<ItemInstance> SiteInvestSources(GameState s, int siteId, string itemId, bool companions)
        {
            var list = SiteSourceStacks(s, itemId);
            if (companions && SiteCompanionShown(s, siteId)) list.AddRange(CompanionBatches(s, itemId));
            return list;
        }

        /// <summary>B35a2b（Q1016）：工地页某材料此刻从同伴可投的份数（只在已授权且显示时计）。</summary>
        public int SiteCompanionAvail(GameState s, int siteId, string itemId, bool companions) =>
            companions && SiteCompanionShown(s, siteId) ? CompanionCount(s, itemId) : 0;

        /// <summary>
        /// B35a2b 试玩修复（S14 Q596“本次实际分配分句‘取用{姓名}的{材料名}×{数量}’……不混称本人随身”，Q1016 按 Q596）：工地按钮路径投 count 份时，
        /// 本人随身与当前地面之后由同伴补的那部分的分配句（同投入时的真实顺序：同伴最临期批次在前）；未授权、不显示复选框或本人够时为空。只读。
        /// </summary>
        public List<string> SiteCompanionTakeTexts(GameState s, int siteId, string itemId, int count, bool companions)
        {
            if (!companions || !SiteCompanionShown(s, siteId)) return new List<string>();
            var fromCompanions = count - SiteSourceStacks(s, itemId).Sum(i => i.Count);
            return fromCompanions > 0 ? CompanionTakeTexts(PlanCompanionTakes(s, itemId, fromCompanions)) : new List<string>();
        }

        /// <summary>
        /// 工地页“投入材料”（按钮路径，0 世界分钟、0 AP、无经验、不开工）：从随身、再当前地面按配批顺序取 count 份移进本工地。
        /// 提交时整笔重验：工地在当前区、材料属本配方、缺口、来源余量、空闲；超出缺口整笔拒“最多可投{n}份。”（Q1015②），已投齐“已满”，失败不部分搬入。
        /// 同一 requestId 只生效一次。B62 自动填充／材料槽拖放与 B35a2b 同伴补料可从 <see cref="InvestSiteCore"/> 接入。
        /// </summary>
        public ActionResult InvestSite(GameState s, int siteId, string itemId, int count, string? requestId = null, bool companions = false)
        {
            if (SeenRequest(s, requestId)) return ActionResult.Repeated();
            // B35a2b（Q1016）：已授权时按 本人随身 → 当前地面 → 合格同伴最临期批次 取料；未授权不动同伴物
            var res = InvestSiteCore(s, siteId, itemId, count, SiteInvestSources(s, siteId, itemId, companions));
            if (res.Ok) RememberRequest(s, requestId);
            return res;
        }

        /// <summary>
        /// 投料核心（按钮与拖卡共用）：sources 为本次允许的真实来源（配批顺序）。校验顺序：空闲 → 工地在当前区 → 本配方材料 → 已满 → 超出缺口 → 份数 → 来源余量。
        /// </summary>
        private ActionResult InvestSiteCore(GameState s, int siteId, string itemId, int count, List<ItemInstance> sources)
        {
            if (SiteIdleBlocked(s) is string idle) return ActionResult.Fail(idle);
            if (SiteHere(s, siteId) is not ConstructionSite site || !_recipes.TryGetValue(site.RecipeId, out var rc)) return ActionResult.Fail(SiteMissingText);
            if (!rc.Inputs.TryGetValue(itemId, out var need)) return ActionResult.Fail(Unsupported);
            var place = s.Ground;
            var shortfall = need - SiteInvested(s, place, site.Id, itemId);
            if (shortfall <= 0) return ActionResult.Fail(SiteFullText);
            if (count > shortfall) return ActionResult.Fail(SiteTooManyText(shortfall), shortfall);
            if (count < 1) return ActionResult.Fail("数量无效");
            var have = sources.Sum(i => i.Count);
            if (have < 1) return ActionResult.Fail(SiteNoSourceText(ItemName(itemId)));
            if (count > have) return ActionResult.Fail("数量无效", have);
            var owner = ItemInstance.SiteOwner(place, site.Id);
            var from = new HashSet<string>();
            // B35a2b（Q1016）：投料进入实际指定工地；同伴那份同样直接迁入本工地（0 分钟、不经主角背包），部分补料不启动施工
            foreach (var (inst, n) in PlanGroup(sources, count))
            {
                from.Add(inst.Owner);
                var moved = n < inst.Count ? SplitOff(s, inst, n) : inst;
                moved.Owner = owner;
                moved.PlacedOrder = null;
            }
            foreach (var o in from) Normalize(s, o);
            Normalize(s, owner);
            Emit(s, GameEventKind.Info, SiteInvestedText(ItemListText(new[] { (ItemName(itemId), count) })));
            UpdateFlags(s);
            return ActionResult.Success(site.Id);
        }

        /// <summary>
        /// 拖卡路径（InstantKind.SiteInvest）：只取被拖的这一张卡（可堆叠卡按同组，Q606），份数 r.Count（普通松手默认 1、Shift 选量，S07 Q935“原默认1／Shift数量”）。
        /// </summary>
        private ActionResult InvestSiteByDrop(GameState s, InstantRequest r)
        {
            if (r.SiteId is not int siteId) return ActionResult.Fail(SiteMissingText);
            var stacks = SiteDropStacks(s, r);
            var itemId = stacks.FirstOrDefault()?.ItemId ?? r.GroupItemId ?? FindItem(s, r.InstanceId)?.ItemId ?? "";
            // B62（Q1115 A、Q1134）：拖到材料槽的请求绑定该槽材料（ExpectItemId）；提交时拖错格或格满静默（原因为空）
            if (r.ExpectItemId != null && itemId != r.ExpectItemId) return ActionResult.Fail(SlotQuietReason);
            var res = InvestSiteCore(s, siteId, itemId, r.Count, stacks);
            return r.ExpectItemId != null && !res.Ok && res.Reason == SiteFullText ? ActionResult.Fail(SlotQuietReason) : res;
        }

        /// <summary>拖卡投料的真实来源：被拖的这一张卡（同组或这一实例），只认随身与当前地面，排除预留／锁定／部署／腐败。</summary>
        private List<ItemInstance> SiteDropStacks(GameState s, InstantRequest r)
        {
            List<ItemInstance> raw;
            if (r.Group && GroupKeyOf(s, r) is var (gOwner, gItem, gSide)) raw = GroupStacks(s, gOwner, gItem, gSide);
            else raw = FindItem(s, r.InstanceId) is ItemInstance one ? new List<ItemInstance> { one } : new List<ItemInstance>();
            return raw.Where(i => (i.IsCarried || i.Owner == s.Ground) && !i.InFacility && !i.InContainer && i.ReservedBy == null
                                  && !IsLocked(s, i) && !IsDeployed(s, i) && !IsSpoiled(s, i) && !IsSpoiledMatter(i) && i.LoanSlot == null).ToList();
        }

        /// <summary>
        /// 材料卡拖到灰工地卡（Q987：配方完全不需要的物品或该项已投齐时不高亮、松手不提示，物品留原处；仍有缺口的合法材料按缺口与这张卡可投量办理）。
        /// 普通松手 1 份，Shift 可选 1 至 min(缺口, 这张卡可投)。忙碌等其余拒绝照原拖放规则静默（工地落点不出提示）。
        /// </summary>
        private DropIntent DropOnSite(GameState s, DropSource src, ItemInstance head, string id)
        {
            if (!int.TryParse(id, out var siteId) || SiteHere(s, siteId) is not ConstructionSite site) return DropIntent.Quiet();
            if (src.Kind != DropSourceKind.Card || head.InFacility || head.InContainer) return DropIntent.Quiet();
            if (!_recipes.TryGetValue(site.RecipeId, out var rc) || !rc.Inputs.TryGetValue(head.ItemId, out var need)) return DropIntent.Quiet();
            var shortfall = need - SiteInvested(s, s.Ground, site.Id, head.ItemId);
            if (shortfall <= 0) return DropIntent.Quiet();
            if (SiteIdleBlocked(s) != null) return DropIntent.Quiet();
            var req = new InstantRequest { Kind = InstantKind.SiteInvest, InstanceId = head.InstanceId, Count = 1, SiteId = site.Id };
            if (Groupable(head)) AsGroup(req, head);
            var max = Math.Min(shortfall, SiteDropStacks(s, req).Sum(i => i.Count));
            if (max < 1) return DropIntent.Quiet();
            return Instant(DropVerb.InvestSite, $"{SiteInvestLabel} · {InstanceName(head)}", req, max);
        }

        // ───────────── 拆除 ─────────────

        /// <summary>拆除这处工地此刻不能办的原因；可拆为 null（Q935：同区、完全空闲；Q1015③ 工地不在当前区“设施不存在”）。</summary>
        public string? DemolishSiteBlocked(GameState s, int siteId)
        {
            if (SiteIdleBlocked(s) is string idle) return idle;
            if (SiteHere(s, siteId) == null) return SiteMissingText;
            return null;
        }

        /// <summary>
        /// 拆除未完工工地（0 世界分钟、0 AP、无经验）：本工地实际已投的全部材料按原实物（品质、期限、来源）返回工地所在区地面，
        /// 移除工地与进度、释放占位；有返料写“已拆除{设施名}，材料退至{地点}地面：{物品清单}。”，空工地写“已拆除{设施名}。”。同一 requestId 只生效一次。
        /// </summary>
        public ActionResult DemolishSite(GameState s, int siteId, string? requestId = null)
        {
            if (SeenRequest(s, requestId)) return ActionResult.Repeated();
            if (DemolishSiteBlocked(s, siteId) is string why) return ActionResult.Fail(why);
            RememberRequest(s, requestId);
            var place = s.Ground;
            var fac = FacOf(s, place)!;
            var site = fac.Sites.First(x => x.Id == siteId);
            var rc = _recipes[site.RecipeId];
            var items = SiteItems(s, place, site.Id);
            var list = items.Select(i => (Name: ItemName(i.ItemId), i.Count)).ToList();
            foreach (var it in items)
            {
                it.Owner = place;
                it.ReservedBy = null;
                it.PlacedOrder = null;
            }
            Normalize(s, place);
            fac.Sites.Remove(site);
            var name = SiteFacilityName(rc);
            Emit(s, GameEventKind.Info, list.Count > 0 ? SiteDemolishedText(name, ZoneName(s, place), ItemListText(list)) : SiteDemolishedEmptyText(name));
            UpdateFlags(s);
            return ActionResult.Success(siteId);
        }

        // ───────────── 开始／继续建造与完工 ─────────────

        /// <summary>
        /// 建造请求的校验（Validate 的建造分支）：须绑定当前区真实工地且材料投齐；旧请求不带工地时，当前区恰有一处该配方工地就用它，否则拒“先放置工地并投齐材料。”（Q990）。
        /// 原知识、技能、地点许可、已建成重复与前置照验（不验工地自身占位）。剩余工作量＝配方基础工作量−工地已做。
        /// </summary>
        private string? ValidateSiteBuild(GameState s, ActionRequest r, RecipeConfig rc, Plan plan)
        {
            ConstructionSite? site;
            if (r.SiteId is int sid)
            {
                site = SiteHere(s, sid);
                if (site == null || site.RecipeId != rc.Id) return SiteMissingText;
            }
            else
            {
                var mine = SitesIn(s, s.Ground).Where(x => x.RecipeId == rc.Id).ToList();
                if (mine.Count != 1) return SiteNeedSiteText;
                site = mine[0];
            }
            foreach (var kv in rc.Inputs)
            {
                var have = SiteInvested(s, s.Ground, site.Id, kv.Key);
                if (have < kv.Value) return $"缺少{ItemName(kv.Key)}（{have}/{kv.Value}）";
            }
            plan.SiteCheck = true;
            if (RecipeUnknownReason(s, rc) is string unknown) return unknown;
            foreach (var kv in rc.MinSkills)
            {
                var lv = SkillLevel(s, kv.Key);
                if (lv < kv.Value) return $"需要{SkillName(kv.Key)}{kv.Value}级（当前{lv}级）";
            }
            if (SiteLocationBlocked(s, rc) is string where) return where;
            foreach (var tag in rc.Catalysts)
            {
                var cat = AccessibleProductionTool(s, tag);
                if (cat == null) return $"缺少{Config.Items.First(i => i.ToolTag == tag).Name}（需随身或在当前地面）";
                plan.Catalysts.Add(cat);
            }
            plan.SiteCheck = false;
            plan.Site = site;
            plan.BaseWork = Math.Max(0, rc.BaseMinutes - site.DoneWork);
            plan.Label = rc.Name;
            return null;
        }

        /// <summary>开工：绑定工地、记开工时已做基础工作量，并把本工地全部材料按本行动预留（owner 仍是工地）。</summary>
        private void BindSiteOnStart(GameState s, ActionState a, ConstructionSite site, string place)
        {
            a.SiteId = site.Id;
            a.SiteWorkFrom = site.DoneWork;
            foreach (var it in SiteItems(s, place, site.Id))
            {
                it.ReservedBy = a.ActionId;
                a.ReservedItemIds.Add(it.InstanceId);
            }
        }

        /// <summary>每段推进后把本次施工进度写回工地（已做基础工作量＝开工时已做＋本次占比×开工时剩余；不含工作余额，Q935“不折成通用余量”）。</summary>
        private void SyncSiteWork(GameState s, ActionState a)
        {
            if (SiteOfAction(s, a) is not var (_, _, site) || !_recipes.TryGetValue(site.RecipeId, out var rc)) return;
            var frac = a.BaseWorkMinutes <= 0 ? 1 : Math.Min(1, Math.Max(0, a.WorkDone / a.BaseWorkMinutes));
            site.DoneWork = a.SiteWorkFrom + frac * Math.Max(0, rc.BaseMinutes - a.SiteWorkFrom);
        }

        /// <summary>完工终验（Q980）：工地仍在当前区、材料仍按本行动预留齐全、位置与已建成重复照验；通过为 null。</summary>
        private string? SiteCompleteBlocked(GameState s, ActionState a, RecipeConfig rc)
        {
            if (SiteOfAction(s, a) is not var (place, _, site) || place != s.Ground) return SiteMissingText;
            if (ReservationChanged(s, a)) return "物品已变，请重选。";
            foreach (var kv in rc.Inputs)
                if (SiteInvested(s, place, site.Id, kv.Key) < kv.Value) return $"缺少{ItemName(kv.Key)}（{SiteInvested(s, place, site.Id, kv.Key)}/{kv.Value}）";
            if (IsWildFireRecipe(rc)) return WildFireSiteReasons(s) is { Count: > 0 } wild ? string.Join("；", wild) : null;
            return BuildSiteBlockedAtCompletion(s, rc);
        }

        /// <summary>Q980：开工／继续／完工校验没通过——工地、已投材料与累计进度原样保留（解开本行动预留），回未完工，写失败句，无经验。</summary>
        private void FailSiteBuild(GameState s, ActionState a, RecipeConfig rc, string reason)
        {
            Release(s, a, s.Ground, bySource: false);
            if (a.IsSub) s.Sub = null; else s.Main = null;
            Emit(s, GameEventKind.ActionAborted, SiteFailText(rc.Name, reason));
        }

        /// <summary>完工后移除工地（材料已随预留核销）。</summary>
        private void RemoveSite(GameState s, int siteId)
        {
            if (FindSite(s, siteId) is var (_, fac, site)) fac.Sites.Remove(site);
        }

        /// <summary>中央推进条与暂停层用：本次施工所绑工地的累计进度（Q982“中央行动条也显示整座工程的累计进度”）；不是工地建造为 null。</summary>
        public double? SiteProgressOf(GameState s, ActionState a) => SiteOfAction(s, a) is var (_, _, site) ? SiteFraction(site) : (double?)null;

        /// <summary>
        /// 开发入口「B57b 工地试用组」：只造试玩起点——当前地面放遮蔽棚（木材4、纤维4）与野外火堆（石块4、木材2）各一份材料。不放工地、不推进时间。
        /// </summary>
        public string DebugSiteKit(GameState s)
        {
            foreach (var (id, n) in new[] { ("wood", 6), ("fiber", 4), ("stone", 4) }) CreateItems(s, id, n, s.Ground);
            var text = $"开发：{ZoneName(s, s.Ground)}地面放木材6、纤维4、石块4";
            Emit(s, GameEventKind.Info, text + "。");
            return text;
        }
    }
}
