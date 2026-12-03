#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ResortEmpire.Sim;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ResortEmpire.Game.Promo
{
    // CAM-154: records the 30-second promo video from the running game, in the editor only (menu Resort Empire > Record
    // Promo Video). It plays a resort of its own, saved in the project's Temp folder, so the player's save is never
    // touched, and it puts back any device setting the game writes meanwhile. Every frame is rendered at 1920 x 1080
    // with a fixed 30 frames per second (Time.captureFramerate), and the game's own sound is recorded alongside;
    // Tools/Promo/encode-promo.sh turns both into the presentation MP4 and the in-game WebM.
    //
    // The story, in seconds: 0-3 the title over the island; 3-11 one slow turn around it; 11-20 the buildings one by one,
    // the Restaurant growing from Lv1 to Lv5; 20-27 a wave: guests arrive, the Sudden rush makes the Beach Bar's line
    // grow, a Worker is moved there, it catches up, 5 stars; 27-30 the end card.
    public sealed class PromoRecorder : MonoBehaviour
    {
        public const int Fps = 30;
        public const float Length = 30f;
        public const int Width = 1920, Height = 1080;

        const float Distance = 21.2f;                 // as IslandCamera
        const float Yaw = -37.9f, Elevation = 36.1f;  // the island camera's own view
        static readonly string[] DeviceKeys = { CoachHints.DoneKey, CoachHints.SeenKey };

        public static string FramesFolder => Path.GetFullPath("Temp/PromoFrames");
        public static bool Running { get; private set; }

        struct Stop { public BuildingId Building; public string Name, Need; public float Seconds; }

        static readonly Stop[] Tour =
        {
            new Stop { Building = BuildingId.Reception, Name = "Reception", Need = "Rooms", Seconds = 1.2f },
            new Stop { Building = BuildingId.Restaurant, Name = "Restaurant", Need = "Food", Seconds = 2.6f },
            new Stop { Building = BuildingId.BeachBar, Name = "Beach Bar", Need = "Drinks", Seconds = 1.2f },
            new Stop { Building = BuildingId.Pool, Name = "Pool", Need = "Relax", Seconds = 1.2f },
            new Stop { Building = BuildingId.Bungalows, Name = "Bungalows", Need = "Ocean view", Seconds = 1.2f },
            new Stop { Building = BuildingId.Spa, Name = "Spa", Need = "VIP guests", Seconds = 1.6f },
        };
        const float TourStart = 11f, Glide = 0.45f;

        GameController _game;
        Camera _cam;
        RenderTexture _rt;
        Texture2D _frame;
        Canvas _gameUi;
        CanvasGroup _title, _caption, _endCard;
        Text _captionName, _captionNeed;
        Image _fade, _tint;
        readonly List<float> _audio = new List<float>();
        int _channels;
        readonly Dictionary<string, int> _keysBefore = new Dictionary<string, int>();

        // The device keys as they were before Play mode, noted by the menu: entering Play mode already loads the player's
        // own resort, which marks the coach hints done if it has progress, before the recorder starts.
        const string Memo = "ResortEmpire.Promo.Key.";

        public static void RememberDeviceKeys()
        {
            foreach (var key in DeviceKeys)
                UnityEditor.SessionState.SetInt(Memo + key, PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : int.MinValue);
            UnityEditor.SessionState.SetBool(Memo + "noted", true);
        }

        // Starts a recording in a running game (Play mode).
        public static void Begin()
        {
            if (Running || !Application.isPlaying) return;
            var go = new GameObject("PromoRecorder");
            DontDestroyOnLoad(go);
            go.AddComponent<PromoRecorder>();
        }

        IEnumerator Start()
        {
            Running = true;
            bool noted = UnityEditor.SessionState.GetBool(Memo + "noted", false);
            UnityEditor.SessionState.SetBool(Memo + "noted", false);
            foreach (var key in DeviceKeys)
            {
                int value = noted ? UnityEditor.SessionState.GetInt(Memo + key, int.MinValue)
                    : PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : int.MinValue;
                if (value != int.MinValue) _keysBefore[key] = value;
            }

            // A resort of its own in Temp: every building, Lv2 where the wave needs it, the Restaurant still at Lv1 so it
            // can grow on camera, the Beach Bar without a Worker, and wave 2 (the Sudden rush) next.
            string saveFolder = Path.GetFullPath("Temp/PromoSave");
            if (Directory.Exists(saveFolder)) Directory.Delete(saveFolder, true);
            Directory.CreateDirectory(saveFolder);
            SaveSystem.PathOverride = Path.Combine(saveFolder, "resort_save.json");
            var t = TuningConfig.Default;
            var ids = new[] { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar, BuildingId.Pool,
                BuildingId.Bungalows, BuildingId.Spa };
            var resort = ResortState.Restore(t, 12000, 3, 260, 1, 4, ids, new[] { 2, 1, 2, 2, 2, 1 },
                new[] { true, true, false, true, true, false }, 5, 25);
            SaveSystem.Save(new GameController(t, resort, 2, WaveTable.Default8()));

            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            yield return null;
            yield return null;
            var boot = FindFirstObjectByType<GameBootstrap>();
            _game = boot.Game;
            Press("Play");                                 // the main menu opens with the scene
            yield return null;

            Prepare();
            if (Directory.Exists(FramesFolder)) Directory.Delete(FramesFolder, true);
            Directory.CreateDirectory(FramesFolder);
            Time.captureFramerate = Fps;
            _channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            bool audio = AudioRenderer.Start();

            int frames = Mathf.RoundToInt(Length * Fps);
            for (int f = 0; f < frames; f++)
            {
                Direct(f / (float)Fps, f);
                yield return new WaitForEndOfFrame();
                Capture(f);
                if (audio) RecordAudio();
            }

            if (audio) AudioRenderer.Stop();
            Time.captureFramerate = 0;
            if (audio) WriteWav(Path.Combine(FramesFolder, "audio.wav"));
            Finish();
            Debug.Log("Promo recorded: " + frames + " frames in " + FramesFolder
                + ". Run Tools/Promo/encode-promo.sh to make the videos.");
            Running = false;
            UnityEditor.EditorApplication.isPlaying = false;
        }

        // --- set up ------------------------------------------------------------------------------------------------------

        void Prepare()
        {
            _cam = Camera.main;
            _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            _cam.targetTexture = _rt;
            _frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);

            // The game's interface renders into the same picture, in front of the island.
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.name == "GameUi") _gameUi = canvas;
            if (_gameUi != null)
            {
                _gameUi.renderMode = RenderMode.ScreenSpaceCamera;
                _gameUi.worldCamera = _cam;
                _gameUi.planeDistance = _cam.nearClipPlane + 0.6f;
            }
            BuildOverlay();
        }

        void BuildOverlay()
        {
            var go = new GameObject("PromoOverlay", typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _cam;
            canvas.planeDistance = _cam.nearClipPlane + 0.3f;
            canvas.sortingOrder = 100;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(Width, Height);
            var root = go.transform;

            _tint = Ui.UiFactory.Go(root, "Tint").AddComponent<Image>();
            _tint.color = new Color(0.02f, 0.08f, 0.1f, 0f);
            Ui.UiFactory.Place(_tint.gameObject, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            _title = Group(root, "Title");
            Band(_title.transform, new Vector2(0f, 0.5f), 330f, 0.35f);
            Big(_title.transform, "Island", 170, new Vector2(0f, 60f), Ui.UiFactory.Cream);
            Big(_title.transform, "Resort Empire: Paradise Tycoon", 54, new Vector2(0f, -70f), Ui.UiFactory.Premium);

            _caption = Group(root, "Caption");
            Band(_caption.transform, new Vector2(0f, 0f), 300f, 0.4f, 60f);
            _captionName = Big(_caption.transform, "", 84, new Vector2(0f, -330f), Ui.UiFactory.Cream);
            _captionNeed = Big(_caption.transform, "", 44, new Vector2(0f, -410f), Ui.UiFactory.Premium);

            _endCard = Group(root, "EndCard");
            Big(_endCard.transform, "Island", 160, new Vector2(0f, 110f), Ui.UiFactory.Cream);
            Big(_endCard.transform, "A calm resort tycoon", 60, new Vector2(0f, -10f), Ui.UiFactory.Cream);
            Big(_endCard.transform, "Build  ·  Upgrade  ·  Welcome VIPs", 46, new Vector2(0f, -100f), Ui.UiFactory.Premium);

            _fade = Ui.UiFactory.Go(root, "Fade").AddComponent<Image>();
            _fade.color = new Color(0f, 0f, 0f, 1f);
            Ui.UiFactory.Place(_fade.gameObject, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        static CanvasGroup Group(Transform parent, string name)
        {
            var go = Ui.UiFactory.Go(parent, name);
            Ui.UiFactory.Place(go, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            return group;
        }

        // A soft dark band behind text, so it reads over any part of the island.
        static void Band(Transform parent, Vector2 anchorY, float height, float alpha, float y = 0f)
        {
            var band = Ui.UiFactory.Go(parent, "Band").AddComponent<Image>();
            band.color = new Color(0.02f, 0.08f, 0.1f, alpha);
            var rt = (RectTransform)band.transform;
            rt.anchorMin = new Vector2(0f, anchorY.y);
            rt.anchorMax = new Vector2(1f, anchorY.y);
            rt.pivot = new Vector2(0.5f, anchorY.y);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(0f, height);
        }

        static Text Big(Transform parent, string text, int size, Vector2 pos, Color color)
        {
            var label = Ui.UiFactory.Label(parent, "Text", text, size, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.UiFactory.PlaceFixed(label.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(1800f, size * 1.4f));
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.55f);
            shadow.effectDistance = new Vector2(3f, -3f);
            return label;
        }

        // --- the story ---------------------------------------------------------------------------------------------------

        bool _waveStarted, _rushShown, _moved, _done;
        int _level = 1;

        void Direct(float s, int frame)
        {
            _fade.color = new Color(0f, 0f, 0f, FadeAt(s));
            SetUi(s >= 20f && s < 27f);

            if (s < 3f)                                    // the title over the island
            {
                float k = Smooth(s / 3f);
                Aim(Vector3.zero, Yaw, Mathf.Lerp(42f, Elevation, k), Mathf.Lerp(8.8f, 7.6f, k));
                _title.alpha = Ramp(s, 0.4f, 1.0f) * (1f - Ramp(s, 2.5f, 3.0f));
            }
            else if (s < TourStart)                        // one slow turn around the island
            {
                _title.alpha = 0f;
                float k = Smooth((s - 3f) / (TourStart - 3f));
                // Up a little mid-turn: lower, the far side shows the edge of the sea.
                Aim(Vector3.zero, Yaw - 360f * k, Elevation + 6f * Mathf.Sin(k * Mathf.PI), 7.6f - 0.3f * Mathf.Sin(k * Mathf.PI));
            }
            else if (s < 20f) Visit(s);                    // the buildings one by one
            else if (s < 27f) PlayWave(s);                 // a wave, from the boat to 5 stars
            else                                           // the end card
            {
                _caption.alpha = 0f;
                float k = Smooth((s - 27f) / 3f);
                Aim(Vector3.zero, Yaw + 12f * k, Elevation + 4f * k, Mathf.Lerp(7.0f, 8.4f, k));
                _tint.color = new Color(0.02f, 0.08f, 0.1f, 0.5f * Ramp(s, 27.1f, 27.8f));
                _endCard.alpha = Ramp(s, 27.3f, 28.0f);
            }
        }

        void Visit(float s)
        {
            float start = TourStart;
            Vector3 fromTarget = Vector3.zero;
            float fromElevation = Elevation, fromSize = 7.2f;
            foreach (var stop in Tour)
            {
                var target = Where(stop.Building) + Vector3.up * 0.25f;
                const float closeElevation = 48f, closeSize = 1.75f;
                if (s < start + stop.Seconds)
                {
                    float local = s - start;
                    float k = Smooth(Mathf.Clamp01(local / Glide));
                    Aim(Vector3.Lerp(fromTarget, target, k), Yaw, Mathf.Lerp(fromElevation, closeElevation, k),
                        Mathf.Lerp(fromSize, closeSize, k));
                    _caption.alpha = Ramp(local, Glide * 0.6f, Glide + 0.15f) * (1f - Ramp(local, stop.Seconds - 0.2f, stop.Seconds));
                    _captionName.text = stop.Name;
                    _captionNeed.text = stop.Need;
                    if (stop.Building == BuildingId.Restaurant) Grow(local);
                    return;
                }
                start += stop.Seconds;
                fromTarget = target;
                fromElevation = closeElevation;
                fromSize = closeSize;
            }
        }

        // The Restaurant goes from Lv1 to Lv5 on camera: bigger, more seats, a gold pennant per quality tier.
        void Grow(float local)
        {
            int want = 1 + Mathf.Clamp(Mathf.FloorToInt((local - 0.55f) / 0.42f) + 1, 0, 4);
            while (_level < want && _game.Upgrade(BuildingId.Restaurant)) _level++;
            _captionNeed.text = "Food  ·  Lv " + _level;
        }

        void PlayWave(float s)
        {
            _caption.alpha = 0f;
            Aim(new Vector3(0.6f, 0f, 0.4f), Yaw, Elevation, 6.6f);
            if (!_waveStarted)
            {
                _waveStarted = true;
                _game.SimSpeed = 2f;
                _game.StartNextWave();
                FastForward(3f);                            // the boat is in, the first guests walk up
            }
            if (!_rushShown && s >= 22f)                    // cut: the Sudden rush, the Beach Bar's line grows
            {
                _rushShown = true;
                FastForwardUntil(() => _game.ActiveWave.StatusOf(NeedId.Drinks) == NeedStatus.Bottleneck);
                _game.SimSpeed = 1f;
            }
            if (!_moved && s >= 23.3f)                      // a Worker is moved there: it catches up
            {
                _moved = true;
                _game.MoveWorker(BuildingId.Pool, BuildingId.BeachBar);
                _game.SimSpeed = 2f;
            }
            if (!_done && s >= 24.7f)                       // cut: the wave is complete
            {
                _done = true;
                FastForwardUntil(() => _game.CurrentPhase == WavePhase.WaveComplete);
            }
        }

        void FastForward(float seconds)
        {
            float speed = _game.SimSpeed;
            _game.SimSpeed = 1f;
            for (float t = 0f; t < seconds; t += 0.1f) _game.Tick(0.1f);
            _game.SimSpeed = speed;
        }

        void FastForwardUntil(System.Func<bool> done)
        {
            float speed = _game.SimSpeed;
            _game.SimSpeed = 1f;
            for (int i = 0; i < 5000 && !done(); i++) _game.Tick(0.1f);
            _game.SimSpeed = speed;
        }

        void SetUi(bool on)
        {
            if (_gameUi != null && _gameUi.enabled != on) _gameUi.enabled = on;
        }

        // Where a building stands on the island: its tap area carries its id.
        static Vector3 Where(BuildingId id)
        {
            foreach (var tag in FindObjectsByType<View.BuildingTag>(FindObjectsSortMode.None))
                if (tag.Id == id) return tag.transform.position;
            return Vector3.zero;
        }

        void Aim(Vector3 target, float yaw, float elevation, float size)
        {
            float y = yaw * Mathf.Deg2Rad, e = elevation * Mathf.Deg2Rad;
            var direction = new Vector3(Mathf.Sin(y) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(y) * Mathf.Cos(e));
            _cam.transform.SetPositionAndRotation(target + direction * Distance, Quaternion.LookRotation(-direction));
            _cam.orthographicSize = size;
        }

        // Black at the very start and end, and a short dip at each cut.
        static float FadeAt(float s)
        {
            float a = 1f - Ramp(s, 0f, 0.5f);
            a = Mathf.Max(a, Dip(s, 20f, 0.25f));
            a = Mathf.Max(a, Dip(s, 22f, 0.15f));
            a = Mathf.Max(a, Dip(s, 24.7f, 0.15f));
            a = Mathf.Max(a, Dip(s, 27f, 0.25f));
            return Mathf.Max(a, Ramp(s, 29.5f, 30f));
        }

        static float Dip(float s, float at, float half) => Mathf.Clamp01(1f - Mathf.Abs(s - at) / half);
        static float Ramp(float s, float from, float to) => Mathf.Clamp01((s - from) / (to - from));
        static float Smooth(float k) => k * k * (3f - 2f * k);

        static void Press(string name)
        {
            foreach (var b in FindObjectsByType<Button>(FindObjectsSortMode.None))
                if (b.gameObject.activeInHierarchy && b.name == name) { b.onClick.Invoke(); return; }
        }

        // --- capture -----------------------------------------------------------------------------------------------------

        void Capture(int f)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = _rt;
            _frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(FramesFolder, "frame_" + f.ToString("0000") + ".jpg"), _frame.EncodeToJPG(93));
        }

        void RecordAudio()
        {
            int samples = AudioRenderer.GetSampleCountForCaptureFrame();
            if (samples <= 0) return;
            using (var buffer = new NativeArray<float>(samples * _channels, Allocator.Temp))
            {
                AudioRenderer.Render(buffer);
                for (int i = 0; i < buffer.Length; i++) _audio.Add(buffer[i]);
            }
        }

        // 16-bit PCM WAV of what the game played.
        void WriteWav(string path)
        {
            int rate = AudioSettings.outputSampleRate;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = _audio.Count * 2;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + bytes);
                w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)_channels);
                w.Write(rate);
                w.Write(rate * _channels * 2);
                w.Write((short)(_channels * 2));
                w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                w.Write(bytes);
                foreach (float v in _audio) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
            }
        }

        // The device settings go back to how they were; the Temp save is left behind and never read by the real game.
        void Finish()
        {
            if (_cam != null) _cam.targetTexture = null;
            if (_rt != null) _rt.Release();
            foreach (var key in DeviceKeys)
            {
                if (_keysBefore.TryGetValue(key, out int value)) PlayerPrefs.SetInt(key, value);
                else PlayerPrefs.DeleteKey(key);
            }
            PlayerPrefs.Save();
        }
    }
}
#endif
