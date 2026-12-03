using Survival.Core.Engine;
using Survival.Core.State;

namespace Survival.Web.Services;

/// <summary>
/// B35a2b 同伴补料的界面偏好（S14 Q596“首次无本机偏好默认不勾选，用户主动勾选／取消后作为本机长期UI偏好保存，重开窗口、换配方、读档和重新启动仍沿用，
/// 直到手动取消……所有相关工作区共用此偏好；切换不自动执行”；Q1016 工地、Q794 晾架、Q939 火堆／柴炉四类投料与 Q991 手动放物共用）。
/// 只在玩家点复选框时写入；复选框隐藏不清偏好；存浏览器本地，不进存档，存储不可用时只在本次有效。
/// 各入口只在复选框此刻显示时才按偏好向内核提交授权（<see cref="ActionRequest.UseCompanions"/>、<see cref="InstantRequest.UseCompanions"/>）。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>本机偏好键（值 "1" 为勾选；其余或没有为未勾选）。</summary>
    public const string CompanionSupplyPrefKey = "companionSupply";

    private bool? _companionSupply;

    /// <summary>当前“允许使用同伴的材料”本机长期偏好（首次没有记录为 false）。</summary>
    public bool CompanionSupply
    {
        get
        {
            if (_companionSupply is bool v) return v;
            string? raw = null;
            try { raw = _store.GetPref(CompanionSupplyPrefKey); } catch { /* 本地存储不可用：按未勾选 */ }
            return (_companionSupply = raw == "1").Value;
        }
    }

    /// <summary>玩家点了复选框：写入本机长期偏好（只更新预估与候选，不执行、不转物）。</summary>
    public void SetCompanionSupply(bool on)
    {
        _companionSupply = on;
        try { _store.SetPref(CompanionSupplyPrefKey, on ? "1" : "0"); } catch { /* 本地存储不可用时只在本次有效 */ }
        Notify();
    }
}
