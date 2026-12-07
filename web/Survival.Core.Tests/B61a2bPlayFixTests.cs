using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B61a2b 试玩修复（M1301 场景试玩报告 2、3、5）的内核部分。期望值来源：
/// 撤水卡（S10 B61a Q1053「撤除独立的净水、脏水物资卡」）；水瓶 500 毫升（S06 D6b）；开发入口每种可堆叠物 3 件（原 DebugFillGround 件数，测试用）；
/// 净水片／滤芯一批脏水 2,000 毫升（配置 ex_tablet_water／ex_cartridge_water 脏水20×100 毫升）；
/// 产物整行为 02 次要按 A 的暂用句：净水片「所选容器内脏水{毫升}毫升原位变为净水」（Q1113 暂用）、滤芯「净水{毫升}毫升存入{滤水器}」（Q1129 暂用）；
/// 处理中丢弃水原因「净水片处理中，不能加水、倒水或丢弃水。」（Q1127 暂用）、占用句「物品被占用，不能丢弃。」（策划案原句 S06 §Q866）。
/// </summary>
public class B61a2bPlayFixTests : TestBase
{
    private const string Bottle = "water_bottle";
    private const string Canteen = "ration_canteen";
    private const string Filter = "water_filter";
    private const string Clean = "clean_water";
    private const string Dirty = "dirty_water";
    private const string Locked = "净水片处理中，不能加水、倒水或丢弃水。";
    private const string Busy = "物品被占用，不能丢弃。";

    protected override bool NoEnemyApproach => true;

    private static void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private GameState Fresh()
    {
        var s = New();
        E.DebugLearnAllKnowledge(s);
        s.Items.RemoveAll(i => i.ItemId is Bottle or Canteen or Filter or "pot" or Clean or Dirty or "purification_tablet" or "filter_cartridge" || i.Owner.StartsWith("pot:"));
        return s;
    }

    private ItemInstance Make(GameState s, string itemId, string owner, string? water = null, int ml = 0)
    {
        var c = E.CreateItems(s, itemId, 1, owner).Single();
        if (water != null && ml > 0) { c.LiquidId = water; c.LiquidMl = ml; }
        return c;
    }

    /// <summary>
    /// 试玩修复 2：开发入口「调试：在当前地面放一批物资」不再发水卡——地面没有散落水卡；净水、脏水各按原 3 份（300 毫升）装成一只水瓶。
    /// 对照：别的可堆叠物仍是 3 件（取盐）。
    /// </summary>
    [Test]
    public void Fix2_DebugFillGround_WaterInBottles()
    {
        var s = New();
        s.Items.RemoveAll(i => i.Owner == s.Ground);
        E.DebugFillGround(s);
        var ground = s.Items.Where(i => i.Owner == s.Ground).ToList();
        Assert.That(ground.Where(E.IsLooseWater), Is.Empty, "地面没有水卡");
        Assert.That(ground.Where(i => i.ItemId == Bottle && i.LiquidId == Clean).Select(i => i.LiquidMl), Is.EqualTo(new[] { 300 }));
        Assert.That(ground.Where(i => i.ItemId == Bottle && i.LiquidId == Dirty).Select(i => i.LiquidMl), Is.EqualTo(new[] { 300 }));
        Assert.That(ground.Where(i => i.ItemId == "salt").Sum(i => i.Count), Is.EqualTo(3), "对照：别的物资照发");
    }

    /// <summary>
    /// 试玩修复 3：净水片配方预估的产物行整行写「所选容器内脏水2000毫升原位变为净水」，不再是「净水×20」；
    /// 滤芯配方只有一只滤水器时写「净水2000毫升存入便携滤水器」。对照：盐水剂产物行没有整行文案（仍按「名×数」）。
    /// </summary>
    [Test]
    public void Fix3_PreviewOutputs_TreatText()
    {
        var s = Fresh();
        Make(s, Filter, ItemInstance.Carried);
        var tab = E.Preview(s, ActionRequest.Craft("ex_tablet_water"));
        Assert.That(tab.Outputs.Where(o => E.IsWaterItem(o.ItemId)).Select(o => o.Text), Is.EqualTo(new[] { "所选容器内脏水2000毫升原位变为净水" }));
        var fil = E.Preview(s, ActionRequest.Craft("ex_cartridge_water"));
        Assert.That(fil.Outputs.Where(o => E.IsWaterItem(o.ItemId)).Select(o => o.Text), Is.EqualTo(new[] { "净水2000毫升存入便携滤水器" }));
        var other = E.Config.Recipes.First(r => r.Outputs.Keys.Any(k => !E.IsWaterItem(k)) && r.Id != "ex_tablet_water" && r.Id != "ex_cartridge_water");
        Assert.That(E.Preview(s, ActionRequest.Craft(other.Id)).Outputs.Select(o => o.Text), Is.All.Null, "对照：别的配方没有整行文案");
    }

    /// <summary>
    /// 试玩修复 5：净水片处理中的瓶，丢弃水只写「净水片处理中，不能加水、倒水或丢弃水。」一条，不再叠「物品被占用，不能丢弃。」；
    /// 对照：同一只瓶整件永久丢弃仍是占用句（Q1138 A）。
    /// </summary>
    [Test]
    public void Fix5_PurifyingBottle_DiscardWater_OneReason()
    {
        var s = Fresh();
        E.CreateItems(s, "purification_tablet", 1, ItemInstance.Carried);
        var bs = Enumerable.Range(0, 4).Select(_ => Make(s, Bottle, ItemInstance.Carried, Dirty, 500)).ToList();
        Ok(E.DoInstant(s, InstantRequest.UseTablet(bs.Select(b => b.InstanceId).ToArray())));
        var v = E.DiscardViewOf(s, DiscardTarget.CanteenWater(bs[0].InstanceId));
        Assert.That(v.Reasons, Is.EqualTo(new[] { Locked }));
        Assert.That(E.DiscardItemBlock(s, bs[0]), Is.EqualTo(Busy), "对照：整件丢弃仍沿占用句");
    }
}
