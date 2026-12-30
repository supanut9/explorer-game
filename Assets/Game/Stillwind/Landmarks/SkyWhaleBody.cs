using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The whale's body: bones, eyes, the garden on its back and the ground one walks on up there.</summary>
    internal sealed class SkyWhaleBody
    {
        struct Joint { public Transform T; public Quaternion Pre, Post; }

        const int Body = 0, Head = 1, Jaw = 2, Spine = 3, Fluke = 7, FinL = 8, FinR = 10;
        static readonly string[] s_Names = { "body", "head", "jaw", "spine_1", "spine_2", "spine_3", "spine_4", "fluke", "fin_l_1", "fin_l_2", "fin_r_1", "fin_r_2" };
        // the bend travels from the chest to the fluke and grows on its way
        static readonly float[] s_Bend = { 5f, 8f, 10f, 8f }, s_Late = { 0.5f, 0.95f, 1.4f, 1.85f };
        // fins laid back along the flanks: close enough to stay inside of the rock, and so that their upper edge vanishes in the flank (FOLD in tools/art/blender/whale.py)
        static readonly Quaternion[] s_Fold =
        {
            new Quaternion(0.3711f, -0.3835f, 0.5656f, 0.6288f), new Quaternion(-0.0791f, 0.1723f, 0.1582f, 0.9690f),
            new Quaternion(0.3711f, 0.3835f, -0.5656f, 0.6288f), new Quaternion(-0.0791f, -0.1723f, -0.1582f, 0.9690f),
        };
        /// <summary>The middle of the left eye and where it looks, in the axes of the model. Turn x around for the right one.</summary>
        public static readonly Vector3 Eye = new Vector3(-14.05f, -6.6f, 31f), Gaze = new Vector3(-0.70f, -0.07f, 0.71f);
        public static readonly Vector3 Blowhole = new Vector3(0f, -0.4f, 26.5f);

        public readonly Transform Root;
        public readonly bool Whole;
        readonly Joint[] joints = new Joint[s_Names.Length];
        readonly List<Object> made = new List<Object>();
        readonly List<MeshCollider> ground = new List<MeshCollider>(), worn = new List<MeshCollider>(); // all of it, and what it only wears
        readonly SkyWhaleMeadow meadow = new SkyWhaleMeadow();
        readonly SkyWhaleEye[] eyes = new SkyWhaleEye[2];
        float phase;

        /// <summary>1 with the fins folded against the belly, 0 spread.</summary>
        public float Fold = 1f;
        /// <summary>1 with closed eyes.</summary>
        public float Shut = 1f;
        /// <summary>How far it bends with every stroke, 0..1.</summary>
        public float Stroke;
        /// <summary>Strokes a second.</summary>
        public float Beat = 0.11f;
        /// <summary>Arches the back and lifts head and tail, -1..1.</summary>
        public float Arch;
        public float Mouth, HeadYaw, HeadPitch, Steer;
        /// <summary>The solid part of the chest. Things that ride along can hang on it.</summary>
        public Transform Back { get; private set; }
        /// <summary>The big one: back, belly and head.</summary>
        public SkinnedMeshRenderer Skin { get; private set; }

        /// <summary>root is a plain transform at the resting place. The model hangs below it and never moves on its own.</summary>
        public SkyWhaleBody(Transform root)
        {
            var g = Bank.Spawn("whale", root.position, root.rotation, root);
            if (g == null) return;
            Root = root;
            Quaternion toModel = Quaternion.Inverse(root.rotation);
            var skins = g.GetComponentsInChildren<SkinnedMeshRenderer>();
            Whole = skins.Length > 0;
            for (int i = 0; i < s_Names.Length; i++)
            {
                Transform t = null;
                foreach (var skin in skins) foreach (var b in skin.bones) if (b != null && b.name == s_Names[i]) t = b;
                if (t == null) { Debug.LogWarning($"The whale has no bone '{s_Names[i]}'."); Whole = false; continue; }
                joints[i] = new Joint { T = t, Pre = Quaternion.Inverse(toModel * t.parent.rotation), Post = toModel * t.rotation };
            }
            if (!Whole) return;
            foreach (var skin in skins)
            {
                skin.updateWhenOffscreen = false;
                skin.localBounds = new Bounds(skin.localBounds.center, skin.localBounds.size * 1.35f); // it bends out of its resting box
                Harden(skin);
                if (Skin == null || skin.sharedMesh.vertexCount > Skin.sharedMesh.vertexCount) Skin = skin;
            }
            Material hide = null;
            foreach (var skin in skins) foreach (var m in skin.sharedMaterials) if (m != null && m.name.Contains("whale_back")) hide = m;
            for (int i = 0; i < 2; i++) eyes[i] = new SkyWhaleEye(Root, joints[Head].T, hide, i * 2 - 1);
        }

        // What can be walked on: the bones that carry the back. Each gets the faces it moves, a little more than its share, so that
        // no gap opens between two of them.
        static readonly int[] s_Walk = { Body, Head, Spine, Spine + 1, Spine + 2 };

        /// <summary>Makes the back solid.</summary>
        void Harden(SkinnedMeshRenderer skin)
        {
            var shape = new Mesh();
            skin.BakeMesh(shape, true);
            Vector3[] v = shape.vertices;
            BoneWeight[] w = skin.sharedMesh.boneWeights;
            Transform[] bones = skin.bones;
            var from = Root.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = from.MultiplyPoint3x4(v[i]);
            var top = new List<int>();
            Material[] looks = skin.sharedMaterials;
            float[] inside = Inside(shape, looks, v);
            var copy = Object.Instantiate(skin.sharedMesh); // the ground shader wants to know where the moss ends
            var rest = new Vector4[v.Length];
            Vector3[] up = shape.normals;
            var haze = new Vector4[v.Length];
            for (int i = 0; i < v.Length; i++) { rest[i] = new Vector4(v[i].x, v[i].y, v[i].z, inside[i]); up[i] = from.MultiplyVector(up[i]).normalized; haze[i] = SkyWhaleMeadow.Haze(v[i], inside[i]); }
            copy.name = "Whale with a map of its moss";
            copy.hideFlags = HideFlags.DontSave;
            copy.SetUVs(1, rest);
            copy.SetUVs(2, up);
            copy.SetUVs(3, haze);
            made.Add(copy);
            skin.sharedMesh = copy;
            for (int s = 0; s < shape.subMeshCount; s++)
            {
                bool green = s < looks.Length && looks[s] != null && looks[s].name.Contains("moss");
                if (green) skin.sharedMaterials = Ground(looks, s);
                int[] t = shape.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]], n = Vector3.Cross(b - a, c - a);
                    if (n.y < -0.05f * n.magnitude) continue; // the belly
                    if (c.z > -40f) meadow.Sow(Carrier(w[t[i]], bones), a, b, c, new Vector3(inside[t[i]], inside[t[i + 1]], inside[t[i + 2]]));
                    if (n.y < 0.15f * n.magnitude) continue; // flanks
                    float z = (a.z + b.z + c.z) / 3f, x = Mathf.Abs(a.x + b.x + c.x) / 3f, y = (a.y + b.y + c.y) / 3f;
                    if (z < -36f || z > 44f || x > 18.5f || y < -9f) continue; // fins and fluke bend too much to stand on
                    top.Add(t[i]); top.Add(t[i + 1]); top.Add(t[i + 2]);
                }
            }
            Object.Destroy(shape);
            meadow.Grow(Root);
            var taken = new bool[top.Count / 3];
            for (int k = s_Walk.Length - 1; k >= 0; k--) // the chest comes last and gets whatever nobody else wanted
            {
                Transform bone = joints[s_Walk[k]].T;
                int id = System.Array.IndexOf(bones, bone);
                var keep = new List<int>();
                for (int i = 0; i < taken.Length; i++)
                {
                    float share = Mathf.Max(Share(w[top[i * 3]], id), Mathf.Max(Share(w[top[i * 3 + 1]], id), Share(w[top[i * 3 + 2]], id)));
                    if (share < 0.3f && (k > 0 || taken[i])) continue;
                    taken[i] = true;
                    for (int j = 0; j < 3; j++) keep.Add(top[i * 3 + j]);
                }
                if (keep.Count > 0) Solid(bone, v, keep);
            }
        }

        static Transform Carrier(in BoneWeight w, Transform[] bones) => bones[w.weight1 > w.weight0 ? w.boneIndex1 : w.boneIndex0];

        /// <summary>For every point the way to the border of the moss: more than 0 on it, less than 0 on the bare skin.</summary>
        internal static float[] Inside(Mesh shape, Material[] looks, Vector3[] v)
        {
            var spots = new Dictionary<Vector3Int, int>();
            var spot = new int[v.Length]; // points at the same place are one
            for (int i = 0; i < v.Length; i++)
            {
                var key = Vector3Int.RoundToInt(v[i] * 200f);
                if (!spots.TryGetValue(key, out spot[i])) spots[key] = spot[i] = spots.Count;
            }
            var on = new bool[v.Length];
            var edges = new Dictionary<long, (int a, int b, int count)>();
            for (int s = 0; s < shape.subMeshCount; s++)
            {
                if (s >= looks.Length || looks[s] == null || !looks[s].name.Contains("moss")) continue;
                int[] t = shape.GetTriangles(s);
                for (int i = 0; i < t.Length; i++)
                {
                    on[t[i]] = true;
                    int a = t[i], b = t[i % 3 == 2 ? i - 2 : i + 1], x = Mathf.Min(spot[a], spot[b]), y = Mathf.Max(spot[a], spot[b]);
                    long key = ((long)x << 32) | (uint)y;
                    edges[key] = edges.TryGetValue(key, out var e) ? (a, b, e.count + 1) : (a, b, 1);
                }
            }
            var border = new List<Vector3>();
            foreach (var e in edges.Values) if (e.count == 1) { border.Add(v[e.a]); border.Add(v[e.b]); } // only one face of moss has it: beyond lies skin
            var far = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                float best = 36f;
                for (int k = 0; k < border.Count; k += 2)
                {
                    Vector3 a = border[k], ab = border[k + 1] - a, ap = v[i] - a;
                    float u = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    best = Mathf.Min(best, (ap - ab * u).sqrMagnitude);
                }
                far[i] = Mathf.Sqrt(best) * (on[i] ? 1f : -1f);
            }
            return far;
        }

        Material mossy;
        /// <summary>The ground between the blades. It turns into skin on its own near its border, so it has to know how the skin looks.</summary>
        Material[] Ground(Material[] looks, int which)
        {
            Material moss = looks[which], skin = null;
            foreach (var l in looks) if (l != null && l.name.Contains("whale_back")) skin = l;
            var m = new Material(Bank.Shader("Stillwind/Landmarks/WhaleMoss")) { name = "moss of the whale", hideFlags = HideFlags.DontSave };
            m.SetTexture("_BaseMap", moss.GetTexture("_BaseMap")); m.SetTexture("_NormalMap", moss.GetTexture("_NormalMap")); m.SetFloat("_TexGain", moss.GetFloat("_TexGain"));
            if (skin != null)
            {
                m.SetTexture("_SkinMap", skin.GetTexture("_BaseMap")); m.SetTexture("_SkinNormal", skin.GetTexture("_NormalMap")); m.SetColor("_SkinTint", skin.GetColor("_Tint"));
                m.SetFloat("_SkinGain", skin.GetFloat("_TexGain")); m.SetFloat("_SkinStrength", skin.GetFloat("_TexStrength")); m.SetFloat("_SkinTiling", skin.GetFloat("_Tiling"));
                m.SetFloat("_SkinBump", skin.GetFloat("_NormalStrength")); m.SetFloat("_SkinSmooth", skin.GetFloat("_Smooth"));
            }
            made.Add(mossy = m);
            looks[which] = m;
            return looks;
        }

        /// <summary>Lets the meadow feel the flight.</summary>
        public void Blow(bool bare, Vector3 flight)
        {
            meadow.Tick(Root.position, bare, -flight);
        }

        static readonly int Shine_ = Shader.PropertyToID("_Shine");
        /// <summary>The light under its skin reaches up into moss and grass at night. 0 while it plays the rock.</summary>
        public void Shine(float amount)
        {
            meadow.Shine = amount;
            if (mossy != null) mossy.SetFloat(Shine_, amount);
        }

        static float Share(in BoneWeight w, int id) =>
            (w.boneIndex0 == id ? w.weight0 : 0f) + (w.boneIndex1 == id ? w.weight1 : 0f) + (w.boneIndex2 == id ? w.weight2 : 0f) + (w.boneIndex3 == id ? w.weight3 : 0f);

        void Solid(Transform bone, Vector3[] v, List<int> faces)
        {
            var used = new Dictionary<int, int>();
            var points = new List<Vector3>();
            for (int i = 0; i < faces.Count; i++)
            {
                if (!used.TryGetValue(faces[i], out int k)) { used[faces[i]] = k = points.Count; points.Add(v[faces[i]]); }
                faces[i] = k;
            }
            var mesh = new Mesh { name = "Back of the whale", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(points);
            mesh.SetTriangles(faces, 0);
            made.Add(mesh);
            var go = new GameObject("whale_moss"); // the name tells the footsteps that it is soft
            go.transform.SetPositionAndRotation(Root.position, Root.rotation);
            go.transform.SetParent(bone, true);
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None;
            var shell = go.AddComponent<MeshCollider>();
            shell.sharedMesh = mesh;
            ground.Add(shell);
            if (bone == joints[Body].T) Back = go.transform;
        }

        /// <summary>The solid parts of the back that chest and head carry, and the number of their bone. Their axes are those of the resting model.</summary>
        internal IEnumerable<(Transform holder, int bone)> Carriers()
        {
            foreach (int k in new[] { Body, Head })
                foreach (var c in ground)
                    if (c.transform.parent == joints[k].T) { yield return (c.transform, System.Array.IndexOf(Skin.bones, joints[k].T)); break; }
        }

        /// <summary>One more piece of ground: something it wears on its back.</summary>
        internal void Wear(MeshCollider shell) { ground.Add(shell); worn.Add(shell); }
        /// <summary>Not "whatever is gone": what has been destroyed a moment ago is still there until the picture ends, and nobody would look again.</summary>
        internal void TakeOff() { foreach (var c in worn) ground.Remove(c); worn.Clear(); }

        /// <summary>Height of the moss above the model's origin at a point of the back, or otherwise when there is none.</summary>
        public float Floor(float x, float z, float otherwise, bool settled = false)
        {
            if (!settled) Physics.SyncTransforms();
            var ray = new Ray(Root.TransformPoint(new Vector3(x, 8f, z)), -Root.up);
            float best = float.MaxValue;
            foreach (var c in ground) if (c.Raycast(ray, out var hit, 22f)) best = Mathf.Min(best, hit.distance);
            return best < 22f ? 8f - best : otherwise;
        }

        /// <summary>What has taken root on its back in all those years. A bench, because the view deserves one.</summary>
        public void Plant()
        {
            var cherry = Put("tree_cherry_a", -6.5f, -4f, 40f, 0.62f, 0.3f);
            if (cherry != null) crown = cherry.transform;
            Put("bush_flower", -8.6f, -1.2f, 10f, 0.8f, 0.6f);
            Put("bush_round", 8.8f, 9f, 60f, 0.7f, 0.6f);
            Put("bush_flower", 10.2f, 5.6f, 130f, 0.65f, 0.6f);
            Put("fern_a", -4.4f, -6.6f, 0f, 0.9f, 0f);
            Put("fern_b", 7f, 11.6f, 80f, 0.9f, 0f);
            Put("mushroom_a", -8.2f, -6.4f, 20f, 1f, 0f);
            Put("mushroom_c", -4.6f, -2.4f, 70f, 1f, 0f);
            Perch(Put("rock_b", 9.6f, -8f, 30f, 0.7f, 0.5f));
            Perch(Put("cairn", 1.5f, 24f, 0f, 1f, 0.3f));
            // two more corners worth a walk: stones with ferns toward the tail, and a young birch with berries on the other side
            Perch(Put("rock_c", 4.6f, -13.5f, 200f, 0.75f, 0.7f));
            Perch(Put("rock_a", 6.4f, -12.2f, 80f, 0.6f, 0.5f));
            Put("fern_a", 3.2f, -12.4f, 140f, 1.1f, 0f);
            Put("fern_b", 5.8f, -14.8f, 20f, 1.2f, 0f);
            Put("mushroom_b", 3.9f, -11.8f, 0f, 1f, 0f);
            Put("tree_birch", 8.4f, -2.6f, 110f, 0.52f, 0.2f);
            Put("bush_berry", 9.9f, -0.6f, 30f, 0.7f, 0.5f);
            Put("bush_wide", -9.4f, 7.4f, 75f, 0.6f, 0.6f);
            Perch(Put("rock_e", -8.2f, 9.2f, 300f, 0.6f, 0.4f));
            Put("fern_a", -9.6f, 10.2f, 250f, 1f, 0f);
            Put("bush_flower", -7.6f, 13.6f, 200f, 0.6f, 0.5f); // the neck stays free, one never knows
            Perch(Put("rock_f", 7.8f, 22.6f, 15f, 0.55f, 0.4f));
            // whoever sat here before liked music and wind
            var pan = Put("handpan", 4.1f, 13.6f, 200f, 1f, 0f);
            if (pan != null) pan.AddComponent<Instrument>().carried = true;
            for (int i = 0; i < s_Wheels.Length; i++)
            {
                var wheel = Put("pinwheel", s_Wheels[i].x, s_Wheels[i].y, s_Wheels[i].z, 1f, 0f);
                if (wheel != null) wheel.AddComponent<Pinwheel>();
            }
            var bench = Put("bench", 0.6f, 12.5f, 0f, 1f, 0f);
            if (bench != null)
            {
                var box = bench.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.24f, 0.02f); box.size = new Vector3(1.6f, 0.46f, 0.46f);
                bench.AddComponent<Seat>().carried = true;
            }
            var lamp = Put("lantern_stone", -1.6f, 12.7f, 0f, 1f, 0.22f);
            if (lamp != null) lamp.AddComponent<Lantern>().atDusk = Lantern.Dusk.Always;
            foreach (var p in s_Meadow) if (Surface(p.x, p.y, out Vector3 at, out _)) Perches.Add(Back.InverseTransformPoint(at));
        }

        static readonly Vector2[] s_Meadow = { new Vector2(6.2f, 2.2f), new Vector2(-2.8f, -10.8f), new Vector2(2.2f, -7.4f), new Vector2(-4.6f, 5.4f) };

        /// <summary>Good places for a gull, in the axes of Back.</summary>
        public readonly List<Vector3> Perches = new List<Vector3>();

        /// <summary>The highest point of a stone.</summary>
        void Perch(GameObject stone)
        {
            var filter = stone != null && Back != null ? stone.GetComponentInChildren<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
            Vector3 top = Vector3.down * 99f;
            foreach (var v in filter.sharedMesh.vertices)
            {
                Vector3 p = Back.InverseTransformPoint(filter.transform.TransformPoint(v));
                if (p.y > top.y) top = p;
            }
            Perches.Add(top + Vector3.down * 0.015f);
        }

        static readonly Vector3[] s_Wheels = { new Vector3(-0.9f, 23.2f, 20f), new Vector3(-2.3f, 22.2f, 340f), new Vector3(-1.5f, 21f, 5f) };
        Transform crown;

        /// <summary>Among the blossoms of the cherry tree.</summary>
        public Vector3 Crown => crown != null ? crown.TransformPoint(new Vector3(0f, 4.6f, 0f)) : Root.position + Root.up * 4f;

        /// <summary>The ground of the back at this place, and the bone that carries it.</summary>
        bool Surface(float x, float z, out Vector3 at, out Transform on)
        {
            Physics.SyncTransforms();
            var ray = new Ray(Root.TransformPoint(new Vector3(x, 6f, z)), -Root.up);
            on = null;
            float best = 12f;
            foreach (var c in ground) if (c.Raycast(ray, out var hit, 12f) && hit.distance < best) { best = hit.distance; on = c.transform; }
            at = ray.GetPoint(best);
            return on != null;
        }

        GameObject Put(string model, float x, float z, float yaw, float size, float solid)
        {
            if (!Surface(x, z, out Vector3 at, out Transform on)) return null;
            var g = Bank.Spawn(model, at - Root.up * 0.05f, Root.rotation * Quaternion.Euler(0f, yaw, 0f), on);
            if (g == null) return null;
            g.transform.localScale = Vector3.one * size;
            Carry(g);
            if (solid > 0f)
            {
                var c = g.AddComponent<CapsuleCollider>();
                c.radius = solid / size; c.height = 3f; c.center = Vector3.up * 1.2f;
            }
            return g;
        }

        /// <summary>For things that travel along.</summary>
        internal void Carry(GameObject g)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var set = r.sharedMaterials;
                for (int i = 0; i < set.Length; i++) if (set[i] != null && set[i].HasFloat("_Carried")) set[i] = Carried(set[i]);
                r.sharedMaterials = set;
            }
        }

        Material carried;
        /// <summary>Wild stone is painted in the axes of the world. On a back that moves, the picture would run through it.</summary>
        Material Carried(Material rock)
        {
            if (carried != null) return carried;
            carried = new Material(rock) { name = rock.name + " carried" };
            carried.SetFloat("_Carried", 1f);
            made.Add(carried);
            return carried;
        }

        /// <summary>Bends every bone to the current values.</summary>
        public void Pose(float dt)
        {
            if (!Whole) return;
            phase = Mathf.Repeat(phase + Beat * dt * 2f * Mathf.PI, 2f * Mathf.PI);
            float wave = Mathf.Sin(phase);
            Turn(Body, Quaternion.Euler(-1.6f * Stroke * wave - 3f * Arch, 0f, 0f));
            Turn(Head, Quaternion.Euler(HeadPitch + 4.2f * Stroke * Mathf.Sin(phase + 0.7f) - 9f * Arch, HeadYaw, 0f));
            Turn(Jaw, Quaternion.Euler(Mouth * 15f, 0f, 0f));
            for (int i = 0; i < 4; i++)
                Turn(Spine + i, Quaternion.Euler(s_Bend[i] * (Stroke * Mathf.Sin(phase - s_Late[i]) + 0.8f * Arch), -HeadYaw * 0.22f - Steer * 2.2f, 0f));
            Turn(Fluke, Quaternion.Euler(-23f * Stroke * Mathf.Sin(phase - 2.35f + 0.6f) + 6f * Arch, 0f, 0f));
            float row = Mathf.Sin(phase * 1f + 0.4f);
            for (int s = 0; s < 2; s++)
            {
                float m = s == 0 ? 1f : -1f, beat = 11f * Stroke * row + 9f * Arch + m * Steer * 9f;
                int k = s == 0 ? FinL : FinR;
                Quaternion a = Quaternion.Euler(0f, m * Steer * 6f, -m * beat), b = Quaternion.Euler(0f, 0f, -m * (13f * Stroke * Mathf.Sin(phase - 0.35f) + 6f * Arch));
                Turn(k, Fold > 0.001f ? Quaternion.Slerp(a, s_Fold[s * 2], Fold) : a);
                Turn(k + 1, Fold > 0.001f ? Quaternion.Slerp(b, s_Fold[s * 2 + 1], Fold) : b);
            }
            eyes[0].Lids(Shut);
            eyes[1].Lids(Shut);
        }

        /// <summary>What its eyes follow, if there is anything.</summary>
        public void Watch(bool any, Vector3 target, float dt)
        {
            if (!Whole) return;
            eyes[0].Watch(any, target, dt);
            eyes[1].Watch(any, target, dt);
        }

        void Turn(int i, Quaternion q)
        {
            if (joints[i].T != null) joints[i].T.localRotation = joints[i].Pre * q * joints[i].Post;
        }

        /// <summary>Tops of flowers in the meadow, in the axes of Back.</summary>
        public List<Vector3> Flowers => meadow.Tops;

        public Vector3 HeadAt => joints[Head].T != null ? joints[Head].T.position + Root.forward * 12f : Root.position + Root.forward * 30f;

        /// <summary>Where a point near the head is right now, given where it lies on the resting model.</summary>
        public Vector3 OnHead(Vector3 model)
        {
            var h = joints[Head];
            if (h.T == null) return Root.TransformPoint(model);
            Vector3 rest = new Vector3(0f, -8.5f, 19f);
            Quaternion turned = h.T.rotation * Quaternion.Inverse(h.Post); // the head's turn away from rest, in the world
            return h.T.position + turned * (model - rest);
        }

        public void Dispose() { meadow.Dispose(); foreach (var e in eyes) e?.Dispose(); foreach (var o in made) if (o != null) Object.Destroy(o); made.Clear(); }
    }
}
