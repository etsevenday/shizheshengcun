using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>B64b2（S07 D14）：一次拖放打开的「选择操作」层——绑定的来源、落点、松手时是否按住 Shift、起拖请求号与当时的各项动作（只供显示，提交时重验）。</summary>
public sealed record DropChoiceLayer(string SourceKey, string TargetKey, int Index, bool Shift, string RequestId, IReadOnlyList<DropIntent> Options);

/// <summary>
/// B64b2 多动作选择层的网页壳部分（S07 D14、S14 D14-01／D14-02）：
/// 同一配对有两条及以上可执行动作时，松手在当前最高可交互层打开「选择操作」，每项写原动作名（短动作），同名时另写原落点整句作区分；默认无选中项。
/// 打开、切看、关闭不耗时、不扣物、不改归属；Esc 或「取消」关闭回原来源卡。选一项按当时状态重验这一项（内核 <see cref="GameEngine.ResolveDropChoice"/>），
/// 合法即进入该动作原步骤（数量窗、预览面板、开始行动或即时提交），失效则终止本次、在右栏反馈写原因，不改做另一项。
/// </summary>
public sealed partial class GameSession
{
    public DropChoiceLayer? PendingChoice { get; private set; }

    public void OpenDropChoice(string sourceKey, string targetKey, int index, bool shift, DropIntent choose, string requestId)
    {
        if (State == null || choose.Verb != DropVerb.Choose || choose.Choices.Count < 2) return;
        PendingChoice = new DropChoiceLayer(sourceKey, targetKey, index, shift, requestId, choose.Choices);
        Notify();
    }

    /// <summary>同名动作才补原落点整句作区分（S07 D14「每项沿原动作名及必要的原区分标签」）。</summary>
    public static string? DropChoiceTag(DropChoiceLayer layer, DropIntent option) =>
        layer.Options.Count(o => o.Short == option.Short) > 1 && option.Label.Length > 0 ? option.Label : null;

    /// <summary>「选择操作」层窗本身的 id：层开着时写进 data-tab-trap（B65a 试玩修复 1，S14 D11—D17「保持原最高输入层」）。</summary>
    public const string DropChoiceBoxId = "drop-choice-box";

    /// <summary>关闭选择层（Esc／「取消」／点遮罩）：什么都不执行；焦点回原来源卡（S07 D14「Esc 关闭回原来源上下文」）。</summary>
    public void CancelDropChoice()
    {
        var p = PendingChoice;
        PendingChoice = null;
        if (p != null && State != null && DropSource.Parse(p.SourceKey) is { } src && E.CardHead(S, src) is { } head
            && (head.Owner == ItemInstance.Carried || head.Owner == S.Ground))
        {
            DropFocusPending = ShelfCardKeySelector(head.Owner, E.CardKey(head));
            DropFocusFallback = null;
        }
        Notify();
    }

    /// <summary>
    /// 选定一项（S07 D14「选择一项后只进入该动作原步骤」）：先关层，再按当时状态只重验这一项；失效（含被改成另一项）整次拒绝并写原因（右栏反馈），
    /// 合法就照松手时的原流程——按住 Shift 或本来就先开数量窗的走数量窗，其余交 <see cref="ExecuteDrop"/>（预览开面板、点火／取水开始行动、即时提交）。
    /// </summary>
    public ActionResult PickDropChoice(string choiceKey)
    {
        var p = PendingChoice;
        PendingChoice = null;
        if (p == null || State == null) { Notify(); return ActionResult.Fail(""); }
        if (CityBrowsing) { Notify(); return CityReadOnlyFail(); }
        var src = DropSource.Parse(p.SourceKey);
        var dst = DropTarget.Parse(p.TargetKey, p.Index);
        if (src == null || dst == null) { Notify(); return ActionResult.Fail(GameEngine.Unsupported); }
        var intent = E.ResolveDropChoice(S, src, dst, choiceKey);
        if (!intent.Ok)
        {
            Notice = intent.Reason;
            Notify();
            return ActionResult.Fail(intent.Reason);
        }
        if ((p.Shift || intent.AskQuantity) && intent.Quantifiable)
        {
            AskDropQuantity(intent, p.RequestId);
            return ActionResult.Success();
        }
        var res = ExecuteDrop(intent, intent.DefaultQuantity > 0 ? intent.DefaultQuantity : 1, p.RequestId);
        if (!res.Ok && !string.IsNullOrEmpty(res.Reason)) Notice = res.Reason;
        Notify();
        return res;
    }
}
