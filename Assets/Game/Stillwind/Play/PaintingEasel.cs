using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>An easel that paints what the player sees at that moment, the player included: broad strokes first, then finer ones, each laid
    /// along the edges of the real view. Between the layers it looks again, so clouds and sheep that have moved on leave traces. Walk away and it
    /// waits. Older pictures lean at its feet. Forward is where the painter looks.</summary>
    [DisallowMultipleComponent]
    public sealed class PaintingEasel : Thing
    {
        const int Wide = 640, High = 480, Cards = 64;
        const float W = 0.80f, H = 0.60f;
        /// <summary>Strokes, seconds, rows, half length, half width, scatter, and whether quiet places are left out.</summary>
        static readonly (int strokes, float seconds, int rows, float length, float width, float scatter, float fine)[] s_Layers =
        {
            (300, 4.5f, 5, 0.105f, 0.036f, 0.13f, 0f), (1100, 6.5f, 7, 0.052f, 0.0165f, 0.085f, 0f), (3000, 8f, 9, 0.025f, 0.0072f, 0.07f, 1f)
        };
        static readonly string[] s_Titles =
        {
            "Somebody, Looking", "Wind, From Behind", "Study in Standing Still", "The Artist Forgot Lunch", "View With Person In It", "Mostly Sky", "Nobody Moved", "Where Was That Sheep"
        };
        static readonly int Picture_ = Shader.PropertyToID("_Picture"), Strokes_ = Shader.PropertyToID("_Strokes"), Brush_ = Shader.PropertyToID("_Brush"), Painting_ = Shader.PropertyToID("_Painting"), Texel_ = Shader.PropertyToID("_Painting_TexelSize");

        enum Stage { Blank, Painting, Waiting, Done }
        Stage stage;
        readonly RenderTexture[] canvases = new RenderTexture[3];
        readonly MeshRenderer[] shown = new MeshRenderer[3];
        readonly Transform[] boards = new Transform[3];
        Renderer[] mine;
        RenderTexture view;
        Camera eye;
        Material brush;
        CommandBuffer orders;
        MaterialPropertyBlock look, load;
        Func<Vector3> hand;
        int layer, laid, painted;
        float owed, swish, begun, asked, fov, mow;
        Vector3 tip, from;
        Quaternion turn, rest, facing;
        Action paint;

        public override string Prompt => stage == Stage.Waiting ? "Go on painting" : stage == Stage.Done ? "Paint another one" : "Paint what you see";
        public override bool Available => base.Available && stage != Stage.Painting;
        public override float Range => 1.9f;
        public override bool Regarded => false;
        public override Vector3 Focus => transform.TransformPoint(new Vector3(0f, 1.02f, -0.1f));
        protected internal override bool Busy => stage == Stage.Painting;

        void Start()
        {
            var frame = ThingShapes.Draw("easel", PlayMesh.Get("Travel easel", Frame), null, transform);
            var r = frame.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("wood"), ThingShapes.Paint("clay") };
            r.enabled = true;
            var solid = gameObject.AddComponent<CapsuleCollider>();
            solid.center = new Vector3(0f, 0.7f, 0.12f);
            solid.radius = 0.2f;
            solid.height = 1.4f;
            var paint = PlayMesh.Look("Canvas");
            look = new MaterialPropertyBlock();
            load = new MaterialPropertyBlock();
            look.SetTexture(Painting_, Texture2D.whiteTexture);
            look.SetVector(Texel_, new Vector4(1f / Wide, 1f / High, Wide, High));
            for (int i = 0; i < 3; i++)
            {
                var b = ThingShapes.Draw("board", PlayMesh.Get("Canvas board", m => SkyLanterns.Board(m, new Vector3(-W / 2f, -H / 2f, 0.002f), new Vector3(W / 2f, H / 2f, 0.022f))), ThingShapes.Paint("cloth_cream"), transform);
                boards[i] = b.transform;
                shown[i] = PlayMesh.Show("canvas", Quad(), paint, b.transform);
                shown[i].receiveShadows = true;
                shown[i].SetPropertyBlock(look);
                b.SetActive(i == 0);
            }
            Hang();
            rest = facing = transform.rotation;
            mine = GetComponentsInChildren<Renderer>(true);
            tip = boards[0].position;
        }

        static Mesh s_Quad;
        static Mesh Quad()
        {
            if (s_Quad != null) return s_Quad;
            s_Quad = new Mesh
            {
                name = "Canvas", vertices = new[] { new Vector3(-W / 2f, -H / 2f, 0f), new Vector3(-W / 2f, H / 2f, 0f), new Vector3(W / 2f, H / 2f, 0f), new Vector3(W / 2f, -H / 2f, 0f) },
                uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) }, triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            s_Quad.RecalculateNormals();
            s_Quad.RecalculateTangents();
            s_Quad.RecalculateBounds();
            return s_Quad;
        }

        static void Frame(PlayMesh m)
        {
            m.Paint = new Color(1f, 0.5f, 0.25f, 0f);
            m.Tube(0.016f, 7, false, new Vector3(-0.34f, 0f, -0.16f), new Vector3(-0.04f, 1.62f, 0.12f));
            m.Tube(0.016f, 7, false, new Vector3(0.34f, 0f, -0.16f), new Vector3(0.04f, 1.62f, 0.12f));
            m.Tube(0.016f, 7, false, new Vector3(0f, 0f, 0.58f), new Vector3(0f, 1.58f, 0.13f));
            m.Paint = new Color(1f, 0.62f, 0.25f, 0f);
            SkyLanterns.Board(m, new Vector3(-0.44f, 0.735f, -0.105f), new Vector3(0.44f, 0.760f, 0.01f));
            SkyLanterns.Board(m, new Vector3(-0.44f, 0.760f, -0.105f), new Vector3(0.44f, 0.782f, -0.093f));
            // a jar of brushes on the shelf
            m.NextPart();
            m.Where = Matrix4x4.Translate(new Vector3(0.355f, 0.76f, -0.062f)); // before the canvas, not in it
            m.Lathe(12, new Vector2(0f, 0f), new Vector2(0.028f, 0f), new Vector2(0.032f, 0.05f), new Vector2(0.027f, 0.075f), new Vector2(0.024f, 0.073f), new Vector2(0.024f, 0.02f), new Vector2(0f, 0.02f));
            m.Tube(0.0035f, 5, false, new Vector3(0f, 0.02f, 0f), new Vector3(0.022f, 0.17f, -0.01f));
            m.Tube(0.0035f, 5, false, new Vector3(0f, 0.02f, 0f), new Vector3(-0.015f, 0.16f, 0.018f));
            m.Tube(0.003f, 5, false, new Vector3(0f, 0.02f, 0f), new Vector3(-0.012f, 0.18f, -0.016f));
            m.Where = Matrix4x4.identity;
        }

        // The new one on the easel, the older ones on the ground beside its legs.
        void Hang()
        {
            for (int i = 0; i < 3; i++)
            {
                int k = (painted + i) % 3; // 0 is on the easel, 1 the oldest, 2 the last one
                if (i == 0) { boards[k].localPosition = new Vector3(0f, 0.765f + H * 0.5f * 0.985f, -0.024f); boards[k].localRotation = Quaternion.Euler(10f, 0f, 0f); boards[k].localScale = Vector3.one; continue; }
                Vector3 foot = new Vector3(i == 2 ? 0.36f : -0.36f, 0f, -0.165f), p = transform.TransformPoint(foot); // leaning on a front leg
                foot.y = (Island.Ready ? Island.Height(p.x, p.z) - transform.position.y : 0f) + H * 0.31f * 0.985f;
                boards[k].localScale = Vector3.one * 0.62f;
                boards[k].localPosition = foot;
                boards[k].localRotation = Quaternion.Euler(10f, i == 2 ? 4f : -4f, 0f);
            }
        }

        // ---------------------------------------------------------------- the painter
        public override void Interact(IPlayer player)
        {
            brush = PlayMesh.Look("Brush");
            if (brush == null || shown[0].sharedMaterial == null) return;
            if (stage != Stage.Waiting && !Begin()) return;
            stage = Stage.Painting;
            begun = Time.time;
            asked = begun + 1f; // the hand is still on its way
            // It weighs little: whoever comes from behind turns it around first. Then one step closer, or the brush does not get there.
            Vector3 ahead = Flat(transform.position - player.Position);
            if (ahead.sqrMagnitude > 0.04f && Vector3.Angle(ahead, transform.forward) > 60f) { facing = Quaternion.LookRotation(ahead, Vector3.up); Sfx.Play("wood_creak", Focus, 0.5f, 1.25f, 16f); }
            tip = transform.position + facing * new Vector3(0f, 1.1f, -0.08f);
            // A palm's width closer than the brush needs it: from there the arm gets to all four corners of the canvas
            player.Reach(PaintBrush.Palm(tip, facing * Vector3.back) + facing * Vector3.forward * 0.13f, paint ??= Paint);
            Sfx.Play("pick_up", Focus, 0.4f, 1.4f, 12f);
            if (laid == 0 && layer == 0) Hud.Screen?.Hint("Stand still for a moment. The picture is not finished.", 3.2f);
        }

        void Paint() { if (stage == Stage.Painting && Player.Exists) Player.Current.Stroke(hand ??= () => { asked = Time.time; return PaintBrush.Palm(tip, -transform.forward); }, 60f); }

        bool Begin()
        {
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            if (cam == null) return false;
            if (stage == Stage.Done) { painted++; Hang(); }
            int k = painted % 3;
            var c = canvases[k];
            if (c == null)
            {
                c = canvases[k] = new RenderTexture(Wide, High, 0, RenderTextureFormat.ARGB32) { name = "Painting", useMipMap = true, autoGenerateMips = false, anisoLevel = 4, filterMode = FilterMode.Trilinear };
                c.Create();
                look.SetTexture(Painting_, c);
                shown[k].SetPropertyBlock(look);
            }
            boards[k].gameObject.SetActive(true);
            layer = laid = 0;
            owed = 0f;
            cam.transform.GetPositionAndRotation(out from, out turn); // every layer is painted from the same spot
            fov = Mathf.Min(cam.fieldOfView, 52f);
            Look(cam);
            orders ??= new CommandBuffer { name = "Brush strokes" };
            orders.Clear();
            orders.SetRenderTarget(c);
            orders.ClearRenderTarget(false, true, new Color(0.70f, 0.52f, 0.34f, 0.35f)); // toned ground, as one does
            Graphics.ExecuteCommandBuffer(orders);
            c.GenerateMips();
            return true;
        }

        /// <summary>One look at the world through the player's own camera. The easel is not in its own picture.</summary>
        void Look(Camera cam)
        {
            if (cam == null) return;
            if (view == null) view = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGBHalf) { name = "What the painter sees", wrapMode = TextureWrapMode.Clamp };
            if (eye == null)
            {
                eye = new GameObject("Painter's eye").AddComponent<Camera>();
                eye.enabled = false;
                eye.transform.SetParent(transform, false);
            }
            eye.transform.SetPositionAndRotation(from, turn);
            eye.fieldOfView = fov;
            eye.aspect = Wide / (float)High;
            eye.nearClipPlane = cam.nearClipPlane;
            eye.farClipPlane = cam.farClipPlane;
            eye.cullingMask = cam.cullingMask;
            eye.clearFlags = cam.clearFlags;
            eye.backgroundColor = cam.backgroundColor;
            eye.allowHDR = true;
            eye.allowMSAA = false;
            foreach (var r in mine) if (r != null) r.forceRenderingOff = true;
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = view };
                if (RenderPipeline.SupportsRenderRequest(eye, request)) RenderPipeline.SubmitRenderRequest(eye, request);
                else { eye.targetTexture = view; eye.Render(); eye.targetTexture = null; }
            }
            finally { foreach (var r in mine) if (r != null) r.forceRenderingOff = false; }
        }

        protected override void Tick(float dt)
        {
            PlayMesh.KeepDown(ref mow, transform.position, 0.9f);
            if (mine != null && transform.rotation != facing) transform.rotation = Quaternion.RotateTowards(Quaternion.Slerp(transform.rotation, facing, 1f - Mathf.Exp(-dt * 7f)), facing, dt * 20f);
            if (stage != Stage.Painting) return;
            var p = Player.Exists ? Player.Current : null;
            // The last steps up to the easel are part of it. Whoever steers wants to leave.
            if (p == null || p.State != MoveState.Ground || Time.time - begun > 0.3f && p.MoveInput.sqrMagnitude > 0.05f || Time.time - begun > 1.6f && Flat(p.Velocity).sqrMagnitude > 0.5f || (p.Position - transform.position).sqrMagnitude > 6f
                || Time.time - asked > 0.15f) { stage = Stage.Waiting; return; } // the hand has found something else to do: an apple, say
            var l = s_Layers[layer];
            owed += dt * l.strokes / l.seconds * (p.InteractHeld ? 2.2f : 1f); // in a hurry
            int now = Mathf.Min((int)owed, l.strokes - laid);
            owed -= now;
            if (now > 0) Lay(l, now);
            Vector2 at = Way(laid / (float)l.strokes, l.rows);
            var board = boards[painted % 3];
            Vector3 goal = board.TransformPoint(new Vector3((at.x - 0.5f) * W * 0.8f, (at.y - 0.5f) * H * 0.85f, -0.012f));
            tip = Vector3.Lerp(tip, goal, 1f - Mathf.Exp(-dt * 9f));
            p.Brush(tip, PaintBrush.Coral);
            Cam.Rig?.Regard(board.position, 0.4f, 24f);
            if ((swish -= dt) <= 0f) { swish = UnityEngine.Random.Range(0.22f, 0.42f); Sfx.Play("jump_cloth", tip, 0.07f, 2.3f * Vary(0.12f), 10f); }
            if (laid < l.strokes) return;
            laid = 0;
            owed = 0f;
            if (++layer < s_Layers.Length) { Look(Cam.Rig?.Camera); return; }
            Finish(p);
        }

        /// <summary>The way of the hand over the canvas: to and fro, slowly down. The brush shader goes the same way.</summary>
        static Vector2 Way(float t, int rows)
        {
            float f = Mathf.Clamp(t, 0f, 0.9999f) * rows, x = f - Mathf.Floor(f);
            return new Vector2(((int)f & 1) == 1 ? 1f - x : x, 1f - f / rows);
        }

        void Lay((int strokes, float seconds, int rows, float length, float width, float scatter, float fine) l, int count)
        {
            var c = canvases[painted % 3];
            if (c == null || view == null) return;
            orders.Clear();
            orders.SetRenderTarget(c);
            load.SetTexture(Picture_, view);
            load.SetVector(Brush_, new Vector4(l.length, l.width, l.scatter, l.fine));
            while (count > 0)
            {
                int n = Mathf.Min(count, Cards);
                load.SetVector(Strokes_, new Vector4(laid, n, l.strokes, l.rows));
                orders.DrawMesh(PlayMesh.Cards("Brush cards", Cards, 10f), Matrix4x4.identity, brush, 0, 0, load);
                laid += n;
                count -= n;
            }
            Graphics.ExecuteCommandBuffer(orders);
            c.GenerateMips();
        }

        void Finish(IPlayer player)
        {
            stage = Stage.Done;
            player.Stroke(hand, 0.05f); // the arm goes down
            string title = s_Titles[(painted * 3 + Mathf.FloorToInt(Clock.Hour)) % s_Titles.Length];
            Hud.Screen?.Toast(title, "Oil on canvas. Still wet.", "ui_easel");
            Sfx.Play("chime", Focus, 0.35f, 1f, 24f);
            var board = boards[painted % 3];
            if (Cam.Rig == null || !Game.Playing) { player.Emote("cheer"); return; }
            // a step closer, to see what has become of it
            Vector3 front = -board.forward, up = board.up;
            Cam.Rig.PlayFilm(new[] { new Shot(board.position + front * 1.75f + up * 0.10f, board.position + front * 1.22f, board.position, 3.6f, 34f) { Alone = true } }, () => { if (Player.Exists) Player.Current.Emote("cheer"); });
        }

        protected internal override void StartOver()
        {
            if (boards[0] == null) return;
            stage = Stage.Blank;
            painted = layer = laid = 0;
            transform.rotation = facing = rest;
            for (int i = 0; i < 3; i++)
            {
                boards[i].gameObject.SetActive(i == 0);
                if (canvases[i] == null) continue;
                look.SetTexture(Painting_, Texture2D.whiteTexture);
                shown[i].SetPropertyBlock(look);
                canvases[i].Release();
                Destroy(canvases[i]);
                canvases[i] = null;
            }
            Hang();
        }

        void OnDestroy()
        {
            foreach (var c in canvases) if (c != null) { c.Release(); Destroy(c); }
            if (view != null) { view.Release(); Destroy(view); }
            orders?.Release();
        }
    }
}
