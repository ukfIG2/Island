using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ResortEmpire.Game.Ui;
using ResortEmpire.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace ResortEmpire.Game.Tests
{
    // CAM-55 through the real screens: the coach hints of a first session appear at their moments, never as a modal,
    // and a resort with progress gets none. Device settings live in a store of the test, never in PlayerPrefs.
    public class CoachHintUiTests
    {
        sealed class MemoryStore : ISettingsStore
        {
            public readonly Dictionary<string, int> Values = new Dictionary<string, int>();
            public int GetInt(string key, int fallback) => Values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => Values[key] = value;
            public void Save() { }
        }

        GameObject _canvas;
        string _dir;
        MemoryStore _store;

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "island-coach-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_dir);
            SaveSystem.PathOverride = System.IO.Path.Combine(_dir, "resort_save.json");
            _canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            _store = new MemoryStore();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_canvas);
            SaveSystem.PathOverride = null;
            System.IO.Directory.Delete(_dir, true);
        }

        GameController Start(ResortState resort, int nextWave)
        {
            var game = new GameController(TuningConfig.Default, resort, nextWave, WaveTable.Default8());
            _canvas.AddComponent<GameUiDriver>().Init(game, () => { }, () => false, b => null, () => { }, false, _store);
            return game;
        }

        Transform Coach => _canvas.transform.Find("CoachHint");
        bool CoachShown => Coach.gameObject.activeSelf;
        string CoachText => Coach.GetComponentsInChildren<Text>(false).Single(t => t.name == "Text").text;

        void Press(string root, string button) =>
            _canvas.transform.Find(root).GetComponentsInChildren<Button>(false).Single(b => b.name == button).onClick.Invoke();

        [Test]
        public void AFirstSession_GetsTheHintsAtTheirMoments()
        {
            var game = Start(ResortState.NewGame(TuningConfig.Default), 1);
            Assert.IsTrue(CoachShown, "a new resort starts with the first hint");
            Assert.AreEqual(CoachHints.Text(CoachHint.StartWave), CoachText);

            game.StartNextWave();
            Assert.IsTrue(CoachShown);
            Assert.AreEqual(CoachHints.Text(CoachHint.WavePanel), CoachText, "the wave panel is explained once the wave runs");

            Press("CoachHint", "GotIt");
            Assert.IsFalse(CoachShown, "Got it closes it, and the wave runs on");
            Assert.AreEqual(WavePhase.WaveIncoming, game.CurrentPhase, "nothing paused the wave");

            for (int i = 0; i < 3000 && game.CurrentPhase != WavePhase.WaveComplete; i++) game.Tick(1f);
            Assert.IsTrue(CoachShown, "the result gets its hint");
            Assert.AreEqual(CoachHints.Text(CoachHint.Result), CoachText);

            Press("ResultOverlay", "Claim");
            Assert.IsFalse(CoachShown, "claiming the rewards retires the result hint");
            int seen = _store.Values[CoachHints.SeenKey];
            Assert.AreEqual((1 << (int)CoachHint.StartWave) | (1 << (int)CoachHint.WavePanel) | (1 << (int)CoachHint.Result), seen,
                "three hints shown; the line and Worker hints wait for their moments");
        }

        [Test]
        public void SkipTutorial_EndsTheHints_ForTheDevice()
        {
            Start(ResortState.NewGame(TuningConfig.Default), 1);
            Press("CoachHint", "SkipTutorial");
            Assert.IsFalse(CoachShown);
            Assert.AreEqual(1, _store.Values[CoachHints.DoneKey]);
        }

        [Test]
        public void AResortWithProgress_ShowsNoHint()
        {
            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar };
            var resort = ResortState.Restore(TuningConfig.Default, 0, 3, 0, 2, 2, ids, new[] { 1, 1, 1 }, new[] { true, true, false });
            Start(resort, 3);
            Assert.IsFalse(CoachShown);
        }

        [Test]
        public void TheHint_IsNeverAModal()
        {
            Start(ResortState.NewGame(TuningConfig.Default), 1);
            var targets = Coach.GetComponentsInChildren<Graphic>(true).Where(g => g.raycastTarget).ToList();
            CollectionAssert.AreEquivalent(new[] { "GotIt", "SkipTutorial" }, targets.Select(g => g.name),
                "only its two buttons take taps; the island and panels under it stay usable");
        }
    }
}
