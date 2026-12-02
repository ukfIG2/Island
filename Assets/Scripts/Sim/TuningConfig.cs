namespace ResortEmpire.Sim
{
    // All values from build-document-prototype-mvp.pdf §4.8 parameter table.
    // Values marked TUNING there are starting points for the economist, not final.
    public sealed class TuningConfig
    {
        public float WaveTimerSeconds = 90f;          // closes ARRIVALS, never the wave (WR3)
        public float WaveIncomingSeconds = 2.5f;      // boat/shuttle transient, spec says ~2-4 s

        public float ServiceTimeSeconds = 12f;        // same for all prototype buildings
        public float UtilizationStaffed = 1.0f;
        public float UtilizationEmpty = 0.33f;        // empty building runs slow, never zero (WR2)

        // Lv1..Lv5 seats (Q-50: Lv4 9, Lv5 11). Levels add seats and, from Lv4, a quality tier; never speed.
        public int[] CapacityPerLevel = { 3, 5, 7, 9, 11 };
        public int[] UpgradeCostCoins = { 500, 1200, 2500, 5000 }; // Lv1->2 .. Lv4->5, Coins only (Q-41)
        public int[] QualityTierPerLevel = { 0, 0, 0, 1, 2 };      // P9: Lv4 = tier 1, Lv5 = tier 2
        public float QualityGraceSecondsPerTier = 4f;              // P9: each tier lets that building's guests wait 4 s longer

        public float PatienceGraceSeconds = 10f;      // wait below this contributes 100 %
        public float PatienceFloorAfterSeconds = 30f; // wait above this sits on the unit floor
        public float UnitFloor = 0.25f;               // WR1: UnitFloor < WaveFloor < 3-star bound
        public float WaveFloor = 0.40f;               // worst possible wave result = 1 star

        // 1..5 stars + Perfect: satisfaction >= threshold.
        public float[] RatingThresholds = { 0.40f, 0.55f, 0.70f, 0.80f, 0.90f, 1.00f };
        public int CoinsPerUnit = 16;
        public float[] CoinsRatingMult = { 0.4f, 0.6f, 0.8f, 1.0f, 1.2f, 1.3f }; // 1..5 stars, Perfect
        public int[] EnergyDropByStars = { 0, 1, 2, 3, 5 };                      // 1..5 stars
        public int ResortValuePerStar = 5;            // TUNING — spec leaves the exact gain open
        public int ResortValuePerUpgrade = 20;        // TUNING — GDD: Resort Value grows with buildings and upgrades, never decreases
        public int ResortValuePerUnlock = 50;         // TUNING — same rule; a new building counts more than a level
        public int ReputationPerWaveStar = 1;         // P5 / Q-31: a finished wave adds its stars; never spent, never falls

        public int BottleneckThresholdUnits = 4;      // queued units, seated do not count
        public float BottleneckHysteresisSeconds = 3f;
        public float RecoveringGraceSeconds = 12f;    // AC2: after help lands, one service time before the warning may return

        public float OceanViewSatisfactionWeight = 1.5f; // premium need hurts more while waiting
        public float VolumeNeedWeight = 1.0f;

        public int PoolEligibleAfterWave = 3;
        public int BungalowsEligibleAfterWave = 6;
        public int PoolUnlockCostCoins = 1200;
        public int BungalowsUnlockCostCoins = 2500;
        public int SpaReputationGate = 20;            // Q-47: the Spa opens at this much Reputation (was 45); easy to change
        public int SpaUnlockCostCoins = 3000;         // P3: one level, no upgrades

        public int EnergyBoostCost = 3;
        public float EnergyBoostDurationSeconds = 15f;
        public float EnergyBoostSpeedFactor = 2.0f;   // Mode A: service_time effectively halved
        public int MaxBoostsPerBuildingPerWave = 1;

        public int RushWaveIndex = 2;                 // Sudden rush lives in wave 2 only
        public float RushTimeSeconds = 45f;
        public int RushUnits = 6;
        public float RushDurationSeconds = 10f;

        public double EndlessGrowthPerWave = 1.06;    // P10: every need x 1.06 per wave after wave 8, rounded
        public int EndlessRushEveryNthWave = 3;       // P10: generated waves 9, 12, 15, ... carry a Sudden rush

        public int StartingCoins = 0;
        public int StartingEnergy = 3;

        public static TuningConfig Default => new TuningConfig();
    }
}
