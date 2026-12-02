using NUnit.Framework;

namespace ResortEmpire.Sim.Tests
{
    // CAM-43 (Q-41, Q-50, P9): buildings go up to Lv5. Lv4 has 9 seats and Lv5 11; both add a quality tier that lets the
    // building's guests wait 4 s longer per tier. Levels never change speed, cost Coins only and happen between waves.
    public class LevelTests
    {
        static TuningConfig T => TuningConfig.Default;

        static readonly BuildingId[] Start = { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar };

        static ResortState Resort(TuningConfig t, int coins, int level) =>
            ResortState.Restore(t, coins, 3, 0, 4, 2, Start, new[] { level, level, level }, new[] { true, true, false });

        [Test]
        public void SeatsAndPrices_PerLevel()
        {
            CollectionAssert.AreEqual(new[] { 3, 5, 7, 9, 11 }, T.CapacityPerLevel, "Q-50");
            CollectionAssert.AreEqual(new[] { 500, 1200, 2500, 5000 }, T.UpgradeCostCoins, "Q-41");
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 1, 2 }, T.QualityTierPerLevel, "P9");
            Assert.AreEqual(4f, T.QualityGraceSecondsPerTier, "P9");
        }

        [Test]
        public void ABuilding_GoesUpToLv5_ForCoinsOnly_AndNoFurther()
        {
            var resort = Resort(T, 500 + 1200 + 2500 + 5000, 1);
            for (int to = 2; to <= 5; to++)
            {
                Assert.IsTrue(resort.Upgrade(BuildingId.Reception), "to Lv" + to);
                Assert.AreEqual(to, resort.Get(BuildingId.Reception).Level);
            }
            Assert.AreEqual(0, resort.Coins, "exactly the four prices, nothing else");
            Assert.IsFalse(resort.Upgrade(BuildingId.Reception), "Lv5 is the top");
            Assert.AreEqual(2, resort.Workers, "levels bring no Workers and no Worker slots (Q-50)");
        }

        [Test]
        public void TheLv4Upgrade_NeedsItsCoins()
        {
            var resort = Resort(T, 2499, 3);
            Assert.IsFalse(resort.Upgrade(BuildingId.Restaurant));
            resort.DebugGrant(1, 0);
            Assert.IsTrue(resort.Upgrade(BuildingId.Restaurant));
            Assert.AreEqual(9, T.CapacityPerLevel[resort.Get(BuildingId.Restaurant).Level - 1]);
        }

        [Test]
        public void TheQualityTier_ComesWithLv4AndLv5()
        {
            for (int level = 1; level <= 5; level++)
                Assert.AreEqual(level < 4 ? 0 : level - 3, Resort(T, 0, level).QualityTier(BuildingId.Reception), "Lv" + level);
            Assert.AreEqual(0, Resort(T, 0, 5).QualityTier(BuildingId.Pool), "no building, no tier");
        }

        // With the seats held equal, Lv5 guests who wait a while still count for more: the tier, not the seats.
        [Test]
        public void TheQualityTier_LetsGuestsWaitLonger()
        {
            var t = TuningConfig.Default;
            t.CapacityPerLevel = new[] { 3, 3, 3, 3, 3 };
            var lv3 = Play(Resort(t, 0, 3), t, 5);
            var lv5 = Play(Resort(t, 0, 5), t, 5);
            Assert.Greater(lv5.Satisfaction, lv3.Satisfaction);
            Assert.AreEqual(lv3.TotalUnits, lv5.TotalUnits);
        }

        // With equal seats and no tier effect, a level changes nothing at all: never speed (Q-50).
        [Test]
        public void ALevel_NeverChangesSpeed()
        {
            var t = TuningConfig.Default;
            t.CapacityPerLevel = new[] { 3, 3, 3, 3, 3 };
            t.QualityGraceSecondsPerTier = 0f;
            var lv1 = Play(Resort(t, 0, 1), t, 5);
            var lv5 = Play(Resort(t, 0, 5), t, 5);
            Assert.AreEqual(lv1.Satisfaction, lv5.Satisfaction);
            CollectionAssert.AreEqual(lv1.AverageWaitByNeed, lv5.AverageWaitByNeed);
        }

        [Test]
        public void NoUpgrade_DuringAWave()
        {
            var resort = Resort(T, 99999, 3);
            var sim = new WaveSimulation(resort, WaveTable.Default8()[4], T);
            sim.StartWave();
            Assert.IsFalse(resort.Upgrade(BuildingId.Reception), "WR6");
        }

        static WaveResult Play(ResortState resort, TuningConfig t, int index)
        {
            var sim = new WaveSimulation(resort, WaveTable.Default8()[index - 1], t);
            sim.StartWave();
            for (int i = 0; i < 400000 && sim.Phase != WavePhase.WaveComplete; i++) sim.Tick(SimClock.DefaultStep);
            Assert.AreEqual(WavePhase.WaveComplete, sim.Phase);
            return sim.Result;
        }
    }
}
