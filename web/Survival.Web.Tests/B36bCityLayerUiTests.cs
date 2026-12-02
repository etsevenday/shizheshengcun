using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Survival.Core.Engine;
using Survival.Web.Components;
using Survival.Web.Services;

namespace Survival.Web.Tests;

/// <summary>
/// B36b 城市层底图与轮廓热区（S14「2026-11-16 B36 Q806—Q833」Q809 选 A：用 a9b93f0 离线评审稿的彩绘底图＋建筑轮廓热区；R117）。
/// 期望值出处：
/// <list type="bullet">
/// <item>底图：美术清单 Art/ink-v2.json 9428—9434 行 h0x_* → scene-01-幸存者营区.webp；教会 c0x_* → scene-02-教会圣所地区.webp。</item>
/// <item>轮廓：a9b93f0「doc/策划案/重墨V2离线评审 v1.0/资料/生成界面.cjs」456—460 行 cityShapes（1065×583 坐标），本测试抄录原文作字面量。</item>
/// <item>绘制先后：B36b 按 A 处理的次要细节 2「面积大的先画、小的后画，重叠处归面积小的那栋」——面积由上述多边形鞋带公式手算（h01 40128、h04 35187.5、h03 30112.5、h06 24827.5、h05 16042、h02 5957.5）。</item>
/// <item>分钟标签：Q809「分钟仅悬停／选中显示」（次要细节 4）；工坊—广场一段 5 分钟（A10-CITY CITY-UI05）。</item>
/// <item>图例「双线框 已选中」「虚线 尚未发现」（逐字稿 P07b，BM12 Q1002 原样）；势力徽记：次要细节 7（a9b93f0 稿右栏顶部 faction 图），清单 faction:hub_survivor／faction:faction_church。</item>
/// </list>
/// </summary>
public class B36bCityLayerUiTests : WebTestBase
{
    private void SetupMapJs()
    {
        Ctx.JSInterop.Setup<double[]>("survivalMap.size", _ => true).SetResult(new double[] { 900, 600 });
        Ctx.JSInterop.Setup<double[]>("survivalMap.getCenter", _ => true).SetResult(new double[] { 450, 300 });
    }

    private void AckAll()
    {
        for (var k = 0; k < 128 && E.DialogueLocked(S); k++) E.AckDialogue(S, E.CurrentDialogueLine(S)!.LineId);
        G.Notify();
    }

    /// <summary>人在营区工坊 h03_workshop、地图打开在营区城市层，不选不悬停（同 B60aPlayFixUiTests 起点，去掉预选）。</summary>
    private IRenderedComponent<CityOverview> Hub()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, "h03_workshop");
        AckAll();
        G.OpenTopPanel("map");
        G.PickMapNode(null);
        G.HoverCity(null);
        SetupMapJs();
        return Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "h02_square"));
    }

    // a9b93f0 生成界面.cjs 456 行（营区六栋）原文
    private const string GatePath = "M429 408L467 402 470 382 518 382 522 399 644 409 653 399 699 405 703 422 749 425 749 530 426 526Z";
    private const string SquarePath = "M490 311L524 301 553 306 583 304 616 319 623 344 597 357 526 355 491 342Z";
    private const string InfirmaryPath = "M469 122L513 105 518 78 566 74 576 111 621 115 626 97 682 95 693 112 735 126 733 225 681 243 476 231Z";

    /// <summary>Q809 A：营区城市层的底图是 scene-01 幸存者营区整张图，按 1065×583 框居中覆盖裁切。</summary>
    [Test]
    public void Q809_Hub_BaseImageIsScene01()
    {
        var cut = Hub();
        var img = cut.FindAll("[data-pt=city-frame] svg.city-base image.city-scene");
        Assert.That(img.Count, Is.EqualTo(1));
        Assert.That(img[0].GetAttribute("href"), Is.EqualTo("art/ink-v2/scene-01-幸存者营区.webp"));
        Assert.That(img[0].GetAttribute("preserveAspectRatio"), Is.EqualTo("xMidYMid slice"), "a9b93f0 稿 472 行");
        Assert.That(cut.Find("svg.city-base").GetAttribute("viewBox"), Is.EqualTo("0 0 1065 583"));
    }

    /// <summary>配对：教会城市层（远城只读）换成 scene-02 教会圣所地区。</summary>
    [Test]
    public void Q809_Church_BaseImageIsScene02()
    {
        Hub();
        foreach (var id in E.CityMembers("c02_church")) S.Locations[id].Discovered = true;
        var cut = Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "c02_church"));
        Assert.That(cut.Find("svg.city-base image.city-scene").GetAttribute("href"), Is.EqualTo("art/ink-v2/scene-02-教会圣所地区.webp"));
    }

    /// <summary>
    /// 轮廓热区：营区六栋每栋一条轮廓、一枚楼心按钮（data-pt=city-bldg，保留 data-node 供试玩与进度锁焦点回落）；
    /// 轮廓按面积从大到小排（重叠处小楼在上层），路径原样取自 a9b93f0。
    /// </summary>
    [Test]
    public void Q809_Hub_OutlinesInPaintOrder()
    {
        var cut = Hub();
        var outlines = cut.FindAll("path.bldg-outline");
        Assert.That(outlines.Count, Is.EqualTo(6));
        Assert.That(outlines.Select(o => o.GetAttribute("data-node")),
            Is.EqualTo(new[] { "h01_gate", "h04_infirmary", "h03_workshop", "h06_shelter", "h05_appraisal", "h02_square" }));
        Assert.That(cut.Find("path.bldg-outline[data-node=h01_gate]").GetAttribute("d"), Is.EqualTo(GatePath));
        Assert.That(cut.Find("path.bldg-outline[data-node=h02_square]").GetAttribute("d"), Is.EqualTo(SquarePath));
        var btns = cut.FindAll("[data-pt=city-bldg]");
        Assert.That(btns.Count, Is.EqualTo(6));
        Assert.That(btns.Select(b => b.GetAttribute("data-node")).OrderBy(x => x, StringComparer.Ordinal),
            Is.EqualTo(new[] { "h01_gate", "h02_square", "h03_workshop", "h04_infirmary", "h05_appraisal", "h06_shelter" }));
        Assert.That(btns.All(b => b.TagName == "BUTTON" && b.ClassList.Contains("city-bldg")), Is.True, "楼心仍是可聚焦的按钮");
    }

    /// <summary>楼心按钮锚在轮廓形心（百分比相对 1065×583）：广场形心 (554.42, 330.04) → 52.06%／56.61%；工坊 (265.28, 262.72) → 24.91%／45.06%。</summary>
    [Test]
    public void Q809_BuildingButtonAtCentroid()
    {
        var cut = Hub();
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h02_square]").GetAttribute("style"), Is.EqualTo("left:52.06%;top:56.61%"));
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h03_workshop]").GetAttribute("style"), Is.EqualTo("left:24.91%;top:45.06%"));
    }

    /// <summary>点轮廓＝选中这栋楼（不移动）；选中的轮廓多一道内线成「双线框」，其他楼没有。</summary>
    [Test]
    public void Q809_ClickOutline_PicksAndDoubleLine()
    {
        var cut = Hub();
        Assert.That(cut.FindAll("path.bldg-inner").Count, Is.EqualTo(0), "起点：没选中，没有内线");
        cut.Find("path.bldg-outline[data-node=h04_infirmary]").Click();
        Assert.That((G.MapPicked, S.CurrentLocation), Is.EqualTo(("h04_infirmary", "h03_workshop")), "只选中、不移动");
        var inner = cut.FindAll("path.bldg-inner");
        Assert.That(inner.Count, Is.EqualTo(1));
        Assert.That(inner[0].GetAttribute("d"), Is.EqualTo(InfirmaryPath));
        Assert.That(cut.Find("path.bldg-outline[data-node=h04_infirmary]").ClassList.Contains("picked"), Is.True);
        Assert.That(cut.Find("path.bldg-outline[data-node=h02_square]").ClassList.Contains("picked"), Is.False);
        // Blazor 把 aria-pressed="@true" 渲染成有属性、false 不渲染（原楼栋按钮现状）
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h04_infirmary]").HasAttribute("aria-pressed"), Is.True);
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h02_square]").HasAttribute("aria-pressed"), Is.False);
        // 再点同一栋取消（原楼栋按钮语义不变）
        cut.Find("path.bldg-outline[data-node=h04_infirmary]").Click();
        Assert.That(G.MapPicked, Is.Null);
        Assert.That(cut.FindAll("path.bldg-inner").Count, Is.EqualTo(0));
    }

    /// <summary>悬停轮廓＝悬停这栋楼（右列预览、名牌出现由 .hov 控制）；移出清掉。</summary>
    [Test]
    public void Q809_HoverOutline_SetsHover()
    {
        var cut = Hub();
        cut.Find("path.bldg-outline[data-node=h05_appraisal]").TriggerEvent("onmouseenter", new MouseEventArgs());
        Assert.That(G.CityHover, Is.EqualTo("h05_appraisal"));
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h05_appraisal]").ClassList.Contains("hov"), Is.True);
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h02_square]").ClassList.Contains("hov"), Is.False);
        cut.Find("path.bldg-outline[data-node=h05_appraisal]").TriggerEvent("onmouseleave", new MouseEventArgs());
        Assert.That(G.CityHover, Is.Null);
    }

    /// <summary>
    /// 分钟标签只在悬停／选中时出现（次要细节 4）：不选不悬停时一个都没有；选中广场后只标工坊—广场这一段「5分钟」，
    /// 位置在两栋形心连线中点（38.48%／50.84%）。道路线本身照常全画。
    /// </summary>
    [Test]
    public void Q809_RoadMinutes_OnlyOnHoverOrPick()
    {
        var cut = Hub();
        Assert.That(cut.FindAll(".road-tag").Count, Is.EqualTo(0), "不选不悬停：没有分钟标签");
        Assert.That(cut.FindAll("g.city-roads line[data-edge='h02_square|h03_workshop']").Count, Is.EqualTo(1), "道路线照常画");
        cut.Find("[data-pt=city-bldg][data-node=h02_square]").Click();
        var tags = cut.FindAll(".road-tag");
        Assert.That(tags.Count, Is.EqualTo(1));
        Assert.That((tags[0].GetAttribute("data-edge"), tags[0].TextContent), Is.EqualTo(("h02_square|h03_workshop", "5分钟")));
        Assert.That(tags[0].GetAttribute("style"), Is.EqualTo("left:38.48%;top:50.84%"));
        cut.Find("[data-pt=city-bldg][data-node=h02_square]").Click();
        G.HoverCity("h02_square");
        cut.Render();
        Assert.That(cut.FindAll(".road-tag").Select(t => t.TextContent), Is.EqualTo(new[] { "5分钟" }), "悬停同样显示");
    }

    /// <summary>道路端点是两栋轮廓的形心（楼心连线）。</summary>
    [Test]
    public void Q809_RoadEndpointsAtCentroids()
    {
        var cut = Hub();
        var line = cut.Find("g.city-roads line[data-edge='h02_square|h03_workshop']");
        var ends = new[] { (line.GetAttribute("x1"), line.GetAttribute("y1")), (line.GetAttribute("x2"), line.GetAttribute("y2")) }
            .OrderBy(p => p.Item1, StringComparer.Ordinal).ToArray();
        Assert.That(ends, Is.EqualTo(new[] { ("265.28", "262.72"), ("554.42", "330.04") }));
    }

    /// <summary>未发现的楼：轮廓虚线（class unknown），名牌只写「尚未发现」；已发现的写楼名。</summary>
    [Test]
    public void Q809_Unknown_DashedAndNameHidden()
    {
        S.Progress.Flags.UnionWith(new[] { "registration_authorized", "hub_registered" });
        E.DebugMapTeleport(S, "h03_workshop");
        AckAll();
        S.Locations["h05_appraisal"].Discovered = false;
        G.OpenTopPanel("map");
        G.PickMapNode(null);
        SetupMapJs();
        var cut = Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "h02_square"));
        Assert.That(cut.Find("path.bldg-outline[data-node=h05_appraisal]").ClassList.Contains("unknown"), Is.True);
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h05_appraisal] .bldg-name").TextContent, Is.EqualTo("尚未发现"));
        Assert.That(cut.Find("path.bldg-outline[data-node=h04_infirmary]").ClassList.Contains("unknown"), Is.False);
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h04_infirmary] .bldg-name").TextContent, Is.EqualTo("营区医务室"));
    }

    /// <summary>当前所在楼：楼心标「◎ 当前」（试玩场景 b60a-pause-resume 105 行沿用这个文字）；别的楼没有。</summary>
    [Test]
    public void Q809_HereTagKept()
    {
        var cut = Hub();
        Assert.That(cut.Find("[data-pt=city-bldg][data-node=h03_workshop] .here-tag").TextContent, Is.EqualTo("◎ 当前"));
        Assert.That(cut.FindAll("[data-pt=city-bldg][data-node=h02_square] .here-tag").Count, Is.EqualTo(0));
        Assert.That(cut.Find("path.bldg-outline[data-node=h03_workshop]").ClassList.Contains("here"), Is.True);
    }

    /// <summary>次要细节 7：右列最上方是本城势力徽记（装饰图、不加字）——营区 faction:hub_survivor，教会 faction:faction_church。</summary>
    [Test]
    public void Q809_FactionEmblem()
    {
        var cut = Hub();
        var em = cut.FindAll("[data-pt=city-emblem] svg.ink-sprite");
        Assert.That(em.Count, Is.EqualTo(1));
        Assert.That((em[0].GetAttribute("data-art"), em[0].GetAttribute("aria-hidden")), Is.EqualTo(("faction:hub_survivor", "true")));
        Assert.That(cut.Find("[data-pt=city-emblem]").TextContent, Is.EqualTo(""), "装饰图，不加字");
        foreach (var id in E.CityMembers("c02_church")) S.Locations[id].Discovered = true;
        var church = Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "c02_church"));
        Assert.That(church.Find("[data-pt=city-emblem] svg.ink-sprite").GetAttribute("data-art"), Is.EqualTo("faction:faction_church"));
    }

    /// <summary>远城只读（Q810，现状不变）：教会五栋轮廓照画、按面积排；选中一栋右列不给「出发」。配对：本城选广场有「出发」。</summary>
    [Test]
    public void Q810_RemoteChurch_NoDepart()
    {
        var hub = Hub();
        hub.Find("[data-pt=city-bldg][data-node=h02_square]").Click();
        Assert.That(hub.FindAll("[data-pt=city-depart]").Count, Is.EqualTo(1), "配对：本城相邻楼可出发");
        foreach (var id in E.CityMembers("c02_church")) S.Locations[id].Discovered = true;
        G.PickMapNode(null);
        var cut = Ctx.RenderComponent<CityOverview>(p => p.Add(c => c.CityId, "c02_church"));
        var outlines = cut.FindAll("path.bldg-outline");
        Assert.That(outlines.Count, Is.EqualTo(5));
        Assert.That(outlines.Select(o => o.GetAttribute("data-node")),
            Is.EqualTo(new[] { "c07_sanctuary", "c04_alms", "c06_archive", "c02_church", "c05_admonition" }), "面积：58561、31786、21862、15838.5、15415");
        cut.Find("path.bldg-outline[data-node=c04_alms]").Click();
        Assert.That(G.MapPicked, Is.EqualTo("c04_alms"));
        Assert.That(cut.FindAll("[data-pt=city-depart]").Count, Is.EqualTo(0), "远城不给出发");
        Assert.That(cut.FindAll(".city-bldg.locked").Count, Is.EqualTo(0), "远城只读不算未开通");
    }

    /// <summary>图例沿用 P07b 原句（不改文案）。</summary>
    [Test]
    public void Q809_LegendUnchanged()
    {
        var cut = Hub();
        var legend = cut.Find(".city-legend").TextContent;
        Assert.That(legend, Does.Contain("双线框 已选中"));
        Assert.That(legend, Does.Contain("虚线 尚未发现"));
    }
}

/// <summary>
/// 轮廓数据（a9b93f0 生成界面.cjs 456—460 行）：三城 17 栋全在、坐标都在 1065×583 框内、形心落在本栋里且不落在同城别栋里
/// （B36b 开工前核对：六处重叠 h06/h05、c02/c07、c05/c06、r02/r07、r04/r08、r06/r08 都不影响楼心）。
/// </summary>
public class B36bCityShapesTests
{
    private static readonly string[] Hub = { "h01_gate", "h02_square", "h03_workshop", "h04_infirmary", "h05_appraisal", "h06_shelter" };
    private static readonly string[] Church = { "c02_church", "c04_alms", "c05_admonition", "c06_archive", "c07_sanctuary" };
    private static readonly string[] Academy = { "r02_academy", "r04_reception", "r05_testing", "r06_archive", "r07_workshop", "r08_observation" };

    [Test]
    public void SeventeenBuildings_FromA9b93f0()
    {
        var all = Hub.Concat(Church).Concat(Academy).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.That(all.Length, Is.EqualTo(17));
        Assert.That(CityShapes.Paths.Keys.OrderBy(x => x, StringComparer.Ordinal), Is.EqualTo(all));
        Assert.That((CityShapes.W, CityShapes.H), Is.EqualTo((1065, 583)));
        Assert.That(CityShapes.Paths["h02_square"], Is.EqualTo("M490 311L524 301 553 306 583 304 616 319 623 344 597 357 526 355 491 342Z"));
        Assert.That(CityShapes.Paths["c07_sanctuary"], Is.EqualTo("M408 126L458 62 532 54 572 27 609 61 658 74 660 7 732 10 736 85 790 109 790 161 742 182 677 190 630 255 528 267 505 189 421 182Z"));
        Assert.That(CityShapes.Has("h05_homestead"), Is.False, "家园不是城内楼栋");
    }

    [Test]
    public void AllPointsInsideFrame()
    {
        Assert.That(CityShapes.Paths.Count, Is.EqualTo(17));
        foreach (var id in CityShapes.Paths.Keys)
        {
            var pts = CityShapes.Points(id);
            Assert.That(pts.Count, Is.GreaterThanOrEqualTo(7), id);
            Assert.That(pts.All(p => p.X >= 0 && p.X <= 1065 && p.Y >= 0 && p.Y <= 583), Is.True, id);
        }
    }

    [Test]
    public void CentroidInsideOwnOnly()
    {
        foreach (var city in new[] { Hub, Church, Academy })
        {
            Assert.That(city.Length, Is.GreaterThanOrEqualTo(5));
            foreach (var id in city)
            {
                var (x, y) = CityShapes.Centroid(id);
                Assert.That(city.Where(o => CityShapes.Contains(o, x, y)), Is.EqualTo(new[] { id }), id);
            }
        }
    }

    /// <summary>面积（鞋带公式手算）：h02 广场 5957.5、h01 营门 40128；排序大在前。配对：重叠的 c02 教会（15838.5）画在 c07 圣所（58561）之后。</summary>
    [Test]
    public void AreaAndPaintOrder()
    {
        Assert.That(CityShapes.Area("h02_square"), Is.EqualTo(5957.5));
        Assert.That(CityShapes.Area("h01_gate"), Is.EqualTo(40128.0));
        Assert.That(CityShapes.PaintOrder(new[] { "c02_church", "c07_sanctuary" }), Is.EqualTo(new[] { "c07_sanctuary", "c02_church" }));
        Assert.That(CityShapes.PaintOrder(new[] { "r02_academy", "r07_workshop", "x_none" }), Is.EqualTo(new[] { "r07_workshop", "r02_academy" }), "没有轮廓的不画");
    }

    [Test]
    public void ContainsPositiveAndNegative()
    {
        Assert.That(CityShapes.Contains("h02_square", 554, 330), Is.True);
        Assert.That(CityShapes.Contains("h02_square", 265, 262), Is.False);
        Assert.That((CityShapes.PctX(532.5), CityShapes.PctY(291.5)), Is.EqualTo(("50", "50")));
    }
}
