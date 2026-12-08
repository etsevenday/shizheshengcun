using Microsoft.JSInterop;
using Newtonsoft.Json;
using Survival.Core.Engine;

namespace Survival.Web.Services;

/// <summary>
/// drag.js 的 .NET 一侧：起拖时一次性解析全部可见落点，松手时重新校验并执行。
/// 白名单与校验全部在内核 GameEngine.ResolveDrop，这里只做键的解析与分派。
/// </summary>
public sealed class DragController
{
    private readonly GameSession G;
    private string _requestId = "";

    public DragController(GameSession session) => G = session;

    [JSInvokable]
    public string DragBegin(string sourceKey, string[] targetKeys)
    {
        _requestId = Guid.NewGuid().ToString("N");
        var map = new Dictionary<string, object>();
        // B33（Q431-2、Q453-6）：整备来源卡只能拖到七槽——相容槽等同点选候选并明确选该槽（只打开比较），不相容槽给原装卸判定原因；其余落点不响应
        if (GearDrag(sourceKey) is int gid)
        {
            if (G.State == null || G.E.FindItem(G.S, gid) is not { } git) return "{}";
            foreach (var key in targetKeys.Where(k => k.StartsWith(GearSlotKey)))
            {
                var slot = key.Substring(GearSlotKey.Length);
                var ok = G.E.SlotsFor(git.ItemId).Contains(slot);
                // B64b1（S07 D11、02 Q1068 A）：相容槽拖动卡面写「比较装备」
                map[key] = new { ok, kind = ok ? "preview" : "no", label = "", act = ok ? DropShortCopy.CompareGear : "", reason = ok ? "" : G.E.EquipBlocked(G.S, G.GearActorId, gid, slot) ?? GameEngine.Unsupported, fall = false, qty = false };
            }
            return JsonConvert.SerializeObject(map);
        }
        var src = DropSource.Parse(sourceKey);
        if (G.State == null || src == null) return "{}";
        // B24（S07 中枢联动归档 1）：主城鸟瞰浏览中第四行只看，不起拖、不成为建筑/NPC 投料热区
        if (G.CityBrowsing)
        {
            foreach (var key in targetKeys) map[key] = new { ok = false, kind = "no", label = "", reason = GameSession.CityReadOnlyText, fall = false, qty = false };
            return JsonConvert.SerializeObject(map);
        }
        foreach (var key in targetKeys)
        {
            var dst = DropTarget.Parse(key);
            if (dst == null) continue;
            var i = G.E.ResolveDrop(G.S, src, dst);
            // B63a2（S07 D19、S14 D19-03）：按名称／按新鲜度的行不提示也不处理同区纯手排插入线——当作静默拒绝（不高亮、松手不提示）
            if (i.Ok && i.Verb == DropVerb.Reorder && i.Instant != null && G.ShelfReorderBlocked(i.Instant.Zone))
            {
                map[key] = new { ok = false, kind = "quiet", label = "", reason = "", fall = false, qty = false, line = false };
                continue;
            }
            map[key] = new
            {
                // B63a2（02 Q1216 A）：排序中的行做跨区落点不画插入线，只亮整行（物品照原规则落到手排末尾）
                line = !(dst.Kind == DropTargetKind.Zone && G.ShelfReorderBlocked(dst.Id)),
                ok = i.Ok,
                // B59a（S11／S07 §Q1028／§Q1029）：静默拒绝 quiet——不高亮、不显示禁止原因、松手不提示，仍挡住落到所在区的回落
                // B64b2（S07 D14）：多动作落点松手先开「选择操作」层——与预览同一种琥珀高亮
                kind = !i.Ok ? (i.Silent || string.IsNullOrEmpty(i.Reason) ? "quiet" : "no") : i.Verb == DropVerb.Reorder ? "reorder" : i.IsPreview || i.Verb == DropVerb.Choose ? "preview" : i.StartsAction ? "start" : "instant",
                label = i.Label,
                // B64b1（S07 D11、02 Q1069 A）：拖动卡面写实际将执行的短动作（原整句 label 移到右栏悬停预估，见 DragHover）；不合法为空
                act = i.Short,
                // B64b2（S07 D25、S14 D25-02）：拖动卡面「预计产物：{产物清单}」，无可靠产物为空串（drag.js 不显示这一行）
                @out = i.Products.Length > 0 ? DropProductCopy.Line(i.Products) : "",
                reason = i.Reason,
                fall = i.FallThrough,
                // B35a2a 试玩修复（S14 Q995 A「添加燃料 · {燃料名}」、Q941 A 普通松手也开数量窗）：松手本就开数量窗的落点不追加“按住 Shift 松手可选数量”与「选数量 Shift」键帽
                qty = i.Ok && i.Quantifiable && !i.AskQuantity,
            };
        }
        return JsonConvert.SerializeObject(map);
    }

    [JSInvokable]
    public string DragDrop(string sourceKey, string targetKey, int index, bool shift)
    {
        if (G.State == null) return Result(false, "没有进行中的游戏");
        G.SetDragHoverLabel(null);   // B64b1：松手即清右栏的落点整句（drag.js 也会先传 null）
        if (G.CityBrowsing) return Result(false, GameSession.CityReadOnlyText);
        if (GearDrag(sourceKey) is int gid)
        {
            if (!targetKey.StartsWith(GearSlotKey)) return Result(false, GameEngine.Unsupported);
            var r = G.GearDropToSlot(gid, targetKey.Substring(GearSlotKey.Length));
            return Result(r.Ok, r.Reason);
        }
        var src = DropSource.Parse(sourceKey);
        var dst = DropTarget.Parse(targetKey, index);
        if (src == null || dst == null) return Result(false, GameEngine.Unsupported);
        // 松手时按当前状态重新解析：起拖后状态可能已变（引用失效即刷新）
        var intent = G.E.ResolveDrop(G.S, src, dst);
        if (!intent.Ok) return Result(false, intent.Silent ? "" : intent.Reason);
        // B64b2（S07 D14）：同一配对两条及以上可执行动作——先开「选择操作」层，选定后才走该动作原流程（此前不耗时、不扣物）
        if (intent.Verb == DropVerb.Choose)
        {
            G.OpenDropChoice(sourceKey, targetKey, index, shift, intent, _requestId);
            return Result(true, "");
        }
        // B35a2a（S14 Q941 A）：拖燃料到锻炉／陶窑／公共锻炉卡普通松手也先开数量窗（不快投，Shift 不跳过）
        if ((shift || intent.AskQuantity) && intent.Quantifiable)
        {
            G.AskDropQuantity(intent, _requestId);
            return Result(true, "");
        }
        // B59a（S11 §Q1033 A）：拖入晾制位普通松手默认投 min(本位缺口, 这堆可投)，其余落点仍默认 1 份
        var res = G.ExecuteDrop(intent, intent.DefaultQuantity > 0 ? intent.DefaultQuantity : 1, _requestId);
        return Result(res.Ok, res.Reason);
    }

    /// <summary>
    /// 拖动中指针所在落点变化（drag.js 只在落点变化时调用；B64b1 起每个合法落点都调用）：打火器悬停在合法火堆落点时，右栏临时显示该点火的预测
    /// （具体工具、火堆、5分钟、身体与燃料变化、是否自动投木，v0.7 第 4.1 节）；离开或松手传 null 清空。
    /// </summary>
    [JSInvokable]
    public void DragHover(string? sourceKey, string? targetKey)
    {
        if (G.State == null) return;
        var src = sourceKey == null ? null : DropSource.Parse(sourceKey);
        var dst = targetKey == null ? null : DropTarget.Parse(targetKey);
        if (src == null || dst == null) { G.Hover(null); G.SetDragHoverLabel(null); return; }
        var intent = G.E.ResolveDrop(G.S, src, dst);
        // B64b1（02 Q1069 A）：拖影只写短动作，原落点整句（含燃料+60分钟、加工30分钟等数值）移到右栏悬停预估原样显示；
        // 同区调整顺序没有数值，不占右栏；不合法落点不显示
        G.SetDragHoverLabel(intent.Ok && intent.Verb != DropVerb.Reorder && intent.Label.Length > 0 ? intent.Label : null);
        // B61a1（S07 D6、Q1114 A）：容器拖到散水源松手直接开始取水／领取——悬停时右栏照原行动预测（含「装入{容器名}：预计{毫升}毫升」）
        if (intent.Ok && intent.Verb == DropVerb.DrawWater && intent.Action != null) G.Hover(intent.Action, intent.Label);
        else if (intent.Ok && intent.StartsAction && intent.Action != null)
        {
            var lighter = G.S.Items.FirstOrDefault(i => i.InstanceId == intent.Action.InstanceId);
            G.Hover(intent.Action, lighter == null ? "点燃火堆" : $"用{G.E.ItemName(lighter.ItemId)}点火");
        }
        else G.Hover(null);
    }

    // ───────────── B63a1（S07 D1、Q1208、Q1209）：右键与卡缘长按快速转移（手势在 drag.js，规则在 GameSession.QuickTransfer） ─────────────

    /// <summary>右键点合格卡片本体：转 1 份／1 件（同三角箭头事务）。</summary>
    [JSInvokable]
    public void QuickOne(string key) => G.QuickOne(key);

    /// <summary>卡缘按下：能接管长按时返回令牌，否则 0。</summary>
    [JSInvokable]
    public int QuickHoldBegin(string key) => G.QuickHoldBegin(key);

    /// <summary>长按到点转 1 份；false＝本次长按到此为止。</summary>
    [JSInvokable]
    public bool QuickHoldStep(int token, int seq) => G.QuickHoldStep(token, seq);

    [JSInvokable]
    public void QuickHoldEnd(int token) => G.QuickHoldEnd(token);

    /// <summary>整备来源卡的拖拽键「gear:{实例号}」与七槽落点键「gearslot:{槽}」（B33）。</summary>
    public const string GearSrcKey = "gear:";
    public const string GearSlotKey = "gearslot:";

    private static int? GearDrag(string sourceKey) =>
        sourceKey.StartsWith(GearSrcKey) && int.TryParse(sourceKey.Substring(GearSrcKey.Length), out var id) ? id : null;

    private static string Result(bool ok, string reason) => JsonConvert.SerializeObject(new { ok, reason });
}
