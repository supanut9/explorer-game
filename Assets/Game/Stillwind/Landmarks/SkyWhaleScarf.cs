using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>The scarf that Wren knits for the whale, once it has been tried on: a band around the neck that bends with the head and is firm enough
    /// to walk on, a knot on the side of the island, and two ends that fly along. It is measured on the whale itself, so it fits.</summary>
    internal sealed class SkyWhaleScarf
    {
        /// <summary>The flag of a journey in which the whale wears it.</summary>
        public const string Worn = "scarf_worn";

        // In metres, in the axes of the resting model. Neck: the middle of the band on the way from tail to snout.
        const float Neck = 17.9f, Wide = 5f, Thick = 0.60f, Stripe = 2.8f, KnotAt = 70f, FinAt = 106f, Segment = 0.72f, Hem = 0.26f;
        const int Fine = 4;       // columns in a stripe
        const int Tassels = 8;
        static readonly string[] s_Wool = { "cloth_plum", "cloth_mustard", "cloth_cream" };
        static readonly int[] s_Order = { 0, 1, 0, 2 };
        // across the band: where, and how far above the skin. The rims reach into it, so no gap shows.
        static readonly float[] s_Across = { -0.03f, 0f, 0.035f, 0.09f, 0.17f, 0.27f, 0.38f, 0.5f, 0.62f, 0.73f, 0.83f, 0.91f, 0.965f, 1f, 1.03f };

        /// <summary>The skin cut open across: a piece of the line, and between which corners of the model its two ends lie.</summary>
        struct Slit { public Vector2 P, Q; public int A, B, C; public float F, G; }

        /// <summary>How far out the skin reaches in every direction around one place of the neck, and which piece of the cut that is.</summary>
        sealed class Ring
        {
            public const int N = 1440;
            public readonly float[] Far = new float[N], T = new float[N];
            public readonly int[] Piece = new int[N];
            public List<Slit> Cut;

            static int Bin(float degrees) => (int)Mathf.Repeat(Mathf.Round(degrees * (N / 360f)), N);
            public float At(float degrees) => Far[Bin(degrees)];
            /// <summary>The highest skin between two directions, so that no fold sticks out between two stitches.</summary>
            public float Most(float from, float to)
            {
                float most = 0f;
                for (int i = Mathf.FloorToInt(from * (N / 360f)), last = Mathf.CeilToInt(to * (N / 360f)); i <= last; i++) most = Mathf.Max(most, Far[(i % N + N) % N]);
                return most;
            }
            public Slit Slit(float degrees, out float t) { int i = Bin(degrees); t = T[i]; return Cut[Piece[i]]; }
        }

        readonly SkyWhaleBody body;
        readonly Transform back;
        readonly List<Object> made = new List<Object>();
        readonly Material[] wool = new Material[s_Wool.Length];
        readonly End[] ends = new End[2];
        readonly float side; // 1: the island lies on its right
        Vector4[] rest;
        BoneWeight[] weights;
        int[] faces;
        float middle; // height of the middle of the neck
        float saved;
        int skipped;
        Vector3 knot;

        // How far out the flank reaches behind the knot, for the two ends that fly beside it.
        const int TableZ = 18, TableA = 25;
        const float FromZ = -14f, StepZ = 2f, FromA = 30f, StepA = 5f;
        readonly float[,] flank = new float[TableZ, TableA];

        /// <summary>The knot, in the world.</summary>
        public Vector3 At => back.TransformPoint(knot);

        public SkyWhaleScarf(SkyWhaleBody body, bool islandOnTheRight)
        {
            this.body = body;
            back = body.Back;
            side = islandOnTheRight ? 1f : -1f;
        }

        /// <summary>Knits it, a little in every picture, so that nothing stutters.</summary>
        public System.Collections.IEnumerator Make()
        {
            Longest = 0f;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            void Note() { Longest = Mathf.Max(Longest, (float)watch.Elapsed.TotalSeconds); watch.Restart(); }
            for (var knit = Knit(); knit.MoveNext();) { Note(); yield return null; watch.Restart(); }
            Note();
            yield return null;
            watch.Restart();
            Measure(); Note();
            yield return null;
            watch.Restart();
            Wind(); Note();
            yield return null;
            watch.Restart();
            for (int i = 0; i < 2; i++)
            {
                float angle = KnotAt + (i == 0 ? -5.5f : 6.5f);
                Vector3 from = Skin(angle, Neck - Wide * 0.5f - 0.1f, i == 0 ? 0.7f : 1.3f);
                ends[i] = new End(back, from, Out(angle), i == 0 ? 25 : 31, wool, i, made);
            }
            rest = null; weights = null; faces = null;
            Note();
            Done = true;
        }

        public bool Done { get; private set; }
        /// <summary>Seconds that the slowest step took.</summary>
        public static float Longest { get; private set; }

        public void Tick(Vector3 velocity, float dt)
        {
            if (dt <= 0f || back == null || !Done) return;
            // Far away every third picture is enough, and beyond the haze none.
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            float off = cam != null ? Vector3.Distance(cam.transform.position, back.position) : 0f;
            saved += dt;
            if (off > 900f || (off > 260f && ++skipped % 3 != 0)) { saved = Mathf.Min(saved, 0.1f); return; }
            dt = saved;
            saved = 0f;
            Vector3 down = back.InverseTransformDirection(Vector3.down), wind = back.InverseTransformDirection(-velocity);
            foreach (var e in ends) e.Step(this, down, wind, dt);
        }

        public void Dispose()
        {
            foreach (var o in made) if (o != null) Object.Destroy(o);
            made.Clear();
        }

        // ---------------------------------------------------------------- wool

        /// <summary>Stitches as large as a hand is long: two leaning loops, over and over.</summary>
        System.Collections.IEnumerator Knit()
        {
            const int n = 128;
            var h = new float[n * n];
            for (int v = 0; v < n; v++)
                for (int u = 0; u < n; u++)
                {
                    float x = (v + 0.5f) / n, y = (u + 0.5f) / n, best = 0f; // u runs along the scarf, as the knitting did
                    for (int s = -1; s <= 1; s += 2)
                        for (int k = -1; k <= 1; k++)
                        {
                            float px = x - 0.5f - s * 0.25f, py = y + k - 0.5f, a = s * 0.46f;
                            float qx = px * Mathf.Cos(a) - py * Mathf.Sin(a), qy = px * Mathf.Sin(a) + py * Mathf.Cos(a);
                            float loop = Mathf.Sqrt(Mathf.Max(0f, 1f - qx * qx / (0.20f * 0.20f) - qy * qy / (0.72f * 0.72f)));
                            // a few strands twisted into one thread, and the fibres that stand out from them
                            float twist = qy * 2.3f + s * Mathf.Asin(Mathf.Clamp(qx / 0.20f, -1f, 1f)) * 0.80f;
                            float strand = Mathf.Abs(Mathf.Sin(twist * Mathf.PI)), fibre = 0.5f * Mathf.Sin(twist * 17f + qy * 3f) + 0.5f * Mathf.Sin(twist * 29f - qy * 7f);
                            best = Mathf.Max(best, loop * (0.82f + 0.14f * Mathf.Sqrt(strand) + 0.04f * fibre));
                        }
                    h[v * n + u] = best;
                    if (u == n - 1 && v % 26 == 25) yield return null;
                }
            var paint = new Color32[n * n];
            var bump = new Color32[n * n];
            var dice = new System.Random(5);
            for (int v = 0; v < n; v++)
                for (int u = 0; u < n; u++)
                {
                    float c = h[v * n + u];
                    float du = h[v * n + (u + 1) % n] - h[v * n + (u + n - 1) % n], dv = h[(v + 1) % n * n + u] - h[(v + n - 1) % n * n + u];
                    Vector3 up = new Vector3(-du * 4.2f, -dv * 4.2f, 1f).normalized;
                    byte tone = (byte)(255f * Mathf.Clamp01(0.50f + 0.42f * c + 0.08f * (float)dice.NextDouble()));
                    paint[v * n + u] = new Color32(tone, tone, tone, (byte)(255f * c));
                    bump[v * n + u] = new Color32((byte)(127.5f + 127.5f * up.x), (byte)(127.5f + 127.5f * up.y), 70, (byte)(255f * Mathf.Lerp(0.42f, 1f, c)));
                }
            var colour = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { name = "Stitches", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var relief = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "Stitches, relief", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            colour.SetPixels32(paint); relief.SetPixels32(bump);
            colour.Apply(true, true); relief.Apply(true, true);
            Keep(colour); Keep(relief);
            for (int i = 0; i < wool.Length; i++)
            {
                var from = ThingShapes.Paint(s_Wool[i]);
                var m = Keep(new Material(from) { name = s_Wool[i] + " of the whale" });
                m.SetTexture("_BaseMap", colour); m.SetTexture("_NormalMap", relief);
                m.SetFloat("_Tiling", 1f / 0.40f); m.SetFloat("_TexGain", 1.12f); m.SetFloat("_TexStrength", 1f); m.SetFloat("_NormalStrength", 1f); m.SetFloat("_Through", 0.04f);
                m.SetFloat("_SwaySize", 0f); m.SetFloat("_Frost", 0f); m.SetFloat("_Moss", 0f); m.SetFloat("_Vary", 0.35f); m.SetFloat("_Smooth", 0.08f);
                m.SetFloat("_Cull", (float)CullMode.Back);
                wool[i] = m;
            }
        }

        T Keep<T>(T o) where T : Object { o.hideFlags = HideFlags.DontSave; made.Add(o); return o; }

        // ---------------------------------------------------------------- measuring

        void Measure()
        {
            var mesh = body.Skin.sharedMesh;
            var list = new List<Vector4>();
            mesh.GetUVs(1, list); // the resting place of every point, in the axes of the model
            rest = list.ToArray();
            weights = mesh.boneWeights;
            var bones = body.Skin.bones;
            var arm = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++) arm[i] = bones[i] != null && bones[i].name.StartsWith("fin_");
            var near = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    float a = rest[t[i]].z, b = rest[t[i + 1]].z, c = rest[t[i + 2]].z;
                    if (Mathf.Max(a, Mathf.Max(b, c)) < FromZ - 1f || Mathf.Min(a, Mathf.Min(b, c)) > Neck + Wide) continue;
                    if (arm[weights[t[i]].boneIndex0]) continue; // the ends fly above the fins
                    near.Add(t[i]); near.Add(t[i + 1]); near.Add(t[i + 2]);
                }
            }
            faces = near.ToArray();
            float low = 99f, high = -99f;
            foreach (var s in Cut(Neck)) { low = Mathf.Min(low, Mathf.Min(s.P.y, s.Q.y)); high = Mathf.Max(high, Mathf.Max(s.P.y, s.Q.y)); }
            middle = (low + high) * 0.5f;
            for (int z = 0; z < TableZ; z++)
            {
                var ring = Sweep(FromZ + StepZ * z);
                for (int a = 0; a < TableA; a++) flank[z, a] = ring.At(FromA + StepA * a);
            }
        }

        List<Slit> Cut(float z)
        {
            var cut = new List<Slit>(256);
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                bool x = rest[a].z > z, y = rest[b].z > z, w = rest[c].z > z;
                if (x == y && y == w) continue;
                if (y != x && y != w) { int k = a; a = b; b = c; c = k; }
                else if (w != x && w != y) { int k = a; a = c; c = b; b = k; }
                // now a is alone on its side
                float f = (z - rest[a].z) / (rest[b].z - rest[a].z), g = (z - rest[a].z) / (rest[c].z - rest[a].z);
                cut.Add(new Slit { A = a, B = b, C = c, F = f, G = g, P = Vector2.Lerp(rest[a], rest[b], f), Q = Vector2.Lerp(rest[a], rest[c], g) });
            }
            return cut;
        }

        /// <summary>From the middle of the neck outward. Degrees from the top, to the side of the knot.</summary>
        Vector2 Way(float degrees) => new Vector2(side * Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));
        Vector3 Out(float degrees) => Way(degrees);

        /// <summary>One turn around the neck at this place.</summary>
        Ring Sweep(float z)
        {
            var ring = new Ring { Cut = Cut(z) };
            const float fine = 360f / Ring.N;
            for (int k = 0; k < ring.Cut.Count; k++)
            {
                Slit s = ring.Cut[k];
                Vector2 p = new Vector2(s.P.x, s.P.y - middle), q = new Vector2(s.Q.x, s.Q.y - middle), e = q - p;
                float from = Mathf.Atan2(p.x * side, p.y) * Mathf.Rad2Deg, to = from + Mathf.DeltaAngle(from, Mathf.Atan2(q.x * side, q.y) * Mathf.Rad2Deg);
                for (int i = Mathf.CeilToInt(Mathf.Min(from, to) / fine), last = Mathf.FloorToInt(Mathf.Max(from, to) / fine); i <= last; i++)
                {
                    Vector2 way = Way(i * fine);
                    float d = e.x * way.y - e.y * way.x;
                    if (Mathf.Abs(d) < 1e-6f) continue;
                    float t = Mathf.Clamp01(-(p.x * way.y - p.y * way.x) / d), r = Vector2.Dot(p + e * t, way);
                    int bin = (i % Ring.N + Ring.N) % Ring.N;
                    if (r > ring.Far[bin]) { ring.Far[bin] = r; ring.T[bin] = t; ring.Piece[bin] = k; }
                }
            }
            return ring;
        }

        /// <summary>How far out the flank reaches here. Beyond the measured part it says nothing.</summary>
        float Flank(Vector3 p, out Vector2 way)
        {
            way = new Vector2(p.x, p.y - middle);
            float r = way.magnitude;
            way = r > 0.01f ? way / r : Vector2.up;
            float a = (Mathf.Atan2(way.x * side, way.y) * Mathf.Rad2Deg - FromA) / StepA, z = (p.z - FromZ) / StepZ;
            if (a < 0f || a >= TableA - 1 || z < 0f || z >= TableZ - 1) return 0f;
            int i = (int)z, k = (int)a;
            return Mathf.Lerp(Mathf.Lerp(flank[i, k], flank[i, k + 1], a - k), Mathf.Lerp(flank[i + 1, k], flank[i + 1, k + 1], a - k), z - i);
        }

        Vector3 Skin(float degrees, float z, float above)
        {
            Vector2 way = Way(degrees);
            Vector2 p = new Vector2(0f, middle) + way * (Sweep(z).At(degrees) + above);
            return new Vector3(p.x, p.y, z);
        }

        // ---------------------------------------------------------------- the band and its knot

        void Wind()
        {
            int rows = s_Across.Length;
            // once round, to know how long it is and where a stripe ends
            var centre = Sweep(Neck);
            const int turn = 720;
            var length = new float[turn + 1];
            Vector2 last = Vector2.zero;
            for (int i = 0; i <= turn; i++)
            {
                Vector2 p = Way(KnotAt + 360f * i / turn) * centre.At(KnotAt + 360f * i / turn);
                if (i > 0) length[i] = length[i - 1] + (p - last).magnitude;
                last = p;
            }
            int stripes = Mathf.Max(4, Mathf.RoundToInt(length[turn] / Stripe / s_Order.Length) * s_Order.Length), columns = stripes * Fine;
            var angle = new float[columns + 1];
            for (int i = 0, k = 0; i <= columns; i++)
            {
                float want = length[turn] * i / columns;
                while (k < turn - 1 && length[k + 1] < want) k++;
                angle[i] = KnotAt + 360f * (k + Mathf.InverseLerp(length[k], length[k + 1], want)) / turn;
            }

            var far = new float[rows, columns + 1];
            var skin = new float[rows, columns + 1];
            var held = new BoneWeight[rows, columns + 1];
            const float grain = 0.5f;
            var rings = new Ring[Mathf.CeilToInt(Wide / grain) + 2];
            for (int i = 0; i < rings.Length; i++) rings[i] = Sweep(Neck - Wide * 0.5f + grain * i);
            for (int r = 0; r < rows; r++)
                for (int i = 0; i <= columns; i++)
                {
                    float z = (Along(r, angle[i]) - (Neck - Wide * 0.5f)) / grain;
                    int k = Mathf.Clamp((int)z, 0, rings.Length - 2);
                    float before = angle[i] - (i > 0 ? angle[i] - angle[i - 1] : angle[1] - angle[0]) * 0.6f, after = angle[i] + (i < columns ? angle[i + 1] - angle[i] : angle[1] - angle[0]) * 0.6f;
                    skin[r, i] = Mathf.Lerp(rings[k].At(angle[i]), rings[k + 1].At(angle[i]), z - k);
                    far[r, i] = Mathf.Lerp(rings[k].Most(before, after), rings[k + 1].Most(before, after), z - k);
                    Slit at = rings[z - k > 0.5f ? k + 1 : k].Slit(angle[i], out float t);
                    held[r, i] = Held(at, t);
                }
            // Wool that is pulled tight goes straight across dents and folds. Only its turned-in rims stay down in them.
            for (int pass = 0; pass < 12; pass++)
                for (int r = 0; r < rows; r++)
                    for (int i = 0; i < columns; i++)
                        far[r, i] = Mathf.Max(far[r, i], 0.5f * (far[r, (i + columns - 1) % columns] + far[r, (i + 1) % columns]) - 0.004f);
            for (int r = 0; r < rows; r++) far[r, columns] = far[r, 0];

            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var tone = new List<Color32>();
            var carry = new List<BoneWeight>();
            var colours = new List<int>[s_Wool.Length];
            for (int i = 0; i < colours.Length; i++) colours[i] = new List<int>();
            var top = new List<int>();
            Vector3 Place(int r, int i, out float round, out float fold)
            {
                float u = s_Across[r];
                round = 1f - Mathf.Pow(Mathf.Abs(2f * Mathf.Clamp01(u) - 1f), 5f);
                fold = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * (2.5f * u + 0.10f * Mathf.Sin(3f * angle[i] * Mathf.Deg2Rad)));
                float out_ = u < 0f || u > 1f ? skin[r, i] - 0.35f : far[r, i] + 0.12f + (Thick - 0.12f) * round * (0.80f + 0.20f * fold);
                Vector2 p = new Vector2(0f, middle) + Way(angle[i]) * out_;
                return new Vector3(p.x, p.y, Along(r, angle[i]) + (u < 0f || u > 1f ? (u - Mathf.Clamp01(u)) * Wide : 0f));
            }
            // The stitches follow the surface, down the steep rims as well.
            var run = new float[rows];
            for (int r = 1; r < rows; r++)
            {
                float sum = 0f; int n = 0;
                for (int i = 0; i < columns; i += 5, n++) sum += Vector3.Distance(Place(r, i, out _, out _), Place(r - 1, i, out _, out _));
                run[r] = run[r - 1] + sum / n;
            }
            for (int i = 0; i <= columns; i++)
                for (int r = 0; r < rows; r++)
                {
                    float u = s_Across[r];
                    points.Add(Place(r, i, out float round, out float fold));
                    uv.Add(new Vector2(length[turn] * i / columns, run[r]));
                    float shade = u < 0f || u > 1f ? 0.35f : Mathf.Lerp(0.55f, 1f, round) * Mathf.Lerp(0.86f, 1f, fold);
                    tone.Add(new Color32((byte)(255f * shade), (byte)(90 + 47 * (i / Fine % 3)), (byte)(fold > 0.9f ? 90 : 20), 0));
                    carry.Add(held[r, i]);
                    if (i == columns || r == rows - 1) continue;
                    int k = i * rows + r;
                    var into = colours[s_Order[i / Fine % s_Order.Length]];
                    Quad(into, k, k + rows, k + rows + 1, k + 1, side > 0f);
                    float up = Mathf.Cos(angle[i] * Mathf.Deg2Rad);
                    if (up > 0.42f && r > 0 && r < rows - 2) Quad(top, k, k + rows, k + rows + 1, k + 1, side > 0f);
                }

            // the knot: the band once more, crosswise over itself
            const int along = 13, across = 9;
            Vector3 up_ = Out(KnotAt), at0 = Skin(KnotAt, Neck, Thick * 0.45f);
            Quaternion askew = Quaternion.AngleAxis(side * 11f, up_);
            Vector3 about = askew * Vector3.Cross(Vector3.forward, up_).normalized, on = askew * Vector3.forward;
            knot = at0 + up_ * 1.2f;
            BoneWeight fast = Held(centre.Slit(KnotAt, out float where), where);
            int begin = points.Count;
            for (int i = 0; i < along; i++)
                for (int k = 0; k < across; k++)
                {
                    float u = i / (along - 1f), v = k / (across - 1f), over = 1f - Mathf.Pow(Mathf.Abs(2f * u - 1f), 3.4f), wide = 1f - Mathf.Pow(Mathf.Abs(2f * v - 1f), 3f);
                    float crease = 0.10f * Mathf.Cos(v * Mathf.PI * 5f + 0.7f * Mathf.Sin(u * 5f));
                    Vector3 p = at0 + on * ((u - 0.5f) * (Wide + 1.5f)) + about * ((v - 0.5f) * 4.7f * (1f - 0.24f * Mathf.Sin(u * Mathf.PI)))
                        + up_ * (-0.5f + 2.45f * over * (0.40f + 0.60f * wide) + crease * over);
                    points.Add(p);
                    uv.Add(new Vector2(u * (Wide + 3.6f), v * 4.7f));
                    tone.Add(new Color32((byte)(255f * Mathf.Lerp(0.5f, 1f, over * wide)), 128, (byte)(crease > 0.05f ? 80 : 20), 0));
                    carry.Add(fast);
                    if (i == along - 1 || k == across - 1) continue;
                    int q = begin + i * across + k;
                    Quad(colours[s_Order[(i / 3 + 1) % s_Order.Length]], q, q + across, q + across + 1, q + 1, side > 0f);
                }

            // The skin was measured in the axes of the model. Its own mesh may lie turned in there.
            var whale = body.Skin;
            Matrix4x4 into_ = (body.Root.worldToLocalMatrix * whale.transform.localToWorldMatrix).inverse;
            var own = new List<Vector3>(points.Count);
            foreach (var p in points) own.Add(into_.MultiplyPoint3x4(p));
            var mesh = Keep(new Mesh { name = "Scarf of the whale" });
            mesh.SetVertices(own); mesh.SetUVs(0, uv); mesh.SetColors(tone);
            mesh.subMeshCount = wool.Length;
            for (int i = 0; i < wool.Length; i++) mesh.SetTriangles(colours[i], i);
            mesh.boneWeights = carry.ToArray();
            mesh.bindposes = whale.sharedMesh.bindposes;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            var go = Keep(new GameObject("Scarf"));
            go.transform.SetParent(whale.transform.parent, false);
            go.transform.localPosition = whale.transform.localPosition; go.transform.localRotation = whale.transform.localRotation; go.transform.localScale = whale.transform.localScale;
            var band = go.AddComponent<SkinnedMeshRenderer>();
            band.sharedMesh = mesh;
            band.bones = whale.bones;
            band.rootBone = whale.rootBone;
            band.localBounds = whale.localBounds;
            band.sharedMaterials = wool;
            band.updateWhenOffscreen = false;
            band.shadowCastingMode = ShadowCastingMode.Off; // it lies close on the skin
            band.lightProbeUsage = LightProbeUsage.Off;

            // Firm where one can walk, for the bones that carry the back there.
            foreach (var (holder, id) in body.Carriers())
            {
                var mine = new List<int>();
                for (int i = 0; i < top.Count; i += 3)
                    if (Share(carry[top[i]], id) >= 0.3f || Share(carry[top[i + 1]], id) >= 0.3f || Share(carry[top[i + 2]], id) >= 0.3f) { mine.Add(top[i]); mine.Add(top[i + 1]); mine.Add(top[i + 2]); }
                if (mine.Count == 0) continue;
                var firm = Keep(new Mesh { name = "Top of the scarf" });
                firm.SetVertices(points);
                firm.SetTriangles(mine, 0);
                var hold = Keep(new GameObject("whale_moss")); // the name tells the footsteps that it is soft
                hold.transform.SetParent(holder, false);
                var shell = hold.AddComponent<MeshCollider>();
                shell.sharedMesh = firm;
                body.Wear(shell);
            }
        }

        /// <summary>How far forward this row runs. Behind, the fins push it together.</summary>
        static float Along(int row, float degrees)
        {
            float push = 2.0f * Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(0f, degrees)) - FinAt) / 34f), u = Mathf.Clamp01(s_Across[row]);
            return Neck - Wide * 0.5f + push + u * (Wide - push);
        }

        static void Quad(List<int> into, int a, int b, int c, int d, bool turned)
        {
            if (turned) { into.Add(a); into.Add(c); into.Add(b); into.Add(a); into.Add(d); into.Add(c); }
            else { into.Add(a); into.Add(b); into.Add(c); into.Add(a); into.Add(c); into.Add(d); }
        }

        static float Share(in BoneWeight w, int id) =>
            (w.boneIndex0 == id ? w.weight0 : 0f) + (w.boneIndex1 == id ? w.weight1 : 0f) + (w.boneIndex2 == id ? w.weight2 : 0f) + (w.boneIndex3 == id ? w.weight3 : 0f);

        readonly float[] share = new float[32];
        /// <summary>The wool is held by the bones that hold the skin below it.</summary>
        BoneWeight Held(in Slit s, float t)
        {
            System.Array.Clear(share, 0, share.Length);
            void Add(in BoneWeight w, float much)
            {
                share[w.boneIndex0] += w.weight0 * much; share[w.boneIndex1] += w.weight1 * much; share[w.boneIndex2] += w.weight2 * much; share[w.boneIndex3] += w.weight3 * much;
            }
            Add(weights[s.A], (1f - t) * (1f - s.F) + t * (1f - s.G));
            Add(weights[s.B], (1f - t) * s.F);
            Add(weights[s.C], t * s.G);
            int a = 0, b = 0;
            for (int i = 0; i < share.Length; i++) if (share[i] > share[a]) a = i;
            b = a == 0 ? 1 : 0;
            for (int i = 0; i < share.Length; i++) if (i != a && share[i] > share[b]) b = i;
            float all = Mathf.Max(share[a] + share[b], 1e-4f);
            return new BoneWeight { boneIndex0 = a, weight0 = share[a] / all, boneIndex1 = b, weight1 = share[b] / all };
        }

        // ---------------------------------------------------------------- the two ends

        /// <summary>A long strip of wool on a string of points. Everything in the axes of the back.</summary>
        sealed class End
        {
            const int Round = 6; // corners of its section
            readonly Vector3[] at, was, points, normals;
            readonly Vector4[] tangents;
            readonly Vector3 outward;
            readonly Mesh mesh;
            readonly float phase, weight, clear;
            readonly int n, which;
            float time;
            bool begun;

            public End(Transform back, Vector3 from, Vector3 outward, int n, Material[] wool, int which, List<Object> made)
            {
                this.n = n;
                this.outward = outward;
                this.which = which;
                phase = which * 2.1f;
                weight = which == 0 ? 2.4f : 4.3f;
                clear = which == 0 ? 0.55f : 1.5f; // so that they do not run through each other
                at = new Vector3[n]; was = new Vector3[n];
                for (int i = 0; i < n; i++) at[i] = was[i] = from + new Vector3(0f, -0.10f * i, -Segment * i) + outward * (0.10f * i);
                points = new Vector3[n * Round + Tassels * 4]; normals = new Vector3[points.Length]; tangents = new Vector4[points.Length];
                var uv = new Vector2[points.Length];
                var tone = new Color32[points.Length];
                var colours = new List<int>[wool.Length];
                for (int i = 0; i < colours.Length; i++) colours[i] = new List<int>();
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < Round; k++)
                    {
                        int p = i * Round + k;
                        uv[p] = new Vector2(i * Segment, (k < 3 ? k : 5 - k) * 1.8f);
                        tone[p] = new Color32((byte)(k == 1 || k == 4 ? 255 : 225), (byte)(90 + 47 * (i / 4 % 3)), 25, 0);
                        if (i == n - 1) continue;
                        Quad(colours[s_Order[(i / 4 + 1 + which) % s_Order.Length]], p, i * Round + (k + 1) % Round, (i + 1) * Round + (k + 1) % Round, p + Round, false);
                    }
                for (int k = 0; k < Tassels; k++)
                {
                    int p = n * Round + k * 4;
                    for (int j = 0; j < 4; j++) { uv[p + j] = new Vector2(j == 3 ? 1.6f : 0f, 0.2f * j); tone[p + j] = new Color32((byte)(j == 3 ? 255 : 190), (byte)(100 + 20 * (k % 4)), 40, 0); }
                    for (int j = 0; j < 3; j++) { colours[2].Add(p + j); colours[2].Add(p + (j + 1) % 3); colours[2].Add(p + 3); }
                }
                mesh = new Mesh { name = "End of the scarf", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                mesh.vertices = points; mesh.uv = uv; mesh.colors32 = tone;
                mesh.subMeshCount = wool.Length;
                for (int i = 0; i < wool.Length; i++) mesh.SetTriangles(colours[i], i, false);
                mesh.bounds = new Bounds(from + Vector3.back * 6f, Vector3.one * (n * Segment * 2f + 8f)); // wherever it flies
                made.Add(mesh);
                var go = new GameObject("Scarf, " + (which == 0 ? "one end" : "the other end")) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(back, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = wool;
                r.lightProbeUsage = LightProbeUsage.Off;
                made.Add(go);
            }

            public void Step(SkyWhaleScarf scarf, Vector3 down, Vector3 wind, float dt)
            {
                dt = Mathf.Min(dt, 0.1f);
                if (!begun) { begun = true; for (int i = 0; i < 90; i++) Move(scarf, down, wind, 1f / 30f); } // as if it had flown for a while
                int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 60f), 1, 6);
                for (int i = 0; i < steps; i++) Move(scarf, down, wind, dt / steps);
                Draw(scarf);
            }

            void Move(SkyWhaleScarf scarf, Vector3 down, Vector3 wind, float h)
            {
                time += h;
                float speed = Mathf.Clamp(wind.magnitude, 1.5f, 24f);
                for (int i = 2; i < n; i++)
                {
                    float s = i * Segment, free = Mathf.Clamp01(s / 7f);
                    Vector3 v = (at[i] - was[i]) / h;
                    float wave = Mathf.Sin(s * 0.47f - time * 3.1f + phase) + 0.5f * Mathf.Sin(s * 0.83f - time * 4.7f + phase * 2f);
                    float lift = Mathf.Sin(s * 0.36f - time * 2.2f + phase * 3f);
                    // heavy for wool and slow for its size: that is what makes it look so large
                    Vector3 push = down * weight + (wind - v) * 0.52f + outward * (wave * free * 0.31f * speed) - down * (lift * free * 0.13f * speed);
                    Vector3 next = at[i] + (at[i] - was[i]) * 0.998f + push * (h * h);
                    was[i] = at[i];
                    at[i] = next;
                }
                for (int pass = 0; pass < 10; pass++)
                {
                    for (int i = 2; i < n; i++)
                    {
                        Vector3 d = at[i] - at[i - 1];
                        float off = 1f - Segment / Mathf.Max(d.magnitude, 1e-4f);
                        if (i == 2) at[i] -= d * off;
                        else { at[i] -= d * (0.5f * off); at[i - 1] += d * (0.5f * off); }
                    }
                    if (pass % 3 != 0) continue;
                    for (int i = 2; i < n; i++)
                    {
                        float skin = scarf.Flank(at[i], out Vector2 way), r = new Vector2(at[i].x, at[i].y - scarf.middle).magnitude, want = skin + clear;
                        if (skin > 0f && r < want) at[i] += (Vector3)(way * (want - r));
                    }
                }
            }

            void Draw(SkyWhaleScarf scarf)
            {
                Vector3 across = Vector3.zero, face = outward, along = Vector3.back;
                for (int i = 0; i < n; i++)
                {
                    along = (at[Mathf.Min(i + 1, n - 1)] - at[Mathf.Max(i - 1, 0)]).normalized;
                    Vector2 way = new Vector2(at[i].x, at[i].y - scarf.middle).normalized;
                    float twist = 0.55f * Mathf.Clamp01(i / 9f) * Mathf.Sin(i * 0.31f - time * 1.3f + phase);
                    face = Vector3.ProjectOnPlane(way, along).normalized;
                    face = Quaternion.AngleAxis(twist * Mathf.Rad2Deg, along) * face;
                    across = Vector3.Cross(along, face);
                    float half = i == 0 ? 1.1f : 1.8f, cup = 0.13f * Mathf.Sin(i * 0.9f + phase); // a little hollow, now this way, now that way
                    int p = i * Round;
                    Put(p, at[i] - across * half + face * cup, (face - across).normalized, along);
                    Put(p + 1, at[i] + face * (Hem * 0.5f), face, along);
                    Put(p + 2, at[i] + across * half + face * cup, (face + across).normalized, along);
                    Put(p + 3, at[i] + across * half + face * (cup - Hem), (across - face).normalized, along);
                    Put(p + 4, at[i] - face * (Hem * 0.5f), -face, along);
                    Put(p + 5, at[i] - across * half + face * (cup - Hem), (-across - face).normalized, along);
                }
                for (int k = 0; k < Tassels; k++)
                {
                    float x = Mathf.Lerp(-1.65f, 1.65f, k / (Tassels - 1f)), swing = Mathf.Sin(time * 3.6f + k * 0.9f + phase);
                    Vector3 root = at[n - 1] + across * x - along * 0.12f, tip = root + (along * 1.55f + face * (0.28f * swing) + across * (0.12f * swing)).normalized * 1.6f;
                    int p = n * Round + k * 4;
                    for (int j = 0; j < 3; j++)
                    {
                        float a = j * 2f * Mathf.PI / 3f;
                        Vector3 o = across * Mathf.Cos(a) - face * Mathf.Sin(a);
                        Put(p + j, root + o * 0.17f, o, along);
                    }
                    Put(p + 3, tip, face, along);
                }
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetTangents(tangents);
            }

            void Put(int i, Vector3 p, Vector3 normal, Vector3 along)
            {
                points[i] = p; normals[i] = normal;
                tangents[i] = new Vector4(along.x, along.y, along.z, 1f);
            }
        }
    }
}
