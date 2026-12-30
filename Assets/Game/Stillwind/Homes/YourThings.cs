using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The bed in the empty house. Whoever stays in it for a moment falls asleep, and wakes up in the morning, or in time for the sunset.</summary>
    [DisallowMultipleComponent]
    public sealed class OwnBed : Mount
    {
        enum Night { Awake, Falling, Asleep, Waking }
        Part blanket, pillow;
        Quilt quilt;
        Transform model;
        Vector3 cameFrom;
        Sway heave;
        Night night;
        float drawn, breath, asleep, dent, yawn;

        public override string Prompt => "Lie down";
        public override float Range => 1.9f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.15f;
        protected internal override float WakeRadius => 12f;
        protected internal override bool Busy => base.Busy || drawn > 0.001f || dent > 0.001f;

        void Start()
        {
            model = Room.transform;
            blanket = Room.Piece("bed_blanket");
            pillow = Room.Piece("bed_pillow");
            quilt = new Quilt(blanket.T, transform);
        }

        public override void Interact(IPlayer player)
        {
            cameFrom = player.Position;
            night = Night.Awake;
            TakeHold(player, PlayerPose.Sleep, Room.Things, transform.position, transform.rotation);
            quilt.Cover(player);
            yawn = Nap ? 0f : 1.5f;
            Sfx.Play("blanket", transform.position, 0.6f, Vary(0.05f), 12f);
            Frame(2.6f, 0.9f, 60f);
        }

        /// <summary>By day one only lies down for a nap, until the evening.</summary>
        static bool Nap => Clock.Hour >= 5.5f && Clock.Hour < 16.5f;

        protected override void Ride(float dt)
        {
            if (Game.Mode == GameMode.Title) { night = Night.Awake; return; } // back to the menu before the eyes were shut
            if (night == Night.Awake)
            {
                Tell(Nap ? "Sleep until evening" : "Sleep until morning", Rider.Head != null ? Rider.Head.position + Vector3.up * 0.25f : Focus);
                Hint("[Jump] get up", 0.3f);
                if (!Settled) return;
                if (yawn > 0f && (yawn -= dt) <= 0f) Rider.Emote("yawn");
                if (Leap.Down || Rider.RawInput.sqrMagnitude > 0.5f && Since > 1f) { GetUp(); return; }
                if (Hand.Down) { night = Night.Falling; asleep = yawn = 0f; Quiet(); Hint(null, 0f); Relax(); Rider.Emote("doze"); Sfx.Play("blanket", transform.position, 0.45f, 0.85f, 12f); }
                return;
            }
            if (!Game.Playing) return; // the camera has an hour of its own, and gives the evening back
            asleep += dt;
            if (night == Night.Falling && asleep > 1.6f)
            {
                night = Night.Asleep;
                var hud = Hud.Screen;
                if (hud == null) { Pass(); return; }
                hud.Fade(1f, 1.4f, Pass);
            }
            if (night == Night.Waking && asleep > 1.2f) night = Night.Awake;
        }

        // The hours in between.
        void Pass()
        {
            bool nap = Nap;
            var sky = SkySystem.Current;
            if (sky != null) sky.Travel(nap ? 18.2f : 6.9f, 0f);
            var weather = WeatherDirector.Current;
            if (weather != null && !nap) weather.Clear(240f, 0f); // a night in a bed deserves a fine morning
            Hud.Screen?.Fade(0f, 2.2f);
            night = Night.Waking;
            asleep = 0f;
            if (Rider != null) Rider.Emote("yawn");
            Say(nap ? "The light has moved to the other wall." : Progress.Has("slept") ? "Morning. The house is still here, and so are you." : "Morning. Nobody woke you. The house only creaked a little, to be polite.");
            if (!nap) Progress.Set("slept");
        }

        static void Say(string text) => Hud.Screen?.Caption(text, 4.5f);

        void GetUp()
        {
            Vector3 to = cameFrom;
            if (!Stand(cameFrom, out to, transform, 0.6f, 0.8f) || !Fits(to)) WayOut(transform.position, transform.eulerAngles.y, 1.1f, out to);
            Sfx.Play("blanket", transform.position, 0.4f, 1.1f, 12f);
            Hint(null, 0f);
            StepOff(to, Yaw(Flat(to - transform.position).sqrMagnitude > 0.01f ? Flat(to - transform.position) : transform.forward), 0.55f, 0.10f);
        }

        protected override void Live(float dt)
        {
            if (model == null) return;
            bool under = Rider != null && !SteppingOff;
            drawn = Mathf.MoveTowards(drawn, under ? 1f : 0f, dt * 1.7f);
            dent = Mathf.MoveTowards(dent, under && Settled ? 1f : 0f, dt * 2.5f);
            breath += dt * (night == Night.Awake ? 1.5f : 1.0f);
            heave.Step(dt, 40f, 6f);
            // It is lifted, pulled up over the belly, and then goes up and down with whoever is under it.
            float up = Mathf.Sin(drawn * Mathf.PI) * 0.16f;
            Vector3 head = model.InverseTransformDirection(-transform.forward);
            blanket.Shift(head * (0.16f * Ease(drawn)) + Vector3.up * (up + heave.X * 0.1f));
            blanket.Turn(Quaternion.AngleAxis(-6f * Mathf.Sin(drawn * Mathf.PI), Vector3.Cross(Vector3.up, head)));
            quilt?.Lie(Ease(drawn), Mathf.Sin(breath * 2f));
            pillow.Shift(Vector3.down * (0.020f * dent));
            var light = Room.Light;
            if (light != null) light.Dim = Mathf.MoveTowards(light.Dim, night == Night.Falling || night == Night.Asleep ? 0f : 1f, dt * 0.9f);
        }

        protected override void Left()
        {
            if (night == Night.Asleep || night == Night.Falling) Hud.Screen?.Fade(0f, 0.8f);
            night = Night.Awake;
        }

        protected override void Greet() => heave.V += 0.5f;
    }

    /// <summary>A table with the whole island on it, made from the same heights as the one outside. The same clouds pass over it, the same places are
    /// awake, and the whale is where the whale is. What one touches here is felt out there.</summary>
    [DisallowMultipleComponent]
    public sealed class IslandRelief : RoomThing
    {
        const float Metres = 480f, High = 1.1f; // one to this many, and mountains a little steeper than they are

        sealed class Place
        {
            public string Name, Prompt, Asleep, Near, Far, Words;
            public Landmark? Mark;
            public Vector3 World;
            public Transform Body, Moves;
            public Sway Shake;
            public float Turned, Speed, Answer = -1f;
        }

        static readonly int Mark_ = Shader.PropertyToID("_Mark"), Lake_ = Shader.PropertyToID("_Lake"), Evening_ = Shader.PropertyToID("_Evening"), River_ = Shader.PropertyToID("_River"),
            Ground_ = Shader.PropertyToID("_Ground"), High_ = Shader.PropertyToID("_High");

        readonly List<Place> places = new List<Place>();
        readonly List<Transform> puffs = new List<Transform>();
        Material ground, things;
        Transform island, whale, here, beam;
        Mesh sheet, trees, village, river;
        int built;
        Place chosen;
        Vector4 mark;
        float spin, knock = -1f, glow;
        int knocks;
        Vector3 whaleWay = Vector3.forward;

        public override float Closely => 5f;
        public override string Prompt => chosen == null ? "Look at the island" : chosen.Mark.HasValue && !Progress.IsAwake(chosen.Mark.Value) ? chosen.Asleep : chosen.Prompt;
        public override float Range => 1.75f;
        public override Vector3 Focus => chosen != null && island != null ? At(chosen.World) + Vector3.up * 0.09f : transform.position + Vector3.up * 0.1f;
        protected internal override bool Busy => true;

        /// <summary>A point of the island on the table, in the world.</summary>
        Vector3 At(Vector3 world) => island.TransformPoint(new Vector3(world.x, Mathf.Max(world.y, 0f) * High, world.z) / Metres);

        // One large part in each picture: all at once, the game would stand still for a moment at the first knock on the door. The door opens a second later.
        void Build()
        {
            var shader = Bank.Shader("Stillwind/Relief");
            if (shader == null || !Island.Ready) { enabled = false; return; }
            float radius = 0.8f, north = 0f;
            if (HomeSpots.Find(Home.Id, "relief", out var s)) { radius = s.Get(0, 0.8f); north = s.Get(1, 0f); }
            switch (built++)
            {
                case 0: sheet = Disc(radius); return;
                case 1: trees = Trees(radius); return;
                case 2: village = Village(); river = River(); return;
            }
            island = new GameObject("The island").transform;
            island.SetParent(transform, false);
            island.SetPositionAndRotation(transform.position + Vector3.up * 0.006f, Home.transform.rotation * Quaternion.Euler(0f, north, 0f));
            ground = new Material(shader) { name = "Relief ground", hideFlags = HideFlags.DontSave };
            things = new Material(shader) { name = "Relief things", hideFlags = HideFlags.DontSave };
            ground.SetFloat(Ground_, 1f);
            ground.SetFloat(High_, High);
            Vector3 lake = Island.Place("lake_centre"), dam = Island.Place("sluice");
            ground.SetVector(Lake_, new Vector4(lake.x, lake.z, dam.z, Island.Data.lakeLevel));
            var land = PlayMesh.Show("Land and sea", sheet, ground, island);
            land.localBounds = new Bounds(new Vector3(0f, 0.2f, 0f), new Vector3(radius * 2f, 0.5f, radius * 2f)); // the hills are made on the graphics card
            PlayMesh.Show("Trees", trees, things, island);
            PlayMesh.Show("Village", village, things, island);
            PlayMesh.Show("River", river, things, island);
            Places();
            Clouds();
        }

        // A round sheet with its corners in a grid. The shader lifts them.
        static Mesh Disc(float radius)
        {
            const int N = 250;
            var at = new List<Vector3>();
            var index = new int[(N + 1) * (N + 1)];
            float cell = radius * 2f / N;
            for (int j = 0; j <= N; j++)
            for (int i = 0; i <= N; i++)
            {
                float x = -radius + i * cell, z = -radius + j * cell, d = Mathf.Sqrt(x * x + z * z);
                index[j * (N + 1) + i] = -1;
                if (d > radius + cell * 1.5f) continue;
                if (d > radius) { x *= radius / d; z *= radius / d; } // a smooth rim
                index[j * (N + 1) + i] = at.Count;
                at.Add(new Vector3(x, 0f, z));
            }
            var tri = new List<int>(N * N * 6);
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int a = index[j * (N + 1) + i], b = index[j * (N + 1) + i + 1], c = index[(j + 1) * (N + 1) + i], d = index[(j + 1) * (N + 1) + i + 1];
                if (a >= 0 && c >= 0 && b >= 0) { tri.Add(a); tri.Add(c); tri.Add(b); }
                if (b >= 0 && c >= 0 && d >= 0) { tri.Add(b); tri.Add(c); tri.Add(d); }
            }
            var m = new Mesh { name = "Relief", hideFlags = HideFlags.DontSave };
            m.SetVertices(at);
            var up = new Vector3[at.Count];
            for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;
            m.normals = up;
            m.SetTriangles(tri, 0);
            return m;
        }

        static Vector3 Small(Vector3 world, float more = 0f) => new Vector3(world.x / Metres, world.y * High / Metres + more, world.z / Metres);

        // Every tree that stands outside stands here, only a little bigger than it should be.
        static Mesh Trees(float radius)
        {
            var m = new PlayMesh();
            var all = Scatter.Trees;
            float most = radius * Metres * 0.99f;
            for (int i = 0; i < all.Count; i++)
            {
                Vector4 t = all[i];
                if (t.x * t.x + t.z * t.z > most * most) continue;
                int kind = i < Scatter.TreeKinds.Count ? Scatter.TreeKinds[i] : 0;
                float tall = Mathf.Clamp(t.w, 3f, 16f) * 1.35f / Metres, tone = 0.8f + 0.35f * Mathf.Repeat(t.x * 0.37f + t.z * 0.71f, 1f);
                Color c = kind switch { 2 => new Color(0.93f, 0.58f, 0.64f), 3 => new Color(0.10f, 0.24f, 0.15f), 4 => new Color(0.36f, 0.50f, 0.16f), 1 => new Color(0.30f, 0.46f, 0.13f), _ => new Color(0.20f, 0.38f, 0.10f) } * tone;
                c.a = 1f;
                m.Paint = c;
                m.Where = Matrix4x4.TRS(Small(t) + Vector3.down * 0.001f, Quaternion.Euler(0f, i * 47f, 0f), Vector3.one);
                if (kind == 3) m.Lathe(5, new Vector2(tall * 0.30f, 0f), new Vector2(0f, tall));
                else m.Lathe(5, new Vector2(tall * 0.12f, tall * 0.18f), new Vector2(tall * 0.42f, tall * 0.52f), new Vector2(tall * 0.24f, tall * 0.9f), new Vector2(0f, tall));
            }
            return m.Finish("Relief trees");
        }

        static void Box(PlayMesh m, Vector3 low, Vector3 high)
        {
            Vector3 a = low, b = new Vector3(high.x, low.y, low.z), c = new Vector3(high.x, low.y, high.z), d = new Vector3(low.x, low.y, high.z);
            Vector3 e = new Vector3(low.x, high.y, low.z), f = new Vector3(high.x, high.y, low.z), g = high, h = new Vector3(low.x, high.y, high.z);
            m.Face(a, e, f, b); m.Face(b, f, g, c); m.Face(c, g, h, d); m.Face(d, h, e, a); m.Face(e, h, g, f);
        }

        static void House(PlayMesh m, Vector3 world, float yaw, float size, Color roof, bool round)
        {
            float w = 0.0072f * size, d = 0.0060f * size, h = 0.0072f * size;
            m.Where = Matrix4x4.TRS(Small(world), Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            m.Paint = new Color(0.93f, 0.86f, 0.72f, 1f);
            if (round) m.Lathe(10, new Vector2(d, -0.004f), new Vector2(d, h)); else Box(m, new Vector3(-w, -0.004f, -d), new Vector3(w, h, d));
            m.Paint = roof;
            if (round) m.Lathe(10, new Vector2(d * 1.3f, h * 0.95f), new Vector2(0f, h * 2f));
            else
            {
                float x = w * 1.12f, z = d * 1.25f, low = h * 0.93f, top = h * 1.75f;
                m.Sheet(new Vector3(-x, low, -z), new Vector3(-x, top, 0f), new Vector3(x, top, 0f), new Vector3(x, low, -z));
                m.Sheet(new Vector3(x, low, z), new Vector3(x, top, 0f), new Vector3(-x, top, 0f), new Vector3(-x, low, z));
                m.Paint = new Color(0.93f, 0.86f, 0.72f, 1f);
                m.Sheet(new Vector3(-w, h, d), new Vector3(-w, top, 0f), new Vector3(-w, h, -d));
                m.Sheet(new Vector3(w, h, -d), new Vector3(w, top, 0f), new Vector3(w, h, d));
            }
            // Two windows with somebody at home.
            m.Paint = new Color(1f, 0.68f, 0.28f, 0.5f);
            for (int i = -1; i <= 1; i += 2)
            {
                float x = w * 0.5f * i, e = 0.0014f * size, y = h * 0.55f, z = d * (round ? 0.9f : 1f) + 0.0003f;
                m.Sheet(new Vector3(x + e, y - e, z), new Vector3(x + e, y + e, z), new Vector3(x - e, y + e, z), new Vector3(x - e, y - e, z));
                m.Sheet(new Vector3(x - e, y - e, -z), new Vector3(x - e, y + e, -z), new Vector3(x + e, y + e, -z), new Vector3(x + e, y - e, -z));
            }
        }

        static Mesh Village()
        {
            var m = new PlayMesh();
            Color[] roofs = { new Color(0.72f, 0.30f, 0.17f, 1f), new Color(0.20f, 0.45f, 0.47f, 1f), new Color(0.78f, 0.47f, 0.18f, 1f) };
            int n = 0;
            foreach (var it in All)
            {
                if (!(it is Door d)) continue;
                Vector3 p = d.transform.position;
                var home = Home.Behind(d);
                if (home == null) continue; // a garden gate
                House(m, new Vector3(p.x, Island.Height(p.x, p.z), p.z), d.transform.eulerAngles.y, 1.25f, roofs[n++ % roofs.Length], home.Round);
            }
            // The pier.
            m.Where = Matrix4x4.identity;
            m.Paint = new Color(0.45f, 0.29f, 0.17f, 1f);
            Vector3 pier = Small(new Vector3(6f, 1.6f, -246f));
            Box(m, pier + new Vector3(-0.0045f, -0.003f, -0.034f), pier + new Vector3(0.0045f, 0.0012f, 0.030f));
            return m.Finish("Relief village");
        }

        static Mesh River()
        {
            var m = new PlayMesh();
            var r = Island.Data.river;
            m.Paint = new Color(0.4f, 0.7f, 0.7f, 0.25f);
            if (r == null) return m.Finish("Relief river");
            var at = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            float along = 0f;
            for (int i = 0; i < r.Length; i++)
            {
                Vector3 p = new Vector3(r[i].x, r[i].y, r[i].z), next = i < r.Length - 1 ? new Vector3(r[i + 1].x, 0f, r[i + 1].z) : p, last = i > 0 ? new Vector3(r[i - 1].x, 0f, r[i - 1].z) : p;
                Vector3 way = Flat(next - last).normalized, side = new Vector3(way.z, 0f, -way.x) * Mathf.Max(r[i].w * 0.62f, 2.6f);
                if (i > 0) along += (p - new Vector3(r[i - 1].x, r[i - 1].y, r[i - 1].z)).magnitude;
                at.Add(Small(p - side, 0.0011f)); at.Add(Small(p + side, 0.0011f));
                uv.Add(new Vector2(0f, along)); uv.Add(new Vector2(1f, along));
                if (i == 0) continue;
                int k = i * 2;
                tri.AddRange(new[] { k - 2, k, k - 1, k - 1, k, k + 1 });
            }
            var mesh = new Mesh { name = "Relief river", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(at);
            mesh.SetUVs(0, uv);
            var paint = new Color[at.Count];
            for (int i = 0; i < paint.Length; i++) paint[i] = m.Paint;
            mesh.colors = paint;
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        Transform Thing_(string called, Vector3 world, Mesh mesh, Transform under = null)
        {
            var r = PlayMesh.Show(called, mesh, things, under != null ? under : island);
            if (under == null) r.transform.localPosition = Small(world);
            return r.transform;
        }

        void Places()
        {
            Vector3 P(string name) => Island.HasPlace(name) ? Island.Place(name) : Vector3.zero;
            Color wood = new Color(0.52f, 0.34f, 0.20f, 1f), white = new Color(0.94f, 0.90f, 0.80f, 1f), red = new Color(0.76f, 0.27f, 0.18f, 1f), stone = new Color(0.62f, 0.60f, 0.56f, 1f), gold = new Color(0.95f, 0.66f, 0.22f, 1f);

            var mill = Add("windmill", Landmark.Windmill, "Blow on the tiny windmill", "Touch the sleeping windmill", "sail_flap_1", "sail_whoosh", "Out on the hill, the big one has felt it too.");
            mill.Body = Thing_("Tiny windmill", P("windmill"), PlayMesh.Get("Tiny windmill", m =>
            {
                m.Paint = white; m.Lathe(10, new Vector2(0.0105f, -0.004f), new Vector2(0.0075f, 0.032f));
                m.Paint = red; m.Lathe(10, new Vector2(0.0100f, 0.031f), new Vector2(0f, 0.044f));
            }));
            mill.Body.localRotation = Quaternion.Euler(0f, 150f, 0f);
            mill.Moves = Thing_("Sails", default, PlayMesh.Get("Tiny sails", m =>
            {
                for (int i = 0; i < 4; i++)
                {
                    m.Where = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, 90f * i + 20f));
                    m.Paint = wood; Box(m, new Vector3(-0.0006f, 0f, -0.0006f), new Vector3(0.0006f, 0.030f, 0.0006f));
                    m.Paint = new Color(0.96f, 0.88f, 0.68f, 1f); m.Sheet(new Vector3(0.0006f, 0.006f, 0f), new Vector3(0.0006f, 0.029f, 0f), new Vector3(0.0072f, 0.029f, 0.0016f), new Vector3(0.0072f, 0.006f, 0.0016f));
                }
            }), mill.Body);
            mill.Moves.localPosition = new Vector3(0f, 0.034f, 0.0105f);

            var stones = Add("stones", Landmark.Stones, "Run a finger round the tiny stones", "Touch the sleeping stones", "chime", "stone_tone", "The meadow hums one note back.");
            stones.Body = Thing_("Tiny stones", P("stones"), PlayMesh.Get("Tiny stones", m =>
            {
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    m.Where = Matrix4x4.TRS(new Vector3(Mathf.Cos(a) * 0.0165f, 0f, Mathf.Sin(a) * 0.0165f), Quaternion.Euler(4f, -a * Mathf.Rad2Deg, 5f), Vector3.one);
                    m.Paint = stone; Box(m, new Vector3(-0.0022f, -0.003f, -0.0036f), new Vector3(0.0022f, 0.0125f + 0.0022f * (i % 3), 0.0036f));
                }
            }));

            var gate = Add("sluice", Landmark.Sluice, "Dip a finger into the tiny lake", "Touch the sleeping gate", "splash_small", "splash_big", "Far off, something very big says splash.");
            gate.Body = Thing_("Tiny gate", P("sluice"), PlayMesh.Get("Tiny gate", m =>
            {
                m.Paint = stone; Box(m, new Vector3(-0.0125f, -0.006f, -0.0025f), new Vector3(-0.0050f, 0.0150f, 0.0025f)); Box(m, new Vector3(0.0050f, -0.006f, -0.0025f), new Vector3(0.0125f, 0.0150f, 0.0025f));
                m.Paint = wood; Box(m, new Vector3(-0.0125f, 0.0135f, -0.0028f), new Vector3(0.0125f, 0.0170f, 0.0028f));
            }));
            gate.Body.localRotation = Quaternion.Euler(0f, 14f, 0f);

            var tree = Add("tree", Landmark.GiantTree, "Shake the tiny Heart Tree", "Touch the sleeping tree", "leaves_shake", "leaves_shake", "In the west, half a forest has just looked up.");
            tree.Body = Thing_("Tiny Heart Tree", P("giant_tree"), PlayMesh.Get("Tiny Heart Tree", m =>
            {
                m.Paint = wood; m.Lathe(9, new Vector2(0.013f, -0.004f), new Vector2(0.0062f, 0.012f), new Vector2(0.0052f, 0.040f));
                void Crown(float x, float y, float z, float r, Color c) { m.Paint = c; m.Where = Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, y * 9000f, 0f), Vector3.one * r); m.Lathe(11, new Vector2(0f, -0.62f), new Vector2(0.72f, -0.42f), new Vector2(1f, 0.05f), new Vector2(0.74f, 0.55f), new Vector2(0f, 0.80f)); }
                Crown(0f, 0.062f, 0f, 0.034f, new Color(0.24f, 0.48f, 0.14f, 1f)); Crown(0.022f, 0.049f, 0.009f, 0.023f, new Color(0.31f, 0.54f, 0.16f, 1f));
                Crown(-0.021f, 0.051f, 0.011f, 0.022f, new Color(0.20f, 0.42f, 0.14f, 1f)); Crown(0.002f, 0.048f, -0.024f, 0.023f, new Color(0.28f, 0.50f, 0.15f, 1f));
            }));
            tree.Moves = tree.Body;

            var light = Add("lighthouse", Landmark.Lighthouse, "Flick the tiny lighthouse", "Touch the sleeping lighthouse", "lantern_light", "wake_small", "Sol will wonder about that all day.");
            light.Body = Thing_("Tiny lighthouse", P("lighthouse"), PlayMesh.Get("Tiny lighthouse", m =>
            {
                m.Paint = white; m.Lathe(10, new Vector2(0.0078f, -0.004f), new Vector2(0.0062f, 0.019f)); m.Paint = red; m.Lathe(10, new Vector2(0.0062f, 0.019f), new Vector2(0.0055f, 0.029f));
                m.Paint = white; m.Lathe(10, new Vector2(0.0055f, 0.029f), new Vector2(0.0050f, 0.042f)); m.Paint = red; m.Lathe(10, new Vector2(0.0064f, 0.0505f), new Vector2(0f, 0.058f));
                m.Paint = new Color(1f, 0.80f, 0.42f, 0.5f); m.Lathe(10, new Vector2(0.0042f, 0.042f), new Vector2(0.0042f, 0.0505f));
            }));
            beam = Thing_("Beam", default, PlayMesh.Get("Tiny beam", m =>
            {
                m.Paint = new Color(1f, 0.83f, 0.45f, 0.75f);
                for (int i = 0; i < 2; i++)
                {
                    m.Where = Matrix4x4.Rotate(Quaternion.Euler(0f, 180f * i, 0f));
                    m.Sheet(new Vector3(-0.0004f, 0f, 0.004f), new Vector3(0.0004f, 0f, 0.004f), new Vector3(0.0016f, 0f, 0.045f), new Vector3(-0.0016f, 0f, 0.045f), 1f);
                }
            }), light.Body);
            beam.localPosition = new Vector3(0f, 0.0465f, 0f);

            var bell = Add("summit", Landmark.SummitBell, "Ring the tiny summit bell", "Touch the sleeping bell", "bell_small", "great_bell", "A moment later, the mountain answers.");
            bell.Body = Thing_("Tiny bell frame", P("summit"), PlayMesh.Get("Tiny bell frame", m =>
            {
                m.Paint = wood; Box(m, new Vector3(-0.0095f, -0.003f, -0.0012f), new Vector3(-0.0070f, 0.0215f, 0.0012f)); Box(m, new Vector3(0.0070f, -0.003f, -0.0012f), new Vector3(0.0095f, 0.0215f, 0.0012f));
                Box(m, new Vector3(-0.0125f, 0.0205f, -0.0016f), new Vector3(0.0125f, 0.0236f, 0.0016f));
            }));
            bell.Moves = Thing_("Tiny bell", default, PlayMesh.Get("Tiny bell", m => { m.Paint = gold; m.Lathe(10, new Vector2(0.0058f, -0.0125f), new Vector2(0.0042f, -0.0085f), new Vector2(0.0034f, -0.003f), new Vector2(0f, 0f)); }), bell.Body);
            bell.Moves.localPosition = new Vector3(0f, 0.0205f, 0f);

            // This very house, with a pin in its roof.
            Vector3 home = Home.transform.position;
            places.Add(new Place { Name = "here", World = home, Prompt = "Tap on your own roof", Near = "door_knock", Words = "It is better not to think about this for too long." });
            here = Thing_("You are here", home, PlayMesh.Get("Tiny pin", m =>
            {
                m.Paint = gold; m.Lathe(6, new Vector2(0.0006f, 0.010f), new Vector2(0.0007f, 0.034f));
                m.Paint = new Color(1f, 0.62f, 0.20f, 0.75f); m.Where = Matrix4x4.Translate(new Vector3(0f, 0.037f, 0f)); m.Lathe(9, new Vector2(0f, -0.0042f), new Vector2(0.0042f, 0f), new Vector2(0f, 0.0042f));
            }));

            // And the whale, as large as it really is.
            places.Add(new Place { Name = "whale", Prompt = "Stroke the tiny whale", Near = "wake_whale", Far = "wake_whale", Words = "It hums twice: once under your finger, once above the roof." });
            whale = Thing_("Tiny whale", default, PlayMesh.Get("Tiny whale", Whale));
        }

        static void Whale(PlayMesh m)
        {
            Color back = new Color(0.17f, 0.30f, 0.42f, 1f), belly = new Color(0.78f, 0.80f, 0.76f, 1f), green = new Color(0.35f, 0.52f, 0.18f, 1f);
            // 0.30 m long, its head toward +Z. Turned on a lathe, laid down and pressed a little flat.
            m.Where = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(1f, 1f, 0.72f));
            m.Paint = back;
            m.Lathe(16, new Vector2(0.0035f, -0.150f), new Vector2(0.0085f, -0.120f), new Vector2(0.0200f, -0.075f), new Vector2(0.0345f, -0.020f), new Vector2(0.0410f, 0.035f), new Vector2(0.0390f, 0.085f), new Vector2(0.0290f, 0.123f), new Vector2(0.0130f, 0.144f), new Vector2(0f, 0.149f));
            m.Where = Matrix4x4.TRS(new Vector3(0f, -0.0062f, 0.006f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.93f, 0.95f, 0.66f));
            m.Paint = belly;
            m.Lathe(16, new Vector2(0.0050f, -0.110f), new Vector2(0.0200f, -0.070f), new Vector2(0.0350f, -0.015f), new Vector2(0.0408f, 0.040f), new Vector2(0.0385f, 0.088f), new Vector2(0.0270f, 0.124f), new Vector2(0f, 0.146f));
            m.Where = Matrix4x4.identity;
            for (int side = -1; side <= 1; side += 2)
            {
                m.Paint = back;
                Vector3 a = new Vector3(side * 0.034f, -0.008f, 0.075f), b = new Vector3(side * 0.030f, -0.010f, 0.040f), c = new Vector3(side * 0.140f, -0.004f, 0.012f), d = new Vector3(side * 0.112f, -0.004f, 0.045f);
                m.Sheet(a, d, c, b);
                m.Sheet(new Vector3(0f, 0.002f, -0.140f), new Vector3(side * 0.050f, 0.004f, -0.163f), new Vector3(side * 0.030f, 0.003f, -0.170f), new Vector3(0f, 0.002f, -0.158f));
            }
            // The meadow on its back.
            m.Paint = green;
            m.Where = Matrix4x4.TRS(new Vector3(0f, 0.0262f, 0.030f), Quaternion.identity, new Vector3(0.024f, 0.0052f, 0.062f));
            m.Lathe(12, new Vector2(1f, -0.6f), new Vector2(0.8f, 0.5f), new Vector2(0f, 1f));
        }

        Place Add(string name, Landmark mark_, string prompt, string asleep, string near, string far, string words)
        {
            string at = name == "tree" ? "giant_tree" : name;
            var p = new Place { Name = name, Mark = mark_, World = Island.HasPlace(at) ? Island.Place(at) : Vector3.zero, Prompt = prompt, Asleep = asleep, Near = near, Far = far, Words = words };
            places.Add(p);
            return p;
        }

        // Cotton wool. How many there are depends on the sky outside.
        void Clouds()
        {
            var dice = new System.Random(11);
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            for (int i = 0; i < 7; i++)
            {
                int seed = i;
                var puff = Thing_("Cloud", default, PlayMesh.Get("Tiny cloud " + i, m =>
                {
                    for (int k = 0; k < 5; k++)
                    {
                        m.Paint = new Color(0.97f, 0.97f, 0.98f, 1f);
                        m.Where = Matrix4x4.TRS(new Vector3((k - 2) * 0.017f + R(-0.004f, 0.004f), R(-0.002f, 0.006f), R(-0.010f, 0.010f)), Quaternion.Euler(R(0f, 40f), R(0f, 360f), 0f), new Vector3(1f, 0.72f, 1f) * R(0.011f, 0.019f) * (k == 0 || k == 4 ? 0.7f : 1f));
                        m.Lathe(9, new Vector2(0f, -0.8f), new Vector2(0.8f, -0.5f), new Vector2(1f, 0.1f), new Vector2(0.66f, 0.72f), new Vector2(0f, 1f));
                    }
                }));
                puff.localPosition = new Vector3(R(-0.6f, 0.6f), R(0.30f, 0.38f), R(-0.6f, 0.6f));
                puff.localScale = Vector3.zero;
                puffs.Add(puff);
            }
        }

        public override void Interact(IPlayer player)
        {
            if (chosen == null || island == null) return;
            var p = chosen;
            Touch(player, p.Name == "whale" ? whale.position : At(p.World) + Vector3.up * 0.03f, () => Touched(p));
        }

        void Touched(Place p)
        {
            Vector3 at = p.Name == "whale" ? whale.position : At(p.World) + Vector3.up * 0.03f;
            if (p.Mark.HasValue && !Progress.IsAwake(p.Mark.Value))
            {
                Sfx.Play("wood_creak", at, 0.25f, 1.7f, 8f);
                p.Shake.V += 1.5f;
                Say("Cold under the finger. This one is still asleep.", 3f);
                return;
            }
            p.Shake.V += 4f;
            p.Speed += 900f;
            if (p.Name == "here")
            {
                // Tap on the tiny roof, and somebody taps on the big one.
                Sfx.Play("door_knock", at, 0.25f, 1.9f, 6f);
                knock = 0.75f;
                knocks = 2;
            }
            else
            {
                Sfx.Play(p.Near, at, 0.5f, p.Name == "whale" ? 2.2f : p.Name == "summit" ? 1.7f : 1.5f, 9f);
                if (p.Name == "tree") Fx.Play(FxKind.Leaves, at + Vector3.up * 0.06f, Vector3.up, 0.14f);
                if (p.Name == "sluice") { Fx.Play(FxKind.Splash, At(Island.Place("lake_centre")) + Vector3.up * 0.01f, Vector3.up, 0.18f); }
                if (p.Name == "lighthouse") glow = 1f;
                if (p.Name == "stones") Fx.Play(FxKind.Notes, at, Vector3.up, 0.25f);
                p.Answer = 1.2f;
            }
        }

        // From the real place, as far as one can hear it in here.
        void Answer(Place p)
        {
            if (!Player.Exists) return;
            Vector3 me = Player.Current.Position + Vector3.up * 1.4f, there = p.Name == "whale" && SkyWhale.Current != null ? SkyWhale.Current.Body.position : p.World;
            Vector3 from = me + (there - me).normalized * 7f;
            Sfx.Play(p.Far, from, 1f, p.Name == "tree" ? 0.6f : p.Name == "whale" ? 0.9f : 1f, 40f);
            if (p.Mark.HasValue && p.Name == "windmill" && LandmarkSite.Of(Landmark.Windmill) is Windmill mill) mill.Puff();
            string flag = "touched_" + p.Name;
            if (Progress.Has(flag)) return;
            Progress.Set(flag);
            Say(p.Words, 4f);
        }

        void Roof()
        {
            Vector3 top = Home.transform.TransformPoint(Home.Floor + Vector3.up * (Home.Half.y * 2f - 0.05f));
            Sfx.Play("door_knock", top, 1f, 0.42f, 26f);
            for (int i = 0; i < 5; i++) Fx.Play(FxKind.Dust, top + new Vector3(Random.Range(-1.6f, 1.6f), 0f, Random.Range(-1.4f, 1.4f)), Vector3.down, 0.5f, new Color(0.95f, 0.88f, 0.75f, 0.8f));
            Cam.Rig?.Shake(0.35f);
            if (Player.Exists) Player.Current.LookAt(top, 1.3f);
        }

        protected override void Tick(float dt)
        {
            if (island == null) { Build(); return; }
            Choose(dt);
            ground.SetFloat(River_, Island.RiverFill);
            things.SetFloat(River_, Island.RiverFill);
            things.SetFloat(Evening_, Mathf.Max(Clock.Hour > 17.9f || Clock.Hour < 6.7f ? 1f : 0f, glow));
            glow = Mathf.MoveTowards(glow, 0f, dt * 0.7f);
            foreach (var p in places) Move(p, dt);
            if (knock > 0f && (knock -= dt) <= 0f)
            {
                Roof();
                if (--knocks > 0) knock = 0.42f;
                else if (!Progress.Has("touched_here")) { Progress.Set("touched_here"); Say("It is better not to think about this for too long.", 4f); }
            }
            here.localPosition = Small(Home.transform.position, 0.0016f * Mathf.Sin(Time.time * 2.2f));
            Fly(dt);
            Drift(dt);
        }

        // Whatever lies in front of the player.
        void Choose(float dt)
        {
            Place best = null;
            if (Player.Exists)
            {
                var me = Player.Current;
                Vector3 to = Flat(transform.position - me.Position), ahead = me.Position + Vector3.ClampMagnitude(to, 0.75f) * 0.75f + Flat(me.Forward) * 0.34f;
                float near = 0.42f;
                foreach (var p in places)
                {
                    if (p.Name == "whale" && (whale == null || !whale.gameObject.activeSelf)) continue;
                    Vector3 at = p.Name == "whale" ? whale.position : At(p.World);
                    float d = Flat(at - ahead).magnitude + (p == chosen ? -0.05f : 0f) + (p.Name == "whale" ? -0.06f : 0f);
                    if (d < near) { near = d; best = p; }
                }
            }
            chosen = best;
            bool shown = best != null && best.Name != "whale" && Regarding;
            if (best != null && best.Name != "whale")
            {
                Vector3 w = best.World;
                bool jump = mark.w < 0.05f;
                float k = jump ? 1f : 1f - Mathf.Exp(-dt * 9f);
                mark.x = Mathf.Lerp(mark.x, w.x, k);
                mark.y = Mathf.Lerp(mark.y, w.z, k);
                mark.z = Mathf.Lerp(mark.z < 1f ? 20f : mark.z, best.Name == "tree" ? 30f : best.Name == "here" ? 11f : 17f, k);
            }
            mark.w = Mathf.MoveTowards(mark.w, shown ? 1f : 0f, dt * 3f);
            ground.SetVector(Mark_, mark);
        }

        bool Regarding => Player.Exists && Flat(Player.Current.Position - transform.position).sqrMagnitude < 2.1f * 2.1f;

        void Move(Place p, float dt)
        {
            if (p.Answer > 0f && (p.Answer -= dt) <= 0f) Answer(p);
            p.Shake.Step(dt, 120f, 5f);
            bool awake = !p.Mark.HasValue || Progress.IsAwake(p.Mark.Value);
            switch (p.Name)
            {
                case "windmill":
                    p.Speed = Mathf.Lerp(p.Speed, awake ? 40f + 60f * Wind.Strength : 0f, 1f - Mathf.Exp(-dt * 0.9f));
                    p.Turned = Mathf.Repeat(p.Turned + p.Speed * dt, 360f);
                    p.Moves.localRotation = Quaternion.Euler(0f, 0f, p.Turned);
                    break;
                case "tree":
                    p.Moves.localRotation = Quaternion.Euler(p.Shake.X * 60f + (awake ? Mathf.Sin(Time.time * 0.8f) : 0f), 0f, p.Shake.X * 35f);
                    break;
                case "summit":
                    p.Moves.localRotation = Quaternion.Euler(Mathf.Clamp(p.Shake.X * 160f, -60f, 60f), 0f, 0f);
                    break;
                case "lighthouse":
                    beam.gameObject.SetActive(awake);
                    p.Turned = Mathf.Repeat(p.Turned + dt * (34f + 260f * glow), 360f);
                    beam.localRotation = Quaternion.Euler(0f, p.Turned, 0f);
                    break;
                case "stones":
                    p.Body.localPosition = Small(p.World, Mathf.Abs(p.Shake.X) * 0.02f);
                    break;
            }
            if (p.Body != null && !awake) p.Body.localPosition = Small(p.World) + new Vector3(p.Shake.X * 0.004f, 0f, 0f);
        }

        void Fly(float dt)
        {
            var w = SkyWhale.Current;
            bool there = Progress.Now.whaleAwake && w != null && w.Body != null; // before that nobody in the village knows
            if (whale.gameObject.activeSelf != there) whale.gameObject.SetActive(there);
            if (!there) return;
            // Where it is, how it is turned. Beyond the edge of the table it is somewhere over the floor.
            Transform root = w.Body;
            Vector3 p = new Vector3(root.position.x / Metres, root.position.y * High / Metres, root.position.z / Metres);
            Vector2 flat = Vector2.ClampMagnitude(new Vector2(p.x, p.z), 1.05f);
            whale.localPosition = new Vector3(flat.x, Mathf.Clamp(p.y, 0.12f, 0.75f), flat.y) + Vector3.up * (0.006f * Mathf.Sin(Time.time * 0.9f));
            whale.localRotation = root.rotation * Quaternion.Euler(places[places.Count - 1].Shake.X * 25f, 0f, 3f * Mathf.Sin(Time.time * 0.6f));
        }

        void Drift(float dt)
        {
            Vector3 way = new Vector3(Wind.Direction.x, 0f, Wind.Direction.z) * (0.010f + 0.022f * Wind.Strength); // the island's own axes
            float many = Weather.Clouds * puffs.Count * 1.15f, dark = Mathf.Clamp01(Weather.Rain);
            for (int i = 0; i < puffs.Count; i++)
            {
                var t = puffs[i];
                Vector3 p = t.localPosition + way * dt;
                Vector2 flat = new Vector2(p.x, p.z);
                if (flat.magnitude > 0.78f) { flat = -flat.normalized * 0.77f; p.x = flat.x; p.z = flat.y; }
                t.localPosition = p;
                // They grow out of nothing at one edge and thin out at the other.
                float size = Mathf.Clamp01(many - i) * Mathf.Clamp01((0.78f - flat.magnitude) * 7f) * (1f + 0.25f * dark);
                t.localScale = Vector3.one * Mathf.MoveTowards(t.localScale.x, size, dt * 0.35f);
                if (dark > 0.25f && t.localScale.x > 0.5f && Random.value < dt * 3f * dark) Fx.Play(FxKind.Ripple, island.TransformPoint(new Vector3(p.x, 0.004f, p.z)), Vector3.up, 0.03f);
            }
        }

        void OnDestroy() { if (ground != null) Destroy(ground); if (things != null) Destroy(things); }
        protected override void Greet() { spin += 1f; }
    }

    /// <summary>Seven small carvings, one for every place that has been woken. Each is a music box with the song of its place in it.</summary>
    [DisallowMultipleComponent]
    public sealed class Keepsake : RoomThing
    {
        static Keepsake s_Plays;
        internal string Which;
        Transform body, moves;
        Vector3 rest, axis;
        Quaternion bodyTurn, movesTurn;
        ISoundLoop song;
        Sway hop;
        float left, turned, speed, glow;
        GlowSwitch lamp;
        bool there;

        static readonly Dictionary<string, (Landmark? mark, string song, string moves, string prompt)> s_Kinds = new Dictionary<string, (Landmark?, string, string, string)>
        {
            ["windmill"] = (Landmark.Windmill, "song_1_windmill", "sails", "Wind up the little windmill"),
            ["stones"] = (Landmark.Stones, "song_2_stones", null, "Wind up the little stones"),
            ["sluice"] = (Landmark.Sluice, "song_3_water", "wheel", "Wind up the little lake gate"),
            ["tree"] = (Landmark.GiantTree, "song_4_tree", null, "Wind up the little Heart Tree"),
            ["lighthouse"] = (Landmark.Lighthouse, "song_5_light", "lamp", "Wind up the little lighthouse"),
            ["bell"] = (Landmark.SummitBell, "song_6_summit", "clapper", "Wind up the little bell"),
            ["whale"] = (null, "song_0_breath", null, "Wind up the little whale"),
        };
        internal static IEnumerable<string> Kinds => s_Kinds.Keys;

        public override float Closely => 7f;
        public override string Prompt => left > 0f ? "Stop the music box" : s_Kinds[Which].prompt;
        public override bool Available => base.Available && there;
        public override float Range => 1.6f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.09f;
        protected internal override bool Busy => left > 0f || speed > 1f || Mathf.Abs(hop.X) + Mathf.Abs(hop.V) > 0.001f || Which == "whale" || there != Earned;
        bool Earned => s_Kinds[Which].mark is Landmark m ? Progress.IsAwake(m) : Progress.Now.whaleAwake;

        void Start()
        {
            var kind = s_Kinds[Which];
            body = Home.Holder("keep_" + Which);
            if (body == null) return;
            rest = body.localPosition;
            bodyTurn = body.localRotation;
            moves = kind.moves != null ? Home.Holder("keep_" + Which + "_" + kind.moves, body) : null;
            if (moves != null) movesTurn = moves.localRotation;
            axis = Home.transform.InverseTransformDirection(transform.forward);
            if (Which == "lighthouse" && moves != null) lamp = new GlowSwitch(moves, "lamp_glow") { Level = 0.15f };
            there = Earned;
            body.gameObject.SetActive(there);
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position + Vector3.up * 0.02f, Wind_);

        void Wind_()
        {
            if (left > 0f) { left = 0f; return; }
            if (s_Plays != null && s_Plays != this) s_Plays.left = 0f; // one at a time
            s_Plays = this;
            left = 15f;
            hop.V += 0.35f;
            speed = 260f;
            glow = 1f;
            Sfx.Play("crank", transform.position, 0.3f, 1.8f, 7f);
            song = Sfx.Loop(s_Kinds[Which].song, transform, 0f, 20f);
            song.Pitch = 2f; // an octave up and twice as quick: that is all a music box does
            Fx.Play(FxKind.Sparkle, transform.position + Vector3.up * 0.08f, Vector3.up, 0.25f);
        }

        protected override void Tick(float dt)
        {
            if (body == null) return;
            if (there != Earned)
            {
                there = Earned;
                body.gameObject.SetActive(there);
            }
            if (!there) return;
            bool plays = left > 0f;
            if (plays) left -= dt;
            if (song != null)
            {
                float run = Mathf.Clamp01(left / 3f); // the spring gets tired
                song.Volume = 0.95f * Mathf.Clamp01(left * 2f);
                song.Pitch = Mathf.Lerp(1.45f, 2f, run);
                if (left <= 0f) { song.Dispose(); song = null; if (s_Plays == this) s_Plays = null; }
            }
            float run2 = Mathf.Clamp01(left / 3f);
            speed = Mathf.Lerp(speed, plays ? 150f * run2 + 20f : 0f, 1f - Mathf.Exp(-dt * 2f));
            turned = Mathf.Repeat(turned + speed * dt, 36000f);
            hop.Step(dt, 140f, 6f);
            glow = Mathf.MoveTowards(glow, plays ? 1f : 0.15f, dt * 0.8f);
            Vector3 up = Vector3.up * Mathf.Max(0f, hop.X);
            switch (Which)
            {
                case "windmill": case "sluice":
                    if (moves != null) moves.localRotation = Quaternion.AngleAxis(turned, axis) * movesTurn;
                    break;
                case "bell":
                    if (moves != null) moves.localRotation = Quaternion.AngleAxis(24f * Mathf.Sin(turned * 0.045f) * Mathf.Clamp01(speed / 90f), axis) * movesTurn;
                    break;
                case "lighthouse":
                    if (lamp != null) lamp.Level = glow * (plays ? 0.65f + 0.35f * Mathf.Sin(turned * 0.05f) : 1f);
                    break;
                case "tree": case "stones":
                    body.localRotation = Quaternion.Euler(0f, turned * 0.35f, 0f) * bodyTurn;
                    break;
                case "whale":
                    // It does not need to be wound up to float.
                    up += Vector3.up * (0.008f * Mathf.Sin(Time.time * 1.1f) + 0.06f * Mathf.Clamp01(speed / 120f));
                    float a = turned * 0.6f * Mathf.Deg2Rad, r = 0.045f * Mathf.Clamp01(speed / 120f);
                    up += new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                    body.localRotation = Quaternion.Euler(3f * Mathf.Sin(Time.time * 0.8f), turned * 0.6f, 2f * Mathf.Sin(Time.time * 0.9f)) * bodyTurn;
                    break;
            }
            body.localPosition = rest + up;
        }

        protected override void OnDisable() { song?.Dispose(); song = null; left = 0f; if (s_Plays == this) s_Plays = null; base.OnDisable(); }
        protected internal override void StartOver() { left = 0f; if (body != null) body.gameObject.SetActive(there = Earned); }
    }

    /// <summary>One of six frames on the wall. The player's own photographs hang in them, the newest first, until somebody chooses another.</summary>
    [DisallowMultipleComponent]
    public sealed class PhotoFrame : RoomThing
    {
        internal int Number;
        static readonly List<string> s_Files = new List<string>();
        static readonly List<PhotoFrame> s_Wall = new List<PhotoFrame>();
        float wide = 0.5f, high = 0.33f, turn = 1f, next;
        string shown;
        Texture2D hung;
        MeshRenderer picture;
        Material paper;
        Sway tilt;
        Transform hang;

        public override float Closely => 6f;
        bool Empty => s_Files.Count == 0 || s_Files.Count == 1 && Wanted() == null; // one photograph hangs in one frame
        public override string Prompt => Empty ? "Look at the empty frame" : s_Files.Count == 1 ? "Straighten the picture" : "Another picture";
        public override float Range => 1.8f;
        public override Vector3 Focus => transform.position;
        public override bool Available => base.Available && Faced;
        protected internal override bool Busy => turn < 1f || Mathf.Abs(tilt.X) + Mathf.Abs(tilt.V) > 0.001f || shown == null;

        void Start()
        {
            if (HomeSpots.Find(Home.Id, "frame_" + Number, out var s)) { wide = s.Get(0, wide); high = s.Get(1, high); }
            hang = new GameObject("Picture").transform;
            hang.SetParent(transform, false);
        }

        protected override void OnEnable() { base.OnEnable(); s_Wall.Add(this); }

        protected override void OnDisable() { s_Wall.Remove(this); base.OnDisable(); }

        // Two of them hang right above each other. Where the view points decides which one is meant.
        bool Faced
        {
            get
            {
                Camera eye = Cam.Rig?.Camera;
                if (eye == null) return true;
                foreach (var other in s_Wall)
                    if (other != this && Flat(other.transform.position - transform.position).sqrMagnitude < 0.09f && Off(eye.transform, other) < Off(eye.transform, this)) return false;
                return true;
            }
        }

        static float Off(Transform eye, PhotoFrame frame) => Mathf.Abs(Mathf.Asin(Mathf.Clamp((frame.transform.position - eye.position).normalized.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp(eye.forward.y, -1f, 1f)));

        static void Read()
        {
            s_Files.Clear();
            var notes = SaveSystem.Extra;
            for (int i = notes.album.Count - 1; i >= 0; i--) Keep(notes.album[i]);
            for (int i = notes.photos.Count - 1; i >= 0; i--) Keep(notes.photos[i].file);
        }

        static void Keep(string file) { if (!string.IsNullOrEmpty(file) && !s_Files.Contains(file) && !PhotoAlbum.Gone(file)) s_Files.Add(file); }

        /// <summary>True while this picture hangs on the wall.</summary>
        internal static bool Shows(string file)
        {
            foreach (var f in s_Wall) if (f != null && f.shown == file) return true;
            return false;
        }

        string key;
        string Key => key ??= "frame_" + Number + ":";

        /// <summary>True when somebody has chosen this picture for one of the frames.</summary>
        internal static bool Chosen(string file)
        {
            foreach (string f in Progress.Now.flags)
                if (f.StartsWith("frame_", System.StringComparison.Ordinal) && f.EndsWith(file, System.StringComparison.Ordinal) && f[f.Length - file.Length - 1] == ':') return true;
            return false;
        }

        // What was chosen for this frame, otherwise the newest ones in order.
        string Wanted()
        {
            if (s_Files.Count == 0) return null;
            foreach (string f in Progress.Now.flags)
                if (f.StartsWith(Key, System.StringComparison.Ordinal) && s_Files.Contains(f.Substring(Key.Length))) return f.Substring(Key.Length);
            return Number <= s_Files.Count ? s_Files[Number - 1] : null;
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position + transform.right * (wide * 0.5f), Another);

        void Another()
        {
            tilt.V += 0.8f;
            Read();
            if (Empty)
            {
                Say("An empty frame. It is waiting for a photograph of yours.", 4f);
                return;
            }
            if (s_Files.Count == 1) return;
            int i = s_Files.IndexOf(shown ?? Wanted() ?? s_Files[0]);
            string file = s_Files[(i + 1) % s_Files.Count];
            Progress.Now.flags.RemoveAll(f => f.StartsWith(Key, System.StringComparison.Ordinal));
            Progress.Set(Key + file);
            PhotoAlbum.Print(file); // so that it is here when the old one is out of the way
            Sfx.Play("page_turn", transform.position, 0.5f, Vary(), 10f);
            turn = 0f;
        }

        protected override void Tick(float dt)
        {
            tilt.Step(dt, 60f, 3.5f);
            hang.localRotation = Quaternion.Euler(0f, 0f, tilt.X * 7f);
            if (turn < 1f) turn = Mathf.Min(1f, turn + dt * 2.4f);
            if ((next -= dt) <= 0f || turn > 0.5f && turn - dt * 2.4f <= 0.5f)
            {
                next = 0.4f;
                if (Number == 1 || s_Files.Count == 0) Read();
                Hang();
            }
            if (picture == null) return;
            // The old one goes out to the left, the new one comes in from the right, behind the wood of the frame.
            float w = turn < 0.5f ? 1f - Ease(turn * 2f) : Ease(turn * 2f - 1f);
            picture.transform.localScale = new Vector3(wide * Mathf.Max(0.001f, w), high, 1f);
            picture.transform.localPosition = new Vector3((turn < 0.5f ? 1f : -1f) * (1f - w) * wide * 0.5f, 0f, 0f);
        }

        void Hang()
        {
            string file = Wanted();
            if (file == null || turn < 0.5f || file == shown && hung != null) return; // hung is null too when the album has taken its print back
            var print = PhotoAlbum.Print(file);
            if (print == null) // still on its way from the disk, or no longer there
            {
                next = 0.1f;
                if (PhotoAlbum.Gone(file)) Read();
                return;
            }
            if (paper == null)
            {
                var like = RoomPaint.Of("photograph", Color.white, 0.35f);
                if (like == null) return;
                paper = new Material(like) { name = "Photograph " + Number, hideFlags = HideFlags.DontSave };
                paper.SetFloat("_TexStrength", 1f);
                paper.SetFloat("_TexGain", 1f);
                paper.SetFloat("_Tiling", 1f);
                paper.SetFloat("_NormalStrength", 0f);
                paper.SetTexture("_NormalMap", null);
                picture = PlayMesh.Show("Photograph", Crop(print, wide / high), paper, hang);
            }
            paper.SetTexture("_BaseMap", hung = print);
            picture.enabled = true;
            string before = shown;
            shown = file;
            PhotoAlbum.LetGo(before);
        }

        // The prints are four to three, the frames three to two: a little sky and a little ground stay behind the frame.
        static Mesh Crop(Texture2D print, float shape)
        {
            var m = Instantiate(RoomPaint.Card);
            m.name = "Photograph";
            m.hideFlags = HideFlags.DontSave;
            float part = Mathf.Clamp01(print.width / (float)print.height / shape), low = (1f - part) * 0.5f;
            m.uv = new[] { new Vector2(0f, low), new Vector2(1f, low), new Vector2(0f, 1f - low), new Vector2(1f, 1f - low) };
            return m;
        }

        protected internal override void StartOver() { shown = null; hung = null; next = 0f; if (picture != null) picture.enabled = false; Read(); }
        void OnDestroy() { if (paper != null) Destroy(paper); }
        protected override void Greet() => tilt.V += 0.25f;
        public override void Bump(Vector3 point, Vector3 velocity) => tilt.V += 1.6f;
    }

    /// <summary>A barometer that is very sure of itself. It says what the weather is, and when somebody taps on the glass it changes its mind, and the weather with it.</summary>
    [DisallowMultipleComponent]
    public sealed class Barometer : RoomThing
    {
        // Sun at the top, then round with the clock: cloud, rain, fog, snow.
        const float Step = 72f;
        Part hand;
        Vector3 face;
        Sway needle; // degrees
        float goal, after = -1f, read, waits;
        int wish = -1, taps;

        public override float Closely => 4f;
        public override string Prompt => "Tap the barometer";
        public override float Range => 1.6f;
        protected internal override bool Busy => true;

        void Start()
        {
            hand = Piece("barometer_hand");
            face = Home.transform.InverseTransformDirection(transform.forward);
            needle.X = goal = Reads() * Step;
        }

        static int Reads() => Weather.Rain > 0.15f ? 2 : Weather.Fog > 0.45f ? 3 : Weather.Clouds > 0.62f ? 1 : 0;

        public override void Interact(IPlayer player) => Touch(player, transform.position, Tap);

        void Tap()
        {
            taps++;
            needle.V += 420f;
            Sfx.Play("barometer_tap", transform.position, 0.6f, Vary(0.05f), 10f);
            int now = wish >= 0 ? wish : Reads();
            wish = now switch { 0 => 1, 1 => 2, _ => 0 };
            goal = wish * Step;
            after = 1.6f;
        }

        protected override void Tick(float dt)
        {
            if (after > 0f && (after -= dt) <= 0f) Decide();
            else if (after <= 0f && (read -= dt) <= 0f)
            {
                read = 1f;
                if (wish < 0 || Reads() == wish || (waits -= 1f) < 0f) { wish = -1; goal = Reads() * Step; }
            }
            needle.Step(dt, 34f, 3.4f, goal);
            hand.Turn(Quaternion.AngleAxis(needle.X + 0.7f * Mathf.Sin(Time.time * 2.3f), face)); // face points at whoever looks, so this is the way of a clock
        }

        void Decide()
        {
            var w = WeatherDirector.Current;
            if (w == null) return;
            if (wish != 0 && WeatherDirector.Clears)
            {
                wish = -1;
                goal = 0f;
                Say("“Not tonight,” says the barometer. Something up there wants to be seen.", 4f);
                return;
            }
            waits = 30f;
            w.Turn(wish switch { 1 => WeatherKind.Cloudy, 2 => WeatherKind.Shower, _ => WeatherKind.Clear }, wish == 2 ? 110f : 200f, 7f);
            Say(wish switch
            {
                1 => "“Clouds,” says the barometer. Outside, the sky does as it is told.",
                2 => "“Rain,” says the barometer. You should not have insisted.",
                _ => "“Sun,” says the barometer, as if it had never said anything else.",
            }, 4f);
        }

        protected override void Greet() => needle.V += 40f;
        protected internal override void StartOver() { wish = -1; after = -1f; }
    }
}
