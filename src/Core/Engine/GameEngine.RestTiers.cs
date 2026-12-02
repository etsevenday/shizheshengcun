using System.Collections.Generic;
using Survival.Core.State;

namespace Survival.Core.Engine
{
    /// <summary>
    /// B71（S13「2026-11-20 D39 从床位检查休息和睡眠」、02 Q1043／Q1044）：休息与睡眠的档位按当前区有没有可实际使用的床位取两张表之一——
    /// 有可用床位用 actions.restMinutes／sleepMinutes，没有用 actions.restMinutesNoBed／sleepMinutesNoBed。
    /// 常用「休息与睡眠」入口、床垫检查层与开工校验共用这一处；内核仍按分钟。
    /// 床位只认本区已建成的床垫（设施 BedBuilt）且该区按原睡眠规则算遮蔽（原床垫加成同一条件）；棚、天然室内、野营布本身不算床；
    /// 移动途中暂停时的休息按原规则露天（ForceOutdoor），不算在床位所在区。
    /// </summary>
    public sealed partial class GameEngine
    {
        /// <summary>当前所在区有没有可实际使用的床位（同区、已建成、原规则认定可用）。</summary>
        public bool BedUsable(GameState s)
        {
            // 移动途中暂停：休息子行动按原规则强制露天（ActionState.ForceOutdoor），人不在床位所在区
            if (s.Main?.Type == ActionType.Travel) return false;
            var place = s.Ground;
            var fac = FacOf(s, place) ?? s.Locations[s.CurrentLocation].Facility;
            return fac.BedBuilt && SleepSheltered(s, place);
        }

        /// <summary>当前环境下休息（Rest）或睡眠（Sleep）可选的分钟档位（S13 D39 档位表）。</summary>
        public IReadOnlyList<int> RestTierMinutes(GameState s, ActionType type)
        {
            var a = Config.Actions;
            var bed = BedUsable(s);
            return type == ActionType.Sleep ? (bed ? a.SleepMinutes : a.SleepMinutesNoBed) : (bed ? a.RestMinutes : a.RestMinutesNoBed);
        }

        /// <summary>某方式＋时长在当前环境下是不是合法档位（Q1044：环境变化后按同一规则重验已选计划）。</summary>
        public bool RestTierValid(GameState s, ActionType type, int minutes)
        {
            foreach (var m in RestTierMinutes(s, type)) if (m == minutes) return true;
            return false;
        }
    }
}
