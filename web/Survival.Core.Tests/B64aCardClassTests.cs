using System.Text.RegularExpressions;
using Survival.Core.Engine;

namespace Survival.Core.Tests;

/// <summary>
/// B64a 物品卡常态两级类别（S06「2026-11-19 D11 物品卡常态显示两级类别」、A07「2026-11-19 D11 物品卡类别与现有物品归类」、S14 D11-01／D11-03）。
/// 期望表直接读策划案 A07「当前配置逐项映射」原表（测试目录 design.a07.md，csproj 从 doc/策划案 链接），加 A07「已裁定新增与运行时状态」的水瓶字面量；
/// 不取内核 ItemCardClass 的表作期望。
/// </summary>
public class B64aCardClassTests : TestBase
{
    /// <summary>A07 D11「已裁定新增与运行时状态」：D6 水瓶绑定「容器·储水」（实现指定的真实容器定义 water_bottle，B61a1）。</summary>
    private const string Bottle = "water_bottle", BottleClass = "容器·储水";

    /// <summary>读 A07「### 当前配置逐项映射」表：每行「| 标签 | 物名 `id`、物名 `id` |」。</summary>
    private static List<(string Label, List<string> Ids)> A07Rows()
    {
        var md = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "design.a07.md"));
        var from = md.IndexOf("### 当前配置逐项映射", StringComparison.Ordinal);
        var to = md.IndexOf("### 已裁定新增与运行时状态", StringComparison.Ordinal);
        Assert.That(from, Is.GreaterThan(0), "A07 有 D11 逐项映射表");
        Assert.That(to, Is.GreaterThan(from));
        var rows = new List<(string, List<string>)>();
        foreach (var line in md.Substring(from, to - from).Split('\n'))
        {
            var m = Regex.Match(line.TrimEnd('\r'), @"^\| ([^|]+?) \| (.+) \|$");
            if (!m.Success || m.Groups[1].Value is "常态标签" or "---") continue;
            rows.Add((m.Groups[1].Value, Regex.Matches(m.Groups[2].Value, "`([a-z0-9_]+)`").Select(x => x.Groups[1].Value).ToList()));
        }
        return rows;
    }

    /// <summary>
    /// S14 D11-03「对照配置验收每个物品 ID 恰有一条常态映射」：A07 表 181 项（A07 D11「覆盖当前 data/config.v0.6.json 的 181 个物品定义」）各在表里只出现一次，
    /// 加水瓶共 182 项，正好是配置全部物品 ID；每个物品的常态类别等于 A07 那一行的标签。
    /// </summary>
    [Test]
    public void D11_03_EveryConfigItem_ExactlyOneClass_PerA07()
    {
        var rows = A07Rows();
        var ids = rows.SelectMany(r => r.Ids).ToList();
        Assert.That(ids, Has.Count.EqualTo(181), "A07：181 个物品定义");
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count), "A07 表里每个 ID 只在一行（一件实物只显示一条）");
        Assert.That(ids, Does.Not.Contain(Bottle), "水瓶在「已裁定新增」，不在原表");
        Assert.That(rows.All(r => r.Label.Count(c => c == '·') == 1), Is.True, "格式「{大类}·{小类}」");

        var expect = rows.SelectMany(r => r.Ids.Select(id => (id, r.Label))).ToDictionary(x => x.id, x => x.Label);
        expect[Bottle] = BottleClass;
        var config = Cfg.Items.Select(i => i.Id).ToList();
        Assert.That(config, Has.Count.EqualTo(182), "配置物品数（181＋水瓶）");
        Assert.That(config, Is.EquivalentTo(expect.Keys), "配置每个物品 ID 在 A07 都有映射，A07 也没有配置外的 ID");

        foreach (var id in config)
            Assert.That(ItemCardClass.Of(id), Is.EqualTo(expect[id]), id);
        Assert.That(ItemCardClass.Ids.Count(), Is.EqualTo(182), "内核表不多出配置外的 ID");
    }

    /// <summary>
    /// S14 D11-01（普通金属物料、干净布料、加工菜肴、木炭有对应常态类别；打开已装水的水瓶仍为「容器·储水」）、D11-03（木材卡）、
    /// A07 D11 正文（木材「材料·木料」、木炭「燃料·固体燃料」、盐与食用油「食材·调味」、金属锅「容器·炊具」）与运行时状态（腐败物、活性物质）逐字。
    /// </summary>
    [Test]
    public void D11_01_Literals()
    {
        Assert.That(ItemCardClass.Of("scrap"), Is.EqualTo("材料·金属"));
        Assert.That(ItemCardClass.Of("steel"), Is.EqualTo("材料·金属"));
        Assert.That(ItemCardClass.Of("cloth"), Is.EqualTo("材料·布料"));
        Assert.That(ItemCardClass.Of("cooked_meat"), Is.EqualTo("食材·菜肴"));
        Assert.That(ItemCardClass.Of("meat_stew"), Is.EqualTo("食材·菜肴"));
        Assert.That(ItemCardClass.Of("charcoal"), Is.EqualTo("燃料·固体燃料"));
        Assert.That(ItemCardClass.Of("wood"), Is.EqualTo("材料·木料"));
        Assert.That(ItemCardClass.Of("salt"), Is.EqualTo("食材·调味"));
        Assert.That(ItemCardClass.Of("cooking_oil"), Is.EqualTo("食材·调味"));
        Assert.That(ItemCardClass.Of("pot"), Is.EqualTo("容器·炊具"));
        Assert.That(ItemCardClass.Of(Bottle), Is.EqualTo(BottleClass));
        Assert.That(ItemCardClass.Of("spoiled_matter"), Is.EqualTo("废弃物·腐败物"));
        Assert.That(ItemCardClass.Of("active_substance_white_unidentified"), Is.EqualTo("特殊物品·活性物质"));
        Assert.That(ItemCardClass.Of("folding_stove"), Is.EqualTo("用品·露营"), "A07：以物品形式持有的折叠柴炉");
    }

    /// <summary>S06 D11「对象卡和空槽继续显示原对象信息」：设施对象、资源点等不是物品 ID，没有常态类别（界面不画）。配对：物品 ID 有（D11_01_Literals）。</summary>
    [Test]
    public void ObjectIds_NoClass()
    {
        Assert.That(ItemCardClass.Of("fire_lit"), Is.Null);
        Assert.That(ItemCardClass.Of("shelter"), Is.Null);
        Assert.That(ItemCardClass.Of(""), Is.Null);
        Assert.That(ItemCardClass.Of("wood"), Is.Not.Null, "配对：物品 ID 有类别");
    }

    /// <summary>
    /// A07 D11「D10 地面和随身的粗筛选仍沿 S06 已确认的类别及匹配。卡面新分类不会改变已定筛选结果，例如木炭……原 D10「材料」筛选仍可找到木炭；
    /// 金属锅卡面为「容器·炊具」，原 D10「水与容器」仍能找到」。
    /// </summary>
    [Test]
    public void D10_FilterUnchanged()
    {
        Assert.That((ItemCardClass.Of("charcoal"), E.ShelfCategory("charcoal")), Is.EqualTo(("燃料·固体燃料", "材料")));
        Assert.That((ItemCardClass.Of("pot"), E.ShelfCategory("pot")), Is.EqualTo(("容器·炊具", "水与容器")));
    }
}
