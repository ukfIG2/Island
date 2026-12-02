using NUnit.Framework;

namespace ResortEmpire.Sim.Tests
{
    // CAM-46 (Q-47, P3): the Spa opens at 20 Reputation for 3,000 Coins. It serves no wave need, has one level, no seats
    // and no Worker, so the waves play exactly as without it.
    public class SpaTests
    {
        static TuningConfig T => TuningConfig.Default;

        static readonly BuildingId[] Start = { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar };

        static ResortState Resort(int reputation, int coins, int wavesCompleted = 4) =>
            ResortState.Restore(T, coins, 3, 0, wavesCompleted, 2, Start, new[] { 1, 1, 1 }, new[] { true, true, false },
                reputation, reputation);

        [Test]
        public void TheSpa_OpensAt20Reputation_For3000Coins()
        {
            Assert.AreEqual(20, T.SpaReputationGate, "Q-47");
            Assert.AreEqual(3000, T.SpaUnlockCostCoins, "P3");

            Assert.IsFalse(Resort(19, 9999).CanUnlock(BuildingId.Spa, out string reason));
            Assert.AreEqual("Reach 20 Reputation first.", reason);
            Assert.IsFalse(Resort(20, 2999).CanUnlock(BuildingId.Spa, out reason));
            Assert.AreEqual("Needs 3000 Coins.", reason);
            Assert.IsTrue(Resort(20, 3000).CanUnlock(BuildingId.Spa, out _));
            Assert.IsTrue(Resort(20, 3000, wavesCompleted: 0).CanUnlock(BuildingId.Spa, out _), "the gate is Reputation, not a wave");
        }

        [Test]
        public void TheGate_IsATuningSetting()
        {
            var t = TuningConfig.Default;
            t.SpaReputationGate = 5;
            var resort = ResortState.Restore(t, 3000, 3, 0, 2, 2, Start, new[] { 1, 1, 1 }, new[] { true, true, false }, 5, 5);
            Assert.IsTrue(resort.CanUnlock(BuildingId.Spa, out _));
        }

        [Test]
        public void BuildingTheSpa_CostsItsCoins_AddsResortValue_AndBringsNoWorker()
        {
            var resort = Resort(20, 3500);
            int workers = resort.Workers, value = resort.ResortValue;
            Assert.IsTrue(resort.Unlock(BuildingId.Spa));
            Assert.AreEqual(500, resort.Coins);
            Assert.AreEqual(value + T.ResortValuePerUnlock, resort.ResortValue);
            Assert.AreEqual(workers, resort.Workers, "Workers stay one fewer than the wave buildings");
            Assert.IsFalse(resort.Get(BuildingId.Spa).HasWorker);
            Assert.IsFalse(resort.Get(BuildingId.Spa).IsWaveBuilding);
            Assert.AreEqual(20, resort.Reputation, "building it spends no Reputation");
            Assert.IsFalse(resort.Unlock(BuildingId.Spa), "only once");
        }

        [Test]
        public void TheSpa_HasOneLevel_AndNeverTakesAWorker()
        {
            var resort = Resort(20, 99999);
            Assert.IsTrue(resort.Unlock(BuildingId.Spa));
            Assert.IsFalse(resort.Upgrade(BuildingId.Spa));
            Assert.AreEqual(1, resort.Get(BuildingId.Spa).Level);
            Assert.IsFalse(resort.MoveWorker(BuildingId.Reception, BuildingId.Spa));

            var sim = new WaveSimulation(resort, WaveTable.Default8()[4], T);
            sim.StartWave();
            sim.Tick(1f);
            Assert.IsFalse(sim.MoveWorker(BuildingId.Reception, BuildingId.Spa), "not during a wave either");
            Assert.IsFalse(sim.CanBoost(BuildingId.Spa));
            Assert.IsTrue(sim.BoostSpent(BuildingId.Spa));
            Assert.AreEqual(0f, sim.BoostRemaining(BuildingId.Spa));
            Assert.Throws<System.ArgumentException>(() => BuildingNeeds.Serves(BuildingId.Spa),
                "nothing may treat the Spa as a line");
        }

        [Test]
        public void AWave_PlaysExactlyTheSame_WithOrWithoutTheSpa()
        {
            var without = Resort(20, 3000);
            var with = Resort(20, 3000);
            Assert.IsTrue(with.Unlock(BuildingId.Spa));
            var a = Play(without, 5);
            var b = Play(with, 5);
            Assert.AreEqual(a.Satisfaction, b.Satisfaction);
            Assert.AreEqual(a.Stars, b.Stars);
            Assert.AreEqual(a.CoinsEarned, b.CoinsEarned);
        }

        // The Sudden rush lands on the wave building without a Worker, even when the Spa (also without one) was built
        // before it.
        [Test]
        public void TheSuddenRush_SkipsTheSpa()
        {
            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar, BuildingId.Pool,
                BuildingId.Spa, BuildingId.Bungalows };
            var resort = ResortState.Restore(T, 0, 3, 0, 1, 4, ids, new[] { 1, 1, 1, 1, 1, 1 },
                new[] { true, true, true, true, false, false }, 5, 25);
            var sim = new WaveSimulation(resort, WaveTable.Default8()[T.RushWaveIndex - 1], T);
            sim.StartWave();
            for (int i = 0; i < 400000 && !sim.RushFired; i++) sim.Tick(SimClock.DefaultStep);
            Assert.IsTrue(sim.RushFired);
            Assert.AreEqual(NeedId.OceanView, sim.RushNeed, "the Bungalows are the wave building without a Worker");
        }

        // A saved wave lists the Speed Ups of the five wave buildings only, as a v0.3.0 save does, so both load.
        [Test]
        public void ASavedWave_WithTheSpaBuilt_ComesBackExactly()
        {
            var sim = new WaveSimulation(WithSpa(), WaveTable.Default8()[4], T);
            sim.StartWave();
            for (int i = 0; i < 600; i++) sim.Tick(SimClock.DefaultStep);
            var snap = sim.ToSnapshot();
            Assert.AreEqual(BuildingNeeds.WaveBuildings.Length, snap.boosts.Length);

            var back = WaveSimulation.FromSnapshot(WithSpa(), WaveTable.Default8()[4], T, snap);
            Assert.IsNotNull(back);
            Assert.AreEqual(sim.TimeInWave, back.TimeInWave);
            for (int i = 0; i < 400000 && sim.Phase != WavePhase.WaveComplete; i++) sim.Tick(SimClock.DefaultStep);
            for (int i = 0; i < 400000 && back.Phase != WavePhase.WaveComplete; i++) back.Tick(SimClock.DefaultStep);
            Assert.AreEqual(sim.Result.Satisfaction, back.Result.Satisfaction, "it finishes like the original");
        }

        static ResortState WithSpa()
        {
            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar, BuildingId.Spa };
            return ResortState.Restore(T, 0, 3, 0, 4, 2, ids, new[] { 1, 1, 1, 1 }, new[] { true, true, false, false }, 20, 20);
        }

        static WaveResult Play(ResortState resort, int index)
        {
            var sim = new WaveSimulation(resort, WaveTable.Default8()[index - 1], T);
            sim.StartWave();
            for (int i = 0; i < 400000 && sim.Phase != WavePhase.WaveComplete; i++) sim.Tick(SimClock.DefaultStep);
            Assert.AreEqual(WavePhase.WaveComplete, sim.Phase);
            return sim.Result;
        }
    }
}
