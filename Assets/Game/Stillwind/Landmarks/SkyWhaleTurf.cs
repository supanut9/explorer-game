using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>The meadow on the sleeping island. A carpet of turf lies over the plates of the shell and runs out on the whale's own moss, so that neither
    /// a gap nor a step shows between them. Every part belongs to the plate below it and breaks with it. Grass, flowers and stones appear only
    /// when somebody comes up here; until then nothing is sown and nothing is drawn.</summary>
    internal sealed class SkyWhaleTurf
    {
        const float Step = 0.9f, X0 = -27.9f, Z0 = -60.3f;
        const int Wide = 63, Long = 128;       // points of the net that is laid over the island
        const float Lowest = -5.2f;            // ledges further down hang on the walls and stay as they are
        const int RunOut = 4;                  // steps from the last plate to where it has gone under the whale's moss
        const float None = -999f;
        const float Full = 34f, Gone = 78f;    // metres from the eye: grass in full height, and none
        const double Patience = 0.0012;        // seconds a frame for sowing

        struct Thing { public Transform T; public Collider Solid; public Vector3 At, Spin; public Quaternion Turn; public float Waits; }

        sealed class Part
        {
            public Transform Plate;
            public MeshRenderer On;
            public MeshCollider Solid;
            public Mesh Shape;
            public Vector3 Middle;
            public Material Look;
            public float Reach, Up, Bare, Left = 1f;
            public Vector3[] At;
            public float[] Inside;
            public int[] Faces;             // where something can grow
            public int Next;
            public SkyWhaleMeadow Grass;
            public bool Grown, Shown;
            public readonly List<Thing> Things = new List<Thing>();
        }

        readonly Transform whale;
        readonly Part[] parts;
        static readonly int Bare_ = Shader.PropertyToID("_Bare");
        readonly Material plain, crumbs;

        /// <summary>Somebody looks at the top from above or from its rim.</summary>
        public bool Overlooked { get; private set; }

        public SkyWhaleTurf(Transform whale, IReadOnlyList<Transform> plates, SkyWhaleBody body)
        {
            this.whale = whale;
            parts = new Part[plates.Count];
            const int n = Wide * Long;
            float[] plate = Blank(n), rock = Blank(n), back = Blank(n), high = Blank(n), least = Blank(n);
            var owner = new int[n];
            for (int k = 0; k < n; k++) owner[k] = -1;
            Material stone = null;
            for (int i = 0; i < plates.Count; i++)
                foreach (var f in plates[i].GetComponentsInChildren<MeshFilter>())
                {
                    var r = f.GetComponent<MeshRenderer>();
                    Mesh m = f.sharedMesh;
                    if (r == null || m == null || !m.isReadable) continue;
                    var to = whale.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    Vector3[] v = m.vertices;
                    for (int k = 0; k < v.Length; k++) v[k] = to.MultiplyPoint3x4(v[k]);
                    Material[] looks = r.sharedMaterials;
                    for (int s = 0; s < m.subMeshCount && s < looks.Length; s++)
                    {
                        if (looks[s] == null) continue;
                        bool green = looks[s].name.Contains("moss");
                        if (green) plain = looks[s];
                        else if (stone == null || stone.name.Contains("dark")) stone = looks[s];
                        Press(v, m.GetTriangles(s), green ? plate : rock, green ? owner : null, i);
                    }
                }
            if (plain == null) return;

            // the back between the plates, close to them
            float[] toPlate = Way(plate);
            Physics.SyncTransforms();
            for (int k = 0; k < n; k++)
            {
                Vector3 p = Spot(k);
                if (toPlate[k] > RunOut + 1.5f || Mathf.Abs(p.x) > 18.5f || p.z < -37f || p.z > 45f) continue;
                float y = body.Floor(p.x, p.z, None, true);
                if (y > Lowest) back[k] = y;
            }
            // what belongs to the top: plates, boulders, the back, and gaps between them that are narrower than two steps on each side
            var some = Blank(n);
            for (int k = 0; k < n; k++)
            {
                Vector3 p = Spot(k);
                if (plate[k] > None || rock[k] > None || back[k] > None || Mathf.Abs(p.x) < 12f && p.z > -16f && p.z < 34f) some[k] = 0f;
            }
            float[] gap = Way(some), rest = Blank(n);
            for (int k = 0; k < n; k++) if (gap[k] > 2.1f) rest[k] = 0f;
            float[] shore = Way(rest);
            for (int k = 0; k < n; k++) rest[k] = shore[k] > 2.1f ? None : 0f;
            shore = Way(rest); // steps to the open air

            // how high it has to be at least, and where its height is given
            var given = new bool[n];
            for (int z = 1; z < Long - 1; z++)
            for (int x = 1; x < Wide - 1; x++)
            {
                int k = z * Wide + x;
                if (rest[k] > None || toPlate[k] > RunOut + 0.01f) continue;
                if (shore[k] < 1.5f)
                {
                    if (plate[k] <= None) continue;
                    high[k] = plate[k] - 0.05f; // its rim dips into the plate
                    given[k] = true;
                }
                else if (back[k] > None && toPlate[k] > RunOut - 0.9f) { high[k] = back[k] - 0.3f; given[k] = true; }
                else
                {
                    float most = None;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) most = Mathf.Max(most, plate[k + j * Wide + i]); // no edge of a plate may look out between two points
                    if (most > None) most += 0.05f;
                    if (back[k] > None && toPlate[k] <= 2f) most = Mathf.Max(most, back[k] + 0.06f);
                    least[k] = most;
                    high[k] = most > None ? most : back[k];
                }
            }
            Bridge(high, owner, rest, toPlate);
            Settle(high, least, given);
            for (int k = 0; k < n; k++)
                if (high[k] > None && !given[k] && toPlate[k] < 1.6f)
                {
                    Vector3 p = Spot(k);
                    high[k] += 0.17f * Mathf.PerlinNoise(p.x * 0.23f + 61f, p.z * 0.23f + 17f) * Mathf.Clamp01(shore[k] - 1.5f);
                }

            crumbs = new Material(plain) { name = plain.name + " of the turf", hideFlags = HideFlags.DontSave };
            Color c = plain.GetColor("_Tint").linear;
            crumbs.SetColor("_Tint", new Color(c.r * 1.03f, c.g * 0.88f, c.b * 1.42f, 1f).gamma); // the colour that the meadow has on the whole
            for (int i = 0; i < parts.Length; i++) parts[i] = Lay(plates[i], i, Look(crumbs, stone), high, owner, back, rock, plate, shore);
            Decorate(body, high, owner, back, rock, toPlate, shore);
        }

        static float[] Blank(int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = None; return a; }
        static Vector3 Spot(int k) => new Vector3(X0 + k % Wide * Step, 0f, Z0 + k / Wide * Step);

        /// <summary>Lays triangles that face up on the net and keeps the highest.</summary>
        static void Press(Vector3[] v, int[] t, float[] into, int[] owner, int who)
        {
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]], n = Vector3.Cross(b - a, c - a);
                if (n.y <= 0.25f * n.magnitude) continue;
                int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - X0) / Step)), x1 = Mathf.Min(Wide - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - X0) / Step));
                int z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - Z0) / Step)), z1 = Mathf.Min(Long - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - Z0) / Step));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = X0 + x * Step, pz = Z0 + z * Step;
                    if (Side(a, b, px, pz) < -1e-4f || Side(b, c, px, pz) < -1e-4f || Side(c, a, px, pz) < -1e-4f) continue;
                    float y = a.y - (n.x * (px - a.x) + n.z * (pz - a.z)) / n.y;
                    int k = z * Wide + x;
                    if (y < Lowest || y <= into[k]) continue;
                    into[k] = y;
                    if (owner != null) owner[k] = who;
                }
            }
        }

        static float Side(Vector3 a, Vector3 b, float x, float z) => (b.z - a.z) * (x - a.x) - (b.x - a.x) * (z - a.z);

        /// <summary>Steps from every point to the nearest one that has a value.</summary>
        static float[] Way(float[] from)
        {
            var d = new float[from.Length];
            for (int k = 0; k < d.Length; k++) d[k] = from[k] > None ? 0f : 999f;
            for (int z = 0; z < Long; z++)
            for (int x = 0; x < Wide; x++)
            {
                int k = z * Wide + x;
                if (x > 0) d[k] = Mathf.Min(d[k], d[k - 1] + 1f);
                if (z > 0) d[k] = Mathf.Min(d[k], d[k - Wide] + 1f);
                if (z > 0 && x > 0) d[k] = Mathf.Min(d[k], d[k - Wide - 1] + 1.41f);
                if (z > 0 && x < Wide - 1) d[k] = Mathf.Min(d[k], d[k - Wide + 1] + 1.41f);
            }
            for (int z = Long - 1; z >= 0; z--)
            for (int x = Wide - 1; x >= 0; x--)
            {
                int k = z * Wide + x;
                if (x < Wide - 1) d[k] = Mathf.Min(d[k], d[k + 1] + 1f);
                if (z < Long - 1) d[k] = Mathf.Min(d[k], d[k + Wide] + 1f);
                if (z < Long - 1 && x < Wide - 1) d[k] = Mathf.Min(d[k], d[k + Wide + 1] + 1.41f);
                if (z < Long - 1 && x > 0) d[k] = Mathf.Min(d[k], d[k + Wide - 1] + 1.41f);
            }
            return d;
        }

        /// <summary>Points over a gap take their height from their neighbours, and every point learns to which plate it belongs.</summary>
        static void Bridge(float[] high, int[] owner, float[] rest, float[] toPlate)
        {
            for (int pass = 0; pass < 9; pass++)
            {
                var was = (float[])high.Clone();
                var mine = (int[])owner.Clone();
                for (int z = 1; z < Long - 1; z++)
                for (int x = 1; x < Wide - 1; x++)
                {
                    int k = z * Wide + x, seen = 0;
                    float sum = 0f;
                    for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        int o = k + j * Wide + i;
                        if (was[o] > None) { sum += was[o]; seen++; }
                        if (owner[k] < 0 && mine[o] >= 0) owner[k] = mine[o];
                    }
                    if (high[k] <= None && seen > 0 && rest[k] <= None && toPlate[k] <= RunOut + 0.01f) high[k] = sum / seen;
                }
            }
        }

        /// <summary>Steps between two plates become slopes.</summary>
        static void Settle(float[] high, float[] least, bool[] given)
        {
            for (int pass = 0; pass < 16; pass++)
            {
                var was = (float[])high.Clone();
                for (int z = 1; z < Long - 1; z++)
                for (int x = 1; x < Wide - 1; x++)
                {
                    int k = z * Wide + x;
                    if (given[k] || was[k] <= None) continue;
                    float sum = 0f;
                    int seen = 0;
                    if (was[k - 1] > None) { sum += was[k - 1]; seen++; }
                    if (was[k + 1] > None) { sum += was[k + 1]; seen++; }
                    if (was[k - Wide] > None) { sum += was[k - Wide]; seen++; }
                    if (was[k + Wide] > None) { sum += was[k + Wide]; seen++; }
                    if (seen > 0) high[k] = Mathf.Max(Mathf.Lerp(was[k], sum / seen, 0.9f), least[k]);
                }
            }
        }

        /// <summary>The same ground as on the whale's back. Where that one turns into skin, this one turns into the stone below it.</summary>
        static Material Look(Material moss, Material stone)
        {
            var m = new Material(Bank.Shader("Stillwind/Landmarks/WhaleMoss")) { name = "turf of the floating island", hideFlags = HideFlags.DontSave };
            m.SetTexture("_BaseMap", moss.GetTexture("_BaseMap")); m.SetTexture("_NormalMap", moss.GetTexture("_NormalMap")); m.SetFloat("_TexGain", moss.GetFloat("_TexGain"));
            m.SetColor("_BareTint", moss.GetColor("_Tint")); m.SetFloat("_BareTiling", moss.GetFloat("_Tiling")); m.SetFloat("_BareStrength", moss.GetFloat("_TexStrength"));
            if (stone == null || !stone.HasTexture("_BaseMap")) return m;
            m.SetTexture("_SkinMap", stone.GetTexture("_BaseMap")); m.SetTexture("_SkinNormal", stone.GetTexture("_NormalMap")); m.SetColor("_SkinTint", stone.GetColor("_Tint"));
            m.SetFloat("_SkinGain", stone.GetFloat("_TexGain")); m.SetFloat("_SkinStrength", stone.GetFloat("_TexStrength")); m.SetFloat("_SkinTiling", stone.GetFloat("_Tiling"));
            m.SetFloat("_SkinBump", stone.GetFloat("_NormalStrength")); m.SetFloat("_SkinSmooth", stone.GetFloat("_Smooth"));
            return m;
        }

        Part Lay(Transform on, int who, Material look, float[] high, int[] owner, float[] back, float[] rock, float[] plate, float[] shore)
        {
            var p = new Part { Plate = on, Look = look };
            var index = new Dictionary<long, int>();
            var at = new List<Vector3>();
            var up = new List<Vector3>();
            var map = new List<Vector2>();
            var along = new List<Vector4>();
            var rest = new List<Vector4>();
            var haze = new List<Vector4>();
            var paint = new List<Color>();
            var inside = new List<float>();
            var faces = new List<int>();
            var free = new List<int>();
            var corner = new int[4];

            int Point(int k, int sod)
            {
                long key = (long)sod << 32 | (uint)k;
                if (index.TryGetValue(key, out int id)) return id;
                Vector3 s = Spot(k);
                s.y = high[k];
                float l = high[k - 1] > None ? high[k - 1] : s.y, r = high[k + 1] > None ? high[k + 1] : s.y, d = high[k - Wide] > None ? high[k - Wide] : s.y, u = high[k + Wide] > None ? high[k + Wide] : s.y;
                Vector3 n = new Vector3((l - r) / (2f * Step), 1f, (d - u) / (2f * Step)).normalized;
                float from = Mathf.Min(1.35f + (shore[k] - 1f) * 0.8f, 30f); // near the rim a stone looks through here and there
                index[key] = id = at.Count;
                at.Add(s); up.Add(n); map.Add(new Vector2(s.x, s.z)); along.Add(new Vector4(1f, 0f, 0f, 1f)); inside.Add(from);
                rest.Add(new Vector4(s.x, s.y, s.z, from)); haze.Add(SkyWhaleMeadow.Haze(s, from));
                paint.Add(new Color(Mathf.Clamp01(0.96f + 0.35f * (s.y - (l + r + d + u) * 0.25f)), Mathf.Repeat(sod * 0.6180f, 1f), 0f, 0f)); // the sods tell each other apart by the second number
                return id;
            }

            for (int z = 1; z < Long - 2; z++)
            for (int x = 1; x < Wide - 2; x++)
            {
                int a = z * Wide + x, b = a + Wide, c = b + 1, d = a + 1;
                if (owner[a] != who || high[a] <= None || high[b] <= None || high[c] <= None || high[d] <= None) continue;
                if (Under(a, high, back, plate) && Under(b, high, back, plate) && Under(c, high, back, plate) && Under(d, high, back, plate)) continue;
                Vector3 s = Spot(a);
                float bend = 3f * Mathf.PerlinNoise(s.x * 0.19f + 7f, s.z * 0.19f + 31f);
                int sod = 1 + Mathf.FloorToInt((s.x + bend + 40f) / 4.6f) * 41 + Mathf.FloorToInt((s.z - bend + 80f) / 4.6f);
                corner[0] = Point(a, sod); corner[1] = Point(b, sod); corner[2] = Point(c, sod); corner[3] = Point(d, sod);
                bool turn = Mathf.Abs(high[a] - high[c]) > Mathf.Abs(high[b] - high[d]);
                bool full = Buried(a, high, back, rock) && Buried(b, high, back, rock) && Buried(c, high, back, rock) && Buried(d, high, back, rock);
                for (int i = 0; i < 6; i++)
                {
                    int f = corner[(turn ? s_Other : s_Faces)[i]];
                    faces.Add(f);
                    if (!full) free.Add(f);
                }
            }
            if (faces.Count == 0) return p;

            var m = new Mesh { name = "Turf of the floating island", hideFlags = HideFlags.DontSave };
            m.SetVertices(at); m.SetNormals(up); m.SetTangents(along); m.SetColors(paint);
            m.SetUVs(0, map); m.SetUVs(1, rest); m.SetUVs(2, up); m.SetUVs(3, haze);
            m.SetTriangles(faces, 0);
            m.RecalculateBounds();
            var go = new GameObject("whale_moss"); // soft under the feet, like the back it lies on
            go.transform.SetPositionAndRotation(whale.position, whale.rotation);
            go.transform.SetParent(on, true);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            p.On = go.AddComponent<MeshRenderer>();
            p.On.sharedMaterial = look;
            p.On.shadowCastingMode = ShadowCastingMode.Off;
            p.On.lightProbeUsage = LightProbeUsage.Off;
            p.Solid = go.AddComponent<MeshCollider>();
            p.Solid.sharedMesh = m;
            p.Shape = m;
            p.Middle = m.bounds.center;
            p.Reach = new Vector2(m.bounds.extents.x, m.bounds.extents.z).magnitude * 0.7f;
            p.At = at.ToArray(); p.Inside = inside.ToArray(); p.Faces = free.ToArray();
            return p;
        }

        static readonly int[] s_Faces = { 0, 1, 2, 0, 2, 3 }, s_Other = { 0, 1, 3, 1, 2, 3 };
        // below the moss of the whale and not over a plate: nobody ever sees it
        static bool Under(int k, float[] high, float[] back, float[] plate) => plate[k] <= None && back[k] > None && high[k] < back[k] - 0.02f;
        static bool Buried(int k, float[] high, float[] back, float[] rock) => rock[k] > high[k] + 0.25f || back[k] > high[k] + 0.08f;

        // what stands on the plates: model, size, solid
        static readonly (string model, float size, bool solid)[] s_Things =
        {
            ("rock_b", 0.62f, true), ("fern_a", 1.1f, false), ("bush_round", 0.70f, false), ("mushroom_a", 1f, false), ("rock_e", 0.55f, true), ("bush_flower", 0.72f, false),
            ("fern_b", 1.1f, false), ("rock_a", 0.55f, true), ("bush_berry", 0.62f, false), ("mushroom_c", 1f, false), ("rock_f", 0.50f, true), ("bush_wide", 0.55f, false),
        };

        void Decorate(SkyWhaleBody body, float[] high, int[] owner, float[] back, float[] rock, float[] toPlate, float[] shore)
        {
            var dice = new System.Random(2027);
            var taken = new List<Vector3>();
            for (int tries = 0; tries < 900 && taken.Count < 26; tries++)
            {
                int x = 4 + dice.Next(Wide - 8), z = 4 + dice.Next(Long - 8), k = z * Wide + x;
                if (high[k] <= None || owner[k] < 0 || parts[owner[k]].On == null || toPlate[k] > 0.5f || shore[k] < 3.2f) continue;
                bool clear = true;
                for (int j = -2; j <= 2 && clear; j++)
                for (int i = -2; i <= 2 && clear; i++)
                {
                    int o = k + j * Wide + i;
                    clear = high[o] > None && Mathf.Abs(high[o] - high[k]) < 0.45f && !Buried(o, high, back, rock);
                }
                Vector3 at = Spot(k);
                at.y = high[k];
                foreach (var t in taken) if ((t - at).sqrMagnitude < 5.2f * 5.2f) clear = false;
                if (!clear) continue;
                var what = s_Things[taken.Count % s_Things.Length];
                taken.Add(at);
                var part = parts[owner[k]];
                var g = Bank.Spawn(what.model, whale.TransformPoint(at + Vector3.down * 0.06f), whale.rotation * Quaternion.Euler(0f, 360f * (float)dice.NextDouble(), 0f), part.Plate);
                if (g == null) continue;
                g.transform.localScale = Vector3.one * (what.size * Mathf.Lerp(0.85f, 1.2f, (float)dice.NextDouble()));
                body.Carry(g);
                Collider solid = null;
                if (what.solid)
                {
                    var f = g.GetComponentInChildren<MeshFilter>();
                    if (f != null && f.sharedMesh != null) { var c = f.gameObject.AddComponent<MeshCollider>(); c.sharedMesh = f.sharedMesh; solid = c; }
                }
                part.Things.Add(new Thing
                {
                    T = g.transform, Solid = solid, At = g.transform.localPosition, Turn = g.transform.localRotation, Waits = 0.5f * (float)dice.NextDouble(),
                    Spin = new Vector3(Mathf.Lerp(-70f, 70f, (float)dice.NextDouble()), Mathf.Lerp(-40f, 40f, (float)dice.NextDouble()), Mathf.Lerp(-70f, 70f, (float)dice.NextDouble())),
                });
                g.SetActive(false);
            }
        }

        /// <summary>Renderer and shell of the turf on this plate, or null.</summary>
        public (Renderer on, Collider solid) On(int plate) => parts[plate] != null ? (parts[plate].On, parts[plate].Solid) : (null, null);

        /// <summary>What it is painted with when it crumbles. The shader of the falling stones does not know the ground of the whale.</summary>
        public Material Crumbs(Material shown)
        {
            foreach (var p in parts) if (p != null && shown != null && shown == p.Look) return crumbs;
            return shown;
        }

        /// <summary>Everything back in its place, or gone.</summary>
        public void Set(bool on)
        {
            foreach (var p in parts)
            {
                if (p == null) continue;
                p.Left = on ? 1f : 0f;
                Brace(p, 0f);
                foreach (Thing it in p.Things)
                {
                    it.T.SetLocalPositionAndRotation(it.At, it.Turn);
                    if (on && it.Solid != null) it.Solid.enabled = true; // Break() lets everybody fall through
                }
                if (on) continue;
                p.Up = 0f;
                Show(p, false);
                p.Grass?.Dispose(); // the way back is a new journey, and there it grows again
                p.Grass = null;
                p.Grown = false;
                p.Next = 0;
            }
            if (!on) Overlooked = false;
        }

        static void Show(Part p, bool on)
        {
            if (p.Shown == on) return;
            p.Shown = on;
            foreach (var t in p.Things) if (t.T != null) t.T.gameObject.SetActive(on);
        }

        /// <summary>The last second before a plate breaks: its ground loses the colours of the meadow, so that nobody sees the moment when it changes over.</summary>
        public void Brace(int plate, float left)
        {
            if (parts[plate] != null) Brace(parts[plate], LandmarkMath.Smooth(Mathf.Clamp01(1f - left / 1.1f)));
        }

        static void Brace(Part p, float bare)
        {
            if (p.Look != null && p.Bare != bare) p.Look.SetFloat(Bare_, p.Bare = bare);
        }

        /// <summary>The plate breaks. t runs from 0 to 1 while it falls apart, seconds since it began.</summary>
        public void Break(int plate, float t, float seconds)
        {
            var p = parts[plate];
            if (p == null || t <= 0f) return;
            p.Left = Mathf.Clamp01(1f - seconds / 0.45f); // the grass goes down with the first crack
            Vector3 down = p.Plate.InverseTransformDirection(Vector3.down);
            for (int i = 0; i < p.Things.Count; i++)
            {
                Thing it = p.Things[i];
                float s = Mathf.Max(0f, seconds - it.Waits);
                it.T.SetLocalPositionAndRotation(it.At + down * (4.9f * s * s), it.Turn * Quaternion.Euler(it.Spin * s));
                if (it.Solid != null && it.Solid.enabled == s > 0f) it.Solid.enabled = s <= 0f;
            }
        }

        public void Tick(bool asleep, float dt)
        {
            Vector3 eye = SkySystem.View();
            float over = eye.y - whale.position.y;
            Overlooked = asleep && over > -7f;
            if (!asleep) return;
            double until = Time.realtimeSinceStartupAsDouble + Patience;
            for (int i = 0; i < parts.Length; i++)
            {
                Part p = parts[i];
                if (p == null || p.On == null) continue;
                Vector3 middle = whale.TransformPoint(p.Middle);
                float far = Mathf.Max(0f, Vector3.Distance(eye, middle) - p.Reach);
                if (!p.Grown && p.Left > 0f && over > -45f && far < Gone + 40f && Time.realtimeSinceStartupAsDouble < until) Sow(p, until);
                bool wanted = Overlooked && far < Gone + 10f;
                p.Up = Mathf.MoveTowards(p.Up, wanted ? 1f : 0f, dt * 1.5f);
                Show(p, p.Up > 0f);
                p.Grass?.Tick(middle, p.Grown && p.Up > 0f, Vector3.zero, LandmarkMath.Smooth(p.Up) * p.Left);
            }
        }

        // A little every frame, while the visitor is still on the way up.
        void Sow(Part p, double until)
        {
            p.Grass ??= new SkyWhaleMeadow(8800 + p.Faces.Length, 0.40f, 1.38f, Full, Gone, p.Reach);
            while (p.Next < p.Faces.Length)
            {
                for (int n = 0; n < 8 && p.Next < p.Faces.Length; n++, p.Next += 3)
                {
                    int a = p.Faces[p.Next], b = p.Faces[p.Next + 1], c = p.Faces[p.Next + 2];
                    p.Grass.Sow(p.Plate, p.At[a], p.At[b], p.At[c], new Vector3(p.Inside[a], p.Inside[b], p.Inside[c]));
                }
                if (Time.realtimeSinceStartupAsDouble > until) return;
            }
            p.Grass.Grow(whale);
            p.Grown = true;
        }

        public void Dispose()
        {
            foreach (var p in parts)
            {
                if (p == null) continue;
                p.Grass?.Dispose();
                if (p.Shape != null) Object.Destroy(p.Shape);
                if (p.Look != null) Object.Destroy(p.Look);
            }
            if (crumbs != null) Object.Destroy(crumbs);
        }
    }
}
