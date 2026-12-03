using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ResortEmpire.Game.Ui
{
    // CAM-137 (S18, P27): the test rewarded video, full screen. It plays the clip in Resources/TestAd/test-ad, recorded
    // from our own game (CAM-154); until that exists a placeholder card plays for TestAdSession.PlaceholderSeconds. A thin
    // bar shows how far it has played (a bar, never a countdown). Close ends it early without Energy.
    public sealed class TestVideoUi
    {
        public const string ClipPath = "TestAd/test-ad";

        readonly GameController _game;
        readonly GameObject _root;
        readonly RawImage _screen;
        readonly GameObject _placeholder;
        readonly RectTransform _bar;
        readonly Text _note;
        VideoPlayer _player;
        RenderTexture _texture;
        TestAdSession _session;
        float _videoLast, _waited;         // the clip's own clock, and how long it has taken to start
        bool _videoEnded;

        public GameObject Root => _root;
        public bool Showing => _root.activeSelf;

        public TestVideoUi(Transform canvas, GameController game)
        {
            _game = game;
            var backdrop = UiFactory.Go(canvas, "TestVideo").AddComponent<Image>();
            backdrop.color = new Color(0.02f, 0.05f, 0.06f, 1f);   // full screen and opaque: it blocks every tap behind it
            _root = backdrop.gameObject;
            UiFactory.Place(_root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var label = UiFactory.Label(_root.transform, "Label", "Test ad", 24, UiFactory.CreamDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            UiFactory.PlaceFixed(label.gameObject, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -30f), new Vector2(300f, 40f));
            var close = UiFactory.TextButton(_root.transform, "Close", "Close", 24, UiFactory.PanelLight, UiFactory.Cream, OnClose);
            UiFactory.PlaceFixed(close.gameObject, Vector2.one, Vector2.one, new Vector2(-30f, -24f), new Vector2(150f, 56f));

            // 16:9 picture in the middle of the 1920 x 1080 canvas.
            _screen = UiFactory.Go(_root.transform, "Screen").AddComponent<RawImage>();
            _screen.color = Color.white;
            _screen.raycastTarget = false;
            UiFactory.PlaceFixed(_screen.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1280f, 720f));

            var placeholder = UiFactory.PanelImage(_root.transform, "Placeholder", UiFactory.Panel);
            placeholder.raycastTarget = false;
            _placeholder = placeholder.gameObject;
            UiFactory.PlaceFixed(_placeholder, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1280f, 720f));
            var bolt = UiFactory.Icon(_placeholder.transform, "Bolt", UiFactory.Bolt, UiFactory.Recovering);
            UiFactory.PlaceFixed(bolt.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(150f, 150f));
            var title = UiFactory.Label(_placeholder.transform, "Title", "Island", 64, UiFactory.Cream, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.PlaceFixed(title.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1000f, 90f));
            var line = UiFactory.Label(_placeholder.transform, "Line", "A short test video plays here.", 30, UiFactory.CreamDim, TextAnchor.MiddleCenter);
            UiFactory.PlaceFixed(line.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), new Vector2(1000f, 50f));

            var track = UiFactory.PanelImage(_root.transform, "Progress", UiFactory.PanelShade);
            track.raycastTarget = false;
            UiFactory.PlaceFixed(track.gameObject, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 96f), new Vector2(1280f, 10f));
            var fill = UiFactory.Go(track.transform, "Fill").AddComponent<Image>();
            fill.color = UiFactory.Recovering;
            fill.raycastTarget = false;
            _bar = (RectTransform)fill.transform;
            _bar.anchorMin = Vector2.zero;
            _bar.anchorMax = new Vector2(0f, 1f);
            _bar.offsetMin = Vector2.zero;
            _bar.offsetMax = Vector2.zero;

            _note = UiFactory.Label(_root.transform, "Reward", "", 26, UiFactory.Cream, TextAnchor.MiddleCenter);
            UiFactory.PlaceFixed(_note.gameObject, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(1000f, 50f));

            _root.SetActive(false);
        }

        // The test ad was tapped: the video opens and the wave pauses behind it.
        public void Open()
        {
            if (Showing) return;
            var clip = Resources.Load<VideoClip>(ClipPath);
            _root.SetActive(true);
            _note.text = "+" + _game.TestAdEnergy + " Energy when the video ends";
            _placeholder.SetActive(clip == null);
            _screen.gameObject.SetActive(clip != null);
            if (clip != null) PlayClip(clip);
            _session = new TestAdSession(_game, clip != null ? (float)clip.length : TestAdSession.PlaceholderSeconds);
            SetBar(0f);
        }

        // Called every frame with real (unscaled) seconds. A playing clip runs the session on its own clock, so the bar and
        // the Energy follow the picture even when the clip starts late; a clip that never starts falls back to real time.
        public void Tick(float realSeconds)
        {
            if (!Showing || _session == null) return;
            float step = realSeconds;
            if (_player != null && _player.clip != null && _screen.gameObject.activeSelf)
            {
                if (_videoEnded) step = _session.Length;
                else if (_player.isPrepared && _player.isPlaying)
                {
                    float t = (float)_player.time;
                    step = Mathf.Max(0f, t - _videoLast);
                    _videoLast = t;
                }
                else
                {
                    _waited += realSeconds;
                    step = _waited > 3f ? realSeconds : 0f;
                }
            }
            _session.Tick(step);
            SetBar(_session.Progress);
            if (_session.Over) Hide();
        }

        void OnClose()
        {
            _session?.Close();
            Hide();
        }

        void PlayClip(VideoClip clip)
        {
            if (_player == null)
            {
                _player = _root.AddComponent<VideoPlayer>();
                _player.playOnAwake = false;
                _player.isLooping = false;
                _player.renderMode = VideoRenderMode.RenderTexture;
                _player.audioOutputMode = VideoAudioOutputMode.None;   // the game's sound settings know nothing of it
                _player.loopPointReached += _ => _videoEnded = true;
            }
            _videoLast = 0f;
            _waited = 0f;
            _videoEnded = false;
            if (_texture == null)
            {
                _texture = new RenderTexture(1280, 720, 0);
                _screen.texture = _texture;
            }
            _player.targetTexture = _texture;
            _player.clip = clip;
            _player.Play();
        }

        void Hide()
        {
            if (_player != null) _player.Stop();
            _session = null;
            _root.SetActive(false);
        }

        void SetBar(float progress) => _bar.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
    }
}
