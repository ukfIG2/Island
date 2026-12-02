using System.Collections.Generic;
using System.Globalization;
using ResortEmpire.Sim;

namespace ResortEmpire.Game
{
    public enum AreaState { Locked, Available, NotAffordable, Unlocked }

    // CAM-44 (S9): a new area offered as a moment of growth: the Pool, the Bungalows and, since CAM-46, the Spa. Its state
    // is one of locked, available, not affordable or unlocked (FR-060). Plain C# on purpose, so it can be tested without
    // the game.
    public sealed class AreaOffer
    {
        public BuildingId Building;
        public AreaState State;
        public NeedId? Need;             // the need the area adds; null for the Spa, which serves VIPs, not wave guests
        public int Cost;                 // Coins
        public int Missing;              // Coins still missing; 0 unless NotAffordable
        public int EligibleAfterWave;    // the wave that has to be completed first; 0 for the Spa
        public int ReputationGate;       // the Reputation needed first (CAM-46); 0 for the Pool and the Bungalows
        public int DebutWave;            // the first wave with guests for the new need; 0 if none

        // The areas in the order they are offered and waiting.
        public static readonly BuildingId[] Areas = { BuildingId.Pool, BuildingId.Bungalows, BuildingId.Spa };

        public static bool IsArea(BuildingId b) => ResortState.IsUnlockable(b);

        public static AreaOffer For(ResortState resort, TuningConfig t, IReadOnlyList<WaveDef> waves, BuildingId b)
        {
            if (!IsArea(b)) return null;
            int after = b == BuildingId.Pool ? t.PoolEligibleAfterWave
                : b == BuildingId.Bungalows ? t.BungalowsEligibleAfterWave : 0;
            int cost = ResortState.UnlockCost(t, b);
            NeedId? need = BuildingNeeds.IsWaveBuilding(b) ? BuildingNeeds.Serves(b) : (NeedId?)null;

            int debut = 0;
            if (waves != null && need.HasValue)
                foreach (var wave in waves)
                    if (wave.Demand.TryGetValue(need.Value, out int demand) && demand > 0)
                    {
                        debut = wave.Index;
                        break;
                    }

            AreaState state = resort.IsUnlocked(b) ? AreaState.Unlocked
                : !resort.GateOpen(b) ? AreaState.Locked
                : resort.Coins >= cost ? AreaState.Available
                : AreaState.NotAffordable;
            return new AreaOffer
            {
                Building = b, State = state, Need = need, Cost = cost,
                Missing = state == AreaState.NotAffordable ? cost - resort.Coins : 0,
                EligibleAfterWave = after, ReputationGate = b == BuildingId.Spa ? t.SpaReputationGate : 0,
                DebutWave = debut
            };
        }

        // The areas that became available with the wave just finished, in the order they are offered: each is shown once,
        // right after the result, one after the other (P25). Skipped, an area waits at its construction site. The Pool and
        // the Bungalows come with their wave; the Spa with the wave whose Reputation reached its gate, so a resort that
        // was already past the gate when it was loaded is not asked again.
        public static List<BuildingId> DueAfterWave(ResortState resort, TuningConfig t, int reputationEarned)
        {
            var due = new List<BuildingId>();
            if (!resort.IsUnlocked(BuildingId.Pool) && resort.WavesCompleted == t.PoolEligibleAfterWave) due.Add(BuildingId.Pool);
            if (!resort.IsUnlocked(BuildingId.Bungalows) && resort.WavesCompleted == t.BungalowsEligibleAfterWave) due.Add(BuildingId.Bungalows);
            if (!resort.IsUnlocked(BuildingId.Spa) && resort.Reputation >= t.SpaReputationGate
                && resort.Reputation - reputationEarned < t.SpaReputationGate) due.Add(BuildingId.Spa);
            return due;
        }

        // CAM-129: the area the "New area available" banner opens: the first one whose gate is open and that is not built
        // yet, in the order Pool, Bungalows, Spa. Null when no area is waiting.
        public static BuildingId? Waiting(ResortState resort, TuningConfig t)
        {
            foreach (var b in Areas)
                if (!resort.IsUnlocked(b) && resort.GateOpen(b)) return b;
            return null;
        }

        // CAM-130: the label on a construction site whose area can be built, "Build Pool · 1,200". Shown both when it is
        // affordable and when Coins are still missing; null while locked or once built.
        public string SiteLabel => State == AreaState.Available || State == AreaState.NotAffordable
            ? "Build " + GameController.DisplayName(Building) + " · " + Cost.ToString("N0", CultureInfo.InvariantCulture)
            : null;
    }
}
