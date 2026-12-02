using NUnit.Framework;

namespace ResortEmpire.Sim.Tests
{
    // CAM-57 (P5, Q-31): Reputation starts at 0, every finished wave adds its stars, nothing spends it and it never falls.
    public class ReputationTests
    {
        static TuningConfig T => TuningConfig.Default;

        static WaveResult FinishWave(ResortState resort, int index)
        {
            var sim = new WaveSimulation(resort, WaveTable.Default8()[index - 1], T);
            sim.StartWave();
            for (int i = 0; i < 400000 && sim.Phase != WavePhase.WaveComplete; i++) sim.Tick(SimClock.DefaultStep);
            Assert.AreEqual(WavePhase.WaveComplete, sim.Phase);
            return sim.Result;
        }

        [Test]
        public void ANewGame_StartsAtZero()
        {
            Assert.AreEqual(0, ResortState.NewGame(T).Reputation);
        }

        [Test]
        public void EveryFinishedWave_AddsItsStars()
        {
            Assert.AreEqual(1, T.ReputationPerWaveStar, "Q-31: a wave is worth its stars");
            var resort = ResortState.NewGame(T);
            int expected = 0;
            for (int wave = 1; wave <= 4; wave++)
            {
                var result = FinishWave(resort, wave);
                Assert.AreEqual(result.Stars, result.ReputationEarned, "wave " + wave);
                expected += result.Stars;
                Assert.AreEqual(expected, resort.Reputation, "after wave " + wave);
            }
            Assert.AreEqual(resort.StarsEarned, resort.Reputation);
        }

        [Test]
        public void NothingSpendsReputation_AndItNeverFalls()
        {
            var resort = ResortState.NewGame(T);
            FinishWave(resort, 1);
            int earned = resort.Reputation;
            Assert.Greater(earned, 0);

            resort.Coins = 10000;
            resort.WavesCompleted = 3;
            Assert.IsTrue(resort.Upgrade(BuildingId.Reception));
            Assert.IsTrue(resort.Unlock(BuildingId.Pool));
            Assert.AreEqual(earned, resort.Reputation, "upgrades and unlocks cost Coins only");

            resort.AddReputation(-5);
            resort.AddReputation(0);
            Assert.AreEqual(earned, resort.Reputation, "a negative or empty amount changes nothing");
            resort.AddReputation(14);
            Assert.AreEqual(earned + 14, resort.Reputation, "a VIP visit (Sprint 5) will add through the same door");
        }

        [Test]
        public void ARestoredResort_KeepsItsReputation()
        {
            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar };
            var resort = ResortState.Restore(T, 0, 3, 0, 5, 2, ids, new[] { 1, 1, 1 }, new[] { true, true, false }, 18, 21);
            Assert.AreEqual(21, resort.Reputation);
            var broken = ResortState.Restore(T, 0, 3, 0, 5, 2, ids, new[] { 1, 1, 1 }, new[] { true, true, false }, 18, -4);
            Assert.AreEqual(0, broken.Reputation, "never below zero");
        }
    }
}
