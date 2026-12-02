using System;
using System.Collections.Generic;

namespace ResortEmpire.Sim
{
    public sealed class BuildingState
    {
        public BuildingId Id;
        public int Level = 1;                     // 1-based; capacity comes from CapacityPerLevel[Level-1]
        public bool HasWorker;
        public NeedId Serves => BuildingNeeds.Serves(Id);       // wave buildings only; check IsWaveBuilding first
        public bool IsWaveBuilding => BuildingNeeds.IsWaveBuilding(Id);
    }

    // Persistent state between waves. WaveSimulation mutates it during a wave.
    public sealed class ResortState
    {
        readonly TuningConfig _t;
        readonly List<BuildingState> _buildings = new List<BuildingState>();

        public IReadOnlyList<BuildingState> Buildings => _buildings;
        public int Workers { get; private set; }
        public int Coins;
        public int Energy;
        public int ResortValue;
        public int WavesCompleted;
        public int StarsEarned;                   // the stars of every finished wave added up, for the finale summary
        public int Reputation { get; private set; } // CAM-57: earned with stars (later VIPs), never spent, never falls
        public bool InWave { get; internal set; } // set by WaveSimulation

        ResortState(TuningConfig t) { _t = t; }

        public static ResortState NewGame(TuningConfig t)
        {
            var s = new ResortState(t);
            s._buildings.Add(new BuildingState { Id = BuildingId.Reception, Level = 1, HasWorker = true });
            s._buildings.Add(new BuildingState { Id = BuildingId.Restaurant, Level = 1, HasWorker = true });
            s._buildings.Add(new BuildingState { Id = BuildingId.BeachBar, Level = 1, HasWorker = false });
            s.Workers = s._buildings.Count - 1;   // pool is always buildings-1, never equal
            s.Coins = t.StartingCoins;
            s.Energy = t.StartingEnergy;
            return s;
        }

        public bool IsUnlocked(BuildingId b) => Get(b) != null;

        public BuildingState Get(BuildingId b)
        {
            for (int i = 0; i < _buildings.Count; i++)
                if (_buildings[i].Id == b) return _buildings[i];
            return null;
        }

        // The new areas and their Coin prices: the Pool and the Bungalows open after waves 3 and 6, the Spa at a
        // Reputation gate (CAM-46). -1 for a building that is there from the start.
        public static bool IsUnlockable(BuildingId b) =>
            b == BuildingId.Pool || b == BuildingId.Bungalows || b == BuildingId.Spa;

        public static int UnlockCost(TuningConfig t, BuildingId b)
        {
            switch (b)
            {
                case BuildingId.Pool: return t.PoolUnlockCostCoins;
                case BuildingId.Bungalows: return t.BungalowsUnlockCostCoins;
                case BuildingId.Spa: return t.SpaUnlockCostCoins;
                default: return -1;
            }
        }

        // Whether the area's gate is open: its wave is done, or for the Spa, enough Reputation.
        public bool GateOpen(BuildingId b)
        {
            if (b == BuildingId.Pool) return WavesCompleted >= _t.PoolEligibleAfterWave;
            if (b == BuildingId.Bungalows) return WavesCompleted >= _t.BungalowsEligibleAfterWave;
            if (b == BuildingId.Spa) return Reputation >= _t.SpaReputationGate;
            return false;
        }

        public bool CanUnlock(BuildingId b, out string reason)
        {
            reason = null;
            if (!IsUnlockable(b))
            {
                reason = "Only the Pool, the Bungalows and the Spa can be unlocked.";
                return false;
            }
            if (IsUnlocked(b))
            {
                reason = "Already unlocked.";
                return false;
            }
            if (InWave)
            {
                reason = "Unlocks are only available between waves."; // WR6
                return false;
            }
            if (!GateOpen(b))
            {
                reason = b == BuildingId.Spa
                    ? "Reach " + _t.SpaReputationGate + " Reputation first."
                    : "Complete wave " + (b == BuildingId.Pool ? _t.PoolEligibleAfterWave : _t.BungalowsEligibleAfterWave) + " first.";
                return false;
            }
            int cost = UnlockCost(_t, b);
            if (Coins < cost)
            {
                reason = "Needs " + cost + " Coins.";
                return false;
            }
            return true;
        }

        public bool Unlock(BuildingId b)
        {
            if (!CanUnlock(b, out _)) return false;
            Coins -= UnlockCost(_t, b);
            // A new wave building arrives WITH a new worker already assigned, keeping Workers at wave buildings - 1.
            // The Spa brings nobody: its Specialist is rented per VIP visit (Sprint 5).
            bool wave = BuildingNeeds.IsWaveBuilding(b);
            _buildings.Add(new BuildingState { Id = b, Level = 1, HasWorker = wave });
            if (wave) Workers++;
            ResortValue += _t.ResortValuePerUnlock; // only ever grows
            return true;
        }

        public bool Upgrade(BuildingId b)
        {
            if (InWave) return false; // WR6: upgrades only between waves
            var s = Get(b);
            if (s == null || !s.IsWaveBuilding || s.Level >= _t.CapacityPerLevel.Length) return false;   // the Spa has one level (P3)
            int cost = _t.UpgradeCostCoins[s.Level - 1];
            if (Coins < cost) return false;
            Coins -= cost;
            s.Level++;                // seats and, from Lv4, the quality tier; service speed never changes with level
            ResortValue += _t.ResortValuePerUpgrade; // only ever grows
            return true;
        }

        // P9: the quality tier of a building at its level (Lv4 = 1, Lv5 = 2); 0 for lower levels, the Spa or no building.
        public int QualityTier(BuildingId b)
        {
            var s = Get(b);
            if (s == null || !s.IsWaveBuilding) return 0;
            var tiers = _t.QualityTierPerLevel;
            return tiers == null || tiers.Length == 0 ? 0 : tiers[Math.Min(Math.Max(s.Level, 1), tiers.Length) - 1];
        }

        // Between-waves variant; during a wave use WaveSimulation.MoveWorker (pause rules live there).
        public bool MoveWorker(BuildingId from, BuildingId to)
        {
            if (InWave) return false;
            var f = Get(from);
            var t = Get(to);
            if (f == null || t == null || !t.IsWaveBuilding || !f.HasWorker || t.HasWorker) return false;
            f.HasWorker = false;
            t.HasWorker = true;
            return true;
        }

        // Rebuilds an exact between-waves resort: the tests use it to set up a given resort, and the save
        // system loads through it. Purely constructive — no costs, no gameplay rules; the caller is
        // responsible for handing in a consistent snapshot.
        public static ResortState Restore(TuningConfig t, int coins, int energy, int resortValue,
            int wavesCompleted, int workers, BuildingId[] ids, int[] levels, bool[] hasWorker, int starsEarned = 0,
            int reputation = 0)
        {
            var s = new ResortState(t);
            for (int i = 0; i < ids.Length; i++)
                s._buildings.Add(new BuildingState { Id = ids[i], Level = levels[i], HasWorker = hasWorker[i] });
            s.Workers = workers;
            s.Coins = coins;
            s.Energy = energy;
            s.ResortValue = resortValue;
            s.WavesCompleted = wavesCompleted;
            s.StarsEarned = starsEarned;
            s.Reputation = Math.Max(0, reputation);
            return s;
        }

        // CAM-57: Reputation only ever grows; nothing spends it and a negative amount changes nothing.
        public void AddReputation(int amount)
        {
            if (amount > 0) Reputation += amount;
        }

        public void DebugGrant(int coins, int energy)
        {
            Coins += coins;
            Energy += energy;
        }
    }
}
