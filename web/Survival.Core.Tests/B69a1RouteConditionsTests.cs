using Newtonsoft.Json.Linq;
using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 批次 B69a1 路线「通行条件」分项（内核）。规则来源：S02 §D36「按真实公开通行条件分项」；S14 D36-01；02 Q1080 按 A
/// （每个门槛一行用原条件句、已满足接「（已满足）」、“或”沿「以下任一：」再分行；只有“探索某地 N%”且该地点是当前地点时可定位）；
/// 次要口径①—⑥按 A（开发记录 B69a1）。
/// 期望原句出处：探索句「把{地点}探索到{N}%（现在{M}%）」＝ Q1080 题干原例与原 GateBlockedReason 原句；地牢里「在本次地牢里把{地点}探索到{N}%（现在{M}%）」同原句；
/// 事实句＝ S02「Q30B 完整门槛契约」factLabels 原句（下面按原文抄成字面量）；地点名按 A08 地名（农野荒地、溪流浅滩、旧公路、检查哨、废弃村庄、营门、营区广场、营区工坊、墓门缓冲、捐献仓）。
/// 门槛结构按 gate-contract：field25＝农野荒地探索≥25；QMAP01＝(首战胜利 或 旧档等效) 且 来客路线 且 到访村庄；from_explore100／instance_from_explore100 锚数据原 from；
/// register＝营门登记边 (登记授权 或 已登记)，其余营区边 只看已登记。
/// </summary>
public class B69a1RouteConditionsTests : TestBase
{
    // factLabels 原句（S02 Q30B、A08 公开原因）
    private const string TutorialWon = "赢下第一场战斗（荒地的游荡尸）";
    private const string CampRoute = "在临时营地与来客程望交谈，得知营区路线";
    private const string Authorized = "在营门向值守登记员办理登记";
    private const string HubRegistered = "完成营区登记（在营门办理登记后走到营区广场）";

    private static string Line(RouteConditionRow r) => MapCopy.ConditionText(r);
    private static string[] Lines(IEnumerable<RouteConditionRow> rows) => rows.Select(Line).ToArray();

    private EdgeConfig Edge(GameEngine e, string a, string b) =>
        e.Config.Edges.Single(x => (x.A == a && x.B == b) || (x.A == b && x.B == a));

    /// <summary>站在 at（探索 atProgress%），far 已到访且探索 100%：两地之间的边从 far 一端揭示（S03「100% 揭示表列外出边」）。</summary>
    private GameState StandWithRevealed(GameEngine e, string at, int atProgress, string far)
    {
        var s = e.NewGame(12345);
        e.DebugLegacyStory(s);
        s.SuppressEnemyApproach = true;
        e.DebugTeleport(s, far);
        e.DebugSetProgress(s, far, 100);
        e.DebugTeleport(s, at);
        e.DebugSetProgress(s, at, atProgress);
        return s;
    }

    // ───────────── 探索行与定位（Q1080 A、次要口径⑤） ─────────────

    /// <summary>
    /// Q1080 A：相邻未开通的溪流浅滩（门槛 field25），人在农野荒地探索 10%——一行原句「把农野荒地探索到25%（现在10%）」、未满足，
    /// 是当前地点所以可定位到农野荒地。路线区的出发拒绝原整句不变（原 GateBlockedReason 行为不改）。
    /// </summary>
    [Test]
    public void ExploreRow_CurrentLocation_Locatable()
    {
        var s = StandWithRevealed(E, "field", 10, "stream");
        Assert.That(E.AdjacentLocked(s).Select(x => x.Target), Does.Contain("stream"), "前提：溪流浅滩路线已揭示、未开通");
        var r = E.MapRouteOf(s, "stream");
        Assert.That(r.Conditions, Is.Not.Null);
        Assert.That(r.Conditions!.Count, Is.EqualTo(1));
        var row = r.Conditions[0];
        Assert.That((Line(row), row.Met, row.LocateNode, row.AnyOf), Is.EqualTo(("把农野荒地探索到25%（现在10%）", false, (string?)"field", (List<RouteConditionRow>?)null)));
        Assert.That(r.Blocked, Is.EqualTo("路线未开通，需要：把农野荒地探索到25%（现在10%）"), "出发拒绝沿用原整句");
    }

    /// <summary>
    /// 次要口径⑤：只有当前地点的探索行可定位。GT02 原例：旧公路—检查哨（from_explore100 锚旧公路），人站在检查哨（100%）看旧公路——
    /// 行是「把旧公路探索到100%（现在40%）」，旧公路不是当前地点，不给定位；配对：人到旧公路再看检查哨，同一行可定位到旧公路。
    /// </summary>
    [Test]
    public void ExploreRow_OtherLocation_TextOnly_PairedWithHere()
    {
        var s = New();
        s.SuppressEnemyApproach = true;
        E.DebugTeleport(s, "m02_checkpoint");
        E.DebugSetProgress(s, "m02_checkpoint", 100);
        E.DebugSetProgress(s, "m01_road", 40);
        // 检查哨 100% 揭示通往旧公路的边；旧公路这端 40%（锚点未到 100，不开）
        var at = E.MapRouteOf(s, "m01_road");
        Assert.That(at.Conditions!.Count, Is.EqualTo(1));
        Assert.That((Line(at.Conditions[0]), at.Conditions[0].LocateNode), Is.EqualTo(("把旧公路探索到100%（现在40%）", (string?)null)));

        E.DebugTeleport(s, "m01_road");
        E.DebugSetProgress(s, "m01_road", 40);
        var back = E.MapRouteOf(s, "m02_checkpoint");
        Assert.That(back.Conditions!.Count, Is.EqualTo(1));
        Assert.That((Line(back.Conditions[0]), back.Conditions[0].LocateNode), Is.EqualTo(("把旧公路探索到100%（现在40%）", (string?)"m01_road")));
    }

    /// <summary>次要口径⑤「地牢内同类也算」：本次地牢的房间探索行（instance_from_explore100）人在锚点房间时同样可定位。</summary>
    [Test]
    public void ExploreRow_DungeonInstance_Locatable()
    {
        var s = StandWithRevealed(E, "d01_01", 30, "d01_02");
        Assert.That(s.DungeonInstances.ContainsKey("d01"), Is.True, "前提：已到达地牢房间、有本代实例");
        var rows = E.RouteConditions(s, Edge(E, "d01_01", "d01_02"));
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((Line(rows[0]), rows[0].Met, rows[0].LocateNode), Is.EqualTo(("在本次地牢里把墓门缓冲探索到100%（现在30%）", false, (string?)"d01_01")));
    }

    /// <summary>S02 §D36「已解除的阻断不继续显示为阻断」、次要口径④：探索够了门槛开通——不再有通行条件，路线区可出发、没有拦截。</summary>
    [Test]
    public void Opened_NoConditions()
    {
        var s = StandWithRevealed(E, "field", 10, "stream");
        Assert.That(E.MapRouteOf(s, "stream").Conditions, Is.Not.Null, "配对：未开通时有通行条件");
        E.DebugSetProgress(s, "field", 25);
        Assert.That(E.EdgeOpen(s, Edge(E, "field", "stream")), Is.True, "前提：field25 已满足并锁存");
        Assert.That(E.RouteConditions(s, Edge(E, "field", "stream")), Is.Empty, "已开通路线不显示通行条件");
        var r = E.MapRouteOf(s, "stream");
        Assert.That((r.Adjacent, r.Blocked, r.Conditions), Is.EqualTo((true, (string?)null, (List<RouteConditionRow>?)null)));
    }

    // ───────────── 多门槛、已满足、同句去重（Q1080 A、次要口径③⑥） ─────────────

    /// <summary>
    /// QMAP01（废弃村庄—旧公路）：完整新局首战未胜、未得来客路线，人在村庄（已到访、100%）——三行：首战（两种事实同一原句只列一行）、来客路线、
    /// 「到访过废弃村庄（已满足）」。得来客路线后那一行变「（已满足）」，路线仍未开；首战胜利后开通，通行条件消失。
    /// </summary>
    [Test]
    public void QMAP01_ThreeRows_MetSuffix_Dedup_ThenOpens()
    {
        var n = NewStory();
        n.Story.TutorialTriggered = true;
        n.SuppressEnemyApproach = true;
        E.DebugTeleport(n, "village");
        E.DebugSetProgress(n, "village", 100);
        var edge = Edge(E, "village", "m01_road");
        Assert.That(E.EdgeRevealed(n, edge) && !E.EdgeOpen(n, edge), Is.True, "前提：已揭示、未开通");
        var rows = E.RouteConditions(n, edge);
        Assert.That(rows.Count, Is.EqualTo(3), "首战胜利与旧档等效同一原句，只列一行");
        Assert.That(Lines(rows), Is.EqualTo(new[] { TutorialWon, CampRoute, "到访过废弃村庄" + "（已满足）" }));
        Assert.That(rows.Select(r => r.Met), Is.EqualTo(new[] { false, false, true }));
        Assert.That(rows.All(r => r.LocateNode == null), Is.True, "事实与到访行只显示文字");

        E.DebugMapFact(n, "camp_route_known");
        Assert.That(E.EdgeOpen(n, edge), Is.False, "前提：首战未胜，仍未开");
        Assert.That(Lines(E.RouteConditions(n, edge)), Is.EqualTo(new[] { TutorialWon, CampRoute + "（已满足）", "到访过废弃村庄（已满足）" }));

        n.Story.TutorialWon = true;
        E.RefreshGates(n);
        Assert.That(E.EdgeOpen(n, edge), Is.True);
        Assert.That(E.RouteConditions(n, edge), Is.Empty);
    }

    /// <summary>
    /// Q1080 A「"或"条件沿「以下任一：」」：营门—营区广场（register 的登记边分支）未办登记——一行「以下任一：」，下分两行原句，各自未满足、不可定位；
    /// 城市层原因行（楼栋视图）与路线区同一份。
    /// </summary>
    [Test]
    public void Register_Boundary_AnyOfGroup()
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, "h01_gate");
        ReadDialogues(s);
        var r = E.MapRouteOf(s, "h02_square");
        Assert.That(r.Conditions!.Count, Is.EqualTo(1));
        var g = r.Conditions[0];
        Assert.That(Line(g), Is.EqualTo("以下任一："));
        Assert.That(g.AnyOf, Is.Not.Null);
        Assert.That(g.AnyOf!.Count, Is.EqualTo(2));
        Assert.That(Lines(g.AnyOf), Is.EqualTo(new[] { Authorized, HubRegistered }));
        Assert.That(g.AnyOf.Select(x => (x.Met, x.LocateNode)), Is.EqualTo(new[] { (false, (string?)null), (false, (string?)null) }));

        var b = E.CityOverviewOf(s, "h02_square")!.Buildings.Single(x => x.NodeId == "h02_square");
        Assert.That(b.Conditions!.Count, Is.EqualTo(1));
        Assert.That(Lines(b.Conditions[0].AnyOf!), Is.EqualTo(new[] { Authorized, HubRegistered }), "城市层原因行同一份");
        Assert.That(b.Blocked, Does.StartWith("需要：以下任一："), "原因原句不变（悬停、读屏沿用）");
    }

    /// <summary>
    /// 次要口径⑥「只读适用的 if 分支」：营区广场—营区工坊（register 的非登记边分支）只列「完成营区登记…」一行，不列登记授权，也不把 edgeRole 这类结构判断单列。
    /// </summary>
    [Test]
    public void Register_NonBoundary_OnlyApplicableBranch()
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, "h02_square");
        ReadDialogues(s);
        Assert.That(s.Progress.Flags.Contains("hub_registered"), Is.False, "前提：未登记");
        var rows = E.RouteConditions(s, Edge(E, "h02_square", "h03_workshop"));
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((Line(rows[0]), rows[0].Met, rows[0].AnyOf), Is.EqualTo((HubRegistered, false, (List<RouteConditionRow>?)null)));
    }

    /// <summary>城市层：人在营门，远处工坊没有已知内部路（道路未发现）——不是门槛挡路，没有通行条件；配对见 <see cref="Register_Boundary_AnyOfGroup"/>。</summary>
    [Test]
    public void City_RoadUnknown_NoConditions()
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, "h01_gate");
        ReadDialogues(s);
        s.Locations["h03_workshop"].Discovered = true;
        var b = E.CityOverviewOf(s, "h02_square")!.Buildings.Single(x => x.NodeId == "h03_workshop");
        Assert.That((b.Blocked, b.Conditions), Is.EqualTo(("道路未发现", (List<RouteConditionRow>?)null)));
        Assert.That(E.MapRouteOf(s, "h03_workshop").Conditions, Is.Null);
    }

    // ───────────── D36-01：两项公开门槛＋一项隐藏条件（测试配置造） ─────────────

    /// <summary>测试配置：field25 改成 (农野荒地探索≥25) 且 (来客路线事实) 且 (没有公开原句的事实 b69a1_hidden)。</summary>
    private static GameEngine HiddenConfigEngine()
    {
        var j = JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "config.v0.6.json")));
        var gate = (JObject)((JArray)j["map"]!["gates"]!).First(g => (string)g["id"]! == "field25")!;
        gate["predicate"] = JObject.Parse("{\"op\":\"and\",\"args\":[{\"op\":\"exploreAtLeast\",\"node\":\"field\",\"value\":25,\"scope\":\"campaign\"},{\"op\":\"fact\",\"key\":\"camp_route_known\"},{\"op\":\"fact\",\"key\":\"b69a1_hidden\"}]}");
        var cfg = ConfigLoader.FromJson(j.ToString(), validate: false);
        Assert.That(cfg.Map.FactLabels.ContainsKey("b69a1_hidden"), Is.False, "前提：隐藏条件没有公开原句");
        return new GameEngine(cfg);
    }

    /// <summary>
    /// S14 D36-01：同段两项已公开门槛＋一项隐藏条件——只显示两项公开门槛的实际状态（隐藏条件不单列）；探索行是当前地点可定位，事实行无对象只显示文字。
    /// 逐项满足后该行变「（已满足）」、不再给定位；两项公开都满足而隐藏条件未满足时仍未开通，两行都写已满足；隐藏条件满足后开通，通行条件消失（门槛解除后不记为阻断）。
    /// </summary>
    [Test]
    public void D36_01_TwoPublicOneHidden()
    {
        var e = HiddenConfigEngine();
        var s = StandWithRevealed(e, "field", 10, "stream");
        var edge = Edge(e, "field", "stream");
        Assert.That(e.EdgeRevealed(s, edge) && !e.EdgeOpen(s, edge), Is.True, "前提：已揭示、未开通");
        var rows = e.MapRouteOf(s, "stream").Conditions!;
        Assert.That(rows.Count, Is.EqualTo(2), "隐藏条件不单列");
        Assert.That(Lines(rows), Is.EqualTo(new[] { "把农野荒地探索到25%（现在10%）", CampRoute }));
        Assert.That(rows.Select(r => (r.Met, r.LocateNode)), Is.EqualTo(new[] { (false, (string?)"field"), (false, (string?)null) }));

        e.DebugMapFact(s, "camp_route_known");
        rows = e.MapRouteOf(s, "stream").Conditions!;
        Assert.That(Lines(rows), Is.EqualTo(new[] { "把农野荒地探索到25%（现在10%）", CampRoute + "（已满足）" }));

        e.DebugSetProgress(s, "field", 30);
        Assert.That(e.EdgeOpen(s, edge), Is.False, "隐藏条件未满足，仍未开通");
        rows = e.MapRouteOf(s, "stream").Conditions!;
        Assert.That(Lines(rows), Is.EqualTo(new[] { "把农野荒地探索到25%（现在30%）（已满足）", CampRoute + "（已满足）" }));
        Assert.That(rows.All(r => r.Met && r.LocateNode == null), Is.True, "已满足的探索行不再给定位");

        e.DebugMapFact(s, "b69a1_hidden");
        Assert.That(e.EdgeOpen(s, edge), Is.True);
        var open = e.MapRouteOf(s, "stream");
        Assert.That((open.Adjacent, open.Conditions), Is.EqualTo((true, (List<RouteConditionRow>?)null)));
    }

    /// <summary>有门槛却一项公开原句都没有（只剩隐藏条件）：给原兜底句「暂不开放」一行，不留空。</summary>
    [Test]
    public void OnlyHidden_FallbackLine()
    {
        var e = HiddenConfigEngine();
        var s = StandWithRevealed(e, "field", 30, "stream");
        e.DebugMapFact(s, "camp_route_known");
        // 两项公开都已满足：仍列两行已满足（不是兜底句）
        Assert.That(e.RouteConditions(s, Edge(e, "field", "stream")).Count, Is.EqualTo(2));

        var j = JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "config.v0.6.json")));
        var gate = (JObject)((JArray)j["map"]!["gates"]!).First(g => (string)g["id"]! == "field25")!;
        gate["predicate"] = JObject.Parse("{\"op\":\"fact\",\"key\":\"b69a1_hidden\"}");
        var e2 = new GameEngine(ConfigLoader.FromJson(j.ToString(), validate: false));
        var s2 = StandWithRevealed(e2, "field", 30, "stream");
        var rows = e2.RouteConditions(s2, Edge(e2, "field", "stream"));
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That((Line(rows[0]), rows[0].Met, rows[0].LocateNode), Is.EqualTo(("暂不开放", false, (string?)null)));
    }
}
