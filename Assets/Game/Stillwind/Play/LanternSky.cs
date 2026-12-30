using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Every paper lantern in the air. They fill, tug, rise and go with the wind, keep a polite distance from each other and from the
    /// mountain, and make room for a glider. The nearest ones get real light through FireLights. Sleeps while the sky is empty.</summary>
    sealed class LanternSky : MonoBehaviour
    {
        const int Most = 48, Around = 14;
        public const float Tall = 0.95f;

        sealed class Lantern
        {
            public Vector3 At, V;
            public float Full, Age, Life, Yaw, Turn, Lean, LeanV, Seed, Wait, Gust, Look;
            public readonly Flame Fire = new Flame { Bright = 2.3f, Range = 9f, Colour = new Color(1f, 0.60f, 0.27f) };
            public bool On;
        }

        static readonly int Lanterns_ = Shader.PropertyToID("_Lanterns"), Flames_ = Shader.PropertyToID("_Flames");
        static LanternSky s_One;
        readonly Lantern[] all = new Lantern[Most];
        readonly Vector4[] places = new Vector4[Most], flames = new Vector4[Most];
        MaterialPropertyBlock block;
        MeshRenderer paper, glow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_One = null;

        public static LanternSky Here()
        {
            if (s_One != null) return s_One;
            Material skin = PlayMesh.Look("Lantern"), light = PlayMesh.Look("LanternGlow");
            if (skin == null || light == null) return null;
            s_One = new GameObject("Paper lanterns").AddComponent<LanternSky>();
            for (int i = 0; i < Most; i++) s_One.all[i] = new Lantern();
            s_One.block = new MaterialPropertyBlock();
            s_One.paper = PlayMesh.Show("Paper", Many(), skin, s_One.transform);
            s_One.glow = PlayMesh.Show("Glow", PlayMesh.Cards("Lantern cards", Most, 6000f), light, s_One.transform);
            s_One.Sleep();
            return s_One;
        }

        // The body of a lantern, forty-eight times in one mesh.
        static Mesh Many()
        {
            Vector2[] line = { new Vector2(0.255f, 0f), new Vector2(0.285f, 0.10f), new Vector2(0.335f, 0.36f), new Vector2(0.36f, 0.62f), new Vector2(0.325f, 0.81f), new Vector2(0.20f, 0.92f), new Vector2(0f, Tall) };
            int row = Around + 1, one = row * line.Length;
            var v = new Vector3[one * Most];
            var n = new Vector3[one * Most];
            var uv = new Vector2[one * Most];
            var number = new Vector2[one * Most];
            var t = new List<int>(Most * Around * line.Length * 6);
            for (int k = 0; k < Most; k++)
            for (int j = 0; j < line.Length; j++)
            for (int i = 0; i <= Around; i++)
            {
                float a = i * Mathf.PI * 2f / Around;
                Vector2 way = line[Mathf.Min(j + 1, line.Length - 1)] - line[Mathf.Max(j - 1, 0)];
                Vector3 round = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int q = k * one + j * row + i;
                v[q] = round * line[j].x + Vector3.up * line[j].y;
                n[q] = (round * way.y - Vector3.up * way.x).normalized;
                uv[q] = new Vector2(i / (float)Around, line[j].y / Tall);
                number[q] = new Vector2(k, 0f);
                if (j == line.Length - 1 || i == Around) continue;
                t.Add(q); t.Add(q + row); t.Add(q + 1);
                t.Add(q + 1); t.Add(q + row); t.Add(q + row + 1);
            }
            var m = new Mesh { name = "Paper lanterns", vertices = v, normals = n, uv = uv, uv2 = number };
            m.SetTriangles(t, 0, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 6000f);
            m.UploadMeshData(true);
            return m;
        }

        void OnEnable() => Progress.Reset += Clear;
        void OnDisable()
        {
            Progress.Reset -= Clear;
            if (all[0] != null) foreach (var l in all) FireLights.Remove(l.Fire);
        }

        void Sleep() { paper.enabled = glow.enabled = enabled = false; }

        public void Clear()
        {
            foreach (var l in all) { l.On = false; FireLights.Remove(l.Fire); }
        }

        /// <summary>Lights one. wait: seconds until it starts to fill. keep: places that stay free for others. False when the sky is full.</summary>
        public bool Send(Vector3 at, float wait = 0f, int keep = 0)
        {
            if (keep > 0)
            {
                int left = 0;
                foreach (var l in all) if (!l.On) left++;
                if (left <= keep) return false;
            }
            foreach (var l in all)
            {
                if (l.On) continue;
                l.On = true;
                l.At = at;
                l.V = Vector3.zero;
                l.Full = 0.02f;
                l.Age = l.Lean = l.LeanV = l.Look = 0f;
                l.Life = Random.Range(80f, 120f);
                l.Seed = Random.value;
                l.Yaw = Random.value * 6.28f;
                l.Turn = Random.Range(-0.16f, 0.16f);
                l.Wait = wait;
                l.Fire.At = at;
                l.Fire.Power = 0f;
                if (!enabled) paper.enabled = glow.enabled = enabled = true;
                return true;
            }
            return false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            int count = 0;
            for (int i = 0; i < Most; i++)
            {
                var l = all[i];
                if (l.On) Rise(l, i, dt);
                if (!l.On) { places[i].w = 0f; flames[i].y = 0f; continue; }
                count++;
                places[i] = new Vector4(l.At.x, l.At.y, l.At.z, l.Wait > 0f ? 0f : l.Full);
                flames[i] = new Vector4(l.Yaw, l.Fire.Power, l.Lean, l.Seed);
            }
            block.SetVectorArray(Lanterns_, places);
            block.SetVectorArray(Flames_, flames);
            paper.SetPropertyBlock(block);
            glow.SetPropertyBlock(block);
            if (count == 0) Sleep();
        }

        void Rise(Lantern l, int me, float dt)
        {
            if (l.Wait > 0f)
            {
                if ((l.Wait -= dt) > 0f) return;
                FireLights.Add(l.Fire);
                Sfx.Play("lantern_light", l.At, 0.5f, AudioMath.Note((int)(l.Seed * 100f)), 26f);
                Fx.Play(FxKind.Embers, l.At, Vector3.up, 0.25f);
            }
            if (l.Age == 0f) FireLights.Add(l.Fire);
            l.Age += dt;
            float old = Mathf.Clamp01((l.Age - l.Life) / 9f);
            if (old >= 1f) { l.On = false; FireLights.Remove(l.Fire); return; }
            l.Full = Mathf.Min(1f, l.Full + dt / 2.3f) * (old > 0.6f ? 1f - (old - 0.6f) * 1.2f : 1f);
            float flicker = 0.86f + 0.2f * Mathf.PerlinNoise(l.Age * 3.1f, l.Seed * 77f);
            l.Fire.Power = Mathf.Clamp01(l.Age * 1.6f) * (1f - old) * flicker;
            l.Fire.At = l.At + Vector3.up * 0.1f;
            l.Yaw += l.Turn * dt;

            if ((l.Look -= dt) <= 0f) { l.Look = 0.3f; l.Gust = Wind.GustAt(l.At); }
            float lift = Mathf.Clamp01((l.Full - 0.72f) * 3.6f), high = l.At.y - (Island.Ready ? Mathf.Max(Island.Height(l.At.x, l.At.z), 0f) : 0f);
            Vector3 goal = Wind.Direction * (l.Gust * Mathf.Lerp(0.35f, 1.7f, Mathf.Clamp01(high / 18f)));
            goal.y = Mathf.Lerp(0.75f, 1.05f, l.Seed) + 0.12f * Mathf.Sin(l.Age * 0.7f + l.Seed * 20f) - 1.2f * old + (l.Age > 12f && high < 9f ? 1f : 0f);
            for (int k = 0; k < Most; k++)
            {
                var o = all[k];
                if (k == me || !o.On || o.Wait > 0f) continue;
                Vector3 d = l.At - o.At;
                float far2 = d.sqrMagnitude;
                if (far2 < 6.2f && far2 > 0.001f) goal += d * ((6.2f - far2) * 0.16f / Mathf.Sqrt(far2));
            }
            if (Player.Exists)
            {
                // somebody flies or jumps past: the paper gives way
                Vector3 d = l.At + Vector3.up * 0.5f - (Player.Current.Position + Vector3.up);
                float near = d.magnitude;
                if (near < 3f && Player.Current.State != MoveState.Ground)
                {
                    Vector3 push = Player.Current.Velocity * 0.22f + d * (0.5f / Mathf.Max(near, 0.3f));
                    goal += push * (1f - near / 3f);
                    l.LeanV += Mathf.Clamp(push.magnitude, 0f, 3f) * (l.Seed > 0.5f ? dt : -dt) * 3f;
                }
            }
            l.V += (goal * lift - l.V) * (1f - Mathf.Exp(-dt * 0.9f));
            l.At += l.V * dt;
            l.LeanV += (-l.Lean * 5f - l.LeanV * 0.9f + (Mathf.PerlinNoise(l.Age * 0.45f, l.Seed * 50f) - 0.5f) * 0.6f * (0.4f + l.Gust)) * dt;
            l.Lean = Mathf.Clamp(l.Lean + l.LeanV * dt, -0.6f, 0.6f);
        }
    }
}
