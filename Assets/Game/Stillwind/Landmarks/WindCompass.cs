using UnityEngine;

namespace Stillwind
{
    /// <summary>The dial in the village square. One of its six petals lights for every landmark that wakes, and the player is there to
    /// see it: it waits until somebody comes near. The arrow has rusted; the first breath of real wind frees it.
    /// Goes on the wind_compass model (children: petal_1 .. petal_6, arrow).</summary>
    public sealed class WindCompass : MonoBehaviour
    {
        static readonly string[] s_Places = { "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit" }, s_Flags = { "petal_1", "petal_2", "petal_3", "petal_4", "petal_5", "petal_6" };
        static readonly string[] s_Tones = { "stone_tone_1", "stone_tone_2", "stone_tone_3", "stone_tone_4", "stone_tone_5", "stone_tone_5" };
        // the light each landmark sends
        static readonly Color[] s_Lights =
        {
            new Color(1f, 0.80f, 0.36f), new Color(0.40f, 1f, 0.90f), new Color(0.34f, 0.70f, 1f), new Color(0.60f, 1f, 0.45f), new Color(1f, 0.62f, 0.30f), new Color(0.80f, 0.74f, 1f),
        };

        readonly LandmarkInlay[] petals = new LandmarkInlay[6];
        readonly Vector3[] middles = new Vector3[6];
        readonly float[] lit = new float[6], flare = new float[6];
        LandmarkPart arrow;
        LandmarkShine shine;
        float aim, spin, nextPetal, pointUntil = -1f, pointTo;
        int shown;

        /// <summary>How many petals glow.</summary>
        public int Lit => shown;

        void Awake()
        {
            arrow = new LandmarkPart(transform, "arrow", this).Moves(false);
            for (int i = 0; i < 6; i++)
            {
                var p = new LandmarkPart(transform, "petal_" + (i + 1), this);
                petals[i] = new LandmarkInlay(p.Self);
                middles[i] = p.Exists ? p.Pivot + transform.rotation * p.Box.center : transform.position + Quaternion.AngleAxis(60f * i, Vector3.up) * transform.forward * 1.2f;
            }
            shine = new LandmarkShine("Petal light", transform, transform.position + Vector3.up * 0.3f, 6f, 0f, 0.25f);
            var go = new GameObject("Flick");
            go.transform.SetParent(transform, false);
            go.transform.position = arrow.Pivot + Vector3.up * 0.62f;
            go.AddComponent<CompassArrow>().Bind(this);
        }

        void OnEnable() => Progress.Reset += Restore;
        void OnDisable() => Progress.Reset -= Restore;
        void Start() => Restore();
        void OnDestroy() => shine?.Dispose();

        void Restore()
        {
            shown = 0;
            while (shown < Mathf.Min(Progress.WokenCount, 6) && Progress.Has(s_Flags[shown])) shown++;
            for (int i = 0; i < 6; i++) { lit[i] = i < shown ? 1f : 0f; flare[i] = 0f; }
            aim = Progress.WokenCount > 0 ? LandmarkMath.Yaw(Wind.Direction) : LandmarkMath.Yaw(transform.forward) + 24f;
            spin = 0f;
            pointUntil = -1f;
            nextPetal = Time.time + 1.5f;
        }

        // Petals light in the order the landmarks woke, each in the colour of its landmark.
        Color Of(int petal)
        {
            var woken = Progress.Now.woken;
            int l = petal < woken.Count ? woken[petal] : petal;
            return s_Lights[Mathf.Clamp(l, 0, 5)];
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f), now = Time.time;
            var rig = Cam.Rig;
            if (dt <= 0f) return;
            if (rig != null && rig.Camera != null && (rig.Camera.transform.position - transform.position).sqrMagnitude > 130f * 130f) return;
            if (shown < Mathf.Min(Progress.WokenCount, 6) && now > nextPetal && Game.Playing && Player.Exists && (Player.Current.Position - transform.position).sqrMagnitude < 15f * 15f) Light(shown);

            bool all = shown >= 6;
            float bright = 0f;
            for (int i = 0; i < 6; i++)
            {
                lit[i] = Mathf.MoveTowards(lit[i], i < shown ? 1f : 0f, dt * 0.9f);
                flare[i] = LandmarkMath.Damp(flare[i], 0f, 1.5f, dt);
                float wave = all ? 0.5f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(now * 1.5f - i * 1.047f), 4f) : 0f; // all six: light runs round the dial
                petals[i].Set(Of(i), 0.03f + LandmarkMath.Smooth(lit[i]) * (0.75f + 0.08f * Mathf.Sin(now * 1.1f + i) + wave) + 3f * flare[i]);
                bright += lit[i];
            }
            if (shown > 0)
            {
                int last = shown - 1;
                shine.Transform.position = Vector3.Lerp(transform.position, middles[last], Mathf.Clamp01(flare[last] * 3f)) + Vector3.up * (0.25f + 0.5f * flare[last]);
                shine.Set(Of(last), 0.75f * flare[last], 1.1f + 1.4f * flare[last], 2f * flare[last] + 0.16f * bright * (1f - Clock.Daylight));
                if (shine.Light != null) shine.Light.color = Color.Lerp(Of(last), Color.white, 0.6f); // whoever stands on the green petal looked ill
            }
            Turn(dt, now);
        }

        void Light(int i)
        {
            shown = i + 1;
            nextPetal = Time.time + 0.9f;
            flare[i] = 1f;
            Progress.Set(s_Flags[i]);
            Sfx.Play(s_Tones[i], middles[i], 0.6f, i == 5 ? 1.2f : 1f, 40f); // the sixth is a D again, higher up
            Fx.Play(FxKind.GlowBurst, middles[i] + Vector3.up * 0.1f, Vector3.up, 0.8f, Of(i));
            Fx.Play(FxKind.Sparkle, middles[i] + Vector3.up * 0.1f, Vector3.up, 1f);
            spin += 220f;
        }

        /// <summary>A flick of the hand.</summary>
        internal void Flick()
        {
            bool free = Progress.WokenCount > 0;
            spin += free ? 1050f : 560f;
            Sfx.Play(free ? "sail_whoosh" : "wood_creak", arrow.Pivot, free ? 0.4f : 0.5f, free ? 1.7f : 1.4f, 25f);
            Fx.Play(FxKind.WindRing, arrow.Pivot + Vector3.up * 0.15f, Vector3.up, 0.8f);
            string text;
            int next = Nearest();
            if (next >= 0)
            {
                pointTo = LandmarkMath.Yaw(Island.Place(s_Places[next]) - transform.position);
                pointUntil = Time.time + 9f;
                text = Journal.TryGet(s_Places[next], out var page) ? "Still asleep: " + page.Title : null;
            }
            else text = Progress.Now.whaleAwake ? "Every petal glows. The wind is awake." : Progress.AllAwake ? "Every petal glows. Now look up." : null;
            if (text != null) Hud.Screen?.Caption(text, 4f);
        }

        int Nearest()
        {
            int best = -1;
            float least = float.MaxValue;
            for (int i = 0; i < 6 && Island.Ready; i++)
            {
                if (Progress.IsAwake((Landmark)i)) continue;
                float d = Island.FlatDistance(s_Places[i], transform.position);
                if (d >= least) continue;
                least = d;
                best = i;
            }
            return best;
        }

        void Turn(float dt, float now)
        {
            bool free = Progress.WokenCount > 0, points = now < pointUntil;
            float gust = Wind.GustAt(transform.position), goal;
            if (points) goal = pointTo + 1.5f * LandmarkMath.Wander(now * 2f, 3f);
            else if (free) goal = LandmarkMath.Yaw(Wind.Direction) + 20f * gust * LandmarkMath.Wander(now * 0.5f, 3f);
            else goal = LandmarkMath.Yaw(transform.forward) + 24f + 1.6f * LandmarkMath.Wander(now * 1.3f, 3f); // rusted: it only trembles
            float pull = points || free ? 9f : 3f, drag = points || free ? 1.5f : 3.2f;
            spin += (Mathf.DeltaAngle(aim, goal) * pull * Mathf.Clamp01(1.4f - Mathf.Abs(spin) / 420f) - spin * drag) * dt;
            aim = Mathf.Repeat(aim + spin * dt, 360f);
            arrow.Turn(Quaternion.AngleAxis(aim - LandmarkMath.Yaw(transform.forward), Vector3.up));
        }
    }
}
