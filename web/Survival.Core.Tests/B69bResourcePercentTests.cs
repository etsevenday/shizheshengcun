using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B69b R362（S05 §2026-11-20 D37、S14 验收 D37-01—D37-03、02 Q1082 A／Q1083 A）：资源卡「资源{p}%」「补给恢复{r}%」与预估「本次消耗{d}%」。
/// 期望值是策划案验收表与 D37 取整规则的字面数（50%、33.3%、16.6%、25%、&lt;0.1%、0%／100%、去尾 .0），不从引擎读。
/// </summary>
public class B69bResourcePercentTests : TestBase
{
    protected override bool NoEnemyApproach => true;

    private const string Berries = "berries";   // 树林边缘野果丛：上限 6、日补 3、每次 2（D37-01 例子同一组数）

    private GameState AtNode(GameEngine e, GameState s, string node)
    {
        e.DebugMapTeleport(s, node);
        if (s.Locations[node].Progress < 100) e.DebugSetProgress(s, node, 100);
        for (var k = 0; k < 64 && e.DialogueLocked(s); k++) e.AckDialogue(s, e.CurrentDialogueLine(s)!.LineId);
        return s;
    }

    private GameState At(string node) => AtNode(E, New(), node);

    // ───────────── D37 取整（纯函数） ─────────────

    /// <summary>
    /// S05 D37：p＝100×存量／K，正值不足 0.1% 写「&lt;0.1%」，其余向下取至最多一位小数；真实空／满 0%／100%，去尾 .0；K 不大于 0 不算。
    /// </summary>
    [TestCase(3, 6, "50")]      // D37-01：上限 6、现存 3
    [TestCase(2, 6, "33.3")]    // D37-01：本次扣 2
    [TestCase(1, 6, "16.6")]    // D37-01：完成后余 1（向下取，不是 16.7）
    [TestCase(5, 20, "25")]     // D37-02：2000 毫升上限装 500 毫升（同分母份数）
    [TestCase(0, 6, "0")]       // 真实空
    [TestCase(6, 6, "100")]     // 真实满
    [TestCase(1, 2000, "<0.1")] // 正值不足 0.1%
    [TestCase(1, 1000, "0.1")]  // 恰好 0.1% 不写 <0.1
    [TestCase(999, 1000, "99.9")] // 不满不进位成 100
    [TestCase(1, 8, "12.5")]
    public void D37_PercentText_Rounding(int part, int whole, string expected) =>
        Assert.That(GameEngine.PercentText(part, whole), Is.EqualTo(expected));

    [Test]
    public void D37_PercentText_NoCap_NotComputed()
    {
        Assert.That(GameEngine.PercentText(1, 0), Is.Null, "K 为 0 不计算（D37「只有有限且 K 大于 0」）");
        Assert.That(GameEngine.PercentText(3, 6), Is.Not.Null, "对照：K 大于 0 才算");
    }

    // ───────────── D37-01 野果丛 ─────────────

    /// <summary>
    /// D37-01：上限 6、当前 3、本次扣 2：卡面「资源50%」、预估「本次消耗33.3%」；原补给可补 3 份「补给恢复50%」；正常完成「资源16.6%」。
    /// 读卡与预估不改账；补给照原 00:00 时点入库存（不因读取提前补）。
    /// </summary>
    [Test]
    public void D37_01_Berries_Stock_Consume_Refill()
    {
        var s = At("woods");
        var r = E.Resource(Berries);
        Assert.That(s.Resources[Berries].Discovered, Is.True, "起点：野果丛已发现");
        s.Resources[Berries].Available = 3;

        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("资源50%", false)));
        Assert.That(E.ResourceRefillLine(s, r), Is.EqualTo("补给恢复50%"));
        var p = E.Preview(s, ActionRequest.Gather(Berries));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.ConsumeText, Is.EqualTo("本次消耗33.3%"));
        Assert.That(p.ConsumePercent, Is.EqualTo("33.3%"));
        Assert.That(s.Resources[Berries].Available, Is.EqualTo(3), "读卡面与预估不改库存");

        Start(s, ActionRequest.Gather(Berries));
        Assert.That(E.ResourceCardStock(s, r).Badge, Is.EqualTo("资源50%"), "在办时本次预留仍算存量（Q260）");
        Run(s);
        Assert.That(s.Main, Is.Null);
        Assert.That(s.Resources[Berries].Available, Is.EqualTo(1), "库存仍按原规则扣 2");
        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("资源16.6%", false)));
        Assert.That(E.ResourceRefillLine(s, r), Is.EqualTo("补给恢复50%"), "余 1 时原补给仍可加 3 份");
        Assert.That(E.ResourceRefillLine(s, r), Does.Not.Contain("小时"), "不写剩几小时刷新");

        // 补给照原时点：过 00:00 才入库存（1＋3＝4 → 66.6%）
        AdvanceTo(s, At(Clock.Day(s.GameMinute) + 1, 0, 30));
        Assert.That(s.Resources[Berries].Available, Is.EqualTo(4));
        Assert.That(E.ResourceCardStock(s, r).Badge, Is.EqualTo("资源66.6%"));
    }

    /// <summary>D37「满时省去补给增量」：满库存不写补给恢复（对照：缺口小于日补时只写实际能加入的量）。</summary>
    [Test]
    public void D37_Refill_FullOmitted_PartialIsActualAmount()
    {
        var s = At("woods");
        var r = E.Resource(Berries);
        s.Resources[Berries].Available = 6;
        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("资源100%", false)));
        Assert.That(E.ResourceRefillLine(s, r), Is.Null, "满时省去补给增量");
        s.Resources[Berries].Available = 5;
        Assert.That(E.ResourceRefillLine(s, r), Is.EqualTo("补给恢复16.6%"), "缺 1 份只按实际能加入的 1 份算（不是日补 3 份）");
        s.Resources[Berries].Available = 0;
        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("资源0%", true)), "日补资源真实空写 0%、灰显");
        Assert.That(E.ResourceRefillLine(s, r), Is.EqualTo("补给恢复50%"));
    }

    /// <summary>
    /// 变异补测（ResourcePercent.cs:52）：D37「r＝原补给规则按当前账能加入的实量」，原 00:00 补给补到不超过「上限−预留」（S05 搜集案 04/05「补充上限按可用＋已预留计算」）。
    /// 野果丛现存 4、开工扣 2 进预留：可用 2、预留 2，原补给只能再加 6−2−2＝2 份 →「补给恢复33.3%」（不是日补 3 份的 50%）；卡面存量含本次预留「资源66.6%」。
    /// </summary>
    [Test]
    public void D37_Refill_CappedByReserved()
    {
        var s = At("woods");
        var r = E.Resource(Berries);
        s.Resources[Berries].Available = 4;
        Start(s, ActionRequest.Gather(Berries));
        Assert.That((s.Resources[Berries].Available, s.Resources[Berries].Reserved), Is.EqualTo(((int?)2, 2)), "起点：可用 2、预留 2");
        Assert.That(GameEngine.RefillUnits(r, s.Resources[Berries]), Is.EqualTo(2));
        Assert.That(E.ResourceRefillLine(s, r), Is.EqualTo("补给恢复33.3%"));
        Assert.That(E.ResourceCardStock(s, r).Badge, Is.EqualTo("资源66.6%"));
    }

    /// <summary>
    /// 变异补测（ResourcePercent.cs:50）：D37 表「有限、不补给的件数资源…无恢复量」——不补的（非日补池，哪怕配置写了日补数）补给量 0；
    /// 没有上限的（D37「只有有限且 K 大于 0 才计算」）补给量 0。对照：日补且有上限的按实量（缺 3 份补 3）。
    /// </summary>
    [Test]
    public void D37_RefillUnits_NonRefillOrNoCap_Zero()
    {
        var finite = new Survival.Core.Config.ResourceConfig { PoolMode = Survival.Core.Config.PoolModes.Finite, Cap = 40, DailyRefill = 5 };
        Assert.That(GameEngine.RefillUnits(finite, new ResourceState { Available = 10 }), Is.EqualTo(0), "不补的件数资源无恢复量");
        var noCap = new Survival.Core.Config.ResourceConfig { PoolMode = Survival.Core.Config.PoolModes.Renewable, Cap = null, DailyRefill = 3 };
        Assert.That(GameEngine.RefillUnits(noCap, new ResourceState { Available = 1 }), Is.EqualTo(0), "无上限不计算");
        var renew = new Survival.Core.Config.ResourceConfig { PoolMode = Survival.Core.Config.PoolModes.Renewable, Cap = 6, DailyRefill = 3 };
        Assert.That(GameEngine.RefillUnits(renew, new ResourceState { Available = 3 }), Is.EqualTo(3), "对照：日补有上限，缺 3 补 3（D37-01）");
    }

    /// <summary>
    /// D37「只有有限且 K 大于 0 才计算百分比」：测试账户把野果丛上限改成 0——卡面不写「资源…%」、没有补给恢复、预估没有本次消耗。
    /// 对照见 D37_01（上限 6 时三处都有）。
    /// </summary>
    [Test]
    public void D37_ZeroCap_NoPercent()
    {
        var cfg = LoadConfig();
        cfg.Resources.Single(x => x.NodeId == Berries).Cap = 0;
        var e = new GameEngine(cfg);
        var s = e.NewGame(12345);
        e.DebugLegacyStory(s);
        s.SuppressEnemyApproach = true;
        AtNode(e, s, "woods");
        s.Resources[Berries].Available = 3;
        var r = e.Resource(Berries);
        Assert.That(e.ResourceCardStock(s, r).Badge, Does.Not.StartWith("资源"));
        Assert.That(e.ResourceRefillLine(s, r), Is.Null);
        var p = e.Preview(s, ActionRequest.Gather(Berries));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.ConsumeText, Is.Null);
    }

    // ───────────── Q1082 A 非百分比几类 ─────────────

    /// <summary>
    /// Q1082 A：有限不补的有存量写「资源{p}%」（去「·不补」），耗尽沿「搜空不补」；地牢本代箱有存量写「资源{p}%」（去「本代剩余」），耗尽沿「本代已搜空」；
    /// 一次性箱沿「可搜1次」「已搜空」；无限沿「无限」。这些都没有补给恢复。
    /// </summary>
    [Test]
    public void Q1082_NonPercentKinds_KeepOldWords()
    {
        var s = New();
        var bottles = E.Resource("w34_depot_bottles");   // 有限不补，上限 40
        s.Resources[bottles.NodeId].Available = 10;
        Assert.That(E.ResourceCardStock(s, bottles), Is.EqualTo(("资源25%", false)));
        s.Resources[bottles.NodeId].Available = 0;
        Assert.That(E.ResourceCardStock(s, bottles), Is.EqualTo(("搜空不补", true)));
        Assert.That(E.ResourceRefillLine(s, bottles), Is.Null);

        var box = E.Resource("d05_04_cache0");   // 地牢本代箱，上限 2
        s.Resources[box.NodeId].Available = 1;
        Assert.That(E.ResourceCardStock(s, box), Is.EqualTo(("资源50%", false)));
        s.Resources[box.NodeId].Available = 0;
        Assert.That(E.ResourceCardStock(s, box), Is.EqualTo(("本代已搜空", true)));
        Assert.That(E.ResourceRefillLine(s, box), Is.Null);

        var locker = E.Resource("village_weapon_locker");   // 一次性箱
        Assert.That(E.ResourceCardStock(s, locker), Is.EqualTo(("可搜1次", false)));
        Assert.That(E.ResourceRefillLine(s, locker), Is.Null);

        var canal = E.Resource("w12_canal_water");   // 无限水源
        Assert.That(E.ResourceCardStock(s, canal), Is.EqualTo(("无限", false)));
        Assert.That(E.ResourceRefillLine(s, canal), Is.Null);
    }

    // ───────────── D37-02 有限水源 ─────────────

    /// <summary>
    /// D37-02：有限水源测试账户上限 2,000 毫升，实际计划装 500 毫升（空水瓶）时「本次消耗25%」；满瓶不能启动；
    /// 无限水源只有实际计划可装量（装入行）和「无限」，没有本次消耗。测试账户：把一处蓄水池上限改成 20 份（每份 100 毫升）。
    /// </summary>
    [Test]
    public void D37_02_FiniteWater_Consume25_FullBlocked_UnlimitedNone()
    {
        var cfg = LoadConfig();
        cfg.Resources.Single(x => x.NodeId == "w16_service_cistern").Cap = 20;
        var e = new GameEngine(cfg);
        var s = e.NewGame(12345);
        e.DebugLegacyStory(s);
        s.SuppressEnemyApproach = true;
        AtNode(e, s, "w16_service");
        s.Resources["w16_service_cistern"].Available = 20;
        var cistern = e.Resource("w16_service_cistern");
        Assert.That(e.ResourceCardStock(s, cistern), Is.EqualTo(("资源100%", false)));

        var bottle = e.CreateItems(s, "water_bottle", 1, ItemInstance.Carried).Single();
        var p = e.Preview(s, ActionRequest.DrawWater(cistern.NodeId, bottle.InstanceId));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.WaterFillLine, Is.EqualTo("装入空水瓶：预计500毫升"));
        Assert.That(p.ConsumeText, Is.EqualTo("本次消耗25%"));

        var nopick = e.Preview(s, ActionRequest.Gather(cistern.NodeId));
        Assert.That(nopick.Ok, Is.False, "未选容器不能开工");
        Assert.That(nopick.ConsumeText, Is.Null, "缺完整选择不显示本次消耗");

        bottle.LiquidId = "dirty_water";
        bottle.LiquidMl = 500;
        Assert.That(e.CanStart(s, ActionRequest.DrawWater(cistern.NodeId, bottle.InstanceId)), Is.EqualTo("容器已满。"), "满瓶不能启动");
        Assert.That(e.Preview(s, ActionRequest.DrawWater(cistern.NodeId, bottle.InstanceId)).ConsumeText, Is.Null);

        var t = At("stream");
        var jug = E.CreateItems(t, "ration_canteen", 1, ItemInstance.Carried).Single();
        var u = E.Preview(t, ActionRequest.DrawWater("water", jug.InstanceId));
        Assert.That(u.Ok, Is.True, u.Reason);
        Assert.That(u.WaterFillLine, Is.EqualTo("装入分量水壶：预计2000毫升"), "无限水源仍显示实际计划可装量");
        Assert.That(u.ConsumeText, Is.Null, "无限水源没有耗用百分比");
        Assert.That(E.ResourceCardStock(t, E.Resource("water")).Badge, Is.EqualTo("无限"));
    }

    // ───────────── D37-03 一次性箱、唯一领取、清理与探索 ─────────────

    /// <summary>D37-03：一次性箱确定消耗本代唯一一次时「本次消耗100%」，耗尽后「已搜空」、没有恢复条。</summary>
    [Test]
    public void D37_03_Cache_Consume100_ThenEmpty_NoRefill()
    {
        var s = At("village");
        var r = E.Resource("village_weapon_locker");
        var p = E.Preview(s, ActionRequest.Gather(r.NodeId));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.ConsumeText, Is.EqualTo("本次消耗100%"));
        Start(s, ActionRequest.Gather(r.NodeId));
        Run(s);
        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("已搜空", true)));
        Assert.That(E.ResourceRefillLine(s, r), Is.Null, "一次性箱耗尽后没有恢复条");
        Assert.That(E.Preview(s, ActionRequest.Gather(r.NodeId)).ConsumeText, Is.Null, "不能开工不写本次消耗");
    }

    /// <summary>D37-03：本局唯一领取沿原「可领取」「已领取」，无恢复、无本次消耗。</summary>
    [Test]
    public void D37_03_CampaignClaim_KeepsClaimedState()
    {
        const string quarry = "w03_quarry_blueprints";
        var s = At("w03_quarry");
        var r = E.Resource(quarry);
        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("可领取", false)));
        var p = E.Preview(s, ActionRequest.Gather(quarry));
        Assert.That(p.Ok, Is.True, p.Reason);
        Assert.That(p.ConsumeText, Is.Null, "唯一领取是独立账户，不写本次消耗");
        Start(s, ActionRequest.Gather(quarry));
        Run(s);
        Assert.That(E.ResourceCardStock(s, r), Is.EqualTo(("已领取", true)));
        Assert.That(E.ResourceRefillLine(s, r), Is.Null);
    }

    /// <summary>D37-03：S04 清理次数与 S03 探索度不受资源百分比影响——采集不动清理次数与探索度，清理与探索预估没有本次消耗。</summary>
    [Test]
    public void D37_03_ClearAndExplore_Unaffected()
    {
        var s = At("woods");
        var (charges0, _) = E.ClearChargesAt(s, "woods");
        var progress0 = s.Locations["woods"].Progress;
        s.Resources[Berries].Available = 6;
        Start(s, ActionRequest.Gather(Berries));
        Run(s);
        Assert.That(E.ClearChargesAt(s, "woods").charges, Is.EqualTo(charges0), "采集不扣清理次数");
        Assert.That(s.Locations["woods"].Progress, Is.EqualTo(progress0), "采集不动探索度");
        var c = E.Preview(s, ActionRequest.Clear());
        Assert.That(c.Ok, Is.True, c.Reason);
        Assert.That(c.ConsumeText, Is.Null, "清理不写资源百分比");
        Assert.That(c.ClearCharges, Is.EqualTo(charges0), "清理仍按自己的次数");

        var f = New();
        E.DebugMapTeleport(f, "field");
        ReadDialogues(f);
        Assert.That(f.Locations["field"].Progress, Is.LessThan(100), "起点：荒地还能探索");
        var x = E.Preview(f, ActionRequest.Explore());
        Assert.That(x.Ok, Is.True, x.Reason);
        Assert.That(x.ConsumeText, Is.Null, "探索不写资源百分比");
    }
}
