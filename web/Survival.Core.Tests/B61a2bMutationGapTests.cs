using Newtonsoft.Json.Linq;
using Survival.Core.Config;
using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a2b 变异补测（第一轮 aec8aaed..d891e9fc 存活／无覆盖清单）。期望值来源同 B61a2bTests：
/// 水瓶 500 毫升（S06 D6b）、分量水壶 2,000 毫升（S10 X4）、锅 1,000 毫升；净水片／滤芯一批脏水 2,000 毫升、20 分钟、出净水 2,000 毫升
/// （配置 ex_tablet_water／ex_cartridge_water：脏水20、净水20，每份 100 毫升）；盐水剂净水 500 毫升（S10 Q1108）；
/// 玩家可见句为 02 次要按 A 的暂用句（开发记录 B61a2b.6）或沿用原句。
/// </summary>
public class B61a2bMutationGapTests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Filter = "water_filter";
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Lin = "npc_lin_zhao";
    private const string Locked = "净水片处理中，不能加水、倒水或丢弃水。";   // 暂用（02 Q1127）
    private const string Changed = "容器已变，请重选。";   // 策划案原句（S10 Q1106／Q1109）

    protected override bool NoEnemyApproach => true;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);
    private static string Bag(string actor) => ItemInstance.CarriedOwner(actor);

    /// <summary>起点：学会全部知识；拿走开局的瓶、壶、锅、滤水器、净水片、滤芯与水，只留测试自己给的。</summary>
    private GameState Fresh()
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or Filter or "pot" or Clean or Dirty or "purification_tablet" or "filter_cartridge" || i.Owner.StartsWith("pot:"));
        return s;
    }

    /// <summary>起点：Fresh＋林昭同行（营区登记、路线记录齐，作合格供料者），林昭身上的瓶壶、水与耗材拿走。</summary>
    private GameState WithLin()
    {
        var s = Fresh();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugRecruit(s, Lin);
        s.Items.RemoveAll(i => i.Owner == Bag(Lin) && i.ItemId is Bottle or Canteen or Filter or Clean or Dirty or "purification_tablet" or "filter_cartridge" or "salt");
        return s;
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    private ItemInstance DirtyPot(GameState s, string owner, int units)
    {
        var pot = E.CreateItems(s, "pot", 1, owner).Single();
        E.CreateItems(s, Dirty, units, ItemInstance.ContainerOwner(pot.InstanceId));
        return pot;
    }

    private static int[] Ids(IEnumerable<ItemInstance> cs) => cs.Select(c => c.InstanceId).ToArray();

    // ───────────── 滤水器存水的容器配置（ConfigLoader.AttachFilterVessel） ─────────────
    // 测试里新读配置（静态 Cfg 在任何测试之前已读好，读配置这一步的改动在它上面看不出来）。

    private static JObject RawConfig() =>
        JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "config.v0.6.json")));

    private static CanteenConfig? FilterVessel(JObject raw, bool validate = false) =>
        ConfigLoader.FromJson(raw.ToString(), validate).Items.Single(i => i.Id == Filter).Canteen;

    private static JObject FilterRecipeJson(JObject raw) =>
        (JObject)((JArray)raw["recipes"]!).Single(r => (string?)r["id"] == ConfigLoader.FilterRecipeId);

    /// <summary>
    /// 发布配置读出后，便携滤水器按水壶同一套液体字段存水：容量＝「滤芯处理脏水」一批净水 20 份×100 毫升＝2,000 毫升（S10 Q1107），
    /// 每份 100 毫升（W100-Q929-11），不接受任何水装入（Q1128／Q1142 只作倒水源），1 克/毫升。
    /// </summary>
    [Test]
    public void FilterVessel_FreshLoad_FromCartridgeRecipe()
    {
        var c = FilterVessel(RawConfig(), validate: true);
        Assert.That(c, Is.Not.Null);
        Assert.That((c!.CapacityMl, c.SipMl, c.TransferMl, c.Accepts.Count, c.GramsPerMl), Is.EqualTo((2000, 100, 100, 0, 1.0)));
    }

    /// <summary>
    /// 容量只认配方里唯一的水产物：多一项非水产物照样 2,000；有两项水产物不挂（不猜哪项进滤水器）；配方不在不挂也不报错；每份体积取产物本身的（别的物品改了不影响）；
    /// 配置里已写好 canteen 的不覆盖（开发记录 B61a2b.3 开发假设 5）。
    /// </summary>
    [Test]
    public void FilterVessel_Variants()
    {
        var extra = RawConfig();
        ((JObject)FilterRecipeJson(extra)["outputs"]!)["plastic"] = 1;
        Assert.That(FilterVessel(extra)?.CapacityMl, Is.EqualTo(2000), "多一项非水产物");

        var two = RawConfig();
        ((JObject)FilterRecipeJson(two)["outputs"]!)[Dirty] = 5;
        Assert.That(FilterVessel(two), Is.Null, "两项水产物");

        var none = RawConfig();
        FilterRecipeJson(none).Remove();
        Assert.That(FilterVessel(none), Is.Null, "配方不在");

        var vol = RawConfig();
        var first = (JObject)((JArray)vol["items"]!).First(i => (string?)i["id"] != Clean);   // 起点：配置里排在前面的另一种水的每份体积改成 50
        first["unitVolumeMl"] = 50;
        Assert.That(FilterVessel(vol)?.CapacityMl, Is.EqualTo(2000), "每份体积取产物净水自己的 100 毫升");

        var own = RawConfig();
        var item = (JObject)((JArray)own["items"]!).Single(i => (string?)i["id"] == Filter);
        item["canteen"] = new JObject { ["capacityMl"] = 999, ["sipMl"] = 100, ["transferMl"] = 100, ["accepts"] = new JArray(), ["gramsPerMl"] = 1 };
        Assert.That(FilterVessel(own)?.CapacityMl, Is.EqualTo(999), "已写的不覆盖");
    }

    // ───────────── 滤水器开工（Q1107、Q1130 B、Q1137 A） ─────────────

    /// <summary>Q1130 B 候选与 Q1137 A 来源的列表顺序：随身在前、当前地面在后，同处按实例先后（开发记录 B61a2b.4）。</summary>
    [Test]
    public void Filter_ChoicesAndSources_CarriedFirst_ThenById()
    {
        var s = Fresh();
        var g1 = Make(s, Filter, s.Ground);
        var c1 = Make(s, Filter, ItemInstance.Carried);
        var g2 = Make(s, Filter, s.Ground);
        var c2 = Make(s, Filter, ItemInstance.Carried);
        Assert.That(Ids(E.FilterChoices(s)), Is.EqualTo(Ids(new[] { c1, c2, g1, g2 })));

        var sg1 = Make(s, Canteen, s.Ground, Dirty, 2000);
        var sc1 = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        var sg2 = Make(s, Canteen, s.Ground, Dirty, 2000);
        var sc2 = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        Assert.That(Ids(E.FilterSources(s)), Is.EqualTo(Ids(new[] { sc1, sc2, sg1, sg2 })));
    }

    /// <summary>Q1137 A：脏水来源只取本人随身或当前区地面——同伴随身的满壶不列；装净水的满壶不列。</summary>
    [Test]
    public void Filter_Sources_OwnOrGroundDirtyOnly()
    {
        var s = WithLin();
        Make(s, Canteen, Bag(Lin), Dirty, 2000);
        Make(s, Canteen, ItemInstance.Carried, Clean, 2000);
        var g = Make(s, Canteen, s.Ground, Dirty, 2000);
        Assert.That(Ids(E.FilterSources(s)), Is.EqualTo(Ids(new[] { g })));
    }

    /// <summary>Q1128 暂用卡面「净水{毫升}毫升」只给有水的滤水器：空滤水器、装水的水瓶都没有这一行。</summary>
    [Test]
    public void FilterCardLine_OnlyFilterWithWater()
    {
        var s = Fresh();
        Assert.That(E.FilterCardLine(Make(s, Filter, ItemInstance.Carried)), Is.Null, "空滤水器");
        Assert.That(E.FilterCardLine(Make(s, Bottle, ItemInstance.Carried, Clean, 500)), Is.Null, "水瓶");
        Assert.That(E.FilterCardLine(Make(s, Filter, ItemInstance.Carried, Clean, 800)), Is.EqualTo("净水800毫升"));
    }

    /// <summary>
    /// 所选实例失效（Q1130 B「无法继续使用原实例时按原流程处理」）：选的空滤水器已交给同伴、选的来源只剩 500 毫升，都拒「容器已变，请重选。」，不改报别的原因。
    /// </summary>
    [Test]
    public void Filter_PickedGone_Changed()
    {
        var s = WithLin();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        var away = Make(s, Filter, Bag(Lin));
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        var small = Make(s, Bottle, s.Ground, Dirty, 500);
        Assert.That(E.CanStart(s, ActionRequest.FilterWater(jug.InstanceId, away.InstanceId)), Is.EqualTo(Changed), "滤水器在同伴身上");
        Assert.That(E.CanStart(s, ActionRequest.FilterWater(small.InstanceId, f.InstanceId)), Is.EqualTo(Changed), "来源不够一批");
        Assert.That(E.CanStart(s, ActionRequest.FilterWater(jug.InstanceId, f.InstanceId)), Is.Null);
    }

    /// <summary>滤芯沿原取料：本人没有、也不授权时沿原「缺少{物}（{有}/{需}）」。</summary>
    [Test]
    public void Filter_NoCartridge_OriginalShortSentence()
    {
        var s = Fresh();
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Assert.That(E.CanStart(s, ActionRequest.FilterWater(jug.InstanceId, f.InstanceId)), Is.EqualTo("缺少长效滤芯（0/1）"));
    }

    /// <summary>
    /// Q1137 A「滤芯沿原取料（可经授权由同伴补）」（M1299 修复）：滤芯只在林昭身上时，手工制作的同伴供料报价只列滤芯一项、可勾选，
    /// 带报价开工成功；完成后林昭的滤芯用掉，净水 2,000 毫升存进所选滤水器，来源壶空。
    /// 修复前报价把这批脏水也算成缺口（同伴不供水），报价永远不可用，开工报「缺少长效滤芯（0/1）」。
    /// </summary>
    [Test]
    public void Filter_CartridgeFromCompanion_QuoteAndStart()
    {
        var s = WithLin();
        E.CreateItems(s, "filter_cartridge", 1, Bag(Lin));
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        var q = E.CraftCompanionQuote(s, E.Recipe(ConfigLoader.FilterRecipeId), 1, true);
        Assert.That((q.Show, q.Active), Is.EqualTo((true, true)));
        Assert.That(q.Lines.Select(l => (l.ItemId, l.Short)), Is.EqualTo(new[] { ("filter_cartridge", 1) }));
        Start(s, ActionRequest.FilterWater(jug.InstanceId, f.InstanceId, true, q.Key));
        Run(s);
        Assert.That((Count(s, "filter_cartridge"), f.LiquidId, f.LiquidMl, jug.LiquidMl), Is.EqualTo((0, (string?)Clean, 2000, 0)));
    }

    /// <summary>Q1130 B「开工及结果绑定所选实例」：过滤进行中所选滤水器被本行动占用（不能拿去别处）；动作名沿原固定等待写法「滤芯处理脏水（固定等待20分钟）」。</summary>
    [Test]
    public void Filter_Running_FilterLocked_Label()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        var req = ActionRequest.FilterWater(jug.InstanceId, f.InstanceId);
        Assert.That(E.Preview(s, req).Label, Is.EqualTo("滤芯处理脏水（固定等待20分钟）"));
        Start(s, req);
        Assert.That(E.IsLocked(s, f), Is.True);
        Assert.That(s.Main!.LockedItemIds, Does.Contain(f.InstanceId));
    }

    // ───────────── 制作完成句（Segment：净水进滤水器不说地面；旧档在办发水瓶） ─────────────

    /// <summary>Q1107：净水存进滤水器的完成句只写「净水2000毫升存入便携滤水器，{经验}。」，不写「产物已放在…地面」。</summary>
    [Test]
    public void Filter_CompleteText_NoGroundClause()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Start(s, ActionRequest.FilterWater(jug.InstanceId));
        Run(s);
        var text = s.Log.Last(l => l.Kind == "ActionCompleted").Text;
        Assert.That(text, Does.StartWith("净水2000毫升存入便携滤水器，").And.EndWith("。"));
        Assert.That(text, Does.Not.Contain("产物已放在"));
    }

    /// <summary>对照：普通制作（盐水剂）完成句照旧写「…；产物已放在{区}地面。」。</summary>
    [Test]
    public void Craft_CompleteText_KeepsGroundClause()
    {
        var s = Fresh();
        E.DebugBuildAllWorkshops(s);
        s.Skills["medicine"].Level = 1;
        E.CreateItems(s, "salt", 1, s.Ground);
        Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        Start(s, ActionRequest.Craft("make_saline"));
        Run(s);
        Assert.That(s.Log.Last(l => l.Kind == "ActionCompleted").Text, Does.Contain("产物已放在"));
    }

    /// <summary>
    /// 旧档在办的滤芯处理（没有绑定滤水器）完成：净水 2,000 毫升按同总量装成 4 只 500 毫升水瓶放在当前地面（S10 B61a Q1053；00 总则 04 保守），
    /// 完成句物品段「瓶装净水×4」并照旧写放在地面。
    /// </summary>
    [Test]
    public void Filter_LegacyNoFilterBound_BottledOnGround()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        var f = Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Start(s, ActionRequest.FilterWater(jug.InstanceId));
        s.Main!.ToolInstanceId = null;   // 起点：旧档在办（无绑定滤水器）
        Run(s);
        Assert.That(f.LiquidMl, Is.EqualTo(0));
        Assert.That(s.Items.Where(i => i.ItemId == Bottle && i.Owner == s.Ground).Select(i => (i.LiquidId, i.LiquidMl)),
            Is.EqualTo(Enumerable.Repeat(((string?)Clean, 500), 4)));
        Assert.That(s.Log.Last(l => l.Kind == "ActionCompleted").Text, Does.Contain("瓶装净水×4").And.Contain("产物已放在"));
    }

    // ───────────── 净水片（Q1136 A、Q1127、Q1138、Q1179） ─────────────

    /// <summary>暂用句模板（02 Q1127、Q1136）：已选、确认键、列表小字、材料行。</summary>
    [Test]
    public void PurifyCopy_Templates()
    {
        Assert.That(PurifyCopy.PickedText(1500, 2000), Is.EqualTo("已选1500/2000毫升"));
        Assert.That(PurifyCopy.ConfirmText(20), Is.EqualTo("用净水片（20分钟后变净水）"));
        Assert.That(PurifyCopy.RowLabelText(20), Is.EqualTo("（放片后20分钟，可做别的事）"));
        Assert.That(PurifyCopy.MaterialText(1500, 2000), Is.EqualTo("脏水 1500/2000毫升"));
        Assert.That(FilterCopy.MaterialSourceText(2000), Is.EqualTo("单只容器脏水2000毫升"));
    }

    /// <summary>Q1136 A 勾选层同处按实例先后（开发记录 B61a2b.4）。</summary>
    [Test]
    public void Tablet_Candidates_SamePlace_ById()
    {
        var s = Fresh();
        var a = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var b = Make(s, Bottle, ItemInstance.Carried, Dirty, 300);
        var c = Make(s, Bottle, ItemInstance.Carried, Dirty, 200);
        Assert.That(E.TabletCandidates(s).Select(r => r.InstanceId), Is.EqualTo(Ids(new[] { a, b, c })));
    }

    /// <summary>Q1136 A「整只现存脏水都可用」：正被滤芯处理按毫升预留作来源的满壶不列入净水片勾选。</summary>
    [Test]
    public void Tablet_Candidates_ExcludeHeldSource()
    {
        var s = Fresh();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Assert.That(E.TabletCandidates(s).Select(r => r.InstanceId), Is.EqualTo(new[] { jug.InstanceId }), "对照：开工前可勾");
        Start(s, ActionRequest.FilterWater(jug.InstanceId));
        Assert.That(E.TabletCandidates(s), Is.Empty);
    }

    /// <summary>所选里混进一件已不合格的（这里是不存在的实例号）：即使其余正好 2,000 毫升也拒「容器已变，请重选。」。</summary>
    [Test]
    public void Tablet_OnePickGone_Changed()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        Assert.That(E.TabletBlocked(s, new[] { jug.InstanceId, 999999 }, false, null, out _), Is.EqualTo(Changed));
    }

    /// <summary>
    /// Q1136 A「确认耗 1 片（可经授权由同伴补）」：净水片只在林昭身上，用净水片的同伴报价可勾，带报价确认成功、林昭的片用掉；不授权时沿原「缺少净水片（0/1）」。
    /// </summary>
    [Test]
    public void Tablet_FromCompanion_WithConsent()
    {
        var s = WithLin();
        E.CreateItems(s, "purification_tablet", 1, Bag(Lin));
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        Assert.That(E.TabletBlocked(s, new[] { jug.InstanceId }, false, null, out _), Is.EqualTo("缺少净水片（0/1）"));
        var q = E.TabletCompanionQuote(s, true);
        Assert.That((q.Show, q.Active), Is.EqualTo((true, true)));
        Ok(E.DoInstant(s, InstantRequest.UseTablet(new[] { jug.InstanceId }, true, q.Key)));
        Assert.That((Count(s, "purification_tablet"), E.IsPurifying(s, jug)), Is.EqualTo((0, true)));
    }

    /// <summary>门槛沿原句：行动进行中「行动进行中，不能整理物品」；战斗中用片「战斗中不能整理物品或饮水」、战斗中不能取消；制造等级不够沿原「需要制造1级（当前0级）」（配置 minSkills crafting 1）。</summary>
    [Test]
    public void Tablet_Gates_OriginalSentences()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 2, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        var two = Make(s, Canteen, s.Ground, Dirty, 2000);
        var ids = new[] { jug.InstanceId };

        s.Skills["crafting"].Level = 0;
        Assert.That(E.TabletBlocked(s, ids, false, null, out _), Is.EqualTo("需要制造1级（当前0级）"));
        s.Skills["crafting"].Level = 1;

        Start(s, ActionRequest.Wait(30));
        Assert.That(E.TabletBlocked(s, ids, false, null, out _), Is.EqualTo("行动进行中，不能整理物品"));
        E.Cancel(s);

        UseTabletOk(s, two);
        s.Battle = new BattleState();   // 起点：战斗中
        Assert.That(E.TabletBlocked(s, ids, false, null, out _), Is.EqualTo("战斗中不能整理物品或饮水"));
        Assert.That(E.DoInstant(s, InstantRequest.CancelTablet(two.InstanceId)).Ok, Is.False, "战斗中不能取消（即时操作统一门槛先拦）");
        Assert.That(E.IsPurifying(s, two), Is.True, "没取消");
    }

    private void UseTabletOk(GameState s, params ItemInstance[] cs) => Ok(E.DoInstant(s, InstantRequest.UseTablet(Ids(cs))));

    /// <summary>取消一件不存在的容器（另有一批在处理中）：拒「容器已变，请重选。」，不抛异常，那一批不动。</summary>
    [Test]
    public void Tablet_CancelUnknown_Changed()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        UseTabletOk(s, jug);
        Assert.That(E.DoInstant(s, InstantRequest.CancelTablet(999999)).Reason, Is.EqualTo(Changed));
        Assert.That(E.IsPurifying(s, jug), Is.True);
    }

    /// <summary>一批净水片占一个新编号（批次号取下一个实例号），之后新建的物品实例号不与已有的重复。</summary>
    [Test]
    public void Tablet_BatchId_TakesFreshId()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        var next = s.NextInstanceId;
        UseTabletOk(s, jug);
        Assert.That((s.PurifyBatches.Single().BatchId, s.NextInstanceId), Is.EqualTo((next, next + 1)));
        var later = E.CreateItems(s, "cloth", 1, ItemInstance.Carried).Single();
        Assert.That(s.Items.Count(i => i.InstanceId == later.InstanceId), Is.EqualTo(1));
        Assert.That(later.InstanceId, Is.Not.EqualTo(s.PurifyBatches.Single().BatchId));
    }

    /// <summary>
    /// Q1127：处理中的锅不能丢弃水（「净水片处理中，不能加水、倒水或丢弃水。」暂用）；Q1138 A：处理中的锅不能放进火堆（同句，拖放静默）。
    /// 对照：放片前锅水可丢、锅可放进火堆。锅 1,000＋两瓶各 500＝2,000。
    /// </summary>
    [Test]
    public void Tablet_Pot_NoDiscardWater_NoFire()
    {
        var s = Fresh();
        E.DebugBuildAllWorkshops(s);
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var pot = DirtyPot(s, ItemInstance.Carried, 10);
        var b1 = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        var b2 = Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        Assert.That(E.DiscardViewOf(s, DiscardTarget.PotWater(pot.InstanceId, Dirty)).Blocked, Is.Null, "对照：放片前可丢");
        Assert.That(E.MaxPutInFire(s, pot, out var why0), Is.EqualTo(1), why0);
        Assert.That(E.ResolveDrop(s, DropSource.Parse($"card:{pot.Owner}|pot|{pot.InstanceId}")!, DropTarget.Parse($"fire:{s.Ground}")!).Ok, Is.True, "对照：放片前可拖上火堆");
        UseTabletOk(s, pot, b1, b2);
        Assert.That(E.DiscardViewOf(s, DiscardTarget.PotWater(pot.InstanceId, Dirty)).Blocked, Is.EqualTo(Locked));
        Assert.That(E.MaxPutInFire(s, pot, out var why), Is.EqualTo(0));
        Assert.That(why, Is.EqualTo(Locked));
        var drop = E.ResolveDrop(s, DropSource.Parse($"card:{pot.Owner}|pot|{pot.InstanceId}")!, DropTarget.Parse($"fire:{s.Ground}")!);
        Assert.That((drop.Ok, drop.Silent), Is.EqualTo((false, true)), "Q1138 A：拖到火堆静默");
    }

    /// <summary>存档副本（GameState.Clone）里的净水片批次是独立副本：改副本绑定的容器不影响原局。</summary>
    [Test]
    public void PurifyBatches_CloneIsDeep()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, ItemInstance.Carried, Dirty, 2000);
        UseTabletOk(s, jug);
        var c = s.Clone();
        c.PurifyBatches[0].ContainerIds.Add(42);
        c.PurifyBatches[0].DoneMinute += 5;
        Assert.That(s.PurifyBatches[0].ContainerIds, Is.EqualTo(new[] { jug.InstanceId }));
        Assert.That(s.PurifyBatches[0].DoneMinute, Is.EqualTo(c.PurifyBatches[0].DoneMinute - 5));
    }

    // ───────────── 配方用水（Q1108、Q1177） ─────────────

    /// <summary>
    /// Q1108：盐水剂的盐由林昭补（授权），净水 500 毫升仍全数从本人随身瓶取（同伴补的盐不抵水）；完成后瓶空、林昭的盐用掉。
    /// </summary>
    [Test]
    public void Craft_CompanionSalt_WaterStillAllMine()
    {
        var s = WithLin();
        E.DebugBuildAllWorkshops(s);
        s.Skills["medicine"].Level = 1;
        s.Items.RemoveAll(i => i.ItemId == "salt");
        E.CreateItems(s, "salt", 1, Bag(Lin));
        var bottle = Make(s, Bottle, ItemInstance.Carried, Clean, 500);
        var q = E.CraftCompanionQuote(s, E.Recipe("make_saline"), 1, true);
        Assert.That(q.Active, Is.True);
        Start(s, new ActionRequest { Type = ActionType.Craft, TargetId = "make_saline", UseCompanions = true, SupplyKey = q.Key });
        Assert.That(E.ContainerHeldMl(s, bottle), Is.EqualTo(500));
        Run(s);
        Assert.That((bottle.LiquidMl, Count(s, "salt"), Count(s, "saline")), Is.EqualTo((0, 0, 1)));
    }

    // ───────────── 净水台只从容器投水（Q1053、Q1110） ─────────────

    private GameState Workshop()
    {
        var s = New();
        s.Skills["crafting"].Level = 3;
        s.Progress.Flags.Add("h03_ceramic_notice_read");
        foreach (var (id, n) in new[] { ("stone", 8), ("clay", 6), ("iron_plate", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("build_kiln", null, null, 1));
        Run(s);
        foreach (var (id, n) in new[] { ("ceramic_shell", 4), ("plank", 2), ("cloth", 2) }) E.CreateItems(s, id, n, s.Ground);
        Start(s, ActionRequest.Craft("build_water_station", null, null, 1));
        Run(s);
        s.Items.RemoveAll(i => i.ItemId is "clay" or "charcoal" or Dirty or "filter_media" or "ceramic_shell" or Clean);
        s.Items.RemoveAll(i => E.IsWaterContainer(i) || i.Owner.StartsWith("pot:"));
        return s;
    }

    /// <summary>
    /// Q1053／Q1110：地上残留的 20 张脏水卡（旧档残留）不算净水台投料来源——只有它时 0 批；滤材照常按份数计。
    /// 加一只 2,000 毫升脏水壶后投一批：水全从壶取，水卡一张不动。
    /// </summary>
    [Test]
    public void Station_LooseCards_NotFed_ContainersAre()
    {
        var s = Workshop();
        var rc = E.Recipe("ex_station_water");
        E.CreateItems(s, Dirty, 20, s.Ground);
        E.CreateItems(s, "filter_media", 1, s.Ground);
        Assert.That(E.StationBatchAffordable(s, rc), Is.EqualTo(0));
        Assert.That((E.RecipeOwnCount(s, rc, Dirty), E.RecipeOwnCount(s, rc, "filter_media")), Is.EqualTo((0, 1)));
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Ok(E.StartStationBatch(s, "ex_station_water", "w"));
        Assert.That((jug.LiquidMl, Count(s, Dirty, s.Ground)), Is.EqualTo((0, 20)));
    }

    // ───────────── 地牢预告完整批次（Q1140 A、Q1176 A） ─────────────

    private GameState Budget()
    {
        var s = Fresh();
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        return s;
    }

    private (int Tablets, int Filters, int Ml) Treat(GameState s)
    {
        var b = E.ExpeditionWaterBudget(s, "d01");
        return (b.TabletBatches, b.FilterBatches, b.TreatableMl);
    }

    /// <summary>Q1176 A「全队当前随身」：当前区地面的满壶不算——只有它和净水片时可处理 0；同一只壶带在身上时 2,000（单只正好一批）。</summary>
    [Test]
    public void Budget_GroundCanteen_NotCounted_CarriedIs()
    {
        var s = Budget();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var jug = Make(s, Canteen, s.Ground, Dirty, 2000);
        Assert.That(Treat(s), Is.EqualTo((0, 0, 0)));
        jug.Owner = ItemInstance.Carried;
        Assert.That(Treat(s), Is.EqualTo((1, 0, 2000)));
    }

    /// <summary>Q1140 noFilter 的「可用滤水器」按合法空滤水器：随身只有带水的滤水器时没有；另有一只空的时有。</summary>
    [Test]
    public void Budget_HasFilter_EmptyOnly()
    {
        var s = Budget();
        E.CreateItems(s, "filter_cartridge", 1, ItemInstance.Carried);
        Make(s, Filter, ItemInstance.Carried, Clean, 500);
        Assert.That(E.ExpeditionWaterBudget(s, "d01").HasFilter, Is.False);
        Make(s, Filter, ItemInstance.Carried);
        Assert.That(E.ExpeditionWaterBudget(s, "d01").HasFilter, Is.True);
    }

    /// <summary>Q1140／Q1136「同一容器只进一组」：三只各 1,000 毫升的壶、净水片 3 片——只能凑出一组正好 2,000，可处理 2,000（不是 4,000）。</summary>
    [Test]
    public void Budget_Tablets_EachContainerOnce()
    {
        var s = Budget();
        E.CreateItems(s, "purification_tablet", 3, ItemInstance.Carried);
        foreach (var _ in Enumerable.Range(0, 3)) Make(s, Canteen, ItemInstance.Carried, Dirty, 1000);
        Assert.That(Treat(s), Is.EqualTo((1, 0, 2000)));
    }

    /// <summary>Q1140：四只各 1,000 毫升的壶、净水片 2 片——两组，可处理 4,000。</summary>
    [Test]
    public void Budget_Tablets_TwoGroups()
    {
        var s = Budget();
        E.CreateItems(s, "purification_tablet", 2, ItemInstance.Carried);
        foreach (var _ in Enumerable.Range(0, 4)) Make(s, Canteen, ItemInstance.Carried, Dirty, 1000);
        Assert.That(Treat(s), Is.EqualTo((2, 0, 4000)));
    }

    /// <summary>
    /// Q1140／Q1136 整件凑正好 2,000：锅 1,000、壶 700、两瓶各 500——锅＋两瓶正好一组（壶 700 凑不进），可处理 2,000。
    /// </summary>
    [Test]
    public void Budget_Tablets_MixedSizes_FindsExactGroup()
    {
        var s = Budget();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        DirtyPot(s, ItemInstance.Carried, 10);
        Make(s, Canteen, ItemInstance.Carried, Dirty, 700);
        Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        Make(s, Bottle, ItemInstance.Carried, Dirty, 500);
        Assert.That(Treat(s), Is.EqualTo((1, 0, 2000)));
    }

    // ───────────── 旧档在办、无容器记录的换水与救助水（Q1053 撤水卡；00 总则 04） ─────────────

    /// <summary>
    /// 旧档在办换净水（报价 5 份、没有容器记录）：结果句物品段沿 B61a1「瓶装净水×1」，重量按 5 份×100 克＝0.50 公斤（配置 clean_water 100 克／份），照旧写放在当前地面，后接原「按第{报价日}日报价，计入第{开工日}日额度（已用1/{日额}包）」。
    /// </summary>
    [Test]
    public void Trade_Legacy_ResultText_Bottled()
    {
        var s = New();
        E.DebugMapTeleport(s, "h05_appraisal");
        ReadDialogues(s);
        foreach (var c in s.Items.Where(i => i.IsCarried && E.IsWaterContainer(i)).ToList()) c.Owner = "camp";
        var sample = E.CreateItems(s, "active_substance_white_unidentified", 1, ItemInstance.Carried, false, new ItemSource { WorldEnemyId = 1, BattleId = 9, GrantEventId = "b61a2b" }).Single();
        E.AppraisalPreview(s);
        s.City.Quotes.Single().Offers["white_for_water"] = 5;
        var b = Make(s, Bottle, ItemInstance.Carried);
        Ok(E.StartAppraisalTrade(s, sample.InstanceId, "white_for_water", null, b.InstanceId));
        s.City.Pending!.WaterContainerId = null;   // 起点：旧档在办（无容器记录、未锁容器）
        s.Main!.LockedItemIds.Clear();
        Run(s);
        ReadDialogues(s);
        Assert.That(s.Log.Any(l => l.Text.Contains("瓶装净水×1（普通，0.50公斤）已放在") && l.Text.Contains("地面（不会自动入包）；按第") && l.Text.Contains("日额度（已用1/")), Is.True,
            string.Join("\n", s.Log.TakeLast(5).Select(l => l.Text)));
    }

    /// <summary>旧档在办领救助净水（500 毫升、没有容器记录）：发 1 只水瓶放在当前地面，结果句「瓶装净水×1已放在{区}地面。可自行领取。」。</summary>
    [Test]
    public void Relief_Legacy_ResultText_Bottled()
    {
        var s = New();
        s.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        E.DebugMapTeleport(s, "c04_alms");
        ReadDialogues(s);
        SetStats(s, 15, 30, 30, 15, 80, 70);
        foreach (var c in s.Items.Where(i => i.IsCarried && E.IsWaterContainer(i)).ToList()) c.Owner = "camp";
        var g = Make(s, Bottle, s.Ground);
        Ok(E.StartCityService(s, "church_relief_ration", GameState.PlayerId, "relief_water", null, g.InstanceId));
        s.City.Pending!.WaterContainerId = null;   // 起点：旧档在办（无容器记录、未锁容器）
        s.Main!.LockedItemIds.Clear();
        Run(s);
        ReadDialogues(s);
        Assert.That(g.LiquidMl, Is.EqualTo(0));
        Assert.That(s.Items.Where(i => i.ItemId == Bottle && i.Owner == s.Ground && i.InstanceId != g.InstanceId).Select(i => (i.LiquidId, i.LiquidMl)),
            Is.EqualTo(new[] { ((string?)Clean, 500) }));
        Assert.That(s.Log.Any(l => l.Text.Contains("瓶装净水×1已放在") && l.Text.Contains("地面。可自行领取。")), Is.True,
            string.Join("\n", s.Log.TakeLast(5).Select(l => l.Text)));
    }
}
