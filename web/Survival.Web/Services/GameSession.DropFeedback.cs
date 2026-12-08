using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B64b1 拖放动作反馈的网页壳部分：
/// ① 02 Q1069 A——拖影只写短动作，原落点整句在右栏悬停预估原样显示（<see cref="DragHoverLabel"/>）；
/// ② S11 D5、S14 D5-01／D5-02——空槽用途短句只在槽所在层可操作时出（<see cref="SlotHintLayer"/>，槽本身能否接收在内核 *HintOpen）；
/// ③ S07 D17、S14 D17-01／D17-02——普通拖拽移动成功后焦点落到本次实际落地的物品卡（<see cref="DropFocusPending"/>）。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>拖动中指针所在合法落点的原整句（如「投放1木材，燃料+60分钟」）；没有为 null。右栏在悬停预测之后、悬停查看之前显示。</summary>
    public string? DragHoverLabel { get; private set; }

    public void SetDragHoverLabel(string? label)
    {
        if (DragHoverLabel == label) return;
        DragHoverLabel = label;
        Notify();
    }

    /// <summary>
    /// S11 D5「被上层遮罩的槽不出现可投指引」：槽所在层是当前可操作的最高层（top 由所在面板给，如火堆加工菜单的 <see cref="FireMenuTop"/>），
    /// 且没有中央进度遮罩、对白、游戏菜单、拖放数量框或主城鸟瞰浏览盖着。
    /// </summary>
    public bool SlotHintLayer(bool top) =>
        State != null && top && !ProgressLock && !DialogueLocked && !MenuOpen && PendingDrop == null && PendingChoice == null && PendingUseFor == null && !CityBrowsing;

    /// <summary>S07 D17：普通拖拽移动成功后要给焦点的那张实际落地卡（CSS 选择器）；GameScreen 渲染后读一次即清。</summary>
    public string? DropFocusPending { get; set; }

    /// <summary>S07 D17「目标区域……不可见时，依原安全返回回来源区有效控件」：落地卡找不到或不可见时改给来源区仍在的原卡；来源已空为 null（焦点不动）。</summary>
    public string? DropFocusFallback { get; set; }

    /// <summary>主界面某区里某张物品卡（卡片键见 <see cref="GameEngine.CardKey"/>）。</summary>
    public static string ShelfCardKeySelector(string zone, string cardKey) => $"[data-drop=\"zone:{zone}\"] [data-card=\"{cardKey}\"]";

    /// <summary>
    /// 在执行普通移动（拾取、放下、合堆）或同区调整位置前记下：落点区与落地卡、来源区与原卡。只给 S07 D17 的普通拖拽移动；
    /// 投料、取出、装水等（D17「加工投料在动作完成后的界面仍回来源区可继续操作处」）不在此列，返回 null 沿原焦点。
    /// </summary>
    private (string target, string srcZone, string srcKey)? DropFocusPlan(DropIntent intent, InstantRequest r)
    {
        if (intent.Verb == DropVerb.Reorder && r.Kind == InstantKind.Reorder && !string.IsNullOrEmpty(r.CardKey))
            return (ShelfCardKeySelector(r.Zone, r.CardKey), r.Zone, r.CardKey);
        if (intent.Verb != DropVerb.Transfer || r.Kind is not (InstantKind.Pickup or InstantKind.Drop)) return null;
        if (E.FindItem(S, r.InstanceId) is not { } head) return null;
        var zone = r.Kind == InstantKind.Pickup ? ItemInstance.Carried : S.Ground;
        // 拆一份、合堆：落地后按目标区同物品（同卡侧）的那张卡；独立件（工具、锅、水瓶）按同一实例
        var landed = head.Clone();
        landed.Owner = zone;
        return (ShelfCardKeySelector(zone, E.CardKey(landed)), head.Owner, E.CardKey(head));
    }

    /// <summary>
    /// 普通移动成功后排焦点（S07 D17）：更高输入层已接管（对白、中央进度、游戏菜单、数量框）时不排——「本次拖拽不得抢回焦点」；
    /// 原卡还在来源区就作为找不到落地卡时的回退。
    /// </summary>
    private void QueueDropFocus((string target, string srcZone, string srcKey)? plan, ActionResult res)
    {
        if (plan is not { } p || !res.Ok || res.Duplicate) return;
        if (DialogueLocked || ProgressLock || MenuOpen || PendingDrop != null || PendingChoice != null || PendingUseFor != null) return;
        DropFocusPending = p.target;
        var srcLeft = S.Items.Any(i => i.Owner == p.srcZone && E.CardKey(i) == p.srcKey);
        DropFocusFallback = srcLeft ? ShelfCardKeySelector(p.srcZone, p.srcKey) : null;
        Notify();   // 让 GameScreen 这一轮渲染后取走
    }
}
