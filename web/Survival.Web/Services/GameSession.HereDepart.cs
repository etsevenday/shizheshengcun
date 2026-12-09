using Survival.Core.Engine;

namespace Survival.Web.Services;

/// <summary>
/// B69a2（S02 §D4、S14 D4-01…D4-04；02 Q1077 A、Q1242 C、Q1243 A）：当前地点卡方位出发。
/// 点按钮时按此刻真实状态重算原相邻移动的同源预估（内核 CheckHereDeparture）：
/// 有需确认理由（或原确认窗会给「终止本次远征…」）就打开原相邻移动确认窗（与相邻卡「前往 ▸」同一个 travel 浮窗，锚在这枚按钮旁），
/// 关闭／取消留在原地，点「确认移动」走原提交重验；没有需确认理由直接用原移动请求开始这一段。
/// 起点或该边已变（过时请求）什么都不做，不误走、不回执。
/// </summary>
public sealed partial class GameSession
{
    /// <summary>方位按钮的元素 ID（原确认窗锚点）。</summary>
    public static string HereDepartAnchor(string target) => "here-dir-" + target;

    public async Task HereDepart(HereDeparture d)
    {
        if (State == null || Running) return;
        var chk = E.CheckHereDeparture(S, d.From, d.EdgeId);
        if (chk.Stale) { Notify(); return; }
        if (chk.Blocked != null) { Notice = chk.Blocked; Notify(); return; }
        if (chk.NeedsConfirm)
        {
            // 同相邻卡「前往 ▸」：选中这条路线（右栏可看详细预测）并打开原移动确认窗；本身不移动、不扣资源
            Select(new Selection { Kind = SelectionKind.Entrance, Id = d.Target });
            OpenPop("travel", d.Target, HereDepartAnchor(d.Target));
            return;
        }
        // 一次激活一个请求号：同一请求重复到达只生效一次（内核 SeenRequest）
        await StartAction(chk.Request!, Guid.NewGuid().ToString("N"));
    }
}
