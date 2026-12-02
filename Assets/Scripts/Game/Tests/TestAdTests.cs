using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ResortEmpire.Game.Ui;
using ResortEmpire.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace ResortEmpire.Game.Tests
{
    // CAM-137: the test rewarded video. The wave pauses while it plays, the Energy comes only when it ends, and closing
    // it early gives nothing and changes nothing else.
    public class TestAdTests
    {
        sealed class MemoryStore : ISettingsStore
        {
            readonly Dictionary<string, int> _values = new Dictionary<string, int>();
            public int GetInt(string key, int fallback) => _values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => _values[key] = value;
            public void Save() { }
        }

        string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "island-testad-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_dir);
            SaveSystem.PathOverride = System.IO.Path.Combine(_dir, "resort_save.json");
        }

        [TearDown]
        public void TearDown()
        {
            SaveSystem.PathOverride = null;
            System.IO.Directory.Delete(_dir, true);
        }

        static GameController RunningWave()
        {
            var t = TuningConfig.Default;
            var game = new GameController(t, ResortState.NewGame(t), 1, WaveTable.Default8());
            game.StartNextWave();
            for (int i = 0; i < 10; i++) game.Tick(1f);
            return game;
        }

        [Test]
        public void TheWavePauses_WhileTheVideoPlays_AndTheEnergyComesAtTheEnd()
        {
            var game = RunningWave();
            int energy = game.Resort.Energy;
            float time = game.ActiveWave.TimeInWave;

            var session = new TestAdSession(game, 15f);
            Assert.IsTrue(game.IsPaused, "decided 2. 12.: the game pauses while the video plays");
            for (int i = 0; i < 14; i++)
            {
                session.Tick(1f);
                game.Tick(1f);
            }
            Assert.AreEqual(time, game.ActiveWave.TimeInWave, "the wave stood still");
            Assert.AreEqual(energy, game.Resort.Energy, "no Energy before the end");
            Assert.IsFalse(session.Over);

            session.Tick(1f);
            Assert.IsTrue(session.Over);
            Assert.IsTrue(session.Rewarded);
            Assert.AreEqual(energy + game.TestAdEnergy, game.Resort.Energy);
            Assert.AreEqual(3, game.TestAdEnergy, "+3 Energy, one Speed Up's worth");
            Assert.IsFalse(game.IsPaused, "the wave goes on");
        }

        [Test]
        public void ClosingTheVideoEarly_GivesNoEnergy_AndChangesNothingElse()
        {
            var game = RunningWave();
            int energy = game.Resort.Energy, coins = game.Resort.Coins;
            var session = new TestAdSession(game, 15f);
            session.Tick(14.9f);
            session.Close();
            Assert.IsTrue(session.Over);
            Assert.IsFalse(session.Rewarded);
            Assert.AreEqual(energy, game.Resort.Energy);
            Assert.AreEqual(coins, game.Resort.Coins);
            Assert.IsFalse(game.IsPaused, "the wave goes on");
            session.Tick(5f);
            Assert.AreEqual(energy, game.Resort.Energy, "a closed video stays closed");
        }

        [Test]
        public void TheVideo_RunsOnRealSeconds_WhateverTheGameSpeed()
        {
            var game = RunningWave();
            game.SimSpeed = 4f;
            var session = new TestAdSession(game, 15f);
            session.Tick(7.5f);
            Assert.AreEqual(0.5f, session.Progress, 1e-4f);
        }

        [Test]
        public void WithNoScreenToShowIt_TheEnergyIsGrantedAtOnce()
        {
            var game = RunningWave();
            int energy = game.Resort.Energy;
            game.RequestTestAd();
            Assert.AreEqual(energy + game.TestAdEnergy, game.Resort.Energy);
        }

        // Through the real screens: tapping the test ad opens the video over the paused wave; Close gives nothing.
        [Test]
        public void TheTestAd_OpensTheVideoScreen_AndCloseGivesNothing()
        {
            var canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var game = RunningWave();
                canvas.AddComponent<GameUiDriver>().Init(game, () => { }, () => false, b => null, () => { }, false, new MemoryStore());
                int energy = game.Resort.Energy;

                game.RequestTestAd();
                var video = canvas.transform.Find("TestVideo");
                Assert.IsTrue(video.gameObject.activeSelf, "the video opens");
                Assert.IsTrue(game.IsPaused);
                Assert.IsFalse(canvas.transform.Find("ResumeOverlay")?.gameObject.activeSelf ?? false,
                    "the paused-wave card waits behind the video");
                Assert.AreEqual(energy, game.Resort.Energy, "nothing yet");

                video.GetComponentsInChildren<Button>(false).Single(b => b.name == "Close").onClick.Invoke();
                Assert.IsFalse(video.gameObject.activeSelf);
                Assert.AreEqual(energy, game.Resort.Energy);
                Assert.IsFalse(game.IsPaused);
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }
    }
}
