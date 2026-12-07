using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// 开发计划 v0.9 B16（R48）：配方框架三种模式、19 条新配方、知识 expedition_basics / ceramic_methods、按实例预留完成只出一次、
/// 口粮棒/恢复剂保质原为不晚于最早原料截止（B51a Q720 选 C 改为从完成起按自身保质）。验收 A07 SUP02、SUP03、ES03、S08 CR01—CR07 中本批能做的部分。
/// </summary>
public class B16RecipeTests : TestBase
{
    private static RecipeConfig Rc(string id) => Cfg.Recipes.Single(r => r.Id == id);

    /// <summary>营地、学会全部知识、建好全部工坊、制造/医疗/烹饪 5 级；清掉相关材料后按 give 放到当前地面。</summary>
    private GameState Camp(params (string id, int n)[] give)
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        E.DebugBuildAllWorkshops(s);
        foreach (var k in new[] { "crafting", "medicine", "cooking" }) s.Skills[k].Level = 5;
        var ids = give.Select(g => g.id).Concat(new[] { "dirty_water", "clean_water" }).ToHashSet();
        s.Items.RemoveAll(i => ids.Contains(i.ItemId));
        foreach (var (id, n) in give) E.CreateItems(s, id, n, s.CurrentLocation);
        return s;
    }

    [Test]
    public void SUP02_NineteenRecipes_ModesStationsKnowledge()
    {
        var ex = Cfg.Recipes.Where(r => r.Id.StartsWith("ex_")).ToList();
        Assert.That(ex, Has.Count.EqualTo(19 + 2), "B22b（Q168）新增绿/蓝野外修补包配方");
        Assert.That(ex.Where(r => r.IsFixedWait).Select(r => r.Id), Is.EquivalentTo(new[] { "ex_tablet_water", "ex_cartridge_water" }));
        Assert.That(ex.Where(r => r.IsPassive).Select(r => r.Id), Is.EquivalentTo(new[] { "ex_ceramic_shell", "ex_hardtack", "ex_stew_portion", "ex_station_water" }));
        Assert.That(ex.Count(r => r.ModeOrDefault == RecipeConfig.ModeActive), Is.EqualTo(13 + 2));
        Assert.That(ex.Where(r => r.IsPot).Select(r => r.Id), Is.EquivalentTo(new[] { "ex_hardtack", "ex_stew_portion" }));
        Assert.That(ex.Where(r => r.Knowledge == "ceramic_methods").Select(r => r.Id), Is.EquivalentTo(new[] { "ex_ceramic_shell", "ex_filter_cartridge", "ex_station_water" }));
        Assert.That(ex.Where(r => r.Knowledge != "ceramic_methods").All(r => r.Knowledge == "expedition_basics"), Is.True);
        Assert.That(Rc("ex_ceramic_shell").Fuel["charcoal"], Is.EqualTo(1));
        Assert.That(Rc("ex_cartridge_water").Catalysts, Is.EqualTo(new[] { "water_filter" }));
        Assert.That(Rc("ex_expedition_bar").ShelfRule, Is.EqualTo(RecipeConfig.ShelfFromFinish), "B51a Q720 选 C 取代 min_inputs");
        Assert.That(Rc("ex_emergency_tonic").ShelfRule, Is.EqualTo(RecipeConfig.ShelfFromFinish));
        Assert.That(Rc("ex_purification_tablet").XpSkill, Is.EqualTo("medicine"));
        Assert.That(Rc("ex_expedition_bar").XpSkill, Is.EqualTo("cooking"));
        // 旧新手配方不变（SUP02/CR03）
        Assert.That(Rc("make_wooden_spear").Inputs, Is.EqualTo(new Dictionary<string, int> { ["wood"] = 2, ["stone"] = 1, ["fiber"] = 2 }));
    }

    /// <summary>
    /// ES03/CR：缺知识、缺工具、缺材料一律拒绝且零扣；知识不在时写来源。
    /// B61a2b 改：净水片改为对所选脏水容器原位放片（S10 B61a2 Q1136 A），知识门槛改在 TabletBlocked 上验，制作入口只回「选择脏水容器」；
    /// 滤芯处理改为脏水来源容器＋滤水器（Q1107 B、Q1137 A）；差一批改为所选脏水 1,500 毫升（原 15 份水卡），报「所选脏水须正好2000毫升。」（12-07 次要按 A 暂用句）。
    /// </summary>
    [Test]
    public void ES03_MissingKnowledgeToolOrMaterial_RejectZeroCost()
    {
        var s = New();
        s.Items.RemoveAll(i => i.ItemId is "dirty_water" or "purification_tablet");
        var c = WaterCanteen(s);   // 2,000 毫升脏水（配方原用量，W100-Q929-11）
        E.CreateItems(s, "purification_tablet", 1, s.CurrentLocation);
        Assert.That(E.TabletBlocked(s, new[] { c.InstanceId }, false, null, out _), Does.Contain("远行基础做法"));
        s.Progress.Flags.Add("h03_notice_read");
        Assert.That(E.TabletBlocked(s, new[] { c.InstanceId }, false, null, out _), Is.Null);
        Assert.That(E.CanStart(s, ActionRequest.Craft("ex_tablet_water")), Is.EqualTo("选择脏水容器"), "净水片不再作制作行动（Q1136 A）");

        var t = Camp(("filter_cartridge", 1));
        var src = WaterCanteen(t);
        t.Items.RemoveAll(i => i.ItemId == "water_filter");
        Assert.That(E.CanStart(t, ActionRequest.FilterWater(src.InstanceId)), Does.Contain("便携滤水器"));
        var u = Camp(("purification_tablet", 1));
        var half = WaterCanteen(u, ml: 1500);   // 差一批：1,500 毫升
        var before = u.Items.Sum(i => i.Count);
        Assert.That(E.DoInstant(u, InstantRequest.UseTablet(new[] { half.InstanceId })).Reason, Is.EqualTo("所选脏水须正好2000毫升。"));
        Assert.That(u.Items.Sum(i => i.Count), Is.EqualTo(before));
        Assert.That((half.LiquidId, half.LiquidMl), Is.EqualTo(("dirty_water", 1500)));
        Assert.That(u.PurifyBatches, Is.Empty);
        Assert.That(u.Main, Is.Null);
    }

    /// <summary>
    /// SUP03/ES04 前半：净水片固定 20 分钟（制造 10 级也不加速）。B22a（Q166 选 B）起完成给烹饪 4（2L，每 500ml 1），不给制造等其他门类。
    /// B61a2b 改（S10 B61a2 Q1136 A、Q1113、Q1179）：不再锁卡开工、产物落地；改为对 2,000 毫升脏水的水壶放 1 片（0 分钟、不占行动），
    /// 20 分钟后壶里原位变净水；原「每次只做1批」批数校验随制作入口撤下。
    /// </summary>
    [Test]
    public void SUP03_TabletWater_FixedWait20_NoSpeed_CookXp4()
    {
        var s = Camp(("purification_tablet", 2));
        var c = WaterCanteen(s);   // 2,000 毫升脏水（W100-Q929-11 原 2 升）
        s.Skills["crafting"].Level = 10;
        var xp = s.Skills.ToDictionary(k => k.Key, k => k.Value.Xp + k.Value.Level * 100000L);
        Assert.That(E.FixedWaitWaterXpPreview(s, Rc("ex_tablet_water"), 1), Does.Contain("烹饪经验+4"));
        var t0 = s.GameMinute;
        UseTablet(s, c);
        Assert.That(s.GameMinute, Is.EqualTo(t0), "放片 0 分钟");
        Assert.That(s.Main, Is.Null, "不占行动，可做别的事");
        Assert.That(s.PurifyBatches, Has.Count.EqualTo(1));
        Assert.That(s.PurifyBatches[0].DoneMinute - t0, Is.EqualTo(20), "固定 20 分钟，不吃制造加速");
        Assert.That(Count(s, "purification_tablet"), Is.EqualTo(1));
        PassMinutes(s, 20);
        Assert.That(s.GameMinute - t0, Is.EqualTo(20));
        Assert.That((c.LiquidId, c.LiquidMl, c.Owner), Is.EqualTo(("clean_water", 2000, s.CurrentLocation)), "原容器原位变净水");
        Assert.That(s.PurifyBatches, Is.Empty);
        xp["cooking"] += 4;   // B22a Q166：只加烹饪 4
        Assert.That(s.Skills.ToDictionary(k => k.Key, k => k.Value.Xp + k.Value.Level * 100000L), Is.EqualTo(xp));
    }

    /// <summary>
    /// SUP06/ES04：中途取消无产物，释放原水/耗材，时间不退；滤芯净水另需滤水器、不消耗工具。
    /// B61a2b 改（S10 B61a2 Q1107、Q1129 B）：脏水来源为 2,000 毫升脏水的水壶（原 20 份脏水卡），完成后净水全量存进滤水器（原落当前地面 20 份净水卡）。
    /// </summary>
    [Test]
    public void SUP06_CartridgeWater_CancelReturns_ToolNotConsumed()
    {
        var s = Camp(("filter_cartridge", 1), ("water_filter", 1));
        var src = WaterCanteen(s);
        var filter = First(s, "water_filter");
        Start(s, ActionRequest.FilterWater(src.InstanceId));
        Steps(s, 2);
        Assert.That(E.Cancel(s).Ok, Is.True);
        Assert.That(filter.LiquidMl, Is.EqualTo(0));
        Assert.That((src.LiquidId, src.LiquidMl), Is.EqualTo(("dirty_water", 2000)));
        Assert.That(Count(s, "filter_cartridge"), Is.EqualTo(1));
        Start(s, ActionRequest.FilterWater(src.InstanceId));
        Run(s);
        Assert.That((filter.LiquidId, filter.LiquidMl), Is.EqualTo(("clean_water", 2000)));
        Assert.That(src.LiquidMl, Is.EqualTo(0));
        Assert.That(Count(s, "filter_cartridge"), Is.EqualTo(0));
        Assert.That(Count(s, "water_filter"), Is.EqualTo(1));
    }

    /// <summary>active_work：净水片在医疗台主动 30 分钟、医疗门槛与经验；锅食谱不在制作面板开工；陶窑配方写后续开放。</summary>
    [Test]
    public void CR_ActiveRecipes_PotAndKilnEntries()
    {
        var s = Camp(("disinfectant", 1), ("salt", 1));
        var med = s.Skills["medicine"].Xp;
        var pv = E.Preview(s, ActionRequest.Craft("ex_purification_tablet"));
        Assert.That(pv.XpGains, Has.Some.Contains("医疗经验+3"));
        Start(s, ActionRequest.Craft("ex_purification_tablet"));
        Run(s);
        Assert.That(Count(s, "purification_tablet"), Is.EqualTo(4));
        Assert.That(s.Skills["medicine"].Xp - med, Is.EqualTo(3));
        Assert.That(E.CanStart(s, ActionRequest.Craft("ex_hardtack")), Does.Contain("锅卡“锅食谱”"));
        // B17：陶窑、固定净水台可以建了（A07 X1.4）；没建时写“需要陶窑/固定净水台”
        Assert.That(E.CanStart(s, ActionRequest.Craft("ex_ceramic_shell")), Does.Contain("黏土"), "陶窑已建（开发入口）：被动投料按原料校验");
        Assert.That(E.RecipeLocks(s, Rc("ex_station_water")), Is.Empty, "开发入口“建全部工坊”已含固定净水台");
    }

    /// <summary>ES08/SUP05：口粮棒非热组装；B51a（Q720 选 C）起成品从真实完成起 168h，不再取原料最早截止。烹饪经验计入每日 30。</summary>
    [Test]
    public void ES08_ExpeditionBar_ShelfFromFinish()
    {
        var s = Camp(("dried_meat", 1), ("dried_berries", 1));
        var meat = First(s, "dried_meat");
        meat.ExpiresAt = s.GameMinute + 600;
        Start(s, ActionRequest.Craft("ex_expedition_bar"));
        Run(s);
        var bar = First(s, "expedition_bar");
        Assert.That(bar.ExpiresAt, Is.EqualTo(s.GameMinute + 10080), "Q720-A01：不取原料旧截止");

        var t = Camp(("dried_meat", 1), ("dried_berries", 1));
        var t0 = t.GameMinute;
        Start(t, ActionRequest.Craft("ex_expedition_bar"));
        Run(t);
        Assert.That(First(t, "expedition_bar").ExpiresAt, Is.InRange(t0 + 168 * 60, t.GameMinute + 168 * 60), "原料新鲜时从完成起 168 小时");

        // Q60：食品与主动食品配方合计每日 30
        var u = Camp(("dried_meat", 1), ("dried_berries", 1));
        u.Actors[GameState.PlayerId].DailyCounts[$"{Survival.Core.Engine.Clock.Day(u.GameMinute)}|xp|cooking"] = 29;
        var before = u.Skills["cooking"].Xp;
        Start(u, ActionRequest.Craft("ex_expedition_bar"));
        Run(u);
        Assert.That(u.Skills["cooking"].Xp - before, Is.EqualTo(1), "日额只剩 1");
    }

    /// <summary>A07 X1.3：ceramic_methods 在营区工坊“基础陶工说明”制造 3 级免费领（0 分钟、一次）；d06_08 矿道作业手册同知识替代。</summary>
    [Test]
    public void CeramicMethods_NoticeAtCrafting3_OrMiningRecord()
    {
        var s = New();
        E.DebugMapTeleport(s, "h03_workshop");
        Assert.That(E.KnowsKnowledge(s, "ceramic_methods"), Is.False);
        var doc = E.DocumentsHere(s).Single(d => d.Id == "h03_ceramic_notice");
        Assert.That(doc.ReadBlocked, Does.Contain("制造3级"));
        Assert.That(E.ReadDocument(s, "h03_ceramic_notice").Ok, Is.False);
        s.Skills["crafting"].Level = 3;
        var t0 = s.GameMinute;
        Assert.That(E.ReadDocument(s, "h03_ceramic_notice").Ok, Is.True);
        Assert.That(E.KnowsKnowledge(s, "ceramic_methods"), Is.True);
        Assert.That(s.GameMinute, Is.EqualTo(t0));

        var t = New();
        t.Progress.Flags.Add("mining_blueprint_pack");
        Assert.That(E.KnowsKnowledge(t, "ceramic_methods"), Is.True);
    }
}
