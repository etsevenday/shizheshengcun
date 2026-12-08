namespace Survival.Core.Tests;

/// <summary>
/// B63b 试玩修复里 bUnit 渲染不到的 JS 接线（测试规则 9：只留给没法渲染的接线；SourceText 去注释后断言）。
/// 行为本身由试玩场景 b63b-bookmarks（第 92—99 步键盘定位后右栏仍是选中详情、第 117 步火堆定位后焦点在火堆卡）验证。
/// </summary>
public class B63bPlayFixSourceTests
{
    private static string Js() => SourceText.Web("wwwroot/js/app.js");

    private static string Between(string s, string from, string to)
    {
        var i = s.IndexOf(from, StringComparison.Ordinal);
        Assert.That(i, Is.GreaterThanOrEqualTo(0), from);
        var j = s.IndexOf(to, i + from.Length, StringComparison.Ordinal);
        Assert.That(j, Is.GreaterThan(i), to);
        return s.Substring(i, j - i);
    }

    /// <summary>
    /// 试玩修复 B1（02 Q1218 A「只选中、右栏显示详情」）：书签定位给的焦点是程序给的，键盘焦点到热区触发悬停只读查看（B42 HOVER）不应因此发生——
    /// revealBookmark 在 focus 前后置／清静音标记，survivalPeek 的 focusin 处理见到标记即不发送。
    /// </summary>
    [Test]
    public void B1_ProgrammaticFocus_DoesNotPeek()
    {
        var js = Js();
        var reveal = Between(js, "revealBookmark: function", "focusQuery:");
        var on = reveal.IndexOf("window.__survivalPeekMute = true", StringComparison.Ordinal);
        var focus = reveal.IndexOf(".focus(", StringComparison.Ordinal);
        var off = reveal.IndexOf("window.__survivalPeekMute = false", StringComparison.Ordinal);
        Assert.That(on >= 0 && focus > on && off > focus, Is.True, "先置标记、再给焦点、再清标记");
        var onFocus = Between(js, "function onFocus(ev)", "return {");
        Assert.That(onFocus, Does.Contain("window.__survivalPeekMute) return;"));
    }

    /// <summary>
    /// 试玩修复 B3（开发假设 8「给焦点」）：选中火堆时弹出的操作前引导对白让主界面四行 inert，焦点给不上——此时等卡不再 inert 再给，且只在焦点已丢时给。
    /// </summary>
    [Test]
    public void B3_InertTarget_FocusAfterInertEnds()
    {
        var reveal = Between(Js(), "revealBookmark: function", "focusQuery:");
        Assert.That(reveal, Does.Contain("if (!el.closest('[inert]')) { give(el); return; }"));
        Assert.That(reveal, Does.Contain("if (x.closest('[inert]')) return;"));
        Assert.That(reveal, Does.Contain("if (!a || a === document.body || !a.isConnected) give(x);"));
    }
}
