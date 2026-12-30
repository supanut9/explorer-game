using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Small meshes made on the spot: stones, snowballs, flame cards, and a stand-in for any model that is missing.
    /// Vertex colours follow the model toolkit: R shade, G tint, B worn edge, A sway (0 here, so nothing wobbles).</summary>
    public static class ThingShapes
    {
        public enum CardKind { Glow, Flame, Moths, Eyepiece }

        static readonly Dictionary<int, Mesh> s_Meshes = new Dictionary<int, Mesh>();
        static readonly Dictionary<string, (Mesh still, Mesh moving)> s_Halves = new Dictionary<string, (Mesh still, Mesh moving)>();
        static readonly Dictionary<string, Material> s_Spare = new Dictionary<string, Material>();
        static readonly Dictionary<string, bool> s_Known = new Dictionary<string, bool>();
        static readonly Material[] s_Cards = new Material[4];
        static readonly int Tint_ = Shader.PropertyToID("_Tint"), Kind_ = Shader.PropertyToID("_Kind"), Main_ = Shader.PropertyToID("_MainTex"),
            Has_ = Shader.PropertyToID("_HasAtlas"), Colour_ = Shader.PropertyToID("_Colour"), Cover_ = Shader.PropertyToID("_Cover");

        /// <summary>The painted material for a slot name such as "stone" or "snow", or a plain one in about the right colour.</summary>
        public static Material Paint(string slot)
        {
            var m = Bank.Material(slot);
            if (m != null) return m;
            if (s_Spare.TryGetValue(slot, out m) && m != null) return m;
            var shader = Bank.Shader("Stillwind/Prop");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            m = new Material(shader) { name = slot + " (spare)" };
            Color c = slot switch
            {
                "snow" => new Color(0.95f, 0.97f, 0.99f), "stone" => new Color(0.66f, 0.64f, 0.61f), "stone_dark" => new Color(0.44f, 0.45f, 0.48f),
                "rope" => new Color(0.79f, 0.68f, 0.49f), "fruit_red" => new Color(0.85f, 0.26f, 0.23f), "wood" => new Color(0.69f, 0.48f, 0.29f),
                "metal_brass" => new Color(0.85f, 0.64f, 0.25f), "cloth_coral" => new Color(0.91f, 0.41f, 0.29f), "shell" => new Color(0.95f, 0.82f, 0.76f),
                "crystal" => new Color(0.56f, 0.85f, 0.94f), "rune_glow" => new Color(0.56f, 0.94f, 0.88f), "crust" => new Color(0.66f, 0.38f, 0.16f), "crumb" => new Color(0.96f, 0.83f, 0.58f), _ => new Color(0.8f, 0.76f, 0.7f),
            };
            if (m.HasProperty(Tint_)) m.SetColor(Tint_, c); else m.color = c;
            return s_Spare[slot] = m;
        }

        /// <summary>Material for the camera-facing cards of fires, lamps, moths and the telescope. Null when the shader is missing.</summary>
        public static Material Card(CardKind kind)
        {
            ref Material m = ref s_Cards[(int)kind];
            if (m != null) return m;
            var shader = Bank.Shader("Stillwind/Card");
            if (shader == null) shader = Resources.Load<Shader>("StillwindCard");
            if (shader == null) return null;
            m = new Material(shader) { name = "Card " + kind };
            m.SetFloat(Kind_, (int)kind);
            if (kind == CardKind.Flame)
            {
                var atlas = Bank.Texture("flame_atlas");
                if (atlas != null) m.SetTexture(Main_, atlas);
                m.SetFloat(Has_, atlas != null ? 1f : 0f);
                m.SetColor(Colour_, new Color(1.9f, 1.25f, 0.72f, 1f));
                m.SetFloat(Cover_, 0.45f);
            }
            else if (kind == CardKind.Glow) { m.SetColor(Colour_, new Color(0.62f, 0.36f, 0.14f, 1f)); m.SetFloat(Cover_, 0f); }
            else if (kind == CardKind.Eyepiece) m.renderQueue = 4900; // petals and flakes fly in front of the telescope, not in its tube
            else if (kind == CardKind.Moths) { m.SetColor(Colour_, new Color(1.1f, 0.95f, 0.72f, 1f)); m.SetFloat(Cover_, 0.9f); }
            return m;
        }

        /// <summary>A round, slightly lumpy thing with a radius of 1: snowballs, apples, loaves, flat stones.</summary>
        public static Mesh Lump(float rough, int seed, int around = 20)
        {
            int key = 1000 + seed * 4096 + around * 64 + Mathf.RoundToInt(rough * 40f);
            if (s_Meshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            int up = around / 2;
            var v = new List<Vector3> { Vector3.down };
            for (int j = 1; j < up; j++)
            for (int i = 0; i < around; i++)
            {
                float a = i * Mathf.PI * 2f / around, b = j * Mathf.PI / up;
                v.Add(new Vector3(Mathf.Sin(b) * Mathf.Cos(a), -Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)));
            }
            v.Add(Vector3.up);
            int top = v.Count - 1;
            var t = new List<int>(around * up * 6);
            for (int i = 0; i < around; i++)
            {
                int k = (i + 1) % around;
                t.Add(0); t.Add(1 + i); t.Add(1 + k);
                for (int j = 0; j < up - 2; j++)
                {
                    int a = 1 + j * around + i, b = 1 + j * around + k, c = a + around, d = b + around;
                    t.Add(a); t.Add(c); t.Add(b);
                    t.Add(b); t.Add(c); t.Add(d);
                }
                t.Add(top); t.Add(top - around + k); t.Add(top - around + i);
            }
            var uv = new List<Vector2>(v.Count);
            var colour = new List<Color>(v.Count);
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                float n = Mathf.Sin(p.x * 3.1f + seed) * Mathf.Sin(p.y * 2.7f + seed * 1.7f) + Mathf.Sin(p.z * 3.7f - seed * 0.6f) * Mathf.Sin(p.x * 5.3f + p.y * 4.1f) * 0.6f;
                v[i] = p * (1f + n * rough);
                uv.Add(new Vector2(p.x * 0.5f + p.z * 0.25f, p.y * 0.5f - p.z * 0.25f));
                colour.Add(new Color(1f, 0.5f, Mathf.Clamp01(n * 0.4f), 0f));
            }
            mesh = new Mesh { name = "Lump " + key };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colour);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return s_Meshes[key] = mesh;
        }

        /// <summary>An upright drum with 14 sides, only for collisions: physics needs a mesh it can still read.</summary>
        public static Mesh Drum(float radius, float height, Vector3 middle)
        {
            int key = -1 - Mathf.RoundToInt(radius * 200f) - Mathf.RoundToInt(height * 200f) * 1000 - Mathf.RoundToInt((middle.y + 1f) * 50f) * 1000000;
            if (s_Meshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            const int n = 14;
            var v = new Vector3[n * 2];
            var t = new int[n * 6 + (n - 2) * 6];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector3 p = middle + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                v[i] = p + Vector3.down * (height * 0.5f);
                v[i + n] = p + Vector3.up * (height * 0.5f);
                int j = (i + 1) % n;
                t[k++] = i; t[k++] = i + n; t[k++] = j;
                t[k++] = j; t[k++] = i + n; t[k++] = j + n;
                if (i < 2) continue;
                t[k++] = 0; t[k++] = i - 1; t[k++] = i;
                t[k++] = n; t[k++] = n + i; t[k++] = n + i - 1;
            }
            mesh = new Mesh { name = "Drum", vertices = v, triangles = t };
            mesh.RecalculateBounds();
            return s_Meshes[key] = mesh;
        }

        /// <summary>A round fence without a lid, only for collisions. It stops whoever comes from outside, lets out whoever is inside,
        /// and what is thrown over it lands where it should.</summary>
        public static Mesh Fence(float radius, float height)
        {
            int key = -900000000 - Mathf.RoundToInt(radius * 200f) - Mathf.RoundToInt(height * 200f) * 1000;
            if (s_Meshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            const int n = 14;
            var v = new Vector3[n * 2];
            var t = new int[n * 6];
            for (int i = 0, k = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                v[i] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                v[i + n] = v[i] + Vector3.up * height;
                int j = (i + 1) % n;
                t[k++] = i; t[k++] = i + n; t[k++] = j;
                t[k++] = j; t[k++] = i + n; t[k++] = j + n;
            }
            mesh = new Mesh { name = "Fence", vertices = v, triangles = t };
            mesh.RecalculateBounds();
            return s_Meshes[key] = mesh;
        }

        /// <summary>A few cards in one mesh. The shader turns them to the camera; TEXCOORD1 holds phase, size, side and rise of each.</summary>
        public static Mesh Cards(int count, float spread)
        {
            int key = count * 10 + Mathf.RoundToInt(spread * 4f);
            if (s_Meshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var card = new List<Vector4>();
            var t = new List<int>();
            for (int i = 0; i < count; i++)
            {
                float k = count > 1 ? i / (count - 1f) : 0f, side = count > 1 ? (i % 2 == 0 ? 1f : -1f) * (i + 1) / 2 * spread / count : 0f;
                var c = new Vector4((i * 0.381f + 0.13f) % 1f, Mathf.Lerp(1f, 0.55f, k), side, (i * 0.618f) % 1f);
                int b = v.Count;
                for (int q = 0; q < 4; q++)
                {
                    float x = q & 1, y = q >> 1;
                    v.Add(new Vector3(x - 0.5f, y, i * 0.01f));
                    uv.Add(new Vector2(x, y));
                    card.Add(c);
                }
                t.Add(b); t.Add(b + 2); t.Add(b + 1);
                t.Add(b + 1); t.Add(b + 2); t.Add(b + 3);
            }
            mesh = new Mesh { name = "Cards " + count };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, card);
            mesh.SetTriangles(t, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 0.4f, 0f), Vector3.one * 2.4f); // room for the shader to turn and bend them
            mesh.UploadMeshData(true);
            return s_Meshes[key] = mesh;
        }

        /// <summary>Models that came in one piece: takes the triangles that lie wholly inside a test out of the mesh and gives them
        /// to a new child whose origin is the pivot. Null when nothing was inside or the mesh cannot be read.</summary>
        public static Transform Split(MeshFilter from, string name, Vector3 pivot, System.Predicate<Vector3> inside)
        {
            var source = from != null ? from.sharedMesh : null;
            if (source == null || !source.isReadable) return null;
            string key = source.GetEntityId() + "/" + name;
            if (!s_Halves.TryGetValue(key, out var half) || half.still == null || half.moving == null)
            {
                var v = source.vertices;
                var mine = new bool[v.Length];
                for (int i = 0; i < v.Length; i++) { mine[i] = inside(v[i]); v[i] -= pivot; }
                half = (Object.Instantiate(source), Object.Instantiate(source));
                if (source.lodCount > 1) half.still.lodCount = half.moving.lodCount = 1; // the simpler shapes for the distance are made of the whole thing
                half.still.name = source.name; // others recognise models by the name of the mesh
                half.moving.name = source.name + " " + name;
                var stay = new List<int>();
                var go = new List<int>();
                int taken = 0;
                for (int s = 0; s < source.subMeshCount; s++)
                {
                    var t = source.GetTriangles(s);
                    stay.Clear();
                    go.Clear();
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var to = mine[t[i]] && mine[t[i + 1]] && mine[t[i + 2]] ? go : stay;
                        to.Add(t[i]); to.Add(t[i + 1]); to.Add(t[i + 2]);
                    }
                    half.still.SetTriangles(stay, s, false);
                    half.moving.SetTriangles(go, s, false);
                    taken += go.Count;
                }
                if (taken == 0) return null;
                half.moving.vertices = v;
                half.still.RecalculateBounds();
                // The points of the other half are still in the mesh, only unused: they must not count.
                bool any = false;
                Bounds box = default;
                for (int s = 0; s < half.moving.subMeshCount; s++)
                    foreach (int i in half.moving.GetTriangles(s))
                        if (any) box.Encapsulate(v[i]); else { box = new Bounds(v[i], Vector3.zero); any = true; }
                half.moving.bounds = box;
                s_Halves[key] = half;
            }
            var old = from.GetComponent<MeshRenderer>();
            from.sharedMesh = half.still;
            var part = Draw(name, half.moving, null, from.transform);
            part.transform.localPosition = pivot;
            var r = part.GetComponent<MeshRenderer>();
            if (old == null) return part.transform;
            r.sharedMaterials = old.sharedMaterials;
            r.shadowCastingMode = old.shadowCastingMode;
            r.lightProbeUsage = old.lightProbeUsage;
            r.reflectionProbeUsage = old.reflectionProbeUsage;
            r.enabled = old.enabled;
            var group = from.GetComponentInParent<LODGroup>();
            if (group == null) return part.transform;
            // Both halves fade away in the distance together.
            var steps = group.GetLODs();
            for (int i = 0; i < steps.Length; i++)
            {
                var all = steps[i].renderers;
                if (all == null || System.Array.IndexOf(all, old) < 0) continue;
                System.Array.Resize(ref all, all.Length + 1);
                all[all.Length - 1] = r;
                steps[i].renderers = all;
            }
            group.SetLODs(steps);
            return part.transform;
        }

        /// <summary>Like Split, for whole pieces: most models are many loose pieces in one mesh, such as the boards of a signpost.
        /// wanted is asked with the box of every piece. Pivot and boxes are in the axes of the model.</summary>
        public static Transform Loosen(Transform model, string name, Vector3 pivot, System.Predicate<Bounds> wanted)
        {
            var from = model.GetComponentInChildren<MeshFilter>();
            var source = from != null ? from.sharedMesh : null;
            if (source == null || !source.isReadable) return null;
            HashSet<Vector3> mine = null;
            Matrix4x4 to = model.worldToLocalMatrix * from.transform.localToWorldMatrix;
            return Split(from, name, from.transform.InverseTransformPoint(model.TransformPoint(pivot)), v => (mine ??= Pieces(source, to, wanted)).Contains(v));
        }

        // Points at the same place belong together, and so do the corners of a triangle.
        static HashSet<Vector3> Pieces(Mesh source, Matrix4x4 to, System.Predicate<Bounds> wanted)
        {
            var v = source.vertices;
            var first = new Dictionary<Vector3, int>(v.Length);
            var up = new int[v.Length];
            var used = new bool[v.Length];
            for (int i = 0; i < v.Length; i++) if (!first.TryGetValue(v[i], out up[i])) first[v[i]] = up[i] = i;
            int Root(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var t = source.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int a = Root(t[i]);
                    up[Root(t[i + 1])] = a;
                    up[Root(t[i + 2])] = a;
                    used[t[i]] = used[t[i + 1]] = used[t[i + 2]] = true;
                }
            }
            var boxes = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                if (!used[i]) continue; // left over from a part that was cut out before
                int r = Root(i);
                Vector3 p = to.MultiplyPoint3x4(v[i]);
                if (boxes.TryGetValue(r, out var b)) b.Encapsulate(p); else b = new Bounds(p, Vector3.zero);
                boxes[r] = b;
            }
            var mine = new HashSet<Vector3>();
            for (int i = 0; i < v.Length; i++) if (used[i] && wanted(boxes[Root(i)])) mine.Add(v[i]);
            return mine;
        }

        /// <summary>A game object that only draws one mesh.</summary>
        public static GameObject Draw(string name, Mesh mesh, Material material, Transform parent, bool shadows = true)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            r.enabled = material != null;
            return g;
        }

        /// <summary>A thin line in the world, drawn with one of the painted materials.</summary>
        public static LineRenderer Line(string name, Transform parent, string paint, float width, int points)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            var l = g.AddComponent<LineRenderer>();
            l.useWorldSpace = true;
            l.sharedMaterial = Paint(paint);
            l.widthMultiplier = width;
            l.positionCount = points;
            l.numCapVertices = 1;
            l.numCornerVertices = 2;
            l.textureMode = LineTextureMode.Tile;
            l.generateLightingData = true;
            l.shadowCastingMode = ShadowCastingMode.Off;
            l.startColor = l.endColor = new Color(1f, 0.5f, 0f, 0f);
            return l;
        }

        /// <summary>A model from the bank, or a lump of the right size and colour while the model does not exist.</summary>
        public static GameObject Spawn(string model, Transform parent, string spare, Vector3 spareSize)
        {
            var g = Has(model) ? Bank.Spawn(model, Vector3.zero, Quaternion.identity) : null;
            if (g != null) { g.transform.SetParent(parent, false); return g; }
            g = Draw(model, Lump(0.05f, 3), Paint(spare), parent);
            g.transform.localScale = spareSize * 0.5f;
            return g;
        }

        /// <summary>Asks the bank without making it complain.</summary>
        public static bool Has(string model)
        {
            var bank = Bank.Asset;
            if (bank == null) return false;
            if (s_Known.TryGetValue(model, out bool known)) return known;
            foreach (var m in bank.models) if (m != null && m.name == model) { known = true; break; }
            return s_Known[model] = known;
        }

        /// <summary>The first sound of a list that exists, so a nicer clip can be added later without touching code.</summary>
        public static string Sound(params string[] names)
        {
            for (int i = 0; i < names.Length - 1; i++) if (Bank.Clips(names[i]).Length > 0) return names[i];
            return names[names.Length - 1];
        }
    }
}
