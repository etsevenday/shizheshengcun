using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B65a「用于…」层：绑定的来源卡（与拖放同一来源键）、卡下自用／食饮入口所用的那一份，以及选了「用药 · {姓名}」后正在看预估的那名同行者（null 为清单页）。
/// 只是界面状态，不进存档。
/// </summary>
public sealed record UseForLayer(string SourceKey, int? UseId, string? MedActor);

/// <summary>B65a：给同行者用药预估页的只读视图（S12 Q1117、S14 D12-04）。</summary>
/// <remarks>Overflow：试玩修复 2，沿卡下自用那条「接近上限：…，溢出部分浪费。」（原句原判定，按患者数值；不能开始时无）。</remarks>
public sealed record MedicineOnView(string Title, string Effect, string Note, string? Risk, string Confirm, string? Why, ActionRequest Request, string? Overflow = null);

/// <summary>
/// B65a（S07 D12、Q1071 B、Q1117 B、Q1118 A、Q1072 A）「用于…」的网页壳：卡下操作窗的「用于…」打开选择层，列内核 <see cref="GameEngine.UseForOptions"/> 的候选；
/// 打开、浏览、取消都不执行。选一行先按当时状态重验这一行（<see cref="GameEngine.UseForPick"/>），失效写右栏反馈、不改做别的；合法就走该动作原默认流程：
/// 原卡对卡动作同普通松手（本来先开数量窗的开数量窗，预览开面板，点火／取水开始行动，其余按默认份数即时提交）；喂食喂水打开原食饮盘并选好这名同行者与这一份；
/// 用药在本层换成预估页，确认后才提交。
/// </summary>
public sealed partial class GameSession
{
    public UseForLayer? PendingUseFor { get; private set; }

    private (int ver, string key, List<UseForOption> list) _useForCache = (-1, "", new List<UseForOption>());

    /// <summary>这张卡此刻的「用于…」候选（同一刷新版本内缓存）。鸟瞰浏览中为空（第四行只看）。</summary>
    public List<UseForOption> UseForOptions(string sourceKey, int? useId)
    {
        if (State == null || CityBrowsing || DropSource.Parse(sourceKey) is not { } src) return new List<UseForOption>();
        var key = $"{sourceKey}|{useId}";
        if (_useForCache.ver == Version && _useForCache.key == key) return _useForCache.list;
        var list = E.UseForOptions(S, src, useId);
        _useForCache = (Version, key, list);
        return list;
    }

    /// <summary>点「用于…」：打开选择层（不执行、不耗时）。没有候选时不打开（按钮本来就隐藏）。</summary>
    public void OpenUseFor(string sourceKey, int? useId)
    {
        if (State == null || DialogueLocked || InBattleUi || UseForOptions(sourceKey, useId).Count == 0) return;
        PendingUseFor = new UseForLayer(sourceKey, useId, null);
        Notify();
    }

    /// <summary>
    /// 「取消」、点遮罩或 Esc：什么都不执行，回到原卡下操作窗。试玩修复 3（沿「选择操作」层 <see cref="CancelDropChoice"/>）：焦点回原卡下操作窗的「用于…」按钮；
    /// 操作窗已不在时回来源卡（随身或当前地面的卡；其余来源找不到就不动）。
    /// </summary>
    public void CancelUseFor()
    {
        var p = PendingUseFor;
        PendingUseFor = null;
        if (p != null)
        {
            DropFocusPending = UseForButtonSelector;
            DropFocusFallback = State != null && DropSource.Parse(p.SourceKey) is { } src && E.CardHead(S, src) is { } head
                && (head.Owner == ItemInstance.Carried || head.Owner == S.Ground) ? ShelfCardKeySelector(head.Owner, E.CardKey(head)) : null;
        }
        Notify();
    }

    /// <summary>卡下操作窗里的「用于…」按钮（关层后焦点回它）。</summary>
    public const string UseForButtonSelector = "[data-pt=use-for]";

    /// <summary>「用于…」层窗本身的 id：层开着时写进 data-tab-trap，app.js 把 Tab／Shift+Tab 留在层内循环，没有可聚焦控件时回窗本身（试玩修复 1）。</summary>
    public const string UseForBoxId = "use-for-box";

    /// <summary>
    /// 选一行：先按当时状态只重验这一行；失效终止本次并在右栏反馈写原因（不改做别的目标、不换别人）。合法就进入该动作原默认流程（Q1118 A）。
    /// </summary>
    public ActionResult PickUseFor(string key)
    {
        var p = PendingUseFor;
        if (p == null || State == null) return ActionResult.Fail("");
        if (CityBrowsing) { PendingUseFor = null; Notify(); return CityReadOnlyFail(); }
        var src = DropSource.Parse(p.SourceKey);
        if (src == null) { PendingUseFor = null; Notify(); return ActionResult.Fail(GameEngine.Unsupported); }
        var o = E.UseForPick(S, src, p.UseId, key, out var why);
        if (o == null)
        {
            PendingUseFor = null;
            Notice = why;
            Notify();
            return ActionResult.Fail(why);
        }
        switch (o.Kind)
        {
            case UseForKind.Medicine:
                // 选人打开预估，确认后才实际执行（S07 D12 B65）
                PendingUseFor = p with { MedActor = o.ActorId };
                Notify();
                return ActionResult.Success();
            case UseForKind.Feed:
            {
                PendingUseFor = null;
                // 喂食喂水沿已有流程：打开原食饮盘，同行者与来源已选好（仍在盘里看预计变化、确认后才执行）
                if (p.UseId is int fid && E.FeedEntry(S, fid) is { Blocked: null } fe)
                {
                    OpenFeed(fe, "card-sel");
                    PickFeedTarget(o.ActorId);
                }
                Notify();
                return ActionResult.Success();
            }
            default:
            {
                PendingUseFor = null;
                var intent = o.Intent!;
                var rid = Guid.NewGuid().ToString("N");
                // Q1118 A：同普通松手——本来先开数量窗的（锻炉／陶窑燃料）开数量窗，其余按默认份数（添燃料 1 份、晾制位按缺口）走原执行
                if (intent.AskQuantity && intent.Quantifiable)
                {
                    AskDropQuantity(intent, rid);
                    return ActionResult.Success();
                }
                var res = ExecuteDrop(intent, intent.DefaultQuantity > 0 ? intent.DefaultQuantity : 1, rid);
                if (!res.Ok && !string.IsNullOrEmpty(res.Reason)) Notice = res.Reason;
                Notify();
                return res;
            }
        }
    }

    /// <summary>用药预估页的视图：标题沿清单那一行「用药 · {姓名}」，效果按患者状态与主角医疗等级算，确认文字与不能确认的原因走内核原用药预估与校验。</summary>
    public MedicineOnView? MedicineOnNow()
    {
        if (PendingUseFor is not { MedActor: string actor, UseId: int id } || State == null || E.FindItem(S, id) is not { } it) return null;
        var req = ActionRequest.UseOn(id, actor);
        var cfg = E.Item(it.ItemId);
        var why = Running ? "行动进行中" : E.CanStart(S, req);
        var minutes = E.Config.ItemActions.UseMinutes;
        var note = cfg.Use is { IsMedicine: true } ? $"{minutes}分钟" : $"{minutes}分钟（即时）";   // 沿卡下自用：药品「{效果} · 5分钟」，护理品「{效果} · 5分钟（即时）」
        var confirm = why == null ? Preview(req).ConfirmText ?? "" : UseForCopy.MedLabel(E.ActorDisplayName(S, actor), cfg.Name);
        return new MedicineOnView(UseForCopy.Medicine + UseForCopy.Sep + E.ActorDisplayName(S, actor), E.MedicineOnEffectText(S, id, actor), note,
            E.UseRiskText(cfg), confirm, why, req, Preview(req).OverflowText);
    }

    /// <summary>用药确认：提交前重验（患者、药品、效果门槛），失效留在预估页显示原因、不扣药不耗时；通过后关层，走原 5 分钟用药事务。</summary>
    public async Task<ActionResult> ConfirmMedicineOn()
    {
        if (MedicineOnNow() is not { } v) return ActionResult.Fail("");
        if (v.Why != null) { Notify(); return ActionResult.Fail(v.Why); }
        PendingUseFor = null;
        return await StartAction(v.Request);
    }
}
