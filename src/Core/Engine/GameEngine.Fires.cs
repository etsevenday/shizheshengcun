using System.Collections.Generic;
using System.Linq;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>某区里一座真实火堆／柴炉（B57a，S09 文首 2026-11-18 Q981）：设施 ID、所在区 place 与它自己的火堆状态。</summary>
    public sealed class FireRef
    {
        /// <summary>火堆设施 ID：首座为 &lt;地点&gt;:fire（屋内 &lt;地点&gt;:safehouse:fire，旧档不变），其余为 &lt;地点&gt;:fire#n。座内物品 owner 为 facility:&lt;Id&gt;。</summary>
        public string Id { get; set; } = "";
        /// <summary>所在区（外部区为地点 ID，屋内区为屋内地面 owner）。</summary>
        public string Place { get; set; } = "";
        /// <summary>这一座的火堆状态（首座为区设施本身，其余为 <see cref="FacilityState.ExtraFires"/> 的一项）。</summary>
        public FacilityState Fac { get; set; } = new FacilityState();
        /// <summary>是不是区设施本身承载的首座。</summary>
        public bool Primary { get; set; }
        public bool IsStove => Fac.StoveInstanceId.HasValue;
        public string Owner => ItemInstance.FacilityOwner(Id);
        /// <summary>界面、请求与高亮用的键：首座仍用区 place（与旧档、旧界面键一致），其余用火堆设施 ID。</summary>
        public string Key => Primary ? Place : Id;
    }

    /// <summary>
    /// B57a 多火源实例化（S09 文首 2026-11-18 Q981：合法外部区内野外火堆工地、已建火堆与不同折叠柴炉可同区任意并存，各按具体实例办理）。
    /// 火堆函数的“键”可以是区 place（取该区第一座：首座优先，其次按建成／部署先后，沿旧调用）或火堆设施 ID（只认这一座，失效即没有、不改投同区另一座）。
    /// place 字符串里不会出现 “:fire”，据此区分两种键。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>追加火堆实例 ID 的分隔：&lt;地点&gt;:fire#n。</summary>
        public const char FireSeqSep = '#';

        /// <summary>这个键是火堆设施 ID（而不是区 place）。</summary>
        public static bool IsFireKey(string key) => key.Contains(FireSuffix);

        /// <summary>区设施本身承载的首座火堆存在：外部区看地点配置（营地原火堆）、首座野外固定火堆或首个柴炉；屋内区看屋内火堆已建成。</summary>
        private bool PrimaryFireExists(GameState s, string place)
        {
            if (!TryPlace(place, out var loc, out var zone)) return false;
            if (zone == ExteriorZone) return _locs[loc].HasFire || (s.Locations.TryGetValue(loc, out var ls) && (ls.Facility.FireBuilt || ls.Facility.StoveInstanceId.HasValue));
            return s.Locations.TryGetValue(loc, out var l2) && l2.Safehouse != null && l2.Safehouse.Built && l2.Safehouse.Interior.FireBuilt;
        }

        /// <summary>某区全部火堆／柴炉，首座在前，其余按建成／部署先后。</summary>
        public IEnumerable<FireRef> FiresIn(GameState s, string place)
        {
            var fac = FacOf(s, place);
            if (fac == null) yield break;
            if (PrimaryFireExists(s, place))
            {
                if (string.IsNullOrEmpty(fac.FacilityId)) fac.FacilityId = FireIdOf(place);
                yield return new FireRef { Id = fac.FacilityId, Place = place, Fac = fac, Primary = true };
            }
            foreach (var x in fac.ExtraFires)
                if (x.FireBuilt || x.StoveInstanceId.HasValue)
                    yield return new FireRef { Id = x.FacilityId, Place = place, Fac = x, Primary = false };
        }

        /// <summary>按键取一座火堆：火堆设施 ID 只认这一座；区 place 取该区第一座。没有为 null。</summary>
        public FireRef? FireAt(GameState s, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!IsFireKey(key)) return FiresIn(s, key).FirstOrDefault();
            var place = FacilityLocation(key);
            return place == null ? null : FiresIn(s, place).FirstOrDefault(f => f.Id == key);
        }

        /// <summary>全部区的全部火堆（世界时钟统一推进：离开后照样燃烧、加工）。</summary>
        public IEnumerable<FireRef> AllFires(GameState s)
        {
            foreach (var kv in s.Locations)
            {
                if (!_locs.ContainsKey(kv.Key)) continue;
                foreach (var f in FiresIn(s, kv.Key)) yield return f;
                if (kv.Value.Safehouse != null)
                    foreach (var f in FiresIn(s, ZonePlace(kv.Key, SafehouseZone))) yield return f;
            }
        }

        /// <summary>键对应火堆的设施状态（没有为 null）。</summary>
        public FacilityState? FireFac(GameState s, string key) => FireAt(s, key)?.Fac;

        /// <summary>键对应火堆的设施 ID；没有时按区 place 推旧首座 ID（只供只读比较）。</summary>
        public string FireIdAt(GameState s, string key) =>
            FireAt(s, key)?.Id ?? (IsFireKey(key) ? key : FireIdOf(key));

        /// <summary>键对应火堆内物品的 owner：facility:&lt;设施ID&gt;。</summary>
        public string FireOwnerAt(GameState s, string key) => ItemInstance.FacilityOwner(FireIdAt(s, key));

        /// <summary>键（火堆 ID 或 place）所在的区 place；不是合法键为空串。</summary>
        public string FirePlaceOf(string key) => IsFireKey(key) ? FacilityLocation(key) ?? "" : key;

        /// <summary>这件物品所在的火堆（加工位里的物品，或火堆上锅里的水与食材）；不在火堆里为 null。</summary>
        public string? FireKeyOf(GameState s, ItemInstance i)
        {
            var owner = i.Owner;
            for (var depth = 0; depth < 4; depth++)
            {
                if (ItemInstance.TryContainerId(owner, out var potId))
                {
                    var pot = FindItem(s, potId);
                    if (pot == null) return null;
                    owner = pot.Owner;
                    continue;
                }
                return ItemInstance.TryFacilityId(owner, out var fid) ? fid : null;
            }
            return null;
        }

        /// <summary>
        /// 区内有没有燃烧中的火源（Q981“原用于判断所在区有无可用火源的效果仍按有无判定”）：任一座燃烧即算。
        /// </summary>
        public bool AnyFireLitAt(GameState s, string place) => FiresIn(s, place).Any(f => f.Fac.FireLit);

        /// <summary>
        /// 在某区新添一座火堆（野外固定火堆建成、柴炉部署）：区设施首座空着就占首座，否则追加一座新实例（Q981 同区任意并存）。返回新火堆。
        /// 初始熄灭、无燃料、空加工位。
        /// </summary>
        private FireRef AddFire(GameState s, string place, int? stoveInstanceId)
        {
            var fac = FacOf(s, place)!;
            FacilityState target;
            string id;
            if (!PrimaryFireExists(s, place))
            {
                target = fac;
                id = FireIdOf(place);
            }
            else
            {
                target = new FacilityState();
                id = FireIdOf(place) + FireSeqSep + s.NextSiteId++;
                fac.ExtraFires.Add(target);
            }
            target.FacilityId = id;
            if (stoveInstanceId.HasValue) target.StoveInstanceId = stoveInstanceId;
            else target.FireBuilt = true;
            target.FireLit = false;
            target.WentOut = false;
            target.FuelMinutes = 0;
            target.ProcessingSlots.Clear();
            target.Processes.Clear();
            SyncFacilities(s);
            return FireAt(s, id)!;
        }

        /// <summary>移除一座柴炉（收起）：首座清回空，追加实例从列表删除。</summary>
        private void RemoveStoveFire(GameState s, FireRef f)
        {
            var fac = f.Fac;
            fac.StoveInstanceId = null;
            fac.FuelMinutes = 0;
            fac.FireLit = false;
            fac.WentOut = false;
            fac.ProcessingSlots.Clear();
            fac.Processes.Clear();
            if (f.Primary) fac.FacilityId = "";
            else FacOf(s, f.Place)?.ExtraFires.Remove(fac);
        }

        /// <summary>请求里的火堆键：区 place（首座／当前区第一座，旧调用口径）写 null，火堆设施 ID 原样。</summary>
        public static string? NullIfPlace(string? key) => key != null && IsFireKey(key) ? key : null;

        /// <summary>点火行动点的那一座的设施 ID（B57a 起 TargetId 为火堆键；旧档在办点火 TargetId 为空，取当前区第一座）。</summary>
        private string? IgniteTargetFire(GameState s, ActionState a) =>
            FireAt(s, string.IsNullOrEmpty(a.TargetId) ? s.Ground : a.TargetId)?.Id;

        /// <summary>这件柴炉部署在哪一座火堆上（没有为 null）。</summary>
        public FireRef? StoveFire(GameState s, ItemInstance stove) =>
            s.Locations.ContainsKey(stove.Owner) ? FiresIn(s, stove.Owner).FirstOrDefault(f => f.Fac.StoveInstanceId == stove.InstanceId) : null;
    }
}
