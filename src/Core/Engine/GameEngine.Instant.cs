using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>即时操作（不耗时）：拾取、放下、投料、熄火，金属锅的装水、倒出，以及设施内容物的放入与取出（拖拽与容器案 4、6、8；设施与烹饪案第 3 节）。</summary>
    public sealed partial class GameEngine
    {
        /// <summary>执行即时操作。带 requestId 时幂等：重发同一请求直接成功、不再改状态。</summary>
        public ActionResult DoInstant(GameState s, InstantRequest r)
        {
            if (SeenRequest(s, r.RequestId)) return ActionResult.Repeated();
            if (!s.Progress.Dead && DialogueLocked(s)) return ActionResult.Fail(DialogueLockedReason);
            var res = DoInstantOnce(s, r);
            if (res.Ok) RememberRequest(s, r.RequestId);
            return res;
        }

        public static bool SeenRequest(GameState s, string? id) => !string.IsNullOrEmpty(id) && s.RecentRequestIds.Contains(id!);

        public static void RememberRequest(GameState s, string? id)
        {
            if (string.IsNullOrEmpty(id)) return;
            s.RecentRequestIds.Add(id!);
            if (s.RecentRequestIds.Count > 128) s.RecentRequestIds.RemoveRange(0, s.RecentRequestIds.Count - 128);
        }

        /// <summary>
        /// B22f（Q199 选A“可做拾放等合法即时整理，不因这句禁止原整理入口”）：撤出途中（主行动是撤出、没有子行动/战斗/敌踪）允许拾取与放下，
        /// 在当时所在地点地面照常校验五卡与负重；吃喝、用药、休息、接战等仍不行。
        /// </summary>
        public bool ExtractTidyAllowed(GameState s) =>
            s.Main?.Type == ActionType.Extract && s.Sub == null && s.Battle == null;

        private ActionResult DoInstantOnce(GameState s, InstantRequest r)
        {
            if (s.Progress.Dead) return ActionResult.Fail("角色已死亡");
            // B51c2b（S11 §Q871 B）：设施物品卡取出走四类被动设施统一取出门槛（战斗沿该设施原句），不套通用整理的战斗句
            if (r.Kind == InstantKind.FacilityTake) return TakeFacilityItem(s, r.InstanceId, r.Count, r.Zone, r.CardKey);
            // B59a（S11 §Q1029）：拖入晾制位即投料，门槛沿晾制架投料原门槛，任何拒绝都静默（原因为空）
            if (r.Kind == InstantKind.DryingDrop) return LoadDryingByDrop(s, r);
            // B57b（S09 Q935、Q987）：材料卡拖到灰工地卡投料（门槛沿工地投料：完全空闲）
            if (r.Kind == InstantKind.SiteInvest) return InvestSiteByDrop(s, r);
            // B35a2a（S14 Q938 B／Q941 A）：锻炉／陶窑／公共锻炉添加燃料（按钮与拖卡同一事务，门槛完全空闲）
            if (r.Kind == InstantKind.StationFuel) return AddStationFuel(s, r);
            // 战斗与敌踪待选时锁定一切实体操作（v0.5 §16）：装备与弹药走战斗指令
            if (s.Battle != null) return ActionResult.Fail("战斗中不能整理物品；换武器、装填与用药请用战斗指令");
            var here = s.Ground;
            switch (r.Kind)
            {
                case InstantKind.Pickup:
                {
                    if (r.Group) return TransferGroup(s, r, true);   // BM5b2（Q606）：同组自动配批
                    var inst = FindItem(s, r.InstanceId);
                    if (inst != null && IsLocked(s, inst)) return ActionResult.Fail("行动占用：该物品正被当前行动使用");
                    if (IsBusy(s) && !ExtractTidyAllowed(s)) return ActionResult.Fail("行动进行中，不能整理物品");
                    if (inst == null || inst.Owner != here) return ActionResult.Fail("只能拾取当前地点地面的物品");
                    if (IsDeployed(s, inst)) return ActionResult.Fail($"{ItemName(inst.ItemId)}正部署着，先收起再拾取");
                    if (inst.ReservedBy != null) return ActionResult.Fail("该物品已被预留");
                    if (r.Count < 1 || r.Count > inst.Count) return ActionResult.Fail("数量无效");
                    var max = MaxPickup(s, inst);
                    if (r.Count > max)
                        return ActionResult.Fail(PickupBlockedText(s, inst, r.Count) ?? $"最多可取{max}份", max);
                    MoveItems(s, inst, r.Count, ItemInstance.Carried);
                    NoteTransfer(s);   // B13 PRO11
                    UpdateFlags(s);
                    return ActionResult.Success();
                }
                case InstantKind.Drop:
                {
                    if (r.Group) return TransferGroup(s, r, false);   // BM5b2（Q606）：同组自动配批
                    var inst = FindItem(s, r.InstanceId);
                    if (inst != null && IsLocked(s, inst)) return ActionResult.Fail("行动占用：该物品正被当前行动使用");
                    if (IsBusy(s) && !ExtractTidyAllowed(s)) return ActionResult.Fail("行动进行中，不能整理物品");
                    if (inst == null || !inst.IsCarried) return ActionResult.Fail("只能放下随身物品");
                    if (inst.ReservedBy != null) return ActionResult.Fail("该物品已被预留");
                    if (r.Count < 1 || r.Count > inst.Count) return ActionResult.Fail("数量无效");
                    MoveItems(s, inst, r.Count, here);
                    NoteTransfer(s);   // B13 PRO11
                    UpdateFlags(s);
                    return ActionResult.Success();
                }
                case InstantKind.AddFuel:
                {
                    var err = FireMaintenanceBlocked(s);
                    if (err != null) return ActionResult.Fail(err);
                    // B57a（Q981）：投给所选那一座（r.FireId；没给为当前区第一座），失效按真实原因拒绝、不改投另一座
                    var fire = FireAt(s, r.FireId ?? here);
                    if (fire == null) return ActionResult.Fail("这里没有火堆");
                    if (fire.Place != here) return ActionResult.Fail("异地不能操作火堆");
                    var fac = fire.Fac;
                    var room = MaxWoodForFire(fac);
                    if (room <= 0)
                        return ActionResult.Fail(FuelRoomText(fac));
                    if (r.Count < 1) return ActionResult.Fail("数量无效");
                    if (r.Count > room) return ActionResult.Fail($"火堆最多还能放{room}份木材（上限{FuelCapOf(fac)}分钟）", room);
                    List<ItemInstance> source;
                    if (r.InstanceId != 0)
                    {
                        var w = FindItem(s, r.InstanceId);
                        if (w == null || w.ItemId != "wood" || !(w.IsCarried || w.Owner == here) || w.ReservedBy != null)
                            return ActionResult.Fail("只能投入随身或当前地面未预留的木材");
                        source = new List<ItemInstance> { w };
                    }
                    else source = UsableBatches(s, "wood", true);
                    if (source.Sum(i => i.Count) < r.Count)
                        return ActionResult.Fail(source.Count == 0 ? "没有可用的木材" : $"木材不足{r.Count}份");
                    // 每份木材完整提供燃料，先整体校验再一次扣除（拖拽与容器案 7）
                    var left = r.Count;
                    foreach (var w in source)
                    {
                        if (left <= 0) break;
                        var take = Math.Min(left, w.Count);
                        w.Count -= take;
                        if (w.Count <= 0) s.Items.Remove(w);
                        left -= take;
                    }
                    fac.FuelMinutes += r.Count * Config.Fire.BurnMinutesPerWood;
                    // B32f（Q393）：按钮与拖放同一句，只说燃料（不再附 Q377 的煅烧指引）
                    Emit(s, GameEventKind.Info, $"投入{r.Count}木材，火堆燃料{fac.FuelMinutes}分钟。");
                    UpdateFlags(s);
                    return ActionResult.Success();
                }
                case InstantKind.Extinguish:
                {
                    var err = FireMaintenanceBlocked(s);
                    if (err != null) return ActionResult.Fail(err);
                    var fire = FireAt(s, r.FireId ?? here);   // B57a（Q981）：熄所选那一座
                    if (fire != null && fire.Place != here) return ActionResult.Fail("异地不能操作火堆");
                    var fac = fire?.Fac ?? new FacilityState();
                    if (fire == null || !fac.FireLit) return ActionResult.Fail("火堆没有在燃烧");
                    fac.FireLit = false;
                    fac.WentOut = true;
                    Emit(s, GameEventKind.Info, $"已熄灭火堆，剩余燃料{fac.FuelMinutes}分钟保留。");
                    return ActionResult.Success();
                }
                case InstantKind.FillPot:
                    return FillPot(s, r);
                case InstantKind.Decant:
                    return Decant(s, r);
                case InstantKind.PutInFire:
                    return PutInFire(s, r);
                case InstantKind.PutFoodInPot:
                    return PutFoodInPot(s, r);
                case InstantKind.TakeOut:
                    return TakeOut(s, r);
                case InstantKind.Reorder:
                    return Reorder(s, r);
                case InstantKind.LoadCharcoal:
                    return LoadCharcoal(s, r.CharcoalPlan, r.FireId, r.UseCompanions);
                case InstantKind.FillCanteen:
                    return FillCanteen(s, r);
                case InstantKind.PourCanteen:
                    return PourCanteen(s, r);
                case InstantKind.PourWater:
                    return PourWater(s, r);   // B61a2a（Q1109／Q1142）：容器互倒
                case InstantKind.LoadPotRecipe:
                    return LoadPotRecipe(s, r.CardKey, r.TargetInstanceId, r.UseCompanions, r.SupplyKey);
                case InstantKind.StoreCabinet:
                    return StoreInCabinet(s, r);
                case InstantKind.TakeCabinet:
                    return TakeFromCabinet(s, r);
                case InstantKind.MoveToPot:
                    return MoveToPot(s, r);
            }
            return ActionResult.Fail("未知操作");
        }

        /// <summary>按燃料空位最多还能投入的木材份数：floor((上限 − 当前燃料) / 每份分钟)。</summary>
        public int MaxWoodForFire(FacilityState fac) =>
            Math.Max(0, (FuelCapOf(fac) - fac.FuelMinutes) / Config.Fire.BurnMinutesPerWood);

        private string? FireMaintenanceBlocked(GameState s)
        {
            if (s.Sub != null) return "请等待当前补给或维护完成";
            if (s.Main == null) return null;
            if (s.Main.Status != ActionStatus.Paused) return "行动进行中";
            if (s.Main.Type == ActionType.Travel) return "移动途中无法维护火堆";
            return null;
        }

        /// <summary>锅能否被整理：未被行动锁定、角色空闲、锅在随身、当前地面或当前火堆里。</summary>
        private string? PotBlocked(GameState s, ItemInstance? pot)
        {
            if (pot == null || !IsPot(pot)) return "没有这口锅";
            if (IsLocked(s, pot) || PotContents(s, pot.InstanceId).Any(i => i.ReservedBy != null)) return "行动占用：这口锅正被当前行动使用";
            var busy = HolderBlocked(s);
            if (busy != null) return busy;
            var place = PlaceOf(s, pot);
            if (!(place == ItemInstance.Carried || place == s.Ground)) return "只能操作随身、当前地面或当前火堆里的锅";
            return null;
        }

        /// <summary>向锅里最多还能装多少份某种水（容量、同种、负重共同决定）；不能装时给出原因。</summary>
        public int MaxFill(GameState s, ItemInstance water, ItemInstance pot, out string? reason) => MaxFill(s, water, pot, out reason, null);

        /// <summary>同上；available 给出同来源组（BM5b2 Q642）可配批的合计份数，缺省为这一堆。</summary>
        public int MaxFill(GameState s, ItemInstance water, ItemInstance pot, out string? reason, int? available)
        {
            reason = PotBlocked(s, pot);
            if (reason != null) return 0;
            var cfg = PotConfig(pot);
            if (!cfg.Accepts.Contains(water.ItemId)) { reason = $"{ItemName(water.ItemId)}不能装入锅中"; return 0; }
            if (!(water.IsCarried || water.Owner == s.Ground) || water.ReservedBy != null)
            {
                reason = "只能装入随身或当前地面未预留的水";
                return 0;
            }
            var liquid = PotLiquid(s, pot.InstanceId);
            if (liquid != null && liquid != water.ItemId)
            {
                reason = $"混装禁止：锅内已有{ItemName(liquid)}，请先倒出或饮用";
                return 0;
            }
            var space = cfg.CapacityUnits - PotUnits(s, pot.InstanceId);
            if (space <= 0) { reason = $"满锅：锅内已满{cfg.CapacityMl}毫升"; return 0; }
            var max = Math.Min(space, available ?? water.Count);
            if (PlaceOf(s, pot) == ItemInstance.Carried && !water.IsCarried)
            {
                var w = _items[water.ItemId].WeightGrams;
                var room = Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / w;
                if (room <= 0) { reason = $"装入后携带将超过{Config.Carry.HardGrams / 1000}公斤"; return 0; }
                max = Math.Min(max, room);
            }
            return max;
        }

        /// <summary>水卡 → 锅装水区：转移整份到锅内，不耗时（拖拽与容器案 4、6.1）。</summary>
        private ActionResult FillPot(GameState s, InstantRequest r)
        {
            var water = FindItem(s, r.InstanceId);
            var pot = r.TargetInstanceId.HasValue ? FindItem(s, r.TargetInstanceId.Value) : null;
            // BM5b2（Q642／Q606）：同来源组自动配批，组首失效时同组其他合格批次接替；份数按组合计
            List<ItemInstance>? group = null;
            if (r.Group && GroupKeyOf(s, r) is var (gOwner, gItem, gSide))
            {
                ConvertDueSpoilage(s);
                group = GroupStacks(s, gOwner, gItem, gSide);
                water = group.FirstOrDefault();
            }
            if (water == null) return ActionResult.Fail("没有这份水");
            var have = group?.Sum(i => i.Count) ?? water.Count;
            var max = MaxFill(s, water, pot!, out var why, have);
            if (why != null) return ActionResult.Fail(why);
            if (r.Count < 1) return ActionResult.Fail("数量无效");
            if (r.Count > max)
            {
                var capLeft = PotConfig(pot!).CapacityUnits - PotUnits(s, pot!.InstanceId);
                if (r.Count > have) return ActionResult.Fail("数量无效", max);
                return r.Count > capLeft
                    ? ActionResult.Fail($"锅里只剩{capLeft}份空间", max)
                    : ActionResult.Fail($"装入后携带将超过{Config.Carry.HardGrams / 1000}公斤，最多可装{max}份", max);
            }
            var dirtyRestart = BatchProcess(water.ItemId) != null && ProcessOf(s, pot!) is FacilityProcess bp && bp.HeatDoneMinutes > 0;
            foreach (var (src, cnt) in group != null ? PlanGroup(group, r.Count) : new List<(ItemInstance, int)> { (water, r.Count) })
                MoveItems(s, src, cnt, ItemInstance.ContainerOwner(pot!.InstanceId));
            // 同种脏水追加：整批净化重新计时（设施与烹饪案 5.2），净水追加不影响已有食物进度
            if (dirtyRestart)
            {
                ProcessOf(s, pot)!.HeatDoneMinutes = 0;
                Emit(s, GameEventKind.Info, $"{ItemName(pot.ItemId)}追加{ItemName(water.ItemId)}，整锅净化进度清零。");
            }
            SyncFacilities(s);
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>锅内水最多能倒出多少份到目标区域（到随身时受 30 公斤限制）。</summary>
        public int MaxDecant(GameState s, ItemInstance child, string zone, out string? reason)
        {
            reason = null;
            if (!ItemInstance.TryContainerId(child.Owner, out var potId)) { reason = "这份水不在锅里"; return 0; }
            reason = PotBlocked(s, FindItem(s, potId));
            if (reason != null) return 0;
            if (zone != ItemInstance.Carried && zone != s.Ground) { reason = "只能倒到随身或当前地面"; return 0; }
            if (child.ReservedBy != null) { reason = "行动占用：锅内水已被预留"; return 0; }
            var pot = FindItem(s, potId)!;
            var free = PotFreeWaterUnits(s, pot);
            if (free <= 0) { reason = ReservedWaterText(s, pot); return 0; }
            var max = Math.Min(child.Count, free);
            if (zone == ItemInstance.Carried && PlaceOf(s, pot) != ItemInstance.Carried)
            {
                var room = Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / Math.Max(1, UnitGrams(child));
                if (room <= 0) { reason = $"携带后将超过{Config.Carry.HardGrams / 1000}公斤"; return 0; }
                max = Math.Min(max, room);
            }
            // 倒到随身成为独立水卡：按最终根卡数校验（随身锅里倒到随身也一样，S10 联动、Q11）
            if (zone == ItemInstance.Carried)
            {
                var byCards = MaxIntoCarriedByCards(s, child, max);
                if (byCards <= 0) { reason = RootCardsFullText(s); return 0; }
                max = Math.Min(max, byCards);
            }
            return max;
        }

        /// <summary>锅内水子卡 → 随身或当前地面：倒出整份成为对应水卡。</summary>
        private ActionResult Decant(GameState s, InstantRequest r)
        {
            var child = FindItem(s, r.InstanceId);
            if (child == null) return ActionResult.Fail("没有这份水");
            var zone = string.IsNullOrEmpty(r.Zone) ? s.Ground : r.Zone;
            var max = MaxDecant(s, child, zone, out var why);
            if (why != null) return ActionResult.Fail(why);
            if (r.Count < 1 || r.Count > child.Count) return ActionResult.Fail("数量无效", max);
            if (r.Count > max)
                return r.Count > PotFreeWaterUnits(s, child)
                    ? ActionResult.Fail($"只有{max}份未被预留；{ReservedWaterText(s, child)}", max)
                    : zone == ItemInstance.Carried && MaxIntoCarriedByCards(s, child, r.Count) < r.Count
                        ? ActionResult.Fail($"{RootCardsFullText(s)}；最多可倒出{max}份", max)
                        : ActionResult.Fail($"携带后将超过{Config.Carry.HardGrams / 1000}公斤，最多可倒出{max}份", max);
            var pot = ContainerOf(s, child)!;
            var batch = ProcessOf(s, pot);
            var interrupted = batch != null && batch.HeatDoneMinutes > 0 && child.ItemId == Process(batch.RecipeId).InputId;
            MoveItems(s, child, r.Count, zone);
            // 倒出正在净化的水属于明确中断：该锅净化进度清零（设施与烹饪案第 6 节）
            if (interrupted && ProcessOf(s, pot) is FacilityProcess still) still.HeatDoneMinutes = 0;
            SyncFacilities(s);
            UpdateFlags(s);
            return ActionResult.Success();
        }
    }
}
