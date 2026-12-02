using Bunit;
using Survival.Core.Engine;
using Survival.Core.State;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B68 功能页帮助角标（S14「### D8 有对应内容的功能界面加问号」「#### 2026-11-24 Q1045 方形问号的页面与条目」；02 Q1045 选 A；
/// 逐字稿 2026-11-19 D4—D10 表「功能页帮助角标／读屏与悬停：?／查看{帮助主题}说明」；返回沿 02 Q890 B／Q899 A；S15 D42）。
/// 起点用内核 CreateItems／Debug* 与会话入口（打开面板、选卡）造；之后点组件里真实的方形「?」（data-pt=help-badge），
/// Esc 走 GameScreen.OnKey（与玩家按键同一入口），断玩家看到的角标、读屏名、打开的条目、回到哪一层与时间是否推进。
/// 期望的条目 ID 与名称全部写 S14 Q1045 表的字面量（不从 HelpCatalog.PageTargets 取）。
/// </summary>
public class B68HelpBadgeUiTests : WebTestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    /// <summary>页面里唯一的一个方形角标，并核对它的所指与读屏／悬停名称。</summary>
    private static AngleSharp.Dom.IElement Badge(IRenderedFragment cut, string target, string topic, string entry, string name)
    {
        var all = cut.FindAll("[data-pt=help-badge]");
        Assert.That(all, Has.Count.EqualTo(1), $"D8：本页只复用一次方形「?」（{target}）");
        var b = all[0];
        Assert.That(b.TextContent.Trim(), Is.EqualTo("?"), "逐字稿：角标字「?」");
        Assert.That(b.GetAttribute("data-help-target"), Is.EqualTo(target));
        Assert.That((b.GetAttribute("data-help-topic"), b.GetAttribute("data-help-entry")), Is.EqualTo((topic, entry)), "S14 Q1045 表：既有目录 ID");
        Assert.That((b.GetAttribute("aria-label"), b.GetAttribute("title")), Is.EqualTo((name, name)), "D8／逐字稿：读屏与悬停「查看{帮助主题}说明」");
        Assert.That(b.HasAttribute("disabled"), Is.False, "辅助：无遮罩时可点");
        return b;
    }

    /// <summary>点角标：打开系统说明、直接定位到所指主题／条目，0 分钟（D8「点角标只读打开系统说明」、D8-02「查看帮助不提交…」）。</summary>
    private void ClickOpens(AngleSharp.Dom.IElement badge, string topic, string? entry)
    {
        var minute = S.GameMinute;
        var items = S.Items.Sum(i => i.Count);
        var logs = S.Log.Count;
        badge.Click();
        Assert.That((G.Panel, G.HelpTopic, G.HelpEntry), Is.EqualTo(("help", topic, entry)), "打开系统说明并定位到 Q1045 表里的条目");
        Assert.That((S.GameMinute, S.Items.Sum(i => i.Count), S.Log.Count, S.Main), Is.EqualTo((minute, items, logs, (ActionState?)null)), "0 分钟、不扣物、不记日志、不开工");
    }

    /// <summary>地图组件渲染后量视口（survivalMap.size 等）；bUnit 宽松模式下数组返回 null，这里给固定视口（同 B35bCraftPageUiTests）。</summary>
    private void MapJs()
    {
        Ctx.JSInterop.Setup<double[]>("survivalMap.size", _ => true).SetResult(new double[] { 900, 600 });
        Ctx.JSInterop.Setup<double[]>("survivalMap.getCenter", _ => true).SetResult(new double[] { 450, 300 });
    }

    private ItemInstance PotInFire()
    {
        var pot = S.Items.First(i => i.ItemId == "pot");
        Ok(E.DoInstant(S, InstantRequest.PutInFire(pot.InstanceId)));
        return pot;
    }

    // ───────────── Q1045-01：逐行按表点击 ─────────────

    /// <summary>Q1045 表「区域地图 → 分层地图 map / maplayers」。</summary>
    [Test]
    public void Q1045_Map_MapLayers()
    {
        MapJs();
        G.OpenTopPanel("map");
        var cut = Ctx.RenderComponent<MapOverlay>();
        ClickOpens(Badge(cut, "map", "map", "maplayers", "查看分层地图说明"), "map", "maplayers");
    }

    /// <summary>Q1045 表「手工制作页 → 手工制作 camp / craft」（顶栏手工制作，默认徒手制造分类）。</summary>
    [Test]
    public void Q1045_HandCraft_Craft()
    {
        G.OpenTopPanel("craft");
        Assert.That(G.CraftTab, Is.Not.EqualTo(GameEngine.TabBuild), "起点：不是设施建造分类");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        ClickOpens(Badge(cut, "craft", "camp", "craft", "查看手工制作说明"), "camp", "craft");
    }

    /// <summary>
    /// Q1045 表「工地页 → 营地设施 camp / build」：本作现有的工地入口是手工制作的「设施建造」分类（施工中遮蔽棚／床垫卡也打开这里），
    /// 开发记录 B68.3 假设 3。配对：同一面板换回徒手制造即回「手工制作」。
    /// </summary>
    [Test]
    public void Q1045_BuildTab_Build_PairBackToCraft()
    {
        G.OpenTopPanel("craft");
        G.PickCraftTab(GameEngine.TabBuild);
        var cut = Ctx.RenderComponent<CraftOverlay>();
        Badge(cut, "build", "camp", "build", "查看营地设施说明");

        G.PickCraftTab(GameEngine.TabHand);
        cut.Render();
        Badge(cut, "craft", "camp", "craft", "查看手工制作说明");

        G.PickCraftTab(GameEngine.TabBuild);
        cut.Render();
        ClickOpens(cut.Find("[data-pt=help-badge]"), "camp", "build");
    }

    /// <summary>
    /// Q1045-01「测试火堆与锅各打开各的帮助」：火堆主层 → 火堆、点火与燃料 camp / fire；进入加工位里那口锅的子层 → 锅、水与食材 items / pot。
    /// </summary>
    [Test]
    public void Q1045_FireMain_Fire_PotLayer_Pot()
    {
        PotInFire();
        G.OpenFireMenu();
        var cut = Ctx.RenderComponent<FireMenu>();
        Badge(cut, "fire", "camp", "fire", "查看火堆、点火与燃料说明");

        G.FireMenuPickSlot(0);
        Assert.That(G.FireMenuLevel, Is.EqualTo(2), "起点：进了锅这一层");
        cut.Render();
        ClickOpens(Badge(cut, "pot", "items", "pot", "查看锅、水与食材说明"), "items", "pot");
    }

    /// <summary>Q1045 表「晾晒架、陶窑等自动加工工位 → 自动加工 camp / cook」：晾制架面板、陶窑工作区都指同一条。</summary>
    [Test]
    public void Q1045_DryingRack_And_Kiln_Cook()
    {
        E.DebugBuildAllWorkshops(S);
        G.OpenPanel("drying");
        var dry = Ctx.RenderComponent<DryingOverlay>();
        ClickOpens(Badge(dry, "cook", "camp", "cook", "查看自动加工说明"), "camp", "cook");

        G.CloseHelp();
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "kiln")!);
        Assert.That(G.CraftSite?.StationId, Is.EqualTo("kiln"), "起点：陶窑工作区");
        var kiln = Ctx.RenderComponent<CraftOverlay>();
        ClickOpens(Badge(kiln, "cook", "camp", "cook", "查看自动加工说明"), "camp", "cook");
    }

    /// <summary>
    /// Q1045 只列表内页面：工作台等手动工坊的工作区不在表内，本批不挂（开发记录 B68.6）。配对见上一条陶窑工作区有角标。
    /// </summary>
    [Test]
    public void Q1045_WorkbenchWorkspace_NotInTable_NoBadge()
    {
        E.DebugBuildAllWorkshops(S);
        G.OpenWorkspace(E.WorkspaceForStationHere(S, "workbench")!);
        Assert.That(G.CraftSite?.StationId, Is.EqualTo("workbench"), "起点：工作台工作区");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        Assert.That(cut.FindAll("[data-pt=help-badge]"), Is.Empty);
    }

    /// <summary>
    /// Q1045 表「炭窑 → 煅烧木炭 camp / charcoal」（本作煅烧木炭在火堆加工位的投料盘里做，开发记录 B68.3 假设 4）。
    /// 点了盘让位、打开说明；Esc 两次（Q890 B：先退主题、再回原入口）回到火堆加工菜单，投料盘原样再显示；全程不投料、0 分钟。
    /// </summary>
    [Test]
    public void Q1045_CharcoalPop_Charcoal_EscBackToPop()
    {
        E.CreateItems(S, "wood", 4, ItemInstance.Carried);
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenFireMenu());
        cut.InvokeAsync(() => G.OpenPop("charcoal", S.Ground, "fc-charcoal"));
        Assert.That(G.Pop?.Kind, Is.EqualTo("charcoal"), "起点：投料盘开着");
        var pop = cut.Find(".apop.charcoal");
        var badge = pop.QuerySelector("[data-pt=help-badge]")!;
        Assert.That((badge.GetAttribute("data-help-topic"), badge.GetAttribute("data-help-entry"), badge.GetAttribute("aria-label")),
            Is.EqualTo(("camp", "charcoal", "查看煅烧木炭说明")));
        var wood = S.Items.Where(i => i.ItemId == "wood").Sum(i => i.Count);
        var minute = S.GameMinute;

        badge.Click();
        Assert.That((G.Panel, G.HelpTopic, G.HelpEntry, G.Pop), Is.EqualTo(("help", "camp", "charcoal", (GameSession.PopContext?)null)), "盘让位");
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That((G.Panel, G.HelpEntry), Is.EqualTo(("help", (string?)null)), "第一次 Esc 回所属主题");
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That(G.Panel, Is.EqualTo(GameSession.FireMenuPanel), "第二次 Esc 回火堆加工菜单");
        Assert.That(G.Pop?.Kind, Is.EqualTo("charcoal"), "投料盘原样再显示");
        Assert.That(cut.FindAll(".apop.charcoal"), Has.Count.EqualTo(1));
        Assert.That((S.Items.Where(i => i.ItemId == "wood").Sum(i => i.Count), S.GameMinute), Is.EqualTo((wood, minute)), "没投料、0 分钟");
    }

    /// <summary>
    /// Q1045 表「容器详情 → 物品在哪里 items / where」：正式点选不在火堆里的锅、分量水壶，详情表头边角有角标。
    /// 「锅页专指该实际锅的子层」：火堆里那口锅的右栏详情不另挂（锅的角标在加工菜单锅页，见上）。
    /// </summary>
    [Test]
    public void Q1045_ContainerDetail_Where_PotOutsideFire_And_Canteen()
    {
        var pot = S.Items.First(i => i.ItemId == "pot");
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = pot.ItemId, Owner = pot.Owner, InstanceId = pot.InstanceId });
        var cut = Ctx.RenderComponent<ItemDetail>();
        ClickOpens(Badge(cut, "container", "items", "where", "查看物品在哪里说明"), "items", "where");
        G.CloseHelp();

        var c = E.CreateItems(S, "ration_canteen", 1, ItemInstance.Carried).Single();
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = c.ItemId, Owner = c.Owner, InstanceId = c.InstanceId });
        cut.Render();
        Badge(cut, "container", "items", "where", "查看物品在哪里说明");

        // 火堆里的锅：右栏详情不挂（D8「复用一次」，锅页在加工菜单）
        PotInFire();
        G.Select(new Selection { Kind = SelectionKind.Tool, Id = pot.ItemId, Owner = pot.Owner, InstanceId = pot.InstanceId });
        cut.Render();
        Assert.That(cut.FindAll("[data-pt=help-badge]"), Is.Empty);
    }

    /// <summary>
    /// Q1045 表「食饮盘 → 饮食与饮水 body / food」：标题行方形「?」；底部原「查看食饮说明」是专属操作说明，按 D8／Q1045「专属操作说明…在原处」保留。
    /// 点角标进说明，独立退出写「返回」，点了回原食饮盘、草稿还在（Q955 B 同来路）。
    /// </summary>
    [Test]
    public void Q1045_FeedPop_Food_DedicatedHelpKept_ReturnToFeed()
    {
        S.Progress.Flags.Add("hub_registered");
        S.Progress.Flags.Add("church_route_record");
        S.Progress.Flags.Add("academy_safety_record");
        E.DebugRecruit(S, "npc_lin_zhao");
        var c = E.CreateItems(S, "ration_canteen", 1, ItemInstance.CarriedOwner("npc_lin_zhao")).Single();
        c.LiquidId = "clean_water";
        c.LiquidMl = 700;
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenFeed(E.FeedEntry(S, c.InstanceId)!, "card-sel"));
        var feed = cut.Find(".apop.feed-pop");
        var badge = feed.QuerySelector("[data-pt=help-badge]")!;
        Assert.That((badge.GetAttribute("data-help-topic"), badge.GetAttribute("data-help-entry"), badge.GetAttribute("aria-label")),
            Is.EqualTo(("body", "food", "查看饮食与饮水说明")));
        Assert.That(feed.QuerySelectorAll("[data-feed-help]").Length, Is.EqualTo(1), "专属「查看食饮说明」仍在原处");

        badge.Click();
        Assert.That((G.Panel, G.HelpTopic, G.HelpEntry), Is.EqualTo(("help", "body", "food")));
        Assert.That(cut.Find("[data-pt=help-exit]").TextContent.Replace("ESC", "").Trim(), Is.EqualTo("返回"), "Q955 B：回原食饮盘写「返回」");
        cut.Find("[data-pt=help-exit]").Click();
        Assert.That(G.Panel, Is.Null);
        Assert.That(G.FeedPending, Is.Not.Null, "回到原食饮盘，草稿未丢");
        Assert.That(cut.FindAll(".apop.feed-pop"), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Q1045 表「身体状态各属性页 → 当前属性对应条目（沿 ForAttr）」，原「相关说明 ›」文字链改为同目的地的方形角标、无重复入口。
    /// 水分页 → body / stat-hydration「水分」（HelpCatalog 原条目名）。
    /// </summary>
    [Test]
    public void Q1045_AttrPage_ForAttr_OldLinkGone()
    {
        G.OpenCharPage("stat:hydration");
        var cut = Ctx.RenderComponent<AttrDetail>(ps => ps.Add(p => p.Page, "stat:hydration"));
        Assert.That(cut.FindAll(".attr-help"), Is.Empty, "原文字链撤去");
        Assert.That(cut.Markup, Does.Not.Contain("相关说明"), "没有重复的文字入口");
        ClickOpens(Badge(cut, "attr", "body", "stat-hydration", "查看水分说明"), "body", "stat-hydration");
    }

    /// <summary>
    /// Q1045 表「状态说明 → 当前状态对应条目（沿 ForStatus）」，原「相关说明 ›」换成方形角标。体力偏低 → body / stat-energy「体力」。
    /// 只在固定的说明里有（悬停提示只读，不挂可点控件）；关闭说明回原固定浮层（试玩修复 B8 原来路）。
    /// </summary>
    [Test]
    public void Q1045_StatusPop_ForStatus_OldLinkGone_ReturnToPinned()
    {
        S.Stats.Set(StatId.Energy, 1);
        G.HoverStatus("low_energy", 10, 20);
        var cut = Ctx.RenderComponent<StatusPop>();
        Assert.That(cut.FindAll("[data-pt=help-badge]"), Is.Empty, "悬停提示里没有角标");
        G.PinStatus("low_energy", 10, 20);
        cut.Render();
        Assert.That(cut.FindAll(".st-help"), Is.Empty, "原文字链撤去");
        Assert.That(cut.Markup, Does.Not.Contain("相关说明"));
        ClickOpens(Badge(cut, "status", "body", "stat-energy", "查看体力说明"), "body", "stat-energy");
        Assert.That(G.StatusPinned, Is.Null, "说明打开时固定浮层让位（不浮在说明上）");
        G.CloseHelp();
        Assert.That((G.StatusPinned, G.StatusAnchor), Is.EqualTo(("low_energy", (10.0, 20.0))), "关闭说明回原固定浮层、原锚点");
    }

    /// <summary>Q1045 表「休息与睡眠页 → 休息与睡眠 time / rest」；床垫检查层是同一休息页，同一条目。</summary>
    [Test]
    public void Q1045_RestPage_And_BedLayer_Rest()
    {
        G.OpenTopPanel("rest");
        var cut = Ctx.RenderComponent<RestOverlay>();
        ClickOpens(Badge(cut, "rest", "time", "rest", "查看休息与睡眠说明"), "time", "rest");
        G.CloseHelp();

        var camp = S.Locations["camp"].Facility;
        camp.ShelterBuilt = true;
        camp.BedBuilt = true;
        G.OpenBed();
        var bed = Ctx.RenderComponent<RestOverlay>(ps => ps.Add(p => p.Bed, true));
        Badge(bed, "rest", "time", "rest", "查看休息与睡眠说明");
    }

    // ───────────── D8-01：Esc 按层退回同一合法功能界面，未提交草稿保留 ─────────────

    /// <summary>
    /// D8-01：在锅页点角标 → Esc 一次回所属主题（Q890 B）→ Esc 再一次回同一火堆加工菜单的同一口锅这一层（Q899／Q590 返回链），
    /// 再 Esc 才按菜单原规则退回加工位。
    /// </summary>
    [Test]
    public void D8_01_PotLayer_Esc_TopicThenSamePotLayer()
    {
        var pot = PotInFire();
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenFireMenu());
        cut.InvokeAsync(() => G.FireMenuPickSlot(0));
        Assert.That(G.FireMenuLevel, Is.EqualTo(2), "起点：锅这一层");
        cut.Find("[data-pt=help-badge][data-help-target=pot]").Click();
        Assert.That((G.Panel, G.HelpTopic, G.HelpEntry), Is.EqualTo(("help", "items", "pot")));

        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That((G.Panel, G.HelpTopic, G.HelpEntry), Is.EqualTo(("help", "items", (string?)null)), "第一次 Esc 回所属主题");
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That(G.Panel, Is.EqualTo(GameSession.FireMenuPanel), "第二次 Esc 回原加工菜单");
        Assert.That((G.FireMenuLevel, G.FireMenu!.Slot, G.FireMenu.SlotItem), Is.EqualTo((2, (int?)0, (int?)pot.InstanceId)), "同一口锅这一层");
        Assert.That(cut.FindAll("[data-pt=help-badge][data-help-target=pot]"), Has.Count.EqualTo(1));

        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That((G.Panel, G.FireMenuLevel), Is.EqualTo((GameSession.FireMenuPanel, 1)), "之后 Esc 照菜单原规则退一层");
    }

    /// <summary>
    /// D8-01／D8-02：属性页点角标，Esc 两次回到同一属性页（当前对象不变），时间不动。
    /// </summary>
    [Test]
    public void D8_01_AttrPage_Esc_BackToSameAttr()
    {
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenCharPage("stat:hydration"));
        var minute = S.GameMinute;
        cut.Find("[data-pt=help-badge][data-help-target=attr]").Click();
        Assert.That((G.HelpTopic, G.HelpEntry), Is.EqualTo(("body", "stat-hydration")));
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That((G.Panel, G.CharPage), Is.EqualTo(((string?)null, "stat:hydration")), "回到同一属性页");
        Assert.That(S.GameMinute, Is.EqualTo(minute));
    }

    /// <summary>
    /// D8-02「查看帮助不提交备料」：手工制作里选了配方、改了份数（未开工），点角标看说明再关闭——回同一制作页，所选配方与份数还在，没扣物、没预留、0 分钟。
    /// </summary>
    [Test]
    public void D8_02_CraftDraftKept_NothingSubmitted()
    {
        E.CreateItems(S, "fiber", 5, ItemInstance.Carried);
        E.CreateItems(S, "stone", 5, ItemInstance.Carried);
        G.OpenTopPanel("craft");
        G.SelectCraftRecipe("knife");
        G.CraftBatch = 2;
        var recipe = G.CraftRecipe;
        Assert.That(recipe, Is.EqualTo("knife"), "起点：选中一条配方");
        var cut = Ctx.RenderComponent<CraftOverlay>();
        var fiber = S.Items.Where(i => i.ItemId == "fiber").Sum(i => i.Count);
        ClickOpens(cut.Find("[data-pt=help-badge]"), "camp", "craft");

        G.CloseHelp();
        Assert.That((G.Panel, G.CraftRecipe, G.CraftBatch), Is.EqualTo(("craft", recipe, 2)), "回同一制作页，草稿保留");
        Assert.That(S.Items.Where(i => i.ItemId == "fiber").Sum(i => i.Count), Is.EqualTo(fiber));
        Assert.That(S.Items.Any(i => i.ReservedBy != null), Is.False, "没预留");
    }

    // ───────────── D8-02：遮罩在上时角标不接受输入 ─────────────

    /// <summary>
    /// D8「后台遮罩时角标不接受用户输入」：火堆菜单开着时主行动进行（中央进度遮罩）——角标置灰，会话入口也拒绝、不打开说明。
    /// 配对：退出行动、遮罩撤下后同一角标可点并打开说明。
    /// </summary>
    [Test]
    public void D8_02_ProgressMask_BadgeBlocked_PairAfterExit()
    {
        G.OpenFireMenu();
        Ok(E.Start(S, ActionRequest.Wait(30)));
        G.Notify();
        var cut = Ctx.RenderComponent<FireMenu>();
        var b = cut.Find("[data-pt=help-badge]");
        Assert.That(b.HasAttribute("disabled"), Is.True, "遮罩期间置灰");
        G.OpenHelpBadge("camp", "fire", true);
        Assert.That(G.Panel, Is.EqualTo(GameSession.FireMenuPanel), "会话入口同样不接受");

        Ok(E.Cancel(S));
        G.Notify();
        cut.Render();
        b = cut.Find("[data-pt=help-badge]");
        Assert.That(b.HasAttribute("disabled"), Is.False, "配对：遮罩撤下后可点");
        b.Click();
        Assert.That((G.Panel, G.HelpTopic, G.HelpEntry), Is.EqualTo(("help", "camp", "fire")));
    }

    /// <summary>
    /// D8：居中局部盘（煅烧木炭投料盘）开着时它的遮罩盖住四轨上的加工菜单——菜单里的角标置灰；盘自己的角标可点。
    /// 配对：收盘后菜单角标恢复可点。
    /// </summary>
    [Test]
    public void D8_02_DiskMask_PanelBadgeBlocked_PopBadgeLive_PairAfterClose()
    {
        E.CreateItems(S, "wood", 4, ItemInstance.Carried);
        G.OpenFireMenu();
        G.OpenPop("charcoal", S.Ground, "fc-charcoal");
        Assert.That(G.DiskMaskShown, Is.True, "起点：局部盘遮罩亮着");
        var menu = Ctx.RenderComponent<FireMenu>();
        var pops = Ctx.RenderComponent<ActionPops>();
        Assert.That(menu.Find("[data-pt=help-badge]").HasAttribute("disabled"), Is.True, "被盘遮罩盖住的菜单角标置灰");
        Assert.That(pops.Find("[data-pt=help-badge]").HasAttribute("disabled"), Is.False, "盘自己的角标可点");

        G.ClosePop();
        menu.Render();
        Assert.That(menu.Find("[data-pt=help-badge]").HasAttribute("disabled"), Is.False, "配对：收盘后恢复");
    }

    // ───────────── D8-02／Q1045-02：无条目或无阅读权限的界面无角标 ─────────────

    /// <summary>
    /// D8「没匹配到玩家当前可读条目的界面省去角标」：所指条目在系统说明里不可读（目录里没有）时角标不出；
    /// 配对：同一主题下可读的条目照常出角标。
    /// </summary>
    [Test]
    public void D8_02_UnreadableEntry_NoBadge_PairReadable()
    {
        var none = Ctx.RenderComponent<HelpBadge>(ps => ps.Add(p => p.Target, "x").Add(p => p.Topic, "camp").Add(p => p.Entry, "no-such-entry"));
        Assert.That(none.FindAll("[data-pt=help-badge]"), Is.Empty);
        var noTopic = Ctx.RenderComponent<HelpBadge>(ps => ps.Add(p => p.Target, "x").Add(p => p.Topic, "no-such-topic").Add(p => p.Entry, (string?)null));
        Assert.That(noTopic.FindAll("[data-pt=help-badge]"), Is.Empty);

        var ok = Ctx.RenderComponent<HelpBadge>(ps => ps.Add(p => p.Target, "x").Add(p => p.Topic, "camp").Add(p => p.Entry, "craft"));
        Assert.That(ok.FindAll("[data-pt=help-badge]"), Has.Count.EqualTo(1), "配对：可读条目出角标");
        var list = Ctx.RenderComponent<HelpBadge>(ps => ps.Add(p => p.Target, "x").Add(p => p.Topic, "camp").Add(p => p.Entry, (string?)null));
        Assert.That(list.Find("[data-pt=help-badge]").GetAttribute("aria-label"), Is.EqualTo("查看制作、营地与烹饪说明"),
            "只定位主题列表时 {帮助主题} 写主题名（Q1045 表「制作、营地与烹饪」主题列表）");
    }

    /// <summary>
    /// Q1045-02「战斗…不新增同一方形问号」：进入战斗后属性页、固定的状态说明都不出角标（战斗中系统说明另走战斗菜单原入口）。
    /// 配对：战斗前同一属性页有角标。
    /// </summary>
    [Test]
    public void Q1045_02_InBattle_NoBadge_PairBefore()
    {
        S.Stats.Set(StatId.Energy, 1);
        var attr = Ctx.RenderComponent<AttrDetail>(ps => ps.Add(p => p.Page, "stat:energy"));
        Assert.That(attr.FindAll("[data-pt=help-badge]"), Has.Count.EqualTo(1), "配对：战斗前有");

        var w = E.DebugSpawnEnemy(S, "shambler", "camp");
        Assert.That(E.DebugStartBattle(S, new[] { w.Id }, GameEngine.FearEncounter), Is.True, "起点：进入战斗");
        G.Notify();
        G.PinStatus("low_energy", 10, 20);
        attr.Render();
        var st = Ctx.RenderComponent<StatusPop>();
        Assert.That(attr.FindAll("[data-pt=help-badge]"), Is.Empty, "战斗中属性页无角标");
        Assert.That(st.FindAll("[data-pt=help-badge]"), Is.Empty, "战斗中状态说明无角标");
        G.OpenHelpBadge("body", "stat-energy");
        Assert.That(G.Panel, Is.Not.EqualTo("help"), "会话入口同样不开");
    }

    // ───────────── D42-01：序章沿原引导 ─────────────

    /// <summary>
    /// D42-01（S15「2026-11-20 D42 序章沿原引导」）：用角标看说明再退出，序章任务册（已完成任务、当前主目标、建议）一概不变——
    /// 不新增场景跳转或完成判定。完成判定仍由真实事件达成（配对：B13dCompletionTests 里 PRO06「找到水源」由到访溪流＋实际取水完成）。
    /// </summary>
    [Test]
    public void D42_01_BadgeHelp_NoPrologueChange()
    {
        var tasks = S.Prologue.Tasks.Keys.OrderBy(x => x).ToArray();
        var objective = S.Prologue.ObjectiveId;
        var sugg = S.Prologue.Suggestions.ToArray();
        var loc = S.CurrentLocation;
        MapJs();
        var cut = Ctx.RenderComponent<GameScreen>();
        cut.InvokeAsync(() => G.OpenTopPanel("map"));
        cut.Find("[data-pt=help-badge][data-help-target=map]").Click();
        Assert.That(G.Panel, Is.EqualTo("help"), "起点：说明打开");
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        cut.InvokeAsync(() => cut.Instance.OnKey("Escape"));
        Assert.That(G.Panel, Is.EqualTo("map"), "回到地图");
        Assert.That(S.Prologue.Tasks.Keys.OrderBy(x => x).ToArray(), Is.EqualTo(tasks));
        Assert.That((S.Prologue.ObjectiveId, S.CurrentLocation), Is.EqualTo((objective, loc)));
        Assert.That(S.Prologue.Suggestions.ToArray(), Is.EqualTo(sugg));
        Assert.That(GameEngine.TaskDone(S, "PRO06"), Is.False, "「找到水源」不因查看完成");
    }
}
