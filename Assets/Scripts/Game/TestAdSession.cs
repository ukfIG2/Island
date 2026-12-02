using System;
using ResortEmpire.Sim;

namespace ResortEmpire.Game
{
    // CAM-137: one viewing of the test rewarded video. The running wave pauses while it plays (decided 2. 12.) and goes
    // on when it closes. The Energy comes only when the video has played to its end; closing it early gives nothing and
    // changes nothing else. Energy is never a gate: the video is only offered where Speed Up is short of Energy.
    // Plain C# on purpose, so it can be tested without the game; TestVideoUi shows it.
    public sealed class TestAdSession
    {
        // Until the recorded test video exists (CAM-154), a placeholder plays for this long.
        public const float PlaceholderSeconds = 15f;

        readonly GameController _game;
        readonly bool _pausedTheWave;

        public float Length { get; }
        public float Elapsed { get; private set; }
        public bool Over { get; private set; }
        public bool Rewarded { get; private set; }
        public float Progress => Math.Min(1f, Elapsed / Length);

        public TestAdSession(GameController game, float lengthSeconds)
        {
            _game = game;
            Length = Math.Max(1f, lengthSeconds);
            _pausedTheWave = game.ActiveWave != null && !game.IsPaused && game.CurrentPhase != WavePhase.WaveComplete;
            if (_pausedTheWave) game.SetPaused(true);
        }

        // Real seconds: the game speed (x2, x4) does not shorten the video.
        public void Tick(float realSeconds)
        {
            if (Over || realSeconds <= 0f) return;
            Elapsed += realSeconds;
            if (Elapsed >= Length) Finish(watched: true);
        }

        // Closed before the end: no Energy.
        public void Close() => Finish(watched: false);

        void Finish(bool watched)
        {
            if (Over) return;
            Over = true;
            Rewarded = watched;
            if (watched) _game.WatchTestAd();
            if (_pausedTheWave) _game.SetPaused(false);
        }
    }
}
