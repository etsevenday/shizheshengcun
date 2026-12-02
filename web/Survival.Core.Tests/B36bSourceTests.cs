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
