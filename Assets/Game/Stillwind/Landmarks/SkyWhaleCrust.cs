using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What makes the sleeping whale look like an island: eight pieces of rock around the body and a few small ones adrift nearby.
    /// When it wakes they crack, float apart and dissolve, one after the other.</summary>
    internal sealed class SkyWhaleCrust
    {
        static readonly int Crack_ = Shader.PropertyToID("_Crack"), Dissolve_ = Shader.PropertyToID("_Dissolve"), Away_ = Shader.PropertyToID("_Away");
        const int Drifting = 7;
        /// <summary>How long one piece takes to go.</summary>
        public const float Falls = 3.3f;
        // the flank that the film looks at goes first, then the front, so that nothing is left before the eye
        static readonly float[] s_Start = { 4.3f, 2.9f, 5.0f, 3.6f, 6.2f, 5.6f, 6.9f, 7.5f };

        sealed class Piece
        {
            public Transform T;
            public Renderer[] On;
            public Material[][] Stone, Dust; // as it was, and the ones that can come apart
            public Collider[] Solid;
            public Vector3 Home;             // drifting rocks: angle, distance, height
            public float Start, Size;
            public int Plate = -1;           // which part of the turf lies on it
            public bool Gone, Loose;
        }

        readonly List<Piece> pieces = new List<Piece>(16);
        readonly Dictionary<Material, Material> wide = new Dictionary<Material, Material>();
        readonly Transform root, whale;
        readonly LandmarkMotes pebbles, dust, light;
        readonly SkyWhaleTurf turf;
        bool whole = true;

        public bool Gone { get; private set; }
        /// <summary>Somebody sees the meadow on top of the sleeping island.</summary>
        public bool Overlooked => turf.Overlooked;

        public SkyWhaleCrust(Transform parent, SkyWhaleBody body)
        {
            root = parent;
            whale = body.Root;
            var plates = new List<Transform>();
            var shell = new GameObject("floating island").transform; // walked on like the other floating rocks
            shell.SetParent(whale, false);
            Kinematic(shell.gameObject);
            for (int i = 0; i < 8; i++)
            {
                var g = Bank.Spawn($"whale_crust_{i + 1}", whale.position, whale.rotation, shell);
                if (g == null) continue;
                var p = Make(g.transform, s_Start[i]);
                for (int r = 0; r < p.On.Length; r++)
                {
                    for (int k = 0; k < p.Stone[r].Length; k++) p.Stone[r][k] = Wide(p.Stone[r][k]);
                    p.On[r].sharedMaterials = p.Stone[r];
                }
                p.Plate = plates.Count;
                plates.Add(p.T);
                pieces.Add(p);
            }
            turf = new SkyWhaleTurf(whale, plates, body);
            foreach (var p in pieces)
            {
                var (on, solid) = turf.On(p.Plate);
                if (on == null) continue;
                p.On = Longer(p.On, on);
                p.Stone = Longer(p.Stone, on.sharedMaterials);
                p.Solid = Longer(p.Solid, solid);
            }
            var dice = new System.Random(77);
            for (int i = 0; i < Drifting; i++)
            {
                var g = Bank.Spawn("floating_rock_" + "abc"[i % 3], whale.position, Quaternion.Euler(0f, 360f * (float)dice.NextDouble(), 0f), root);
                if (g == null) continue;
                Kinematic(g);
                var p = Make(g.transform, 4f + 4.5f * (float)dice.NextDouble());
                p.Size = Mathf.Lerp(0.22f, 0.46f, (float)dice.NextDouble());
                p.T.localScale = Vector3.one * p.Size;
                p.Home = new Vector3(Mathf.PI * 2f * (i + 0.6f * (float)dice.NextDouble()) / Drifting, Mathf.Lerp(1.05f, 1.35f, (float)dice.NextDouble()), Mathf.Lerp(-17f, 7f, (float)dice.NextDouble()));
                pieces.Add(p);
            }
            pebbles = new LandmarkMotes("Pebbles", root, whale.position, 260, MoteShape.Pebble, new Vector3(20f, 11f, 48f), false, 40f)
                .Paint(new Color(0.66f, 0.62f, 0.55f, 1f), new Color(0.44f, 0.50f, 0.36f, 1f)).Live(5.5f, 0.16f, 0.75f, 0.4f, 1f, 420f)
                .Move(new Vector3(0f, 1.2f, 0f), 2.6f, 0.35f, 0.25f, 0.5f).Drift(1.4f, 0.5f, 1.4f);
            dust = new LandmarkMotes("Dust", root, whale.position, 80, MoteShape.Puff, new Vector3(19f, 12f, 46f), false, 60f)
                .Paint(new Color(0.93f, 0.90f, 0.82f, 0.26f), new Color(0.80f, 0.84f, 0.80f, 0.18f)).Live(6.5f, 5f, 12f, 1.9f, 1f, 520f)
                .Move(new Vector3(0f, -0.6f, 0f), 2.2f, 0f, 0.3f, 1.4f);
            light = new LandmarkMotes("Light in the cracks", root, whale.position, 200, MoteShape.Dot, new Vector3(19f, 12f, 48f), false, 40f)
                .Paint(new Color(0.8f, 1.9f, 1.7f, 1f), new Color(1.8f, 1.7f, 1.0f, 1f), 1f, 0.6f).Live(6f, 0.10f, 0.26f, 1f, 1f, 420f)
                .Move(new Vector3(0f, 2.2f, 0f), 1.2f, 0f, 0f, 0.4f).Drift(2.4f, 0.5f);
        }

        /// <summary>These stones are as big as houses. With the grain of a garden wall it would repeat like wallpaper.</summary>
        Material Wide(Material m)
        {
            if (m == null || !m.HasFloat("_Tiling") || !(m.name.StartsWith("stone") || m.name.StartsWith("rock"))) return m;
            if (wide.TryGetValue(m, out var w)) return w;
            w = new Material(m) { name = m.name + " wide" };
            w.SetFloat("_Tiling", m.GetFloat("_Tiling") * 0.34f);
            return wide[m] = w;
        }

        static void Kinematic(GameObject g)
        {
            var r = g.AddComponent<Rigidbody>();
            r.isKinematic = true;
            r.interpolation = RigidbodyInterpolation.None;
        }

        static Piece Make(Transform t, float start)
        {
            var p = new Piece { T = t, On = t.GetComponentsInChildren<Renderer>(), Start = start, Size = 1f };
            p.Stone = new Material[p.On.Length][];
            for (int i = 0; i < p.On.Length; i++) p.Stone[i] = p.On[i].sharedMaterials;
            var solid = new List<Collider>();
            foreach (var f in t.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null) continue;
                var c = f.gameObject.AddComponent<MeshCollider>();
                c.sharedMesh = f.sharedMesh;
                solid.Add(c);
            }
            p.Solid = solid.ToArray();
            return p;
        }

        static T[] Longer<T>(T[] all, T one)
        {
            System.Array.Resize(ref all, all.Length + 1);
            all[all.Length - 1] = one;
            return all;
        }

        /// <summary>Everything back in place, or everything gone.</summary>
        public void Set(bool on)
        {
            Gone = !on;
            turf.Set(on);
            whole = on;
            pebbles.Amount = dust.Amount = light.Amount = 0f;
            foreach (var p in pieces)
            {
                Melt(p);
                p.Loose = false;
                p.Gone = !on;
                p.T.gameObject.SetActive(on);
                for (int i = 0; i < p.On.Length; i++) p.On[i].sharedMaterials = p.Stone[i];
                foreach (var c in p.Solid) c.enabled = on;
            }
        }

        /// <summary>The small rocks go round, very slowly.</summary>
        public void Drift(float time)
        {
            if (Gone) return;
            foreach (var p in pieces)
            {
                if (p.Home == Vector3.zero || p.Gone) continue;
                float a = p.Home.x + time * 0.012f, sway = time * 0.31f + p.Home.x * 5f;
                Vector3 at = whale.position + Quaternion.Euler(0f, whale.eulerAngles.y, 0f) * new Vector3(Mathf.Cos(a) * 44f * p.Home.y, p.Home.z + Mathf.Sin(sway) * 0.7f, Mathf.Sin(a) * 62f * p.Home.y);
                p.T.SetPositionAndRotation(at, Quaternion.Euler(3f * Mathf.Sin(sway * 0.7f), p.Home.x * 57f + time * 1.1f, 3f * Mathf.Cos(sway * 0.6f)));
            }
        }

        /// <summary>The awakening. clock runs with the film.</summary>
        public void Break(float clock)
        {
            if (Gone) return;
            if (whole && clock > 2.6f)
            {
                whole = false;
                var turn = Quaternion.Euler(0f, whale.eulerAngles.y, 0f);
                foreach (var m in new[] { pebbles, dust, light }) m.Transform.SetPositionAndRotation(whale.position + Vector3.down * 9f, turn);
                pebbles.Burst(7f);
                dust.Burst(6.5f);
                light.Burst(6.5f);
            }
            bool left = false;
            foreach (var p in pieces)
            {
                if (p.Gone) continue;
                float t = (clock - p.Start) / Falls;
                left = true;
                if (t <= 0f) { if (p.Plate >= 0) turf.Brace(p.Plate, p.Start - clock); continue; }
                if (!p.Loose) Loosen(p);
                if (p.Plate >= 0) turf.Break(p.Plate, t, clock - p.Start);
                if (t >= 1f)
                {
                    p.Gone = true;
                    p.T.gameObject.SetActive(false);
                    Melt(p);
                    continue;
                }
                float apart = 3.4f * t * t * p.Size + 0.25f * LandmarkMath.Span(t, 0f, 0.08f), eaten = LandmarkMath.Span(t, 0.10f, 1f);
                foreach (var set in p.Dust)
                    foreach (var m in set) if (m != null) { m.SetFloat(Crack_, apart); m.SetFloat(Dissolve_, eaten); }
                if (t > 0.35f && p.Solid.Length > 0 && p.Solid[0].enabled) foreach (var c in p.Solid) c.enabled = false;
            }
            Gone = !left;
        }

        void Loosen(Piece p)
        {
            p.Loose = true;
            Bounds box = p.On.Length > 0 ? p.On[0].bounds : new Bounds(p.T.position, Vector3.one);
            foreach (var r in p.On) box.Encapsulate(r.bounds);
            // away from the body, not from its own middle, so that the pieces open like a shell
            Vector3 heart = Vector3.Lerp(whale.position + Vector3.down * 9f, box.center, p.Home == Vector3.zero ? 0.45f : 1f);
            p.Dust = new Material[p.On.Length][];
            for (int i = 0; i < p.On.Length; i++)
            {
                var set = new Material[p.Stone[i].Length];
                for (int k = 0; k < set.Length; k++)
                {
                    var from = turf.Crumbs(p.Stone[i][k]);
                    var look = from != null ? LandmarkFx.Make("Crumble") : null;
                    if (look == null) { set[k] = from; continue; }
                    look.CopyPropertiesFromMaterial(from);
                    look.SetColor("_Rim", new Color(0.30f, 1.35f, 1.20f, 1f)); // the rock has no such colour, and copying leaves nonsense in its place
                    look.renderQueue = -1;
                    look.SetVector(Away_, new Vector4(heart.x, heart.y, heart.z, p.Home == Vector3.zero ? 0.42f : 0.55f));
                    look.SetFloat(Crack_, 0f);
                    look.SetFloat(Dissolve_, 0f);
                    set[k] = look;
                }
                p.Dust[i] = set;
                p.On[i].sharedMaterials = set;
            }
            bool small = p.Home != Vector3.zero;
            Sfx.Play("gate_rise", box.center, small ? 0.35f : 0.9f, small ? 0.85f : 0.55f + 0.05f * (p.Start % 1f), 320f);
            Sfx.Play("land_hard", box.center, small ? 0.4f : 1f, small ? 0.8f : 0.5f, 320f);
        }

        void Melt(Piece p)
        {
            if (p.Dust == null) return;
            for (int i = 0; i < p.Dust.Length; i++)
                for (int k = 0; k < p.Dust[i].Length; k++)
                    if (p.Dust[i][k] != null && p.Dust[i][k] != p.Stone[i][k]) Object.Destroy(p.Dust[i][k]);
            p.Dust = null;
        }

        public void Tick(float dt)
        {
            pebbles.Tick(); dust.Tick(); light.Tick();
            turf.Tick(!Gone, dt);
        }

        public void Dispose()
        {
            foreach (var p in pieces) Melt(p);
            turf.Dispose();
            foreach (var m in wide.Values) Object.Destroy(m);
            pebbles.Dispose(); dust.Dispose(); light.Dispose();
        }
    }
}
