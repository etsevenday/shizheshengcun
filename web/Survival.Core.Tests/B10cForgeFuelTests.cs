using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 开发计划 v0.9 B10c：策划提交 8098c4a 答复 Q112 选 A——锻炉每份配方额外燃料木炭1，N 份扣 N（N 是配方执行份数，不是成品件数）；
/// 原料炭 m×N + 燃料炭 N = 总炭 (m+1)×N，合计校验、一次预留、成功一次核销；取消整批返料；旧在办不追溯；火堆煅烧与拆解预算不受影响。
/// 验收 A10 WS-Q112-01—04、workshop-adjudications.json forgeBatchFuel 三个算例。
/// </summary>
public class B10cForgeFuelTests : TestBase
{
    private static ActionRequest Craft(string id, int batch = 1, string? requestId = null)
    {
        var r = ActionRequest.Craft(id, null, null, batch);
        r.RequestId = requestId;
        return r;
    }


    /// <summary>
    /// 新局、学会全部蓝图、营地建成全部工坊、制造10级；清掉开局里可能有的相关材料，只放 give 的数量在营地地面。
    /// B35a2a（S14 Q799）：fuel 为营地锻炉本座燃料库存（只造起点；玩家实际经“添加燃料”投入，见 B35a2aStationFuelTests）。
    /// </summary>
    private GameState Forge(int fuel, params (string id, int n)[] give)
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        E.DebugBuildAllWorkshops(s);
        s.Skills["crafting"].Level = 10;
        var ids = new[] { "charcoal", "iron_ore", "steel", "spring", "leather", "fastener" };
        s.Items.RemoveAll(i => ids.Contains(i.ItemId));
        foreach (var (id, n) in give) E.CreateItems(s, id, n, s.CurrentLocation);
        if (fuel > 0) E.DebugStationFuel(s, "forge", "charcoal", fuel);
        return s;
    }

    private static int Reserved(GameState s, string itemId) => s.Items.Where(i => i.ItemId == itemId && i.ReservedBy != null).Sum(i => i.Count);

    private int Stock(GameState s) => E.StationFuelTotal(s, "camp", "forge", "charcoal");
    private int Held(GameState s) => E.StationFuelReserved(s, "camp", "forge", "charcoal");

    private static RecipeConfig Rc(string id) => Cfg.Recipes.Single(r => r.Id == id);

    /// <summary>workshop-adjudications.json forgeBatchFuel 三个算例 + 公式（分账函数与预览同源）。</summary>
    [Test]
    public void WS_Q112_00_AdjudicationExamples_Split()
    {
        Assert.That(GameEngine.RecipeItemSplit(Rc("make_steel"), "charcoal", 1), Is.EqualTo((1, 1, 2)));
        Assert.That(GameEngine.RecipeItemSplit(Rc("make_steel"), "charcoal", 3), Is.EqualTo((3, 3, 6)));
        Assert.That(GameEngine.RecipeItemSplit(Rc("make_spring"), "charcoal", 3), Is.EqualTo((0, 3, 3)));
        Assert.That(GameEngine.RecipeItemSplit(Rc("make_guard_sword"), "charcoal", 3), Is.EqualTo((0, 3, 3)), "锻炉装备单份输出1件，做3份燃料3");

        // 所有带燃料的配方都是锻炉、每份木炭1；锻炉配方都带燃料（appliesToStation forge）
        Assert.That(Cfg.Recipes.Where(r => r.Fuel.Count > 0 && !r.Id.StartsWith("ex_")).Select(r => r.Station).Distinct(), Is.EqualTo(new[] { "forge" }), "B16 陶壳的陶窑燃料另计");
        Assert.That(Cfg.Recipes.Where(r => r.Station == "forge").All(r => r.Fuel.Count == 1 && r.Fuel["charcoal"] == 1), Is.True);

        // B35a2a 改起点（S14 Q799：燃料从本座库存取）：原地面木炭6（原料3＋燃料3）改为地面原料木炭3＋锻炉库存3
        var s = Forge(3, ("iron_ore", 9), ("charcoal", 3));
        var note = E.Preview(s, Craft("make_steel", 3)).Notes.Single(n => n.StartsWith("执行3份配方"));
        // B35b（S14／S08 2026-11-18 B35b Q946 B）：右栏注记删“原料木炭3＋燃料木炭3＝共6”混算与设施名需求句，只留“每份耗木炭1”；执行份数与成品保留
        Assert.That(note, Is.EqualTo("执行3份配方 · 成品钢材6 · 每份耗木炭1"));
        Assert.That(note, Does.Not.Contain("每批"));
        var t = Forge(3, ("steel", 3));   // B35a2a 改起点（Q799）：原地面木炭3改为锻炉库存3
        Assert.That(E.Preview(t, Craft("make_spring", 3)).Notes, Has.Some.EqualTo("执行3份配方 · 成品弹簧6 · 每份耗木炭1"), "Q946 B：原“燃料木炭3（原料无木炭）”混算写法撤");
        // B35b（S14 2026-11-14 B35 次要 Q597 A）：份数不再拼进按钮，按钮写“开始制作（{同源预计耗时}）”（完整断言见 B35bCraftButtonTests）
        Assert.That(E.Preview(t, Craft("make_spring", 3)).ConfirmText, Does.StartWith("开始制作（").And.Not.Contain("×3份"));
    }

    /// <summary>
    /// WS-Q112-01 → B35a2a 改写（S14 Q799「原Inputs仅从原合法原料来源取；原Fuel仅从本设施已投入、未被其他批预留的库存取」，例 make_steel 铁矿×3＋原料木炭×1，另从锻炉库存预留木炭×1）：
    /// 原料从地面预留、燃料从锻炉库存按 N 预留；完成正好核销一次，产物=单份输出×N。
    /// </summary>
    [Test]
    public void WS_Q112_01_SteelAndSpring_ConsumeExactly()
    {
        var s = Forge(1, ("iron_ore", 3), ("charcoal", 1));
        Start(s, Craft("make_steel"));
        Assert.That((Reserved(s, "charcoal"), Held(s), Stock(s)), Is.EqualTo((1, 1, 1)), "地面原料炭1预留；锻炉库存1其中预留1");
        Run(s);
        Assert.That((Count(s, "charcoal"), Count(s, "iron_ore"), Count(s, "steel"), Stock(s), Held(s)), Is.EqualTo((0, 0, 2, 0, 0)));

        s = Forge(3, ("iron_ore", 9), ("charcoal", 3));
        Start(s, Craft("make_steel", 3));
        Assert.That(s.Main!.BatchCount, Is.EqualTo(3));
        Assert.That(s.Main.Label, Is.EqualTo("制作钢材×3份"));
        Assert.That((Reserved(s, "charcoal"), Reserved(s, "iron_ore"), Held(s)), Is.EqualTo((3, 9, 3)));
        Run(s);
        Assert.That(Count(s, "charcoal") + Count(s, "iron_ore") + Stock(s), Is.EqualTo(0));
        Assert.That(Count(s, "steel"), Is.EqualTo(6), "产物按份数×单份输出，不按产物数反推燃料");

        s = Forge(3, ("steel", 3));
        Start(s, Craft("make_spring", 3));
        Assert.That((Reserved(s, "charcoal"), Held(s)), Is.EqualTo((0, 3)), "弹簧无原料炭，只预留锻炉库存3");
        Run(s);
        Assert.That(Count(s, "steel") + Stock(s), Is.EqualTo(0));
        Assert.That(Count(s, "spring"), Is.EqualTo(6));
    }

    /// <summary>
    /// WS-Q112-02 → B35a2a 改写（S14 Q799「只有随身木炭×1、锻炉无库存时，即便原料够仍因本炉燃料不足不能开工」、B35-Q799-01；Q942 B／Q905 B 不足句「燃料不足，先添加{燃料名}。」）：
    /// 包／地面里的炭不算燃料；库存不够整批拒绝、什么都不扣不预留；多余库存不被占。
    /// </summary>
    [Test]
    public void WS_Q112_02_CombinedCheck_RejectWhole()
    {
        var s = Forge(0, ("iron_ore", 9), ("charcoal", 6));
        var before = SaveSerializer.Serialize(s);
        Assert.That(E.CanStart(s, Craft("make_steel", 3)), Is.EqualTo("燃料不足，先添加木炭。"), "地面木炭6不能当燃料");
        Assert.That(E.Start(s, Craft("make_steel", 3)).Ok, Is.False);
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "拒绝时无先扣料、无预留");

        // 库存2、做3份：差1仍整批拒绝；做2份可以
        var t = Forge(2, ("steel", 3));
        Assert.That(E.CanStart(t, Craft("make_spring", 3)), Is.EqualTo("燃料不足，先添加木炭。"));
        Assert.That(E.CanStart(t, Craft("make_spring", 2)), Is.Null);

        // 燃料够、矿不够：原料原句
        var u = Forge(3, ("iron_ore", 8), ("charcoal", 3));
        Assert.That(E.CanStart(u, Craft("make_steel", 3)), Is.EqualTo("缺少铁矿料（8/9）"));   // 原料原句「缺少{物名}（{有}/{需}）」，物名取配置 iron_ore「铁矿料」
        Assert.That(Held(u), Is.EqualTo(0));

        // 多余库存不被占：库存5做3份只预留3，可用2
        var v = Forge(5, ("iron_ore", 9), ("charcoal", 3));
        Start(v, Craft("make_steel", 3));
        Assert.That((Stock(v), Held(v), E.StationFuelFree(v, "camp", "forge", "charcoal")), Is.EqualTo((5, 3, 2)));
        Run(v);
        Assert.That((Stock(v), Held(v)), Is.EqualTo((2, 0)));
    }

    /// <summary>
    /// WS-Q112-03 → B35a2a 改写（S14 Q906 B「取消／取走原料导致原加工不再继续时，未消耗燃料只解除对应预留，仍留原设施燃料库存」；B35-Q799-02 取消不既退地面又补库存）：
    /// 预览/改数量/非法 N 不扣；取消原料回当地地面、燃料留在锻炉库存只解锁；重复 requestId 与完成后推进不双扣。
    /// </summary>
    [Test]
    public void WS_Q112_03_PreviewIllegalCancelIdempotent()
    {
        var s = Forge(3, ("iron_ore", 9), ("charcoal", 3));
        var before = SaveSerializer.Serialize(s);
        foreach (var n in new[] { 1, 2, 3, 4 }) E.Preview(s, Craft("make_steel", n));
        Assert.That(E.Preview(s, Craft("make_steel", 4)).Ok, Is.False, "超过材料上限拒绝");
        foreach (var n in new[] { 0, -1 })
        {
            Assert.That(E.CanStart(s, Craft("make_steel", n)), Does.Contain("正整数"), "N≤0 拒绝、不静默改成1");
            Assert.That(E.Start(s, Craft("make_steel", n)).Ok, Is.False);
        }
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "预览、改数量、非法 N 都不扣不预留");

        // 重复 requestId：第二次不再预留
        Start(s, Craft("make_steel", 3, "q112-r1"));
        Assert.That(E.Start(s, Craft("make_steel", 3, "q112-r1")).Ok, Is.True, "重放视为已受理");
        Assert.That((Reserved(s, "charcoal"), Held(s)), Is.EqualTo((3, 3)));

        // 推进一段后取消：矿9＋原料炭3回营地地面、解除预留；锻炉燃料3留在库存只解锁（不退地面）；时间不退；没有钢材
        var t0 = s.GameMinute;
        E.Advance(s);
        E.Advance(s);
        Assert.That(s.GameMinute, Is.GreaterThan(t0));
        var t1 = s.GameMinute;
        Assert.That(E.Cancel(s).Ok, Is.True);
        Assert.That(s.Main, Is.Null);
        Assert.That(s.GameMinute, Is.EqualTo(t1), "不返已耗时间");
        Assert.That((Count(s, "charcoal", "camp"), Count(s, "iron_ore", "camp"), Stock(s), Held(s)), Is.EqualTo((3, 9, 3, 0)));
        Assert.That(Reserved(s, "charcoal") + Reserved(s, "iron_ore"), Is.EqualTo(0));
        Assert.That(Count(s, "steel"), Is.EqualTo(0), "无半成品");

        // 重新开工完成后：只核销一次，继续推进/重放同一完成不再扣
        Start(s, Craft("make_steel", 3, "q112-r2"));
        Run(s);
        Assert.That((Count(s, "steel"), Stock(s)), Is.EqualTo((6, 0)));
        E.DebugStationFuel(s, "forge", "charcoal", 4);
        Assert.That(E.Start(s, Craft("make_steel", 3, "q112-r2")).Ok, Is.True, "同一请求重放");
        Assert.That(s.Main, Is.Null, "重放不再开工");
        Steps(s, 3);
        Assert.That(Stock(s), Is.EqualTo(4), "完成重放不双扣库存");
        Assert.That(Count(s, "steel"), Is.EqualTo(6), "不双发产物");
    }

    /// <summary>
    /// WS-Q112-04 → B35a2a 改写：进行中制作的燃料预留存读档往返不变、完成只核销一次（原“旧在办只预留原料”的模拟由 60→61 迁移取代，见 B35a2aStationFuelTests）；
    /// 火堆煅烧仍按 Q111（不吃锻炉规则）；拆解预算按标准配方材料价值、不含燃料炭。
    /// </summary>
    [Test]
    public void WS_Q112_04_LegacySnapshot_FireAndSalvageUnchanged()
    {
        var s = Forge(3, ("iron_ore", 9), ("charcoal", 3));
        Start(s, Craft("make_steel", 3));
        var t = SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);
        Assert.That((t.Main!.BatchCount, Held(t), Stock(t)), Is.EqualTo((3, 3, 3)), "读档后本行动燃料预留仍在");
        Run(t);
        Assert.That((Count(t, "steel"), Count(t, "charcoal"), Stock(t), Held(t)), Is.EqualTo((6, 0, 0, 0)));

        // 火堆煅烧：仍是 fire_charcoal 被动进程（木4→炭3），不是配方、没有锻炉燃料
        Assert.That(Cfg.Recipes.Any(r => r.Outputs.ContainsKey("charcoal")), Is.False);
        Assert.That(Cfg.Recipes.Where(r => r.Fuel.Count > 0 && !r.Id.StartsWith("ex_")).All(r => r.Station == "forge"), Is.True);
        var f = New();
        f.Items.RemoveAll(i => i.ItemId == "wood" || i.ItemId == "charcoal");
        E.CreateItems(f, "wood", 8, "camp");
        Assert.That(E.DoInstant(f, InstantRequest.LoadCharcoal()).Ok, Is.True);
        Assert.That(E.DoInstant(f, InstantRequest.LoadCharcoal()).Ok, Is.True);
        var fac = f.Locations["camp"].Facility;
        fac.FireLit = true;
        fac.FuelMinutes = 60;
        var end = f.GameMinute + 60;
        while (f.GameMinute < end)
        {
            StopIfBattle(f);
            if (f.Main == null) Start(f, ActionRequest.Wait(60));
            E.Advance(f);
        }
        if (f.Main != null) E.Cancel(f);
        Assert.That(Count(f, "charcoal"), Is.EqualTo(6), "两批并行各出3炭");
        Assert.That(fac.FuelMinutes, Is.EqualTo(0), "并行不倍扣：火堆只烧 60 分钟燃料");

        // 拆解预算：可自制锻炉装备的 recipeValue = 配方原料价值（不含燃料炭）
        var mv = Cfg.Equipment.Salvage.MaterialValues;
        foreach (var rc in Cfg.Recipes.Where(r => r.Station == "forge" && r.Group == "equipment"))
        {
            var outId = rc.Outputs.Keys.Single();
            var def = E.SalvageDef(outId);
            Assert.That(def, Is.Not.Null, outId);
            var ingredients = rc.Inputs.Sum(kv => (mv.TryGetValue(kv.Key, out var v) ? v : 0) * kv.Value);
            Assert.That(def!.RecipeValue, Is.EqualTo(ingredients), $"{outId} 拆解预算不含燃料炭");
        }
    }
}
