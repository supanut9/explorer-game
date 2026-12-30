using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A quilt under the open sky. Lie down, look from star to star and join them with lines: they are the real stars of the night,
    /// so a picture turns with the sky, stays where it was drawn, and is a small tune as well. Forward is where the feet point.</summary>
    [DefaultExecutionOrder(5000)] // the camera rig has to be done before the view is borrowed
    [DisallowMultipleComponent]
    public sealed class StarPictures : Mount
    {
        struct Picture { public int First, Count; public string Name; public Vector3 Middle; }

        const int MostPictures = 12, MostStars = 40;
        const float Reach = 5.5f, Touching = 2.6f; // degrees around the middle of the view: a star is picked, a star is joined
        static readonly string[][] s_Closed =
        {
            new[] { "The Slice of Toast", "The Tent", "The Sail" }, new[] { "The Tea Towel", "The Table", "The Kite That Stayed" }, new[] { "The House", "The Shirt" }, new[] { "The Potato", "The Pond", "The Big Pan" }
        };
        static readonly string[][] s_Open =
        {
            new[] { "The Bent Spoon", "The Elbow", "The Tick" }, new[] { "The Chair, Seen From the Side", "The Zigzag" }, new[] { "The Fishing Rod", "The Loose Thread" }, new[] { "The Long Way Home", "The Goat Path" }
        };
        static readonly string[] s_Notes = { "handpan_1", "handpan_2", "handpan_3", "handpan_4", "handpan_5", "handpan_6", "handpan_7", "handpan_8" };
        static readonly int StarTurn_ = Shader.PropertyToID("_SwStarTurn"), Night_ = Shader.PropertyToID("_SwNight"), Look_ = Shader.PropertyToID("_Look");

        static Vector3[] s_Stars; // directions in the star map
        static float[] s_Bright;

        readonly List<int> joined = new List<int>(256); // the stars of all pictures, one after the other
        readonly List<Picture> pictures = new List<Picture>(MostPictures);
        readonly List<Vector3> v = new List<Vector3>(1024);
        readonly List<Vector4> to = new List<Vector4>(1024), uv = new List<Vector4>(1024);
        readonly List<int> tri = new List<int>(1536);
        Mesh drawn, pen;
        MeshRenderer sky, tool;
        MaterialPropertyBlock glow;
        Matrix4x4 stars;
        Press use;
        float yaw, pitch, goYaw, goPitch, watch, dwell, held, tune, seen, begun, mow;
        int chosen = -1, last = -1, first, playing = -1, played, watched = -1;
        bool drawing, latched, told, eager, asked;

        public override string Prompt => Out > 0.4f ? "Draw in the stars" : "Lie down and look up";
        public override float Range => 1.6f;
        public override Vector3 Focus => transform.TransformPoint(new Vector3(0f, 0.35f, -0.2f));
        protected internal override bool Busy => base.Busy || watch > 0f;

        /// <summary>For the robots: stars joined so far, and finished pictures.</summary>
        internal int Joined => joined.Count;
        internal int Count => pictures.Count;
        internal string Notes => $"{(s_Stars != null ? s_Stars.Length : 0)} stars, chosen {chosen}, drawing {drawing}, night {Out:F2}, use {use.Down} {use.Held}, {stars.GetRow(0)} {stars.GetRow(1)} {stars.GetRow(2)}, yaw {yaw:F0} pitch {pitch:F0}";

        /// <summary>How much of the night sky shows, 0..1.</summary>
        static float Out => Shader.GetGlobalVector(Night_).x;

        void Start()
        {
            Vector3 at = transform.position;
            var quilt = ThingShapes.Draw("quilt", PlayMesh.Get($"Star quilt {at.x:0.0} {at.z:0.0}", Quilt), null, transform);
            var r = quilt.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("cloth_indigo"), ThingShapes.Paint("cloth_sky"), ThingShapes.Paint("cloth_cream"), ThingShapes.Paint("cloth_coral") };
            r.enabled = true;
            var look = PlayMesh.Look("StarPicture");
            drawn = Blank("Star pictures");
            pen = Blank("Star pen");
            sky = PlayMesh.Show("pictures", drawn, look, transform);
            tool = PlayMesh.Show("pen", pen, look, transform);
            sky.enabled = tool.enabled = false;
            glow = new MaterialPropertyBlock();
        }

        static Mesh Blank(string name)
        {
            var m = new Mesh { name = name };
            m.MarkDynamic();
            return m;
        }

        // Patches of cloth that lie on the ground as it is, and a pillow.
        void Quilt(PlayMesh m)
        {
            const int nx = 10, nz = 16;
            const float w = 1.35f, l = 2.15f;
            Vector3 P(int i, int j)
            {
                Vector3 p = new Vector3((i / (float)nx - 0.5f) * w, 0f, (j / (float)nz - 0.5f) * l);
                Vector3 q = transform.TransformPoint(p);
                float ground = Island.Ready ? Island.Height(q.x, q.z) - transform.position.y : 0f;
                bool rim = i == 0 || j == 0 || i == nx || j == nz;
                p.y = ground + (rim ? 0.004f : 0.028f + 0.012f * Mathf.Sin(i * 2.3f + j * 1.1f) * Mathf.Cos(j * 1.7f - i * 0.6f));
                return p;
            }
            for (int part = 0; part < 2; part++)
            {
                if (part > 0) m.NextPart();
                for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    if ((((i / 2) + (j / 2)) & 1) != part) continue;
                    m.Paint = new Color(1f, 0.42f + 0.04f * ((i / 2 * 3 + j / 2 * 5) % 5), 0.1f, 0f);
                    m.Face(P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j));
                }
            }
            m.NextPart();
            m.Paint = new Color(1f, 0.55f, 0.1f, 0f);
            m.Where = Matrix4x4.TRS(P(nx / 2, 3) + new Vector3(0f, 0.045f, 0.10f), Quaternion.Euler(4f, 3f, 0f), Vector3.one);
            m.Cushion(0.68f, 0.18f, 0.05f, 0.44f); // thick enough for a head that looks at the stars
            m.NextPart();
            m.Paint = new Color(1f, 0.5f, 0.2f, 0f);
            m.Tube(0.0085f, 6, true, PlayMesh.Seam(0.68f, 0.44f));
            m.Where = Matrix4x4.identity;
        }

        /// <summary>The brighter stars, thrown with the same dice as in SkySystem and laid out as in SwSky.shader (StarLayer, 30 squares to a side).</summary>
        static void Learn()
        {
            if (s_Stars != null) return;
            var dice = new Unity.Mathematics.Random(90210u);
            var cells = new uint[128 * 128];
            for (int i = 0; i < cells.Length; i++) cells[i] = dice.NextUInt();
            var found = new List<Vector3>(512);
            var bright = new List<float>(512);
            for (int face = 0; face < 6; face++)
            for (int x = 0; x < 30; x++)
            for (int y = 0; y < 30; y++)
            {
                int axis = face >> 1, sign = (face & 1) == 0 ? 1 : -1;
                uint r = cells[((y + (sign > 0 ? 0 : 61)) & 127) * 128 + ((x + (axis == 0 ? 0 : axis == 1 ? 43 : 87)) & 127)];
                float rx = (r & 255u) / 255f, ry = ((r >> 8) & 255u) / 255f, rz = ((r >> 16) & 255u) / 255f, rw = (r >> 24) / 255f;
                if (rz < 0.88f || Mathf.Repeat(rw * 7f + rx, 1f) >= 0.55f) continue;
                float a = Spread((x + 0.2f + 0.6f * rx) / 15f - 1f), b = Spread((y + 0.2f + 0.6f * ry) / 15f - 1f);
                found.Add((axis == 0 ? new Vector3(sign, a, b) : axis == 1 ? new Vector3(a, sign, b) : new Vector3(a, b, sign)).normalized);
                bright.Add(Mathf.Pow(rz, 8f));
            }
            s_Bright = bright.ToArray();
            s_Stars = found.ToArray();
        }

        // Undoes uv * (1.2733 - 0.2733 * abs(uv)).
        static float Spread(float w) => Mathf.Sign(w) * (1.2733f - Mathf.Sqrt(Mathf.Max(0f, 1.2733f * 1.2733f - 4f * 0.2733f * Mathf.Abs(w)))) / (2f * 0.2733f);

        // ---------------------------------------------------------------- lying there
        public override void Interact(IPlayer player)
        {
            Learn();
            Vector3 at = transform.TransformPoint(new Vector3(0f, 0.07f, 0.06f));
            TakeHold(player, PlayerPose.LieDown, transform, at, transform.rotation);
            yaw = goYaw = transform.eulerAngles.y;
            pitch = goPitch = 38f;
            use.Swallow();
            chosen = last = playing = watched = -1;
            drawing = latched = eager = asked = false;
            seen = 0f;
            Sfx.Play("jump_cloth", at, 0.4f, 0.8f, 14f);
            Frame(3.4f, 0.6f, 58f);
            if (Out < 0.35f) Hint("It is too bright to see stars now. Come back at night.", 4f);
        }

        protected override void Ride(float dt)
        {
            if (WantsOff) { Rise(); return; }
            Vector2 look = GameInput.LookValue, stick = Rider.RawInput;
            float feel = Settings.LookSpeed * (GameInput.Gamepad ? 80f * dt : 2.1f), over = 1f / Mathf.Max(0.35f, Mathf.Cos(pitch * Mathf.Deg2Rad));
            goYaw += (look.x * feel + stick.x * 42f * dt) * over;
            goPitch = Mathf.Clamp(goPitch + look.y * feel * (Settings.InvertY ? -1f : 1f) + stick.y * 42f * dt, 2f, 86f);
            if (chosen >= 0 && look.sqrMagnitude < 0.0004f && stick.sqrMagnitude < 0.02f && Out > 0.35f)
            {
                // a hand that rests is led to the star it means
                Vector3 star = Quaternion.Inverse(stars.rotation) * s_Stars[chosen];
                float lead = 1f - Mathf.Exp(-dt * 2.2f);
                goYaw += Mathf.DeltaAngle(goYaw, Mathf.Atan2(star.x, star.z) * Mathf.Rad2Deg) * lead;
                goPitch = Mathf.Clamp(goPitch + (Mathf.Asin(Mathf.Clamp(star.y, -1f, 1f)) * Mathf.Rad2Deg - goPitch) * lead, 2f, 86f);
            }
            float k = 1f - Mathf.Exp(-dt * 9f);
            yaw += (goYaw - yaw) * k;
            pitch += (goPitch - pitch) * k;
            stars = Shader.GetGlobalMatrix(StarTurn_);
            Vector3 middle = stars.MultiplyVector(Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward).normalized;
            if (Settled) Rider.LookAt(Rider.Head.position + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * 20f, 0.3f);
            use.Read(GameInput.UseHeld, dt);

            bool night = Out > 0.35f;
            if (night && !asked && Settled) { asked = true; WeatherDirector.Current?.Clear(180f, 7f); } // the clouds make room for whoever lies down to look
            if (night) Draw(middle, dt); else if (drawing) End(false);
            if (night && !told && Since > 1.4f) Tell(GameInput.Gamepad ? "[Use] joins stars, left stick looks around" : "Hold the left mouse button and draw from star to star", Rider.Head.position + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * 6f); else Quiet();
            Watch(middle, night, dt);
            Tune(dt);
            Pen(middle, night);
        }

        void Rise()
        {
            if (drawing) End(true);
            Vector3 from = transform.position;
            if (!WayOut(from, transform.eulerAngles.y + 90f, 1.05f, out Vector3 feet)) feet = Rider.Position;
            StepOff(feet, transform.eulerAngles.y, 0.6f, 0.05f);
        }

        // ---------------------------------------------------------------- joining stars
        void Draw(Vector3 middle, float dt)
        {
            // the star nearest to the middle, a bright one rather than a faint one
            float best = Mathf.Cos(Reach * Mathf.Deg2Rad);
            int near = -1;
            for (int i = 0; i < s_Stars.Length; i++)
            {
                float d = Vector3.Dot(s_Stars[i], middle);
                if (d < 0.99f) continue;
                d += s_Bright[i] * 0.0008f + (i == chosen ? 0.0004f : 0f);
                if (d > best) { best = d; near = i; }
            }
            dwell = near == chosen ? dwell + dt : 0f;
            chosen = near;

            if (use.Down && drawing) { End(true); return; }
            eager = use.Down || eager && GameInput.UseHeld; // pressed beside a star: the line begins at the first one the eye comes to
            if (!drawing && eager)
            {
                if (chosen < 0 || pictures.Count >= MostPictures && !Forget()) return;
                eager = false;
                drawing = true;
                latched = false;
                held = 0f;
                first = joined.Count;
                last = -1;
                begun = Time.time;
                Join(chosen);
                return;
            }
            if (!drawing) return;
            held += dt;
            if (chosen >= 0 && chosen != last && dwell > 0.05f && Vector3.Dot(s_Stars[chosen], middle) > Mathf.Cos(Touching * Mathf.Deg2Rad)) { told = true; Join(chosen); if (!drawing) return; }
            if (latched || GameInput.UseHeld) return;
            // A tap goes on drawing until the next tap. Whoever holds the button draws until it is let go.
            if (held < 0.35f && joined.Count - first < 2) latched = true; else End(true);
        }

        void Join(int star)
        {
            int n = joined.Count - first;
            // back along the same line: take the last one away again
            if (n >= 2 && joined[joined.Count - 2] == star) { joined.RemoveAt(joined.Count - 1); last = star; Sfx.Play2D("page_turn", 0.16f, 1.5f); Build(); return; }
            joined.Add(star);
            last = star;
            Note(star, 0.4f);
            Build();
            if (n >= 3 && joined[first] == star || n + 1 >= MostStars) End(true);
        }

        void Note(int star, float volume)
        {
            float high = (Quaternion.Inverse(stars.rotation) * s_Stars[star]).y; // the higher the star, the higher the note
            Sfx.Play2D(s_Notes[Mathf.Clamp((int)(high * 8.5f), 0, 7)], volume, 1f);
        }

        void End(bool keep)
        {
            drawing = latched = false;
            int n = joined.Count - first;
            if (!keep || n < 3) { joined.RemoveRange(first, n); Build(); return; }
            bool closed = joined[first] == joined[joined.Count - 1];
            int points = closed ? n - 1 : n;
            Vector3 sum = Vector3.zero;
            for (int i = first; i < joined.Count; i++) sum += s_Stars[joined[i]];
            var names = (closed ? s_Closed : s_Open)[Mathf.Clamp(points - 3, 0, 3)];
            string name = names[(pictures.Count + points) % names.Length];
            foreach (var p in pictures) if (p.Name == name) { name = names[(pictures.Count + points + 1) % names.Length]; break; }
            pictures.Add(new Picture { First = first, Count = n, Name = name, Middle = sum.normalized });
            Build();
            watched = pictures.Count - 1;
            playing = pictures.Count - 1;
            played = 0;
            tune = -0.5f;
            Hud.Screen?.Toast(name, $"{points} stars. {(points > 7 ? "Nobody is going to believe this one." : closed ? "It was there all along." : "Easy to see, once it has a name.")}", "stargazing");
        }

        /// <summary>Makes room: the oldest picture goes back to being stars.</summary>
        bool Forget()
        {
            var old = pictures[0];
            joined.RemoveRange(old.First, old.Count);
            pictures.RemoveAt(0);
            for (int i = 0; i < pictures.Count; i++) { var p = pictures[i]; p.First -= old.Count; pictures[i] = p; }
            playing = watched = -1;
            return true;
        }

        // ---------------------------------------------------------------- looking at them again
        void Watch(Vector3 middle, bool night, float dt)
        {
            if (drawing || !night) return;
            int near = -1;
            float best = 0.985f;
            for (int i = 0; i < pictures.Count; i++)
            {
                float d = Vector3.Dot(pictures[i].Middle, middle);
                if (d > best) { best = d; near = i; }
            }
            if (near == watched) { seen = 0f; return; }
            if ((seen += dt) < 0.6f) return;
            seen = 0f;
            watched = near;
            if (near < 0) return;
            Hud.Screen?.Caption(pictures[near].Name, 2.6f);
            playing = near;
            played = 0;
            tune = 0f;
        }

        void Tune(float dt)
        {
            if (playing < 0) return;
            tune += dt;
            var p = pictures[playing];
            if (drawing || played >= p.Count && tune > 0.6f) { playing = -1; return; }
            if (played >= p.Count || tune < 0f || played > 0 && tune < 0.24f) return;
            tune = 0f;
            Note(joined[p.First + played++], 0.32f);
        }

        // ---------------------------------------------------------------- showing
        void Line(Vector3 a, Vector3 b, float size, float light, float phase)
        {
            int k = v.Count;
            for (int q = 0; q < 4; q++)
            {
                v.Add(a);
                to.Add(new Vector4(b.x, b.y, b.z, size));
                uv.Add(new Vector4((q & 1) * 2f - 1f, q >> 1, light, phase));
            }
            tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k + 3);
        }

        void Upload(Mesh mesh, MeshRenderer show)
        {
            mesh.Clear();
            show.enabled = v.Count > 0 && show.sharedMaterial != null;
            if (v.Count == 0) return;
            mesh.SetVertices(v);
            mesh.SetUVs(0, to);
            mesh.SetUVs(1, uv);
            mesh.SetTriangles(tri, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f); // the sky is everywhere
            v.Clear();
            to.Clear();
            uv.Clear();
            tri.Clear();
        }

        void Build()
        {
            void Strand(int from, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 a = s_Stars[joined[from + i]];
                    if (i + 1 < count || i == 0 || joined[from + i] != joined[from]) Line(a, a, 0.013f, 0.8f, (joined[from + i] % 17) / 17f);
                    if (i > 0) Line(s_Stars[joined[from + i - 1]], a, 0.0024f, 0.34f, 0f);
                }
            }
            foreach (var p in pictures) Strand(p.First, p.Count);
            int open = pictures.Count > 0 ? pictures[pictures.Count - 1].First + pictures[pictures.Count - 1].Count : 0;
            if (joined.Count > open) Strand(open, joined.Count - open);
            Upload(drawn, sky);
        }

        // What moves every frame: the ring of light on the chosen star, the loose end of the line, and the star that is sounding.
        void Pen(Vector3 middle, bool night)
        {
            if (night)
            {
                if (chosen >= 0) Line(s_Stars[chosen], s_Stars[chosen], 0.018f + 0.004f * Mathf.Sin(Time.time * 6f), 0.75f, 0.3f);
                if (drawing && last >= 0) Line(s_Stars[last], chosen >= 0 && chosen != last ? s_Stars[chosen] : middle, 0.0024f, 0.45f, 0f);
                else Line(middle, middle, 0.0045f, 0.35f, 0.6f);
                if (playing >= 0 && played > 0 && played <= pictures[playing].Count)
                {
                    int i = pictures[playing].First + played - 1;
                    float ring = Mathf.Clamp01(1f - tune / 0.6f);
                    Line(s_Stars[joined[i]], s_Stars[joined[i]], 0.030f, 1.6f * ring, 0.1f);
                    if (played > 1) Line(s_Stars[joined[i - 1]], s_Stars[joined[i]], 0.0042f, 1.1f * ring, 0f);
                }
            }
            Upload(pen, tool);
            glow.SetVector(Look_, new Vector4(drawing ? Mathf.Clamp01((Time.time - begun) * 2f) * 0.6f : 0f, 0f, 0f, 0f));
            sky.SetPropertyBlock(glow);
        }

        protected override void Live(float dt) => PlayMesh.KeepDown(ref mow, transform.position, 1.9f);

        protected override void Left()
        {
            if (drawing) End(false);
            chosen = playing = -1;
            if (tool != null) tool.enabled = false;
        }

        // ---------------------------------------------------------------- the view from the pillow
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            bool on = Rider != null && !SteppingOff && Since > 0.5f;
            watch = Comfort.CalmCamera ? on ? 1f : 0f : Mathf.MoveTowards(watch, on ? 1f : 0f, dt / (on ? 1.5f : 0.7f));
            if (watch <= 0f || !Game.Playing || !Player.Exists) return;
            var rig = Cam.Rig;
            var cam = rig != null && !rig.InFilm ? rig.Camera : null;
            if (cam == null) return;
            Vector3 view = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            float e = Ease(watch), s = Time.time;
            Quaternion look = Quaternion.LookRotation(view, Vector3.up) * Quaternion.Euler(Mathf.Sin(s * 1.1f) * 0.12f, Mathf.Sin(s * 0.7f) * 0.10f, 0f); // breathing
            var t = cam.transform;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, transform.TransformPoint(new Vector3(0f, 0.95f, -0.5f)), e), Quaternion.Slerp(t.rotation, look, e));
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, drawing ? 50f : 58f, e);
        }

        protected internal override void StartOver()
        {
            base.StartOver();
            watch = 0f;
            told = false;
            joined.Clear();
            pictures.Clear();
            chosen = last = playing = watched = -1;
            drawing = false;
            if (drawn == null) return;
            drawn.Clear();
            pen.Clear();
            sky.enabled = tool.enabled = false;
        }

        void OnDestroy()
        {
            if (drawn != null) Destroy(drawn);
            if (pen != null) Destroy(pen);
        }
    }
}
