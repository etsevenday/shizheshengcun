using System.Text.RegularExpressions;

namespace Survival.Core.Tests;

/// <summary>
/// B63a1 试玩修复里 bUnit 渲染不到的 JS 接线（测试规则 9：只留给没法渲染的接线；SourceText 去注释后断言）。
/// 行为本身由试玩场景 b63a1-quick-transfer（卡缘长按连续转移）验证。
/// </summary>
public class B63a1PlayFixSourceTests
{
    /// <summary>drag.js 闭包第一层（`window.survivalDrag = (function () { ... })`）里声明的名字：函数声明与 var 声明（含逗号连写），按出现顺序。</summary>
    private static List<string> TopLevelNames(string js)
    {
        const string head = "window.survivalDrag = (function () {";
        var start = js.IndexOf(head, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), "起点核对：drag.js 仍是一个闭包");
        var names = new List<string>();
        int depth = 1, i = start + head.Length;
        while (i < js.Length && depth > 0)
        {
            var c = js[i];
            if (c is '\'' or '"' or '`') { i = SkipString(js, i); continue; }
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { depth--; i++; continue; }
            if (depth == 1 && (i == 0 || !char.IsLetterOrDigit(js[i - 1]) && js[i - 1] != '_' && js[i - 1] != '.'))
            {
                var fn = Regex.Match(js.Substring(i, Math.Min(80, js.Length - i)), @"^function\s+([A-Za-z_$][\w$]*)\s*\(");
                if (fn.Success) { names.Add(fn.Groups[1].Value); i += fn.Length; continue; }
                if (string.CompareOrdinal(js, i, "var ", 0, 4) == 0)
                {
                    var end = i + 4; int nest = 0;
                    var flat = new System.Text.StringBuilder();
                    for (; end < js.Length; end++)
                    {
                        var d = js[end];
                        if (d is '\'' or '"' or '`') { end = SkipString(js, end) - 1; continue; }
                        if (d is '(' or '[' or '{') nest++;
                        else if (d is ')' or ']' or '}') nest--;
                        else if (d == ';' && nest == 0) break;
                        else if (nest == 0) flat.Append(d);
                    }
                    foreach (var part in flat.ToString().Split(','))
                    {
                        var m = Regex.Match(part, @"^\s*([A-Za-z_$][\w$]*)");
                        if (m.Success) names.Add(m.Groups[1].Value);
                    }
                    i = end + 1; continue;
                }
            }
            i++;
        }
        return names;
    }

    private static int SkipString(string s, int i)
    {
        var q = s[i++];
        while (i < s.Length && s[i] != q) { if (s[i] == '\\') i++; i++; }
        return i + 1;
    }

    /// <summary>
    /// 试玩修复 1（S07 D1「卡顶部或底部的非按钮区域支持主键／触屏长按……满 400 毫秒才首次转 1 份」）：长按计时回调原名 arm，与自动滚动的 `var arm = null`
    /// 同在 drag.js 闭包第一层，函数声明被 var 赋值覆盖成 null，`setTimeout(arm, HOLD_MS)` 永不执行，长按完全不触发。
    /// 断言：闭包第一层的函数名与变量名互不重名；长按计时回调是 armQuick。配对：自动滚动的 arm 变量和 B63a1 的 HOLD_MS 都确实被扫到（扫描本身有效）。
    /// </summary>
    [Test]
    public void Fix1_DragJsTopLevelNames_Unique_HoldTimerIsArmQuick()
    {
        var js = SourceText.Web("wwwroot/js/drag.js");
        var names = TopLevelNames(js);
        Assert.That(names, Has.Member("arm").And.Member("HOLD_MS").And.Member("onQuickDown"), "起点核对：扫描到了自动滚动与长按两边的名字");
        Assert.That(names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty, "闭包第一层不能重名");
        Assert.That(names, Has.Member("armQuick").And.Member("quickTick"));
        Assert.That(js, Does.Contain("setTimeout(armQuick, HOLD_MS)"));
    }
}
