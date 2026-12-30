using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The great bell above the snow line. One full stroke rolls down the mountain as rings of light, blows the clouds away and
    /// wakes the air along the cliffs. Afterwards it can be rung for the joy of it, and to call the whale.
    /// Goes on the bell_shrine model (children: bell, striker).</summary>
    public sealed class SummitBell : LandmarkSite
    {
        /// <summary>Raised on every full stroke. The weather clears the sky on it.</summary>
        public static event Action Rung;

        const float Strong = 0.55f, Reach = 330f, RingSeconds = 10.5f, Between = 0.9f;
        static readonly int Color_ = Shader.PropertyToID("_Color"), Radius_ = Shader.PropertyToID("_Radius"), Width_ = Shader.PropertyToID("_Width"), Height_ = Shader.PropertyToID("_Height"),
            Blow_ = Shader.PropertyToID("_Blow"), Bell_ = Shader.PropertyToID("_Bell"), Power_ = Shader.PropertyToID("_Power");
        static readonly Color s_Note = new Color(0.58f, 1f, 0.90f);

        sealed class Tone
        {
            public MeshRenderer On;
            public Material Look;
            public bool Sounds;
            public float Age, Power; // the age starts below 0 for the later rings of a stroke
        }

        LandmarkPart bell, log;
        BellStriker striker;
        readonly List<MeshRenderer> bronze = new List<MeshRenderer>();
        Material ringing;
        LandmarkMotes mist;
        RisingAir air;
        LandmarkGust gust;
        readonly Tone[] tones = new Tone[8];
        float blowAge = 9f, blow, struckAt = -10f;

        public override Landmark Id => Landmark.SummitBell;
        protected override string Page => "summit";
        protected override float StirRange => 75f;
        protected override bool AtWork => striker.Held;
        /// <summary>The log on its ropes, for the test bot.</summary>
        public BellStriker Striker => striker;
        Vector3 Middle => bell.Exists ? bell.Pivot + Vector3.down * 1.15f : transform.position + Vector3.up * 2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Rung = null;

        protected override void Build()
        {
            bell = new LandmarkPart(transform, "bell", this).Moves(false);
            log = new LandmarkPart(transform, "striker", this).Moves(false);
            Solid();
            Bronze();
            var go = new GameObject("Striker rope");
            go.transform.SetParent(transform, false);
            striker = go.AddComponent<BellStriker>();
            striker.Bind(this, log, bell);

            var whole = new Bounds(new Vector3(0f, -60f, 0f), new Vector3(2f * Reach + 60f, 420f, 2f * Reach + 60f));
            for (int i = 0; i < tones.Length; i++)
            {
                var look = LandmarkFx.Make("SoundRing");
                tones[i] = new Tone { Look = look, On = LandmarkFx.Show("Tone", transform, LandmarkFx.Ring, look, whole) };
                tones[i].On.transform.rotation = Quaternion.identity;
                tones[i].On.enabled = false;
            }
            mist = new LandmarkMotes("Mist on the summit", transform, transform.position + Vector3.down * 5f, 26, MoteShape.Puff, new Vector3(64f, 9f, 64f), true, 26f)
                .Paint(new Color(0.96f, 0.98f, 1f, 0.17f), new Color(0.84f, 0.90f, 0.98f, 0.12f)).Live(17f, 9f, 17f, 1.25f, 1f, 420f)
                .Move(new Vector3(0f, 0.12f, 0f), 0.5f, 0f, 0f, 1.4f);
            Updrafts.Place(transform);
            air = new RisingAir(transform);
            Flags();
        }

        // The bell swings and is left out of the physics. An eight-sided block that hangs still stands in for it, or one could walk into the bell.
        void Solid()
        {
            if (!bell.Exists) return;
            const float half = 0.8f, top = -0.35f, rim = -1.99f; // metres from its axis, and below the hook it hangs on
            for (int i = 0; i < 4; i++)
            {
                var side = new GameObject("col_bell");
                side.transform.SetParent(transform, false);
                side.transform.SetPositionAndRotation(bell.Pivot + Vector3.up * ((top + rim) * 0.5f), transform.rotation * Quaternion.Euler(0f, 45f * i, 0f));
                side.AddComponent<BoxCollider>().size = new Vector3(2f * half, top - rim, 2f * half * Mathf.Tan(22.5f * Mathf.Deg2Rad));
            }
        }

        // The bell a second time, for the light that runs over it when it is struck.
        void Bronze()
        {
            ringing = LandmarkFx.Make("Ringing");
            if (ringing == null || !bell.Exists) return;
            ringing.SetVector(Bell_, new Vector4(bell.Pivot.x, bell.Pivot.z, bell.Pivot.y - 1.99f, 1.75f));
            foreach (var f in bell.Self.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.name.StartsWith("col_")) continue;
                var looks = new Material[f.sharedMesh.subMeshCount];
                for (int i = 0; i < looks.Length; i++) looks[i] = ringing;
                var on = LandmarkFx.Show("Light on the bronze", f.transform, f.sharedMesh, ringing, f.sharedMesh.bounds);
                on.sharedMaterials = looks;
                on.enabled = false;
                bronze.Add(on);
            }
        }

        // A soft touch does not put out the light of a strong one.
        void Glow(float power)
        {
            if (power < blow * Mathf.Exp(-1.1f * blowAge)) return;
            blow = power;
            blowAge = 0f;
        }

        void Shine(float dt)
        {
            blowAge += dt;
            bool on = ringing != null && blowAge < 6f && blow > 0f;
            foreach (var r in bronze) if (r.enabled != on) r.enabled = on;
            if (!on) return;
            Vector3 at = bell.Pivot + LandmarkMath.Flat(log.Pivot - bell.Pivot).normalized * 0.70f + Vector3.down * 1.4f;
            ringing.SetVector(Blow_, new Vector4(at.x, at.y, at.z, blowAge));
            ringing.SetFloat(Power_, blow);
        }

        struct Line { public float X, Z, Bearing, Far, High; public bool Cairn; }

        // Lines of flags from three of the posts to what stands around the shrine (tools/world/dress_island.py). The fourth post is where the
        // trail arrives, and stays free. They hang still until the wind wakes up.
        static readonly Line[] s_Flags =
        {
            new Line { X = 1f, Z = 1f, Bearing = 20f, Far = 8.3f, High = 0.72f, Cairn = true },
            new Line { X = 1f, Z = -1f, Bearing = 120f, Far = 8.4f, High = 0.72f }, // the cairn that is there already
            new Line { X = -1f, Z = -1f, Bearing = 175f, Far = 7.4f, High = 0.79f }, // the knob of a stone lantern
        };

        void Flags()
        {
            const float post = 2.6f, high = 3.05f; // the upper brass ring of a post
            foreach (var l in s_Flags)
            {
                Vector3 top = transform.TransformPoint(new Vector3(l.X * post, high, l.Z * post)), foot = transform.position + LandmarkMath.FromYaw(l.Bearing) * l.Far;
                if (Island.Ready) foot = Island.Ground(foot);
                if (l.Cairn) LandmarkPart.MakeSolid(Bank.Spawn("cairn", foot + Vector3.down * 0.04f, Quaternion.Euler(0f, 77f, 0f), transform));
                Vector3 end = foot + Vector3.up * l.High, line = end - top;
                float length = line.magnitude;
                if (length < 2f || length > 9f) continue;
                Vector3 across = Vector3.Cross(line, Vector3.up).normalized;
                var flags = Bank.Spawn("bunting", (top + end) * 0.5f, Quaternion.LookRotation(across, Vector3.Cross(across, line)), transform);
                if (flags != null) flags.transform.localScale = Vector3.one * (length / 5.02f); // the model hangs between two points this far apart
            }
        }

        protected override void Settle(bool awake)
        {
            Updrafts.Awake = awake;
            striker.Settle();
            blow = 0f;
            foreach (var t in tones) t.Sounds = t.On.enabled = false;
            mist.Amount = awake ? 0f : 1f;
            air.Quiet();
        }

        protected override void OnWake()
        {
            Updrafts.Awake = true;
            if (Time.time - struckAt < 0.5f) return;
            striker.Knock(1f); // woken without a hand on the rope
            Toll(1f);
        }

        /// <summary>The log has met the bronze. power: 0 a touch .. 1 the full swing.</summary>
        internal void Struck(float power)
        {
            struckAt = Time.time;
            Toll(power);
            if (IsAwake) return;
            if (power >= Strong) WakeUp();
            else Hud.Screen?.Hint("Pull the log back further, then let go.", 3.5f); // also without tips: they have rung it, and nothing happens
        }

        bool Rolling { get { foreach (var t in tones) if (t.Sounds) return true; return false; } }

        // A ring that is not on its way, or the one that has gone furthest and is almost gone.
        Tone Silent()
        {
            Tone oldest = tones[0];
            foreach (var t in tones)
            {
                if (!t.Sounds) return t;
                if (t.Age > oldest.Age) oldest = t;
            }
            return oldest;
        }

        void Toll(float power)
        {
            bool strong = power >= Strong;
            var at = Middle;
            Sfx.Play("great_bell", at, 0.18f + 0.82f * power * power, 1f, 70f + 330f * power);
            Cam.Rig?.Shake(0.04f + 0.24f * power, 0.3f + 0.6f * power);
            Fx.Play(FxKind.WindRing, transform.position + Vector3.up * 0.7f, Vector3.up, 1f + 2.5f * power); // over the floor: at the height of the eyes it is a flat band
            Fx.Play(FxKind.Dust, bell.Pivot, Vector3.down, 0.6f + power);
            for (int i = 0; i < (strong ? 4 : 1); i++) // snow shaken from the roof
                Fx.Play(FxKind.Snow, transform.position + transform.rotation * (Quaternion.Euler(0f, 90f * i, 0f) * new Vector3(0f, 4f, 3.9f)), Vector3.down, 0.7f + 1.3f * power);
            Glow(0.25f + 0.75f * power);
            int rings = !strong ? 1 : Rolling ? 2 : 4; // a second stroke joins the rings of the first
            for (int i = 0; i < rings; i++)
            {
                var t = Silent();
                t.Sounds = true;
                t.Age = -Between * i;
                t.Power = strong ? 1f - 0.17f * i : 0.35f * power;
            }
            if (!strong) return;
            Rung?.Invoke();
        }

        protected override void Stir()
        {
            // The wind touches it, and it hums so low that one feels it more than hears it.
            striker.Knock(0.18f);
            Glow(0.20f);
            Sfx.Play("great_bell", Middle, 0.09f, 1f, 95f);
            Fx.Play(FxKind.Snow, transform.position + transform.rotation * new Vector3(0f, 4f, 3.9f), Vector3.down, 0.9f);
        }

        protected override void Tick(float dt)
        {
            if (Distance < 260f || striker.Moving > 1f) striker.Swing(dt);
            Shine(dt);
            foreach (var t in tones) Roll(t, dt);
            float veil = IsAwake ? 0f : 1f;
            if (mist.Amount != veil) mist.Amount = Mathf.MoveTowards(mist.Amount, veil, dt * 0.36f);
            if (IsAwake && Since > 14f && Distance < 90f) Answer(gust.Feel(transform.position + Vector3.up * 4f, dt, 16f, 28f));
            air.Tick(dt);
        }

        // Awake, the mountain breathes: a gust whirls snow off the roof, and the great bell murmurs in it.
        void Answer(float k)
        {
            if (k <= 0f) return;
            striker.Knock(0.05f + 0.10f * k);
            Glow(0.10f + 0.12f * k);
            Sfx.Play("great_bell", Middle, 0.04f + 0.05f * k, 1f, 80f);
            Sfx.Play("ice_wind_gust", transform.position + Vector3.up * 5f, 0.18f + 0.2f * k, 1.15f, 70f);
            var with = (Wind.Direction + Vector3.up * 0.25f).normalized;
            for (int i = 0; i < 3; i++)
                Fx.Play(FxKind.Snow, transform.position + transform.rotation * (Quaternion.Euler(0f, 120f * i + 60f * UnityEngine.Random.value, 0f) * new Vector3(0f, 4.4f, 3.6f)), with, 1.2f + k);
            Fx.Play(FxKind.WindRing, transform.position + Vector3.up * 0.7f, Vector3.up, 1.6f + 1.4f * k);
        }

        void Roll(Tone t, float dt)
        {
            if (!t.Sounds) return;
            t.Age += dt;
            float k = t.Age / RingSeconds;
            if (k >= 1f) { t.Sounds = t.On.enabled = false; return; }
            if (k <= 0f || t.Look == null) { t.On.enabled = false; return; }
            t.On.enabled = true;
            float radius = 3f + Reach * (0.55f * k + 0.45f * LandmarkMath.EaseOut(k));
            t.Look.SetFloat(Radius_, radius);
            t.Look.SetFloat(Width_, 4f + 7f * Mathf.Sqrt(k));
            t.Look.SetFloat(Height_, 0.5f + 1.6f * Mathf.Sqrt(k)); // a wave to wade through, not a wall
            t.Look.SetColor(Color_, new Color(s_Note.r, s_Note.g, s_Note.b, 1.15f * t.Power * LandmarkMath.Span(radius, 10f, 26f) * (1f - k)));
        }

        private protected override void Shoot(LandmarkFilm film)
        {
            Vector3 at = Middle, across = LandmarkMath.Flat(transform.right).normalized, home = Island.Ready ? Island.Place("stones") : transform.position + Vector3.back * 200f;
            var down = LandmarkMath.Flat(home - at).normalized;
            var side = Vector3.Cross(Vector3.up, down);
            // the log still swinging, the bell singing
            film.Around(at + LandmarkMath.Flat(log.Pivot - bell.Pivot) * 0.3f, LandmarkMath.Yaw(across), 6.2f, 0.1f, 2.3f, 52f, 18f, 0.10f, null, 4f).Rest(0f);
            // the note runs down the mountain
            film.Glide(at - down * 11f + side * 10f + Vector3.up * 12f, at - down * 16f + side * 13f + Vector3.up * 23f, at + down * 45f + Vector3.down * 32f, at + down * 130f + Vector3.down * 68f, 3.4f, 60f, 56f, null, 3f);
            // and comes past whoever stands in the meadow
            // the peak stands to the right of the middle: further that way hangs the front end of the sleeping rock island, and it is no part of this story yet
            Vector3 low = at + down * 205f, high = at + down * 190f, aim = at + side * 42f;
            low.y = (Island.Ready ? Island.Height(low) : 20f) + 5f;
            high.y = (Island.Ready ? Island.Height(high) : 20f) + 12f;
            film.Glide(low, high, aim + Vector3.down * 26f, aim + Vector3.down * 6f, 4.1f, 46f, 40f, "One note, and the sky cleared.", 4f);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            mist?.Dispose();
            air?.Dispose();
            if (ringing != null) Destroy(ringing);
            foreach (var t in tones) if (t != null && t.Look != null) Destroy(t.Look);
        }
    }
}
