using System.Linq;
using NUnit.Framework;

namespace ResortEmpire.Sim.Tests
{
    // CAM-144 (Q-32 option C, P33): a long line shows "catching up" (Recovering) only after the player helped it: a
    // Worker moved there in this wave, or a Speed Up running on it. A line that shrinks on its own keeps its warning
    // until it is short again.
    public class CatchingUpTests
    {
        static TuningConfig T => TuningConfig.Default;

        // Waves 1 to 8 played without touching anything: lines grow and shrink, but none is ever "catching up".
        [Test]
        public void PassivePlay_NeverShowsCatchingUp()
        {
            var resort = ResortState.NewGame(T);
            bool sawWarning = false, sawWarningEnd = false;
            foreach (var wave in WaveTable.Default8())
            {
                var sim = new WaveSimulation(resort, wave, T);
                sim.StartWave();
                var before = new NeedStatus[5];
                for (int i = 0; i < 400000 && sim.Phase != WavePhase.WaveComplete; i++)
                {
                    sim.Tick(SimClock.DefaultStep);
                    foreach (NeedId need in System.Enum.GetValues(typeof(NeedId)))
                    {
                        var status = sim.StatusOf(need);
                        Assert.AreNotEqual(NeedStatus.Recovering, status, "wave " + wave.Index + ", " + need);
                        if (status == NeedStatus.Bottleneck) sawWarning = true;
                        if (before[(int)need] == NeedStatus.Bottleneck && status != NeedStatus.Bottleneck) sawWarningEnd = true;
                        before[(int)need] = status;
                    }
                }
                Assert.AreEqual(WavePhase.WaveComplete, sim.Phase);
            }
            Assert.IsTrue(sawWarning, "some line grew too long");
            Assert.IsTrue(sawWarningEnd, "and that warning ended once the line was short again");
        }

        // Help on a long line still turns the warning into "catching up" at once (AC2).
        [Test]
        public void MovingAWorkerToALongLine_ShowsCatchingUpAtOnce()
        {
            var resort = ResortState.NewGame(T);           // the Beach Bar starts without a Worker
            var sim = new WaveSimulation(resort, WaveTable.Default8()[1], T);
            sim.StartWave();
            for (int i = 0; i < 400000 && sim.StatusOf(NeedId.Drinks) != NeedStatus.Bottleneck; i++)
                sim.Tick(SimClock.DefaultStep);
            Assert.AreEqual(NeedStatus.Bottleneck, sim.StatusOf(NeedId.Drinks), "the empty Beach Bar's line grew too long");

            Assert.IsTrue(sim.MoveWorker(BuildingId.Restaurant, BuildingId.BeachBar));
            Assert.AreEqual(NeedStatus.Recovering, sim.StatusOf(NeedId.Drinks));
        }

        // The help belongs to the building the Worker went to, and leaves with the Worker; a saved wave keeps it.
        [Test]
        public void TheHelp_FollowsTheWorker_AndASavedWaveKeepsIt()
        {
            var resort = ResortState.NewGame(T);
            var sim = new WaveSimulation(resort, WaveTable.Default8()[1], T);
            sim.StartWave();
            for (int i = 0; i < 200; i++) sim.Tick(SimClock.DefaultStep);

            Assert.IsTrue(sim.MoveWorker(BuildingId.Restaurant, BuildingId.BeachBar));
            var snap = sim.ToSnapshot();
            Assert.IsTrue(Lane(snap, NeedId.Drinks).workerMovedHere);
            Assert.IsFalse(Lane(snap, NeedId.Food).workerMovedHere);

            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar };
            var copy = ResortState.Restore(T, resort.Coins, resort.Energy, resort.ResortValue, resort.WavesCompleted, 2, ids,
                new[] { 1, 1, 1 }, new[] { true, false, true });
            var back = WaveSimulation.FromSnapshot(copy, WaveTable.Default8()[1], T, snap);
            Assert.IsNotNull(back);
            Assert.IsTrue(Lane(back.ToSnapshot(), NeedId.Drinks).workerMovedHere, "restored with the wave");

            for (int i = 0; i < 10; i++) sim.Tick(SimClock.DefaultStep);
            Assert.IsTrue(sim.MoveWorker(BuildingId.BeachBar, BuildingId.Restaurant));
            snap = sim.ToSnapshot();
            Assert.IsFalse(Lane(snap, NeedId.Drinks).workerMovedHere, "the Worker left, and the help with it");
            Assert.IsTrue(Lane(snap, NeedId.Food).workerMovedHere);
        }

        static LaneSnapshot Lane(WaveSnapshot snap, NeedId need) => snap.lanes.Single(l => l.need == (int)need);
    }
}
