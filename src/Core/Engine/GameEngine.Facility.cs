using System;
using System.Collections.Generic;
using System.Linq;
using Survival.Core.Config;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// 设施内容物（卡片统一与设施烹饪 v0.4 · 02 案）：营地火堆有 2 个真实加工位，锅与直烤食材放入后归属火堆；
    /// 锅里的水与食材归属该锅。放入、取出不耗时；加工随世界 5 分钟段自动推进，不占角色主行动。
    /// </summary>
    public sealed partial class GameEngine
    {
        public const string FireSuffix = ":fire";

        /// <summary>
        /// 某区（place）火堆的设施 ID：外部区为 &lt;地点&gt;:fire（营地为 camp:fire，旧档不变），安全屋屋内为 &lt;地点&gt;:safehouse:fire
        /// （S09 X2.7“与外部同地点已存在火堆是不同 facilityId”，B17 按 location+zone 生成）。
        /// </summary>
        public static string FireIdOf(string place) =>
            ItemInstance.TrySafehouseFloor(place, out var sid) && ItemInstance.TrySafehouseLocation(sid, out var loc)
                ? loc + SafehouseFireSuffix : place + FireSuffix;

        /// <summary>按地点与区生成火堆设施 ID。</summary>
        public static string FireIdOf(string locationId, string zoneId) => FireIdOf(ZonePlace(locationId, zoneId));

        /// <summary>设施 ID 所在的区（place：外部区为地点 ID）；不是火堆设施 ID 时为 null。</summary>
        public string? FacilityLocation(string facilityId)
        {
            // B57a（Q981）：追加实例 <地点>:fire#n 去掉序号后同首座
            var hash = facilityId.LastIndexOf(FireSeqSep);
            if (hash > 0) facilityId = facilityId.Substring(0, hash);
            if (!facilityId.EndsWith(FireSuffix)) return null;
            var place = facilityId.EndsWith(SafehouseFireSuffix)
                ? ZonePlace(facilityId.Substring(0, facilityId.Length - SafehouseFireSuffix.Length), SafehouseZone)
                : facilityId.Substring(0, facilityId.Length - FireSuffix.Length);
            return TryPlace(place, out _, out _) ? place : null;
        }

        /// <summary>火堆内物品的归属字符串：facility:camp:fire。</summary>
        public static string FireOwner(string place) => ItemInstance.FacilityOwner(FireIdOf(place));

        public ProcessConfig Process(string id) => Config.Processes.First(p => p.Id == id);

        private ProcessConfig? BatchProcess(string liquidId) =>
            Config.Processes.FirstOrDefault(p => p.IsPotBatch && p.InputId == liquidId);

        /// <summary>火堆加工位里一件物品对应的直烤或整批进程（直烤食材 / Q111 煅烧的木材整批）。</summary>
        private ProcessConfig? FireFoodProcess(string itemId) =>
            Config.Processes.FirstOrDefault(p => !p.IsPotBatch && !p.InPot && p.InputId == itemId);

        /// <summary>Q111 火堆煅烧木炭（fire_charcoal，S11/A07 本轮章）：火堆加工位整批被动加工；没配置时为 null。</summary>
        public ProcessConfig? CharcoalProcess => Config.Processes.FirstOrDefault(p => p.IsSlotBatch);

        /// <summary>加工位里的这件物品是不是一批合法的煅烧原料（木材且份数恰为每批投入数）。</summary>
        private bool IsSlotBatchInput(ProcessConfig cfg, ItemInstance it) => cfg.IsSlotBatch && it.ItemId == cfg.InputId && it.Count == cfg.InputCount;

        private ProcessConfig? PotFoodProcess(string itemId) =>
            Config.Processes.FirstOrDefault(p => !p.IsPotBatch && p.InPot && p.InputId == itemId);

        /// <summary>该物品放进火堆加工位能否直烤（白名单内且有对应进程）。</summary>
        public bool CanRoast(string itemId) => Config.Fire.DirectFoodInputIds.Contains(itemId) && FireFoodProcess(itemId) != null;

        /// <summary>该物品放进锅里能否水煮（生块根、生肉水煮，烤肉复煮）。</summary>
        public bool CanBoilInPot(ItemInstance pot, string itemId) => PotConfig(pot).StoredFoodIds.Contains(itemId) && PotFoodProcess(itemId) != null;

        /// <summary>该物品能否从外部放进锅：可加工的食材，或只存放的食物（v1.0 Q2：水煮肉放回锅里只存放、不再加工）。</summary>
        public bool CanStoreInPot(ItemInstance pot, string itemId) =>
            CanBoilInPot(pot, itemId) || (PotConfig(pot).StoreOnlyFoodIds.Contains(itemId) && PotConfig(pot).StoredFoodIds.Contains(itemId));

        // ───────────────────────── 查询 ─────────────────────────

        /// <summary>火堆加工位（按位次），空位为 null。</summary>
        public List<ItemInstance?> FireSlots(GameState s, string locationId)
        {
            var list = new List<ItemInstance?>();
            // B57a（Q981）：键为区 place（该区第一座）或火堆设施 ID（只这一座）
            var f = FireAt(s, locationId);
            if (f == null) return list;
            var fac = f.Fac;
            var owner = f.Owner;
            for (var k = 0; k < Config.Fire.ProcessingSlots; k++)
            {
                var id = k < fac.ProcessingSlots.Count ? fac.ProcessingSlots[k] : null;
                var it = id.HasValue ? FindItem(s, id.Value) : null;
                list.Add(it != null && it.Owner == owner ? it : null);
            }
            return list;
        }

        /// <summary>火堆里的真实内容（锅、直烤食材及其成品），按加工位次序。</summary>
        public List<ItemInstance> FireContents(GameState s, string locationId) =>
            FireSlots(s, locationId).Where(x => x != null).Select(x => x!).ToList();

        public int FireFreeSlots(GameState s, string locationId) => FireSlots(s, locationId).Count(x => x == null);

        /// <summary>火堆里的锅（最多一口）。</summary>
        public ItemInstance? FirePot(GameState s, string locationId) =>
            HasFireAt(s, locationId) ? FireContents(s, locationId).FirstOrDefault(IsPot) : null;

        /// <summary>锅所在火堆的地点；锅不在火堆里为 null。</summary>
        public string? PotFireLocation(ItemInstance pot) =>
            ItemInstance.TryFacilityId(pot.Owner, out var fid) ? FacilityLocation(fid) : null;

        /// <summary>B57a（Q981）：锅所在的那一座火堆的设施 ID；锅不在火堆里为 null。</summary>
        public static string? PotFireKey(ItemInstance pot) =>
            ItemInstance.TryFacilityId(pot.Owner, out var fid) ? fid : null;

        /// <summary>某物品所属的锅（锅里的水与食材）；不在锅里为 null。</summary>
        public ItemInstance? ContainerOf(GameState s, ItemInstance i) =>
            ItemInstance.TryContainerId(i.Owner, out var potId) ? FindItem(s, potId) : null;

        /// <summary>火堆本段能否加热：燃烧且燃料至少够一段（设施与烹饪案第 7 节）。</summary>
        public bool FireHot(GameState s, string locationId)
        {
            var f = FireAt(s, locationId)?.Fac;
            return f != null && f.FireLit && f.FuelMinutes >= Tick;
        }

        /// <summary>全部火堆（含同区多座，B57a）上的加工进程。</summary>
        public IEnumerable<FacilityProcess> AllProcesses(GameState s) => AllFires(s).SelectMany(x => x.Fac.Processes);

        /// <summary>以这件物品为目标的加工记录。</summary>
        public FacilityProcess? ProcessOf(GameState s, ItemInstance target) =>
            AllProcesses(s).FirstOrDefault(p => p.TargetInstanceId == target.InstanceId || (p.InputInstanceIds?.Contains(target.InstanceId) ?? false));

        /// <summary>为水煮预留的净水（毫升）。</summary>
        public int PotReservedMl(GameState s, int potId) =>
            AllProcesses(s).Where(p => p.PotInstanceId == potId && p.TargetInstanceId != potId).Sum(p => p.ReservedWaterMl);

        /// <summary>锅里没被水煮预留、可以饮用或倒出的水份数。参数可以是锅，也可以是锅里的水。</summary>
        public int PotFreeWaterUnits(GameState s, ItemInstance potOrWater)
        {
            var pot = IsPot(potOrWater) ? potOrWater : ContainerOf(s, potOrWater);
            if (pot == null) return potOrWater.Count;
            var unit = PotConfig(pot).UnitMl;
            return Math.Max(0, PotUnits(s, pot.InstanceId) - (PotReservedMl(s, pot.InstanceId) + unit - 1) / unit);
        }

        /// <summary>“500毫升供生块根#21加工，先取出该食材以停止加工”。</summary>
        public string ReservedWaterText(GameState s, ItemInstance potOrWater)
        {
            var pot = IsPot(potOrWater) ? potOrWater : ContainerOf(s, potOrWater);
            var rec = pot == null ? null : AllProcesses(s).Where(p => p.PotInstanceId == pot.InstanceId && p.ReservedWaterMl > 0)
                .OrderByDescending(p => FindItem(s, p.TargetInstanceId)?.PlacedOrder ?? 0).FirstOrDefault();
            if (rec == null) return "这份水已被加工预留";
            var t = FindItem(s, rec.TargetInstanceId);
            return $"{rec.ReservedWaterMl}毫升供{(t == null ? "食材" : ItemName(t.ItemId))}加工，先取出该食材以停止加工";
        }

        /// <summary>“金属锅#7（净水100%·1000/1000毫升，食材1/2）”。</summary>
        public string PotDesc(GameState s, ItemInstance pot) =>
            $"{ItemName(pot.ItemId)}（{PotLabel(s, pot)}，食材{PotFood(s, pot.InstanceId).Count}/{PotConfig(pot).FoodSlots}）";

        /// <summary>“临时营地／火堆／金属锅#7”：设施与锅里的物品写清所在，不只写“当前地面”。</summary>
        public string WherePath(GameState s, ItemInstance i)
        {
            if (i.IsCarried) return "随身";
            if (ItemInstance.TryEquip(i.Owner, out _, out var slot)) return $"穿戴·{EquipSlots.Name(slot)}";
            if (ItemInstance.TryContainerId(i.Owner, out _))
            {
                var pot = ContainerOf(s, i);
                return pot == null ? "锅里" : $"{WherePath(s, pot)}／{ItemName(pot.ItemId)}";
            }
            if (ItemInstance.TryFacilityId(i.Owner, out var fid))
            {
                var loc = FacilityLocation(fid);
                return loc == null ? "设施里" : $"{ZoneName(s, loc)}／火堆";
            }
            if (ItemInstance.TryDrying(i.Owner, out var dplace, out var dslot)) return $"{ZoneName(s, dplace)}／晾制架工位{dslot + 1}";
            // B51c2a1（S11 Q872 选 B）：陶窑／净水台批内原料；Q1007 暂用 A「{区域}／{设施名}」，不带批次序号
            if (ItemInstance.TryStation(i.Owner, out var splace, out var sbid)) return $"{ZoneName(s, splace)}／{StationName(StationBatchAt(s, splace, sbid)?.StationId ?? "")}";
            return IsGroundOwner(i.Owner) ? $"{ZoneName(s, i.Owner)}地面" : i.Owner;
        }

        /// <summary>
        /// 设施与锅里物品的加工状态文字：缺水，未加工 / 等待水净化 / 待净水500毫升 / 水煮中 受热10/30分钟 / 火堆未燃烧 · 暂停……
        /// </summary>
        public string ContentStatus(GameState s, ItemInstance inst)
        {
            var p = ProcessOf(s, inst);
            string Heat(string verb, string loc) => p == null ? "" : (FireHot(s, loc)
                ? $"{verb}中 受热{p.HeatDoneMinutes}/{p.RequiredHeatMinutes}分钟"
                : $"火堆未燃烧 · {verb}暂停 {p.HeatDoneMinutes}/{p.RequiredHeatMinutes}分钟");   // B58（Q1039 选 B）：撤「 · 受热保护中」标记

            if (IsPot(inst))
            {
                var liquid = PotLiquid(s, inst.InstanceId);
                var loc = PotFireKey(inst);
                if (liquid == null) return loc == null ? "空锅" : "锅里没有水";
                var bp = BatchProcess(liquid);
                if (bp == null) return $"{ItemName(liquid)}{PotUnits(s, inst.InstanceId) * PotConfig(inst).UnitMl}毫升";
                if (loc == null) return $"{ItemName(liquid)}：放进燃烧的火堆后自动{bp.Name}";
                return Heat(bp.Name, loc);
            }
            if (inst.InFacility)
            {
                var loc = FireKeyOf(s, inst) ?? PlaceOf(s, inst);
                if (IsSpoiled(s, inst)) return "已腐败，不再加工";
                var rp = FireFoodProcess(inst.ItemId);
                if (rp == null) return "已完成，留在加工位";
                return Heat(rp.Name, loc);
            }
            if (inst.InContainer && !IsLiquid(inst))
            {
                var pot = ContainerOf(s, inst);
                if (pot == null) return "";
                // B16 复合锅食谱：主食材写食谱进度，辅料写“辅料（不占食材位）”
                if (p != null && Process(p.RecipeId).IsPotRecipe) return PotRecipeStatus(s, inst, p);
                if (IsPotAux(s, inst)) return "锅食谱辅料（不占食材位）";
                if (IsSpoiled(s, inst)) return "已腐败，不再加工";
                var fp = PotFoodProcess(inst.ItemId);
                if (fp == null)
                {
                    if (PotConfig(pot).StoreOnlyFoodIds.Contains(inst.ItemId)) return "只存放，不再加工";
                    // B16 试玩修复 M351：只有锅内加工/锅食谱的成品才写“做好”；生谷物等（锅食谱作废后留下的）写只存放
                    if (PotRecipeProcesses.Any(x => x.OutputId == inst.ItemId)) return "已做好，留在锅里";
                    if (Config.Processes.Any(x => x.InPot && !x.IsPotBatch && !x.IsPotRecipe && x.OutputId == inst.ItemId)) return "已煮熟，留在锅里";
                    return "未加工，只存放（锅食谱要先取出再投料）";
                }
                var liquid = PotLiquid(s, pot.InstanceId);
                if (liquid == null) return "缺水，未加工";
                var loc = PotFireKey(pot);
                if (loc == null) return "锅不在火堆上，未加工";
                if (fp.RequiredLiquid != null && liquid != fp.RequiredLiquid)
                    return BatchProcess(liquid) != null ? "等待水净化" : "缺水，未加工";
                if (p == null || p.ReservedWaterMl < fp.WaterCostMl) return $"待{ItemName(fp.RequiredLiquid ?? liquid)}{fp.WaterCostMl}毫升";
                return Heat(fp.Name, loc);
            }
            return "";
        }

        // 原 ProtectText 写“ · 受热保护中”“ · 受热保护中，已过原保质期，取出即腐败”（Q16、S11 §10）。B58（02 Q1039 选 B；S11「Q1039 取代 Q1022 的新鲜度副标」）：
        // 不再标烹饪保护，新鲜度行只写「新鲜度{n}%」，正在烹饪、等条件或暂停由原工位状态独立表达；确会腐败的取出后果只在取出操作区写（Q1022「取出后腐败」）。

        /// <summary>
        /// 直接食用一份正在火堆/锅里加工的食材的后果（Q23 选 B，S10 X4 食用与锅进程互斥）：终止它自己的加工、作废已受热、解除保护、
        /// 释放它自己的预留水；已耗燃料不退、不再产出成品。不在加工中为 null。设施与锅里的食材都是一份一个实例（MoveOne），
        /// 吃掉即实例消失，SyncFacilities 只移除以它为目标的进程，同锅其他食材与烧水批次不受影响。只读。
        /// </summary>
        public string? UseCookNote(GameState s, ItemInstance inst)
        {
            if (!(inst.InFacility || inst.InContainer) || IsPot(inst) || IsLiquid(inst)) return null;
            var p = ProcessOf(s, inst);
            if (p == null) return null;
            var cfg = Process(p.RecipeId);
            var text = $"{ItemName(inst.ItemId)}的{cfg.Name}随之终止";
            if (p.HeatDoneMinutes > 0) text += $"（已受热{p.HeatDoneMinutes}分钟作废{(p.HeatProtected ? "，烹饪保护解除" : "")}）";
            if (p.ReservedWaterMl > 0) text += $"，释放预留{ItemName(cfg.RequiredLiquid ?? "clean_water")}{p.ReservedWaterMl}毫升";
            return text + "；已耗燃料不退，不再产出成品";
        }

        /// <summary>生块根放进这口锅后会怎样：燃烧时自动水煮 / 先等水净化 / 缺水只存放 / 锅要放进火堆才加工。</summary>
        public string PotFoodHint(GameState s, ItemInstance pot)
        {
            var liquid = PotLiquid(s, pot.InstanceId);
            var fp = Config.Processes.FirstOrDefault(p => p.InPot && !p.IsPotBatch);
            if (liquid == null) return "缺水，只存放不加工";
            if (fp?.RequiredLiquid != null && liquid != fp.RequiredLiquid)
                return BatchProcess(liquid) != null ? "先等水净化再水煮" : "缺水，只存放不加工";
            if (PotFireLocation(pot) == null) return "锅放进燃烧的火堆后才会水煮";
            return $"燃烧时自动水煮，每份预留{ItemName(fp?.RequiredLiquid ?? liquid)}{fp?.WaterCostMl ?? 0}毫升";
        }

        // ───────────────────────── 一致性 ─────────────────────────

        /// <summary>全部火堆：加工位对齐真实归属，进程记录按目标增删，按放入顺序为水煮分配净水。</summary>
        public void SyncFacilities(GameState s)
        {
            foreach (var f in AllFires(s).ToList()) SyncFacility(s, f.Id);
            // B59b（§Q1036）：进程移除（取出、取下整锅、锅食谱作废等）后不再受烹饪保护的冻结原料，在这一刻按 C＋R 恢复计时
            ReleaseCookFreeze(s);
        }

        /// <summary>
        /// 加工位与真实归属对齐；进程记录按当前内容增删（删除即清零受热、释放水预留，设施与烹饪案第 6 节）；
        /// 水煮按放入顺序、平手按实例 ID 逐份预留净水，前一份分不到时后面的也等待（5.2）。
        /// </summary>
        private void SyncFacility(GameState s, string loc)
        {
            // B57a（Q981）：loc 为火堆键（设施 ID 或区 place），只对齐这一座
            var fr = FireAt(s, loc);
            if (fr == null) return;
            loc = fr.Id;
            var fac = fr.Fac;
            var owner = fr.Owner;
            while (fac.ProcessingSlots.Count < Config.Fire.ProcessingSlots) fac.ProcessingSlots.Add(null);

            var contents = s.Items.Where(i => i.Owner == owner)
                .OrderBy(i => i.PlacedOrder ?? int.MaxValue).ThenBy(i => i.InstanceId).ToList();
            var ids = new HashSet<int>(contents.Select(i => i.InstanceId));
            for (var k = 0; k < fac.ProcessingSlots.Count; k++)
                if (fac.ProcessingSlots[k] is int id && (!ids.Contains(id) || fac.ProcessingSlots.IndexOf(id) != k))
                    fac.ProcessingSlots[k] = null;
            foreach (var c in contents)
            {
                if (fac.ProcessingSlots.Contains(c.InstanceId)) continue;
                var free = fac.ProcessingSlots.IndexOf(null);
                if (free < 0) fac.ProcessingSlots.Add(c.InstanceId);
                else fac.ProcessingSlots[free] = c.InstanceId;
            }

            var desired = new List<(ProcessConfig cfg, int target, int? pot)>();
            // B16 复合锅食谱：显式投料建立，仍成立的保留（其主食材不再各自另起烤/煮进程）；不成立的作废、辅料退回地面
            var recipeInputs = new HashSet<int>();
            foreach (var rp in fac.Processes.Where(p => Process(p.RecipeId).IsPotRecipe).ToList())
            {
                if (PotRecipeIntact(s, loc, rp))
                {
                    desired.Add((Process(rp.RecipeId), rp.TargetInstanceId, rp.PotInstanceId));
                    foreach (var id in rp.InputInstanceIds!) recipeInputs.Add(id);
                }
                else
                {
                    fac.Processes.Remove(rp);
                    AbandonPotRecipe(s, loc, rp);
                }
            }
            foreach (var c in contents)
            {
                if (IsPot(c))
                {
                    var liquid = PotLiquid(s, c.InstanceId);
                    var bp = liquid == null ? null : BatchProcess(liquid);
                    if (bp != null) desired.Add((bp, c.InstanceId, c.InstanceId));
                    foreach (var f in PotFood(s, c.InstanceId))
                    {
                        if (recipeInputs.Contains(f.InstanceId)) continue;
                        var fp = PotFoodProcess(f.ItemId);
                        if (fp != null) desired.Add((fp, f.InstanceId, c.InstanceId));
                    }
                }
                else
                {
                    var rp = FireFoodProcess(c.ItemId);
                    if (rp != null && (!rp.IsSlotBatch || IsSlotBatchInput(rp, c))) desired.Add((rp, c.InstanceId, null));
                }
            }
            fac.Processes.RemoveAll(p => !desired.Any(d => d.cfg.Id == p.RecipeId && d.target == p.TargetInstanceId && d.pot == p.PotInstanceId));
            foreach (var d in desired)
            {
                if (fac.Processes.Any(p => p.RecipeId == d.cfg.Id && p.TargetInstanceId == d.target)) continue;
                fac.Processes.Add(new FacilityProcess
                {
                    ProcessId = $"{d.cfg.Id}#{s.NextProcessSeq++}",
                    RecipeId = d.cfg.Id,
                    TargetInstanceId = d.target,
                    PotInstanceId = d.pot,
                    RequiredHeatMinutes = d.cfg.HeatMinutes,
                    Status = ProcessStatus.Waiting,
                    LastWorldMinute = s.GameMinute,
                    // Q60：投料/启用进程的角色（现在只有主角能操作设施）；旧档已有的进程不在这里新建，保持无发起者
                    InitiatorActorId = GameState.PlayerId,
                });
            }

            foreach (var pot in contents.Where(IsPot))
            {
                var liquid = PotLiquid(s, pot.InstanceId);
                var recs = fac.Processes.Where(p => p.PotInstanceId == pot.InstanceId && p.TargetInstanceId != pot.InstanceId
                                                    && Process(p.RecipeId).WaterCostMl > 0).ToList();
                foreach (var r in recs)
                {
                    var t = FindItem(s, r.TargetInstanceId);
                    var spoiled = t == null || IsSpoiled(s, t) || (r.InputInstanceIds?.Any(id => FindItem(s, id) is ItemInstance x && IsSpoiled(s, x)) ?? false);
                    if (spoiled || liquid != Process(r.RecipeId).RequiredLiquid) r.ReservedWaterMl = 0;
                }
                var free = PotUnits(s, pot.InstanceId) * PotConfig(pot).UnitMl - recs.Sum(r => r.ReservedWaterMl);
                var order = recs.Where(r => r.ReservedWaterMl == 0)
                    .Select(r => (r, t: FindItem(s, r.TargetInstanceId)))
                    .Where(x => x.t != null && !IsSpoiled(s, x.t) && !(x.r.InputInstanceIds?.Any(id => FindItem(s, id) is ItemInstance y && IsSpoiled(s, y)) ?? false))
                    .OrderBy(x => x.t!.PlacedOrder ?? int.MaxValue).ThenBy(x => x.t!.InstanceId);
                foreach (var (r, _) in order)
                {
                    var pc = Process(r.RecipeId);
                    if (liquid != pc.RequiredLiquid || free < pc.WaterCostMl) break;
                    r.ReservedWaterMl = pc.WaterCostMl;
                    free -= pc.WaterCostMl;
                }
            }
        }

        // ───────────────────────── 即时操作：放入与取出 ─────────────────────────

        /// <summary>设施与锅的放入、取出受角色忙碌约束：执行中只能浏览排序，暂停中只允许补给与火堆维护（02 案第 3 节）。</summary>
        private string? HolderBlocked(GameState s)
        {
            if (s.Sub != null || (s.Main != null && s.Main.Status == ActionStatus.Running)) return "行动进行中，不能整理物品";
            if (s.Main != null) return LockedMainPaused(s) ? LockedPausedBusy : "行动暂停中，放入或取出设施里的物品要先结束或取消行动";   // B41c2（Q526）
            return null;
        }

        /// <summary>
        /// Q377（逐字稿 §1.5）：煅烧指引，原料与份数沿当前煅烧配方。B45（逐字稿 Q546「内核通用煅烧引导」）起入口改为中央加工菜单：
        /// 「要煅烧木炭，请点击火堆或柴炉卡，在加工菜单的空加工位点「煅烧木炭」（每批{原料名}×{原料数}）。」
        /// B32f（Q393）起加燃料的落点预览、成功日志与容量拒绝不再附这句；只留在把木材当加工位物品放进火堆（PutInFire 内核兜底）的拒绝原因里。
        /// </summary>
        public string CharcoalSlotGuide(ProcessConfig cp) => $"要煅烧木炭，请点击火堆或柴炉卡，在加工菜单的空加工位点「煅烧木炭」（每批{ItemName(cp.InputId)}×{cp.InputCount}）。";

        /// <summary>Q377／Q556：木材作为加工位物品放入时的拒绝前句（没有煅烧配方时只有这一句）。</summary>
        public const string WoodIsFuelNote = "拖木材到火堆卡是添加燃料。";

        /// <summary>Q377：木材不能作为加工位物品放进火堆时的说明「拖木材到火堆卡是添加燃料。」＋煅烧指引（不用于加燃料提示，Q393）。</summary>
        public string CharcoalFuelDragNote(ProcessConfig cp) => WoodIsFuelNote + CharcoalSlotGuide(cp);

        /// <summary>B45（逐字稿 Q557）：明确的加工位已被占用（序号从 1 起）。</summary>
        public static string SlotTakenText(int slotNo) => $"加工位{slotNo}已被占用，请重新选择。";

        /// <summary>B45（逐字稿 Q545）：通用来源数量不合法。</summary>
        public static string QtyRangeText(int max) => $"请输入 1 到 {max} 之间的整数。";

        /// <summary>燃料空余容量不足一份木材时的原阻断句（拖入与「投入木材」共用）。</summary>
        public string FuelRoomText(FacilityState fac) => $"至少需要{Config.Fire.BurnMinutesPerWood}分钟空余容量（燃料上限{FuelCapOf(fac)}分钟）";

        /// <summary>
        /// B59a（S11／S07／S09／S10／S14「2026-11-19 B51c2a2原批Q1028—Q1030」§Q1028）：火堆加工位已满、锅的食材槽已满、锅食谱因锅内已有食材而不可投料这三处
        /// 撤掉重复原因句（容量与内容清单、「请先取出」分句），由真实槽位、物品和按钮可用性表达；内核拒绝原因用空串，界面不显示，拖放静默。
        /// </summary>
        public const string SlotQuietReason = "";

        /// <summary>原「火堆加工位已满（{n}/{n}：{物名}），请先取出」；B59a（§Q1028）起为 <see cref="SlotQuietReason"/>。</summary>
        private static string FireFullText(GameState s, string loc) => SlotQuietReason;

        /// <summary>
        /// 最多还能放进当前火堆几份（锅只能 1）；不能放时给出原因，不偷偷改投别处。
        /// B45（S14 Q557）：slot 给出明确加工位（0 起）时只看这一位——被占用即「加工位{序号}已被占用，请重新选择。」（另一位空也不改投），
        /// 可放时最多 1 份／1 口锅；其他原资格阻断仍按原顺序在前。slot 为 null 是整张火堆卡的原规则（全部空位、自动第一空位）。
        /// </summary>
        public int MaxPutInFire(GameState s, ItemInstance inst, out string? reason, int? slot = null, string? fireKey = null) => MaxPutInFireCore(s, inst, out reason, slot, out _, fireKey);

        /// <summary>
        /// B35a2b（S14 Q939 C、Q991 A）：同上，companions 为玩家已勾选“允许使用同伴的材料”——合格同伴随身的合法食材／整锅也可作本次来源
        /// （只认同地点同行存活同伴的随身根卡，不取穿戴、借用、预留、锁定、腐败；本人也有同种时仍可明确选同伴那件）。
        /// </summary>
        public int MaxPutInFire(GameState s, ItemInstance inst, out string? reason, int? slot, string? fireKey, bool companions) => MaxPutInFireCore(s, inst, out reason, slot, out _, fireKey, companions);

        /// <summary>B35a2b（Q991）：这份来源是不是已授权的合格同伴随身物（手动放物）。</summary>
        private bool CompanionSource(GameState s, ItemInstance inst, bool companions) =>
            companions && IsCompanionSupplyOwner(s, inst.Owner, out _) && CompanionItemUsable(s, inst);

        /// <summary>
        /// 同 <see cref="MaxPutInFire"/>；quiet 为真表示这条拒绝在拖放上静默（B59a，S11 §Q1028「拖到满位、不接受该物的槽……不高亮、不转移、不追加提示」）：
        /// 加工位已满、明确位被占、火堆已有锅（满位），以及液体、木材、腐败物、不可加工物（这个槽不接受该物）。忙碌、异地、预留、占用、已腐败未转换仍按原句提示。
        /// </summary>
        private int MaxPutInFireCore(GameState s, ItemInstance inst, out string? reason, int? slot, out bool quiet, string? fireKey = null, bool companions = false)
        {
            quiet = false;
            var here = s.Ground;
            reason = HolderBlocked(s);
            if (reason != null) return 0;
            // B57a（Q981）：fireKey 指定同区某一座；没给时为当前区第一座（旧调用）。所选这一座不在就按真实原因拒绝，不改投另一座
            var fire = FireAt(s, fireKey ?? here);
            if (fire == null) { reason = "这里没有火堆"; return 0; }
            if (fire.Place != here) { reason = "异地不能操作火堆"; return 0; }
            var fk = fire.Id;
            var cfg = _items[inst.ItemId];
            if (IsSpoiledMatter(inst)) { reason = SpoiledMatterRejectText; quiet = true; return 0; }   // BM5b2（Q610）
            if (inst.InFacility) { reason = PlaceOf(s, inst) == here ? $"{cfg.Name}已经在火堆里" : "异地不能操作火堆"; return 0; }
            if (!(inst.IsCarried || inst.Owner == here || CompanionSource(s, inst, companions)))
            {
                reason = inst.InContainer ? $"先把{cfg.Name}从锅里取出来" : "只能放入随身或当前地面的物品";
                return 0;
            }
            if (inst.ReservedBy != null) { reason = "该物品已被预留"; return 0; }
            if (IsLocked(s, inst)) { reason = "行动占用：该物品正被当前行动使用"; return 0; }
            // B61a2b（S10 Q1138 A）：净水片处理中的锅拖到火堆静默拒绝（不挂锅、不开始加热）
            if (IsPurifying(s, inst)) { reason = PurifyCopy.Locked; quiet = true; return 0; }
            var free = FireFreeSlots(s, fk);
            if (slot is int bad && (bad < 0 || bad >= Config.Fire.ProcessingSlots)) { reason = Unsupported; return 0; }
            // B45（Q557）：明确加工位只看这一位是否空闲；整卡入口仍看全部空位
            string? SlotFull() => slot is int k
                ? (FireSlots(s, fk)[k] != null ? SlotTakenText(k + 1) : null)
                : free < 1 ? FireFullText(s, fk) : null;
            if (IsPot(inst))
            {
                var cur = FirePot(s, fk);
                if (cur != null) { reason = $"火堆已有{PotDesc(s, cur)}，最多放{Config.Fire.MaxPots}口锅；请先取下"; quiet = true; return 0; }
                if (SlotFull() is string pf) { reason = pf; quiet = true; return 0; }
                return 1;
            }
            if (IsLiquid(inst)) { reason = $"{cfg.Name}不能直接倒进火堆（不会产生净水，也不会灭火），请拖进锅里"; quiet = true; return 0; }
            // Q111：拖木材到火堆仍是添加燃料；煅烧木炭走中央加工菜单空加工位的显式「煅烧木炭」投料，不把同一拖动默默改成煅烧（指引句 Q377／Q546）
            if (CharcoalProcess is ProcessConfig cp && inst.ItemId == cp.InputId)
            {
                reason = CharcoalFuelDragNote(cp);
                quiet = true;
                return 0;
            }
            // B45（Q556）：没有煅烧配方时只留前句，不编可用煅烧入口
            if (CharcoalProcess == null && inst.ItemId == "wood")
            {
                reason = WoodIsFuelNote;
                quiet = true;
                return 0;
            }
            if (!CanRoast(inst.ItemId))
            {
                reason = cfg.Kind == "food" ? $"{cfg.Name}没有可用的处理配方，放进火堆也不会再加工" : $"{cfg.Name}不能放进火堆加工位";
                quiet = true;
                return 0;
            }
            if (IsSpoiled(s, inst)) { reason = $"{cfg.Name}已腐败，不能再加工"; return 0; }
            if (SlotFull() is string ff) { reason = ff; quiet = true; return 0; }
            return slot.HasValue ? Math.Min(1, inst.Count) : Math.Min(free, inst.Count);
        }

        /// <summary>
        /// 锅或直烤食材 → 当前火堆空加工位；一份食材占一位，不能用堆叠绕过（P402）。
        /// B45（S14 Q557）：r.Slot 给出明确加工位时同一事务重验这一位空闲，只放 1 份／1 口锅并真实落在该位（写进随存档保存的 ProcessingSlots）；
        /// 数量不是 1 整单拒绝（Q545 原句），不改投第一空位。
        /// </summary>
        private ActionResult PutInFire(GameState s, InstantRequest r)
        {
            var inst = FindItem(s, r.InstanceId);
            // BM5b2（Q642／Q606）：同来源组自动配批——组首（最早有效到期）失效时同组其他合格批次接替；份数按组合计
            List<ItemInstance>? group = null;
            if (r.Group && GroupKeyOf(s, r) is var (gOwner, gItem, gSide))
            {
                ConvertDueSpoilage(s);
                group = GroupStacks(s, gOwner, gItem, gSide);
                inst = group.FirstOrDefault();
            }
            if (inst == null) return ActionResult.Fail("物品已不在");
            var max = MaxPutInFire(s, inst, out var why, r.Slot, r.FireId, r.UseCompanions);   // B35a2b（Q991）：一次只从所选来源组取
            if (why != null) return ActionResult.Fail(why);
            var here = s.Ground;
            var fire = FireAt(s, r.FireId ?? here)!;   // B57a（Q981）：已在 MaxPutInFire 校验为当前区实在的这一座
            var have = group?.Sum(i => i.Count) ?? inst.Count;
            if (group != null && !r.Slot.HasValue) max = Math.Min(FireFreeSlots(s, fire.Id), have);
            var n = IsPot(inst) ? 1 : r.Count;
            if (r.Slot.HasValue && r.Count != 1) return ActionResult.Fail(QtyRangeText(max), max);
            if (n < 1) return ActionResult.Fail("数量无效");
            if (n > have) return ActionResult.Fail("数量无效", max);
            if (n > max) return ActionResult.Fail($"火堆只剩{max}个空加工位", max);
            var owner = fire.Owner;
            var name = ItemName(inst.ItemId);
            string text;
            var placed = inst;
            if (IsPot(inst))
            {
                inst.Owner = owner;
                inst.PlacedOrder = s.NextProcessSeq++;
                text = $"把{PotDesc(s, inst)}放进{ZoneName(s, here)}火堆加工位。";
            }
            else
            {
                foreach (var (src, cnt) in group != null ? PlanGroup(group, n) : new List<(ItemInstance, int)> { (inst, n) })
                    for (var k = 0; k < cnt; k++) placed = MoveOne(s, src, owner);
                text = $"把{n}份{name}放进{ZoneName(s, here)}火堆加工位直接烤制。";
            }
            if (r.Slot is int slotK)
            {
                // B45（Q557）：先占住指定位，SyncFacility 只给其余新内容分配第一空位，不会把这一份挪到别位
                var fac = fire.Fac;
                while (fac.ProcessingSlots.Count < Config.Fire.ProcessingSlots) fac.ProcessingSlots.Add(null);
                fac.ProcessingSlots[slotK] = placed.InstanceId;
            }
            SyncFacility(s, fire.Id);
            Emit(s, GameEventKind.Info, text);
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>最多还能放进这口锅几份食材（食材位、白名单与负重共同决定）。</summary>
        public int MaxPutFood(GameState s, ItemInstance food, ItemInstance pot, out string? reason) => MaxPutFood(s, food, pot, out reason, null);

        /// <summary>BM5b2（Q642／Q606）：available 给出这一组（同来源／物品／卡侧）的可用总数时按组算上限（组首判定资格，份数按组合计）。</summary>
        public int MaxPutFood(GameState s, ItemInstance food, ItemInstance pot, out string? reason, int? available) => MaxPutFoodCore(s, food, pot, out reason, available, out _);

        /// <summary>B35a2b（S14 Q939 C、Q991 A）：同上，companions 为已勾选“允许使用同伴的材料”（合格同伴随身的食材也可作本次来源）。</summary>
        public int MaxPutFood(GameState s, ItemInstance food, ItemInstance pot, out string? reason, int? available, bool companions) => MaxPutFoodCore(s, food, pot, out reason, available, out _, companions);

        /// <summary>
        /// 同 <see cref="MaxPutFood"/>；quiet 为真表示拖放静默（B59a，S11 §Q1028）：锅的食材槽已满（原因为 <see cref="SlotQuietReason"/>），
        /// 以及液体、锅、腐败物、不能放进锅的物品（食材槽不接受该物）。忙碌、异地、预留、占用、已腐败未转换、负重仍按原句提示。
        /// </summary>
        private int MaxPutFoodCore(GameState s, ItemInstance food, ItemInstance pot, out string? reason, int? available, out bool quiet, bool companions = false)
        {
            quiet = false;
            reason = PotBlocked(s, pot);
            if (reason != null) return 0;
            var cfg = PotConfig(pot);
            var fc = _items[food.ItemId];
            if (IsLiquid(food)) { reason = $"{fc.Name}请拖到锅的水量条上装入"; quiet = true; return 0; }
            if (IsPot(food)) { reason = "不能锅套锅"; quiet = true; return 0; }
            if (IsSpoiledMatter(food)) { reason = SpoiledMatterRejectText; quiet = true; return 0; }   // BM5b2（Q610）
            if (!(food.IsCarried || food.Owner == s.Ground || CompanionSource(s, food, companions)))
            {
                reason = food.InFacility || food.InContainer ? $"先把{fc.Name}取出来再放进锅" : "只能放入随身或当前地面的食材";
                return 0;
            }
            if (food.ReservedBy != null) { reason = "该物品已被预留"; return 0; }
            if (IsLocked(s, food)) { reason = "行动占用：该物品正被当前行动使用"; return 0; }
            if (!CanStoreInPot(pot, food.ItemId))
            {
                reason = fc.Kind == "food" ? $"{fc.Name}没有可用的处理配方，不能放进锅里加工" : $"{fc.Name}不能放进锅里";
                quiet = true;
                return 0;
            }
            if (IsSpoiled(s, food)) { reason = $"{fc.Name}已腐败，不能再加工"; return 0; }
            var foods = PotFood(s, pot.InstanceId);
            var free = cfg.FoodSlots - foods.Count;
            if (free < 1)
            {
                // B59a（§Q1028）：取代「锅内{水}、食材{n}/{n}（{清单}），请先取出食物」——由锅页真实食材槽表达，不写原因句
                reason = SlotQuietReason;
                quiet = true;
                return 0;
            }
            var max = Math.Min(free, available ?? food.Count);
            if (PlaceOf(s, pot) == ItemInstance.Carried && !food.IsCarried)
            {
                var room = Math.Max(0, Config.Carry.HardGrams - CarriedGrams(s)) / fc.WeightGrams;
                if (room <= 0) { reason = $"装入后携带将超过{Config.Carry.HardGrams / 1000}公斤"; return 0; }
                max = Math.Min(max, room);
            }
            return max;
        }

        /// <summary>生块根 → 指定锅的食材区（随身、地面或火堆里的锅都可以）；空锅只存放，显示“缺水，未加工”（P404）。</summary>
        private ActionResult PutFoodInPot(GameState s, InstantRequest r)
        {
            var food = FindItem(s, r.InstanceId);
            var pot = r.TargetInstanceId.HasValue ? FindItem(s, r.TargetInstanceId.Value) : null;
            // BM5b2（Q642／Q606）：同来源组自动配批——组首失效时同组其他合格批次接替，份数按组合计、按最早有效到期逐批放入
            List<ItemInstance>? group = null;
            if (r.Group && GroupKeyOf(s, r) is var (gOwner, gItem, gSide))
            {
                ConvertDueSpoilage(s);
                group = GroupStacks(s, gOwner, gItem, gSide);
                food = group.FirstOrDefault();
            }
            if (food == null) return ActionResult.Fail("物品已不在");
            if (pot == null || !IsPot(pot)) return ActionResult.Fail("没有这口锅");
            var have = group?.Sum(i => i.Count) ?? food.Count;
            var max = MaxPutFood(s, food, pot, out var why, have, r.UseCompanions);   // B35a2b（Q991）：一次只从所选来源组取
            if (why != null) return ActionResult.Fail(why);
            if (r.Count < 1 || r.Count > have) return ActionResult.Fail("数量无效", max);
            if (r.Count > max)
            {
                var left = PotConfig(pot).FoodSlots - PotFood(s, pot.InstanceId).Count;
                return r.Count > left
                    ? ActionResult.Fail($"锅里只剩{left}个食材位", max)
                    : ActionResult.Fail($"装入后携带将超过{Config.Carry.HardGrams / 1000}公斤，最多可放{max}份", max);
            }
            var name = ItemName(food.ItemId);
            var owner = ItemInstance.ContainerOwner(pot.InstanceId);
            foreach (var (src, n) in group != null ? PlanGroup(group, r.Count) : new List<(ItemInstance, int)> { (food, r.Count) })
                for (var k = 0; k < n; k++) MoveOne(s, src, owner);
            SyncFacilities(s);
            Emit(s, GameEventKind.Info, $"把{r.Count}份{name}放进{ItemName(pot.ItemId)}（{WherePath(s, pot)}）。");
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>从火堆或锅里取出到随身或当前地面能否成立；到随身时整锅连同内容一起计重，超 30 公斤整次拒绝（P403）。</summary>
        public string? TakeOutBlocked(GameState s, ItemInstance inst, string zone)
        {
            var inPotFood = inst.InContainer && !IsLiquid(inst);
            // B51c2a2（S11 Q871 B，HolderBlocked 拆取出／放入）：从火堆里取出（含火堆上锅里的食材）走四类被动设施统一取出门槛——
            // 角色主／子行动进行或暂停都拒「行动进行中，暂不能整理物品」，战斗沿火堆原句；随身／地面锅里取食材与放入类仍按原 HolderBlocked
            var inFire = inst.InFacility || (inPotFood && ContainerOf(s, inst) is ItemInstance box && box.InFacility);
            var busy = inFire ? FacilityTakeBlocked(s, s.Ground, FireBattleText) : HolderBlocked(s);
            if (busy != null) return busy;
            if (!inst.InFacility && !inPotFood) return inst.InContainer ? "锅里的水请用倒出" : "只能取出火堆或锅里的物品";
            var place = PlaceOf(s, inst);
            if (!(place == ItemInstance.Carried || place == s.Ground)) return "异地不能取用设施里的物品";
            if (zone != ItemInstance.Carried && zone != s.Ground) return "只能取到随身或当前地面";
            if (inst.ReservedBy != null || IsLocked(s, inst)) return "行动占用：该物品正被当前行动使用";
            if (zone == ItemInstance.Carried && place != ItemInstance.Carried)
            {
                var grams = ItemGrams(s, inst);
                if (CarriedGrams(s) + grams > Config.Carry.HardGrams)
                {
                    var what = IsPot(inst) ? $"{ItemName(inst.ItemId)}连同内容共{Fmt.Kg(grams)}" : $"{ItemName(inst.ItemId)}{Fmt.Kg(grams)}";
                    return $"携带后将超过{Config.Carry.HardGrams / 1000}公斤（{what}），整次拒绝";
                }
            }
            // 取到随身成为根卡（整锅算1张；随身锅里的食材取到随身也要空位，Q11 + S06 §8）：按最终根数整次校验，失败不改进度/保护
            if (zone == ItemInstance.Carried && !RootCardsAllow(s, RootCardsAfter(s, inst, inst.Count, null, 0)))
                return $"{RootCardsFullText(s)}，整次拒绝";
            return null;
        }

        /// <summary>
        /// 从火堆取下锅（内容整体跟随）或取出一份食材到随身/当前地面。取出即明确中断：该对象相关的受热清零、水预留释放，
        /// 其他目标不受影响（P414）。
        /// </summary>
        private ActionResult TakeOut(GameState s, InstantRequest r)
        {
            var inst = FindItem(s, r.InstanceId);
            if (inst == null) return ActionResult.Fail("物品已不在");
            var zone = string.IsNullOrEmpty(r.Zone) ? s.Ground : r.Zone;
            var why = TakeOutBlocked(s, inst, zone);
            if (why != null) return ActionResult.Fail(why);
            var from = WherePath(s, inst);
            var touched = IsPot(inst)
                ? AllProcesses(s).Where(p => p.PotInstanceId == inst.InstanceId).ToList()
                : AllProcesses(s).Where(p => TouchesItem(p, inst.InstanceId)).ToList();
            var reset = touched.Any(p => p.HeatDoneMinutes > 0);
            // Q16：成功取出即解除保护；原保质期已过的食材取出后在同一事务转为腐败物（Q610／Q641；失败的取出在上面已整次拒绝，什么都不变）
            // B59b（§Q1036）：只剩无冻结余量的旧档受热食材；实际开工冻结的原料取出后从 C＋R 继续计时，不在取出时转换
            var lost = touched.Where(p => p.HeatProtected).Select(p => FindItem(s, p.TargetInstanceId))
                .Where(t => t != null && PastExpiryButProtected(s, t))
                .Select(t => t!.InstanceId).Distinct().ToList();
            var cardsBefore = new Dictionary<string, int> { [GameState.PlayerId] = RootCardCount(s) };
            var name = IsPot(inst) || inst.Count <= 1 ? $"{ItemName(inst.ItemId)}" : $"{ItemName(inst.ItemId)}×{inst.Count}";
            // B16 试玩修复 M351：取出锅食谱的食材/辅料或取下锅时，日志写明整份作废与辅料退回
            var abandon = PotRecipeAbandonText(s, touched);
            if (abandon != null) reset = false;
            inst.Owner = zone;
            inst.PlacedOrder = null;
            Normalize(s, zone);
            SyncFacilities(s);
            var spoilLines = lost.Count > 0 ? ConvertDueSpoilage(s, lost, cardsBefore, emit: false) : new List<string>();
            var to = zone == ItemInstance.Carried ? "随身" : $"{LocName(zone)}地面";
            Emit(s, GameEventKind.Info, $"把{name}从{from}取出到{to}{(reset ? "，相关加工进度清零" : "")}{(abandon != null ? "，" + abandon : "")}。"
                                        + string.Concat(spoilLines));
            UpdateFlags(s);
            return ActionResult.Success();
        }

        /// <summary>
        /// 取出（或取下整锅）会清零哪些加工、取到随身后的重量（v0.7 第 3.3 节：操作条提前显示后果）。
        /// 与 TakeOut 同一套“相关进程”：整锅为该锅里的全部进程，单份食材为以它为目标的进程。只读，不改状态。
        /// </summary>
        public TakeOutConsequence TakeOutConsequenceOf(GameState s, ItemInstance inst)
        {
            var touched = IsPot(inst)
                ? AllProcesses(s).Where(p => p.PotInstanceId == inst.InstanceId)
                : AllProcesses(s).Where(p => TouchesItem(p, inst.InstanceId));
            var c = new TakeOutConsequence { Grams = ItemGrams(s, inst) };
            foreach (var p in touched.Where(p => p.HeatDoneMinutes > 0).OrderBy(p => p.TargetInstanceId))
            {
                var t = FindItem(s, p.TargetInstanceId);
                var name = t == null ? "" : $"{ItemName(t.ItemId)}";
                c.Resets.Add($"{name}{Process(p.RecipeId).Name}受热{p.HeatDoneMinutes}分钟");
            }
            // B50a（S11 文首 Q712）：真实过期保护食材按物名合计（首次出现顺序），清单项「物名×数量」
            var past = new List<(string Name, int Count)>();
            foreach (var p in touched.Where(p => p.HeatProtected).OrderBy(p => p.TargetInstanceId))
            {
                var t = FindItem(s, p.TargetInstanceId);
                if (t == null || !PastExpiryButProtected(s, t)) continue;
                var name = ItemName(t.ItemId);
                var k = past.FindIndex(x => x.Name == name);
                if (k < 0) past.Add((name, t.Count));
                else past[k] = (name, past[k].Count + t.Count);
            }
            c.Spoils.AddRange(past.Select(x => $"{x.Name}×{x.Count}"));
            c.CarriedGramsAfter = CarriedGrams(s) + (PlaceOf(s, inst) == ItemInstance.Carried ? 0 : c.Grams);
            c.RootCardsAfter = RootCardsAfter(s, inst, inst.Count, null, 0);
            c.Text = c.Resets.Count > 0 ? $"取出后{string.Join("、", c.Resets)}清零" : "当前没有已受热的加工进度，取出不损失进度";
            // B10b 试玩修复：已完成的煅烧成品（木炭）取出是收取成品，不写“没有受热进度”
            if (CharcoalProcess is ProcessConfig cpo && inst.InFacility && inst.ItemId == cpo.OutputId && touched.Count() == 0)
                c.Text = $"取出成品{ItemName(inst.ItemId)}×{inst.Count}，空出这个加工位";
            // Q111：取出未完成的煅烧批次退回全部原料（同一批木材），已烧掉的燃料与时间不退
            if (touched.Any(p => Process(p.RecipeId).IsSlotBatch))
                c.Text += $"；退回{ItemName(inst.ItemId)}×{inst.Count}，已烧掉的火堆燃料不退";
            // B16：取出锅食谱的任一食材/辅料或取下锅即作废整份食谱，辅料退回火堆地面（受热 0 分钟时也会作废，不写“不损失进度”）
            if (PotRecipeAbandonText(s, touched) is string ab)
            {
                var others = touched.Where(p => !Process(p.RecipeId).IsPotRecipe && p.HeatDoneMinutes > 0)
                    .Select(p => FindItem(s, p.TargetInstanceId) is ItemInstance t ? $"{ItemName(t.ItemId)}{Process(p.RecipeId).Name}受热{p.HeatDoneMinutes}分钟" : "").Where(x => x != "").ToList();
                c.Text = $"取出后{ab}" + (IsPot(inst) ? "" : "，锅里其余食材留在锅里") + (others.Count > 0 ? $"；{string.Join("、", others)}清零" : "");
            }
            // B58（S06／S14 Q1022）：确会在这次取出中解除保护并转换的食材，取出操作区写「取出后腐败」并保留真实食材清单，不再重复「已过原保质期」与同义告警
            if (c.Spoils.Count > 0) c.Text += $"；{TakeOutSpoilText(c.Spoils)}";
            return c;
        }

        /// <summary>
        /// 点火工具菜单（v0.7 第 4.2 节）：随身与当前地面的每把打火器（不列其他地块），随身在前、再按实例 ID；
        /// 可用与否和原因全部来自同一个点火校验 CanStart(Ignite(实例))，菜单不自己判断。
        /// </summary>
        public List<IgniteToolOption> IgniteToolOptions(GameState s, string? fireKey = null)
        {
            var here = s.Ground;
            return s.Items.Where(i => _items[i.ItemId].ToolTag == "lighter" && (i.IsCarried || i.Owner == here))
                .OrderBy(i => i.IsCarried ? 0 : 1).ThenBy(i => i.InstanceId)
                .Select(i =>
                {
                    var why = CanStart(s, ActionRequest.Ignite(i.InstanceId, fireKey));
                    return new IgniteToolOption
                    {
                        InstanceId = i.InstanceId,
                        ItemId = i.ItemId,
                        Name = $"{ItemName(i.ItemId)}",
                        Source = i.IsCarried ? "随身" : "当前地面",
                        Usable = why == null,
                        Reason = why,
                        Durability = i.Durability,
                        MaxDurability = i.MaxDurability,
                    };
                }).ToList();
        }

        /// <summary>没有任何可用点火工具时的原因（菜单“没有可用点火工具”下方写明）；有可用工具时为 null。</summary>
        public string? IgniteNoToolReason(GameState s, string? fireKey = null)
        {
            var opts = IgniteToolOptions(s, fireKey);
            if (opts.Any(o => o.Usable)) return null;
            if (opts.Count == 0) return CanStart(s, ActionRequest.Ignite(null, fireKey)) ?? "随身和当前地面都没有打火器";
            return opts.Select(o => o.Reason).FirstOrDefault(r => r != null);
        }

        // ───────────────────────── 世界时间：自动加工 ─────────────────────────

        /// <summary>段首快照：哪些加工目标本段可以受热（火堆燃烧、段首燃料≥5、不在点火、条件满足）。</summary>
        public sealed class FacilitySnapshot
        {
            public HashSet<string> Eligible { get; } = new HashSet<string>();
            /// <summary>段首世界分钟（B59b §Q1036：首次有效受热「在该段推进前」冻结剩余保鲜量，R＝原截止−段首）。</summary>
            public int StartMinute { get; set; }
        }

        private FacilitySnapshot SnapshotFacilities(GameState s, ActionState? running)
        {
            var snap = new FacilitySnapshot { StartMinute = s.GameMinute };
            // B57a（Q981）：逐座判断；点火只影响被点的那一座
            var ignitingId = running != null && running.Type == ActionType.Ignite ? IgniteTargetFire(s, running) : null;
            foreach (var f in AllFires(s).ToList())
            {
                var fac = f.Fac;
                // 此前未燃烧的火堆在点火完成时才获得加热资格：点火这一段不算受热（02 案第 6 节）；点火只在当前区进行
                var igniting = ignitingId == f.Id;
                if (!FireHot(s, f.Id) || igniting) continue;
                foreach (var p in fac.Processes)
                    if (HeatEligible(s, f.Id, p)) snap.Eligible.Add(p.ProcessId);
            }
            return snap;
        }

        /// <summary>
        /// 目标此刻是否满足受热条件（不含火堆燃烧条件）。ignoreSpoil 用于段末复核：段首仍新鲜且本段实际完整受热的食材，
        /// 即使在本段内越过原期限也算有效受热段并取得保护（Q16、S01 §10“首次有效段可跨越原到期时间”）。
        /// </summary>
        private bool HeatEligible(GameState s, string loc, FacilityProcess p, bool ignoreSpoil = false)
        {
            var cfg = Process(p.RecipeId);
            if (cfg.IsPotRecipe) return PotRecipeHeatEligible(s, loc, p, ignoreSpoil);
            var t = FindItem(s, p.TargetInstanceId);
            if (t == null) return false;
            var owner = FireOwnerAt(s, loc);   // B57a：loc 为火堆键
            // v1.0 P02：锅没有耐久，不再因耐久不足拒绝受热
            if (cfg.IsPotBatch) return t.Owner == owner && PotLiquid(s, t.InstanceId) == cfg.InputId;
            // Q111 煅烧：仍在本火堆加工位、仍是完整一批原料（木材无保质，不判腐败）
            if (cfg.IsSlotBatch) return t.Owner == owner && IsSlotBatchInput(cfg, t);
            if (t.ItemId != cfg.InputId || (!ignoreSpoil && IsSpoiled(s, t))) return false;
            if (!cfg.InPot) return t.Owner == owner;
            var pot = p.PotInstanceId.HasValue ? FindItem(s, p.PotInstanceId.Value) : null;
            if (pot == null || pot.Owner != owner || t.Owner != ItemInstance.ContainerOwner(pot.InstanceId)) return false;
            return cfg.RequiredLiquid == null
                   || (PotLiquid(s, pot.InstanceId) == cfg.RequiredLiquid && p.ReservedWaterMl >= cfg.WaterCostMl);
        }

        /// <summary>
        /// 段末结算（02 案第 7 节）：按段首快照、且段末仍有效的目标各加 5 受热分钟；Q16（S11 §10）：段首新鲜且本段实际受热的食材
        /// 同次取得受热保护，之后不因原期限腐败；未受热、仅预留或等水净化的仍按原期限腐败。达标的一次提交转化、耗水、
        /// 完成起新保质、清保护与完成标记。随后重新分水：本段刚净化的水下一段才供食材受热。
        /// </summary>
        private void AdvanceFacilities(GameState s, FacilitySnapshot snap)
        {
            foreach (var f in AllFires(s).ToList())
            {
                var fac = f.Fac;
                var place = f.Id;   // B57a（Q981）：逐座推进，键为火堆设施 ID
                foreach (var p in fac.Processes.ToList())
                {
                    p.LastWorldMinute = s.GameMinute;
                    var heated = snap.Eligible.Contains(p.ProcessId) && HeatEligible(s, place, p, ignoreSpoil: true);
                    p.Status = heated ? ProcessStatus.Heating : ProcessStatus.Waiting;
                    if (!heated) continue;
                    p.HeatDoneMinutes += Tick;
                    // 烹饪受热保护只给食材（Q16）；净水批次与 Q111 煅烧（木材/木炭无食物腐败保护）不用
                    var tg = Process(p.RecipeId).Target;
                    if (tg == ProcessTargets.SingleFood || tg == ProcessTargets.PotRecipe)
                    {
                        // B59b（§Q1036「按食材首次进入合格有效受热段的原判定，在该段推进前冻结」）：只在首次取得保护的这一段冻结一次
                        if (!p.HeatProtected) FreezeCookInputs(s, p, snap.StartMinute);
                        p.HeatProtected = true;
                    }
                    if (p.HeatDoneMinutes >= p.RequiredHeatMinutes) CompleteProcess(s, place, fac, p);
                }
            }
            SyncFacilities(s);
        }

        /// <summary>
        /// B59b（S11「2026-11-24 Q1033–Q1039」§Q1036、Q1037；验收 Q1036-01、Q1037-01）：实际开始烹饪时，在该段推进前冻结本次已投入的全部有效原料
        /// （单份烹饪的目标；锅食谱的主食材与辅料）各自的剩余保鲜量 R＝原截止−段首分钟；没有期限的不记，已有生产／晾制冻结的沿用真实余额（不双重冻结或延长），
        /// 段首已到期的原物不在这里救活（段首资格已排除）。原截止保留作合堆／批次键（生产输入口径）。冻结期间继续受热、熄火暂停、退出等待都不衰减；
        /// 进程结束保护时由 <see cref="ReleaseCookFreeze"/> 按 C＋R 恢复，完成时原料核销（单份目标转成成品时清掉 R）。
        /// </summary>
        private void FreezeCookInputs(GameState s, FacilityProcess p, int startMinute)
        {
            var ids = new List<int> { p.TargetInstanceId };
            ids.AddRange(p.InputInstanceIds ?? new List<int>());
            ids.AddRange(p.AuxInstanceIds ?? new List<int>());
            foreach (var id in ids.Distinct())
                if (FindItem(s, id) is ItemInstance it) FreezeShelfAt(it, startMinute, clearExpiry: false);
        }

        /// <summary>生块根物品 ID（目标判定用）。</summary>
        public const string RootItemId = "raw_root";

        private void CompleteProcess(GameState s, string loc, FacilityState fac, FacilityProcess p)
        {
            // B57a（Q981）：loc 为火堆设施 ID；日志沿原句写区名（Q1013 同区多座不加编号），高亮键用这一座的界面键
            var fr = FireAt(s, loc);
            var hlKey = fr?.Key ?? loc;
            loc = FirePlaceOf(loc);
            var cfg = Process(p.RecipeId);
            var t = FindItem(s, p.TargetInstanceId)!;
            string text;
            if (cfg.IsPotRecipe) text = CompletePotRecipe(s, loc, p);
            else if (cfg.IsPotBatch)
            {
                var ml = 0;
                var unit = PotConfig(t).UnitMl;
                foreach (var w in PotLiquids(s, t.InstanceId).Where(w => w.ItemId == cfg.InputId))
                {
                    w.ItemId = cfg.OutputId;
                    ml += w.Count * unit;
                }
                Normalize(s, ItemInstance.ContainerOwner(t.InstanceId));
                s.Progress.Flags.Add("boiled");
                text = $"{ZoneName(s, loc)}火堆：{ItemName(t.ItemId)}里的{ItemName(cfg.InputId)}{ml}毫升已烧成{ItemName(cfg.OutputId)}，留在原锅。";
                if (CookWaterXp(s, p, ml) is string wx) text = text.TrimEnd('。') + $"（{wx}）。";
            }
            else if (cfg.IsSlotBatch)
            {
                // Q111：完成原子消费这批4木材、同位生成3木炭（同一实例原地转化，不另生成、不进包、不装燃料），0 经验；
                // 进程移除并记完成回执（进程号@段号），读档/重试不会再出一次或返原料
                var before = $"{ItemName(t.ItemId)}×{t.Count}";
                t.ItemId = cfg.OutputId;
                t.Count = cfg.OutputCount;
                t.ExpiresAt = null;
                t.ShelfPausedMinutes = null;
                t.ShelfFullMinutes = null;
                text = $"{ZoneName(s, loc)}火堆：{before}已煅烧成{ItemName(cfg.OutputId)}×{cfg.OutputCount}，留在火堆加工位（煅烧不给经验）。";
            }
            else
            {
                var input = ItemName(t.ItemId);
                t.ItemId = cfg.OutputId;
                var outCfg = _items[cfg.OutputId];
                // Q16（S11 §10，取代 T03 继承原烤肉期限）：所有合法烹饪/复煮成品一律从完成时刻起算自己的保质（水煮肉 24 小时）
                t.ExpiresAt = outCfg.ShelfLifeMinutes.HasValue ? s.GameMinute + outCfg.ShelfLifeMinutes.Value : (int?)null;
                StampShelfFull(s, t);   // B58（S06 Q1023）：真实成功生成的成品从其自身完整保鲜量开始，即100%
                t.ShelfPausedMinutes = null;   // B59b（§Q1036「成品成功生成后再按自身原保质计时」）：原料的烹饪冻结随原料核销
                var pot = p.PotInstanceId.HasValue ? FindItem(s, p.PotInstanceId.Value) : null;
                if (cfg.WaterCostMl > 0 && pot != null) ConsumeWater(s, pot, cfg.RequiredLiquid!, cfg.WaterCostMl);
                var potWorn = "";
                // 第2日目标“完成一次块根烹饪”与七日检查“完成食物加工”都来自 v0.2（当时只有块根）：只认块根烤制/水煮，烤肉煮肉不算（试玩修复 L7）
                if (cfg.InputId == RootItemId) s.Progress.Flags.Add("cooked");
                text = pot != null
                    ? $"{ZoneName(s, loc)}火堆：{input}已煮成{outCfg.Name}，留在{ItemName(pot.ItemId)}里（{ItemName(cfg.RequiredLiquid ?? "")}−{cfg.WaterCostMl}毫升{potWorn}）。"
                    : $"{ZoneName(s, loc)}火堆：{input}已烤成{outCfg.Name}，留在火堆加工位。";
                if (CookFoodXp(s, p, cfg, t.Count) is string fx) text = text.TrimEnd('。') + $"（{fx}）。";
            }
            p.Status = ProcessStatus.Done;
            p.HeatProtected = false;
            p.CompletionSerial = s.SegmentCount;
            fac.Processes.Remove(p);
            fac.Completed.Add($"{p.ProcessId}@{p.CompletionSerial}");
            if (fac.Completed.Count > 20) fac.Completed.RemoveRange(0, fac.Completed.Count - 20);
            // B32b（逐字稿 §1.5 Q368）：成品留在加工位，高亮落到该加工位（右栏不可见时网页壳改亮火堆／柴炉卡），不再按成品物品名去亮随身/地面的同名卡
            var top = t.InContainer ? ContainerOf(s, t) : t;
            var slotK = top == null ? -1 : fac.ProcessingSlots.FindIndex(x => x == top.InstanceId);
            Emit(s, GameEventKind.FacilityDone, text, null, slotK >= 0 ? new[] { FireSlotHighlight(hlKey, slotK) } : null);
        }

        /// <summary>
        /// 这批相关进程里有锅食谱时的作废说明：“远行硬饼整份作废（已受热10分钟清零），辅料盐×1退回临时营地地面”；没有锅食谱为 null。只读。
        /// </summary>
        private string? PotRecipeAbandonText(GameState s, IEnumerable<FacilityProcess> touched)
        {
            var parts = new List<string>();
            foreach (var p in touched.Where(p => Process(p.RecipeId).IsPotRecipe))
            {
                var nm = _recipes[Process(p.RecipeId).RecipeId!].Name;
                var aux = (p.AuxInstanceIds ?? new List<int>()).Select(id => FindItem(s, id)).Where(i => i != null)
                    .GroupBy(i => i!.ItemId).Select(g => $"{ItemName(g.Key)}×{g.Count()}").ToList();
                var pot = p.PotInstanceId.HasValue ? FindItem(s, p.PotInstanceId.Value) : null;
                var loc = pot == null ? null : PotFireLocation(pot);
                parts.Add($"{nm}整份作废{(p.HeatDoneMinutes > 0 ? $"（已受热{p.HeatDoneMinutes}分钟清零）" : "")}"
                          + (aux.Count > 0 ? $"，辅料{string.Join("、", aux)}退回{(loc == null ? "火堆" : ZoneName(s, loc))}地面" : ""));
            }
            return parts.Count == 0 ? null : string.Join("；", parts);
        }

        /// <summary>该进程是否涉及这件物品（单目标进程的目标，或锅食谱的任一主食材/辅料）。</summary>
        private static bool TouchesItem(FacilityProcess p, int id) =>
            p.TargetInstanceId == id || (p.InputInstanceIds?.Contains(id) ?? false) || (p.AuxInstanceIds?.Contains(id) ?? false);

        private void ConsumeWater(GameState s, ItemInstance pot, string liquidId, int ml)
        {
            var units = ml / PotConfig(pot).UnitMl;
            foreach (var w in PotLiquids(s, pot.InstanceId).Where(w => w.ItemId == liquidId).ToList())
            {
                if (units <= 0) break;
                var take = Math.Min(units, w.Count);
                w.Count -= take;
                units -= take;
                if (w.Count <= 0) s.Items.Remove(w);
            }
        }
    }
}
