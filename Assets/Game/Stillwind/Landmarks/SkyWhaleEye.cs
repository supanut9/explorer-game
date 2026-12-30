using UnityEngine;

namespace Stillwind
{
    /// <summary>One eye of the whale with both lids. It rides on the head. The shader bends the lids, moves the iris and keeps everything wet.</summary>
    internal sealed class SkyWhaleEye
    {
        public const float Radius = 2.8f;
        const int Columns = 28, Rows = 19, Around = 26, Rings = 12;
        static readonly int s_Shut = Shader.PropertyToID("_Shut"), s_Look = Shader.PropertyToID("_Look"), s_Pupil = Shader.PropertyToID("_Pupil");

        readonly Transform place;
        readonly Material mat;
        readonly Mesh mesh;
        readonly Vector3 centre, gaze, rise, across;
        Vector2 look, want;
        float hold, pupil = 0.5f;

        /// <summary>mirror -1 is the left eye, 1 the right one. skin is the material around the eye.</summary>
        public SkyWhaleEye(Transform root, Transform head, Material skin, float mirror)
        {
            centre = Vector3.Scale(SkyWhaleBody.Eye, new Vector3(-mirror, 1f, 1f));
            gaze = Vector3.Scale(SkyWhaleBody.Gaze, new Vector3(-mirror, 1f, 1f)).normalized;
            // the corner toward the tail hangs a little, which makes a kind face
            Vector3 nose = Vector3.ProjectOnPlane(new Vector3(0f, 0f, 1f), gaze).normalized, up = Vector3.ProjectOnPlane(Vector3.up, gaze).normalized;
            nose = Vector3.ProjectOnPlane(nose, up).normalized;
            across = (nose + up * 0.13f).normalized;
            rise = Vector3.ProjectOnPlane(up, across).normalized;

            mesh = Build();
            var go = new GameObject(mirror < 0f ? "Left eye" : "Right eye") { hideFlags = HideFlags.DontSave };
            place = go.transform;
            place.SetPositionAndRotation(root.position, root.rotation);
            place.SetParent(head, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mat = new Material(Bank.Shader("Stillwind/Landmarks/WhaleEye")) { name = go.name, hideFlags = HideFlags.DontSave };
            if (skin != null)
            {
                foreach (string s in s_Same) if (skin.HasProperty(s)) mat.SetFloat(s, skin.GetFloat(s));
                mat.SetColor("_Tint", skin.GetColor("_Tint"));
                mat.SetTexture("_BaseMap", skin.GetTexture("_BaseMap"));
                mat.SetTexture("_NormalMap", skin.GetTexture("_NormalMap"));
            }
            mat.SetVector("_Centre", new Vector4(centre.x, centre.y, centre.z, Radius));
            mat.SetVector("_Gaze", gaze); mat.SetVector("_Rise", rise); mat.SetVector("_Across", across);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static readonly string[] s_Same = { "_Tiling", "_TexGain", "_TexStrength", "_NormalStrength", "_Smooth" };

        /// <summary>A ball and two lids. The points only say which spot they are, the shader puts them where they belong.</summary>
        Mesh Build()
        {
            int lid = (Columns + 1) * (Rows + 5), count = lid * 2 + (Around + 1) * (Rings + 1);
            var spot = new Vector3[count];
            var at = new Vector3[count];
            var tris = new int[(Columns * (Rows + 4) * 2 + Around * Rings) * 6];
            int v = 0, t = 0;
            for (int kind = 1; kind <= 2; kind++)
            {
                int first = v;
                for (int j = 0; j < Rows + 5; j++)
                {
                    // closer rows toward the edge, then four that turn inward
                    float down = j <= Rows ? 1f - Mathf.Pow(1f - j / (float)Rows, 1.45f) : 1f + 0.3f * (j - Rows) / 4f;
                    for (int i = 0; i <= Columns; i++) spot[v++] = new Vector3(Mathf.Lerp(-1.12f, 1.12f, i / (float)Columns), down, kind);
                }
                Grid(tris, ref t, first, Columns, Rows + 4);
            }
            int ball = v;
            for (int j = 0; j <= Rings; j++)
                for (int i = 0; i <= Around; i++) spot[v++] = new Vector3(Mathf.Lerp(-1.1f, 1.1f, i / (float)Around), Mathf.Lerp(-0.8f, 0.8f, j / (float)Rings), 0f);
            Grid(tris, ref t, ball, Around, Rings);
            for (int i = 0; i < count; i++) at[i] = centre;
            var m = new Mesh { name = "Eye of the whale", hideFlags = HideFlags.DontSave };
            m.vertices = at;
            m.SetUVs(0, spot);
            m.SetTriangles(tris, 0, false);
            m.bounds = new Bounds(centre, Vector3.one * Radius * 2.6f);
            return m;
        }

        static void Grid(int[] tris, ref int t, int first, int wide, int high)
        {
            for (int j = 0; j < high; j++)
                for (int i = 0; i < wide; i++)
                {
                    int a = first + j * (wide + 1) + i, b = a + wide + 1;
                    tris[t++] = a; tris[t++] = b; tris[t++] = a + 1; tris[t++] = a + 1; tris[t++] = b; tris[t++] = b + 1;
                }
        }

        public void Lids(float shut) => mat.SetFloat(s_Shut, Mathf.Clamp01(shut));

        /// <summary>Follows a point in quick small jumps, the way eyes do. Without one, or when it is out of sight, it looks calmly ahead.</summary>
        public void Watch(bool any, Vector3 target, float dt)
        {
            Vector2 to = new Vector2(0.10f, -0.05f);
            bool seen = false;
            if (any)
            {
                Vector3 d = (place.InverseTransformPoint(target) - centre).normalized;
                float front = Vector3.Dot(d, gaze);
                if (front > 0.15f)
                {
                    seen = true;
                    to = new Vector2(Mathf.Clamp(Mathf.Asin(Vector3.Dot(d, across)), -0.46f, 0.46f), Mathf.Clamp(Mathf.Atan2(Vector3.Dot(d, rise), front), -0.26f, 0.24f));
                }
            }
            hold -= dt;
            if (hold <= 0f && (to - want).sqrMagnitude > (seen ? 0.0012f : 0.0001f)) { want = to; hold = 0.22f; }
            look = Vector2.Lerp(look, want, 1f - Mathf.Exp(-(seen ? 13f : 3f) * dt));
            pupil = Mathf.Lerp(pupil, seen ? 0.85f : 0.35f, 1f - Mathf.Exp(-1.6f * dt));
            mat.SetVector(s_Look, look);
            mat.SetFloat(s_Pupil, pupil);
        }

        public void Dispose()
        {
            Object.Destroy(mat);
            Object.Destroy(mesh);
        }
    }
}
