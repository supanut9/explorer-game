using UnityEngine;

namespace Stillwind
{
    /// <summary>A patch of dandelions. Running, landing and gliding low through it sends the seeds up, and so does a good breath:
    /// three in a row turn all of them into a whirl. Bald heads grow back, first yellow, then white. Put it on an empty spot in the grass.</summary>
    [DisallowMultipleComponent]
    public sealed class Dandelions : Thing
    {
        const int Count = 240, Most = 900;
        [Tooltip("Metres from the middle to the edge.")] public float radius = 7f;

        struct Head { public Vector3 At; public float Tall, State, Wait; public bool Yellow; }
        /// <summary>A push of air that runs outward, all round or only ahead.</summary>
        struct Wave { public Vector3 From, Way; public float Front, Reach, Speed, Open, Power; }

        static readonly int Heads_ = Shader.PropertyToID("_Heads");
        static readonly string[] s_Notes = { "handpan_1", "handpan_2", "handpan_3", "handpan_4", "handpan_5", "handpan_6", "handpan_7", "handpan_8" };
        static ParticleSystem s_Seeds;
        static ParticleSystem.Particle[] s_Flying;

        readonly Head[] heads = new Head[Count];
        readonly Wave[] waves = new Wave[6];
        readonly Vector4[] states = new Vector4[Count / 4 + 4];
        MaterialPropertyBlock block;
        MeshRenderer look;
        Mesh mesh;
        Vector3 whirlAt;
        float breathAt = -100f, whirl, fall, noteAt, drift, blowWind, treadAt;
        int breath, pick = -1, full;
        bool changed, air, told;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => s_Seeds = null;

        public override string Prompt => "Blow the seeds away";
        public override float Range => 1.7f;
        public override bool Regarded => false;
        public override bool Available => base.Available && (look == null || pick >= 0);
        public override Vector3 Focus => pick >= 0 ? heads[pick].At + Vector3.up * (heads[pick].Tall + 0.05f) : transform.position + Vector3.up * 0.5f;
        protected internal override float WakeRadius => radius + 70f;

        protected internal override void WokeUp()
        {
            if (look == null) Sow();
            if (look != null) look.enabled = true;
        }

        protected internal override void FellAsleep()
        {
            if (look != null) look.enabled = false;
            for (int i = 0; i < waves.Length; i++) waves[i].Reach = 0f;
            whirl = 0f;
        }

        protected internal override void StartOver()
        {
            for (int i = 0; i < waves.Length; i++) waves[i].Reach = 0f;
            whirl = 0f;
            breath = 0;
            told = false;
            for (int i = 0; i < Count; i++) { heads[i].State = heads[i].Yellow ? 1.5f : heads[i].Wait < -1f ? 0f : 1f; if (heads[i].Wait > 0f) heads[i].Wait = 0f; }
            changed = true;
            if (s_Seeds != null) s_Seeds.Clear();
        }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }

        // ---------------------------------------------------------------- the patch
        void Sow()
        {
            var paint = PlayMesh.Look("Dandelion");
            if (paint == null || !Island.Ready) return;
            var root = new Vector3[Count * 10];
            var uv = new Vector2[Count * 10];
            var info = new Vector4[Count * 10];
            var t = new int[Count * 18];
            var rng = new Unity.Mathematics.Random((uint)Mathf.Abs(transform.position.x * 31f + transform.position.z * 7f) + 11u);
            Vector3 middle = transform.position;
            int k = 0;
            for (int i = 0; i < Count; i++)
            {
                float a = i * 2.39996f, r = radius * Mathf.Sqrt((i + 0.5f) / Count);
                var p = middle + new Vector3(Mathf.Cos(a) * r + rng.NextFloat(-0.5f, 0.5f), 0f, Mathf.Sin(a) * r + rng.NextFloat(-0.5f, 0.5f));
                p.y = Island.Height(p.x, p.z);
                float seed = rng.NextFloat(), tall = rng.NextFloat(0.34f, 0.62f) * (1f - 0.25f * r / radius);
                bool grows = Island.Surface(p.x, p.z) == GroundKind.Grass && Island.Walkable(p.x, p.z) && WaterSurface.Depth(p) < -0.1f;
                heads[i] = new Head { At = p, Tall = tall, Yellow = grows && i % 7 == 3, State = !grows ? 0f : i % 7 == 3 ? 1.5f : 1f, Wait = grows ? 0f : -100f };
                Vector3 local = p - middle;
                if (!grows) { local.y -= 3f; tall = 0.1f; }
                int b = i * 10;
                for (int q = 0; q < 10; q++)
                {
                    bool stem = q < 6;
                    root[b + q] = local;
                    uv[b + q] = stem ? new Vector2((q & 1) * 2f - 1f, (q >> 1) * 0.5f) : new Vector2(((q - 6) & 1) * 2f - 1f, ((q - 6) >> 1) * 2f - 1f);
                    info[b + q] = new Vector4(i, stem ? 0f : 1f, tall, seed);
                }
                for (int q = 0; q < 3; q++)
                {
                    int c = b + (q == 2 ? 6 : q * 2);
                    t[k++] = c; t[k++] = c + 2; t[k++] = c + 1; t[k++] = c + 1; t[k++] = c + 2; t[k++] = c + 3;
                }
            }
            mesh = new Mesh { name = "Dandelions", vertices = root, uv = uv, triangles = t };
            mesh.SetUVs(1, info);
            mesh.RecalculateBounds();
            var box = mesh.bounds;
            box.Expand(new Vector3(1f, 2.4f, 1f));
            mesh.bounds = box;
            mesh.UploadMeshData(true);
            look = PlayMesh.Show("Dandelions", mesh, paint, transform);
            look.transform.SetPositionAndRotation(middle, Quaternion.identity);
            block = new MaterialPropertyBlock();
            changed = true;
        }

        // ---------------------------------------------------------------- a breath
        public override void Interact(IPlayer player)
        {
            breath = Time.time - breathAt < 4.5f ? breath % 3 + 1 : 1;
            breathAt = Time.time;
            Vector3 at = Focus, way = Flat(at - player.Position);
            way = way.sqrMagnitude > 0.02f ? way.normalized : player.Forward;
            player.LookAt(at + way, 1f);
            player.Reach(at);
            Blow(player.Position - way * 0.3f, way, 2.6f + 2.2f * breath, 5.5f + breath, breath == 3 ? -1f : 0.45f, 0.75f + 0.25f * breath);
            Sfx.Play("sail_whoosh", at, 0.28f + 0.12f * breath, 1.5f - 0.15f * breath, 26f);
            if (breath < 3) return;
            whirl = 3.2f;
            whirlAt = player.Position;
            Fx.Play(FxKind.WindRing, player.Position + Vector3.up * 0.4f, Vector3.up, 1.6f);
            Sfx.Play("bloom", player.Position, 0.5f, AudioMath.Up(5), 30f);
        }

        void Blow(Vector3 from, Vector3 way, float reach, float speed, float open, float power)
        {
            int k = 0;
            for (int i = 1; i < waves.Length; i++) if (waves[i].Reach < waves[k].Reach) k = i;
            waves[k] = new Wave { From = from, Way = way, Reach = reach, Speed = speed, Open = open, Power = power };
        }

        // ---------------------------------------------------------------- every frame
        protected override void Tick(float dt)
        {
            if (look == null) return;
            for (int w = 0; w < waves.Length; w++) if (waves[w].Reach > 0f) Run(ref waves[w], dt);
            pick = -1;
            if (Player.Exists)
            {
                var p = Player.Current;
                if (Flat(p.Position - transform.position).sqrMagnitude < (radius + 6f) * (radius + 6f)) Brush(p, dt);
                else { air = false; if (heads[0].State > 0.5f) pick = 0; }
            }
            Grow(dt);
            Drift(dt);
            if (whirl > 0f) Whirl(dt);
            if (!changed) return;
            changed = false;
            for (int i = 0; i < Count; i++) states[i >> 2][i & 3] = heads[i].State;
            block.SetVectorArray(Heads_, states);
            look.SetPropertyBlock(block);
        }

        void Run(ref Wave w, float dt)
        {
            float before = w.Front;
            w.Front += w.Speed * dt * (1.25f - 0.6f * w.Front / w.Reach);
            float left = 1f - w.Front / w.Reach;
            for (int i = 0; i < Count; i++)
            {
                if (heads[i].State <= 0.02f || heads[i].State > 1f) continue;
                Vector3 d = Flat(heads[i].At - w.From);
                float far = d.magnitude;
                if (far < before || far >= w.Front || far > 0.5f && Vector3.Dot(d, w.Way) < w.Open * far) continue;
                Vector3 push = (far > 0.05f ? d / far : w.Way) * (1.2f + 2.4f * left) * w.Power;
                Let(i, push, Mathf.Clamp01((0.45f + 0.7f * left) * w.Power));
                Sing(heads[i].At, w.Front / w.Reach);
            }
            if (Time.time > treadAt && w.Open > 0f) { treadAt = Time.time + 0.06f; Fx.Trample(Island.Ground(w.From + w.Way * w.Front), 1.1f, 0.3f * left); }
            if (w.Front >= w.Reach) w.Reach = w.Front = 0f;
        }

        // Whoever moves through the patch: feet, a landing, the wing overhead.
        void Brush(IPlayer p, float dt)
        {
            Vector3 feet = p.Position, v = p.Velocity, flat = Flat(v);
            float speed = flat.magnitude, high = feet.y - Island.Height(feet.x, feet.z);
            bool gliding = p.State == MoveState.Glide && high < 5f, foot = p.State == MoveState.Ground;
            if (p.State == MoveState.Air) { air = true; fall = Mathf.Min(fall, v.y); }
            else if (air)
            {
                air = false;
                if (foot && fall < -5f && high < 0.6f)
                {
                    float hard = Mathf.Clamp01(-fall / 16f);
                    Blow(feet, p.Forward, 1.6f + 4.5f * hard, 7f, -1f, 0.7f + 0.5f * hard);
                    Sfx.Play("leaves_shake", feet, 0.3f + 0.3f * hard, 1.5f * Vary(), 24f);
                }
                fall = 0f;
            }
            float reach = gliding ? 2.4f - high * 0.25f : foot && speed > 2.6f ? 0.34f + speed * 0.05f : 0f, best = 9f;
            full = 0;
            for (int i = 0; i < Count; i++)
            {
                float state = heads[i].State;
                if (state <= 0.02f || state > 1f) continue;
                Vector3 d = Flat(heads[i].At - feet);
                float far2 = d.sqrMagnitude;
                if (reach > 0f && far2 < reach * reach)
                {
                    Let(i, flat * (gliding ? 0.30f : 0.42f) + (far2 > 0.001f ? d.normalized * 0.8f : Vector3.zero), gliding ? 0.6f : 1f);
                    Sing(heads[i].At, Mathf.Repeat(i * 0.618f, 1f));
                    if (Time.time > drift) { drift = Time.time + 0.16f; Sfx.Play("leaves_shake", heads[i].At, 0.12f, 1.9f * Vary(0.12f), 14f); }
                    continue;
                }
                if (state < 0.5f) continue;
                full++;
                if (far2 >= best) continue;
                best = far2;
                pick = i;
            }
            if (full > 6 || told) { if (full > 150) told = false; return; }
            told = true;
            Hud.Screen?.Hint("No seeds left. Give them a minute.", 4f);
        }

        void Let(int i, Vector3 push, float share)
        {
            float gone = Mathf.Min(share, heads[i].State);
            heads[i].State -= gone;
            if (heads[i].State < 0.08f) { gone += heads[i].State; heads[i].State = 0f; heads[i].Wait = Random.Range(26f, 55f); }
            changed = true;
            Puff(heads[i].At + Vector3.up * heads[i].Tall, push, Mathf.CeilToInt(gone * 6f));
        }

        void Sing(Vector3 at, float how)
        {
            if (Time.time < noteAt) return;
            noteAt = Time.time + 0.08f;
            Sfx.Play(s_Notes[Mathf.Clamp((int)(how * s_Notes.Length), 0, s_Notes.Length - 1)], at, 0.13f, 2f, 22f);
        }

        void Grow(float dt)
        {
            for (int i = 0; i < Count; i++)
            {
                ref Head h = ref heads[i];
                if (h.Yellow || h.State > 0f && h.State <= 1f) continue;
                if (h.State <= 0f)
                {
                    if (h.Wait <= 0f || (h.Wait -= dt) > 0f) continue;
                    h.Wait = 0f;
                    h.State = 1.001f;
                }
                h.State += dt / 8f;
                if (h.State >= 2f) h.State = 1f;
                changed = true;
            }
        }

        // The wind carries what flies, and takes one seed here and there by itself.
        void Drift(float dt)
        {
            blowWind -= dt;
            if (blowWind > 0f) return;
            blowWind = 0.22f;
            Vector3 wind = Wind.At(transform.position);
            if (s_Seeds != null)
            {
                var v = s_Seeds.velocityOverLifetime;
                v.x = wind.x * 1.5f;
                v.y = 0f;
                v.z = wind.z * 1.5f;
            }
            int i = Random.Range(0, Count);
            if (heads[i].State > 0.5f && heads[i].State <= 1f && Random.value < 0.15f + wind.magnitude * 0.6f) Puff(heads[i].At + Vector3.up * heads[i].Tall, wind, 1);
        }

        void Whirl(float dt)
        {
            whirl -= dt;
            if (s_Seeds == null) return;
            s_Flying ??= new ParticleSystem.Particle[Most];
            int n = s_Seeds.GetParticles(s_Flying);
            float power = Mathf.Clamp01(whirl) * (1f - Mathf.Exp(-dt * 4f));
            for (int i = 0; i < n; i++)
            {
                Vector3 d = s_Flying[i].position - whirlAt;
                float far = Mathf.Sqrt(d.x * d.x + d.z * d.z);
                if (far > 9f || far < 0.01f) continue;
                var round = new Vector3(d.z, 0f, -d.x) / far;
                Vector3 goal = round * Mathf.Lerp(5.5f, 3f, far / 9f) - new Vector3(d.x, 0f, d.z) * (far > 1.6f ? 0.5f : -0.4f) + Vector3.up * Mathf.Lerp(2.6f, 0.9f, far / 9f);
                s_Flying[i].velocity = Vector3.Lerp(s_Flying[i].velocity, goal, power);
            }
            s_Seeds.SetParticles(s_Flying, n);
        }

        // ---------------------------------------------------------------- seeds in the air
        static void Puff(Vector3 at, Vector3 push, int count)
        {
            if (s_Seeds == null && !Make()) return;
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                e.position = at + Random.insideUnitSphere * 0.05f;
                e.velocity = push * Random.Range(0.5f, 1.25f) + Random.insideUnitSphere * 0.5f + Vector3.up * Random.Range(0.5f, 2.1f);
                s_Seeds.Emit(e, 1);
            }
        }

        static bool Make()
        {
            var shader = Bank.Shader("Stillwind/Fx");
            var picture = Bank.Texture("seed_fluff");
            if (shader == null || picture == null) return false;
            var paint = new Material(shader) { name = "Dandelion seeds" };
            paint.SetTexture("_BaseMap", picture);
            paint.SetFloat("_Boost", 1.35f);
            paint.SetFloat("_Soft", 0.08f);

            var g = new GameObject("Dandelion seeds");
            g.SetActive(false);
            s_Seeds = g.AddComponent<ParticleSystem>();
            var main = s_Seeds.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = Most;
            main.startSpeed = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.125f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            main.gravityModifier = 0.014f;
            var emission = s_Seeds.emission; emission.enabled = false;
            var shape = s_Seeds.shape; shape.enabled = false;
            var drag = s_Seeds.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 50f;
            drag.dampen = 0f;
            drag.drag = 1.15f;
            drag.multiplyDragByParticleSize = drag.multiplyDragByParticleVelocity = false;
            var wind = s_Seeds.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.World;
            wind.x = 0f; wind.y = 0f; wind.z = 0f;
            var noise = s_Seeds.noise;
            noise.enabled = true;
            noise.strength = 0.32f;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.3f;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            var turn = s_Seeds.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var fade = s_Seeds.colorOverLifetime;
            fade.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            fade.color = alpha;
            var draw = g.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial = paint;
            draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            draw.receiveShadows = false;
            g.SetActive(true);
            return true;
        }
    }
}
