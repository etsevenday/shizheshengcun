using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    public sealed partial class GameEngine
    {
        /// <summary>
        /// B69b（S05 D38、S04 文首 D38、S14 D38-01／D38-02、02 Q1084 A）：推进结束、回到普通场景时，最近一次成功结算的采集／搜集／取水或清理
        /// 是否保留原对象（界面据此重新选中这张资源卡或这块地的「清理」，按钮照常可点、不自动开下一轮）。读完即清（只用一次）。
        /// 不保留（返回 null）：没有成功结算；主角死亡、进入战斗、对白输入锁、主／子行动未结束（含自动暂停、暂存工作）；已不在结算时的地点或区域；
        /// 资源卡已不在当前场景或已耗尽（卡面灰显），清理次数用尽；取水所用容器已装满（D38-02「上次水瓶已装满」）。
        /// </summary>
        public SettledWork? TakeSettleRetain(GameState s)
        {
            var w = s.LastSettled;
            s.LastSettled = null;
            if (w == null) return null;
            if (s.Progress.Dead || s.Battle != null || DialogueLocked(s)) return null;
            if (s.Sub != null || s.MainWorks().Any()) return null;
            if (s.Ground != w.Ground) return null;
            if (w.Type == ActionType.Clear)
                return w.TargetId == s.CurrentLocation && ClearChargesAt(s, w.TargetId).charges > 0 ? w : null;
            if (w.Type != ActionType.Gather) return null;
            var r = ResourceCardsHere(s).FirstOrDefault(x => x.NodeId == w.TargetId);
            if (r == null || ResourceCardStock(s, r).Empty) return null;
            if (w.ContainerId is int cid && FindItem(s, cid) is ItemInstance c && IsWaterContainer(c)
                && WaterIntakeMl(s, c, BulkWaterOf(r), null, out var why) == 0 && why == DrawWaterCopy.Full) return null;
            return w;
        }
    }
}
