using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B61a2b 水卡撤除（S10 B61a Q1053「可领取、携带和加工的水装在实际容器中，撤除独立的净水、脏水物资卡和这些卡的装倒路径」）：
    /// 游戏内不再产生散落的净水／脏水物资卡（壶倒出、锅水倒出撤下；补给、旧档在办的取水／兑换／救助／净化完成都改发等量水瓶），
    /// 配方、净水台、同伴供料只从容器取水。旧档里已有的水卡在读档时（存档 63→64）就地装成水瓶（00 总则 04：旧档不提问、取保守做法）。
    /// 锅里的水与净水台批格里的水仍按每份 100 毫升的水物品表示（那是容器内部的记法，不是物资卡）。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>散落的水物资卡：水物品不在锅里、不在设施（火堆、净水台批格）里。</summary>
        public bool IsLooseWater(ItemInstance i) => IsWaterItem(i.ItemId) && !i.InContainer && !i.InStation && !i.InFacility;

        /// <summary>开发入口发物：水（B61a2b 起没有水卡）按同总量装成水瓶，其余沿原 CreateItems。件数是测试用，不是玩法数值。</summary>
        private void DebugPlace(GameState s, string itemId, int count, string owner)
        {
            if (IsWaterItem(itemId)) CreateBottles(s, itemId, count, owner);
            else CreateItems(s, itemId, count, owner);
        }

        /// <summary>
        /// 读档迁移（63→64）：每一堆散落水卡在原处（同一 owner：随身、同伴随身、地面、柜里、封存等）按同水种、同总毫升装成水瓶（每瓶 500 毫升，最后一瓶按余量），
        /// 保留奖励来源；被在办行动（主、子、暂存工作、探索待查）预留的那几张，改成该行动对新水瓶的毫升预留（<see cref="WaterHold"/>），完成照扣、取消即释放；
        /// 别的预留（不是在办行动，如配方已删、读档时没迁进设施的旧批）由新水瓶原样继承。
        /// 返回装出的水瓶数。幂等：没有散落水卡时什么都不改。
        /// </summary>
        public int BottleLooseWater(GameState s)
        {
            var made = 0;
            var actions = new[] { s.Main, s.Sub, s.StashedWork, s.ExploreCheckPending }.Where(a => a != null).Select(a => a!).ToList();
            foreach (var w in s.Items.Where(IsLooseWater).ToList())
            {
                s.Items.Remove(w);
                var bottles = CreateBottles(s, w.ItemId, w.Count, w.Owner, w.RewardOrigin);
                made += bottles.Count;
                if (w.ReservedBy is not int by) continue;
                if (actions.FirstOrDefault(a => a.ActionId == by) is not ActionState a)
                {
                    foreach (var b in bottles) b.ReservedBy = by;   // 不是在办行动的预留（如配方已删的旧设施批）：原样保留预留
                    continue;
                }
                a.ReservedItemIds.Remove(w.InstanceId);
                foreach (var b in bottles) a.WaterHolds.Add(new WaterHold { ContainerId = b.InstanceId, Ml = b.LiquidMl });
            }
            return made;
        }
    }
}
