using UnityEngine;

namespace Stillwind
{
    /// <summary>All soap bubbles in the air, one mesh for the lot. They follow the wind, the small ones quicker than the big ones; two that
    /// meet become one, or push each other off; on water they sit down as domes. Switches itself off when the last one has popped.</summary>
    sealed class SoapBubbles : MonoBehaviour
    {
        const int Most = 96;
        struct Bubble { public Vector3 At, V; public float R, Shown, Wobble, Beat, Phase, Age, Life, Seed, Gust, Look; public bool Dome, Held; }

        static readonly int Bubbles_ = Shader.PropertyToID("_Bubbles"), Moods_ = Shader.PropertyToID("_Moods");
        static SoapBubbles s_One;

        readonly Bubble[] all = new Bubble[Most];
        readonly Vector4[] places = new Vector4[Most], moods = new Vector4[Most];
        MaterialPropertyBlock block;
        MeshRenderer look;
        int count;
        float popAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_One = null;

        /// <summary>The bubbles of this world. Null while the shader is missing.</summary>
        public static SoapBubbles Here()
        {
            if (s_One != null) return s_One;
            var paint = PlayMesh.Look("Bubble");
            if (paint == null) return null;
            s_One = new GameObject("Soap bubbles").AddComponent<SoapBubbles>();
            s_One.block = new MaterialPropertyBlock();
            s_One.look = PlayMesh.Show("Skins", PlayMesh.Cards("Bubble cards", Most, 2000f), paint, s_One.transform);
            s_One.look.enabled = false;
            s_One.enabled = false;
            return s_One;
        }

        void OnEnable() => Progress.Reset += Clear;
        void OnDisable() => Progress.Reset -= Clear;

        public void Clear()
        {
            for (int i = 0; i < Most; i++) all[i].R = 0f;
        }

        /// <summary>Lets a bubble go. When there are too many, the oldest makes room. Returns its number.</summary>
        public int Blow(Vector3 at, Vector3 speed, float radius, bool held = false)
        {
            int k = -1, oldest = 0;
            for (int i = 0; i < Most && k < 0; i++)
            {
                if (all[i].R <= 0f) k = i;
                else if (!all[i].Held && all[i].Age > all[oldest].Age) oldest = i;
            }
            if (k < 0) { k = oldest; Pop(k, false); }
            all[k] = new Bubble
            {
                At = at, V = speed, R = radius, Shown = held ? radius : 0.01f, Beat = 1.2f, Phase = Random.value * 6.28f, Seed = Random.Range(0.02f, 0.98f), Held = held,
                Life = Random.Range(7f, 13f) + radius * 14f
            };
            if (!enabled) enabled = true;
            look.enabled = true;
            return k;
        }

        /// <summary>A bubble that still hangs on the hoop. False when it has popped.</summary>
        public bool Keep(int k, Vector3 at, float radius, float shiver)
        {
            if (k < 0 || !all[k].Held || all[k].R <= 0f) return false;
            all[k].At = at;
            all[k].R = all[k].Shown = radius;
            all[k].Wobble = Mathf.Max(all[k].Wobble, shiver);
            return true;
        }

        public void LetGo(int k, Vector3 speed)
        {
            if (k < 0 || !all[k].Held) return;
            all[k].Held = false;
            all[k].V = speed;
            all[k].Beat = 1.6f;
        }

        public void Pop(int k, bool heard = true)
        {
            ref Bubble b = ref all[k];
            if (b.R <= 0f) return;
            if (heard)
            {
                Fx.Play(FxKind.Splash, b.At, Vector3.up, 0.10f + b.R * 0.5f);
                if (Time.time > popAt)
                {
                    popAt = Time.time + 0.045f;
                    Sfx.Play("skip_plip", b.At, 0.16f + b.R * 0.8f, Mathf.Lerp(2.4f, 1f, b.R * 2.2f) * Random.Range(0.94f, 1.06f), 22f);
                }
            }
            b.R = 0f;
            b.Held = false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            bool someone = Player.Exists;
            Vector3 feet = someone ? Player.Current.Position : Vector3.zero;
            count = 0;
            for (int i = 0; i < Most; i++)
            {
                if (all[i].R <= 0f) { places[i].w = 0f; continue; }
                Move(ref all[i], i, dt);
                if (all[i].R <= 0f) { places[i].w = 0f; continue; }
                if (someone && !all[i].Held && all[i].Age > 0.7f)
                {
                    Vector3 d = all[i].At - feet;
                    d.y -= Mathf.Clamp(d.y, 0.3f, 1.4f);
                    if (d.sqrMagnitude < (all[i].R + 0.24f) * (all[i].R + 0.24f)) { Pop(i); places[i].w = 0f; continue; }
                }
                for (int j = 0; j < i; j++) if (all[j].R > 0f && all[i].R > 0f) Meet(i, j);
                count++;
                Vector3 p = all[i].At;
                places[i] = new Vector4(p.x, p.y, p.z, all[i].Shown);
                moods[i] = new Vector4(all[i].Wobble, all[i].Phase, Mathf.Clamp01(all[i].Age / all[i].Life), all[i].Seed + (all[i].Dome ? 10f : 0f));
            }
            for (int i = 0; i < Most; i++) if (all[i].R <= 0f) places[i].w = 0f; // some went in a meeting
            if (count == 0) { look.enabled = false; enabled = false; return; }
            if (Eye(out Vector3 eye)) look.transform.position = eye; // the bounds go along, the cards know their own places
            block.SetVectorArray(Bubbles_, places);
            block.SetVectorArray(Moods_, moods);
            look.SetPropertyBlock(block);
        }

        static bool Eye(out Vector3 at)
        {
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            at = cam != null ? cam.transform.position : Vector3.zero;
            return cam != null;
        }

        void Move(ref Bubble b, int i, float dt)
        {
            b.Age += dt;
            b.Phase += dt * (1.1f + b.Seed);
            // the skin rings like a drum after every knock; X is kept between a shiver and a deep wobble
            float beat = 9f / (0.12f + b.R * 1.6f);
            b.Beat += (-b.Wobble * beat * beat * 0.25f - b.Beat * 2.6f) * dt;
            b.Wobble = Mathf.Clamp(b.Wobble + b.Beat * dt, -0.22f, 0.22f);
            if (b.Held) return;
            b.Shown += (b.R - b.Shown) * (1f - Mathf.Exp(-dt * 9f));
            if (b.Age > b.Life || Weather.Rain > 0.15f && Random.value < Weather.Rain * dt * 0.9f) { Pop(i); return; }
            if (b.Dome)
            {
                b.At += Wind.Direction * (b.Gust * 0.12f * dt);
                if (WaterSurface.TryGet(b.At, out float still, out _)) b.At.y = still; else Pop(i);
                return;
            }
            if ((b.Look -= dt) <= 0f) { b.Look = 0.25f; b.Gust = Wind.GustAt(b.At); }
            float t = Time.time * 0.6f;
            var stray = new Vector3(Mathf.PerlinNoise(t, b.Seed * 91f) - 0.5f, (Mathf.PerlinNoise(b.Seed * 57f, t) - 0.46f) * 0.8f, Mathf.PerlinNoise(t + 40f, b.Seed * 33f) - 0.5f);
            Vector3 goal = Wind.Direction * (b.Gust * 1.5f) + stray * 1.1f;
            goal.y += Mathf.Lerp(0.42f, -0.10f - b.R * 0.35f, b.Age / 4f); // warm breath rises, then it cools
            b.V += (goal - b.V) * (1f - Mathf.Exp(-dt * Mathf.Lerp(3.2f, 1.1f, b.R * 2f)));
            b.At += b.V * dt;

            bool wet = WaterSurface.TryGet(b.At, out float level, out _);
            float floor = Island.Ready ? Island.Height(b.At.x, b.At.z) : -100f;
            if (wet && level > floor && b.At.y - b.R * 0.6f < level)
            {
                b.At.y = level;
                b.Dome = true;
                b.Life = Mathf.Max(b.Life, b.Age) + Random.Range(1.5f, 4f);
                b.Beat = 1.8f;
                Fx.Ripple(b.At, b.R * 1.4f, 0.35f);
            }
            else if (b.At.y - b.R < floor + 0.03f)
            {
                if (b.V.y < -0.45f || Random.value < 0.5f) { Pop(i); return; }
                b.At.y = floor + 0.03f + b.R; // it bounces off the grass, once in a while
                b.V.y = Mathf.Abs(b.V.y) * 0.8f + 0.25f;
                b.Beat = 2f;
            }
        }

        void Meet(int i, int j)
        {
            Vector3 d = all[i].At - all[j].At;
            float reach = (all[i].Shown + all[j].Shown) * 0.96f, far2 = d.sqrMagnitude;
            if (far2 >= reach * reach || all[i].Dome != all[j].Dome) return;
            if (((i * 7 + j * 13) & 3) != 0 && !all[i].Held && !all[j].Held)
            {
                int big = all[i].R >= all[j].R ? i : j, small = big == i ? j : i;
                float a = all[big].R, c = all[small].R, v = a * a * a + c * c * c, share = c * c * c / v;
                all[big].At = Vector3.Lerp(all[big].At, all[small].At, share);
                all[big].V = Vector3.Lerp(all[big].V, all[small].V, share);
                all[big].R = Mathf.Min(Mathf.Pow(v, 1f / 3f), 0.62f);
                all[big].Beat = 3.4f;
                all[big].Age *= 0.8f;
                all[small].R = 0f;
                Sfx.Play("mushroom_boing", all[big].At, 0.10f, 2.2f, 14f);
                return;
            }
            float far = Mathf.Sqrt(Mathf.Max(far2, 1e-6f));
            Vector3 way = d / far * ((reach - far) * 0.5f);
            if (!all[i].Held) all[i].At += way;
            if (!all[j].Held) all[j].At -= way;
            float hit = Mathf.Min(0f, Vector3.Dot(all[i].V - all[j].V, d / far));
            all[i].V -= d / (far * 2f) * (hit * 1.6f);
            all[j].V += d / (far * 2f) * (hit * 1.6f);
            if (hit < -0.05f) { all[i].Beat = 1.4f; all[j].Beat = 1.4f; }
        }
    }
}
