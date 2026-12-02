using System;
using System.IO;
using NUnit.Framework;
using ResortEmpire.Sim;

namespace ResortEmpire.Game.Tests
{
    // CAM-57: Reputation is saved with the game. A save from v0.3.0 has none and starts at the stars it has already
    // earned (P24), so nobody is set back.
    public class ReputationSaveTests
    {
        static void InTempFolder(Action<string> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "island-reputation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            SaveSystem.PathOverride = Path.Combine(dir, "resort_save.json");
            try { body(SaveSystem.PathOverride); }
            finally
            {
                SaveSystem.PathOverride = null;
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void Reputation_SurvivesASave()
        {
            InTempFolder(path =>
            {
                var tuning = TuningConfig.Default;
                var game = new GameController(tuning, ResortState.NewGame(tuning), 1, WaveTable.Default8());
                for (int wave = 1; wave <= 2; wave++)
                {
                    game.StartNextWave();
                    for (int i = 0; i < 3000 && game.CurrentPhase != WavePhase.WaveComplete; i++) game.Tick(1f);
                    Assert.AreEqual(WavePhase.WaveComplete, game.CurrentPhase);
                    game.ContinueAfterResults();
                }
                Assert.Greater(game.Resort.Reputation, 0);

                var loaded = SaveSystem.LoadOrNew(tuning);
                Assert.AreEqual(game.Resort.Reputation, loaded.Resort.Reputation);
            });
        }

        [Test]
        public void AVersion030Save_StartsAtTheStarsItHasEarned()
        {
            InTempFolder(path =>
            {
                // A save written by v0.3.0: version 2, no reputation field.
                File.WriteAllText(path, "{\"version\":2,\"coins\":2403,\"energy\":15,\"resortValue\":75,\"wavesCompleted\":4,"
                    + "\"nextWaveIndex\":5,\"workers\":2,\"ids\":[0,1,2],\"levels\":[1,1,1],\"hasWorker\":[true,true,false],"
                    + "\"starsEarned\":15,\"savedAtUnix\":1795431064,\"hasWave\":false}");
                var loaded = SaveSystem.LoadOrNew(TuningConfig.Default);
                Assert.AreEqual(4, loaded.Resort.WavesCompleted, "the old save itself was read");
                Assert.AreEqual(15, loaded.Resort.Reputation);
            });
        }

        [Test]
        public void ANewSave_KeepsItsOwnReputation_EvenWhenItDiffersFromTheStars()
        {
            InTempFolder(path =>
            {
                // Later VIP visits add Reputation beyond the wave stars, so the two may differ.
                File.WriteAllText(path, "{\"version\":3,\"coins\":0,\"energy\":3,\"resortValue\":0,\"wavesCompleted\":4,"
                    + "\"nextWaveIndex\":5,\"workers\":2,\"ids\":[0,1,2],\"levels\":[1,1,1],\"hasWorker\":[true,true,false],"
                    + "\"starsEarned\":15,\"reputation\":29,\"savedAtUnix\":1795431064,\"hasWave\":false}");
                Assert.AreEqual(29, SaveSystem.LoadOrNew(TuningConfig.Default).Resort.Reputation);
            });
        }
    }
}
