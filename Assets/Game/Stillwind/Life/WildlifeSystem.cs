using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

namespace Stillwind
{
    /// <summary>All animals of the island. Add this one component to the scene, it finds and makes everything else itself.
    /// It decides who is out today, who gets how much care, and poses all bodies in one job per frame.</summary>
    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class WildlifeSystem : MonoBehaviour
    {
        [Header("How many")]
        [Tooltip("1 is the planned number of animals. Less for slow machines or lonely islands.")]
        [Range(0.2f, 1.2f)] public float density = 1f;
        [Tooltip("Most animals that are posed in every frame. The others take turns.")]
        [Range(2, 24)] public int fullDetail = 12;
        [Tooltip("Up to this distance animals may be posed in every frame, in metres.")]
        public float fullRange = 34f;
        [Tooltip("Up to this distance they are posed in every second frame, beyond it in every fourth.")]
        public float nearRange = 68f;
        [Tooltip("The same number always makes the same animals.")]
        public uint seed = 2027;

        [Header("Places (empty: found by name)")]
        [Tooltip("The far flocks circle around this. Empty: the place whale_rock, else the sky north of the lake.")]
        public Transform whaleRock;
        [Tooltip("End of the pier. Fish live below it. Empty: the place pier, else the harbour path.")]
        public Transform pier;

        [Header("Crowds")]
        public bool crowds = true;

        public static WildlifeSystem Current { get; private set; }
        /// <summary>Parent of all animals.</summary>
        public static Transform Home { get; private set; }
        /// <summary>Everything with a skeleton, out or not.</summary>
        public IReadOnlyList<Animal> Animals => _animals;
        /// <summary>The companion, or null without its model.</summary>
        public Fox Fox { get; private set; }
        /// <summary>The dolphins of the open sea.</summary>
        public DolphinPod Dolphins => _pod;

        static readonly ProfilerMarker s_Think = new ProfilerMarker("Wildlife.Think"), s_Write = new ProfilerMarker("Wildlife.Write"), s_Crowds = new ProfilerMarker("Wildlife.Crowds");

        readonly List<Animal> _animals = new List<Animal>();
        readonly List<Haunts> _groups = new List<Haunts>();
        readonly List<Animal> _posed = new List<Animal>();
        NativeArray<RigRef> _refs;
        JobHandle _rigs, _crowdJobs;
        Animal[] _nearest;
        Herd _herd; Flock _flock; Family _family; Colony _colony;
        Flutter _flutterA, _flutterB;
        FishSchools _fish; Butterflies _butterflies, _dragonflies; FarBirds _far; Mantas _mantas;
        DolphinPod _pod;
        float _sort, _census, _fishSeen;
        bool _built, _running;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Current = null; Home = null; }

        // ---------------------------------------------------------------- for others

        /// <summary>Something loud happened: everything alive within the radius takes fright.</summary>
        public void Startle(Vector3 position, float radius)
        {
            if (!_built) return;
            Senses.Startle(position, radius);
            _fish?.Startle(position, radius);
            _butterflies?.Startle(position, radius);
            _dragonflies?.Startle(position, radius);
        }

        /// <summary>Adds a spot where birds may sit, for example the top of a post that was built later.</summary>
        public void AddPerch(Vector3 top) => Perches.Add(top);

        /// <summary>The closest animal that is out, or null.</summary>
        public static Animal Nearest(Vector3 at, float reach, Animal except = null)
        {
            if (Current == null) return null;
            Animal best = null;
            reach *= reach;
            var all = Current._animals;
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i];
                if (a == except || !a.Present || a.Detail == Detail.Hidden) continue;
                float d = (a.Position - at).sqrMagnitude;
                if (d < reach) { reach = d; best = a; }
            }
            return best;
        }

        /// <summary>The closest one of a kind that is out and fits, or null.</summary>
        public static T Nearest<T>(Vector3 at, float reach, Func<T, bool> fits = null) where T : Animal
        {
            if (Current == null) return null;
            T best = null;
            reach *= reach;
            var all = Current._animals;
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i] is T a) || !a.Present || a.Detail == Detail.Hidden || a.Concealed) continue;
                float d = (a.Position - at).sqrMagnitude;
                if (d < reach && (fits == null || fits(a))) { reach = d; best = a; }
            }
            return best;
        }

        /// <summary>The butterflies over the meadows, or null. Only for thinking and acting, when no job is at work on them.</summary>
        internal static Butterflies Meadow => Current != null ? Current._butterflies : null;

        // ---------------------------------------------------------------- life cycle

        void OnEnable()
        {
            Current = this;
            Progress.LandmarkWoken += OnWoken;
            Progress.Reset += OnReset;
            FishFood.Thrown += OnFood;
            ShakeTree.Shaken += OnShaken;
        }

        void OnDisable()
        {
            Finish();
            Progress.LandmarkWoken -= OnWoken;
            Progress.Reset -= OnReset;
            FishFood.Thrown -= OnFood;
            ShakeTree.Shaken -= OnShaken;
            if (Current == this) Current = null;
        }

        void OnDestroy()
        {
            Finish();
            foreach (var a in _animals) a.Dispose();
            _animals.Clear();
            _fish?.Dispose(); _butterflies?.Dispose(); _dragonflies?.Dispose(); _far?.Dispose(); _mantas?.Dispose();
            _pod?.Dispose();
            _fish = null; _butterflies = _dragonflies = null; _far = null; _mantas = null;
            if (_refs.IsCreated) _refs.Dispose();
            Habitat.Release();
        }

        void Finish()
        {
            if (!_running) return;
            _running = false;
            _rigs.Complete();
            _crowdJobs.Complete();
        }

        void OnWoken(Landmark which)
        {
            if (!_built) return;
            Fox?.Rejoice();
            string place = which switch { Landmark.Windmill => "windmill", Landmark.Stones => "stones", Landmark.Sluice => "sluice", Landmark.GiantTree => "giant_tree", Landmark.Lighthouse => "lighthouse", _ => "summit" };
            if (Island.HasPlace(place)) _far?.Celebrate(Island.Place(place));
        }

        // Another journey begins. Everybody goes home unseen, forgets whom they have met, and is posed afresh.
        void OnReset()
        {
            if (!_built) return;
            Finish();
            _posed.Clear();
            Senses.Settle();
            _flock.StartOver();
            foreach (var g in _groups) g.StartOver();
            foreach (var a in _animals)
            {
                a.StartOver();
                if (!a.Present) continue;
                a.Depart();
                a.SetDetail(Detail.Hidden);
                a.Arrive();
            }
            _census = _sort = 0f;
        }

        // Whoever sat in that tree does not any more.
        void OnShaken(Vector3 crown, int kind)
        {
            if (!_built) return;
            for (int i = 0; i < _animals.Count; i++) if (_animals[i] is Songbird b && b.Present) b.Shaken(crown);
        }

        void OnFood(Vector3 at)
        {
            if (!_built) return;
            _family?.Offer(at);
            _colony?.Offer(at);
            _fish?.Feed(at);
        }

        // ---------------------------------------------------------------- building

        static Vector3 Spot(string place, Vector3 fallback)
        {
            if (Island.HasPlace(place)) return Island.Place(place);
            return new Vector3(fallback.x, Island.Height(fallback.x, fallback.z), fallback.z);
        }

        T Add<T>(T animal, float shows) where T : Animal
        {
            if (!animal.Exists) return null;
            animal.Shows = shows;
            _animals.Add(animal);
            return animal;
        }

        void Build()
        {
            _built = true;
            Senses.Clear(); Senses.Refresh(0f);
            Rabbit.Forget();
            Perches.Clear();
            Habitat.Prepare();
            var home = new GameObject("Wildlife");
            home.transform.SetParent(transform, false);
            Home = home.transform;
            uint s = seed * 977u + 13u;

            Vector3 gate = Spot("forest_gate", new Vector3(-128f, 0f, -8f)), forest = Spot("giant_tree", new Vector3(-215f, 0f, 40f)), plaza = Spot("plaza", new Vector3(0f, 0f, -208f));
            Vector3 lake = Spot("lake_centre", new Vector3(166f, 0f, 32f)), dock = Spot("lake_dock", new Vector3(112f, 0f, 34f)), beach = Spot("beach", new Vector3(150f, 0f, -226f));
            Vector3 light = Spot("lighthouse", new Vector3(250f, 0f, -214f)), pierEnd = pier != null ? pier.position : Island.HasPlace("pier") ? Island.Place("pier") : new Vector3(6f, 0f, -265f);
            Vector3 bay = new Vector3(pierEnd.x + 14f, 0f, pierEnd.z - 34f);

            Fox = Add(new Fox(gate, forest, s++), 0f);

            _herd = new Herd(s++);
            _herd.AddHome(Vector3.Lerp(gate, forest, 0.3f)); _herd.AddHome(forest + new Vector3(34f, 0f, 22f)); _herd.AddHome(forest + new Vector3(-6f, 0f, -52f)); _herd.AddHome(forest + new Vector3(12f, 0f, 66f));
            // And the trees north of the lake, twenty steps from the water.
            _herd.AddHome(Beside(new Vector3(136f, 0f, 89f), 0f, 5f, s));
            _herd.Settle();
            var doe = new Deer(_herd, false, s++, 1f);
            Add(doe, 0.2f);
            Add(new Deer(_herd, false, s++, 0.58f, doe), 0.45f);
            Add(new Deer(_herd, false, s++, 0.94f), 0.6f);
            Add(new Deer(_herd, true, s++, 1.05f), 0.7f);
            _groups.Add(_herd);

            _flock = new Flock(Spot("pasture", new Vector3(-140f, 0f, -140f)), s++);
            Sheep ewe = null;
            for (int i = 0; i < 6; i++)
            {
                bool lamb = i == 3 || i == 5;
                var sheep = new Sheep(_flock, s++, lamb ? 0.56f : 1f + (i % 3 - 1) * 0.05f, lamb ? ewe : null);
                if (Add(sheep, 0.1f + i * 0.13f) == null) break;
                if (!lamb) ewe = sheep;
                if (i == 2) sheep.Rig.Eyes.Paint("fleece", new Color(0.3f, 0.27f, 0.26f));      // there is always one
                else sheep.Rig.Eyes.Paint("fleece", Color.Lerp(new Color(0.93f, 0.89f, 0.82f), Color.white, i * 0.2f));
            }

            Add(new Cat(plaza, s++), 0.1f);
            Add(new Dog(plaza, s++), 0.1f);

            Color[] furs = { Color.white, new Color(0.78f, 0.74f, 0.72f), new Color(1.12f, 0.98f, 0.82f) };
            for (int g = 0; g < 2; g++)
            {
                var warren = new Haunts(s++, 15f);
                // Two families, so that one can already wait where you go next.
                string[] places = g == 0 ? new[] { "wheat", "picnic", "camp", "cherry", "viewpoint" } : new[] { "stones", "windmill", "swing", "lavender", "lake_dock" };
                foreach (string p in places) if (Island.HasPlace(p)) warren.AddHome(Beside(Island.Place(p), 12f, 24f, s));
                if (warren.Homeless) warren.AddHome(plaza + new Vector3(-40f, 0f, 40f));
                for (int i = 0; i < 3 - g; i++)
                {
                    var r = Add(new Rabbit(warren, s++, i == 2 ? 0.66f : 0.95f + 0.1f * i), 0.15f + 0.24f * i + 0.12f * g);
                    r?.Rig.Eyes.Paint("fur_rabbit", furs[(i + g) % furs.Length]);
                }
                _groups.Add(warren);
            }

            _family = new Family(s++);
            _family.AddHome(OnWater(dock, lake, 14f)); _family.AddHome(lake);
            Duck ahead = null;
            for (int i = 0; i < 5; i++)
            {
                var duck = Add(new Duck(_family, s++, i == 0 ? 1f : 0.5f + 0.02f * i, ahead), i == 0 ? 0.1f : 0.16f + 0.13f * i);
                if (duck == null) break;
                ahead = duck;
            }
            _groups.Add(_family);

            _colony = new Colony(s++);
            _colony.AddHome(new Vector3(pierEnd.x, 2f, pierEnd.z + 14f)); _colony.AddHome(light); _colony.AddHome(beach);
            for (int i = 0; i < 4; i++) Add(new Gull(_colony, s++), 0.1f + 0.2f * i);
            _groups.Add(_colony);

            _flutterA = new Flutter("song_a", s++); _flutterB = new Flutter("song_b", s++);
            foreach (string p in new[] { "plaza", "picnic", "stones", "giant_tree", "mill", "ruins" }) if (Island.HasPlace(p)) _flutterA.AddHome(Beside(Island.Place(p), 7f, 16f, s++));
            foreach (string p in new[] { "windmill", "camp", "forest_gate", "cherry", "lake_dock", "viewpoint", "swing" }) if (Island.HasPlace(p)) _flutterB.AddHome(Beside(Island.Place(p), 7f, 16f, s++));
            for (int g = 0; g < 2; g++)
            {
                var f = g == 0 ? _flutterA : _flutterB;
                if (f.Homeless) f.AddHome(plaza);
                f.Settle();
                for (int i = 0; i < 3; i++)
                {
                    var b = Add(new Songbird(f, s++), 0.12f + 0.2f * i + 0.08f * g);
                    if (g == 1) b?.Rig.Eyes.Paint("feather_blue", new Color(1.5f, 0.95f, 0.5f));
                }
                _groups.Add(f);
            }

            Add(new Owl(gate, s++), 0.25f);

            var choir = new Choir(s++); choir.AddHome(lake);
            for (int i = 0; i < 3; i++) Add(new Frog(choir, s++, 0.9f + 0.14f * i), 0.2f + 0.25f * i);
            _groups.Add(choir);

            var shore = new Haunts(s++, 30f); shore.AddHome(beach);
            for (int i = 0; i < 3; i++) Add(new Crab(shore, s++, 0.85f + 0.16f * i), 0.15f + 0.25f * i);
            _groups.Add(shore);

            var sea = new Haunts(s++, 38f); sea.AddHome(bay);
            for (int i = 0; i < 2; i++) Add(new Turtle(sea, s++, 1f - 0.18f * i), 0.25f + 0.4f * i);
            _groups.Add(sea);

            _pod = new DolphinPod(Home, seed * 977u + 4099u); // seeds of its own, so that everybody after it stays as it was
            for (int i = 0; i < _pod.Count; i++) Add(_pod.Member(i), 0f);
            if (_pod.Count > 0) _groups.Add(_pod);

            Survey(plaza, pierEnd, light, gate);
            _refs = new NativeArray<RigRef>(Mathf.Max(_animals.Count, 1), Allocator.Persistent);
            _nearest = new Animal[_animals.Count];
            if (crowds) Crowds(s, bay, pierEnd, lake, dock, beach);
            Senses.Refresh(0f);
            Census(true);
        }

        // Posts, roofs and railings for the birds, benches and walls for the cat.
        static void Survey(Vector3 plaza, Vector3 pierEnd, Vector3 light, Vector3 gate)
        {
            Perches.Survey(gate, 7f, 0.8f, 10);
            Perches.Survey(new Vector3(pierEnd.x + 6f, 0f, pierEnd.z + 16f), 24f, 1.25f, 60);
            Perches.Survey(plaza, 40f, 2f, 70);
            Perches.Survey(light, 16f, 1.3f, 30);
            Perches.AddTrees(gate, 42f, 26);
            foreach (string p in new[] { "plaza", "picnic", "stones", "mill", "ruins", "windmill", "camp", "cherry", "lake_dock", "viewpoint", "swing", "giant_tree" })
                if (Island.HasPlace(p)) Perches.AddTrees(Island.Place(p), 44f, 14);
        }

        static Vector3 Beside(Vector3 centre, float min, float max, uint s)
        {
            var rng = Unity.Mathematics.Random.CreateFromIndex(s);
            return Habitat.TrySpot(centre, min, max, 1.2f, Domain.Land, ref rng, out Vector3 at) ? at : centre;
        }

        // From the shore toward the middle of the lake until it is deep enough.
        static Vector3 OnWater(Vector3 shore, Vector3 middle, float extra)
        {
            Vector3 way = middle - shore; way.y = 0f;
            float far = way.magnitude;
            way /= Mathf.Max(far, 0.1f);
            for (float r = 0f; r < far; r += 2f)
            {
                Vector3 p = shore + way * r;
                if (Habitat.Depth(p.x, p.z, out float level) > 0.6f) { p += way * extra; p.y = level; return p; }
            }
            return middle;
        }

        void Crowds(uint s, Vector3 bay, Vector3 pierEnd, Vector3 lake, Vector3 dock, Vector3 beach)
        {
            float amount = density * (Settings.Quality == 0 ? 0.55f : Settings.Quality == 1 ? 0.8f : 1f);
            int N(int n) => Mathf.Max(3, Mathf.RoundToInt(n * amount));
            Vector3 deep = OnWater(new Vector3(pierEnd.x, 0f, pierEnd.z - 2f), bay, 2f);

            _fish = new FishSchools(s++, 90);
            _fish.Add(1, deep, 9f, N(34), 0.3f, 0.85f);
            _fish.Add(0, deep + new Vector3(-7f, 0f, -5f), 8f, N(20), 0.3f, 0.6f);
            _fish.Add(2, bay, 16f, N(9), 0.5f, 0.55f);
            _fish.Add(0, OnWater(beach, bay, 4f), 9f, N(14), 0.28f, 0.6f);
            Vector3 jetty = OnWater(dock, lake, 11f);
            _fish.Add(2, jetty, 8f, N(11), 0.5f, 0.5f);
            _fish.Add(1, jetty + (lake - jetty).normalized * 16f, 11f, N(24), 0.28f, 0.8f);
            if (Pool(out Vector3 pool, out Vector3 stream)) _fish.Add(0, pool, 4.5f, N(10), 0.26f, 0.75f, stream);

            _butterflies = new Butterflies(false, N(44), s++);
            foreach (var (place, r) in new[] { ("stones", 46f), ("picnic", 34f), ("cherry", 44f), ("viewpoint", 28f), ("lavender", 40f), ("windmill", 22f), ("camp", 18f), ("swing", 16f), ("mill", 18f), ("wheat", 26f), ("plaza", 30f) })
                if (Island.HasPlace(place)) _butterflies.AddPatch(Island.Place(place), r);
            _butterflies.AddPatch(new Vector3(-60f, 0f, 20f), 36f); _butterflies.AddPatch(new Vector3(165f, 0f, 104f), 28f);
            _dragonflies = new Butterflies(true, N(12), s++);
            _dragonflies.AddPatch(lake, 95f); _dragonflies.AddPatch(Spot("mill", new Vector3(98f, 0f, -120f)), 22f);

            Vector3 rock = whaleRock != null ? whaleRock.position : Island.HasPlace("whale_rock") ? Island.Place("whale_rock") : new Vector3(40f, 150f, 20f);
            _far = new FarBirds(3, N(40), rock, s++) { WhaleRock = whaleRock };
            foreach (string p in new[] { "lighthouse", "plaza", "giant_tree", "windmill", "lake_centre", "cherry", "viewpoint", "stones" }) if (Island.HasPlace(p)) _far.AddSight(Island.Place(p));
            _mantas = new Mantas(new Vector3(bay.x + 6f, 0f, bay.z - 12f), 40f, 2, s++);
        }

        // The calmest, deepest stretch of the lower river.
        static bool Pool(out Vector3 at, out Vector3 stream)
        {
            at = stream = default;
            var river = Island.Data.river;
            if (river == null) return false;
            float best = 0f;
            for (int i = 3; i < river.Length - 3; i++)
            {
                Vector3 p = At(river[i]), a = At(river[i - 2]), b = At(river[i + 2]);
                float slope = Mathf.Abs(b.y - a.y) / Mathf.Max(Vector3.Distance(a, b), 0.1f), deep = p.y - Island.Height(p.x, p.z);
                if (deep < 0.55f || slope > 0.05f || p.y > Island.Data.lakeLevel - 0.5f) continue;
                float score = deep * (1f - slope * 12f);
                if (score <= best) continue;
                best = score;
                at = p;
                Vector3 flow = b - a; flow.y = 0f;
                stream = flow.normalized * 0.45f;
            }
            return best > 0f;
            static Vector3 At(IslandData.RiverPoint q) => new Vector3(q.x, q.y, q.z);
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) { if (_built && _fish != null) LookAgain(); return; }
            if (!_built) { if (!Island.Ready || Bank.Asset == null) return; Build(); }
            Finish();
            dt = Mathf.Min(dt, 0.1f);

            s_Think.Begin();
            Senses.Refresh(dt);
            Perches.SurveyStep(36);
            _flock.Step(dt);
            for (int i = 0; i < _groups.Count; i++) _groups[i].Step(dt);
            if ((_census -= dt) <= 0f) { _census = 0.5f; Census(false); }
            if ((_sort -= dt) <= 0f) { _sort = 0.2f; Rank(); }

            _posed.Clear();
            for (int i = 0; i < _animals.Count; i++)
            {
                var a = _animals[i];
                if (!a.Present) continue;
                a.Tick(dt);
                if (!a.Pose()) continue;
                _refs[_posed.Count] = a.Rig.Ref;
                _posed.Add(a);
            }
            s_Think.End();

            unsafe { _rigs = new SolveRigs { Rigs = (RigRef*)_refs.GetUnsafePtr(), Ground = Habitat.Map }.Schedule(_posed.Count, 2); }
            _crowdJobs = default;
            if (_fish != null) Swarm(dt);
            JobHandle.ScheduleBatchedJobs();
            _running = true;
        }

        void Swarm(float dt)
        {
            s_Crowds.Begin();
            Sight sight = Sight.Now();
            var a = JobHandle.CombineDependencies(_fish.Schedule(dt, sight), _butterflies.Schedule(dt, sight), _dragonflies.Schedule(dt, sight));
            _crowdJobs = JobHandle.CombineDependencies(a, _far.Schedule(dt, sight));
            _mantas.Step(dt, sight);
            s_Crowds.End();
        }

        // Time stands still for a photograph, but the camera goes on looking around. Nobody moves, the lists of who is in the picture are made again.
        void LookAgain()
        {
            Finish();
            _posed.Clear();
            Senses.Refresh(0f);
            Swarm(0f);
            JobHandle.ScheduleBatchedJobs();
            _rigs = default;
            _running = true;
        }

        void LateUpdate()
        {
            if (!_built || !_running) { if (_built && _fish != null) DrawCrowds(); return; }
            Finish();
            s_Write.Begin();
            for (int i = 0; i < _posed.Count; i++) _posed[i].Rig.Write();
            s_Write.End();
            if (_fish != null) DrawCrowds();
        }

        void DrawCrowds()
        {
            s_Crowds.Begin();
            _fish.Draw(); _butterflies.Draw(); _dragonflies.Draw(); _far.Draw(); _mantas.Draw();
            s_Crowds.End();
            // Look down from the pier: a whole school in the picture for two seconds.
            if (Progress.Found("fish")) return;
            _fishSeen = _fish.Close > 5 ? _fishSeen + Time.deltaTime : 0f;
            if (_fishSeen > 2f) Progress.Discover("fish");
        }

        /// <summary>Who lives here today? Every woken landmark brings more. They come and go while nobody looks.</summary>
        void Census(bool start)
        {
            float few = Settings.Quality == 0 ? 0.75f : 1f, life = Senses.Lively * density * few;
            for (int i = 0; i < _animals.Count; i++)
            {
                var a = _animals[i];
                bool wanted = a.Shows <= life;
                if (wanted == a.Present) continue;
                if (wanted)
                {
                    a.Present = true;
                    a.Arrive();
                    if (!start && Vector3.Distance(a.Position, Senses.Eye) < a.Range && Senses.OnScreen(a.Position, 1.5f)) { a.Present = false; a.Depart(); }     // not in front of everybody
                }
                else if (a.Detail == Detail.Hidden || !Senses.OnScreen(a.Position, 1.5f)) { a.Present = false; a.Depart(); a.SetDetail(Detail.Hidden); }
            }
        }

        /// <summary>The nearest animals are posed every frame, the others less often, and those beyond their range not at all.</summary>
        void Rank()
        {
            int n = 0;
            float far = Settings.Quality == 0 ? 0.75f : 1f;
            int most = Settings.Quality == 0 ? Mathf.Min(fullDetail, 7) : fullDetail;
            for (int i = 0; i < _animals.Count; i++)
            {
                var a = _animals[i];
                if (!a.Present) continue;
                float d = Vector3.Distance(a.Position, Senses.Eye);
                a.Distance = d;
                float range = a.Range * far * (a.Detail == Detail.Hidden ? 0.95f : 1f);
                if (a.Concealed || d > range) { a.SetDetail(Detail.Hidden); continue; }
                bool behind = d > 9f && !Senses.OnScreen(a.Position, 2.5f);
                float weigh = d / a.Importance * (behind ? 2.2f : 1f);
                if (weigh > fullRange) { a.SetDetail(d > nearRange || behind ? Detail.Far : Detail.Near); continue; }
                // Sorted by insertion: the list is short and hardly changes.
                int k = n++;
                while (k > 0 && Weigh(_nearest[k - 1]) > weigh) { _nearest[k] = _nearest[k - 1]; k--; }
                _nearest[k] = a;
            }
            for (int i = 0; i < n; i++) _nearest[i].SetDetail(i < most ? Detail.Full : Detail.Near);
        }

        static float Weigh(Animal a) => a.Distance / a.Importance * (a.Distance > 9f && !Senses.OnScreen(a.Position, 2.5f) ? 2.2f : 1f);
    }
}
