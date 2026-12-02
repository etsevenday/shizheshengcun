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

    private const string NpcCard = ".center-scroll.four .desk-group.people .dg-cards > .res-card.npc-card";

    /// <summary>从 at 处的「{」起取到与之配对的「}」（含两端）。</summary>
    private static string Braced(string css, int at)
    {
        int open = css.IndexOf('{', at), depth = 0;
        for (int i = open; i < css.Length; i++)
        {
            if (css[i] == '{') depth++;
            else if (css[i] == '}' && --depth == 0) return css.Substring(at, i - at + 1);
        }
        throw new InvalidOperationException("花括号不配对");
    }

    /// <summary>所有「header」开头的块里，含 marker 的那一块；没有则空串。</summary>
    private static string BlockWith(string css, string header, string marker)
    {
        for (int at = css.IndexOf(header, StringComparison.Ordinal); at >= 0; at = css.IndexOf(header, at + 1, StringComparison.Ordinal))
        {
            var b = Braced(css, at);
            if (b.Contains(marker, StringComparison.Ordinal)) return b;
        }
        return "";
    }

    /// <summary>
    /// B36b 试玩修复（M1213；B36B-Q956-01／02，S14 Q956 A「1280、1366、1600、1920……统一采用该图位；卡高不足时整块隐藏」）：
    /// 原竖排人物卡四档常规画面图格都不足 80（许安 0／0／0／11px、林昭 40／47／11／47px）被整块隐藏。改横排——左列 80×80 全身图跨名称、势力、状态三行，
    /// 卡底一行两键＋接取预告；屏高 ≤800 卡底按钮 38 高、上下内边距 2（1366×768 图位格 84）；只有屏高 &lt;768（1280×720 卡高 118）整块不放图，且改单列、不留 80 空列。
    /// </summary>
    [Test]
    public void PlayFix_NpcCardArtRow()
    {
        var css = SourceText.Web("wwwroot/css/fourrows.css");
        var card = Braced(css, css.IndexOf(NpcCard + " {", StringComparison.Ordinal));
        Assert.That(card, Does.Contain("width: 288px; flex: 0 0 288px;"));
        Assert.That(card, Does.Contain("grid-template-columns: 80px minmax(0, 1fr);"));
        Assert.That(card, Does.Contain("grid-template-areas: \"art head\" \"art body\" \"art .\" \"foot foot\";"));
        Assert.That(css, Does.Contain(NpcCard + " .oc-art { grid-area: art; display: block; width: 80px; height: auto; min-height: 0; margin: 0; align-self: stretch; }"));
        Assert.That(css, Does.Contain(NpcCard + " .oc-foot .npc-preview { order: 1; flex: 1 1 0; min-width: 0;"), "预告在两键之后、同一行");
        var low = BlockWith(css, "@media (max-height: 800px) {", NpcCard);
        Assert.That(low, Does.Contain(NpcCard + " { padding-top: 2px; padding-bottom: 2px; row-gap: 0; }"));
        Assert.That(low, Does.Contain(NpcCard + " .oc-foot .res-btn { min-height: 38px; }"));
        Assert.That(low, Does.Not.Contain(".oc-art { display: none; }"), "1366×768 仍放图");
        var tiny = BlockWith(css, "@media (max-height: 767.98px) {", NpcCard);
        Assert.That(tiny, Does.Contain(NpcCard + " { width: 272px; flex-basis: 272px; grid-template-columns: minmax(0, 1fr); grid-template-areas: \"head\" \"body\" \".\" \"foot\"; }"), "不放图时单列，不留空列");
        Assert.That(tiny, Does.Contain(NpcCard + " .oc-art { display: none; }"));
        Assert.That(css.Split(NpcCard + " .oc-art { display: none; }").Length - 1, Is.EqualTo(1), "整块不放图只在屏高 <768");
    }

    /// <summary>
    /// B36b 试玩修复（M1213；Q826 A「第二行只'{势力名}'」）：带交谈预告的岗位卡势力行高度为 0——B39 旧规则「has-preview 时收起第一行」原藏「势力 · 岗位」，
    /// Q826 后第一行就是势力行，规则删去。配对：B39 预告整行换行等其余规则保留。
    /// </summary>
    [Test]
    public void PlayFix_FactionLineShownWithPreview()
    {
        var css = SourceText.Web("wwwroot/css/fourrows.css");
        Assert.That(System.Text.RegularExpressions.Regex.IsMatch(css, @"has-preview[^{}]*\.oc-line:first-child[^{}]*\{\s*display:\s*none"), Is.False, "没有带预告时收起第一行的规则");
        Assert.That(css, Does.Contain(".center-scroll.four .dg-cards > .res-card.has-preview .oc-foot .npc-preview { order: 1; flex: 1 0 100%;"), "B39 原规则保留");
    }

    /// <summary>
    /// B36b 试玩修复（M1213；试玩报告「城市层悬停闪烁」）：分钟／未开通标签不接指针——原 pointer-events:auto 时指针停在标签出现处，
    /// 标签抢指针 → 轮廓 mouseleave → 标签消失 → 再悬停，反复闪，选中时点该处也没反应。配对：轮廓热区仍接指针。
    /// </summary>
    [Test]
    public void PlayFix_RoadTagIgnoresPointer()
    {
        var css = SourceText.Web("wwwroot/css/cityoverview.css");
        var tag = Braced(css, css.IndexOf(".road-tag {", StringComparison.Ordinal));
        Assert.That(tag, Does.Contain("pointer-events: none;"));
        Assert.That(tag, Does.Not.Contain("pointer-events: auto"));
        Assert.That(css, Does.Contain(".city-base .bldg-outline { fill: #eac48906; stroke: #e0b276; stroke-opacity: .48; stroke-width: 1.8; pointer-events: all; cursor: pointer; }"));
    }

    /// <summary>
    /// B36b 试玩修复（M1213；B36B-Q957-01，Q957「下方放当前当班人的全身图」）：岗位事项盘左栏在 1280、1366 档全身图格只有 9／33px，被 48px 阈值整块藏掉。
    /// 盘身（.post-split 容器）不足 280 时左栏加宽到 200、改两列：64 宽全身图跨名牌、势力、在岗／代班三行；按盘身高不按屏高（同 1280 档收容所盘身 368 仍竖排）。
    /// 配对：阈值 48 与盘身够高时的 168 宽竖排不改。名牌在「 · 」处优先换行（keep-all），不再 break-all 拆成「公／事务协调员」（试玩 7）；人物卡名同样。
    /// </summary>
    [Test]
    public void PlayFix_PostDutyArtOnShortScreens()
    {
        var css = SourceText.Web("wwwroot/css/app.css");
        Assert.That(css, Does.Contain(".city-panel .post-split { display: grid; grid-template-columns: auto minmax(0, 1fr); gap: 12px; padding: 0; overflow: hidden; container: post-split / size; }"));
        Assert.That(css, Does.Contain(".city-panel .post-duty { width: 168px; min-height: 0; display: flex; flex-direction: column;"), "盘身够高：168 宽竖排");
        var low = BlockWith(css, "@container post-split (max-height: 279.9px) {", ".city-panel .post-duty");
        Assert.That(low, Does.Contain(".city-panel .post-duty { width: 200px; display: grid; grid-template-columns: 64px minmax(0, 1fr);"));
        Assert.That(low, Does.Contain(".city-panel .post-duty-art { grid-column: 1; grid-row: 2 / span 3; width: 64px; height: auto; max-height: none; align-self: stretch; }"));
        Assert.That(css, Does.Contain("@container (max-height: 47.9px) { .city-panel .post-duty-art > .ink-sprite { display: none; } }"));
        var name = Braced(css, css.IndexOf(".city-panel .post-duty-name {", StringComparison.Ordinal));
        Assert.That(name, Does.Contain("word-break: keep-all; overflow-wrap: anywhere;"));
        Assert.That(name, Does.Not.Contain("break-all"));
        var four = SourceText.Web("wwwroot/css/fourrows.css");
        Assert.That(Braced(four, four.IndexOf(NpcCard + " .oc-head b {", StringComparison.Ordinal)), Does.Contain("word-break: keep-all; overflow-wrap: anywhere;"));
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
