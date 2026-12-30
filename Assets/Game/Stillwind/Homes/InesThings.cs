using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Drops of coloured glass before the window. Each throws its spot of light into the room, and the spots go where the glass swings.</summary>
    [DisallowMultipleComponent]
    public sealed class Suncatcher : RoomThing
    {
        const int Most = 5;
        static readonly Color[] s_Tints = { new Color(1.5f, 0.14f, 0.06f), new Color(1.3f, 0.62f, 0.02f), new Color(0.04f, 1.15f, 0.55f), new Color(0.05f, 0.42f, 2.1f), new Color(0.85f, 0.10f, 1.7f) };

        Part stick;
        readonly Part[] glass = new Part[Most];
        readonly Sway[] across = new Sway[Most], forth = new Sway[Most];
        readonly Vector3[] drop = new Vector3[Most], rest = new Vector3[Most];
        readonly float[] size = new float[Most];
        Sway turn;
        Vector3 middle;
        float quiet, ajar;

        public override float Closely => 3f;
        public override string Prompt => "Touch the glass";
        public override float Range => 2f;
        public override Vector3 Focus => transform.position + Vector3.down * 0.3f;
        protected internal override bool Busy => true;

        void Start()
        {
            stick = Piece("suncatcher");
            for (int i = 0; i < Most; i++)
            {
                glass[i] = Piece("suncatcher_" + (i + 1), false);
                if (!glass[i].Exists || !Measure(glass[i].T, Home.transform, out Bounds b)) continue;
                // The glass is at the lower end of its thread.
                size[i] = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z), 0.03f, 0.09f);
                rest[i] = Home.transform.TransformPoint(new Vector3(b.center.x, b.min.y + size[i], b.center.z));
                drop[i] = glass[i].T.InverseTransformPoint(rest[i]);
                middle += rest[i] / Most;
            }
        }

        public override void Interact(IPlayer player)
        {
            int i = Random.Range(1, Most - 1);
            Touch(player, glass[i].Exists ? rest[i] : Focus, () => Stir(1f));
        }

        void Stir(float hard)
        {
            for (int i = 0; i < Most; i++)
            {
                across[i].V += hard * Random.Range(-2.6f, 2.6f);
                forth[i].V += hard * Random.Range(0.8f, 2.4f);
            }
            turn.V += hard * 30f;
            quiet = 0f;
        }

        protected override void Tick(float dt)
        {
            float now = Home.Door != null ? Home.Door.Ajar : 0f;
            if (Mathf.Abs(now - ajar) > 0.0005f) Stir(Mathf.Abs(now - ajar) * 0.5f);
            ajar = now;
            quiet -= dt;
            turn.Step(dt, 2.2f, 0.7f, 1.2f * Mathf.Sin(Time.time * 0.37f));
            stick.Turn(Quaternion.Euler(0f, turn.X * 0.35f, 0.5f * Mathf.Sin(Time.time * 0.8f)));
            var light = Home.Light;
            Vector3 facing = Home.transform.InverseTransformDirection(transform.forward);
            float bright = light != null ? light.GlassLight(facing) : 0f, fastest = 0f;
            for (int i = 0; i < Most; i++)
            {
                if (!glass[i].Exists) continue;
                across[i].Step(dt, 13f + i * 1.4f, 0.8f, 0.10f * Mathf.Sin(Time.time * (0.8f + 0.13f * i) + i));
                forth[i].Step(dt, 12f + i * 1.1f, 0.8f);
                glass[i].Turn(Quaternion.Euler(forth[i].X * 22f, 14f * Mathf.Sin(Time.time * 0.5f + i * 1.7f), across[i].X * 22f));
                fastest = Mathf.Max(fastest, Mathf.Abs(across[i].V));
                if (light == null) continue;
                // The light is bent on its way: the spots fan out, and a drop that moves a finger's width sends its own an arm's length away.
                Vector3 moved = glass[i].T.TransformPoint(drop[i]) - rest[i];
                Color c = s_Tints[i] * (bright * (0.9f + 0.1f * Mathf.Sin(Time.time * 2.1f + i)));
                light.Glass(i, rest[i] + (rest[i] - middle) * 1.6f + moved * 5f, size[i] * 1.5f, c);
            }
            if (fastest < 0.5f || quiet > 0f) return;
            quiet = Random.Range(0.12f, 0.45f) / Mathf.Clamp(fastest, 0.5f, 2f);
            Sfx.Play("glass", rest[Random.Range(0, Most)], Mathf.Clamp01(fastest * 0.16f), Vary(0.1f), 12f);
        }

        protected override void Greet() => Stir(0.2f);
        public override void Bump(Vector3 point, Vector3 velocity) => Stir(1.4f);
    }

    /// <summary>Canvases leaning against the wall, one behind the other. They are looked through like old records.</summary>
    [DisallowMultipleComponent]
    public sealed class CanvasStack : RoomThing
    {
        const int Most = 4;
        /// <summary>What one thinks in front of each, from the first to the last.</summary>
        internal static readonly string[] Words =
        {
            "Green light in the sky, painted by somebody who was cold and did not mind.",
            "The windmill, painted very quickly, before the wind could change its mind.",
            "The colours are wrong. It is exactly like this.",
            "The last one is still wet. Your thumb is part of it now.",
        };

        readonly Part[] canvas = new Part[Most];
        readonly float[] at = new float[Most], speed = new float[Most];
        readonly bool[] landed = new bool[Most];
        Vector3 axis;
        int turned;

        public override float Closely => 4f;
        public override string Prompt => turned == 0 ? "Look through the canvases" : turned < Most ? "The next picture" : "Lean them back";
        public override float Range => 1.7f;
        protected internal override bool Busy { get { for (int i = 0; i < Most; i++) if (Mathf.Abs(at[i] - Goal(i)) > 0.05f || Mathf.Abs(speed[i]) > 0.05f) return true; return false; } }
        /// <summary>The first ones lie a little deeper than those that fall on them.</summary>
        float Goal(int i) => i < turned - 1 || turned >= Most && i < Most - 1 ? 44f - i * 3.5f : 0f;

        void Start()
        {
            for (int i = 0; i < Most; i++) canvas[i] = Piece("canvas_" + (i + 1));
            axis = Vector3.Cross(Vector3.up, Home.transform.InverseTransformDirection(transform.forward));
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position + Vector3.up * 0.2f, Next);

        void Next()
        {
            if (turned >= Most) { turned = 0; for (int i = 0; i < Most; i++) landed[i] = false; Sfx.Play("canvas_flip_2", transform.position, 0.5f, 0.9f, 12f); return; }
            turned++;
            Say(Words[turned - 1], 4f);
            if (turned > 1) landed[turned - 2] = false;
        }

        protected override void Tick(float dt)
        {
            for (int i = 0; i < Most; i++)
            {
                float goal = Goal(i);
                if (Mathf.Abs(at[i] - goal) < 0.02f && Mathf.Abs(speed[i]) < 0.02f) continue;
                speed[i] += ((goal - at[i]) * 34f - speed[i] * 7f) * dt;
                at[i] += speed[i] * dt;
                if (goal > 0f && at[i] > goal && speed[i] > 0f)
                {
                    speed[i] *= -0.25f;
                    at[i] = goal;
                    if (!landed[i]) { landed[i] = true; Sfx.Play(i % 2 == 0 ? "canvas_flip_1" : "canvas_flip_2", transform.position, 0.55f, Vary(), 12f); }
                }
                if (at[i] < 0f) { at[i] = 0f; speed[i] *= -0.2f; }
                canvas[i].Turn(Quaternion.AngleAxis(at[i], axis));
            }
        }

        protected override void Greet() { if (turned == 0) speed[0] += 26f; }
        protected internal override void StartOver() { turned = 0; }
    }

    /// <summary>Puddles of wet paint on the floor. Whoever steps into one takes the colour along for a dozen steps, and two colours make a third.</summary>
    [DisallowMultipleComponent]
    public sealed class PaintPuddles : RoomThing
    {
        const int Most = 60;
        const float Steps = 14f;
        static readonly int Tint_ = Shader.PropertyToID("_Tint");

        struct Puddle { public Vector3 At; public float Radius; public Color Colour; }
        readonly List<Puddle> puddles = new List<Puddle>(2);
        readonly MeshRenderer[] print = new MeshRenderer[Most];
        MaterialPropertyBlock block;
        Color wet;
        float left;
        int next, made;
        bool told;

        public override string Prompt => null;
        public override bool Available => false;
        public override void Interact(IPlayer player) { }

        void Start()
        {
            block = new MaterialPropertyBlock();
            for (int i = 1; HomeSpots.Find(Home.Id, "puddle_" + i, out var s); i++)
                puddles.Add(new Puddle { At = Home.World(s), Radius = s.Get(0, 0.25f), Colour = new Color(s.Get(1, 0.9f), s.Get(2, 0.4f), s.Get(3, 0.3f)) });
        }

        protected override void OnEnable() { base.OnEnable(); Footsteps.Fell += Step; }
        protected override void OnDisable() { Footsteps.Fell -= Step; base.OnDisable(); }

        void Step(Vector3 p, float yaw)
        {
            if (block == null) return;
            foreach (var u in puddles)
            {
                if (Flat(p - u.At).sqrMagnitude > (u.Radius + 0.05f) * (u.Radius + 0.05f) || Mathf.Abs(p.y - u.At.y) > 0.3f) continue;
                wet = left > 4f && Far(wet, u.Colour) > 0.1f ? Color.Lerp(wet, u.Colour, 0.5f) : u.Colour;
                left = Steps;
                Sfx.Play("paint_step", p, 0.6f, Vary(0.08f), 12f);
                Fx.Play(FxKind.Splash, p + Vector3.up * 0.02f, Vector3.up, 0.22f, u.Colour);
                if (!told) { told = true; Say("Ines will say: “I always wanted a floor like this.”"); }
                return;
            }
            if (left <= 0f || Home.Now != Home) return;
            Print(p, yaw, Mathf.Clamp01(left / Steps));
            left -= 1f;
        }

        static float Far(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        // The sole and the heel of a boot, 21 centimetres together.
        static Mesh Boot => PlayMesh.Get("Paint print", m =>
        {
            m.Where = Matrix4x4.TRS(new Vector3(0f, 0f, 0.035f), Quaternion.identity, new Vector3(0.042f, 1f, 0.068f));
            m.Lathe(14, new Vector2(1f, 0f), new Vector2(0f, 0.0004f));
            m.Where = Matrix4x4.TRS(new Vector3(0f, 0f, -0.072f), Quaternion.identity, new Vector3(0.034f, 1f, 0.032f));
            m.Lathe(12, new Vector2(1f, 0f), new Vector2(0f, 0.0004f));
        });

        void Print(Vector3 p, float yaw, float much)
        {
            var r = print[next];
            if (r == null) print[next] = r = PlayMesh.Show("Print", Boot, RoomPaint.Of("wet paint", Color.white, 0.75f), Home.Things);
            next = (next + 1) % Most;
            made++;
            float floor = Home.transform.TransformPoint(Home.Floor).y;
            r.transform.SetPositionAndRotation(new Vector3(p.x, floor + 0.004f + 0.0006f * (made % 7), p.z), Quaternion.Euler(0f, yaw + (made % 2 == 0 ? 7f : -7f), 0f));
            r.transform.localScale = new Vector3(1f, 1f, 1f) * Mathf.Lerp(0.72f, 1f, much);
            block.SetColor(Tint_, Color.Lerp(new Color(0.62f, 0.47f, 0.33f), wet, 0.25f + 0.75f * much)); // the last ones are only a breath of colour on the wood
            r.SetPropertyBlock(block);
            r.enabled = true;
        }

        protected internal override void StartOver()
        {
            left = 0f;
            told = false;
            foreach (var r in print) if (r != null) r.enabled = false;
        }
    }

    /// <summary>The big picture of the whale is nearly done. One corner is still bare: a few pencil lines, a small boat, and somebody in it who waves.
    /// Whoever takes the brush paints what the lines say, a little with every touch.</summary>
    [DisallowMultipleComponent]
    public sealed class BareCorner : RoomThing
    {
        readonly struct Stroke
        {
            public readonly float X, Y, Turn, Long, Wide, Bend, Waves, Thin;
            public readonly Color Paint;
            /// <summary>Where it begins, in metres from the middle of the picture, which way it goes, and how. thin: how wide it is at its beginning.</summary>
            public Stroke(float x, float y, float turn, float length, float wide, int rgb, float bend = 0f, float waves = 1f, float thin = 1f)
            { X = x; Y = y; Turn = turn; Long = length; Wide = wide; Bend = bend; Waves = waves; Thin = thin; Paint = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f); }
        }

        // The lines of the pencil are in tools/art/textures/homes.py. These follow them.
        static readonly (string prompt, string said, Stroke[] strokes)[] s_Steps =
        {
            ("Paint the sky", null, new[]
            {
                new Stroke(-0.600f, -0.052f, 1f, 0.52f, 0.064f, 0xF6D68E), new Stroke(-0.095f, -0.098f, 179f, 0.505f, 0.058f, 0xF4BE90), new Stroke(-0.600f, -0.131f, 0f, 0.53f, 0.020f, 0xE9A58C),
            }),
            ("Paint the water", "Water. Now something has to float on it.", new[]
            {
                new Stroke(-0.600f, -0.160f, 0f, 0.53f, 0.052f, 0x93C6B6), new Stroke(-0.080f, -0.207f, 180f, 0.52f, 0.058f, 0x4FA9A2), new Stroke(-0.600f, -0.257f, 1f, 0.53f, 0.060f, 0x2F9093),
                new Stroke(-0.085f, -0.309f, 181f, 0.515f, 0.062f, 0x25797F), new Stroke(-0.600f, -0.366f, 0f, 0.52f, 0.070f, 0x1C5D6C), new Stroke(-0.300f, -0.173f, 0f, 0.17f, 0.010f, 0xFDEBB8),
            }),
            ("Paint the boat", null, new[]
            {
                new Stroke(-0.492f, -0.304f, 2f, 0.186f, 0.040f, 0x7A4A2C, -0.012f), new Stroke(-0.498f, -0.292f, 2f, 0.198f, 0.012f, 0xD19556, -0.007f), new Stroke(-0.388f, -0.303f, 90f, 0.153f, 0.007f, 0x5E3A24),
            }),
            ("Paint the sails", "It wants to go already.", new[]
            {
                new Stroke(-0.377f, -0.160f, -76f, 0.126f, 0.064f, 0xFAF3E1, 0f, 1f, 0.05f), new Stroke(-0.398f, -0.176f, -102f, 0.112f, 0.050f, 0xE8694A, 0f, 1f, 0.05f),
            }),
            ("Paint whoever is in it", null, new[]
            {
                new Stroke(-0.4735f, -0.296f, 90f, 0.040f, 0.022f, 0xE9AE3A), new Stroke(-0.482f, -0.249f, 0f, 0.024f, 0.025f, 0xF2CBA2), new Stroke(-0.486f, -0.240f, 8f, 0.031f, 0.013f, 0xA84B26, 0.003f),
                new Stroke(-0.474f, -0.272f, 140f, 0.030f, 0.009f, 0xE9AE3A),
            }),
            ("Paint the scarf", "So that is who was missing.", new[]
            {
                new Stroke(-0.460f, -0.264f, 180f, 0.128f, 0.013f, 0xB8F5E6, 0.006f, 3f), new Stroke(-0.400f, -0.337f, 184f, 0.180f, 0.010f, 0xD8F1E8, 0.004f, 3f), new Stroke(-0.320f, -0.322f, 3f, 0.15f, 0.010f, 0xD8F1E8, 0.004f, 3f),
            }),
        };

        static readonly int Tint_ = Shader.PropertyToID("_Tint");
        const string Done = "corner";

        readonly List<Stroke> todo = new List<Stroke>(8);
        readonly List<Renderer> strokes = new List<Renderer>();
        MaterialPropertyBlock block;
        Transform sheet;
        Stroke wet;
        float grown = 1f, reach, dips;
        int step;

        /// <summary>The picture is finished, and it was the player who did it.</summary>
        internal static bool Finished => PersonalBest.Of(Done) >= s_Steps.Length;

        public override float Closely => 5f;
        public override string Prompt => step < s_Steps.Length ? s_Steps[step].prompt : "Look at the picture";
        public override bool Available => base.Available && grown >= 1f && todo.Count == 0;
        public override float Range => 1.7f;
        protected internal override bool Busy => grown < 1f || todo.Count > 0;

        void Start()
        {
            sheet = new GameObject("Strokes").transform;
            sheet.SetParent(transform, false);
            if (!HomeSpots.Find(Home.Id, "easel_middle", out var m) || !HomeSpots.Find(Home.Id, "easel", out var c)) { step = s_Steps.Length; return; }
            // The canvas leans back a little. Its middle and the middle of the bare corner tell how much.
            Vector3 right = m.Turn * Vector3.right, up = m.At - c.At;
            up = (up - right * Vector3.Dot(up, right)).normalized;
            sheet.SetPositionAndRotation(Home.World(m), Home.transform.rotation * Quaternion.LookRotation(Vector3.Cross(right, up), up));
            sheet.localScale = new Vector3(-1f, 1f, 1f); // x to the right of whoever stands before it
            block = new MaterialPropertyBlock();
            Recall();
        }

        void Recall()
        {
            step = Mathf.Clamp(Mathf.RoundToInt(PersonalBest.Of(Done)), 0, s_Steps.Length);
            for (int i = 0; i < step; i++) foreach (var s in s_Steps[i].strokes) Add(s, 1f);
        }

        Vector3 Place(in Stroke s, float along)
        {
            float a = s.Turn * Mathf.Deg2Rad;
            return sheet.TransformPoint(new Vector3(s.X + Mathf.Cos(a) * s.Long * along, s.Y + Mathf.Sin(a) * s.Long * along, 0f));
        }

        public override void Interact(IPlayer player)
        {
            if (step >= s_Steps.Length)
            {
                player.LookAt(transform.position, 2f);
                Say("Ines has signed it twice. The second one looks like yours.");
                return;
            }
            wet = s_Steps[step].strokes[0];
            dips = Time.time + 1.2f;
            Touch(player, Palm(Place(wet, 0f)), Paint);
        }

        Vector3 Palm(Vector3 tip) => PaintBrush.Palm(tip, transform.forward);

        void Paint()
        {
            if (step >= s_Steps.Length || todo.Count > 0) return;
            dips = 0f;
            todo.AddRange(s_Steps[step].strokes);
            step++;
            PersonalBest.Beat(Done, step);
            Next();
        }

        void Next()
        {
            wet = todo[0];
            todo.RemoveAt(0);
            Add(wet, 0f);
            grown = 0f;
            Sfx.Play("jump_cloth", Place(wet, 0.5f), 0.26f, 1.7f * Vary(), 8f);
        }

        void Add(in Stroke s, float length)
        {
            var r = PlayMesh.Show("stroke", Bristles(s), RoomPaint.Of("oil paint", Color.white, 0.42f), sheet, false);
            r.transform.localPosition = new Vector3(s.X, s.Y, 0.0004f * (strokes.Count + 1));
            r.transform.localRotation = Quaternion.Euler(0f, 0f, s.Turn);
            r.transform.localScale = new Vector3(Mathf.Max(0.02f, length), 1f, 1f);
            block.SetColor(Tint_, s.Paint);
            r.SetPropertyBlock(block);
            strokes.Add(r);
        }

        // Lies along +X from 0 to its length, hair by hair: ragged at both ends, a little darker where the brush was dry.
        static Mesh Bristles(Stroke s) => PlayMesh.Get($"Brush stroke {s.X} {s.Y} {s.Turn}", m =>
        {
            var dice = new System.Random((int)(s.X * 7919f) * 31 + (int)(s.Y * 6101f));
            float R(float a, float b) => a + (float)dice.NextDouble() * (b - a);
            int hairs = Mathf.Clamp(Mathf.RoundToInt(s.Wide / 0.0035f), 3, 16);
            const int Along = 14;
            for (int h = 0; h < hairs; h++)
            {
                float y0 = h / (float)hairs - 0.5f, y1 = (h + 1.15f) / hairs - 0.5f, ragged = Mathf.Min(0.022f, s.Long * 0.12f);
                float from = R(-0.3f, 0.6f) * ragged, to = s.Long + R(-1.2f, 0.4f) * ragged, tall = R(0.00005f, 0.00030f), dark = R(0.45f, 1f), phase = R(0f, 6f);
                for (int k = 0; k < Along; k++)
                {
                    float a = Mathf.Lerp(from, to, k / (float)Along), b = Mathf.Lerp(from, to, (k + 1f) / Along);
                    m.Paint = new Color(Mathf.Clamp01(dark + 0.18f * Mathf.Sin(a * 60f + phase)), R(0.2f, 0.8f), 0f, 0f);
                    Vector3 P(float x, float y)
                    {
                        float t = Mathf.Clamp01(x / s.Long);
                        return new Vector3(x, y * s.Wide * Mathf.Lerp(s.Thin, 1f, t) + s.Bend * Mathf.Sin(t * Mathf.PI * s.Waves), tall);
                    }
                    Vector3 p = P(a, y0), q = P(a, y1), r = P(b, y1), u = P(b, y0);
                    m.Face(p, q, r, u);
                    m.Face(u, r, q, p); // the sheet is turned over, so it is seen from behind
                }
            }
        });

        protected override void Tick(float dt)
        {
            if (Player.Exists && (Busy || Time.time < dips)) Player.Current.Brush(Place(wet, Busy ? Ease(grown) : 0f), wet.Paint);
            if (grown >= 1f)
            {
                if (todo.Count > 0) Next();
                return;
            }
            grown = Mathf.Min(1f, grown + dt / Mathf.Lerp(0.16f, 0.42f, wet.Long / 0.5f));
            float e = Ease(grown);
            strokes[strokes.Count - 1].transform.localScale = new Vector3(Mathf.Max(0.02f, e), 1f, 1f);
            if (Player.Exists && Time.time > reach) { reach = Time.time + 0.07f; Player.Current.Reach(Palm(Place(wet, e))); }
            if (grown < 1f || todo.Count > 0) return;
            if (s_Steps[step - 1].said != null) Say(s_Steps[step - 1].said);
            if (step < s_Steps.Length) return;
            Fx.Play(FxKind.Sparkle, Place(wet, 0.5f), transform.forward, 0.8f);
            Sfx.Play("discover", transform.position, 0.4f, 1f, 16f);
        }

        protected override void OnDisable()
        {
            // Whoever leaves in the middle of a stroke finds it finished.
            while (sheet != null && todo.Count > 0) { Add(todo[0], 1f); todo.RemoveAt(0); }
            if (grown < 1f && strokes.Count > 0) { grown = 1f; foreach (var r in strokes) if (r != null) r.transform.localScale = Vector3.one; }
            base.OnDisable();
        }

        protected internal override void StartOver()
        {
            todo.Clear();
            foreach (var r in strokes) if (r != null) Destroy(r.gameObject);
            strokes.Clear();
            grown = 1f;
            if (block != null) Recall(); else step = 0;
        }
    }
}
