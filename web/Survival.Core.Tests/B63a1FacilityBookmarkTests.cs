using Survival.Core.Engine;
using Survival.Core.Save;
using Survival.Core.State;

namespace Survival.Core.Tests;

/// <summary>
/// B63a1 已建成设施的书签（内核）：02 Q1231 A（遮蔽棚、床垫、工作台、锻炉、晾制架、陶窑、固定净水台及其他符合 Q1063／Q1064 的已建成设施，点卡照常开面板，
/// 「设为书签」放在面板标题旁；按号只把真实设施卡滚到可见并高亮，不开面板；火堆／柴炉继续用右栏入口）、S14 文首「2026-12-08 B63a1、B63b」节「已建成设施从面板标题设书签」
/// （绑定面板实际对应的合法设施实例；沿 D9 的 1—9 选择、覆盖、移除、当前实际地图归属与存档；两个同名设施按实际实例区分；未完工工地按 Q1063／Q1064 不开放）。
/// 期望写字面量并注明出处：设施名取 Q1012 设施名表（遮蔽棚、床垫、晾制架、安全屋）与工坊配置名（工作台），实例键按 CraftWorkspace 的「世界种子＋地点＋区＋设施类别」。
/// 起点用设施标记／DebugBuildSafehouse／PlaceSite 造，结果经 SetBookmark／FindBookmark／RemoveBookmark 与真实进出安全屋得到。
/// </summary>
public class B63a1FacilityBookmarkTests : TestBase
{
    private void Ok(ActionResult r) => Assert.That(r.Ok, Is.True, r.Reason);

    private static GameState Reload(GameState s) => SaveSerializer.Deserialize(SaveSerializer.Serialize(s), Cfg);

    /// <summary>营地外部区：遮蔽棚、床垫、工作台、晾制架已建成（新局起点在营地外部区，地面 owner＝"camp"）。</summary>
    private GameState CampBuilt()
    {
        var s = New();
        Assert.That((s.CurrentLocation, s.Ground), Is.EqualTo(("camp", "camp")), "起点核对：营地外部区");
        var fac = s.Locations["camp"].Facility;
        fac.ShelterBuilt = true;
        fac.BedBuilt = true;
        fac.Workshops.Add("workbench");
        fac.Workshops.Add(GameEngine.DryingStationId);
        E.UpdateFlags(s);
        return s;
    }

    private static string Workbench(GameState s, string ground) => $"ws|{s.Seed}|camp|{ground}|workbench";

    /// <summary>
    /// 02 Q1231 A 范围：营地外部区已建成的遮蔽棚、床垫、工作台、晾制架各一个书签对象（设施栏顺序），卡名「遮蔽棚」「床垫」「工作台」「晾制架」；
    /// 火堆不在这里（沿右栏 Fire 入口）。
    /// </summary>
    [Test]
    public void Q1231_Scope_BuiltFacilitiesHere_KeysAndNames()
    {
        var s = CampBuilt();
        Assert.That(E.FacilityMarksHere(s), Is.EqualTo(new[]
        {
            ("shelter|camp", "遮蔽棚"), ("bed|camp", "床垫"), (Workbench(s, "camp"), "工作台"), ("drying|camp", "晾制架"),
        }));
    }

    /// <summary>Q1231「未完工工地和原不可设书签的对象仍按 Q1063／Q1064 的范围」：营地放下遮蔽棚工地（未完工）不算；配对：建成后才算。</summary>
    [Test]
    public void Q1231_UnfinishedSite_NotEntry_BuiltIs()
    {
        var s = New();
        Ok(E.PlaceSite(s, "shelter"));
        Assert.That(E.SitesHere(s), Has.Count.EqualTo(1), "起点核对：一处未完工工地");
        Assert.That(E.FacilityMarksHere(s), Is.Empty, "工地不开放");
        Assert.That(E.SetBookmark(s, 1, BookmarkTarget.Facility("shelter|camp")).Reason, Is.EqualTo("这里没有这座设施"), "未建成的遮蔽棚不能设（开发记录 B63a1 暂用内部句）");
        s.Locations["camp"].Facility.ShelterBuilt = true;
        E.UpdateFlags(s);
        Assert.That(E.FacilityMarksHere(s).Select(m => m.Key), Has.Member("shelter|camp"), "配对：建成后可设");
    }

    /// <summary>
    /// Q1231 验收「点已建成床垫，在其面板标题旁设为 3 号……按 3……滚到床垫卡」（内核部分）：床垫设 3 号，按 3 找到这张床垫（设施实例键）；读档保留；
    /// 读屏名「床垫」。沿 D9 一卡一号：再设 5 号后 3 号空出；移除后为空位。
    /// </summary>
    [Test]
    public void Q1231_Bed_SetFind_Reload_OneSlot_Remove()
    {
        var s = CampBuilt();
        Ok(E.SetBookmark(s, 3, BookmarkTarget.Facility("bed|camp")));
        var hit = E.FindBookmark(s, 3);
        Assert.That((hit.Find, hit.FacilityKey, hit.Item, hit.FireId), Is.EqualTo((BookmarkFind.Found, "bed|camp", (ItemInstance?)null, (string?)null)));
        Assert.That(E.BookmarkName(s, hit.Mark!), Is.EqualTo("床垫"));
        var t = Reload(s);
        Assert.That(E.FindBookmark(t, 3).FacilityKey, Is.EqualTo("bed|camp"), "读档保留（S14 D9「本局以真实活动地图身份保存」）");

        Ok(E.SetBookmark(s, 5, BookmarkTarget.Facility("bed|camp")));
        Assert.That(E.BookmarksHere(s).Select(b => (b.Slot, b.FacilityKey)), Is.EqualTo(new[] { (5, (string?)"bed|camp") }), "02 Q1065 A 一卡一号");
        Assert.That(E.BookmarkSlotOf(s, BookmarkTarget.Facility("bed|camp")), Is.EqualTo(5));
        Assert.That(E.BookmarkSlotOf(s, BookmarkTarget.Facility("shelter|camp")), Is.Null, "别的设施不算指着它");
        Ok(E.RemoveBookmark(s, 5));
        Assert.That(E.FindBookmark(s, 5).Find, Is.EqualTo(BookmarkFind.Empty));
    }

    /// <summary>
    /// Q1231「两个同名设施按实际实例区分」、验收「同名两座工坊只定位原实例」：营地外部区与屋内各有一座工作台；外部区设 1 号，进屋按 1 是屋内这张图自己的空位，
    /// 屋内工作台设 1 号后出门按 1 仍是外部区那一座。
    /// </summary>
    [Test]
    public void Q1231_TwoSameNameWorkbenches_EachOwnInstance()
    {
        var s = CampBuilt();
        Assert.That(E.DebugBuildSafehouse(s), Does.Contain("直接建成"), "起点核对：营地建屋");
        var outside = Workbench(s, "camp");
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Facility(outside)));
        Ok(E.EnterSafehouse(s));
        var floor = s.Ground;
        Assert.That(floor, Is.Not.EqualTo("camp"), "起点核对：屋内地面是另一张图");
        E.FacOf(s, floor)!.Workshops.Add("workbench");
        E.UpdateFlags(s);
        var inside = Workbench(s, floor);
        Assert.That(E.FacilityMarksHere(s).Where(m => m.Name == "工作台").Select(m => m.Key), Is.EqualTo(new[] { inside }), "屋内只见屋内那一座");
        Assert.That(E.FindBookmark(s, 1).Find, Is.EqualTo(BookmarkFind.Empty), "屋内的 1 号是自己的空位");
        Ok(E.SetBookmark(s, 1, BookmarkTarget.Facility(inside)));
        Ok(E.ExitSafehouse(s));
        Assert.That(E.FindBookmark(s, 1).FacilityKey, Is.EqualTo(outside), "外部区 1 号仍是原来那一座");
        Assert.That(E.SetBookmark(s, 2, BookmarkTarget.Facility(inside)).Reason, Is.EqualTo("这里没有这座设施"), "别的图的设施在本图不能设");
    }

    /// <summary>
    /// S14 D9「目标跨区或已失效时……「书签{n}的对象当前无法定位。」」沿用到设施（Q1231「目标消失、跨区或无法定位沿 D9 原提示」）：晾制架设 4 号后拆掉（从已建成里去掉）为无法定位，
    /// 名称仍读「晾制架」（Q1012）；工作台拆掉后名称读工坊名「工作台」。
    /// </summary>
    [Test]
    public void Q1231_FacilityGone_Lost_NameKept()
    {
        var s = CampBuilt();
        Ok(E.SetBookmark(s, 4, BookmarkTarget.Facility("drying|camp")));
        Ok(E.SetBookmark(s, 6, BookmarkTarget.Facility(Workbench(s, "camp"))));
        var fac = s.Locations["camp"].Facility;
        fac.Workshops.Remove(GameEngine.DryingStationId);
        fac.Workshops.Remove("workbench");
        E.UpdateFlags(s);
        var four = E.FindBookmark(s, 4);
        Assert.That(four.Find, Is.EqualTo(BookmarkFind.Lost));
        Assert.That(E.BookmarkName(s, four.Mark!), Is.EqualTo("晾制架"));
        var six = E.FindBookmark(s, 6);
        Assert.That(six.Find, Is.EqualTo(BookmarkFind.Lost));
        Assert.That(E.BookmarkName(s, six.Mark!), Is.EqualTo("工作台"));
    }

    /// <summary>「其他符合 Q1063／Q1064 的已建成设施」：当前地点已建成的安全屋（卡名「安全屋」，玩家改名后用新名）在屋外、屋内两张图都可设；未建时没有。</summary>
    [Test]
    public void Q1231_Safehouse_BothZones_CustomName()
    {
        var s = New();
        Assert.That(E.FacilityMarksHere(s).Select(m => m.Key), Has.No.Member("safehouse|camp"), "未建时没有");
        Assert.That(E.DebugBuildSafehouse(s), Does.Contain("直接建成"));
        Assert.That(E.FacilityMarksHere(s), Has.Member(("safehouse|camp", "安全屋")));
        s.Locations["camp"].Safehouse!.Name = "北屋";
        Assert.That(E.FacilityMarksHere(s), Has.Member(("safehouse|camp", "北屋")), "改名后用新名（同设施栏卡名）");
        Ok(E.EnterSafehouse(s));
        Assert.That(E.FacilityMarksHere(s).Select(m => m.Key), Has.Member("safehouse|camp"), "屋内这张图也有");
    }

    /// <summary>公共设施：营区工坊的公共工作台按配置 Id 绑定（键「pub|{种子}|{公共站 Id}」），名称为配置卡名；拆不掉的公共设施在当地总能找到。</summary>
    [Test]
    public void Q1231_PublicStation_KeyAndName()
    {
        var s = New();
        E.DebugTeleport(s, "h03_workshop");
        var pub = E.FacilityMarksHere(s).Single(m => m.Key == $"pub|{s.Seed}|public:h03_workshop:workbench");
        Assert.That(pub.Name, Is.EqualTo("营区工坊工作台"), "名称是该公共设施卡名（S14 Q997 A 例「营区工坊工作台」）");
        Ok(E.SetBookmark(s, 2, BookmarkTarget.Facility(pub.Key)));
        Assert.That(E.FindBookmark(s, 2).FacilityKey, Is.EqualTo(pub.Key));
    }
}
