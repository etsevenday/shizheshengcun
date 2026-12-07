using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Survival.Core.Config;

namespace Survival.Core.Tests;

/// <summary>
/// v0.6 结构化配置必须与策划交付的 v0.2 数值、交互与地图扩展 v0.3 整合配置、卡片统一与设施烹饪 v0.4 增量配置，
/// 以及人物与战斗修订参考 v0.6（基线 v0.5）参考配置逐项一致；v0.6 替换的旧数值改为对照 v0.6。
/// </summary>
public class ConfigTests : TestBase
{
    private static JObject Load(string name) =>
        JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, name)));

    private static JObject V02() => Load("config.v0.2.json");
    private static JObject V03() => Load("design.v0.3.json");
    private static JObject V04() => Load("design.v0.4.json");
    private static JObject V05() => Load("design.v0.5.json");
    private static JObject V06() => Load("design.v0.6.json");

    /// <summary>v0.4 增量里改过的食物（如熟块根改名“烤熟块根”）不再按 v0.2 原值核对。</summary>
    private static HashSet<string> ChangedByV04() =>
        new(V04()["foodChanges"]!.Where(f => (string)f["operation"]! == "update_existing").Select(f => (string)f["id"]!));

    // ───────────── B56 契约覆盖旧资产（M1079；b53a-q928-q929-water-100ml.json，S10 文首 B53a Q929）：水每份 100 毫升、100 克、补水 6、堆 100，
    // 锅每份 100；水煮／复煮耗水 1000；配方与资源点水份数×5 保持原真实毫升（preserveOtherActualMlAcrossRecipesResourcesLootTradeTasksBudget）。
    // 旧资产（v0.2—v0.6）其他字段照旧逐项比对，只有下列水量字段改对照 B56 字面量。
    private static bool IsWater(string id) => id is "dirty_water" or "clean_water";

    /// <summary>B56 契约 unit：{ ml 100, grams 100, baseHydration 6, waterStackMax 100 }。</summary>
    private const int B56WaterMl = 100, B56WaterGrams = 100, B56WaterStack = 100;
    private const double B56WaterHydration = 6;

    /// <summary>B56 契约 foodProcesses：水煮／复煮每次耗水 1000 毫升。</summary>
    private static readonly Dictionary<string, int> B56WaterCostMl = new() { ["boil_root"] = 1000, ["boil_meat"] = 1000, ["reboil_cooked_meat"] = 1000 };

    /// <summary>B56 契约 recipeWaterConversions：配方水份数新值（inputNew／outputNew）。</summary>
    private static readonly Dictionary<string, int> B56RecipeWater = new()
    {
        ["make_antiviral_cure"] = 10, ["make_disinfectant"] = 5, ["make_saline"] = 5, ["make_herb_extract"] = 5,
        ["ex_tablet_water"] = 20, ["ex_cartridge_water"] = 20, ["ex_hardtack"] = 5, ["ex_stew_portion"] = 10, ["ex_emergency_tonic"] = 5, ["ex_station_water"] = 20,
    };

    /// <summary>B56（M1079 资源点水产出×5，保持原真实毫升）：v0.2 资源里出水的两个点的新产出。</summary>
    private static readonly Dictionary<string, Dictionary<string, int>> B56ResourceOutputs = new()
    {
        ["water"] = new() { ["dirty_water"] = 10 },                        // 原脏水2份（1000毫升）
        ["supply_box"] = new() { ["canned_food"] = 2, ["clean_water"] = 5 }, // 原净水1份（500毫升）
    };

    /// <summary>旧资产里的水份数换成 B56 新值（配方按契约表，其他字段原样）。</summary>
    private static Dictionary<string, int> B56Recipe(string recipeId, Dictionary<string, int> old) =>
        old.ToDictionary(kv => kv.Key, kv => IsWater(kv.Key) && B56RecipeWater.TryGetValue(recipeId, out var n) ? n : kv.Value);

    private static GameConfig Fresh() =>
        ConfigLoader.FromJson(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "config.v0.6.json")), validate: false);

    [Test]
    public void LoadsAndValidates()
    {
        Assert.That(ConfigLoader.Validate(Cfg), Is.Empty);
        Assert.That(Cfg.CombatEnabled, Is.True, "用户 2026-10-26 拍板：直接开启，不做开关");
        Assert.That(Cfg.Items, Has.Count.EqualTo(19 + 26 + 1 + 70 + 61 + 1 + 2 + 1 + 1), "B61a1 改期望：新增水瓶 water_bottle（S10 D6、A07 D6）；BM5b2 腐败物（Q610）；B22b 绿/蓝野外修补包（Q168）；v0.4 的19种加 v0.6 新增武器、弹药、尸体、肉、药与原料，加 v1.0 活性物质，加 B4 物理目录 70 件（A07/A12 physicalItems）与新装备 61 件（27 武器 + 34 防具饰品衣物），加 B7c 护拳绑带（Q64）");
        // B11（R33，A08）：v3 地图 143 节点（world 62、city_building 14、dungeon 67）、180 边（172 双向、8 单向出口）
        Assert.That(Cfg.Locations, Has.Count.EqualTo(143));
        Assert.That(Cfg.Edges, Has.Count.EqualTo(180));
        Assert.That(Cfg.Resources, Has.Count.EqualTo(16 + 4 + 96 + 47 + 6), "新增武器柜、旧储物柜、医药补给箱、废弃冷藏箱；B12 并入 v3 的 96 条增量资源（R36）；B13b 补 47 条恢复来源（R129）；B13c 补 6 个旧 d03 唯一箱（R130）");
        Assert.That(Cfg.Recipes, Has.Count.EqualTo(5 + 5 + 3 + 1 + 1 + 56 + 26 + 5 + 19 + 1 + 5 + 1 + 2 + 3), "B22c 晾制架建造与晾制果干/肉干（Q170）；B22b 绿/蓝野外修补包配方（Q168）；B22e 新增野外固定火堆（Q173）；B17 新增安全屋基础/屋内床垫/屋内火堆与陶窑、固定净水台建造；B16 新增 19 条与现场小修；新增木矛、木弓、箭矢、工具维护、病毒特效药；v1.0 新增金属矛、弩、弩矢；B4 拆解装备；B7c 护拳绑带（Q64，营区登记默认知识）；B10 新装备配方 56、材料加工链 26、工坊建造 5");
    }

    // ───────────── v0.2–v0.4 未被 v0.6 替换的部分 ─────────────

    [Category("DesignSync")]
    [Test]
    public void Items_MatchV02()
    {
        var changed = ChangedByV04();
        foreach (var j in V02()["items"]!)
        {
            var it = Cfg.Items.Single(i => i.Id == (string)j["id"]!);
            if (changed.Contains(it.Id)) continue;
            Assert.That(it.Name, Is.EqualTo((string)j["name"]!), it.Id);
            // B56 改期望：水 100 克、堆 100（B56 契约覆盖 v0.2 的 500 克、堆 20）
            Assert.That(it.WeightGrams, Is.EqualTo(IsWater(it.Id) ? B56WaterGrams : (int)j["weightGrams"]!), it.Id);
            Assert.That(it.StackMax, Is.EqualTo(IsWater(it.Id) ? B56WaterStack : (int)j["stackMax"]!), it.Id);
            Assert.That(it.ShelfLifeMinutes, Is.EqualTo((int?)j["shelfLifeMinutes"]), it.Id);
        }
    }

    [Category("DesignSync")]
    [Test]
    public void ItemEffects_MatchV02_WithV06Scaling()
    {
        var a = V02()["itemActions"]!;
        double Use(string id, Func<ItemUseConfig, double> f) => f(Cfg.Items.Single(i => i.Id == id).Use!);
        // B56 改期望：每份 100 毫升补水 6（B56 契约 unit.baseHydration，覆盖 v0.2 每份 500 毫升补水 30；30×100／500＝6）
        Assert.That((double)a["cleanWaterHydration"]! * B56WaterMl / 500, Is.EqualTo(B56WaterHydration), "旧资产 500 毫升 30 按毫升折算即 6");
        Assert.That(Use("clean_water", u => u.Hydration), Is.EqualTo(B56WaterHydration));
        Assert.That(Use("dirty_water", u => u.Hydration), Is.EqualTo(B56WaterHydration));
        Assert.That(Use("canned_food", u => u.Satiety), Is.EqualTo((double)a["cannedFoodSatiety"]!));
        Assert.That(Use("berry", u => u.Satiety), Is.EqualTo((double)a["berrySatiety"]!));
        Assert.That(Use("berry", u => u.Hydration), Is.EqualTo((double)a["berryHydration"]!));
        Assert.That(Use("cooked_root", u => u.Satiety), Is.EqualTo((double)a["cookedRootSatiety"]!));
        Assert.That(Use("cooked_root", u => u.Morale), Is.EqualTo((double)a["cookedRootMorale"]!));
        // v0.6 §02：绷带基础恢复 5→1（×0.2），再乘医疗公式 1×(1+0.02L)
        var bandageAct = V06()["actions"]!.Single(x => (string)x["id"]! == "bandage");
        Assert.That(Use("bandage", u => u.Health), Is.EqualTo((double)a["bandageHealth"]! * (double)V06()["stateScale"]!["oldHealthAndEnergyConversionFactor"]!).Within(1e-9));
        Assert.That(Use("bandage", u => u.Health), Is.EqualTo(Formula.Num((string)bandageAct["healthFormula"]!, 0)));
        Assert.That(Cfg.ItemActions.BandageCooldownMinutes, Is.EqualTo((int)a["bandageCooldownMinutes"]!));
        Assert.That(Cfg.ItemActions.BandageCooldownMinutes, Is.EqualTo((int)bandageAct["healthCooldownMinutes"]!));
        Assert.That(Cfg.ItemActions.DiarrheaMinutes, Is.EqualTo((int)a["diarrheaMinutes"]!));
        Assert.That(Cfg.ItemActions.DiarrheaExtraHydrationPerHour, Is.EqualTo((double)a["diarrheaExtraHydrationPerHour"]!));
        var tools = V02()["toolEffects"]!;
        Assert.That(Cfg.Items.Single(i => i.Id == "stone_knife").LegacyMaxDurability, Is.EqualTo((int)tools["stone_knife"]!["maxDurability"]!), "旧档迁移用旧满耐久保持成色");
        Assert.That(Cfg.Items.Single(i => i.Id == "hatchet").LegacyMaxDurability, Is.EqualTo((int)tools["hatchet"]!["maxDurability"]!));
        Assert.That(Cfg.ToolEffects.SuccessfulActionWear, Is.EqualTo((int)tools["successfulActionWear"]!));
        Assert.That(Cfg.Resources.Single(r => r.NodeId == "wood").ToolBonus!.OutputMultiplier, Is.EqualTo((int)tools["hatchet"]!["woodOutput"]!));
        Assert.That(Cfg.Resources.Single(r => r.NodeId == "field_fiber").ToolBonus!.BaseMinutesOverride, Is.EqualTo((int)tools["stone_knife"]!["fiberBaseMinutes"]!));
        Assert.That(Cfg.Resources.Single(r => r.NodeId == "woods_fiber").ToolBonus!.BaseMinutesOverride, Is.EqualTo((int)tools["stone_knife"]!["fiberBaseMinutes"]!));
    }

    [Category("DesignSync")]
    [Test]
    public void Resources_MatchV02_HazardsScaledByV06()
    {
        var env = V06()["survivalRecovery"]!["environmentalGatherDamageOverrides"]!;
        foreach (var j in V02()["resources"]!)
        {
            var r = Cfg.Resources.Single(x => x.NodeId == (string)j["nodeId"]!);
            Assert.That(r.LocationId, Is.EqualTo((string)j["locationId"]!), r.NodeId);
            Assert.That(r.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), r.NodeId);
            Assert.That(r.Cap, Is.EqualTo((int?)j["cap"]), r.NodeId);
            Assert.That(r.DailyRefill, Is.EqualTo((int)j["dailyRefill"]!), r.NodeId);
            Assert.That(r.PoolMode, Is.EqualTo((string)j["poolMode"]!), r.NodeId);
            var reveal = (int)j["revealAt"]!;
            if (reveal < 0) Assert.That(r.RevealOnVisit, Is.True, r.NodeId);
            else Assert.That(r.RevealAt, Is.EqualTo(reveal), r.NodeId);
            var outs = ((JObject)j["outputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value);
            // B56 改期望：出水点水份数×5（M1079，保持原真实毫升），其他点仍对照 v0.2
            if (B56ResourceOutputs.TryGetValue(r.NodeId, out var b56)) outs = b56;
            Assert.That(r.Outputs, Is.EquivalentTo(outs), r.NodeId);
            Assert.That(r.Hazard?.Probability ?? 0, Is.EqualTo((double)j["hazardProbability"]!), r.NodeId + " 概率不变");
            var old = (double)j["hazardHealthLoss"]!;
            var expect = old == 0 ? 0 : r.NodeId == "wood" ? (double)env["wood"]! : r.NodeId == "misc_box" ? (double)env["misc_box"]! : (double)env["scrapyard"]!;
            Assert.That(r.Hazard?.HealthLoss ?? 0, Is.EqualTo(expect), r.NodeId + " 环境伤害按 v0.6 改值");
            if (old > 0) Assert.That(r.Hazard!.HealthLoss, Is.EqualTo(old * 0.2).Within(1e-9), r.NodeId + " 即旧值×0.2");
        }
    }

    [Category("DesignSync")]
    [Test]
    public void Recipes_MatchV02()
    {
        var retired = new[] { "boil", "cook" };
        foreach (var id in retired) Assert.That(Cfg.Recipes.Any(r => r.Id == id), Is.False, $"{id} 已改为设施自动加工");
        foreach (var j in V02()["recipes"]!)
        {
            if (retired.Contains((string)j["id"]!)) continue;
            var r = Cfg.Recipes.Single(x => x.Id == (string)j["id"]!);
            Assert.That(r.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), r.Id);
            Assert.That(r.Inputs, Is.EquivalentTo(((JObject)j["inputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value)), r.Id);
            Assert.That(r.Outputs, Is.EquivalentTo(((JObject)j["outputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value)), r.Id);
            Assert.That(r.FacilityResult, Is.EqualTo((string?)j["facilityResult"]), r.Id);
            var cats = j["catalysts"]!.Select(x => (string)x!).ToList();
            Assert.That(r.Catalysts, Is.EquivalentTo(cats), r.Id);
        }
    }

    [Category("DesignSync")]
    [Test]
    public void EdgesAndLocations_MatchV02()
    {
        var v = V02();
        foreach (var j in v["edges"]!)
        {
            var e = Cfg.Edges.Single(x => x.Id == (string)j["id"]!);
            Assert.That(e.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), e.Id);
            Assert.That(new[] { e.A, e.B }, Is.EquivalentTo(new[] { (string)j["source"]!, (string)j["target"]! }), e.Id);
        }
        foreach (var j in v["locations"]!)
        {
            var l = Cfg.Locations.Single(x => x.Id == (string)j["id"]!);
            Assert.That(l.Name, Is.EqualTo((string)j["name"]!));
            Assert.That(l.InitialProgress, Is.EqualTo((int)j["initialProgress"]!));
            Assert.That(l.IsIndoor, Is.EqualTo((string)j["exposure"]! == "室内"));
        }
    }

    /// <summary>v0.6 §12：全部行为速率、恢复与归零损血改为 v0.6 survivalRates / survivalRecovery。</summary>
    [Category("DesignSync")]
    [Test]
    public void RatesAndRules_MatchV06()
    {
        var v = V06();
        // 系统策划总册 v1.0 Q7（S12 §8）：非战斗负小时率=v0.6×0.8，0 与正向恢复不变；具体新表另由 V10ConfigTests 逐格核对
        static double Q7(double v06) => v06 < 0 ? v06 * 0.8 : v06;
        foreach (var p in ((JObject)v["survivalRates"]!).Properties())
        {
            var r = Cfg.HourlyRates[p.Name];
            Assert.That(r.Satiety, Is.EqualTo(Q7((double)p.Value["satiety"]!)).Within(1e-12), p.Name);
            Assert.That(r.Hydration, Is.EqualTo(Q7((double)p.Value["hydration"]!)).Within(1e-12), p.Name);
            Assert.That(r.Energy, Is.EqualTo(Q7((double)p.Value["energy"]!)).Within(1e-12), p.Name);
            Assert.That(r.Wakefulness, Is.EqualTo(Q7((double)p.Value["wakefulness"]!)).Within(1e-12), p.Name);
            Assert.That(r.Morale, Is.EqualTo(Q7((double)p.Value["morale"]!)).Within(1e-12), p.Name);
        }
        Assert.That(Cfg.HourlyRates.Keys, Is.EquivalentTo(((JObject)v["survivalRates"]!).Properties().Select(p => p.Name)));
        var rec = v["survivalRecovery"]!;
        Assert.That(Cfg.HealthRules.ZeroSatietyPerHour, Is.EqualTo((double)rec["zeroSatietyHealthPerHour"]!));
        Assert.That(Cfg.HealthRules.ZeroHydrationPerHour, Is.EqualTo((double)rec["zeroHydrationHealthPerHour"]!));
        Assert.That(Cfg.HealthRules.ZeroWakefulnessPerHour, Is.EqualTo((double)rec["zeroWakefulnessHealthPerHour"]!));
        Assert.That(Cfg.HealthRules.ZeroEnergyWhileWorkingPerHour, Is.EqualTo((double)v["worldTime"]!["zeroEnergyWorkingHealthPerHour"]!));
        Assert.That(Cfg.HealthRules.ShelteredRestRecoveryPerHour, Is.EqualTo((double)rec["shelteredHealthyHealthRecoveryPerHour"]!));
        Assert.That(Cfg.FacilityEffects.BedExtraSleepEnergyPerHour, Is.EqualTo((double)rec["bedSleepEnergyBonusPerHour"]!));
        Assert.That(Cfg.FacilityEffects.ShelteredCampRestMoralePerHour, Is.EqualTo((double)rec["shelteredRestMoralePerHour"]!));
        Assert.That(Cfg.FacilityEffects.LowMoraleEnergyRecoveryFactor, Is.EqualTo((double)rec["lowMoralePositiveEnergyFactor"]!));
        Assert.That(Cfg.ItemActions.DiarrheaExtraHydrationPerHour, Is.EqualTo((double)rec["diarrheaExtraHydrationPerHour"]!));
        Assert.That(Cfg.Carry.SoftGrams, Is.EqualTo((int)rec["carrySoftKg"]! * 1000));
        Assert.That(Cfg.Carry.HardGrams, Is.EqualTo((int)rec["carryHardKg"]! * 1000));
        // v0.2 求生规则中 v0.6 没改的部分
        var hr = V02()["healthRules"]!;
        Assert.That(Cfg.HealthRules.RecoveryMinSatiety, Is.EqualTo((double)hr["recoveryMinSatiety"]!));
        Assert.That(Cfg.HealthRules.RecoveryMinHydration, Is.EqualTo((double)hr["recoveryMinHydration"]!));
        Assert.That(Cfg.HealthRules.RecoveryMinMorale, Is.EqualTo((double)hr["recoveryMinMorale"]!));
        Assert.That(Cfg.WorkFactors.Night, Is.EqualTo((double)V02()["night_time_factor"]!));
        Assert.That(Cfg.WorkFactors.Cap, Is.EqualTo((double)V02()["time_factor_cap"]!));
        Assert.That(Cfg.Fire.MaxFuelMinutes, Is.EqualTo((int)V02()["facilityEffects"]!["fireMaxFuelMinutes"]!));
    }

    /// <summary>v0.6 §02 stateScale：健康/体力上限20、初值20/18，提醒线 25→5、20→4；其余初值不变。</summary>
    [Category("DesignSync")]
    [Test]
    public void StateScale_MatchV06()
    {
        var sc = V06()["stateScale"]!;
        Assert.That(Cfg.InitialStats.Health, Is.EqualTo((double)sc["initialHealth"]!));
        Assert.That(Cfg.InitialStats.Energy, Is.EqualTo((double)sc["initialEnergy"]!));
        Assert.That(Cfg.InitialStats.Satiety, Is.EqualTo((double)sc["initialSatiety"]!));
        Assert.That(Cfg.InitialStats.Hydration, Is.EqualTo((double)sc["initialHydration"]!));
        Assert.That(Cfg.InitialStats.Wakefulness, Is.EqualTo((double)sc["initialWakefulness"]!));
        Assert.That(Cfg.InitialStats.Morale, Is.EqualTo((double)sc["initialMorale"]!));
        Assert.That(Cfg.StateScale.HealthMax, Is.EqualTo((double)sc["healthMax"]!));
        Assert.That(Cfg.StateScale.EnergyMax, Is.EqualTo((double)sc["energyMax"]!));
        Assert.That(Cfg.Thresholds["health"].Value, Is.EqualTo((double)sc["healthCritical"]!));
        Assert.That(Cfg.Thresholds["health"].Inclusive, Is.True, "健康高危仍为“降至”（含）");
        Assert.That(Cfg.Thresholds["energy"].Value, Is.EqualTo((double)sc["lowEnergyExclusive"]!));
        Assert.That(Cfg.Thresholds["energy"].Inclusive, Is.False, "低体力线仍为“低于”（不含）");
        var old = V02()["thresholds"]!;
        Assert.That(Cfg.Thresholds["health"].Value, Is.EqualTo((double)old["healthCritical"]! * 0.2).Within(1e-9));
        Assert.That(Cfg.Thresholds["energy"].Value, Is.EqualTo((double)old["lowEnergyExclusive"]! * 0.2).Within(1e-9));
        Assert.That(Cfg.Thresholds["satiety"].Value, Is.EqualTo((double)old["satietyWarning"]!), "不缩放");
        Assert.That(Cfg.Thresholds["hydration"].Value, Is.EqualTo((double)old["hydrationWarning"]!), "不缩放");
        Assert.That(Cfg.Thresholds["wakefulness"].Value, Is.EqualTo((double)old["wakefulnessWarning"]!), "不缩放");
        Assert.That(Cfg.Thresholds["morale"].Value, Is.EqualTo((double)old["lowMoraleExclusive"]!), "不缩放");
    }

    [Category("DesignSync")]
    [Test]
    public void StartingConditions_MatchV02()
    {
        var v = V02();
        Assert.That(Cfg.StartingCarried, Is.EquivalentTo(((JObject)v["starting_inventory"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value)));
        // B56 改期望：开局营地净水 2 份（1000 毫升）→ 10 份（M1079 startingCampGround，保持原真实毫升）；其他开局物资仍对照 v0.2
        var ground = ((JObject)v["starting_camp_ground"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value);
        ground["clean_water"] = 10;
        Assert.That(Cfg.StartingCampGround, Is.EquivalentTo(ground));
        var s = New();
        Assert.That(s.GameMinute, Is.EqualTo(480));
        Assert.That(s.CurrentLocation, Is.EqualTo("camp"));
        Assert.That(Count(s, "pot", "carried"), Is.EqualTo(1));
        Assert.That(Count(s, "canned_food", "camp"), Is.EqualTo(2));
        Assert.That(s.Locations["camp"].Facility.FireLit, Is.False);
    }

    [Category("DesignSync")]
    [Test]
    public void LootTables_MatchV03Design()
    {
        var d = (JObject)V03()["lootTables"]!;
        // B11：另有 Q31 新节点的 9 张 q31_* 表（node-expansion-rules.json），旧 8 张不变
        Assert.That(Cfg.LootTables.Keys.Where(k => !k.StartsWith("q31_")), Is.EquivalentTo(d.Properties().Select(p => p.Name)));
        Assert.That(Cfg.LootTables.Keys.Count(k => k.StartsWith("q31_")), Is.EqualTo(9));
        foreach (var p in d.Properties())
        {
            var t = Cfg.LootTables[p.Name];
            Assert.That(t.Version, Is.EqualTo((string)p.Value["version"]!), p.Name);
            var entries = p.Value["entries"]!.ToList();
            Assert.That(t.Entries, Has.Count.EqualTo(entries.Count), p.Name);
            for (var i = 0; i < entries.Count; i++)
            {
                Assert.That(t.Entries[i].ItemId, Is.EqualTo((string?)entries[i]["itemId"]), $"{p.Name}[{i}] 顺序与物品");
                Assert.That(t.Entries[i].Count, Is.EqualTo((int)entries[i]["count"]!), $"{p.Name}[{i}]");
                Assert.That(t.Entries[i].Weight, Is.EqualTo((int)entries[i]["weight"]!), $"{p.Name}[{i}]");
            }
            Assert.That(t.Entries.Sum(x => x.Weight), Is.EqualTo(100), p.Name);
        }
    }

    [Category("DesignSync")]
    [Test]
    public void LocationsClear_MatchV03Design()
    {
        foreach (var j in V03()["locations"]!)
        {
            var l = Cfg.Locations.Single(x => x.Id == (string)j["id"]!);
            Assert.That(l.LootTableId, Is.EqualTo((string)j["lootTableId"]!), l.Id);
            Assert.That(l.Clear.Cap, Is.EqualTo((int)j["clear"]!["cap"]!), l.Id);
            Assert.That(l.Clear.InitialCharges, Is.EqualTo((int)j["clear"]!["initialCharges"]!), l.Id);
            Assert.That(l.Clear.RefillIntervalMinutes, Is.EqualTo((int)j["clear"]!["refillIntervalMinutes"]!), l.Id);
        }
        var v = V03();
        Assert.That(Cfg.Actions.ClearMinutes, Is.EqualTo((int)v["clearAction"]!["baseMinutes"]!));
        Assert.That(Cfg.Actions.ExploreMinutes, Is.EqualTo((int)v["exploreAction"]!["baseMinutes"]!));
        Assert.That(Cfg.Actions.ExploreProgress, Is.EqualTo((int)v["exploreAction"]!["progressDelta"]!));
        Assert.That(Cfg.Actions.WorkActionTypes, Does.Contain("clear"));
    }

    [Category("DesignSync")]
    [Test]
    public void Container_MatchV03Design()
    {
        var v = V03();
        var d = v["containerDefinitions"]!["pot"]!;
        var pot = Cfg.Containers["pot"];
        Assert.That(pot.CapacityMl, Is.EqualTo((int)d["capacityMl"]!));
        Assert.That(pot.UnitMl, Is.EqualTo(B56WaterMl));   // B56 改期望：锅每份 100 毫升（B56 契约 containers.pot 10 份／1000 毫升，覆盖 v0.3 transferQuantumMl 500）
        Assert.That(pot.Accepts, Is.EquivalentTo(d["accepts"]!.Select(x => (string)x!)));
        Assert.That(Cfg.Items.Single(i => i.Id == "pot").ContainerId, Is.EqualTo("pot"));
        Assert.That(Cfg.Items.Single(i => i.Id == "pot").WeightGrams, Is.EqualTo(1000));
        foreach (var id in new[] { "dirty_water", "clean_water" })
            Assert.That(Cfg.Items.Single(i => i.Id == id).UnitVolumeMl, Is.EqualTo(B56WaterMl), id);   // B56 改期望：水每份 100 毫升（B56 契约 unit.ml，原 500）
        var boil = Cfg.Processes.Single(x => x.Id == "boil_water");
        Assert.That(boil.InputId, Is.EqualTo((string)d["boilInputType"]!));
        Assert.That(boil.OutputId, Is.EqualTo((string)d["boilResultType"]!));
        Assert.That(boil.AllowedBatchMl, Does.Contain(pot.UnitMl));
        Assert.That(Cfg.Fire.MaxPots, Is.EqualTo((int)v["facilityEffects"]!["firePotSlots"]!));
        Assert.That(Cfg.Ui.DragThresholdPx, Is.EqualTo((int)v["cardInteraction"]!["dragThresholdPx"]!));
    }

    [Category("DesignSync")]
    [Test]
    public void FoodChanges_MatchV04Delta()
    {
        foreach (var f in V04()["foodChanges"]!)
        {
            var id = (string)f["id"]!;
            var it = Cfg.Items.Single(i => i.Id == id);
            Assert.That(it.Name, Is.EqualTo((string)f["name"]!), id);
            Assert.That(it.WeightGrams, Is.EqualTo((int)f["weightGrams"]!), id);
            Assert.That(it.StackMax, Is.EqualTo((int)f["stackMax"]!), id);
            Assert.That(it.ShelfLifeMinutes, Is.EqualTo((int)f["shelfLifeMinutes"]!), id);
            var fx = f["immediateEffects"]!;
            Assert.That(it.Use!.Satiety, Is.EqualTo((double)fx["satiety"]!), id);
            Assert.That(it.Use.Hydration, Is.EqualTo((double)fx["hydration"]!), id);
            Assert.That(it.Use.Morale, Is.EqualTo((double)fx["morale"]!), id);
            Assert.That(it.Use.Health, Is.EqualTo(0), id + " 健康不直接变化");
            Assert.That(Cfg.ItemActions.UseMinutes, Is.EqualTo((int)f["useMinutes"]!), id);
            Assert.That(Cfg.Actions.RateAliases["use"], Is.EqualTo((string)f["useRateCategory"]!), id);
        }
    }

    /// <summary>火堆与锅（v0.4）；锅食材白名单按 v0.5 §14 新增生肉及两种成品。</summary>
    [Category("DesignSync")]
    [Test]
    public void FireAndPot_MatchV04Delta_PlusMeat()
    {
        var v = V04();
        var fire = v["fire"]!;
        Assert.That(Cfg.Fire.ProcessingSlots, Is.EqualTo((int)fire["processingSlotCount"]!));
        Assert.That(Cfg.Fire.MaxPots, Is.EqualTo((int)fire["maxPots"]!));
        Assert.That(Cfg.Fire.DirectFoodInputIds, Is.EqualTo(fire["directFoodInputIds"]!.Select(x => (string)x!).Append("raw_meat")));
        var keep = v["retain"]!;
        Assert.That(Cfg.Fire.BurnMinutesPerWood, Is.EqualTo((int)keep["fuelMinutesPerWood"]!));
        Assert.That(Cfg.Fire.MaxFuelMinutes, Is.EqualTo((int)keep["fuelCapMinutes"]!));
        Assert.That(Cfg.Fire.IgniteMinutes, Is.EqualTo((int)keep["igniteMinutes"]!));
        var pot = v["pot"]!;
        var ct = Cfg.Containers[Cfg.Items.Single(i => i.Id == (string)pot["itemId"]!).ContainerId!];
        Assert.That(ct.CapacityMl, Is.EqualTo((int)pot["liquidCapacityMl"]!));
        Assert.That(ct.UnitMl, Is.EqualTo(B56WaterMl));   // B56 改期望：锅每份 100 毫升（B56 契约 containers.pot，覆盖 v0.4 transferQuantumMl 500）
        Assert.That(ct.FoodSlots, Is.EqualTo((int)pot["foodSlots"]!), "新增肉类不改变2个食材位");
        Assert.That(ct.Accepts, Is.EquivalentTo(pot["acceptedLiquids"]!.Select(x => (string)x!)));
        Assert.That(ct.StoredFoodIds, Is.EquivalentTo(pot["storedFoodIds"]!.Select(x => (string)x!).Concat(new[] { "raw_meat", "cooked_meat", "boiled_meat" })));
    }

    [Category("DesignSync")]
    [Test]
    public void Processes_MatchV04Delta_PlusV06Meat()
    {
        var d = V04()["processes"]!.ToList();
        var meat = V06()["passiveCookingExtensions"]!.ToList();
        // v1.0 T03 追加烤肉复煮；B10b（Q111）追加火堆煅烧木炭
        Assert.That(Cfg.Processes.Select(p => p.Id), Is.EqualTo(d.Select(x => (string)x["id"]!).Concat(meat.Select(x => (string)x["id"]!)).Concat(new[] { "reboil_cooked_meat", "fire_charcoal", "pot_hardtack", "pot_stew" })), "B16 追加两条锅食谱");
        foreach (var j in d)
        {
            var p = Cfg.Processes.Single(x => x.Id == (string)j["id"]!);
            Assert.That(p.Target, Is.EqualTo((string)j["target"]!), p.Id);
            Assert.That(p.InputId, Is.EqualTo((string)j["inputId"]!), p.Id);
            Assert.That(p.OutputId, Is.EqualTo((string)j["outputId"]!), p.Id);
            Assert.That(p.HeatMinutes, Is.EqualTo((int)j["heatMinutes"]!), p.Id);
            // B56 改期望：水煮耗水 1000（B56 契约 foodProcesses，覆盖 v0.4 的 500）；烧水仍对照 v0.4
            Assert.That(p.WaterCostMl, Is.EqualTo(B56WaterCostMl.TryGetValue(p.Id, out var b56Cost) ? b56Cost : (int?)j["waterCostMl"] ?? 0), p.Id);
            Assert.That(p.RequiredLiquid, Is.EqualTo((string?)j["requiredLiquid"]), p.Id);
        }
        foreach (var j in meat)
        {
            var p = Cfg.Processes.Single(x => x.Id == (string)j["id"]!);
            Assert.That(p.InputId, Is.EqualTo((string)j["inputId"]!), p.Id);
            Assert.That(p.OutputId, Is.EqualTo((string)j["outputId"]!), p.Id);
            Assert.That(p.HeatMinutes, Is.EqualTo((int)j["heatMinutes"]!), p.Id);
            // B56 改期望：生肉水煮耗水 1000（B56 契约 foodProcesses，覆盖 v0.6 的 500）
            Assert.That(p.WaterCostMl, Is.EqualTo(B56WaterCostMl.TryGetValue(p.Id, out var b56Cost) ? b56Cost : (int)j["waterCostMl"]!), p.Id);
            Assert.That(p.RequiredLiquid, Is.EqualTo((string?)j["requiredLiquid"]), p.Id);
            Assert.That(p.InPot, Is.EqualTo((string)j["outputOwner"]! == "same_pot"), p.Id);
        }
    }

    // ───────────── v0.6 / v0.5 新增段落 ─────────────

    private static readonly JsonSerializer Camel = JsonSerializer.Create(new JsonSerializerSettings
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver(),
        NullValueHandling = NullValueHandling.Include,
    });

    /// <summary>
    /// 策划段落里的每个字段都要在加载后的配置里原样存在（Newtonsoft 会静默丢弃未映射字段，这里逐字段兜底）。
    /// 数字按数值比较，数字与字符串按文本比较（如 ap 1 与 "remaining"）。
    /// </summary>
    private static void AssertSubset(JToken design, JToken mapped, string path)
    {
        switch (design)
        {
            case JObject o:
                Assert.That(mapped, Is.InstanceOf<JObject>(), path);
                foreach (var p in o.Properties())
                {
                    var m = ((JObject)mapped)[p.Name] ?? ((JObject)mapped).Properties().FirstOrDefault(x => string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase))?.Value;
                    Assert.That(m, Is.Not.Null, $"{path}.{p.Name} 没有映射到 GameConfig（会被静默丢弃）");
                    AssertSubset(p.Value, m!, $"{path}.{p.Name}");
                }
                break;
            case JArray a:
                Assert.That(mapped, Is.InstanceOf<JArray>(), path);
                Assert.That(((JArray)mapped).Count, Is.EqualTo(a.Count), path);
                for (var i = 0; i < a.Count; i++) AssertSubset(a[i], ((JArray)mapped)[i], $"{path}[{i}]");
                break;
            default:
                var dv = (JValue)design;
                var mv = (JValue)mapped;
                if (dv.Type is JTokenType.Integer or JTokenType.Float && mv.Type is JTokenType.Integer or JTokenType.Float)
                    Assert.That((double)mv, Is.EqualTo((double)dv), path);
                else if (dv.Type == JTokenType.Null)
                    Assert.That(mv.Type, Is.EqualTo(JTokenType.Null), path);
                else
                    Assert.That(Convert.ToString(mv.Value, System.Globalization.CultureInfo.InvariantCulture),
                        Is.EqualTo(Convert.ToString(dv.Value, System.Globalization.CultureInfo.InvariantCulture)), path);
                break;
        }
    }

    private static readonly (string design, string config)[] CopiedSections =
    {
        ("scope", "scope"), ("skills", "skills"), ("weapons", "weapons"), ("actions", "combatActions"), ("enemies", "enemies"),
        ("xp", "xp"), ("crafting", "crafting"), ("combatMath", "combatMath"), ("panic", "panic"), ("retreat", "retreat"),
        ("ammo", "ammo"), ("wear", "wear"), ("noise", "noise"), ("statuses", "statuses"), ("worldTime", "battleTime"),
        ("encounters", "encounters"), ("animalCarcasses", "animalCarcasses"), ("skillGrowth", "skillGrowth"),
        ("durability", "durability"), ("immunity", "immunity"), ("infection", "infection"), ("worldEnemies", "worldEnemies"),
        ("stateScale", "stateScale"),
    };

    [Category("DesignSync")]
    [Test]
    public void V06Sections_AllFieldsMapped_ValuesEqual()
    {
        var mapped = JObject.FromObject(Cfg, Camel);
        var d = V06();
        // 系统策划总册 v1.0 替换的 v0.6 字段（P02 锅无耐久、Q3 取消固定受惊+10、P01 逐目标经验），新值另由 V10_ 用例核对
        ((JObject)d["durability"]!["tools"]!).Remove("pot");
        ((JObject)d["panic"]!).Remove("surpriseBonus");
        ((JObject)d["xp"]!).Remove("groupAttackXpIsSingleCommand");
        // 策划提交 f172677 B3（A10 §4.2、A05 §5、R02 §5）：旧“换武器1AP、从随身取”改为两个武器页 0AP 切换（穿戴槽）；新值由 B3EquipTests 核对
        var sw = (JObject)((JArray)d["actions"]!).First(x => (string?)x["id"] == "switch_weapon");
        sw.Remove("ap");
        sw.Remove("sourceOwner");

        // Q7（R04 §8）：免疫正恢复×2、取消已感染免疫惩罚、高免疫门槛 85→80；新值由 V10ConfigTests.Q7_ImmunityInfection_MatchR04_8 核对
        foreach (var k in new[] { "healthyBonusPerHour", "shelteredSleepPerHour", "exposedSleepPerHour", "shelteredRestPerHour", "exposedRestPerHour" })
            ((JObject)d["immunity"]!).Remove(k);
        ((JObject)d["immunity"]!["penaltiesPerHour"]!).Remove("virusInfected");
        ((JObject)d["infection"]!).Remove("progressPerHour");
        ((JObject)d["infection"]!["naturalCure"]!).Remove("consecutiveImmunityAtLeast");
        // B5（A06 §1/§4）：技能 8→15 门、最高10级、刀斧改名刀剑/弓箭改名弓弩；斧改练“斧”，劈砍/割伤加 axe；新值由 B5SkillTests 核对
        d["skills"] = new JArray(((JArray)d["skills"]!).Select(x => { var o = (JObject)x.DeepClone(); o.Remove("name"); o.Remove("levelCap"); return o; }));
        ((JObject)d["skillGrowth"]!).Remove("skillLevelCap");
        foreach (var w in ((JArray)d["weapons"]!).Where(w => (string?)w["id"] == "hatchet")) ((JObject)w).Remove("skillId");
        foreach (var a in ((JArray)d["actions"]!).Where(a => (string?)a["id"] is "cleave" or "cut")) ((JObject)a).Remove("skills");
        // B6（R03 §1—§6 四对四战斗内核）：站位改 1—4、容量C、新增换位；新值由 B6CombatTests 核对
        foreach (var k in new[] { "maxEnemies", "slots", "humanApPerActivation" }) ((JObject)d["scope"]!).Remove(k);
        foreach (var a in ((JArray)d["actions"]!).Where(a => (string?)a["id"] == "basic_attack")) ((JObject)a).Remove("ap");
        foreach (var a in ((JArray)d["actions"]!).Where(a => (string?)a["id"] == "breathe")) ((JObject)a).Remove("restoreEnergy");
        foreach (var k in new[] { "initiative", "tieBreak" }) ((JObject)d["combatMath"]!).Remove(k);
        ((JObject)d["panic"]!).Remove("penalties");   // R03 §5：恐慌≥60×0.9、≥90×0.8
        foreach (var k in new[] { "satiety", "hydration" }) ((JObject)d["worldTime"]!["hourlyRates"]!).Remove(k);   // R03 §6：战内 N/W 冻结
        // B7c（Q67，R03 2026-10-31 Q62—Q74 章）：我方攻击能力+8、低体力/低清醒合为一次×0.95（取代两条×0.85）；新值由 B7cCombatTests CB-Q67 核对
        foreach (var k in new[] { "playerAccuracyRating", "lowEnergyAccuracyFactor", "lowWakefulnessAccuracyFactor" }) ((JObject)d["combatMath"]!).Remove(k);
        // B7（A06 §2）：v0.5 招式重劈/割伤/精准突刺/推挡/散射由五节点技能取代，配置里删除；新技能由 B7CombatTests 核对
        foreach (var a in ((JArray)d["actions"]!).Where(a => (string?)a["id"] is "cleave" or "cut" or "precise_thrust" or "push" or "scatter").ToList()) a.Remove();
        var designActionIds = ((JArray)d["actions"]!).Select(a => (string)a["id"]!).ToList();
        mapped["combatActions"] = new JArray(designActionIds.Select(id => ((JArray)mapped["combatActions"]!).First(a => (string?)a["id"] == id)));
        mapped["skills"] = new JArray(((JArray)d["skills"]!).Select(x => ((JArray)mapped["skills"]!).First(m => (string?)m["id"] == (string?)x["id"])));
        // B4（A05 §1）：weapons 新增 27 件，旧 12 行原值不动——按 ID 取出旧行再逐字段比对
        var designWeaponIds = ((JArray)d["weapons"]!).Select(w => (string)w["id"]!).ToList();
        mapped["weapons"] = new JArray(designWeaponIds.Select(id => ((JArray)mapped["weapons"]!).First(w => (string?)w["id"] == id)));
        // B7（A09 §1）：enemies 新增 20 种，旧 10 行原值不动（只补控制抗性/站位/AP/意图字段）——按 ID 取出旧行再逐字段比对
        var designEnemyIds = ((JArray)d["enemies"]!).Select(w => (string)w["id"]!).ToList();
        mapped["enemies"] = new JArray(designEnemyIds.Select(id => ((JArray)mapped["enemies"]!).First(w => (string?)w["id"] == id)));
        mapped["animalCarcasses"] = new JArray(((JArray)mapped["animalCarcasses"]!).Take(((JArray)d["animalCarcasses"]!).Count));   // 野犬首领/暴躁野猪的尸体行追加在后
        // B41e3（R05「Q342 新版敌踪、潜行和躲避定稿」上线）：旧绕行时长、绕行速率类别、脱战后随机接敌保护随旧接敌流程删除；新版规则由 B41a—B41e 用例核对
        foreach (var k in new[] { "bypassMinutes", "bypassRateCategory", "postExitRandomEncounterGraceMinutes" }) ((JObject)d["encounters"]!).Remove(k);
        foreach (var (ds, cs) in CopiedSections)
            AssertSubset(d[ds]!, mapped[cs]!, $"v0.6.{ds}");
        // 丧尸掉落表（v0.6 沿用 v0.5）
        AssertSubset(d["zombieLoot"]!, mapped["zombieLoot"]!, "v0.6.zombieLoot");
        AssertSubset(V05()["zombieLoot"]!, mapped["zombieLoot"]!, "v0.5.zombieLoot");
    }

    [Category("DesignSync")]
    [Test]
    public void V06NewItems_MatchDesign()
    {
        foreach (var j in V06()["newItems"]!)
        {
            var id = (string)j["id"]!;
            var it = Cfg.Items.Single(i => i.Id == id);
            Assert.That(it.Name, Is.EqualTo((string)j["name"]!), id);
            Assert.That(it.WeightGrams, Is.EqualTo((int)j["weightGrams"]!), id);
            Assert.That(it.StackMax, Is.EqualTo((int)j["stackMax"]!), id);
            Assert.That(it.ShelfLifeMinutes, Is.EqualTo((int?)j["shelfLifeMinutes"]), id);
            if (j["durabilityMaxRange"] is JArray r) Assert.That(it.DurabilityMaxRange, Is.EqualTo(r.Select(x => (double)x)), id);
            if (j["immediateEffects"] is JObject fx)
            {
                Assert.That(it.Use!.Satiety, Is.EqualTo((double)fx["satiety"]!), id);
                Assert.That(it.Use.Hydration, Is.EqualTo((double)fx["hydration"]!), id);
                Assert.That(it.Use.Morale, Is.EqualTo((double)fx["morale"]!), id);
            }
            if (j["usable"] is JValue u && !(bool)u) Assert.That(it.Use, Is.Null, id + " 不可直接食用");
        }
        // v0.5 新物品（v0.6 未覆盖的）也一致
        foreach (var j in V05()["newItems"]!)
        {
            var it = Cfg.Items.Single(i => i.Id == (string)j["id"]!);
            Assert.That(it.WeightGrams, Is.EqualTo((int)j["weightGrams"]!), it.Id);
            Assert.That(it.ShelfLifeMinutes, Is.EqualTo((int?)j["shelfLifeMinutes"]), it.Id);
        }
        // 工具随机耐久（v0.6 §05）
        var tools = V06()["durability"]!["tools"]!;
        // v1.0 P02：金属锅取消耐久
        Assert.That(Cfg.Items.Single(i => i.Id == "pot").DurabilityMaxRange, Is.Null);
        Assert.That(Cfg.Items.Single(i => i.Id == "lighter").DurabilityMaxRange, Is.EqualTo(tools["lighter"]!["maxRange"]!.Select(x => (double)x)));
        foreach (var w in V06()["weapons"]!.Where(w => w["durabilityMaxRange"]!.Type == JTokenType.Array))
            Assert.That(Cfg.Items.Single(i => i.Id == (string)w["id"]!).DurabilityMaxRange, Is.EqualTo(w["durabilityMaxRange"]!.Select(x => (double)x)), (string)w["id"]!);
    }

    [Category("DesignSync")]
    [Test]
    public void V06Recipes_Caches_MatchDesign()
    {
        foreach (var j in V06()["newRecipes"]!)
        {
            var r = Cfg.Recipes.Single(x => x.Id == (string)j["id"]!);
            Assert.That(r.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), r.Id);
            // B56 改期望：配方水份数按 B56 契约 recipeWaterConversions（如特效药净水 2→10），其他原料与产出仍对照 v0.6
            Assert.That(r.Inputs, Is.EquivalentTo(B56Recipe(r.Id, ((JObject)j["inputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value))), r.Id);
            Assert.That(r.Outputs, Is.EquivalentTo(B56Recipe(r.Id, ((JObject)j["outputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value))), r.Id);
            // B5（A06 §4）：特效药旧门槛 医疗15/制造12 改 医疗10/制造10，新值由 B5SkillTests 核对
            if (j["minSkills"] is JObject ms && r.Id != "make_antiviral_cure") Assert.That(r.MinSkills, Is.EquivalentTo(ms.Properties().ToDictionary(p => p.Name, p => (int)p.Value)), r.Id);
            if (j["requirement"] != null) Assert.That(r.Requirement?.Facility, Is.EqualTo((string)j["requirement"]!), r.Id);
            if (j["potCatalyst"] != null) Assert.That(r.PotCatalyst, Is.EqualTo((string)j["potCatalyst"]!), r.Id);
            if (j["restoreOwnDurabilityMaxFraction"] != null) Assert.That(r.RestoreOwnDurabilityMaxFraction, Is.EqualTo((double)j["restoreOwnDurabilityMaxFraction"]!), r.Id);
        }
        var rep = V06()["durability"]!["repair"]!;
        var repair = Cfg.Recipes.Single(r => r.Id == "repair_selected_tool");
        Assert.That(repair.BaseMinutes, Is.EqualTo((int)rep["baseMinutes"]!));
        Assert.That(repair.Inputs, Is.EquivalentTo(((JObject)rep["inputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value)));
        Assert.That(repair.RestoreOwnDurabilityMaxFraction, Is.EqualTo((double)rep["restoreFractionOfOwnMax"]!));
        // v0.5 配方（木矛、木弓、箭矢）一致
        foreach (var j in V05()["newRecipes"]!)
        {
            var r = Cfg.Recipes.Single(x => x.Id == (string)j["id"]!);
            Assert.That(r.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), r.Id);
        }
        foreach (var j in V06()["newCaches"]!)
        {
            var r = Cfg.Resources.Single(x => x.NodeId == (string)j["id"]!);
            Assert.That(r.LocationId, Is.EqualTo((string)j["locationId"]!), r.NodeId);
            Assert.That(r.RevealAt, Is.EqualTo((int)j["revealAt"]!), r.NodeId);
            Assert.That(r.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), r.NodeId);
            Assert.That(r.Cap, Is.EqualTo((int)j["initialUses"]!), r.NodeId);
            Assert.That(r.IsCache, Is.True, r.NodeId + " 一次性，不补充");
            Assert.That(r.Outputs, Is.EquivalentTo(((JObject)j["outputs"]!).Properties().ToDictionary(p => p.Name, p => (int)p.Value)), r.NodeId);
        }
        Assert.That(Cfg.Resources.Single(r => r.NodeId == "village_weapon_locker").Name, Is.EqualTo("旧储物柜"));
        foreach (var j in V06()["medicineCaches"]!)
        {
            var r = Cfg.Resources.Single(x => x.NodeId == (string)j["id"]!);
            Assert.That(r.LocationId, Is.EqualTo((string)j["locationId"]!), r.NodeId);
            Assert.That(r.RevealAt, Is.EqualTo((int)j["revealAt"]!), r.NodeId);
            Assert.That(r.Cap, Is.EqualTo((int)j["uses"]!), r.NodeId);
            Assert.That(r.BaseMinutes, Is.EqualTo((int)j["baseMinutes"]!), r.NodeId);
            if (j["outputs"] is JObject o) Assert.That(r.Outputs, Is.EquivalentTo(o.Properties().ToDictionary(p => p.Name, p => (int)p.Value)), r.NodeId);
            if (j["independentRareCureChance"] != null) Assert.That(r.IndependentRare!.Chance, Is.EqualTo((double)j["independentRareCureChance"]!), r.NodeId);
            if (j["exclusiveLoot"] is JArray ex)
            {
                Assert.That(r.ExclusiveLoot!.Select(x => (x.ItemId, x.Count, x.Weight)),
                    Is.EqualTo(ex.Select(x => ((string)x["itemId"]!, (int)x["count"]!, (int)x["weight"]!))), r.NodeId);
                Assert.That(r.Outputs, Is.Empty, r.NodeId);
            }
        }
    }

    /// <summary>公式字符串里的系数被正确读出（验证记录 v0.6“技能成长样例”）。</summary>
    [Test]
    public void V06Formulas_Coefficients()
    {
        Assert.That(Cfg.SkillGrowth.DamagePerLevel, Is.EqualTo(0.035));
        Assert.That(Cfg.SkillGrowth.AccuracyPerLevel, Is.EqualTo(3));
        Assert.That(Cfg.SkillGrowth.EnergyPerLevel, Is.EqualTo(0.025));
        Assert.That(Cfg.SkillGrowth.MedicalHealPerLevel, Is.EqualTo(0.02));
        Assert.That(Cfg.Crafting.PerLevel, Is.EqualTo(0.025));
        Assert.That(Cfg.CombatMath.CritAccuracyPerLevel, Is.EqualTo(0.3));
        Assert.That(Cfg.CombatMath.CritDenominator, Is.EqualTo(100));
        Assert.That((Cfg.CombatMath.MinSpeed, Cfg.CombatMath.PursuitScale, Cfg.CombatMath.PursuitThreshold, Cfg.CombatMath.PursuitAp), Is.EqualTo((1.0, 50.0, 100.0, 2)),
            "B6 按新规则改写（R03 §2）：有效速度最低1、取消先手随机1—4、追击 q=50×(v/vmax−1) 满100得2AP");
        Assert.That(Cfg.CombatMath.GuardFactor, Is.EqualTo(0.5));
        Assert.That(Cfg.Skills.All(s => s.XpBase == 50 && s.XpOffset == 1 && s.LevelCap == 10), Is.True, "50×(L+1)，B5 起最高10级（A06 §1）");
        Assert.That((Cfg.Xp.CraftDivisor, Cfg.Xp.CraftMin, Cfg.Xp.CraftMax), Is.EqualTo((10.0, 1.0, 12.0)));
        Assert.That((Cfg.Panic.InitialBase, Cfg.Panic.InitialDivisor, Cfg.Panic.DamageGainFactor), Is.EqualTo((100.0, 2.0, 1.5)));
        Assert.That((Cfg.Panic.MoraleLossMax, Cfg.Panic.MoraleLossDivisor), Is.EqualTo((5.0, 20.0)));
        Assert.That((Cfg.Retreat.SpeedDivisor, Cfg.Retreat.Offset), Is.EqualTo((3.0, 0.7)));
        Assert.That((Cfg.Infection.ExposureBase, Cfg.Infection.ExposureScale, Cfg.Infection.ExposureImmunityDivisor), Is.EqualTo((0.05, 0.55, 100.0)));
        Assert.That((Cfg.Infection.Bandage.Base, Cfg.Infection.Bandage.PerLevel), Is.EqualTo((2.0, 0.01)));
        Assert.That(Cfg.Weapons.Single(w => w.Id == "wooden_spear").RearDamageFactor, Is.EqualTo(0.75));
        Assert.That(Cfg.Weapons.Single(w => w.Id == "hatchet").RearDamageFactor, Is.EqualTo(1));
        Assert.That(Cfg.CombatActions.Single(a => a.Id == "end_turn").ApCost, Is.EqualTo(-1), "结束行动 ap=remaining");
        Assert.That(Cfg.CombatActions.Any(a => a.Id == "aim"), Is.False, "v0.6 彻底移除瞄准");
    }

    [Test]
    public void Validate_RejectsBrokenProcesses()
    {
        AssertInvalid(c => c.Processes[0].InputId = "gold", "输入物品 gold 不存在");
        AssertInvalid(c => c.Processes[1].OutputId = "gold", "输出物品 gold 不存在");
        AssertInvalid(c => c.Processes[1].HeatMinutes = 0, "受热分钟");
        AssertInvalid(c => c.Processes[1].HeatMinutes = 7, "受热分钟");
        AssertInvalid(c => c.Processes[2].OutputId = "cooked_root", "锅白名单");
        AssertInvalid(c => c.Processes[1].InputId = "berry", "直烤白名单");
        AssertInvalid(c => c.Processes[0].OutputId = "berry", "容器可装物品");
        AssertInvalid(c => c.Fire.MaxPots = 3, "锅数上限");
        AssertInvalid(c => c.Containers["pot"].StoredFoodIds.Add("gold"), "可存放食材 gold 不存在");
    }

    private static void AssertInvalid(Action<GameConfig> breakIt, string expect)
    {
        var c = Fresh();
        breakIt(c);
        var errors = ConfigLoader.Validate(c);
        Assert.That(errors.Any(x => x.Contains(expect)), Is.True, $"应报“{expect}”，实际：{string.Join("；", errors)}");
        Assert.Throws<ConfigException>(() => ConfigLoader.FromJson(Newtonsoft.Json.JsonConvert.SerializeObject(c)));
    }

    [Test]
    public void Validate_RejectsBrokenLootAndClear()
    {
        AssertInvalid(c => c.Locations[0].LootTableId = "", "缺少 lootTableId");
        AssertInvalid(c => c.Locations[0].LootTableId = "nope", "不存在");
        AssertInvalid(c => c.LootTables["loose_woods"].Entries[1].Weight = 31, "权重合计须为100");
        AssertInvalid(c => { var t = c.LootTables["loose_woods"].Entries; t[1].Weight = -5; t[2].Weight = 60; }, "权重不能为负");
        AssertInvalid(c => c.LootTables["loose_woods"].Entries[1].ItemId = "gold", "不存在的物品 gold");
        AssertInvalid(c => c.LootTables["loose_woods"].Entries[1].Count = 2, "数量须为1");
        AssertInvalid(c => c.LootTables["loose_woods"].Entries[0].Count = 1, "空结果不能带数量");
        AssertInvalid(c => c.Locations[0].Clear.Cap = 0, "上限须≥1");
        AssertInvalid(c => c.Locations[0].Clear.RefillIntervalMinutes = 7, "恢复间隔");
        AssertInvalid(c => c.Locations[0].Clear.InitialCharges = 9, "初始清理次数");
    }

    [Test]
    public void Validate_RejectsBrokenContainer()
    {
        AssertInvalid(c => c.Containers["pot"].CapacityMl = 1250, "整数倍");   // B56：锅每份 100 毫升后 1200 已是整数倍，改坏值换 1250
        AssertInvalid(c => c.Containers["pot"].Accepts.Add("wood"), "每份体积");
        AssertInvalid(c => c.Items.Single(i => i.Id == "pot").ContainerId = "kettle", "容器定义 kettle 不存在");
    }

    [Test]
    public void Validate_RejectsBrokenCombat()
    {
        AssertInvalid(c => c.Weapons.Single(w => w.Id == "pistol").AmmoId = "gold", "弹药 gold 不存在");
        AssertInvalid(c => c.Weapons.Single(w => w.Id == "hatchet").SkillId = "magic", "技能 magic 不存在");
        AssertInvalid(c => c.Items.Single(i => i.Id == "hatchet").DurabilityMaxRange = new double[] { 30, 20 }, "最大耐久区间无效");
        AssertInvalid(c => c.WorldEnemies.Initial["field"].Add("dragon"), "不存在的敌人 dragon");
        AssertInvalid(c => c.WorldEnemies.Pools["woods"]["common"].Add(new WeightedEnemy { EnemyId = "boar", Weight = 1 }), "不属于 common 层");
        AssertInvalid(c => c.WorldEnemies.Initial["village"].AddRange(new[] { "shambler", "shambler", "shambler" }), "超过本地上限");
        AssertInvalid(c => c.SkillGrowth.DamageFactor = "1+0.035*L*L", "skillGrowth.damageFactor 的结构变了");
        AssertInvalid(c => c.Infection.ExposureProbability = "0.05+0.55*immunity", "infection.exposureProbability 的结构变了");
        AssertInvalid(c => c.Recipes.Single(r => r.Id == "repair_selected_tool").TargetInstanceRequired = false, "须指定目标实例");
        AssertInvalid(c => c.Resources.Single(r => r.NodeId == "village_cold_box").ExclusiveLoot![0].Weight = 30, "互斥抽取权重合计须为100");
    }
}
