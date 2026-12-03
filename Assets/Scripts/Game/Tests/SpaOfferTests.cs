using System.Linq;
using NUnit.Framework;
using ResortEmpire.Game.Ui;
using ResortEmpire.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace ResortEmpire.Game.Tests
{
    // CAM-46 (Q-47, P25): the Spa is offered like the Pool and the Bungalows, but behind a Reputation gate; when two
    // areas become available after the same wave, both offers are shown, one after the other.
    public class SpaOfferTests
    {
        static TuningConfig T => TuningConfig.Default;
        static System.Collections.Generic.IReadOnlyList<WaveDef> Waves => WaveTable.Default8();

        static ResortState Resort(int wavesCompleted, int coins, int reputation)
        {
            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar };
            return ResortState.Restore(T, coins, 3, 0, wavesCompleted, 2, ids, new[] { 1, 1, 1 }, new[] { true, true, false },
                reputation, reputation);
        }

        [Test]
        public void TheSpaOffer_IsLockedBelowItsReputation_ThenAvailableOrNotAffordable()
        {
            var locked = AreaOffer.For(Resort(5, 9999, 19), T, Waves, BuildingId.Spa);
            Assert.AreEqual(AreaState.Locked, locked.State);
            Assert.AreEqual(20, locked.ReputationGate);
            Assert.AreEqual(0, locked.EligibleAfterWave);
            Assert.IsNull(locked.Need, "the Spa adds no wave need");
            Assert.AreEqual(0, locked.DebutWave);
            Assert.IsNull(locked.SiteLabel);

            var available = AreaOffer.For(Resort(5, 3000, 20), T, Waves, BuildingId.Spa);
            Assert.AreEqual(AreaState.Available, available.State);
            Assert.AreEqual("Build Spa · 3,000", available.SiteLabel);

            var short1 = AreaOffer.For(Resort(5, 1000, 20), T, Waves, BuildingId.Spa);
            Assert.AreEqual(AreaState.NotAffordable, short1.State);
            Assert.AreEqual(2000, short1.Missing);
            Assert.AreEqual("Build Spa · 3,000", short1.SiteLabel, "the label shows while Coins are missing too");
        }

        [Test]
        public void TheSpa_IsDueOnlyAfterTheWaveThatBroughtReputationTo20()
        {
            CollectionAssert.AreEqual(new[] { BuildingId.Spa }, AreaOffer.DueAfterWave(Resort(5, 0, 21), T, 4),
                "17 before the wave, 21 after it");
            CollectionAssert.AreEqual(new[] { BuildingId.Spa }, AreaOffer.DueAfterWave(Resort(5, 0, 20), T, 1), "exactly 20");
            CollectionAssert.IsEmpty(AreaOffer.DueAfterWave(Resort(5, 0, 19), T, 3), "not yet");
            CollectionAssert.IsEmpty(AreaOffer.DueAfterWave(Resort(5, 0, 25), T, 3),
                "already past the gate before this wave: it waits at its site, it is not asked again");

            var built = Resort(5, 3000, 21);
            Assert.IsTrue(built.Unlock(BuildingId.Spa));
            CollectionAssert.IsEmpty(AreaOffer.DueAfterWave(built, T, 4), "a built Spa is not offered again");
        }

        [Test]
        public void TwoAreasAfterOneWave_AreBothDue_TheBungalowsFirst()
        {
            CollectionAssert.AreEqual(new[] { BuildingId.Bungalows, BuildingId.Spa },
                AreaOffer.DueAfterWave(Resort(6, 0, 22), T, 5));
        }

        [Test]
        public void TheSpaWaits_AfterThePoolAndTheBungalows()
        {
            Assert.AreEqual(BuildingId.Pool, AreaOffer.Waiting(Resort(7, 0, 30), T), "the Pool first");
            Assert.AreEqual(BuildingId.Spa, AreaOffer.Waiting(Resort(2, 0, 20), T), "the Spa on its own");
            Assert.IsNull(AreaOffer.Waiting(Resort(2, 0, 19), T));
        }

        [Test]
        public void TheSpa_SurvivesASave()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "island-spa-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            SaveSystem.PathOverride = System.IO.Path.Combine(dir, "resort_save.json");
            try
            {
                var resort = Resort(5, 3000, 20);
                Assert.IsTrue(resort.Unlock(BuildingId.Spa));
                var game = new GameController(T, resort, 6, WaveTable.Default8());
                game.LeaveApp();
                var loaded = SaveSystem.LoadOrNew(T).Resort;
                Assert.IsNotNull(loaded.Get(BuildingId.Spa));
                Assert.IsFalse(loaded.Get(BuildingId.Spa).HasWorker);
                Assert.AreEqual(resort.Workers, loaded.Workers);
            }
            finally
            {
                SaveSystem.PathOverride = null;
                System.IO.Directory.Delete(dir, true);
            }
        }

        // P25 through the real screens: wave 6 opens the Bungalows and brings Reputation past 20, so after Claim rewards
        // the Bungalows' offer comes, and Later on it brings the Spa's.
        [Test]
        public void AfterOneWave_BothOffersAreShown_OneAfterTheOther()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "island-p25-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            SaveSystem.PathOverride = System.IO.Path.Combine(dir, "resort_save.json");
            var canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar, BuildingId.Pool };
                var resort = ResortState.Restore(T, 0, 3, 0, 5, 3, ids, new[] { 3, 3, 3, 3 },
                    new[] { true, true, false, true }, 19, 19);   // any finished wave brings at least 1 star
                var game = new GameController(T, resort, 6, WaveTable.Default8());
                canvas.AddComponent<GameUiDriver>().Init(game, () => { }, () => false, b => null, () => { }, false,
                    new MemoryStore());

                game.StartNextWave();
                for (int i = 0; i < 3000 && game.CurrentPhase != WavePhase.WaveComplete; i++) game.Tick(1f);
                Assert.AreEqual(WavePhase.WaveComplete, game.CurrentPhase);
                Assert.GreaterOrEqual(game.Resort.Reputation, 20);

                Press(canvas, "ResultOverlay", "Claim");
                if (Active(canvas, "UpgradeSuggestion")) Press(canvas, "UpgradeSuggestion", "Later");

                Assert.IsTrue(Active(canvas, "AreaOffer"), "the first offer opens");
                Assert.AreEqual("Bungalows", Title(canvas));
                Press(canvas, "AreaOffer", "Later");

                Assert.IsTrue(Active(canvas, "AreaOffer"), "the second offer follows");
                Assert.AreEqual("Spa", Title(canvas));
                Press(canvas, "AreaOffer", "Later");
                Assert.IsFalse(Active(canvas, "AreaOffer"), "then the island");
            }
            finally
            {
                Object.DestroyImmediate(canvas);
                SaveSystem.PathOverride = null;
                System.IO.Directory.Delete(dir, true);
            }
        }

        // Device settings of the test only: the coach hints must never write the real PlayerPrefs.
        sealed class MemoryStore : ISettingsStore
        {
            readonly System.Collections.Generic.Dictionary<string, int> _values = new System.Collections.Generic.Dictionary<string, int>();
            public int GetInt(string key, int fallback) => _values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _values[key] = value;
            public void Save() { }
        }

        static Transform Root(GameObject canvas, string name) => canvas.transform.Find(name);

        static bool Active(GameObject canvas, string name)
        {
            var root = Root(canvas, name);
            return root != null && root.gameObject.activeSelf;
        }

        static void Press(GameObject canvas, string root, string button)
        {
            var found = Root(canvas, root).GetComponentsInChildren<Button>(false).Single(b => b.name == button);
            found.onClick.Invoke();
        }

        static string Title(GameObject canvas) =>
            Root(canvas, "AreaOffer").GetComponentsInChildren<Text>(false).Single(t => t.name == "Title").text;
    }
}
