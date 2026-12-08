using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B65a「用于…」目标选择器（内核部分）。
/// S07 D12（含 B65 Q1071 B、Q1117 B 段与 B65 验收）、S14 D12-01／D12-03／D12-04、S12 Q1117、02 Q1072 A（行「{短动作} · {目标名}」、同名「（第{n}个）」、
/// 槽「{设施名} · 加工位{序号}」）、Q1118 A（选中按原默认流程）；同行者行「喂食 · {姓名}」「喂水 · {姓名}」「用药 · {姓名}」与用药拒绝前缀「{姓名}：」为派活给定暂用句。
/// 短动作沿 S07 D11／02 Q1068（B64b1 已定）。
/// </summary>
public class B65aUseForTests : TestBase
{
    private const string Camp = "camp";
    private const string Lin = "npc_lin_zhao";
    private const string Tang = "npc_tang_li";
    private const string Carried = ItemInstance.Carried;

    private static DropSource Group(string owner, string item) => DropSource.Parse($"card:{owner}|{item}")!;
    private static DropSource One(ItemInstance i) => DropSource.Parse($"card:{i.Owner}|{i.ItemId}|{i.InstanceId}")!;

    private static List<string> Texts(List<UseForOption> list) => list.Select(o => o.Text).ToList();

    private int Count(GameState s, string item, string owner) => s.Items.Where(i => i.ItemId == item && i.Owner == owner).Sum(i => i.Count);

    /// <summary>营地，清掉测试用到的物品（开局随身／地面的木材、打火器、水瓶、锅等），火堆熄着、燃料按需。</summary>
    private GameState CampClean(params string[] items)
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        var drop = new HashSet<string>(items.Concat(new[] { "wood", "lighter", "water_bottle", "pot", "ration_canteen", "bandage", "raw_meat", "cloth", "rope", "stone", "fiber" }));
        s.Items.RemoveAll(i => drop.Contains(i.ItemId));
        return s;
    }

    /// <summary>林昭（与唐梨）入队同行（招募前置旗标同 B28 样板）。</summary>
    private void Recruit(GameState s, params string[] ids)
    {
        s.Progress.Flags.Add("hub_registered");
        s.Progress.Flags.Add("church_route_record");
        s.Progress.Flags.Add("academy_safety_record");
        foreach (var id in ids) E.DebugRecruit(s, id);
        foreach (var a in s.Actors.Values) { a.Stats.Satiety = 50; a.Stats.Hydration = 50; a.Stats.Morale = 50; }
    }

    private static void Bleed(ActorState a)
    {
        a.Body.BleedTriggers = 3;
        a.Body.BleedDamage = 0.4;
    }

    // ───────────── 原卡对卡／卡对槽用途 ─────────────

    /// <summary>
    /// S14 D12-03（Q1118 A）：随身 3 份木材，「用于…」列「添燃料 · 火堆」（S07 D11 短动作「添燃料」、Q1072 A 行格式），选中解析为原添燃料，默认 1 份（与普通松手同一请求）；
    /// 打开、浏览前后存档逐字相同（S07 D12「打开清单、浏览和取消均不执行动作」）。普通移动、合堆不列（D12「普通移动……继续用既有拖拽」）。
    /// </summary>
    [Test]
    public void D12_03_Wood_AddFuelRow_DefaultOne_ReadOnly()
    {
        var s = CampClean();
        E.CreateItems(s, "wood", 3, Carried);
        var ground = E.CreateItems(s, "wood", 1, Camp).Single();
        var merge = E.ResolveDrop(s, Group(Carried, "wood"), DropTarget.Parse($"card:{E.CardKey(ground)}")!);
        Assert.That((merge.Ok, merge.Short), Is.EqualTo((true, "合堆")), "起点：地面同类木材卡是合法合堆落点（拖放仍可合堆）");
        var before = SaveSerializer.Serialize(s);
        var list = E.UseForOptions(s, Group(Carried, "wood"), null);
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "打开、浏览只读");
        Assert.That(Texts(list), Does.Contain("添燃料 · 火堆"));
        Assert.That(list.Select(o => o.Intent?.Short), Has.None.EqualTo("移动").And.None.EqualTo("合堆").And.None.EqualTo("调整位置"));
        var row = E.UseForPick(s, Group(Carried, "wood"), null, list.Single(o => o.Text == "添燃料 · 火堆").Key, out var why);
        Assert.That(row, Is.Not.Null, why);
        Assert.That((row!.Kind, row.Intent!.Verb, row.Intent.Instant!.Count, row.Intent.AskQuantity, row.Intent.DefaultQuantity), Is.EqualTo((UseForKind.Drop, DropVerb.AddFuel, 1, false, 0)),
            "Q1118 A：木材添燃料默认 1 份（与普通松手同一请求）");
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "选中重验也只读（提交由壳走原执行）");
    }

    /// <summary>S07 D12 B65：打火器「用于…」列「点火 · 火堆」（燃料够、火未燃），选中为原点火行动（松手即开始那一条）。配对：火已燃时不列。</summary>
    [Test]
    public void D12_Lighter_IgniteRow_PairLitNone()
    {
        var s = CampClean();
        var l = E.CreateItems(s, "lighter", 1, Carried).Single();
        var fac = E.FireAt(s, Camp)!.Fac;
        fac.FireLit = false;
        fac.FuelMinutes = 120;
        var list = E.UseForOptions(s, One(l), null);
        Assert.That(Texts(list), Does.Contain("点火 · 火堆"));
        var row = list.Single(o => o.Text == "点火 · 火堆");
        Assert.That((row.Intent!.Verb, row.Intent.StartsAction), Is.EqualTo((DropVerb.Ignite, true)));
        fac.FireLit = true;
        Assert.That(Texts(E.UseForOptions(s, One(l), null)), Has.None.EqualTo("点火 · 火堆"), "配对：火已燃不能点火就不列");
    }

    /// <summary>
    /// Q1072 A：同名目标按当前显示顺序加「（第{n}个）」——装净水的瓶「用于…」列两只空水瓶「倒水 · 空水瓶（第1个）」「倒水 · 空水瓶（第2个）」（短动作「倒水」S07 D11／Q1068，
    /// 三态名「空水瓶」S10 D6），两行身份不同。配对：只有一只空瓶时不加序号。
    /// </summary>
    [Test]
    public void Q1072_SameNameTargets_Numbered_PairSingleNoSuffix()
    {
        var s = CampClean();
        var full = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        full.LiquidId = "clean_water";
        full.LiquidMl = 500;
        var a = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        var one = E.UseForOptions(s, One(full), null).Where(o => o.Text.StartsWith("倒水")).ToList();
        Assert.That(Texts(one), Is.EqualTo(new[] { "倒水 · 空水瓶" }), "配对：一只空瓶不加序号");
        var b = E.CreateItems(s, "water_bottle", 1, Camp).Single();
        var two = E.UseForOptions(s, One(full), null).Where(o => o.Text.StartsWith("倒水")).ToList();
        Assert.That(Texts(two), Is.EqualTo(new[] { "倒水 · 空水瓶（第1个）", "倒水 · 空水瓶（第2个）" }));
        Assert.That(two.Select(o => o.TargetKey), Is.EqualTo(new[] { $"card:{Carried}|water_bottle|{a.InstanceId}", $"card:{Camp}|water_bottle|{b.InstanceId}" }), "按显示顺序：随身在前、地面在后");
    }

    /// <summary>
    /// S14 D12-01：空水瓶「用于…」看实际同区可用水源——溪边「取水 · 脏水源」（短动作「取水」S07 D11），选中为原取水行动、绑定这只瓶。
    /// 选好后这只瓶失去容量：重验拒绝「物品已变，请重选。」、不换另一只同名空瓶，存档不变。
    /// </summary>
    [Test]
    public void D12_01_EmptyBottle_DrawWater_BoundBottle_NoSwap()
    {
        var s = CampClean();
        E.DebugMapTeleport(s, "stream");
        if (s.Locations["stream"].Progress < 100) E.DebugSetProgress(s, "stream", 100);
        for (var k = 0; k < 128 && E.DialogueLocked(s); k++) E.AckDialogue(s, E.CurrentDialogueLine(s)!.LineId);
        s.Resources["water"].Discovered = true;
        var bottle = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        var other = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        var list = E.UseForOptions(s, One(bottle), bottle.InstanceId);
        Assert.That(Texts(list), Does.Contain("取水 · 脏水源"));
        var row = list.Single(o => o.Text == "取水 · 脏水源");
        Assert.That((row.Intent!.Verb, row.Intent.Action!.ContainerInstanceId), Is.EqualTo((DropVerb.DrawWater, (int?)bottle.InstanceId)));

        bottle.LiquidId = "clean_water";
        bottle.LiquidMl = 500;   // 选好后失去容量：取水静默（S07 D6），没有领域原因
        var before = SaveSerializer.Serialize(s);
        Assert.That(E.UseForPick(s, One(bottle), bottle.InstanceId, row.Key, out var why), Is.Null, "失去容量：拒绝");
        Assert.That(why, Is.EqualTo("物品已变，请重选。"), "S07 D12：失效原因无领域文本时的原句");
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "没有水量凭空产生");
        Assert.That(E.UseForOptions(s, One(other), other.InstanceId).Single(o => o.Text == "取水 · 脏水源").Intent!.Action!.ContainerInstanceId, Is.EqualTo(other.InstanceId),
            "另一只同名瓶只在点它自己时才是来源");
    }

    /// <summary>
    /// S07 D12「若打开后状态变化导致已选源或目标不可用，按领域原原因退出……失效原因无领域文本时用「物品已变，请重选。」」：火堆燃料满后选「添燃料 · 火堆」拒绝，原因为原燃料容量句；
    /// 不知道的行身份为「物品已变，请重选。」。
    /// </summary>
    [Test]
    public void D12_StalePick_DomainReason_OrStale()
    {
        var s = CampClean();
        E.CreateItems(s, "wood", 3, Carried);
        var key = E.UseForOptions(s, Group(Carried, "wood"), null).Single(o => o.Text == "添燃料 · 火堆").Key;
        var fac = E.FireAt(s, Camp)!.Fac;
        fac.FuelMinutes = E.FuelCapOf(fac);
        Assert.That(E.UseForPick(s, Group(Carried, "wood"), null, key, out var why), Is.Null);
        Assert.That(why, Is.EqualTo($"至少需要60分钟空余容量（燃料上限{fac.FuelMinutes}分钟）"), "取原落点此刻的原燃料容量句（S09 木材每份 60 分钟）");
        Assert.That(E.UseForPick(s, Group(Carried, "wood"), null, "x#y", out var why2), Is.Null);
        Assert.That(why2, Is.EqualTo("物品已变，请重选。"));
    }

    /// <summary>
    /// 材料拖材料有两条以上配方候选时（拖动卡面「选择操作」，Q1070 A），「用于…」这一行写「查看可制作的配方 · {目标名}」（暂用，沿 Q1068 一条候选时的原短动作，开发记录 B65a.5），
    /// 选中仍是原候选预览（PreviewRecipe，两条以上配方）。
    /// </summary>
    [Test]
    public void MaterialPairManyRecipes_RowUsesRecipesWord()
    {
        var s = CampClean();
        var mats = Cfg.Items.Select(i => i.Id).Where(E.IsRecipeMaterial).ToList();
        (string a, string b)? many = null;
        foreach (var a in mats)
            foreach (var b in mats)
                if (many == null && a != b && E.DropRecipeCandidates(s, new[] { a, b }, false).Count >= 2) many = (a, b);
        Assert.That(many, Is.Not.Null, "起点：配置里有两条以上候选的材料对（同 B64b1 Q1070 用例）");
        var (ma, mb) = many!.Value;
        s.Items.RemoveAll(i => i.ItemId == ma || i.ItemId == mb);
        E.CreateItems(s, ma, 1, Carried);
        var target = E.CreateItems(s, mb, 1, Camp).Single();
        var rows = E.UseForOptions(s, Group(Carried, ma), null).Where(o => o.TargetKey == $"card:{E.CardKey(target)}").ToList();
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].Text, Is.EqualTo("查看可制作的配方 · " + E.ItemName(mb)));
        Assert.That((rows[0].Intent!.Verb, rows[0].Intent!.Recipes.Count >= 2), Is.EqualTo((DropVerb.PreviewRecipe, true)), "选中仍开原候选面板");
    }

    /// <summary>Q1072 A「设施内的槽写{设施名} · 加工位{序号}」：拖入晾制位一行写「投入{物名}×{n} · 晾制架 · 加工位1」（晾制位投料短动作沿 B64b1）；默认份数同普通松手（Q1118 A）。</summary>
    [Test]
    public void Q1072_DryingSlotRow_SlotName_DefaultQuantity()
    {
        var s = CampClean("berry");
        E.CreateItems(s, "wood", 4, s.Ground);
        E.CreateItems(s, "rope", 2, s.Ground);
        Start(s, ActionRequest.Craft("build_drying_rack"));
        Run(s);
        Assert.That(E.DryingRackHere(s), Is.True, "起点：营地建好晾制架（同 B59a 起点）");
        E.CreateItems(s, "berry", 3, Carried);
        var list = E.UseForOptions(s, Group(Carried, "berry"), null);
        var rows = list.Where(o => o.TargetKey.StartsWith("dryslot:")).ToList();
        Assert.That(rows.Count, Is.EqualTo(8), "八个空位各一行（S11 Q170 晾制架八位）");
        Assert.That(rows[0].Text, Is.EqualTo("投入野果×2 · 晾制架 · 加工位1"), "B59a 暂用落点短句＋Q1072 A 槽名");
        Assert.That(rows[7].Text, Is.EqualTo("投入野果×2 · 晾制架 · 加工位8"));
        Assert.That(rows[0].Intent!.DefaultQuantity, Is.EqualTo(2), "野果2→果干1：默认按本位缺口 2 份（S11 Q1033 A，同普通松手）");
    }

    /// <summary>D12「目标只列……真实实例」：没有任何合法用途时为空（壳据此隐藏入口）。死亡、战斗中也为空。配对：同一石块在材料能合成的场景下才有行。</summary>
    [Test]
    public void D12_NoCandidates_Empty_PairHasRows()
    {
        var s = CampClean();
        E.CreateItems(s, "wood", 2, Carried);
        Assert.That(E.UseForOptions(s, Group(Carried, "wood"), null), Is.Not.Empty, "配对：有火堆可添燃料");
        s.Progress.Dead = true;
        Assert.That(E.UseForOptions(s, Group(Carried, "wood"), null), Is.Empty, "死亡");
        s.Progress.Dead = false;
        s.Items.RemoveAll(i => i.ItemId == "wood");
        Assert.That(E.UseForOptions(s, Group(Carried, "wood"), null), Is.Empty, "卡已不在");
    }

    // ───────────── 同行者：喂食、喂水 ─────────────

    /// <summary>
    /// S07 D12 B65「食物、水和药品还可从这里选择符合对应条件的队友」、B65 验收：随身烤肉列每名在场同行者「喂食 · 林昭」「喂食 · 唐梨」，净水瓶「喂水 · 林昭」…；
    /// 选中为原食饮（Kind=Feed，同行者身份不变）。配对：没有同行者时没有这些行。
    /// </summary>
    [Test]
    public void B65_FeedAndWaterRows_PerCompanion_PairNone()
    {
        var s = CampClean("cooked_meat");
        var meat = E.CreateItems(s, "cooked_meat", 2, Carried).Single();
        Assert.That(E.UseForOptions(s, Group(Carried, "cooked_meat"), meat.InstanceId).Where(o => o.Kind == UseForKind.Feed), Is.Empty, "配对：没有同行者");
        Recruit(s, Lin, Tang);
        Assert.That(E.ActorDisplayName(s, Lin), Is.EqualTo("林昭"));
        Assert.That(E.ActorDisplayName(s, Tang), Is.EqualTo("唐梨"));
        var feed = E.UseForOptions(s, Group(Carried, "cooked_meat"), meat.InstanceId).Where(o => o.Kind == UseForKind.Feed).ToList();
        Assert.That(Texts(feed), Is.EqualTo(new[] { "喂食 · 林昭", "喂食 · 唐梨" }));
        Assert.That(feed.Select(o => o.ActorId), Is.EqualTo(new[] { Lin, Tang }));

        var bottle = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        bottle.LiquidId = "clean_water";
        bottle.LiquidMl = 500;
        var water = E.UseForOptions(s, One(bottle), bottle.InstanceId).Where(o => o.Kind == UseForKind.Feed).ToList();
        Assert.That(Texts(water), Is.EqualTo(new[] { "喂水 · 林昭", "喂水 · 唐梨" }));
        Assert.That(E.UseForPick(s, One(bottle), bottle.InstanceId, water[1].Key, out var why)!.ActorId, Is.EqualTo(Tang), why);
    }

    // ───────────── 同行者：用药（S12 Q1117） ─────────────

    /// <summary>
    /// S14 D12-04：林昭出血、唐梨健康满无出血——草药绷带「用于…」只列「用药 · 林昭」（唐梨此刻用药无效不列）；预估按林昭状态写「止血」；
    /// 只看清单与预估：药、时间、双方状态不变。
    /// </summary>
    [Test]
    public void D12_04_BandageRow_OnlyEligible_PreviewReadOnly()
    {
        var s = CampClean();
        Recruit(s, Lin, Tang);
        var lin = s.Actors[Lin];
        Bleed(lin);
        s.Actors[Tang].Stats.Health = s.Actors[Tang].Stats.HealthMax;
        var band = E.CreateItems(s, "bandage", 2, Carried).Single();
        var before = SaveSerializer.Serialize(s);
        var med = E.UseForOptions(s, Group(Carried, "bandage"), band.InstanceId).Where(o => o.Kind == UseForKind.Medicine).ToList();
        Assert.That(Texts(med), Is.EqualTo(new[] { "用药 · 林昭" }));
        Assert.That(E.MedicineOnEffectText(s, band.InstanceId, Lin), Does.StartWith("止血"), "预估写该队友实际效果（N02 附录：止血分列）");
        Assert.That(E.Preview(s, ActionRequest.UseOn(band.InstanceId, Lin)).ConfirmText, Is.EqualTo("给林昭使用1份草药绷带·5分钟"), "暂用：沿自用「使用1份{药名}·5分钟」");
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "未确认只预览：药、时间与状态不变");
        Assert.That(E.CanStart(s, ActionRequest.UseOn(band.InstanceId, Tang)), Is.EqualTo("唐梨：健康已满且没有出血，包扎没有效果"),
            "配对：唐梨无效——原自用原因前加「{姓名}：」");
    }

    /// <summary>
    /// S14 D12-04、S12 Q1117：确认后用 1 份，林昭止血，回血按主角医疗等级 1×(1+0.02×L)（主角 L5→+1.1，林昭自己 L1 不用），回血冷却写在林昭身上、
    /// 主角冷却不动；医疗经验（4）发给主角、林昭不涨；整次 5 分钟。结果句「给林昭使用1份草药绷带：已止血，健康+1.10，医疗经验+4。」（暂用标签＋N02 分项）。
    /// </summary>
    [Test]
    public void D12_04_Confirm_PatientGetsEffect_HealerGetsXp()
    {
        var s = CampClean();
        Recruit(s, Lin);
        var me = s.Actors[GameState.PlayerId];
        var lin = s.Actors[Lin];
        Bleed(lin);
        lin.Stats.Health = 5;
        me.Skills["medicine"] = new SkillState { Level = 5 };
        lin.Skills["medicine"] = new SkillState { Level = 1 };
        var meXp = me.Skills["medicine"].Xp;
        var meReady = me.BandageReadyAt;
        var t0 = s.GameMinute;
        var band = E.CreateItems(s, "bandage", 2, Carried).Single();
        var r = E.Start(s, ActionRequest.UseOn(band.InstanceId, Lin));
        Assert.That(r.Ok, Is.True, r.Reason);
        Assert.That(Count(s, "bandage", Carried), Is.EqualTo(1), "用 1 份");
        Assert.That((lin.Body.BleedTriggers, lin.Body.BleedDamage), Is.EqualTo((0, 0.0)), "林昭止血");
        Assert.That(lin.Stats.Health, Is.EqualTo(5 + 1.1).Within(1e-9), "按施药者医疗 L5：1×(1+0.02×5)");
        Assert.That(lin.BandageReadyAt, Is.EqualTo(t0 + 60), "回血冷却 60 分钟写给患者");
        Assert.That(me.BandageReadyAt, Is.EqualTo(meReady), "主角冷却不动");
        Assert.That(me.Skills["medicine"].Xp, Is.EqualTo(meXp + 4), "医疗经验 4 归施药者");
        Assert.That(lin.Skills["medicine"].Xp, Is.EqualTo(0), "患者不涨医疗经验");
        Assert.That(s.Log.Select(l => l.Text), Does.Contain("给林昭使用1份草药绷带：已止血，健康+1.10，医疗经验+4。"));
        Assert.That(s.Main?.PlannedMinutes, Is.EqualTo(5), "沿自用 5 分钟");
    }

    /// <summary>
    /// S14 D12-04「队友失效时重验拒绝，其他队友不代替」：选「用药 · 林昭」后林昭离队，确认被拒「林昭：目标不在同地点、同区域的同行队伍中。」（暂用），药与时间不变、唐梨不被用药。
    /// </summary>
    [Test]
    public void D12_04_PatientGone_Rejected_NoSubstitute()
    {
        var s = CampClean();
        Recruit(s, Lin, Tang);
        Bleed(s.Actors[Lin]);
        Bleed(s.Actors[Tang]);
        var band = E.CreateItems(s, "bandage", 1, Carried).Single();
        var key = E.UseForOptions(s, Group(Carried, "bandage"), band.InstanceId).Single(o => o.Text == "用药 · 林昭").Key;
        s.Party.Remove(Lin);   // 林昭不再同行（离队）
        var before = SaveSerializer.Serialize(s);
        Assert.That(E.UseForPick(s, Group(Carried, "bandage"), band.InstanceId, key, out var why), Is.Null);
        Assert.That(why, Is.EqualTo("林昭：目标不在同地点、同区域的同行队伍中。"));
        var r = E.Start(s, ActionRequest.UseOn(band.InstanceId, Lin));
        Assert.That((r.Ok, r.Reason), Is.EqualTo((false, why)));
        Assert.That(SaveSerializer.Serialize(s), Is.EqualTo(before), "无扣药、无推进时间");
        Assert.That(s.Actors[Tang].Body.BleedTriggers, Is.EqualTo(3), "唐梨不被代替");
    }

    /// <summary>
    /// S12 Q1117「止泻药粉、口服补液、应急恢复剂同样可用于合格同行者……前两者仍在目标本人共用冷却，恢复剂独立，三件仍无医疗经验」：
    /// 林昭腹泻时止泻药粉列「用药 · 林昭」，用后「缓解」冷却写在林昭身上、主角没有，主角无医疗经验。配对：没有腹泻时不列。
    /// </summary>
    [Test]
    public void Q1117_CareItem_PatientCooldown_NoXp_PairNoDiarrhea()
    {
        var s = CampClean("antidiarrheal_powder");
        Recruit(s, Lin);
        var me = s.Actors[GameState.PlayerId];
        var lin = s.Actors[Lin];
        var pow = E.CreateItems(s, "antidiarrheal_powder", 1, Carried).Single();
        Assert.That(E.UseForOptions(s, Group(Carried, "antidiarrheal_powder"), pow.InstanceId).Where(o => o.Kind == UseForKind.Medicine), Is.Empty, "配对：没有腹泻不列");
        lin.DiarrheaUntil = s.GameMinute + 300;
        Assert.That(Texts(E.UseForOptions(s, Group(Carried, "antidiarrheal_powder"), pow.InstanceId).Where(o => o.Kind == UseForKind.Medicine).ToList()), Is.EqualTo(new[] { "用药 · 林昭" }));
        var meXp = me.Skills.TryGetValue("medicine", out var sk) ? sk.Xp : 0;
        var t0 = s.GameMinute;
        var r = E.Start(s, ActionRequest.UseOn(pow.InstanceId, Lin));
        Assert.That(r.Ok, Is.True, r.Reason);
        Assert.That(lin.Cooldowns["relief"], Is.EqualTo(t0 + 360), "缓解冷却 360 分钟写给患者");
        Assert.That(me.Cooldowns.ContainsKey("relief"), Is.False, "主角没有冷却");
        Assert.That(lin.DiarrheaUntil, Is.EqualTo(t0 + 300 - 120), "腹泻剩余减 120 分钟（止泻药粉原效果）");
        Assert.That(me.Skills.TryGetValue("medicine", out var sk2) ? sk2.Xp : 0, Is.EqualTo(meXp), "护理品无医疗经验");
    }

    /// <summary>S12 Q1117「现有可战外主动自用……的药品」：不是药品、护理品的物品不能走给同行者用药（请求被拒「这件物品不能给同行者使用。」暂用），清单也不列。配对：绷带可以。</summary>
    [Test]
    public void Q1117_NonMedicine_Rejected_PairBandage()
    {
        var s = CampClean("cooked_meat");
        Recruit(s, Lin);
        Bleed(s.Actors[Lin]);
        var meat = E.CreateItems(s, "cooked_meat", 1, Carried).Single();
        Assert.That(E.CanStart(s, ActionRequest.UseOn(meat.InstanceId, Lin)), Is.EqualTo("这件物品不能给同行者使用。"));
        Assert.That(E.UseForOptions(s, Group(Carried, "cooked_meat"), meat.InstanceId).Where(o => o.Kind == UseForKind.Medicine), Is.Empty);
        var band = E.CreateItems(s, "bandage", 1, Carried).Single();
        Assert.That(E.CanStart(s, ActionRequest.UseOn(band.InstanceId, Lin)), Is.Null, "配对：绷带可给出血的林昭");
    }
}
