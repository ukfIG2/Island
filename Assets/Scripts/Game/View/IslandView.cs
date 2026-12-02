using System.Collections.Generic;
using ResortEmpire.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ResortEmpire.Game.View
{
    // The island from the web version with our buildings on it. Reads GameController/sim state every frame
    // and reconciles visuals to it; it never changes game state except by reporting building taps to the controller.
    public sealed class IslandView : MonoBehaviour
    {
        // Vadzim's island model, placed exactly as in the web version: raised 0.55 and scaled 8, with the
        // 70° turn stored in the model itself. His sea lies at -2.35, below the beaches.
        const string IslandModel = "Island/cascade-isle-v2";
        const float IslandScale = 8f;
        const float IslandLift = 0.55f;
        const float SeaLevel = -2.35f;

        // Guests are drawn at this fraction of the blockout figure: big enough to read on a phone.
        const float GuestFigureScale = 0.6f;

        const float BeachY = -2.27f;   // sand level of his main beach, just above the sea
        const int MaxSpawnsPerFrame = 4;
        // Walking figures are a sample of the arrivals, as in the web; the rest join their line directly.
        const int MaxWalkingArrivals = 16;

        static readonly Vector3 WalkStart = new Vector3(-1.5f, BeachY + 0.32f * GuestFigureScale, 4.9f);

        GameController _game;
        readonly List<BuildingView> _views = new List<BuildingView>();
        readonly Dictionary<NeedId, BuildingView> _byNeed = new Dictionary<NeedId, BuildingView>();
        GuestFlow _guests;
        WorkerFlow _workers;
        IslandPaths.Network _paths;
        Material _ocean;
        IslandLight _light;
        IslandRain _rain;
        IslandBoats _boats;
        IslandCamera _camera;
        Vector3[] _beachSpots;

        WaveSimulation _trackedSim;
        WaveSimulation _homeFrom;                                   // the wave whose guests have been sent home
        readonly List<Homecoming.Departure> _homecoming = new List<Homecoming.Departure>();
        float _homecomingClock;
        readonly int[] _lastArrived = new int[System.Enum.GetValues(typeof(NeedId)).Length];
        readonly int[] _lastServed = new int[System.Enum.GetValues(typeof(NeedId)).Length];
        int _servedSequence;

        public void Init(GameController game)
        {
            _game = game;
            if (Camera.main != null) _camera = new IslandCamera(Camera.main);
            BuildTerrain();
            _light = new IslandLight(Camera.main, RenderSettings.sun != null ? RenderSettings.sun : FindFirstObjectByType<Light>(),
                _ocean);
            _rain = new IslandRain(transform);
            _boats = new IslandBoats(transform, WalkStart, SeaLevel);
            _guests = new GuestFlow(new GameObject("Guests").transform, GuestFigureScale);
            _workers = new WorkerFlow(new GameObject("Workers").transform,
                id => _paths.Site(PlaceName(BuildingNeeds.Serves(id))),
                (from, to) => _paths.Route(PlaceName(BuildingNeeds.Serves(from)), PlaceName(BuildingNeeds.Serves(to))));

            foreach (BuildingId id in System.Enum.GetValues(typeof(BuildingId))) AddBuilding(id);
        }

        // The camera can be turned and zoomed; the UI offers to bring it back.
        public bool ViewMoved => _camera != null && _camera.Moved;
        public bool Raining => _light != null && _light.Raining;       // the island's weather, also for the sound of rain
        public void ResetView() => _camera?.ResetView();

        // CAM-130: where a construction site's label hangs in the world; null for a building the island does not have.
        public Vector3? SitePoint(BuildingId id)
        {
            foreach (var view in _views)
                if (view.Id == id) return view.SiteLabelWorld;
            return null;
        }

        void Update()
        {
            if (_game == null) return;
            if (_camera != null && _camera.Tick(out var tap)) Tap(tap);
            // The water reflects the sky and catches the sun as seen from the camera.
            if (Camera.main != null) _ocean.SetVector("_ViewDirection", Ocean.WebDirection(-Camera.main.transform.forward));
            _light.Show(_game.NextWaveIndex, _game.CurrentPhase == WavePhase.WaveComplete);
            _light.Tick(Time.deltaTime);
            _rain.Tick(Time.time, _light.Raining);

            var sim = _game.ActiveWave;
            if (sim != _trackedSim) TrackNewWave(sim);

            float animDt = sim != null && sim.IsPaused ? 0f : Time.deltaTime * _game.SimSpeed;
            if (sim != null) ReconcileGuests(sim);
            SendGuestsHome(sim, animDt);
            foreach (var lift in _paths.Lifts) lift.Tick(animDt);
            _guests.Tick(animDt);
            _workers.Sync(_game.Resort, animDt);

            bool showStatus = sim != null && sim.Phase != WavePhase.WaveComplete;
            float time = Time.time;
            foreach (var view in _views)
            {
                bool guests = sim != null && view.ServesGuests;       // the Spa has no line (CAM-46)
                int seated = guests ? sim.SeatedCount(view.Need) : 0;
                int line = guests ? Mathf.Max(0, sim.QueueLength(view.Need) - _guests.InTransit(view.Need)) : 0;
                var status = guests ? sim.StatusOf(view.Need) : NeedStatus.Ok;
                view.Sync(_game.Resort.Get(view.Id), _game.Tuning, SiteAvailable(view.Id), seated, line,
                    status, showStatus, time);
            }

            // The wave's vessels wait at the beach for as long as the wave lasts, Wave Complete included (CAM-142), and
            // after it until the guests going home have boarded (CAM-143).
            bool boarding = _homecoming.Count > 0 || _guests.Departing > 0;
            bool atBeach = Homecoming.VesselWaits(sim?.Phase, boarding);
            _boats.Tick(_game.NextWaveIndex, atBeach, boarding, animDt, Time.time);
        }

        // CAM-143: at Wave Complete the guests walk back from the buildings and board; the impatient ones first.
        void SendGuestsHome(WaveSimulation sim, float dt)
        {
            if (sim != null && sim.Phase == WavePhase.WaveComplete && sim.Result != null && _homeFrom != sim)
            {
                _homeFrom = sim;
                var needs = new List<NeedId>();
                foreach (var view in _views)
                    if (view.ServesGuests && _game.Resort.IsUnlocked(view.Id)) needs.Add(view.Need);
                _homecoming.Clear();
                _homecoming.AddRange(Homecoming.Plan(sim.Result.Stars, sim.Result.Perfect, needs));
                _homecomingClock = 0f;
            }
            if (_homecoming.Count == 0) return;
            _homecomingClock += dt;
            for (int i = 0; i < _homecoming.Count; i++)
            {
                var leaving = _homecoming[i];
                if (leaving.Delay > _homecomingClock) continue;
                var view = _byNeed[leaving.Need];
                _guests.SpawnDeparture(leaving.Need, _paths.Route(PlaceName(leaving.Need), "beach"), view.EntranceWorld,
                    WalkStart, leaving.Impatient ? Homecoming.ImpatientPace : 1f);
                _homecoming.RemoveAt(i--);
            }
        }

        void Tap(Vector2 screen)
        {
            var cam = Camera.main;
            if (cam == null) return;

            var ray = cam.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out var hit, 200f)) return;
            var tag = hit.collider.GetComponentInParent<BuildingTag>();
            if (tag != null) _game.RaiseBuildingTapped(tag.Id);
        }

        void TrackNewWave(WaveSimulation sim)
        {
            _trackedSim = sim;
            // Count from where the wave stands: a wave restored from a save is already under way, and the guests that
            // arrived before must stand in their lines, not walk in from the boat again. A new wave starts at zero.
            foreach (NeedId need in System.Enum.GetValues(typeof(NeedId)))
            {
                _lastArrived[(int)need] = sim != null ? sim.ArrivedUnits(need) : 0;
                _lastServed[(int)need] = sim != null ? sim.ServedUnits(need) : 0;
            }
            _guests.ClearArrivals();
        }

        void ReconcileGuests(WaveSimulation sim)
        {
            foreach (var pair in _byNeed)
            {
                var need = pair.Key;
                var view = pair.Value;
                int index = (int)need;

                int arrived = sim.ArrivedUnits(need);
                int newcomers = arrived - _lastArrived[index];
                _lastArrived[index] = arrived;
                int line = Mathf.Max(0, sim.QueueLength(need) - _guests.InTransit(need));
                var arrival = _paths.Route("beach", PlaceName(need));
                for (int k = 0; k < Mathf.Min(newcomers, MaxSpawnsPerFrame); k++)
                {
                    if (_guests.ArrivalsWalking >= MaxWalkingArrivals) break;
                    _guests.SpawnArrival(need, arrival, WalkStart, view.QueueSlotWorld(Mathf.Min(line + k, 11)));
                }

                int served = sim.ServedUnits(need);
                int finished = served - _lastServed[index];
                _lastServed[index] = served;
                var stroll = _paths.Route(PlaceName(need), "beach");
                for (int k = 0; k < Mathf.Min(finished, 2); k++)
                    if (++_servedSequence % 3 == 0)
                        _guests.SpawnLeisure(need, stroll, view.EntranceWorld,
                            _beachSpots[(_servedSequence / 3) % _beachSpots.Length]);
            }
        }

        // Where each need is served, as the web routes name the places.
        static string PlaceName(NeedId need)
        {
            switch (need)
            {
                case NeedId.Rooms: return "reception";
                case NeedId.Food: return "food";
                case NeedId.Drinks: return "drinks";
                case NeedId.Relax: return "relax";
                default: return "oceanView";
            }
        }

        // A construction site is marked once its gate is open: its wave is done, or for the Spa, enough Reputation.
        bool SiteAvailable(BuildingId id) => ResortState.IsUnlockable(id) && _game.Resort.GateOpen(id);

        // Each building stands on its plot of Ivan's layout (island-paths.json); a wave building's line points to where
        // its guests' route from the beach ends. The Spa (plot building_9) has no guests and so no route (CAM-46).
        void AddBuilding(BuildingId id)
        {
            bool wave = BuildingNeeds.IsWaveBuilding(id);
            string place = wave ? PlaceName(BuildingNeeds.Serves(id)) : "spa";
            var site = _paths.Site(place);
            if (site == null) return;                  // a path export without this plot: the building is not drawn
            Vector3 approach;
            if (wave)
            {
                var arrival = _paths.Route("beach", place).Points;
                approach = arrival[arrival.Length - 1];
            }
            else approach = site.Entrance;
            var view = new BuildingView(transform, id, site, approach, GuestFigureScale);
            _views.Add(view);
            if (view.ServesGuests) _byNeed[view.Need] = view;
        }

        void BuildTerrain()
        {
            var t = transform;
            BuildIslandModel(t);
            _paths = IslandPaths.Build(t);
            _ocean = Ocean.Build(t, SeaLevel, _paths.Shore);

            // Spots on his main beach where served guests stroll to.
            float y = BeachY + 0.32f * GuestFigureScale;
            _beachSpots = new[]
            {
                new Vector3(-4f, y, 4.8f), new Vector3(-3f, y, 4.8f), new Vector3(-2f, y, 4.8f), new Vector3(-1f, y, 4.8f),
                new Vector3(-3.5f, y, 5.1f), new Vector3(-2.5f, y, 5.1f), new Vector3(-1.5f, y, 5.1f), new Vector3(0f, y, 5.1f)
            };
        }

        static void BuildIslandModel(Transform parent)
        {
            var island = new GameObject("Island").transform;
            island.SetParent(parent, false);
            island.localPosition = new Vector3(0f, IslandLift, 0f);
            island.localScale = Vector3.one * IslandScale;
            Object.Instantiate(Resources.Load<GameObject>(IslandModel), island, false);

            // Same tuning as the web: nothing on the island is metal, the surface stays matte, the 2K normal
            // map is pushed a little for small-scale detail, and textures stay sharp at a slant.
            foreach (var r in island.GetComponentsInChildren<MeshRenderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
                var m = r.material;
                m.SetFloat("metallicFactor", 0f);
                m.SetFloat("roughnessFactor", 0.92f);
                m.SetFloat("normalTexture_scale", 1.28f);
                foreach (var name in m.GetTexturePropertyNames())
                    if (m.GetTexture(name) is Texture2D texture) texture.anisoLevel = 8;
            }
        }
    }
}
