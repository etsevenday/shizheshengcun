namespace Survival.Core.Tests;

/// <summary>
/// B62 界面接线：只测 bUnit 渲染不到的样式——S09 D26「尚未投满的槽为灰色虚线框，图保持灰色，投满后显示该材料的彩色图」。
/// 槽的 short／full 状态、展开来源、自动填充与拖放行为见 Survival.Web.Tests 的 B62SiteFillUiTests。
/// </summary>
public class B62UiWiringTests
{
    private static string Block(string css, string head)
    {
        var at = css.IndexOf(head, StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThanOrEqualTo(0), head);
        var end = css.IndexOf('}', at);
        return css.Substring(at, end - at);
    }

    /// <summary>未满槽虚线框、图去色；满槽不在去色规则里（只有 .short 选择器带 grayscale）。</summary>
    [Test]
    public void SiteSlot_ShortDashedGrey_FullColoured()
    {
        var css = SourceText.Web("wwwroot/css/app.css");
        Assert.That(Block(css, ".site-mat.site-slot.short {"), Does.Contain("border-style: dashed;"));
        Assert.That(Block(css, ".site-mat.site-slot.short .site-slot-art {"), Does.Contain("filter: grayscale(1);"));
        Assert.That(css, Does.Not.Contain(".site-mat.site-slot.full .site-slot-art"), "投满不去色");
        Assert.That(Block(css, ".site-mat.site-slot {"), Does.Not.Contain("grayscale"));
    }
}
