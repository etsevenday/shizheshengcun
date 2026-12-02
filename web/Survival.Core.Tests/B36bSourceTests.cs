namespace Survival.Core.Tests;

/// <summary>
/// B36b 只能看源码的部分（bUnit 不算布局、不跑容器查询）：一律经 <see cref="SourceText"/> 去注释后断言。
/// 实际显示（四档窗口、卡高不足时整块隐藏、1280 档小楼热区）由推送前本地 Release 包试玩截图核对。
/// </summary>
public class B36bSourceTests
{
    /// <summary>
    /// B36B-Q956-02（S14「2026-11-18 B36b」Q956 A「1280×720……统一采用该图位；卡高不足时整块隐藏图位，不压成细条」；合同 locationCardArt.slot [80,80]、
    /// hideWholeWhenHeightInsufficient、nearestNeighbor）：人物卡图位固定 80×80，主图格不足 80 时整块 display:none（容器查询），不全局藏卡图；位图最近邻沿根规则（Q840）。
    /// </summary>
    [Test]
    public void Q956_ArtSlotCss()
    {
        var slot = (Newtonsoft.Json.Linq.JArray)SourceText.Contract("b36b-q956-q960-actor-recruit-ui.json")["locationCardArt"]!["slot"]!;
        Assert.That(slot.Select(x => (int)x).ToArray(), Is.EqualTo(new[] { 80, 80 }));
        var css = SourceText.Web("wwwroot/css/app.css");
        Assert.That(css, Does.Contain(".npc-card .oc-art { container-type: size; overflow: hidden; }"));
        Assert.That(css, Does.Contain(".npc-card .oc-art > .npc-art { position: relative; display: block; width: 80px; height: 80px; margin: 0 auto; }"));
        Assert.That(css, Does.Contain("@container (max-height: 79.9px) or (max-width: 79.9px) { .npc-card .oc-art > .npc-art { display: none; } }"));
        Assert.That(css, Does.Not.Contain(".npc-card .oc-art { display: none; }"), "不再无条件暂藏（Q956 取代 Q920）");
        Assert.That(css, Does.Contain(":root { image-rendering: pixelated; }"), "Q840 最近邻");
        // 图位里的全身图铺满 80×80 框、按原比例（不拉伸）
        Assert.That(css, Does.Contain(".npc-card .npc-portrait { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: contain; }"));
    }

    /// <summary>
    /// B36b 试玩修复（M1212；场景 b35c-map-city 第 38 步、bm12-minor 三档失败：右列被挤到约 90px、「出发」落到右侧详情栏下、底图被裁）：
    /// 城市层底图框不得与地图浮窗舞台同名——MapOverlay 在城市层给 .map-stage 加 city-stage 类（B35c），底图框规则只认 .city-plot 下的 .city-frame。
    /// 配对：MapOverlay 仍给舞台加 city-stage（B35c 原有，不改）。
    /// </summary>
    [Test]
    public void PlayFix_FrameClassNotMapStage()
    {
        Assert.That(SourceText.Web("Components/MapOverlay.razor"), Does.Contain("<div class=\"map-stage @(cityLayer != null ? \"city-stage\" : \"\")\">"));
        var css = SourceText.Web("wwwroot/css/cityoverview.css");
        Assert.That(css, Does.Contain(".city-plot > .city-frame { position: absolute; left: 50%; top: 50%;"));
        Assert.That(System.Text.RegularExpressions.Regex.IsMatch(css, @"(^|\n)\.city-stage\b"), Is.False, "没有裸 .city-stage 规则");
        Assert.That(css, Does.Contain(".map-stage.city-stage .map-view { display: flex; }"), "B35c 原规则保留");
        var razor = SourceText.Web("Components/CityOverview.razor");
        Assert.That(razor, Does.Contain("<div class=\"city-frame\" data-pt=\"city-frame\">"));
        Assert.That(razor, Does.Not.Contain("class=\"city-stage\""));
    }

    /// <summary>
    /// B36b 试玩修复（M1212；bm12-minor@1280x720 第 34 步「选中下一段」被挤出右列可见区）：屏高 ≤800 时右列不放势力徽记（装饰图，次要细节 7 A），
    /// 配对：屏高 &gt;800 仍是 72px 徽记。
    /// </summary>
    [Test]
    public void PlayFix_EmblemHiddenOnShortScreens()
    {
        var css = SourceText.Web("wwwroot/css/cityoverview.css");
        Assert.That(css, Does.Contain(".city-side .ci-emblem { flex: 0 0 auto; height: 72px;"));
        var i = css.IndexOf("@media (max-height: 800px) {\n  .city-body { padding: 4px 10px 6px; }", StringComparison.Ordinal);
        Assert.That(i, Is.GreaterThan(0));
        Assert.That(css.Substring(i, css.IndexOf('}', css.IndexOf(".ci-emblem", i, StringComparison.Ordinal)) - i + 1),
            Does.Contain(".city-side .ci-emblem { display: none; }"));
    }

    /// <summary>
    /// 合同 12 条验收都有对应测试（对照表在 doc/开发记录/B36b 岗位与人物、城市底图轮廓.md「合同验收对照」）：合同新增或改号时这里先红，提醒补测试。
    /// </summary>
    [Test]
    public void ContractAcceptanceIds_AllMapped()
    {
        var ids = ((Newtonsoft.Json.Linq.JArray)SourceText.Contract("b36b-q956-q960-actor-recruit-ui.json")["acceptance"]!).Select(x => (string)x["id"]!).ToArray();
        Assert.That(ids, Is.EqualTo(new[]
        {
            "B36B-Q956-01", "B36B-Q956-02", "B36B-Q956-03", "B36B-Q957-01", "B36B-Q957-02", "B36B-Q957-03",
            "B36B-Q958-01", "B36B-Q958-02", "B36B-Q959-01", "B36B-Q959-02", "B36B-Q960-01", "B36B-Q960-02",
        }));
    }

    /// <summary>
    /// B36B-Q956-03（Q956「Q920的主角其他小头像头脸裁窗不变，正常大立绘不变」）：本批只动地点人物卡图位；
    /// 主角小头像仍走头脸裁窗 ActorFace、对白大肖像仍原 Portrait（配对：人物卡仍用全身 Figure）。
    /// </summary>
    [Test]
    public void Q956_OtherPortraitsUnchanged()
    {
        Assert.That(SourceText.Web("Components/GearOverlay.razor"), Does.Contain("@ArtAssets.ActorFace(s, aid, \"g3-face\")"));
        Assert.That(SourceText.Web("Components/DialogueLayer.razor"), Does.Contain("<img class=\"dlg-portrait\" src=\"@ArtAssets.Portrait(ActorArt.Protagonist)\""));
        var cards = SourceText.Web("Components/PrologueCards.razor");
        Assert.That(cards, Does.Contain("<span class=\"npc-art\" data-pt=\"npc-art\">@ArtAssets.Figure(npcArt, \"npc-portrait\", ActorArt.AltText(npcArt, n.Name))</span>"));
        Assert.That(cards, Does.Not.Contain("ArtAssets.Face(").And.Not.Contain("ArtAssets.Portrait("), "人物卡不换成头脸肖像");
    }
}
