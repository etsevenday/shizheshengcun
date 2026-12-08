using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B65a 变异测试补测（tools/stryker-batch.py b3228d27..c12006cc 的存活与无覆盖项）：只补测试，期望值出处同 B65aUseForTests——
/// S07 D12（候选只列本地图当前真实目标、原卡对卡用途、选中重验）、S07 D14、Q1072 A（行格式、同名序号按当前显示顺序）、S12 Q1117（给同行者用药的实例、患者、效果与日志）、
/// 燃料站短动作「添燃料」（S07 D11／02 Q1068，B64b1 已定）与 Q941 A 先开数量窗，工地「投入材料」（S09 D26，B64b1 短动作）。
/// </summary>
public class B65aMutationGapTests : TestBase
{
    private const string Camp = "camp";
    private const string Lin = "npc_lin_zhao";
    private const string Tang = "npc_tang_li";
    private const string Carried = ItemInstance.Carried;

    private static DropSource Group(string owner, string item) => DropSource.Parse($"card:{owner}|{item}")!;
    private static DropSource One(ItemInstance i) => DropSource.Parse($"card:{i.Owner}|{i.ItemId}|{i.InstanceId}")!;
    private static List<string> Texts(IEnumerable<UseForOption> list) => list.Select(o => o.Text).ToList();

    private GameState CampClean(params string[] items)
    {
        var s = New();
        s.SpawnNextCheck = int.MaxValue;
        s.PatrolNextCheck = int.MaxValue;
        var drop = new HashSet<string>(items.Concat(new[] { "wood", "lighter", "water_bottle", "pot", "ration_canteen", "bandage", "raw_meat", "cloth", "rope", "stone", "fiber", "charcoal" }));
        s.Items.RemoveAll(i => drop.Contains(i.ItemId));
        return s;
    }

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

    private static ItemInstance Water(ItemInstance b)
    {
        b.LiquidId = "clean_water";
        b.LiquidMl = 500;
        return b;
    }

    // ───────────── 候选落点（UseForTargets） ─────────────

    /// <summary>S07 D12「目标只列本地图当前可公开、能按原权限被该卡操作的真实实例」：营地建成锻炉、陶窑后，随身木炭列「添燃料 · 锻炉」「添燃料 · 陶窑」，原松手先开数量窗（Q941 A）。</summary>
    [Test]
    public void FuelStations_AddFuelRows_AskQuantity()
    {
        var s = CampClean();
        E.DebugBuildAllWorkshops(s);
        E.CreateItems(s, "charcoal", 2, Carried);
        var rows = E.UseForOptions(s, Group(Carried, "charcoal"), null).Where(o => o.TargetKey.StartsWith("fac:")).ToList();
        Assert.That(Texts(rows), Is.EqualTo(new[] { "添燃料 · 锻炉", "添燃料 · 陶窑" }));
        Assert.That(rows.Select(o => (o.Intent!.Verb, o.Intent.AskQuantity)), Is.All.EqualTo((DropVerb.AddStationFuel, true)));
    }

    /// <summary>S07 D12「放食材或投料」：营地放下遮蔽棚工地后，随身木材列「投入材料 · 遮蔽棚」（落点为这处灰工地卡）。</summary>
    [Test]
    public void Site_InvestRow()
    {
        var s = CampClean();
        var r = E.PlaceSite(s, "shelter");
        Assert.That(r.Ok, Is.True, r.Reason);
        E.CreateItems(s, "wood", 2, Carried);
        var row = E.UseForOptions(s, Group(Carried, "wood"), null).Single(o => o.TargetKey == $"site:{r.ActionId}");
        Assert.That((row.Text, row.Intent!.Verb), Is.EqualTo(("投入材料 · 遮蔽棚", DropVerb.InvestSite)));
    }

    /// <summary>Q1071 A 列的「材料拖到……营地地点卡＝查看能做什么」：随身布料列「查看可制作的配方 · 临时营地」（落点为当前地点卡）。</summary>
    [Test]
    public void LocationCard_RecipesRow()
    {
        var s = CampClean();
        E.CreateItems(s, "cloth", 1, Carried);
        var row = E.UseForOptions(s, Group(Carried, "cloth"), null).Single(o => o.TargetKey == $"loc:{Camp}");
        Assert.That((row.Text, row.Intent!.Verb), Is.EqualTo(("查看可制作的配方 · 临时营地", DropVerb.PreviewRecipe)));
    }

    /// <summary>
    /// Q1072 A「同名目标后加（第{n}个）按当前显示顺序」：先在地面放一只空瓶、再在随身放两只——顺序仍是随身两只（按实例先后）在前、地面在后；
    /// 别的地点的空瓶不是候选（S07 D12「目标只列本地图当前……」）。
    /// </summary>
    [Test]
    public void Q1072_DisplayOrder_CarriedFirstThenInstance_OtherPlaceExcluded()
    {
        var s = CampClean();
        var ground = E.CreateItems(s, "water_bottle", 1, Camp).Single();
        var far = E.CreateItems(s, "water_bottle", 1, "stream").Single();
        var c1 = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        var c2 = E.CreateItems(s, "water_bottle", 1, Carried).Single();
        var full = Water(E.CreateItems(s, "water_bottle", 1, Camp).Single());
        var rows = E.UseForOptions(s, One(full), null).Where(o => o.Text.StartsWith("倒水")).ToList();
        Assert.That(rows.Select(o => o.TargetKey), Is.EqualTo(new[] { $"card:{Carried}|water_bottle|{c1.InstanceId}", $"card:{Carried}|water_bottle|{c2.InstanceId}", $"card:{Camp}|water_bottle|{ground.InstanceId}" }));
        Assert.That(Texts(rows), Is.EqualTo(new[] { "倒水 · 空水瓶（第1个）", "倒水 · 空水瓶（第2个）", "倒水 · 空水瓶（第3个）" }));
        Assert.That(rows.Select(o => o.TargetKey), Has.None.Contains($"|{far.InstanceId}"), "别的地点的瓶不列");
    }

    /// <summary>S07 D12「目标只列……真实实例及目标位置」：火堆加工位上的金属锅也是候选——随身生肉列「放入食材 · 金属锅」，落点为这口锅（其余地点的锅不列）。</summary>
    [Test]
    public void PotOnFire_PutFoodRow()
    {
        var s = CampClean();
        var pot = E.CreateItems(s, "pot", 1, Camp).Single();
        var farPot = E.CreateItems(s, "pot", 1, "stream").Single();
        var put = E.DoInstant(s, new InstantRequest { Kind = InstantKind.PutInFire, InstanceId = pot.InstanceId, RequestId = "p1" });
        Assert.That(put.Ok, Is.True, put.Reason);
        Assert.That(pot.InFacility, Is.True, "起点：锅在火堆加工位上");
        E.CreateItems(s, "raw_meat", 1, Carried);
        var rows = E.UseForOptions(s, Group(Carried, "raw_meat"), null).Where(o => o.Text.StartsWith("放入食材")).ToList();
        Assert.That(rows.Select(o => o.TargetKey), Is.EqualTo(new[] { $"card:{E.CardKey(pot)}" }));
        Assert.That(rows[0].Text, Is.EqualTo("放入食材 · 金属锅"));
        Assert.That(rows.Select(o => o.TargetKey), Has.None.Contains($"|{farPot.InstanceId}"));
    }

    // ───────────── D14 展开与去重 ─────────────

    /// <summary>
    /// S07 D14 的「选择操作」各项在「用于…」里逐项展开、普通移动仍不列：测试登记「物品卡拖到火堆卡面另可拾取」（同 B64b2），地面生肉的火堆行只有「投入加工 · 火堆」。
    /// 同一事务只列一次（D14「两个名字指向同一实际事务时不额外制造选择」）：再登记「拖到地点卡＝拖到火堆卡」，投入加工仍只有一行。
    /// </summary>
    [Test]
    public void D14_ChoicesExpanded_SameTxOnce()
    {
        var s = CampClean();
        E.CreateItems(s, "raw_meat", 2, Camp);
        E.DropActionSources.Add((st, src, head, dst) => dst.Kind == DropTargetKind.FireCard
            ? new[] { E.ResolveDrop(st, src, DropTarget.Parse("zone:carried")!) } : Array.Empty<DropIntent>());
        Assert.That(E.ResolveDrop(s, Group(Camp, "raw_meat"), DropTarget.Parse($"fire:{Camp}")!).Verb, Is.EqualTo(DropVerb.Choose), "起点：火堆卡面是「选择操作」");
        var rows = E.UseForOptions(s, Group(Camp, "raw_meat"), null);
        Assert.That(Texts(rows.Where(o => o.TargetKey == $"fire:{Camp}")), Is.EqualTo(new[] { "投入加工 · 火堆" }));
        Assert.That(rows.Select(o => o.Intent?.Short), Has.None.EqualTo("移动"));

        E.DropActionSources.Add((st, src, head, dst) => dst.Kind == DropTargetKind.Location
            ? new[] { E.ResolveDrop(st, src, DropTarget.Parse($"fire:{Camp}")!).Choices[0] } : Array.Empty<DropIntent>());
        var again = E.UseForOptions(s, Group(Camp, "raw_meat"), null);
        Assert.That(again.Count(o => o.Intent?.Verb == DropVerb.PutInFire), Is.EqualTo(1), "同一事务只列一次");
    }

    // ───────────── 行字段与重验原因 ─────────────

    /// <summary>行的字段只填本种需要的：原动作行有落点、没有同行者；同行者行有同行者、没有落点与解析；选中成功时原因为空。</summary>
    [Test]
    public void RowFields_ByKind_PickReasonEmptyOnHit()
    {
        var s = CampClean("cooked_meat");
        Recruit(s, Lin);
        var meat = E.CreateItems(s, "cooked_meat", 1, Carried).Single();
        E.CreateItems(s, "wood", 1, Carried);
        var fuel = E.UseForOptions(s, Group(Carried, "wood"), null).Single(o => o.Text == "添燃料 · 火堆");
        Assert.That((fuel.Kind, fuel.ActorId), Is.EqualTo((UseForKind.Drop, "")));
        var feed = E.UseForOptions(s, Group(Carried, "cooked_meat"), meat.InstanceId).Single(o => o.Kind == UseForKind.Feed);
        Assert.That((feed.TargetKey, feed.Intent, feed.ActorId), Is.EqualTo(("", (DropIntent?)null, Lin)));
        Assert.That(E.UseForPick(s, Group(Carried, "wood"), null, fuel.Key, out var why), Is.Not.Null);
        Assert.That(why, Is.EqualTo(""));
    }

    /// <summary>
    /// S07 D12「失效……按领域原原因退出」：选「喂食 · 林昭」后林昭离队（唐梨仍同行），重验拒绝为同行食饮原句「当前无法给林昭吃喝：目标不在同地点、同区域的同行队伍中。」（B28 合同），不换唐梨。
    /// </summary>
    [Test]
    public void FeedRow_Stale_OriginalFeedReason()
    {
        var s = CampClean("cooked_meat");
        Recruit(s, Lin, Tang);
        var meat = E.CreateItems(s, "cooked_meat", 1, Carried).Single();
        var key = E.UseForOptions(s, Group(Carried, "cooked_meat"), meat.InstanceId).Single(o => o.Text == "喂食 · 林昭").Key;
        s.Party.Remove(Lin);
        Assert.That(E.UseForPick(s, Group(Carried, "cooked_meat"), meat.InstanceId, key, out var why), Is.Null);
        Assert.That(why, Is.EqualTo("当前无法给林昭吃喝：目标不在同地点、同区域的同行队伍中。"));
    }

    // ───────────── S12 Q1117 用药校验（药品实例沿自用） ─────────────

    /// <summary>
    /// S12 Q1117「按现有用药……规则检查……药品实例」，原因沿自用原句：没给实例或实例不存在「物品不存在」，别处的药「只能使用随身或当前地面的物品」，
    /// 被预留「该物品已被预留」；移动途中暂停时地面的药「移动途中只能使用随身物品」。配对：当前地面的绷带可以。
    /// </summary>
    [Test]
    public void Q1117_InstanceChecks_SelfUseReasons_PairGround()
    {
        var s = CampClean();
        Recruit(s, Lin);
        Bleed(s.Actors[Lin]);
        Assert.That(E.CanStart(s, new ActionRequest { Type = ActionType.Use, PatientId = Lin }), Is.EqualTo("物品不存在"));
        Assert.That(E.CanStart(s, ActionRequest.UseOn(987654, Lin)), Is.EqualTo("物品不存在"));
        var far = E.CreateItems(s, "bandage", 1, "stream").Single();
        Assert.That(E.CanStart(s, ActionRequest.UseOn(far.InstanceId, Lin)), Is.EqualTo("只能使用随身或当前地面的物品"));
        var held = E.CreateItems(s, "bandage", 1, Carried).Single();
        held.ReservedBy = 4242;
        Assert.That(E.CanStart(s, ActionRequest.UseOn(held.InstanceId, Lin)), Is.EqualTo("该物品已被预留"));
        var ground = E.CreateItems(s, "bandage", 1, Camp).Single();
        Assert.That(E.CanStart(s, ActionRequest.UseOn(ground.InstanceId, Lin)), Is.Null, "配对：当前地面可用");

        Start(s, ActionRequest.Travel("field"));
        s.Main!.Status = ActionStatus.Paused;
        Assert.That(E.CanStart(s, ActionRequest.UseOn(ground.InstanceId, Lin)), Is.EqualTo("移动途中只能使用随身物品"));
    }

    /// <summary>
    /// S12 Q1117「用药份数、耗时和效果生效时机按该药现有战外自用规则」：口服补液给林昭（水分 80）——林昭水分到上限 100，日志沿自用写配置量「水分+35」；
    /// 预估效果为配置效果「水分+35」。实例不存在时预估为空。
    /// </summary>
    [Test]
    public void Q1117_CareItem_UseEffectOnPatient_ConfigWording()
    {
        var s = CampClean("oral_rehydration");
        Recruit(s, Lin);
        var lin = s.Actors[Lin];
        lin.Stats.Hydration = 80;
        var o = E.CreateItems(s, "oral_rehydration", 1, Carried).Single();
        Assert.That(E.MedicineOnEffectText(s, o.InstanceId, Lin), Is.EqualTo("水分+35"));
        Assert.That(E.MedicineOnEffectText(s, 987654, Lin), Is.EqualTo(""));
        var r = E.Start(s, ActionRequest.UseOn(o.InstanceId, Lin));
        Assert.That(r.Ok, Is.True, r.Reason);
        Assert.That(lin.Stats.Hydration, Is.EqualTo(100).Within(1e-9));
        Assert.That(s.Log.Select(l => l.Text), Has.Some.StartsWith("给林昭使用1份口服补液：水分+35，"));
    }

    /// <summary>S12 Q1117「濒死目标是否可用按原药品治疗资格判断」、R09 §6：林昭濒死（健康 0）且出血，草药绷带回血使其脱离濒死，日志写「林昭脱离濒死状态。」。</summary>
    [Test]
    public void Q1117_DyingPatient_Revived_LifeNote()
    {
        var s = CampClean();
        Recruit(s, Lin);
        var lin = s.Actors[Lin];
        Bleed(lin);
        lin.Stats.Health = 0;
        Assert.That(E.IsDying(s, lin), Is.True, "起点：林昭濒死");
        var band = E.CreateItems(s, "bandage", 1, Carried).Single();
        var r = E.Start(s, ActionRequest.UseOn(band.InstanceId, Lin));
        Assert.That(r.Ok, Is.True, r.Reason);
        Assert.That(E.IsDying(s, lin), Is.False);
        Assert.That(s.Log.Select(l => l.Text), Does.Contain("林昭脱离濒死状态。"));
    }

    /// <summary>预估缓存键（ActionRequest.PreviewKey 注释「凡是会改变预估结果的请求字段都要在内」）：给不同患者、自用的同一实例各是不同的键。</summary>
    [Test]
    public void PreviewKey_DistinguishesPatient()
    {
        var keys = new[] { ActionRequest.UseOn(7, Lin).PreviewKey, ActionRequest.UseOn(7, Tang).PreviewKey, ActionRequest.UseInstance(7).PreviewKey };
        Assert.That(keys.Distinct().Count(), Is.EqualTo(3));
    }
}
