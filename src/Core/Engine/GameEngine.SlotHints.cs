using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>B64b1（S11 D5 逐字）：空槽用途短句。</summary>
    public static class SlotHintCopy
    {
        /// <summary>火堆与折叠柴炉的空加工位。</summary>
        public const string Fire = "拖入可加工物品";
        /// <summary>锅的空食材位。</summary>
        public const string PotFood = "拖入食材";
        /// <summary>晾制架真正空闲的工位。</summary>
        public const string Drying = "拖入可晾制物品";
    }

    /// <summary>
    /// B64b1（S11 D5「在能作为相应合法投料目标且当前层可操作时，在槽内显示一句短用途……随实际条件变化刷新；已占位、已满、未开放、异常或被上层遮罩的槽不出现可投指引」，
    /// S14 D5-01／D5-02）：槽本身此刻能不能接收投料（与该落点的投料门槛同源，不看拖的是哪件物品；物品合不合法仍由拖放时的原规则判，Q1028／Q1029 静默）。
    /// 上层遮罩（中央进度、数量框、菜单等）由网页壳再判。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>空槽指引共用的前置：本局未结束、不在战斗、无对白锁、没有进行中或暂停中的行动（同 <see cref="HolderBlocked"/> 的放入门槛）。</summary>
        private bool SlotHintIdle(GameState s) => !s.Progress.Dead && s.Battle == null && !DialogueLocked(s) && HolderBlocked(s) == null;

        /// <summary>火堆／柴炉 fireKey 的第 slot 个加工位（0 起）此刻是空的、在当前区，可作放入目标。</summary>
        public bool FireSlotHintOpen(GameState s, string fireKey, int slot)
        {
            if (!SlotHintIdle(s) || FireAt(s, fireKey) is not FireRef fr || fr.Place != s.Ground) return false;
            var slots = FireSlots(s, fireKey);
            return slot >= 0 && slot < slots.Count && slots[slot] == null;
        }

        /// <summary>这口锅还有空食材位，且锅本身可操作（随身、当前地面或当前火堆里，未被行动占用；同 <see cref="PotBlocked"/>）。</summary>
        public bool PotFoodHintOpen(GameState s, ItemInstance pot) =>
            SlotHintIdle(s) && PotBlocked(s, pot) == null && PotFood(s, pot.InstanceId).Count < PotConfig(pot).FoodSlots;

        /// <summary>当前区晾制架第 slot 位（0 起）真正空闲（没有任何记录），且晾制架此刻可投（同拖入晾制位的门槛 <see cref="DryingIdleBlocked"/>）。</summary>
        public bool DryingSlotHintOpen(GameState s, int slot) =>
            DryingIdleBlocked(s) == null && slot >= 0 && slot < DryingSlotCount && DryingSlotAt(s, s.Ground, slot) == null;
    }
}
