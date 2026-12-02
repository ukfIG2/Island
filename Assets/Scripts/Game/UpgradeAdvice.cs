using System;
using ResortEmpire.Sim;

namespace ResortEmpire.Game
{
    // CAM-41 (S5): which building to suggest after a wave and what its next level brings. The suggestion is linked to
    // what the wave showed (FR-015): the building behind the worst line first; failing that the one whose guests
    // waited longest. It is only ever an offer: the player can say Later. Plain C# on purpose, so it can be tested.
    public sealed class UpgradeAdvice
    {
        public BuildingId Building;
        public int FromLevel, ToLevel;
        public int SeatsBefore, SeatsAfter;
        public float PatienceGain;        // CAM-43: seconds more guests wait calmly, from the quality tier of Lv4 and Lv5
        public int Cost;                  // Coins
        public int ValueGain;             // Resort Value
        public bool Affordable;
        public bool FromWorst;            // the building behind the wave's worst line
        public BottleneckCause Cause;     // why that line grew; None unless FromWorst

        // Null when the wave left nothing to improve, so the flow skips S5.
        public static UpgradeAdvice For(ResortState resort, TuningConfig t, WaveResult r)
        {
            if (resort == null || t == null || r == null) return null;

            BuildingId? pick = null;
            bool fromWorst = false;
            if (r.WorstNeed.HasValue)
            {
                var worst = BuildingNeeds.BuildingFor(r.WorstNeed.Value);
                if (CanUpgrade(resort, t, worst))
                {
                    pick = worst;
                    fromWorst = true;
                }
            }
            if (pick == null && r.AverageWaitByNeed != null)
            {
                // With a bottleneck on record any wait is worth widening; otherwise only waits past the grace time.
                float bestWait = r.WorstNeed.HasValue ? 0f : t.PatienceGraceSeconds;
                foreach (NeedId need in Enum.GetValues(typeof(NeedId)))   // enum order, so ties always resolve the same way
                {
                    var b = BuildingNeeds.BuildingFor(need);
                    if (r.AverageWaitByNeed.TryGetValue(need, out float wait) && wait > bestWait && CanUpgrade(resort, t, b))
                    {
                        pick = b;
                        bestWait = wait;
                    }
                }
            }
            if (pick == null) return null;

            var state = resort.Get(pick.Value);
            int level = state.Level;
            int cost = t.UpgradeCostCoins[level - 1];
            return new UpgradeAdvice
            {
                Building = pick.Value,
                FromLevel = level,
                ToLevel = level + 1,
                SeatsBefore = t.CapacityPerLevel[level - 1],
                SeatsAfter = t.CapacityPerLevel[level],
                PatienceGain = (Tier(t, level + 1) - Tier(t, level)) * t.QualityGraceSecondsPerTier,
                Cost = cost,
                ValueGain = t.ResortValuePerUpgrade,
                Affordable = resort.Coins >= cost,
                FromWorst = fromWorst,
                Cause = fromWorst ? r.WorstNeedCause : BottleneckCause.None
            };
        }

        // The quality tier at a level (P9): 0 up to Lv3, 1 at Lv4, 2 at Lv5.
        public static int Tier(TuningConfig t, int level)
        {
            var tiers = t.QualityTierPerLevel;
            return tiers == null || tiers.Length == 0 ? 0 : tiers[Math.Min(Math.Max(level, 1), tiers.Length) - 1];
        }

        // How a quality tier reads to the player: "+4 s patience". Empty for tier 0.
        public static string PatienceText(TuningConfig t, int level)
        {
            float seconds = Tier(t, level) * t.QualityGraceSecondsPerTier;
            return seconds > 0f ? "+" + seconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s patience" : "";
        }

        static bool CanUpgrade(ResortState resort, TuningConfig t, BuildingId building)
        {
            var state = resort.Get(building);
            return state != null && state.Level < t.CapacityPerLevel.Length;
        }
    }
}
