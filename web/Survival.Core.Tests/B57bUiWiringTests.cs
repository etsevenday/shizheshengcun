namespace Survival.Core.Tests;

/// <summary>
/// B57b 试玩修复（M1227）界面接线：只测 bUnit 渲染不到的样式——灰工地卡的灰化（S09 合同 Q935-01「独立灰虚线工地」）、工地页材料区自己纵滚、开工条不叠在材料上。
/// 组件里的显示、Esc 与焦点行为见 Survival.Web.Tests 的 B57bSiteUiTests。
/// </summary>
public class B57bUiWiringTests
{
    private static string Web(string relative) => SourceText.Web(relative);

    private static string Block(string css, string head)
    {
        var at = css.IndexOf(head, StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThanOrEqualTo(0), head);
        var end = css.IndexOf('}', at);
        return css.Substring(at, end - at);
    }

    /// <summary>
    /// 试玩修复 4（Q935-01「独立灰虚线工地」）：k2-site 卡底与边框换灰、虚线，选择器压过卡框通用底（.wasteland .ocard.k2.k2，0,4,0）与不可用叠层；主图去色。
    /// </summary>
    [Test]
    public void SiteCard_GreyDashed()
    {
        var css = Web("wwwroot/css/cards.css");
        var card = Block(css, ".wasteland .ocard.k2.k2.k2-site,");
        Assert.That(card, Does.Contain(".wasteland .ocard.k2.k2.k2-site:is(.dim, .st-disabled) {"), "不可用时也保持灰");
        Assert.That(card, Does.Contain("background-image: linear-gradient(180deg, #4a4946, #262523 85%);").And.Contain("border-color: #8d8a84;").And.Contain("border-style: dashed;"));
        Assert.That(Block(css, ".ocard.k2.k2-site > .k2-art > :is(svg, img) {"), Does.Contain("filter: grayscale(1)"));
        Assert.That(css.IndexOf(".wasteland .ocard.k2.k2.k2-site,", StringComparison.Ordinal), Is.GreaterThan(css.IndexOf(".wasteland .ocard.k2.k2:is(.dim, .st-disabled) {", StringComparison.Ordinal)),
            "写在不可用叠层之后，同分时以灰为准");
    }

    /// <summary>
    /// 试玩修复（顺手）：工地页材料行多时不被吸底开工条遮一半——页体改纵向排、材料区自己纵滚，开工条不吸底；右栏标题名字与角标之间留空。
    /// </summary>
    [Test]
    public void SitePage_MaterialsScroll_GoBarNotSticky()
    {
        var css = Web("wwwroot/css/app.css");
        Assert.That(Block(css, ".sub-panel .sub-body.site-body[data-wheel=\"y\"] {"), Does.Contain("display: flex; flex-direction: column; overflow: hidden;"));
        Assert.That(Block(css, ".site-body > .site-mats {"), Does.Contain("min-height: 0; overflow-y: auto;"));
        Assert.That(Block(css, ".site-body > .site-go {"), Does.Contain("position: static;"));
        Assert.That(Block(css, ".site-detail .op-head h2 > small {"), Does.Contain("margin-left: .5em;"));
    }
}
