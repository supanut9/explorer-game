using UnityEngine;

namespace Stillwind
{
    /// <summary>Damp sand and a bucket at the edge of the sea. Every bucket adds to a castle: towers, walls, a keep, a flag and shells.
    /// The waves that run up the beach wet it, soften it and take it back, piece by piece. Then the sand is free again. Forward is the sea.</summary>
    [DisallowMultipleComponent]
    public sealed class SandCastle : Thing
    {
        enum Kind { Tower, Wall, Keep, Flag, Shell }
        struct Plan { public Kind What; public Vector3 At; public float Turn, Size; }

        static readonly Plan[] s_Plans =
        {
            P(Kind.Tower, 0.42f, 0.34f, 0f, 1f), P(Kind.Tower, -0.42f, 0.34f, 40f, 0.94f), P(Kind.Wall, 0f, 0.34f, 0f, 1f), P(Kind.Tower, 0.42f, -0.38f, 80f, 0.9f), P(Kind.Tower, -0.42f, -0.38f, 10f, 1.04f),
            P(Kind.Wall, 0.42f, -0.02f, 90f, 0.84f), P(Kind.Wall, -0.42f, -0.02f, 90f, 0.84f), P(Kind.Keep, 0f, -0.06f, 20f, 1f), P(Kind.Flag, 0f, -0.06f, 0f, 1f), P(Kind.Shell, 0.18f, 0.43f, 0f, 1f), P(Kind.Shell, -0.18f, 0.43f, 0f, 1f)
        };
        static Plan P(Kind what, float x, float z, float turn, float size) => new Plan { What = what, At = new Vector3(x, 0f, z), Turn = turn, Size = size };

        sealed class Piece { public Transform T; public MeshRenderer Look; public float Built, Firm, Lean, Squash; public Vector3 Foot; public Quaternion Turn; }

        static readonly int Tint_ = Shader.PropertyToID("_Tint");
        readonly Piece[] pieces = new Piece[11];
        Transform bucket;
        MaterialPropertyBlock block;
        Color dry;
        Vector3 spot;
        Sway tip;
        float wet, hear, busy, high, taken, tread;
        int standing;
        bool crowned;
        System.Action pat;

        public override string Prompt
        {
            get
            {
                int i = Next();
                return i < 0 || standing == 0 ? "Build a sand castle" : s_Plans[i].What switch { Kind.Tower => "Add one more bucket", Kind.Wall => "Add a wall", Kind.Keep => "Add the big tower", Kind.Flag => "Plant the flag", _ => "Add a shell" };
            }
        }
        public override InteractMode Mode => InteractMode.Hold;
        public override float HoldSeconds => 0.55f;
        public override float Range => 2f;
        public override bool Regarded => false;
        public override bool Available => base.Available && Next() >= 0 && busy <= 0f;
        protected internal override bool Busy => busy > 0f;
        public override Vector3 Focus { get { int i = Next(); return i < 0 ? transform.position + Vector3.up * 0.4f : pieces[i] != null ? pieces[i].Foot + Vector3.up * 0.35f : transform.position + Vector3.up * 0.4f; } }

        // The next thing to build. A tower the sea has taken comes first again.
        int Next()
        {
            for (int i = 0; i < pieces.Length; i++) if (pieces[i] == null || pieces[i].Built <= 0f) return i;
            return -1;
        }

        void Start()
        {
            spot = Island.Ready ? Island.Ground(transform.position) : transform.position;
            block = new MaterialPropertyBlock();
            var sand = ThingShapes.Paint("sand");
            dry = sand != null && sand.HasProperty(Tint_) ? sand.GetColor(Tint_) : new Color(0.85f, 0.74f, 0.55f);
            for (int i = 0; i < pieces.Length; i++)
            {
                var plan = s_Plans[i];
                Vector3 foot = transform.TransformPoint(plan.At);
                foot.y = Island.Ready ? Island.Height(foot.x, foot.z) : spot.y;
                var g = ThingShapes.Draw(plan.What.ToString(), Shape(plan.What), sand, transform);
                var r = g.GetComponent<MeshRenderer>();
                if (plan.What == Kind.Flag) r.sharedMaterials = new[] { ThingShapes.Paint("wood"), ThingShapes.Paint("cloth_coral") };
                else if (plan.What == Kind.Shell) r.sharedMaterial = ThingShapes.Paint("shell");
                pieces[i] = new Piece { T = g.transform, Look = r, Foot = foot, Turn = transform.rotation * Quaternion.Euler(0f, plan.Turn, 0f), Firm = 1f };
                g.SetActive(false);
            }
            var b = ThingShapes.Draw("bucket", PlayMesh.Get("Sand bucket", m =>
            {
                m.Lathe(16, new Vector2(0f, 0f), new Vector2(0.085f, 0f), new Vector2(0.115f, 0.19f), new Vector2(0.122f, 0.195f), new Vector2(0.115f, 0.2f), new Vector2(0.108f, 0.19f), new Vector2(0.08f, 0.015f), new Vector2(0f, 0.015f));
                m.NextPart();
                m.Tube(0.005f, 5, false, new Vector3(-0.118f, 0.185f, 0f), new Vector3(-0.09f, 0.10f, 0.105f), new Vector3(0f, 0.07f, 0.15f), new Vector3(0.09f, 0.10f, 0.105f), new Vector3(0.118f, 0.185f, 0f));
            }), null, transform);
            var paint = b.GetComponent<MeshRenderer>();
            paint.sharedMaterials = new[] { ThingShapes.Paint("cloth_coral"), ThingShapes.Paint("rope") };
            paint.enabled = true;
            bucket = b.transform;
            Vector3 beside = transform.TransformPoint(new Vector3(0.95f, 0f, -0.5f));
            if (Island.Ready) beside.y = Island.Height(beside.x, beside.z);
            bucket.position = beside - Vector3.up * 0.01f;
        }

        // ---------------------------------------------------------------- shapes
        static Mesh Shape(Kind what) => PlayMesh.Get("Sand " + what, m =>
        {
            switch (what)
            {
                case Kind.Tower:
                    Turned(m, 0.15f, 0.115f, 0.30f, 6);
                    break;
                case Kind.Keep:
                    Turned(m, 0.21f, 0.165f, 0.40f, 8);
                    m.Where = Matrix4x4.Translate(new Vector3(0f, 0.385f, 0f));
                    Turned(m, 0.115f, 0.085f, 0.23f, 5);
                    m.Where = Matrix4x4.identity;
                    break;
                case Kind.Wall:
                    m.Paint = new Color(1f, 0.45f, 0.1f, 0f);
                    const float w = 0.34f, h = 0.17f;
                    m.Face(new Vector3(-w, -0.06f, 0.075f), new Vector3(w, -0.06f, 0.075f), new Vector3(w, h, 0.045f), new Vector3(-w, h, 0.045f));
                    m.Face(new Vector3(w, -0.06f, -0.075f), new Vector3(-w, -0.06f, -0.075f), new Vector3(-w, h, -0.045f), new Vector3(w, h, -0.045f));
                    m.Face(new Vector3(-w, h, -0.045f), new Vector3(-w, h, 0.045f), new Vector3(w, h, 0.045f), new Vector3(w, h, -0.045f));
                    for (int i = 0; i < 5; i++) SkyLanterns.Board(m, new Vector3(-w + 0.045f + i * 0.13f, h - 0.005f, -0.043f), new Vector3(-w + 0.115f + i * 0.13f, h + 0.05f, 0.043f));
                    break;
                case Kind.Flag:
                    m.Tube(0.006f, 6, false, new Vector3(0f, 0.52f, 0f), new Vector3(0f, 0.94f, 0f));
                    m.NextPart();
                    m.Paint = new Color(1f, 0.5f, 0.1f, 1f); // moves with the wind
                    m.Pennant(new Vector3(0.002f, 0.93f, 0f), new Vector3(0.002f, 0.76f, 0f), new Vector3(0.24f, 0.845f, 0f));
                    break;
                default:
                    for (int i = 0; i < 9; i++)
                    {
                        float a = (i / 9f - 0.5f) * 2.5f, c = ((i + 1) / 9f - 0.5f) * 2.5f, r = 0.075f;
                        m.Paint = new Color(1f, 0.4f + 0.2f * (i & 1), 0.2f, 0f);
                        Vector3 hinge = new Vector3(0f, 0.02f, 0.03f), top = new Vector3(Mathf.Sin((a + c) / 2f) * r * 0.8f, 0.055f, 0.045f - Mathf.Cos((a + c) / 2f) * r * 0.8f);
                        Vector3 p = new Vector3(Mathf.Sin(a) * r, 0.012f, 0.03f - Mathf.Cos(a) * r), q = new Vector3(Mathf.Sin(c) * r, 0.012f, 0.03f - Mathf.Cos(c) * r);
                        m.Sheet(hinge, p, top);
                        m.Sheet(hinge, top, q);
                        m.Sheet(top, p, q);
                    }
                    break;
            }
        });

        // Straight out of the bucket, with a ring around it and teeth on top.
        static void Turned(PlayMesh m, float foot, float top, float high, int teeth)
        {
            m.Paint = new Color(1f, 0.5f, 0.1f, 0f);
            m.Lathe(18, new Vector2(foot * 1.12f, -0.06f), new Vector2(foot, 0.015f), new Vector2(Mathf.Lerp(foot, top, 0.72f), high * 0.72f), new Vector2(Mathf.Lerp(foot, top, 0.72f) * 1.07f, high * 0.755f),
                new Vector2(Mathf.Lerp(foot, top, 0.8f), high * 0.79f), new Vector2(top * 1.02f, high), new Vector2(top * 0.72f, high), new Vector2(top * 0.70f, high - 0.012f), new Vector2(0f, high - 0.012f));
            var keep = m.Where;
            for (int i = 0; i < teeth; i++)
            {
                m.Where = keep * Matrix4x4.Rotate(Quaternion.Euler(0f, i * 360f / teeth, 0f));
                float w = top * 2.1f / teeth;
                SkyLanterns.Board(m, new Vector3(-w * 0.5f, high - 0.006f, top * 0.74f), new Vector3(w * 0.5f, high + 0.042f, top * 1.01f));
            }
            m.Where = keep;
        }

        // ---------------------------------------------------------------- building
        public override void Holding(IPlayer player, float progress)
        {
            int i = Next();
            if (i < 0 || progress <= 0f) return;
            See();
            tip.V += (1f - tip.X) * 9f * Time.deltaTime;
            if ((hear -= Time.deltaTime) > 0f) return;
            hear = 0.17f;
            Sfx.Play("foot_sand", pieces[i].Foot, 0.4f, 0.9f + progress * 0.5f, 14f);
            Fx.Play(FxKind.Sand, pieces[i].Foot + Vector3.up * 0.1f, Vector3.up, 0.2f);
        }

        public override void Interact(IPlayer player)
        {
            // a hand toward the next piece is enough: walking up to the far towers would mean standing in the castle
            Vector3 way = Focus - player.Position;
            float up = way.y;
            way = Vector3.ClampMagnitude(Flat(way), 0.42f);
            Touch(player, player.Position + way + Vector3.up * up, pat ??= Pat);
        }

        // From the side, or the builder's back would hide the castle.
        void See() => Cam.Rig?.Regard(spot + Vector3.up * 0.2f, 2.8f, 50f);

        void Pat()
        {
            int i = Next();
            if (i < 0) return;
            See();
            var p = pieces[i];
            p.Built = 0.001f;
            p.Firm = 1f;
            p.Lean = 0f;
            p.Squash = 1.6f;
            p.T.SetPositionAndRotation(p.Foot, p.Turn);
            p.T.localScale = Vector3.one * 0.01f;
            p.T.gameObject.SetActive(true);
            busy = 0.35f;
            standing++;
            bool sandy = s_Plans[i].What <= Kind.Keep;
            Sfx.Play(sandy ? "land_soft" : "pick_up", p.Foot, 0.5f, sandy ? 1.5f * Vary() : 1.2f, 18f);
            Sfx.Play("marimba", p.Foot, 0.22f, 1f, 18f);
            Fx.Play(FxKind.Sand, p.Foot + Vector3.up * 0.05f, Vector3.up, sandy ? 0.5f : 0.2f);
            if (i == 8 && !crowned) { crowned = true; Hud.Screen?.Hint("A fine castle! The sea will take it back soon.", 3.6f); if (Player.Exists) Player.Current.Emote("cheer"); }
        }

        // ---------------------------------------------------------------- the sea
        protected override void Tick(float dt)
        {
            busy -= dt;
            tip.Step(dt, 60f, 9f);
            bucket.rotation = transform.rotation * Quaternion.Euler(tip.X * 70f, 25f, 0f);
            if (standing == 0) return;
            float sea = SeaWaves.Height(spot.x, spot.z), deep = 0f;
            Vector3 feet = Player.Exists ? Player.Current.Position : Vector3.up * 1000f;
            float boots = Player.Exists && feet.y < spot.y + 0.4f && Flat(Player.Current.Velocity).sqrMagnitude > 0.3f ? 3f : 0f; // whoever walks through it
            tread -= dt;
            int left = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                if (p.Built <= 0f) continue;
                p.Built = Mathf.Min(1f, p.Built + dt * 4f);
                float water = Mathf.Max(0f, sea - p.Foot.y);
                deep = Mathf.Max(deep, water);
                bool top = i == 8; // the flag stands as long as the keep does
                if (top) p.Firm = pieces[7].Built > 0f ? pieces[7].Firm : 0f;
                else
                {
                    // wet sand creeps on for a while after the wave has gone, and rain is only a slow wave
                    if (water > 0.01f) p.Firm -= dt * (0.015f + water * 0.5f) * (i % 3 == 0 ? 1.25f : 1f);
                    else if (p.Firm < 0.93f) p.Firm -= dt * 0.006f;
                    p.Firm -= dt * Weather.Rain * 0.010f;
                    if (boots > 0f && (Flat(feet - p.Foot)).sqrMagnitude < 0.045f) { p.Firm -= dt * boots; if (tread <= 0f) { tread = 0.22f; Fx.Play(FxKind.Sand, p.Foot + Vector3.up * 0.1f, Vector3.up, 0.4f); Sfx.Play("foot_sand", p.Foot, 0.5f, 0.75f, 16f); } }
                }
                if (p.Firm <= 0.04f) { Lose(p, i); continue; }
                left++;
                Show(p, i, dt);
            }
            wet = Mathf.MoveTowards(wet, deep > 0.01f ? 1f : 0f, dt * (deep > 0.01f ? 1.4f : 0.07f));
            if (deep > 0.03f && deep > high && Time.time > taken)
            {
                taken = Time.time + 1.6f;
                Vector3 at = transform.TransformPoint(new Vector3(0f, 0f, 0.5f));
                at.y = sea;
                Fx.Play(FxKind.Splash, at, -transform.forward * 0.5f + Vector3.up, 0.5f + deep);
                Sfx.Play("splash_small", at, 0.3f, 0.8f, 24f);
            }
            high = Mathf.Lerp(high, deep, dt * 2f);
            if (left > 0 || standing == 0) return;
            if (standing >= 5 && Player.Exists && (Player.Current.Position - spot).sqrMagnitude < 400f) Hud.Screen?.Hint(wet > 0.3f ? "The sea took the castle. It was only sand." : "The castle is gone. It was only sand.", 3.6f);
            standing = 0;
            crowned = false;
        }

        void Show(Piece p, int i, float dt)
        {
            p.Squash = Mathf.Lerp(p.Squash, 1f, 1f - Mathf.Exp(-dt * 9f));
            float f = Mathf.Clamp01(p.Firm), slump = 1f - f, grow = Ease(p.Built), tall = Mathf.Lerp(0.10f, 1f, Mathf.Pow(f, 0.7f));
            bool sandy = s_Plans[i].What <= Kind.Keep;
            float size = s_Plans[i].Size;
            if (sandy)
            {
                p.Lean = Mathf.MoveTowards(p.Lean, slump * 16f, dt * 14f);
                p.T.localScale = new Vector3((1f + 0.65f * slump) * p.Squash, tall / p.Squash, (1f + 0.65f * slump) * p.Squash) * (grow * size);
                p.T.SetPositionAndRotation(p.Foot + Vector3.down * (0.03f * slump), Quaternion.AngleAxis(p.Lean, transform.right * (i % 2 == 0 ? 1f : -0.6f)) * p.Turn);
                Color c = Color.Lerp(dry, dry * new Color(0.62f, 0.60f, 0.58f), Mathf.Max(wet * 0.8f, 0.45f)); // it only holds because it is damp
                c.a = 1f;
                block.SetColor(Tint_, c);
                p.Look.SetPropertyBlock(block);
                return;
            }
            float drop = s_Plans[i].What == Kind.Flag ? (1f - Mathf.Lerp(0.10f, 1f, Mathf.Pow(f, 0.7f))) * 0.55f : 0f;
            p.T.localScale = Vector3.one * (grow * p.Squash);
            p.T.SetPositionAndRotation(p.Foot + Vector3.down * drop, Quaternion.AngleAxis(slump * 38f, transform.right) * p.Turn);
        }

        void Lose(Piece p, int i)
        {
            p.Built = 0f;
            p.T.gameObject.SetActive(false);
            Fx.Play(FxKind.Sand, p.Foot + Vector3.up * 0.04f, Vector3.up, 0.3f);
            if (i < 8) Sfx.Play("foot_sand", p.Foot, 0.4f, 0.6f, 16f);
        }

        /// <summary>Kicked, landed on, hit by a snowball: sand is sand.</summary>
        public override void Bump(Vector3 point, Vector3 velocity)
        {
            foreach (var p in pieces) if (p != null && p.Built > 0f && (p.Foot - point).sqrMagnitude < 0.3f) p.Firm -= Mathf.Clamp(velocity.magnitude * 0.05f, 0.05f, 0.4f);
        }

        protected internal override void StartOver()
        {
            standing = 0;
            crowned = false;
            wet = busy = 0f;
            foreach (var p in pieces) if (p != null) { p.Built = 0f; p.T.gameObject.SetActive(false); }
        }
    }
}
