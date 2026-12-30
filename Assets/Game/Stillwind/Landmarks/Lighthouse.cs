using UnityEngine;

namespace Stillwind
{
    /// <summary>The dark lighthouse. Its lamp spits, catches, and the heavy lens begins to turn; two arms of light sweep the haze, strong
    /// at night and a mere shimmer by day. Far out, boats see it. Goes on the lighthouse model (children: lamp, ignite).</summary>
    public sealed class Lighthouse : LandmarkSite
    {
        const float Catch = 1.25f, Turning = 21f, BeamLength = 340f;
        static readonly int Color_ = Shader.PropertyToID("_Color"), Length_ = Shader.PropertyToID("_Length"), Near_ = Shader.PropertyToID("_Near"), Wide_ = Shader.PropertyToID("_Wide"), Haze_ = Shader.PropertyToID("_Haze"),
            Lamp_ = Shader.PropertyToID("_Lamp"), Face_ = Shader.PropertyToID("_Face"), Cover_ = Shader.PropertyToID("_Cover");
        static readonly Color s_Lamp = new Color(1f, 0.80f, 0.46f), s_Beam = new Color(1f, 0.90f, 0.68f);

        LandmarkPart lamp;
        LampWheel wheel;
        LandmarkInlay lens;
        LandmarkShine flash;
        Material haze, glass, bare;
        readonly Transform[] arms = new Transform[2];
        readonly MeshRenderer[] beams = new MeshRenderer[2];
        readonly Light[] spots = new Light[2];
        Sailboats boats;
        WindingStair stair;
        float turn, speed, burn, spark, sparkAt = -10f;
        bool caught;

        public override Landmark Id => Landmark.Lighthouse;
        protected override string Page => "lighthouse";
        protected override float StirRange => 95f;
        protected override bool AtWork => wheel.Held;
        /// <summary>The hand wheel on the gallery, for the test bot.</summary>
        public LampWheel Wheel => wheel;
        /// <summary>The boats that sail once the lamp burns.</summary>
        public Sailboats Boats => boats;
        Vector3 Lamp => lamp.Exists ? lamp.Pivot : transform.position + transform.up * 22f;

        protected override void Build()
        {
            lamp = new LandmarkPart(transform, "lamp", this).Moves(false);
            lens = new LandmarkInlay(lamp.Self, "glow", "glass_warm");
            Glass();
            flash = new LandmarkShine("Lamp light", transform, Lamp, 16f, 0f, 0.16f, 0.9f, 0.85f);

            haze = LandmarkFx.Make("Beam");
            if (haze != null)
            {
                haze.SetFloat(Length_, BeamLength);
                haze.SetFloat(Near_, 0.42f);
                haze.SetFloat(Wide_, 15f);
                haze.SetFloat(Haze_, 0.6f);
            }
            for (int i = 0; i < 2; i++)
            {
                beams[i] = LandmarkFx.Show("Beam", transform, LandmarkFx.Tube, haze, new Bounds(new Vector3(0f, 0f, BeamLength * 0.5f), new Vector3(52f, 52f, BeamLength)));
                beams[i].enabled = false;
                arms[i] = beams[i].transform;
                arms[i].position = Lamp;
                // The real light starts outside the gallery, so it never burns whoever stands there.
                var go = new GameObject("Spot");
                go.transform.SetParent(arms[i], false);
                go.transform.localPosition = new Vector3(0f, 0f, 6.5f);
                go.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                var l = spots[i] = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = s_Beam;
                l.range = 330f;
                l.spotAngle = 27f;
                l.innerSpotAngle = 9f;
                l.shadows = LightShadows.None;
                l.enabled = false;
            }

            var knob = new GameObject("Hand wheel");
            knob.transform.SetParent(transform, false);
            wheel = knob.AddComponent<LampWheel>();
            wheel.Bind(this, new LandmarkPart(transform, "ignite", this).Moves(false));

            boats = new GameObject("Sailboats").AddComponent<Sailboats>();
            stair = WindingStair.Add(transform.position, 2.3f, 5.3f, 22f);
        }

        // The glass of the lamp is drawn once more by its own shader: a flame behind rings of glass instead of one flat glow.
        void Glass()
        {
            glass = LandmarkFx.Make("Lens");
            if (glass == null || !lamp.Exists) return;
            glass.SetVector(Lamp_, Lamp);
            bare = new Material(glass) { hideFlags = HideFlags.DontSave };
            bare.SetFloat(Cover_, 0f);
            foreach (var f in lamp.Self.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = f.GetComponent<MeshRenderer>();
                if (r == null || f.sharedMesh == null) continue;
                var looks = r.sharedMaterials;
                bool any = false;
                for (int i = 0; i < looks.Length; i++)
                {
                    bool shines = looks[i] != null && (looks[i].name.Contains("glass_warm") || looks[i].name.Contains("glow"));
                    any |= shines;
                    looks[i] = shines ? glass : bare;
                }
                if (any) LandmarkFx.Show("Lens", f.transform, f.sharedMesh, glass, f.sharedMesh.bounds).sharedMaterials = looks;
            }
        }

        protected override void Settle(bool awake)
        {
            caught = awake;
            burn = awake ? 1f : 0f;
            spark = 0f;
            speed = awake ? Turning : 0f;
            turn = 0f;
            wheel.Settle(awake);
            boats.Set(awake, false);
        }

        protected override string Remark => Clock.Daylight > 0.45f ? "It is awake. Look again at night, then it shines best." : base.Remark;

        protected override void OnWake()
        {
            caught = false;
            wheel.Settle(true);
            Player.Current?.LookAt(Lamp, 5f);
            Sputter(0.7f);
        }

        /// <summary>A spit of flame that does not last.</summary>
        internal void Sputter(float strength)
        {
            spark = strength;
            sparkAt = Time.time;
            Sfx.Play("lantern_light", Lamp, 0.3f + 0.4f * strength, AudioMath.Up(strength > 0.6f ? 0 : 5), 60f);
            Fx.Play(FxKind.Embers, Lamp, Vector3.up, 0.6f + strength);
        }

        protected override void Stir()
        {
            // Something glints behind the dark glass.
            spark = 0.3f;
            sparkAt = Time.time;
            Fx.Play(FxKind.Sparkle, Lamp + LandmarkMath.Flat(Eye - Lamp).normalized * 0.9f, Vector3.up, 1.6f);
            Sfx.Play("wood_creak", Lamp + Vector3.down * 2f, 0.4f, 1.25f, 75f);
        }

        static Vector3 Eye => Cam.Rig != null && Cam.Rig.Camera != null ? Cam.Rig.Camera.transform.position : Player.Exists ? Player.Current.Position : Vector3.zero;

        protected override void Tick(float dt)
        {
            float now = Time.time;
            if (IsAwake)
            {
                if (!caught && Since > Catch)
                {
                    caught = true;
                    Sfx.Play("lantern_light", Lamp, 1f, AudioMath.Up(-5), 110f);
                    Fx.Play(FxKind.GlowBurst, Lamp, Vector3.up, 3f, new Color(1f, 0.52f, 0.18f)); // redder than the lamp: over a blue night its own colour turns green
                    Fx.Play(FxKind.Embers, Lamp, Vector3.up, 2f);
                    boats.Set(true, true);
                }
                if (caught)
                {
                    burn = LandmarkMath.Damp(burn, 1f, 2.2f, dt);
                    if (Since > Catch + 0.5f) speed = LandmarkMath.Damp(speed, Turning, 0.42f, dt); // the lens weighs a ton
                }
                turn = Mathf.Repeat(turn + speed * dt, 360f);
            }
            lamp.Turn(Quaternion.AngleAxis(turn, Vector3.up));

            // what the lamp gives: a steady flame, or a spit that flickers and dies
            float age = now - sparkAt, spit = age < 1.6f ? spark * Mathf.Exp(-age * 3f) * (0.55f + 0.45f * Mathf.Sin(age * 39f) * Mathf.Sin(age * 23f + 1f)) : 0f;
            float flame = Mathf.Max(burn * (0.97f + 0.03f * LandmarkMath.Wander(now * 3f, 9f)), spit), night = 1f - Clock.Daylight;
            float show = IsAwake ? 1f - LandmarkMath.Span(Since, 9f, 14f) : 0f; // while it is new it shines even at noon
            float hot = flame * Mathf.Lerp(1.2f, 2.4f, Mathf.Max(night, show * 0.7f));
            if (glass == null) lens.Set(s_Lamp, hot);
            else
            {
                glass.SetColor(Color_, new Color(s_Lamp.r, s_Lamp.g, s_Lamp.b, hot));
                glass.SetVector(Face_, LandmarkMath.FromYaw(LandmarkMath.Yaw(transform.forward) + turn));
            }

            float strength = burn * Mathf.Max(Mathf.Lerp(0.02f, 0.55f, night) + 0.16f * Clock.Golden * (1f - night), 0.08f * show); // against a bright sky lit haze is only a smear
            bool on = strength > 0.004f && haze != null;
            if (on) haze.SetColor(Color_, new Color(s_Beam.r, s_Beam.g, s_Beam.b, strength));
            Vector3 toEye = Eye - Lamp;
            float meets = 0f, facing = LandmarkMath.Yaw(transform.forward) + turn;
            for (int i = 0; i < 2; i++)
            {
                float yaw = facing + 180f * i;
                arms[i].rotation = Quaternion.Euler(1.2f, yaw, 0f);
                if (beams[i].enabled != on) beams[i].enabled = on;
                if (caught && night > 0.35f && Since > 16f) boats.Swept(Lamp, yaw);
                LandmarkFx.Dim(spots[i], burn * Mathf.Max(night, 0.25f * show) * 26000f);
                float off = Mathf.DeltaAngle(yaw, LandmarkMath.Yaw(toEye)) / 5f;
                meets = Mathf.Max(meets, Mathf.Exp(-off * off)); // the moment it looks at you
            }
            float far = Mathf.Clamp01(toEye.magnitude / 90f);
            flash.Set(s_Lamp, flame * (0.42f + 0.30f * night + meets * (0.5f + 1.1f * night)), 5.2f + (3f + 13f * meets * (0.35f + 0.65f * night)) * far, flame * (1.5f + 5f * night));
        }

        private protected override void Shoot(LandmarkFilm film)
        {
            Vector3 at = Lamp, front = LandmarkMath.Flat(transform.forward).normalized, side = Vector3.Cross(Vector3.up, front);
            // the lamp behind whoever lit it
            film.Glide(at + front * 7.4f + side * 3.4f + Vector3.up * 0.1f, at + front * 6.6f + side * 4.4f + Vector3.up * 0.8f, at + Vector3.down * 0.5f, at, 2.7f, 48f, 44f);
            // the tower against the sky, both arms reaching out
            film.Around(at, LandmarkMath.Yaw(front) - 38f, 34f, -7f, 3.1f, 56f, 20f, 0.05f, null, 6f);
            // and those who were waiting for it
            Vector3 boat = LandmarkMath.FromYaw(144f) * 440f, out_ = LandmarkMath.Flat(boat - at).normalized, aside = Vector3.Cross(Vector3.up, out_);
            film.Glide(at - out_ * 11f + aside * 5f + Vector3.up * 3.4f, at - out_ * 7f + aside * 7f + Vector3.up * 4.6f, at + out_ * 90f + Vector3.down * 20f, boat + Vector3.up * 4f, 4.4f, 54f, 40f, "Far out, somebody saw it.");
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            flash?.Dispose();
            WindingStair.Remove(stair);
            foreach (var m in new[] { haze, glass, bare }) if (m != null) Destroy(m);
            if (boats != null) Destroy(boats.gameObject);
        }
    }
}
