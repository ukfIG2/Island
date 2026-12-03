using System.Collections.Generic;
using NUnit.Framework;

namespace ResortEmpire.Game.Tests
{
    // CAM-55 (P15, Q-33): five coach hints, each once, Got it and Skip tutorial, none for a resort with progress.
    public class CoachHintsTests
    {
        sealed class MemoryStore : ISettingsStore
        {
            public readonly Dictionary<string, int> Values = new Dictionary<string, int>();
            public int GetInt(string key, int fallback) => Values.TryGetValue(key, out int v) ? v : fallback;
            public void SetInt(string key, int value) => Values[key] = value;
            public void Save() { }
        }

        [Test]
        public void EachHint_ShowsAtItsMoment_AndOnlyOnce()
        {
            var store = new MemoryStore();
            var hints = new CoachHints(store, resortHasProgress: false);
            Assert.IsNull(hints.Current);

            Assert.IsTrue(hints.Trigger(CoachHint.StartWave));
            Assert.AreEqual(CoachHint.StartWave, hints.Current);
            hints.Resolve(CoachHint.StartWave);                 // the wave started
            Assert.IsNull(hints.Current);
            Assert.IsFalse(hints.Trigger(CoachHint.StartWave), "shown once");

            var again = new CoachHints(store, resortHasProgress: true);
            Assert.IsFalse(again.Trigger(CoachHint.StartWave), "remembered on the device, even after a restart");
            Assert.IsFalse(again.Done, "the other four are still to come");
            Assert.IsTrue(again.Trigger(CoachHint.WavePanel));
        }

        [Test]
        public void ANewerMoment_ReplacesTheOlderHint_AndResolvingAnOtherHintChangesNothing()
        {
            var hints = new CoachHints(new MemoryStore(), false);
            hints.Trigger(CoachHint.WavePanel);
            hints.Trigger(CoachHint.Bottleneck);
            Assert.AreEqual(CoachHint.Bottleneck, hints.Current);
            hints.Resolve(CoachHint.WavePanel);
            Assert.AreEqual(CoachHint.Bottleneck, hints.Current, "only the hint shown can be resolved");
            Assert.IsTrue(hints.WasShown(CoachHint.WavePanel));
        }

        [Test]
        public void GotIt_ClosesTheHint_AndAfterTheFifthTheTutorialIsDone()
        {
            var store = new MemoryStore();
            var hints = new CoachHints(store, false);
            foreach (CoachHint hint in System.Enum.GetValues(typeof(CoachHint)))
            {
                Assert.IsFalse(hints.Done);
                Assert.IsTrue(hints.Trigger(hint));
                hints.GotIt();
                Assert.IsNull(hints.Current);
            }
            Assert.IsTrue(hints.Done);
            Assert.AreEqual(1, store.Values[CoachHints.DoneKey]);
        }

        [Test]
        public void SkipTutorial_EndsEveryHint_ForGood()
        {
            var store = new MemoryStore();
            var hints = new CoachHints(store, false);
            hints.Trigger(CoachHint.StartWave);
            hints.Skip();
            Assert.IsTrue(hints.Done);
            Assert.IsNull(hints.Current);
            Assert.IsFalse(hints.Trigger(CoachHint.Bottleneck));
            Assert.IsTrue(new CoachHints(store, false).Done, "remembered");
        }

        [Test]
        public void AResortWithProgress_GetsNoHints()
        {
            var store = new MemoryStore();
            var hints = new CoachHints(store, resortHasProgress: true);
            Assert.IsTrue(hints.Done);
            Assert.IsFalse(hints.Trigger(CoachHint.StartWave));
        }

        [Test]
        public void EveryHint_IsShort_AndNamesNoSatisfactionNumber()
        {
            foreach (CoachHint hint in System.Enum.GetValues(typeof(CoachHint)))
            {
                string text = CoachHints.Text(hint);
                Assert.LessOrEqual(text.Length, 100, hint + " is short");
                Assert.IsFalse(text.Contains("%"), hint + ": no live satisfaction number");
            }
        }
    }
}
