namespace ResortEmpire.Game
{
    public enum CoachHint { StartWave, WavePanel, Bottleneck, WorkerMoved, Result }

    // CAM-55 (P15, Q-33): five short coach hints for the first session, each at the moment it is about: Start wave, the
    // wave panel, the first line that grows too long, moving a Worker there, the result. Each shows once, "Got it" closes
    // it and "Skip tutorial" ends them all; a resort that already has progress gets none. What has been shown is kept on
    // the device. The hints never pause or block the game: this class only decides what to show. Plain C# on purpose,
    // so it can be tested without the game (CoachHintUi draws it).
    public sealed class CoachHints
    {
        public const string DoneKey = "island.tutorialDone";
        public const string SeenKey = "island.tutorialSeen";   // bit mask of the hints already shown
        const int AllHints = (1 << 5) - 1;

        readonly ISettingsStore _store;
        bool _done;
        int _seen;

        public CoachHint? Current { get; private set; }
        public bool Done => _done;

        public CoachHints(ISettingsStore store, bool resortHasProgress)
        {
            _store = store;
            _done = store.GetInt(DoneKey, 0) != 0;
            _seen = store.GetInt(SeenKey, 0);
            // A resort played before any hint was shown is not a first session.
            if (!_done && _seen == 0 && resortHasProgress) Finish();
        }

        public bool WasShown(CoachHint hint) => (_seen & Bit(hint)) != 0;

        // The moment for a hint has come: it shows unless it was shown before; a newer moment replaces an older hint.
        // True when it is now the current hint.
        public bool Trigger(CoachHint hint)
        {
            if (_done || WasShown(hint)) return false;
            _seen |= Bit(hint);
            _store.SetInt(SeenKey, _seen);
            _store.Save();
            Current = hint;
            return true;
        }

        // The moment has passed (the wave started, ended, the result was claimed): the hint goes quietly.
        public void Resolve(CoachHint hint)
        {
            if (Current == hint) Retire();
        }

        public void GotIt() => Retire();

        public void Skip() => Finish();

        public static string Text(CoachHint hint)
        {
            switch (hint)
            {
                case CoachHint.StartWave:
                    return "Your first guests are on their way. Tap START WAVE when you are ready.";
                case CoachHint.WavePanel:
                    return "This panel shows every line. Short lines are fine; look out for \"Queue growing\".";
                case CoachHint.Bottleneck:
                    return "A line is growing. Tap its building to send a Worker there.";
                case CoachHint.WorkerMoved:
                    return "Moving a Worker is free. The building they left works slower now.";
                default:
                    return "Stars come from how long guests waited. Claim your rewards, then improve what was slow.";
            }
        }

        static int Bit(CoachHint hint) => 1 << (int)hint;

        void Retire()
        {
            Current = null;
            if ((_seen & AllHints) == AllHints) Finish();
        }

        void Finish()
        {
            _done = true;
            Current = null;
            _store.SetInt(DoneKey, 1);
            _store.Save();
        }
    }
}
