using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The oldest tree on the island. Its three lights got lost in the forest; led home, they wake the seed in its hollow and
    /// light climbs the bark into the leaves. Three bouncing toadstools lead up to the hollow.
    /// Goes on the heart_tree model (child: heart). It finds heart_crown and brings wisps and mushrooms itself.</summary>
    public sealed class GiantTree : LandmarkSite
    {
        [Tooltip("The leaves. Empty: looked up by name.")] public Transform crown;

        static readonly int Color_ = Shader.PropertyToID("_Color"), Root_ = Shader.PropertyToID("_Root"), Front_ = Shader.PropertyToID("_Front"), Power_ = Shader.PropertyToID("_Power"),
            Room_ = Shader.PropertyToID("_Room"), Bark_ = Shader.PropertyToID("_Bark"), Grain_ = Shader.PropertyToID("_Grain"), Map_ = Shader.PropertyToID("_BaseMap"), Tiling_ = Shader.PropertyToID("_Tiling"), Swap_ = Shader.PropertyToID("_SwapUV");
        const float SapAt = 2.9f, CrownAt = 6.6f, ForestAt = 10.9f; // seconds after waking: when the film looks at the roots, at the leaves and at the forest
        static readonly string[] s_Flags = { "wisp_home_0", "wisp_home_1", "wisp_home_2" };
        static readonly string[] s_Counting = { "", "One light is home. Two are still out there.", "Two lights are home. One is still out there." };
        /// <summary>How far a light leaps for whoever stands up in the hollow: over the crowns.</summary>
        const float High = 17f;
        static readonly Color s_Heart = new Color(0.70f, 1f, 0.52f), s_Leaves = new Color(0.86f, 1f, 0.34f);

        readonly Wisp[] wisps = new Wisp[3];
        readonly BounceMushroom[] steps = new BounceMushroom[3];
        LandmarkPart heart;
        LandmarkInlay seed, leaves;
        LandmarkShine shine;
        MeshRenderer bark;
        Material veins, room, none;
        Mesh strands;
        LandmarkCrowns answer, call;
        LandmarkShine halo;
        LandmarkMotes petals, flies;
        float glow, pulse, pulseAt = -100f, climb, veinPower, flicker, turnAt, beatAt, fresh, turned;
        bool told, answered, called;
        // afterwards
        float visit, walkAt, trailUntil, trailAt;
        int walker;

        public override Landmark Id => Landmark.GiantTree;
        protected override string Page => "giant_tree";
        protected override float StirRange => 75f;
        /// <summary>The three lights, for the test bot.</summary>
        public Wisp[] Wisps => wisps;
        /// <summary>The way up, lowest first.</summary>
        public BounceMushroom[] Steps => steps;
        public int LightsHome { get { int n = 0; foreach (var w in wisps) if (w != null && w.IsHome) n++; return n; } }

        internal Vector3 Foot => transform.position;
        internal Vector3 Front => LandmarkMath.Flat(transform.forward).normalized;
        Vector3 Crown => Foot + Vector3.up * 17.5f;
        internal Vector3 Heart => heart.Exists ? heart.Pivot : transform.TransformPoint(0f, 10.55f, 0.75f);

        protected override void Build()
        {
            heart = new LandmarkPart(transform, "heart", this).Moves(false);
            seed = new LandmarkInlay(heart.Self);
            Husk();
            shine = new LandmarkShine("Heart light", transform, Heart, 15f, 0f, 0f, 0.5f, 0.5f);
            Veins();
            FindCrown();
            Crowns();
            halo = new LandmarkShine("Crown light", transform, Crown, 0f, 0f, 0f, 0f, 0.5f);
            petals = new LandmarkMotes("Petals", transform, Foot + Vector3.up * 15.5f, 130, MoteShape.Petal, new Vector3(12f, 3f, 12f), true, 18f)
                .Paint(new Color(1f, 0.74f, 0.80f, 0.95f), new Color(0.98f, 0.95f, 0.78f, 0.95f), 0.12f).Live(15f, 0.10f, 0.19f, 1f, 1f, 110f)
                .Move(new Vector3(0f, -1.05f, 0f), 0.25f, 0f, 0f, 0.8f).Drift(0.7f, 1.0f, 1.6f, true);
            flies = new LandmarkMotes("Fireflies", transform, Foot + Vector3.up * 1.9f, 150, MoteShape.Dot, new Vector3(30f, 1.8f, 30f), true, 6f)
                .Paint(new Color(1.7f, 1.9f, 0.6f, 1f), new Color(0.8f, 1.9f, 1.1f, 1f), 1f, 1f).Live(11f, 0.05f, 0.095f, 1f, 1f, 85f)
                .Move(new Vector3(0f, 0.05f, 0f), 0.15f, 0f, 0f, 0.1f).Drift(1.1f, 0.6f);
            PlaceWisps();
            PlaceSteps();
            var go = new GameObject("Heart seed");
            go.transform.SetParent(transform, false);
            go.transform.position = Heart;
            go.AddComponent<HeartSeed>().Bind(this);
        }

        /// <summary>Bark thins out before the lens at any time. The leaves that hold the seed are bark too, but they stay as long as the seed does.</summary>
        readonly List<Material> husk = new List<Material>();
        void Husk()
        {
            if (!heart.Exists || !heart.Self.TryGetComponent<MeshRenderer>(out var r)) return;
            var looks = r.sharedMaterials;
            for (int i = 0; i < looks.Length; i++)
            {
                if (looks[i] == null || !looks[i].IsKeywordEnabled("_UNVEIL")) continue;
                looks[i] = new Material(looks[i]) { name = looks[i].name + " husk", hideFlags = HideFlags.DontSave };
                looks[i].DisableKeyword("_UNVEIL");
                husk.Add(looks[i]);
            }
            r.sharedMaterials = looks;
            r.gameObject.AddComponent<SeedFade>();
        }

        // Where the light runs when the tree wakes: through its own leaves, and from crown to crown through the forest.
        void Crowns()
        {
            var own = new List<Vector4>();
            for (int i = 0; i < 46; i++)
            {
                float up = 1f - 1.5f * (i + 0.5f) / 46f, round = Mathf.Sqrt(1f - up * up), turn = i * 2.399963f;
                Vector3 at = Crown + new Vector3(Mathf.Cos(turn) * round * 9.5f, up * 4.6f, Mathf.Sin(turn) * round * 9.5f);
                own.Add(new Vector4(at.x, at.y, at.z, 3.6f));
            }
            answer = new LandmarkCrowns("The crown answers", transform, own, Crown + Vector3.down * 5f, false, 1.6f, 7f);
            var wood = new List<Vector4>();
            foreach (var t in Scatter.Trees)
                if (LandmarkMath.FlatDistance(t, Foot) < 165f) wood.Add(new Vector4(t.x, t.y + t.w * 0.64f, t.z, t.w * 0.40f));
            call = new LandmarkCrowns("The forest hears it", transform, wood, Foot, true, 6f, 20f);
        }

        // Bark and hollow are drawn a second time, with nothing but light. What grows on them stays dark.
        void Veins()
        {
            veins = LandmarkFx.Make("Veins");
            MeshFilter trunk = null;
            foreach (var f in GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.name.StartsWith("col_") || heart.Exists && f.transform.IsChildOf(heart.Self)) continue;
                if (trunk == null || f.sharedMesh.vertexCount > trunk.sharedMesh.vertexCount) trunk = f;
            }
            if (trunk == null || veins == null) return;
            veins.SetColor(Color_, new Color(0.66f, 1f, 0.30f, 1f));
            veins.SetVector(Root_, Foot);
            room = new Material(veins) { hideFlags = HideFlags.DontSave };
            none = new Material(veins) { hideFlags = HideFlags.DontSave };
            none.SetColor(Color_, Color.clear);
            Vector3 middle = transform.TransformPoint(0f, 10.9f, 1.05f), back = -Front;
            room.SetVector(Room_, new Vector4(middle.x, middle.z, back.x, back.z));
            var parts = trunk.GetComponent<MeshRenderer>().sharedMaterials;
            var all = new Material[trunk.sharedMesh.subMeshCount];
            for (int i = 0; i < all.Length; i++)
            {
                var part = i < parts.Length ? parts[i] : null;
                all[i] = part == null ? none : part.name.StartsWith("bark") ? veins : part.name.StartsWith("wood_dark") ? room : none;
                if (all[i] != veins || !part.HasProperty(Map_)) continue;
                veins.SetTexture(Bark_, part.GetTexture(Map_));
                veins.SetVector(Grain_, new Vector4(part.GetFloat(Tiling_), part.GetFloat(Swap_), 0f, 0f));
            }
            bark = LandmarkFx.Show("Veins of light", trunk.transform, trunk.sharedMesh, veins, trunk.sharedMesh.bounds);
            bark.sharedMaterials = all;
            bark.enabled = false;
            Dress(trunk, parts);
        }

        // The balcony gets earth, moss and roots, and pictures of ivy hang where the model has single hard leaves.
        void Dress(MeshFilter trunk, Material[] parts)
        {
            Material moss = Bank.Material("nest_moss"), ivy = Bank.Material("leaf_ivy");
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                if (parts[i].name == "moss" && moss != null) parts[i] = moss;
                else if (parts[i].name == "leaf_prop" && ivy != null && Ivy(trunk, i, ivy)) parts[i] = none;
            }
            trunk.GetComponent<MeshRenderer>().sharedMaterials = parts;
            var nest = Bank.Spawn("heart_nest", transform.position, transform.rotation, transform);
            if (nest == null) return;
            foreach (var g in s_Green)
            {
                var plant = Bank.Spawn(g.Name, transform.TransformPoint(g.At), transform.rotation * Quaternion.Euler(0f, g.At.x * 97f, 0f), nest.transform);
                if (plant != null) plant.transform.localScale = Vector3.one * g.Size;
            }
        }

        static readonly (string Name, Vector3 At, float Size)[] s_Green = // metres along the tree's own axes, z out of the door
        {
            ("fern_a", new Vector3(2.55f, 9.20f, 2.15f), 0.75f), ("fern_b", new Vector3(-2.50f, 9.20f, 2.05f), 0.80f), ("fern_a", new Vector3(3.05f, 9.02f, 3.35f), 0.50f),
            ("fern_b", new Vector3(-2.65f, 9.02f, 4.35f), 0.46f), ("mushroom_a", new Vector3(-3.05f, 9.10f, 2.95f), 0.80f), ("mushroom_b", new Vector3(1.95f, 9.06f, 4.95f), 0.65f)
        };

        // Every leaf of the model becomes two cards. False when the mesh cannot be read or has no leaves.
        bool Ivy(MeshFilter trunk, int part, Material look)
        {
            var mesh = trunk.sharedMesh;
            if (!mesh.isReadable) return false;
            var from = mesh.vertices;
            var faces = mesh.GetTriangles(part);
            // points in the same place are one point, points of one triangle belong to one leaf
            var places = new Dictionary<Vector3Int, int>();
            var root = new List<int>();
            var ids = new int[faces.Length];
            int Top(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int i = 0; i < faces.Length; i++)
            {
                var key = Vector3Int.RoundToInt(from[faces[i]] * (2000f * trunk.transform.lossyScale.x));
                if (!places.TryGetValue(key, out int id)) { places[key] = id = root.Count; root.Add(id); }
                ids[i] = id;
                if (i % 3 > 0) root[Top(id)] = Top(ids[i - i % 3]);
            }
            Vector3 up = trunk.transform.InverseTransformDirection(Vector3.up);
            var leaves = new Dictionary<int, (int Count, Vector3 High, Vector3 Low)>();
            for (int i = 0; i < faces.Length; i++)
            {
                int leaf = Top(ids[i]);
                var v = from[faces[i]];
                if (!leaves.TryGetValue(leaf, out var l)) l = (0, v, v);
                leaves[leaf] = (l.Count + 1, Vector3.Dot(v, up) > Vector3.Dot(l.High, up) ? v : l.High, Vector3.Dot(v, up) < Vector3.Dot(l.Low, up) ? v : l.Low);
            }
            var at = new List<Vector3>(); var normals = new List<Vector3>(); var colors = new List<Color>();
            var uv = new List<Vector2>(); var middleXY = new List<Vector2>(); var middleZ = new List<Vector2>(); var triangles = new List<int>();
            var random = new System.Random(5);
            float Any(float a, float b) => a + (b - a) * (float)random.NextDouble();
            foreach (var l in leaves.Values)
            {
                if (l.Count != 18) continue; // six triangles: a leaf of ivy, everything else is grass that the balcony has covered
                Vector3 hang = l.Low - l.High, away = Vector3.ProjectOnPlane(hang, up).normalized, side = Vector3.Cross(up, away);
                float tall = hang.magnitude;
                for (int k = 0; k < 2; k++)
                {
                    var c = l.High + hang * Any(0.30f, 0.75f) + side * (tall * Any(-0.35f, 0.35f)) + away * (tall * Any(-0.45f, 0.15f));
                    float size = tall * Any(1.15f, 1.6f), tone = Any(0f, 1f), shade = Any(0.72f, 1f);
                    int b = at.Count;
                    for (int q = 0; q < 4; q++)
                    {
                        var corner = new Vector2(q == 1 || q == 2 ? 1f : 0f, q > 1 ? 1f : 0f);
                        at.Add(c + side * ((corner.x - 0.5f) * size) + up * ((corner.y - 0.5f) * size));
                        normals.Add((away + up * 0.7f).normalized);
                        colors.Add(new Color(shade, tone, 0.6f, 0.18f));
                        uv.Add(corner);
                        middleXY.Add(new Vector2(c.x, c.y));
                        middleZ.Add(new Vector2(c.z, size));
                    }
                    triangles.Add(b); triangles.Add(b + 1); triangles.Add(b + 2); triangles.Add(b); triangles.Add(b + 2); triangles.Add(b + 3);
                }
            }
            if (at.Count == 0) return false;
            strands = new Mesh { name = "Ivy", hideFlags = HideFlags.DontSave };
            strands.SetVertices(at); strands.SetNormals(normals); strands.SetColors(colors);
            strands.SetUVs(0, uv); strands.SetUVs(1, middleXY); strands.SetUVs(2, middleZ);
            strands.SetTriangles(triangles, 0);
            var go = new GameObject("Ivy");
            go.transform.SetParent(trunk.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = strands;
            go.AddComponent<MeshRenderer>().sharedMaterial = look;
            return true;
        }

        void FindCrown()
        {
            if (crown == null) crown = Bank.Child(transform, "heart_crown");
            if (crown == null) { var g = GameObject.Find("Heart Crown"); if (g != null) crown = g.transform; }
            if (crown == null)
            {
                var g = Bank.Spawn("heart_crown", transform.position, transform.rotation, transform);
                if (g != null) crown = g.transform;
            }
            leaves = new LandmarkInlay(crown, "leaf");
        }

        // Places are given as metres east and north of the tree.
        Vector3 Near(float east, float north)
        {
            var p = Foot + new Vector3(east, 0f, north);
            return Island.Ready ? Island.Ground(p) : p;
        }

        void PlaceWisps()
        {
            var lair = Near(-17.5f, 43f);
            var opens = LandmarkMath.Flat(Foot - lair).normalized;
            var up = Island.Ready ? Island.Normal(lair.x, lair.z) : Vector3.up;
            var log = Bank.Spawn("fallen_log", lair + Vector3.down * 0.06f, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.LookRotation(Vector3.Cross(opens, Vector3.up)), transform);
            Vector3 mouth = lair + opens * 2f + Vector3.up * 0.36f;
            if (log != null)
            {
                LandmarkPart.MakeSolid(log);
                mouth = log.transform.TransformPoint(new Vector3(2f, 0.36f, 0f)); // the hollow opens at its +X end
                opens = log.transform.right;
            }
            Make(0, new[] { Near(39f, -10f) }, Vector3.up);
            Make(1, new[] { mouth }, opens);
            // Four clearings, each one in sight of the one before, back towards the tree. Found with PlayProbe.Chain.
            Make(2, new[] { Near(26f, 52f), Near(28.8f, 33.3f), Near(32.1f, 17.3f), Near(22.5f, 4.7f) }, Vector3.up);
        }

        void Make(int i, Vector3[] places, Vector3 facing)
        {
            var go = new GameObject("Wisp " + (i + 1));
            go.transform.SetParent(transform, false);
            wisps[i] = go.AddComponent<Wisp>();
            wisps[i].Bind(this, i, places, facing);
        }

        // Three toadstools on the ground: over to the second, over to the third, and up through the air into the hollow.
        void PlaceSteps()
        {
            var at = new[] { new Vector3(-6.6f, 0f, -3.5f), new Vector3(-6.95f, 0f, 2.8f), new Vector3(0.6f, 0f, 8.6f) };
            for (int i = 0; i < 3; i++)
            {
                var p = transform.TransformPoint(at[i]);
                if (Island.Ready) p.y = Island.Height(p);
                var go = Bank.Spawn("mushroom_bounce", p + Vector3.down * 0.53f, transform.rotation * Quaternion.Euler(0f, 97f * i, 0f), transform);
                if (go == null) continue;
                steps[i] = go.AddComponent<BounceMushroom>();
                if (i > 0 && steps[i - 1] != null) steps[i - 1].next = steps[i];
            }
            if (steps[2] != null) steps[2].LeadsTo(transform.TransformPoint(0f, 9.05f, 3.9f));
        }

        protected override void Settle(bool awake)
        {
            for (int i = 0; i < 3; i++) wisps[i].Settle(awake || Progress.Has(s_Flags[i]));
            glow = Goal(awake);
            climb = awake ? 40f : 0f;
            pulseAt = -100f;
            pulse = flicker = beatAt = veinPower = 0f;
            answered = called = awake;
            answer.Stop();
            call.Stop();
            petals.Amount = awake ? 0.7f : 0f;
            flies.Amount = 0f;
            told = false;
            fresh = 2f;
            visit = trailUntil = 0f;
            walkAt = Time.time + 20f;
        }

        // Every light that is home warms the seed a little.
        float Goal(bool awake) => awake ? 1f : 0.13f * LightsHome;

        // ---------------------------------------------------------------- the lights
        internal int Slot(Wisp w)
        {
            int n = 0;
            foreach (var o in wisps) { if (o == w) return n; if (o.IsFollowing) n++; }
            return n;
        }

        /// <summary>How many lights have been led home already.</summary>
        internal static int Home => Of(Landmark.GiantTree) is GiantTree tree ? tree.LightsHome : 0;

        /// <summary>One of them comes along with the player just now, or flies the last stretch.</summary>
        internal static bool Leads
        {
            get
            {
                if (Of(Landmark.GiantTree) is GiantTree tree) foreach (var w in tree.wisps) if (w != null && (w.IsFollowing || w.IsReturning)) return true;
                return false;
            }
        }

        /// <summary>The nearest light that still waits somewhere. False while one follows already, or when none is lost.</summary>
        internal static bool Lost(Vector3 from, out Vector3 at) => Lost(from, out at, out _);

        /// <summary>near: from here one sees it without being led. The one in the log shows only to those who stand before its hole.</summary>
        internal static bool Lost(Vector3 from, out Vector3 at, out float near)
        {
            at = default;
            near = 7f;
            var tree = Of(Landmark.GiantTree) as GiantTree;
            if (tree == null || tree.IsAwake) return false;
            float least = float.MaxValue;
            foreach (var w in tree.wisps)
            {
                if (w == null || w.IsFollowing || w.IsReturning) return false;
                float far = LandmarkMath.FlatDistance(from, w.At);
                if (w.IsHome || far >= least) continue;
                least = far;
                at = w.At;
                near = w.Hides ? 3f : 7f;
            }
            return least < float.MaxValue;
        }

        internal void Found(Wisp w)
        {
            if (!Settings.Hints) return;
            if (!told) Hud.Screen?.Hint("It follows you. Lead it home to the old tree.", 5f);
            else if (w == wisps[2]) Hud.Screen?.Hint("It is out of breath. Now it comes along with you.", 5f);
            told = true;
        }

        /// <summary>One of them has seen the tree and flies the last stretch alone.</summary>
        internal void Sees(Wisp w)
        {
            Player.Current?.LookAt(Heart, 5f);
            int home = LightsHome;
            // Whoever has run up to the trunk sees nothing but bark, and the light flies round it and in at the front. So the picture steps back.
            if (Game.Playing && Player.Exists && Player.Current.State == MoveState.Ground) FliesHome(home).Play(null);
            else Cam.Rig?.Toward(Heart, 5f);
            if (home < 2) Hud.Screen?.Caption("There! From here it knows the way.", 4f); // the last one wakes the tree, and that needs no words
        }

        /// <summary>The whole trunk from the side of the hollow, while a light circles up round it. After the last one the tree wakes at once.</summary>
        LandmarkFilm FliesHome(int home)
        {
            float yaw = LandmarkMath.Yaw(Front), side = home == 1 ? -1f : 1f, seconds = Wisp.HomeSeconds + (home < 2 ? 1.4f : 0.1f);
            Vector3 up = Vector3.up;
            return new LandmarkFilm().Glide(LandmarkFilm.Spot(Foot, yaw + 20f * side, 17f, 2.6f), LandmarkFilm.Spot(Foot, yaw + 9f * side, 15f, 8.5f),
                Foot + up * 4.5f, Heart - up * 0.6f, seconds, 58f, 50f, null, 1.3f).Clear(Foot, 16f, 14f);
        }

        internal void CameHome(Wisp w)
        {
            int i = System.Array.IndexOf(wisps, w);
            if (i >= 0) Progress.Set(s_Flags[i]);
            Fx.Play(FxKind.GlowBurst, Heart, Front, 1.4f, w.Light);
            Fx.Play(FxKind.Sparkle, Heart, Vector3.up, 2f);
            flicker = 1f;
            int home = LightsHome;
            Pulse(0.4f + 0.2f * home);
            if (IsAwake) return;
            if (home >= 3) WakeUp();
            else { Sfx.Play("bloom", Heart, 0.4f, AudioMath.Up(home == 1 ? 0 : 5), 60f); Hud.Screen?.Caption(s_Counting[home], 4f); }
        }

        /// <summary>Somebody has laid a hand on the seed.</summary>
        internal void Beat()
        {
            flicker = 1f;
            Pulse(IsAwake ? 1f : 0.35f);
            Sfx.Play("handpan_1", Heart, 0.6f, 0.75f, 45f);
            Sfx.Play("chime_3", Heart, 0.45f, 1f, 45f);
            Fx.Play(FxKind.GlowBurst, Heart, Vector3.up, 1.2f, s_Heart);
            if (IsAwake) { Fx.Play(FxKind.Petals, Foot + Vector3.up * 14f + Front * 5f, Vector3.down, 3f); Fx.Shake(Foot + Vector3.up * 14f, 12f); Hud.Screen?.Caption("Slow, and warm. It is wide awake now.", 4f); return; }
            turnAt = Time.time + 1.5f; // first the seed itself, then the place where one of them leaps
            foreach (var w in wisps) w.Answer(2.8f + 0.3f * System.Array.IndexOf(wisps, w), High);
            Hud.Screen?.Caption("It is warm. It is waiting for its lights.", 4f);
        }

        void Pulse(float strength)
        {
            pulse = strength;
            pulseAt = Time.time;
        }

        protected override void Stir()
        {
            flicker = 0.7f;
            Sfx.Play("wood_creak", Foot + Vector3.up * 5f, 0.35f, 0.6f, 60f);
            Fx.Play(FxKind.Leaves, Foot + Vector3.up * 13f + Front * 4f, Vector3.down, 1.6f);
            for (int i = 0; i < 3; i++) wisps[i].Answer(0.6f + 0.45f * i);
        }

        protected override void OnWake()
        {
            for (int i = 0; i < 3; i++) if (!wisps[i].IsHome) wisps[i].Settle(true);
            climb = beatAt = 0f;
            answered = called = false;
            pulseAt = -100f;
            flicker = 1f;
            Player.Current?.LookAt(Heart, 5f);
            Sfx.Play("wood_creak", Foot + Vector3.up * 6f, 0.8f, 0.5f, 90f);
        }

        // ---------------------------------------------------------------- every frame
        protected override void Tick(float dt)
        {
            foreach (var w in wisps) w.Tick(dt);
            if (turnAt > 0f && Time.time > turnAt)
            {
                turnAt = -1f;
                if (Game.Playing && Player.Exists && (Player.Current.Position - Heart).sqrMagnitude < 25f && Lost(Heart, out Vector3 at))
                {
                    at.y += 0.8f * High;
                    Cam.Rig?.Toward(at, 3.5f);
                    Player.Current.LookAt(at, 3.5f);
                }
            }
            if (!IsAwake && LightsHome >= 3) WakeUp(); // the journey was put down in the very moment the last one came home
            fresh -= dt; // a loaded or a new journey shows from any distance how the tree stands
            if (Distance > 260f && fresh < 0f) return;
            float now = Time.time, night = 1f - Clock.Daylight;
            glow = LandmarkMath.Damp(glow, Goal(IsAwake), IsAwake ? 0.9f : 1.6f, dt);
            flicker = LandmarkMath.Damp(flicker, 0f, 1.5f, dt);

            // a slow heart: two beats and a rest
            float phase = Mathf.Repeat(now, 2.4f), beat = Mathf.Exp(-9f * phase) + 0.65f * Mathf.Exp(-9f * Mathf.Repeat(phase - 0.38f, 2.4f));
            float bright = glow * (0.72f + 0.42f * beat) + flicker * (0.45f + 0.25f * Mathf.Sin(now * 23f) * (1f - glow));
            seed.Set(s_Heart, 0.10f + 0.9f * bright); // more, and its folds drown in white
            shine.Transform.position = Heart;
            shine.Set(s_Heart, 0.3f * bright, 3.2f + 1.6f * bright, bright * (3f + 7f * night));
            heart.Slide(Vector3.up * (0.13f * Mathf.Sin(now * 0.9f)));
            turned = Mathf.Repeat(turned + dt * (6f + 12f * glow), 360f); // added up: running time times a changing speed would whirl it round
            heart.Turn(Quaternion.AngleAxis(turned, Vector3.up));

            Climb(dt, now, night);
            float fall = IsAwake ? Since < 14f ? 1f : 0.55f : 0f, fly = IsAwake ? Mathf.Max(night, 1f - LandmarkMath.Span(Since, 14f, 24f)) : 0f;
            petals.Amount = Mathf.MoveTowards(petals.Amount, fall, dt * 0.3f);
            flies.Amount = Mathf.MoveTowards(flies.Amount, fly, dt * 0.25f);
            if (IsAwake && Game.Playing && night > 0.6f && flies.Amount > 0.5f && PlayerDistance < 26f) Progress.Discover("fireflies");
            if (IsAwake && Since > 30f) Accompany(dt, now);
            if (!IsAwake || Since > 14f || Since < beatAt) return;
            beatAt = Since + 0.35f;
            Fx.Play(FxKind.Petals, Foot + Vector3.up * Random.Range(12f, 17f) + LandmarkMath.FromYaw(Random.value * 360f) * Random.Range(3f, 9f), Vector3.down, 2f);
        }

        // Whoever stayed a while is not let go alone: a light comes along, and petals trail behind them for the first steps.
        void Accompany(float dt, float now)
        {
            if (!Game.Playing || !Player.Exists) return;
            var p = Player.Current;
            float far = LandmarkMath.FlatDistance(p.Position, Foot);
            if (far < 20f) { visit += dt; return; }
            if (now < trailUntil && now > trailAt && far < 90f)
            {
                trailAt = now + 0.45f;
                if (p.Velocity.sqrMagnitude > 1f) Fx.Play(FxKind.Petals, p.Position + Vector3.up * 1.5f - p.Forward * 0.6f, Vector3.up * 0.4f + Wind.Direction * 0.3f, 0.45f);
            }
            if (far < 24f) return;
            bool stayed = visit > 10f;
            visit = 0f;
            if (!stayed || now < walkAt || p.State != MoveState.Ground) return;
            walkAt = now + 120f;
            trailUntil = now + 22f;
            wisps[walker].Stroll(Random.Range(45f, 65f));
            walker = (walker + 1) % wisps.Length;
        }

        void Climb(float dt, float now, float night)
        {
            if (IsAwake && Since > SapAt) climb = Mathf.Min(climb + dt * (climb < 14f ? 4.2f : 6.5f), 40f); // up out of the roots, then faster into the leaves
            if (IsAwake && !answered && Since > CrownAt)
            {
                answered = true;
                answer.Send(s_Leaves, 0.08f, 34f, 3.6f); // many cards lie over each other here: more burns the leaves white
                Sfx.Play("bloom", Crown, 1f, AudioMath.Up(-5), 160f);
                for (int i = 0; i < 6; i++) Fx.Play(FxKind.Petals, Crown + LandmarkMath.FromYaw(60f * i) * 9f, Vector3.up, 2.4f);
            }
            if (IsAwake && !called && Since > ForestAt)
            {
                called = true;
                call.Send(s_Leaves, 0.40f, 175f, 5.6f);
            }
            answer.Tick(dt);
            call.Tick(dt);
            float run = (now - pulseAt) * 9f, wave = run < 34f ? pulse * (1f - run / 34f) : 0f;
            bool newLight = IsAwake && climb < 34f && Since > SapAt;
            float power = newLight ? 1.7f : IsAwake && climb > 0f ? 0.34f + 0.5f * night + 0.8f * wave : 1.2f * wave;
            veinPower = LandmarkMath.Damp(veinPower, power, power > veinPower ? 7f : 1.1f, dt);
            bool on = veins != null && bark != null && veinPower > 0.01f;
            if (bark != null && bark.enabled != on) bark.enabled = on;
            if (on)
            {
                float front = newLight ? climb - 1f : IsAwake ? 60f : run;
                veins.SetFloat(Front_, front);
                room.SetFloat(Front_, front);
                veins.SetFloat(Power_, veinPower);
                room.SetFloat(Power_, veinPower);
            }
            // The leaves catch the light when it arrives, then keep a shimmer that wanders with the wind.
            float arrived = IsAwake ? LandmarkMath.Span(climb, 13f, 26f) : 0f, first = arrived * Mathf.Exp(-Mathf.Max(0f, climb - 24f) * 0.16f);
            float gust = Wind.GustAt(Heart), shimmer = 0.5f + 0.5f * Mathf.Sin(now * 1.7f + 5f * gust);
            float lift = arrived * ((0.05f + 0.16f * night) * (0.7f + 0.5f * shimmer) + 0.80f * first) + 0.5f * wave * LandmarkMath.Span(run, 11f, 20f);
            leaves.Set(s_Leaves, lift);
            halo.Set(s_Leaves, 0.34f * Mathf.Max(0f, first - 0.08f), 40f); // so that it goes out at last
        }

        private protected override void Shoot(LandmarkFilm film)
        {
            Vector3 front = Front, side = Vector3.Cross(Vector3.up, front), h = Heart, up = Vector3.up;
            float yaw = LandmarkMath.Yaw(front);
            // the last light comes home
            film.Glide(h + front * 8.6f + side * 1.6f + up * 0.7f, h + front * 5.6f + side * 0.6f + up * 0.4f, h, h, 2.6f, 48f, 42f, null, 2f);
            // light wells up out of the roots
            film.Glide(LandmarkFilm.Spot(Foot, yaw + 16f, 13.5f, 1.2f), LandmarkFilm.Spot(Foot, yaw + 23f, 14.5f, 3.2f), Foot + up * 2f, Foot + up * 13f, 3.4f, 62f, 66f, null, 1.1f).Clear(Foot, 18f, 10f);
            // the whole tree, and the leaves answer
            film.Glide(LandmarkFilm.Spot(Foot, yaw - 6f, 43f, 8f), LandmarkFilm.Spot(Foot, yaw + 10f, 38f, 13f), Foot + up * 13f, Foot + up * 14f, 4.4f, 52f, 50f, null, 3f).Clear(Foot, 29f, 24f);
            // and the island hears it
            film.Glide(Foot + LandmarkMath.FromYaw(258f) * 62f + up * 36f, Foot + LandmarkMath.FromYaw(250f) * 66f + up * 41f, Foot + LandmarkMath.FromYaw(82f) * 60f + up * 4f, Foot + LandmarkMath.FromYaw(80f) * 95f + up * 2f, 3.9f, 58f, 54f, "Three lights, home at last.", 8f)
                .Clear(Foot + up * 6f, 22f, 24f);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            shine?.Dispose();
            petals?.Dispose();
            flies?.Dispose();
            answer?.Dispose();
            call?.Dispose();
            halo?.Dispose();
            foreach (var m in new[] { veins, room, none }) if (m != null) Destroy(m);
            if (strands != null) Destroy(strands);
            foreach (var m in husk) Destroy(m);
        }
    }
}
