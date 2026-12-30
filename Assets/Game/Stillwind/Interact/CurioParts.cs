using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    // The loose parts of some props: boards that swing round, a flag that drops, washing on a line, a stone bird with a secret.
    // Every model comes in one piece; ThingShapes.Loosen cuts the parts free when the world loads.
    public sealed partial class Curio
    {
        // ---------------------------------------------------------------- crystals
        static readonly int Glow_ = Shader.PropertyToID("_Glow");
        static readonly Vector3 s_Dim = new Vector3(0.048f, 0.125f, 0.16f), s_Bright = new Vector3(0.42f, 1.15f, 1.55f); // light it gives off at rest and when it has just been tapped
        static readonly List<Curio> s_Family = new List<Curio>();
        static MaterialPropertyBlock s_Lit;
        MeshRenderer[] glass;
        float shine, due; // how much light is left, 1 right after the tap; seconds until it answers another one
        int tone;

        /// <summary>It sounds and lights up from inside.</summary>
        void Chime(int note, float loud)
        {
            Sfx.Play(s_Tones[note % s_Tones.Length], Focus, kind.Loud * loud, 1f, 34f);
            shine = 1f;
        }

        /// <summary>The crystals around it answer, the nearest first, each with the next note.</summary>
        void Echo()
        {
            const float far = 26f;
            Vector3 here = transform.position;
            s_Family.Clear();
            foreach (var i in All)
                if (i is Curio c && c != this && c.kind != null && c.kind.Does == Does.Ring && (c.transform.position - here).sqrMagnitude < far * far) s_Family.Add(c);
            s_Family.Sort((a, b) => (a.transform.position - here).sqrMagnitude.CompareTo((b.transform.position - here).sqrMagnitude));
            for (int i = 0; i < s_Family.Count; i++)
            {
                s_Family[i].due = 0.5f + 0.34f * i;
                s_Family[i].tone = said + i;
            }
        }

        void Gleam(float dt)
        {
            if (due > 0f && (due -= dt) <= 0f)
            {
                Chime(tone, 0.6f);
                Fx.Play(kind.Fx, Focus, Vector3.up, kind.Puff * 0.6f, kind.Tint);
            }
            if (shine <= 0f) return;
            shine = Mathf.Max(0f, shine - dt / 2.8f);
            glass ??= GetComponentsInChildren<MeshRenderer>(true);
            s_Lit ??= new MaterialPropertyBlock();
            Vector3 light = Vector3.Lerp(s_Dim, s_Bright, shine * shine);
            foreach (var r in glass)
            {
                if (r == null) continue;
                var looks = r.sharedMaterials;
                for (int i = 0; i < looks.Length; i++)
                {
                    if (looks[i] == null || !looks[i].name.StartsWith("crystal", StringComparison.Ordinal)) continue;
                    s_Lit.Clear();
                    s_Lit.SetVector(Glow_, new Vector4(light.x, light.y, light.z, 1f));
                    r.SetPropertyBlock(shine > 0f ? s_Lit : null, i);
                }
            }
        }

        /// <summary>One part on a hinge. It follows its goal at its own pace and swings out like a real thing. Costs nothing at rest.</summary>
        sealed class Hinge
        {
            readonly Part part;
            readonly Vector3 axis;
            readonly float stiff, damp, pace, stop;
            Sway swing;
            float at;
            bool calm = true;

            public Hinge(Transform model, string name, Vector3 pivot, Vector3 axis, float stiff, float damp, float pace, Predicate<Bounds> pieces, float stop = float.MaxValue)
            {
                part = new Part(model, ThingShapes.Loosen(model, name, pivot, pieces));
                this.axis = axis;
                this.stiff = stiff;
                this.damp = damp;
                this.pace = pace;
                this.stop = stop;
            }

            /// <summary>Degrees from how it was modelled.</summary>
            public float Goal { get; private set; }
            public bool Calm => calm;
            public Transform T => part.T;

            public void Aim(float angle) { if (angle == Goal) return; Goal = angle; calm = false; }
            public void Kick(float speed) { swing.V += speed; calm = false; }
            /// <summary>All the way round, and back to where it was.</summary>
            public void Whirl(float degrees) { swing.X -= degrees; calm = false; }

            /// <summary>There at once. Only for when nobody looks.</summary>
            public void Put(float angle)
            {
                Goal = at = swing.X = angle;
                swing.V = 0f;
                calm = true;
                part.Turn(Quaternion.AngleAxis(angle, axis));
            }

            public void Step(float dt, float push = 0f)
            {
                if (calm && push == 0f) return;
                at = Mathf.MoveTowards(at, Goal, pace * dt);
                swing.Step(dt, stiff, damp, at * stiff + push);
                if (swing.X > stop) { swing.X = stop; swing.V *= -0.35f; } // something solid is behind it
                calm = push == 0f && at == Goal && Mathf.Abs(swing.X - Goal) < 0.05f && Mathf.Abs(swing.V) < 0.4f;
                if (calm) { swing.X = Goal; swing.V = 0f; }
                part.Turn(Quaternion.AngleAxis(swing.X, axis));
            }
        }

        // Where the parts are, measured in the models (metres, front is +Z).
        static readonly (float low, float high, float yaw)[] s_Boards = { (1.75f, 2.04f, -77.4f), (1.49f, 1.755f, 119.9f), (1.11f, 1.45f, -125.5f) };
        static readonly (float from, float to, float high)[] s_Washing = { (-2f, -0.98f, 1.924f), (-0.76f, -0.2f, 1.853f), (-0.14f, 0.92f, 1.85f), (0.95f, 2.1f, 1.925f) };
        // The notices on the board, left to right, top row first.
        static readonly Rect[] s_Notes = { new Rect(-0.605f, 1.23f, 0.24f, 0.29f), new Rect(-0.325f, 1.09f, 0.28f, 0.36f), new Rect(0.3f, 1.12f, 0.31f, 0.39f), new Rect(-0.62f, 0.77f, 0.27f, 0.35f), new Rect(-0.06f, 0.81f, 0.29f, 0.35f), new Rect(0.28f, 0.76f, 0.28f, 0.29f) };
        static readonly Vector3[] s_Bees = { new Vector3(-0.115f, 0.548f, 0.275f), new Vector3(0.097f, 0.811f, 0.211f), new Vector3(-0.131f, 0.709f, 0.23f), new Vector3(-0.012f, 0.893f, 0.172f) };
        static readonly string[] s_NoPost = { "Nothing new. I did only just look.", "Empty, apart from a polite spider.", "The flag is down for a reason." };
        static readonly string[] s_Paints = { "cloth_coral", "cloth_mustard", "cloth_teal", "cloth_cream", "cloth_indigo" };

        Hinge[] hinges;
        Part core;             // leans in place of the whole model when the rest of it lies on the ground
        Breeze wind;
        float facing;

        void Loosen()
        {
            switch (kind.Does)
            {
                case Does.Way:
                    hinges = new Hinge[s_Boards.Length];
                    for (int b = 0; b < hinges.Length; b++)
                    {
                        var (low, high, _) = s_Boards[b];
                        hinges[b] = new Hinge(transform, "board " + b, new Vector3(0f, (low + high) * 0.5f, 0f), Vector3.up, 14f, 2.3f, 190f,
                            p => p.min.y > low && p.max.y < high && p.center.y > (low + high) * 0.5f - 0.1f); // the rope right below the lowest board stays on the post
                    }
                    MakeSolid();
                    MakeLetters();
                    PointBoards();
                    break;
                case Does.Post:
                    hinges = new[]
                    {
                        new Hinge(transform, "door", new Vector3(0f, 1.026f, 0.186f), Vector3.right, 90f, 7f, 260f, p => p.center.z > 0.236f && p.min.y > 1f),
                        new Hinge(transform, "flag", new Vector3(-0.148f, 1.11f, -0.1f), Vector3.right, 150f, 8f, 420f, p => p.center.x < -0.142f && p.min.y > 1.08f, 93f),
                    };
                    break;
                case Does.Wash:
                    hinges = new Hinge[s_Washing.Length];
                    side = new float[s_Washing.Length];
                    for (int i = 0; i < hinges.Length; i++)
                    {
                        var (from, to, high) = s_Washing[i];
                        hinges[i] = new Hinge(transform, "washing " + i, new Vector3(0f, high, 0f), Vector3.right, 26f, 2f, 420f, p => p.center.y > 0.65f && p.size.x < 1.3f && p.center.x > from && p.center.x < to);
                    }
                    break;
                case Does.News:
                    hinges = new Hinge[s_Notes.Length];
                    for (int i = 0; i < hinges.Length; i++)
                    {
                        Rect r = s_Notes[i];
                        hinges[i] = new Hinge(transform, "notice " + i, new Vector3(r.center.x, r.yMax - 0.03f, 0.006f), Vector3.right, 70f, 5f, 170f,
                            p => p.min.z > -0.003f && p.max.z < 0.03f && r.Contains(new Vector2(p.center.x, p.center.y)), 0f);
                    }
                    break;
                case Does.Pot:
                    core = new Part(transform, ThingShapes.Loosen(transform, "pot", Vector3.zero, p => Mathf.Abs(p.center.z) < 0.3f));
                    break;
                case Does.Hive:
                    bees = new Part[s_Bees.Length];
                    for (int i = 0; i < bees.Length; i++)
                    {
                        Vector3 at = s_Bees[i];
                        bees[i] = new Part(transform, ThingShapes.Loosen(transform, "bee " + i, at, p => (p.center - at).sqrMagnitude < 0.04f * 0.04f && p.size.sqrMagnitude < 0.09f * 0.09f));
                    }
                    break;
                case Does.Line:
                    cork = ThingShapes.Loosen(transform, "float", Cork, b => b.min.y > 1f && b.max.y < 1.25f && b.min.z > 0.25f);
                    line = ThingShapes.Loosen(transform, "parked line", Tip, b => b.min.y > 0.84f && b.min.z > 0.15f);
                    Dangle();
                    break;
                case Does.Paint:
                    hinges = new[] { new Hinge(transform, "palette", new Vector3(0.335f, 0.7f, 0.118f), Vector3.forward, 42f, 1.5f, 200f,
                        p => p.center.x > 0.2f && p.center.y > 0.45f && p.center.y < 0.66f && p.center.z > 0.125f) };
                    dabs = new Transform[14];
                    break;
                case Does.Hat:
                    hinges = new[] { new Hinge(transform, "hat", new Vector3(0f, 1.7f, -0.15f), Vector3.right, 120f, 9f, 220f, p => p.max.y > 1.77f, 3f) };
                    break;
                case Does.Hop:
                    hinges = new[] { new Hinge(transform, "pitchfork", new Vector3(-0.5f, 0f, 1.07f), new Vector3(0.93f, 0f, 0.37f), 460f, 5f, 200f, p => p.center.x < -0.35f && p.center.z > 0.65f) };
                    break;
                case Does.Bath:
                    hinges = new[] { new Hinge(transform, "stone bird", new Vector3(-0.33f, 0.84f, 0.235f), Vector3.up, 60f, 8f, 90f,
                        p => p.center.y > 0.86f && p.center.x > -0.5f && p.center.x < -0.15f && p.center.z > 0.15f && p.center.z < 0.32f) };
                    break;
            }
        }

        // Things that happen while nobody is near.
        protected internal override void Dream() { if (!pointed) PointBoards(); }

        protected internal override void WokeUp()
        {
            PointBoards();
            if (kind == null || hinges == null) return;
            if (kind.Does == Does.Post && !post && Time.time > postAt) { post = true; hinges[1].Put(0f); }
            if (kind.Does != Does.Bath || Time.time < birdAt) return;
            birdAt = Time.time + 60f;
            if (!met) return;
            hinges[0].Put((hinges[0].Goal > 0f ? -1f : 1f) * UnityEngine.Random.Range(35f, 80f));
            turned = true;
        }

        void Move(float dt)
        {
            if (!pointed) PointBoards(); // the island was not ready yet
            if (fly > 0f) Fly(dt);
            if (stones > 0 && tumble <= 0f) Pile(dt);
            if (itch > 0f) Itch(dt);
            if (rattles > 0 && Time.time > rattleAt) Rattle();
            if (crabRun > 0f) Scuttle(dt);
            if (dabbing > 0f) Dabbing(dt);
            if (dips > 0f && Player.Exists) { dips -= dt; Player.Current.Brush(transform.TransformPoint(dab), dabPaint); }
            if (swarm > 0f) Buzz(dt);
            if (line != null && !Lent) Dangle();
            if (hinges == null) return;
            if (kind.Does == Does.Wash) { Washing(dt); return; }
            if (shutAt > 0f && Time.time > shutAt)
            {
                shutAt = 0f;
                hinges[open].Aim(0f);
                if (kind.Does == Does.Post) Sfx.Play("door_close", Focus, 0.16f, 1.9f, 12f);
            }
            if (dropAt > 0f && Time.time > dropAt) { dropAt = 0f; hinges[1].Aim(92f); Sfx.Play("wood_creak", Focus, 0.3f, 1.9f, 14f); }
            for (int i = 0; i < hinges.Length; i++) hinges[i].Step(dt);
            if (planks != null) LetPass();
        }

        // Something hit it.
        void Struck(Vector3 point, Vector3 velocity)
        {
            float hard = velocity.magnitude;
            if (kind.Does == Does.Hive && hard > 3f) { Swarm(s_Bees.Length, 7f, true); Remark("They would like a word.", 3f); }
            if (hinges == null) return;
            Vector3 p = transform.InverseTransformPoint(point), v = transform.InverseTransformDirection(velocity);
            switch (kind.Does)
            {
                case Does.Way:
                    for (int b = 0; b < hinges.Length; b++)
                    {
                        if (p.y < s_Boards[b].low - 0.04f || p.y > s_Boards[b].high + 0.04f) continue;
                        float way = p.z * v.x - p.x * v.z >= 0f ? 1f : -1f; // the side it was hit on decides
                        if (hard > 5f) hinges[b].Whirl(360f * way); else hinges[b].Kick(way * hard * 25f);
                        Sfx.Play("wood_creak", point, 0.6f, 1.5f * Vary(), 26f);
                    }
                    break;
                case Does.Wash: Flap(point - velocity * 0.1f, Mathf.Clamp(hard * 0.15f, 0.3f, 1.4f)); break;
                case Does.Post: hinges[0].Kick(hard * 14f); hinges[1].Kick(-hard * 10f); break;
                case Does.News:
                    for (int i = 0; i < hinges.Length; i++) hinges[i].Kick(-Mathf.Min(hard * 9f, 90f) * UnityEngine.Random.Range(0.3f, 1f));
                    break;
                case Does.Hat: hinges[0].Kick(-Mathf.Min(hard * 45f, 480f)); break; // nearly off
                case Does.Bath: break; // it is made of stone and it does not move while anybody looks
                default: hinges[0].Kick(Mathf.Min(hard * 14f, 140f)); break;
            }
        }

        // A new story, or another save.
        void Tidy()
        {
            post = true;
            met = turned = false;
            shutAt = dropAt = birdAt = itch = dabbing = 0f;
            rattles = 0;
            Gone();
            if (dabs != null) foreach (var d in dabs) if (d != null) d.gameObject.SetActive(false);
            dabCount = looks = 0;
            Home();
            pointed = false;
            if (hinges != null) foreach (var h in hinges) h.Put(0f);
            PointBoards();
            core.Turn(Quaternion.identity);
        }

        protected override void OnDisable() { Gone(); base.OnDisable(); }
        void OnDestroy() { if (crab != null) Destroy(crab.gameObject); }

        // ---------------------------------------------------------------- the boards of a signpost point where they say
        bool pointed;

        // The places this sign knows, the nearest first. They never move, so it works them out once.
        bool Places()
        {
            if (near.Count > 0) return true;
            if (!Island.Ready) return false;
            for (int i = 0; i < s_Places.Length; i++)
            {
                if (!Island.HasPlace(s_Places[i].place)) continue;
                float d = Island.FlatDistance(s_Places[i].place, transform.position);
                if (d > 35f) near.Add((d, i));
            }
            near.Sort((a, b) => a.far.CompareTo(b.far));
            return near.Count > 0;
        }

        // How far a board has to turn, from how it was modelled, to point at a place.
        float Toward(int board, int place) =>
            Mathf.DeltaAngle(s_Boards[board].yaw, Yaw(Flat(Island.Place(s_Places[place].place) - transform.position)) - facing);

        void PointBoards()
        {
            if (pointed) return;
            if (kind != null && (kind.Does != Does.Way || hinges == null)) { pointed = true; return; }
            if (kind == null || !Places()) return;
            pointed = true;
            for (int b = 0; b < hinges.Length && b < near.Count; b++) { hinges[b].Put(Toward(b, near[b].place)); Letter(b, near[b].place); }
        }

        // ---------------------------------------------------------------- and carry its name
        // As in the model (tools/art/blender/props.py, signpost): height of the middle, where the letters begin and end, how the board turns and tilts.
        static readonly (float high, float from, float to, float yaw, float tilt)[] s_Lines = { (1.9f, 0.12f, 0.615f, -0.22f, 0.05f), (1.605f, 0.1f, 0.49f, 2.62f, -0.07f), (1.31f, 0.15f, 0.59f, 0.62f, 0.13f) };
        static readonly Dictionary<int, Mesh> s_Letters = new Dictionary<int, Mesh>();
        static readonly Material[] s_Inks = new Material[2]; // light on the painted boards, dark on the white one
        MeshFilter[] letters;

        void MakeLetters()
        {
            var shader = Bank.Shader("Stillwind/Lettering");
            if (shader == null || Names == null) return;
            letters = new MeshFilter[hinges.Length];
            for (int b = 0; b < letters.Length; b++)
            {
                if (hinges[b].T == null) continue;
                ref Material ink = ref s_Inks[b == 1 ? 1 : 0];
                if (ink == null)
                {
                    ink = new Material(shader) { name = b == 1 ? "Dark letters" : "Light letters" };
                    ink.SetTexture("_BaseMap", Names);
                    ink.SetColor("_Ink", b == 1 ? new Color(0.27f, 0.17f, 0.12f) : new Color(1f, 0.97f, 0.9f));
                }
                Transform t = ThingShapes.Draw("letters " + b, null, ink, transform, false).transform;
                t.SetParent(hinges[b].T, true); // the board has not turned yet, so the letters can use the axes of the model
                t.GetComponent<MeshRenderer>().receiveShadows = true;
                letters[b] = t.GetComponent<MeshFilter>();
            }
            Settings.Changed -= PaintAgain;
            Settings.Changed += PaintAgain;
        }

        /// <summary>The same boards in both languages, field for field.</summary>
        static Texture Names => Bank.Texture(Lingo.Thai ? "sign_names_th" : "sign_names");

        static void PaintAgain() { foreach (Material ink in s_Inks) if (ink != null) ink.SetTexture("_BaseMap", Names); }

        void Letter(int board, int place)
        {
            if (letters == null || letters[board] == null) return;
            int key = board * 100 + place;
            if (!s_Letters.TryGetValue(key, out var mesh) || mesh == null) s_Letters[key] = mesh = Lettering(s_Lines[board], place);
            letters[board].sharedMesh = mesh;
        }

        /// <summary>The name on both sides of a board. Two names to a row in the picture, eight rows.</summary>
        static Mesh Lettering((float high, float from, float to, float yaw, float tilt) line, int place)
        {
            float cy = Mathf.Cos(line.yaw), sy = Mathf.Sin(line.yaw), ct = Mathf.Cos(line.tilt), st = Mathf.Sin(line.tilt);
            Vector3 along = new Vector3(-cy * ct, -st, -sy * ct), up = new Vector3(-cy * st, ct, -sy * st), front = new Vector3(-sy, 0f, cy); // from Blender's axes to Unity's
            Vector3 middle = new Vector3(-0.008f, line.high, 0f) + front * 0.09f + along * ((line.from + line.to) * 0.5f);
            Vector3 half = along * ((line.to - line.from) * 0.5f), tall = up * ((line.to - line.from) * 0.125f);
            float u = place % 2 * 0.5f, v = 1f - place / 2 * 0.125f;
            var at = new Vector3[8];
            var n = new Vector3[8];
            var uv = new Vector2[8];
            for (int s = 0; s < 2; s++) // read from the front the arrow points right, from the back it points left
            {
                Vector3 face = s == 0 ? front : -front, right = s == 0 ? half : -half, o = middle + face * 0.0262f;
                for (int c = 0; c < 4; c++)
                {
                    float x = c == 1 || c == 2 ? 1f : -1f, y = c > 1 ? 1f : -1f;
                    at[s * 4 + c] = o + right * x + tall * y;
                    n[s * 4 + c] = face;
                    uv[s * 4 + c] = new Vector2(u + (x * 0.5f + 0.5f) * 0.5f, v + (y * 0.5f - 0.5f) * 0.125f);
                }
            }
            var mesh = new Mesh { name = s_Places[place].board, vertices = at, normals = n, uv = uv, triangles = new[] { 0, 3, 1, 1, 3, 2, 4, 7, 5, 5, 7, 6 } };
            mesh.UploadMeshData(true);
            return mesh;
        }

        // Boards are solid where they point now, not where they were modelled.
        MeshCollider[] planks;
        bool solid = true;

        void MakeSolid()
        {
            var post = GetComponentInChildren<MeshCollider>();
            if (post == null || !post.TryGetComponent(out MeshFilter body) || hinges[0].T == null) return;
            post.sharedMesh = body.sharedMesh; // what the cuts have left of it
            planks = new MeshCollider[hinges.Length];
            for (int b = 0; b < planks.Length; b++)
            {
                if (hinges[b].T == null) continue;
                planks[b] = hinges[b].T.gameObject.AddComponent<MeshCollider>();
                planks[b].sharedMesh = hinges[b].T.GetComponent<MeshFilter>().sharedMesh;
            }
        }

        // One that turns goes through everybody, and it is solid again only when nobody stands in it.
        void LetPass()
        {
            bool now = true;
            foreach (var h in hinges) now &= h.Calm;
            if (now && !solid) now = !Player.Exists || Flat(Player.Current.Position - transform.position).sqrMagnitude > 1.8f * 1.8f;
            if (now == solid) return;
            solid = now;
            foreach (var c in planks) if (c != null) c.enabled = now;
        }

        // The board that is being read swings round to its place. One that points there already only gives a nod.
        void Swing(int board, int place)
        {
            var h = hinges[board];
            Letter(board, place);
            float turn = Mathf.DeltaAngle(h.Goal, Toward(board, place));
            if (Mathf.Abs(turn) < 2f) h.Kick((said & 1) == 0 ? 75f : -75f); else h.Aim(h.Goal + turn);
        }

        // ---------------------------------------------------------------- post
        bool post = true;
        float postAt, shutAt, dropAt;
        int looks, open;

        // The flag is up while there is something in it. New post comes when nobody is around, as post does.
        string Peek()
        {
            hinges[open = 0].Aim(58f);
            shutAt = Time.time + 1.9f;
            if (!post) return s_NoPost[looks++ % s_NoPost.Length];
            post = false;
            postAt = Time.time + 150f;
            dropAt = Time.time + 1.1f;
            return Line();
        }

        // The notice that is being read lifts off the board on its pin.
        void Lift(int which)
        {
            if (shutAt > 0f) hinges[open].Aim(0f);
            hinges[open = which % hinges.Length].Aim(-34f);
            shutAt = Time.time + 2.2f;
        }

        // ---------------------------------------------------------------- the scarecrow has manners
        string Greeting()
        {
            if (++looks % 3 != 0) return Line();
            hinges[open = 0].Aim(-38f);
            shutAt = Time.time + 0.9f;
            Sfx.Play("jump_cloth", Focus, 0.3f, 1.5f, 14f);
            return "It tipped its hat. That was the wind. Surely.";
        }

        // ---------------------------------------------------------------- washing
        float[] side; // which side of the line the player was on last

        // The part of a long thing that is nearest to the player.
        float Along => kind != null && kind.Does == Does.Wash && Player.Exists ? Mathf.Clamp(transform.InverseTransformPoint(Player.Current.Position).x, -1.9f, 1.9f) : 0f;

        void Washing(float dt)
        {
            wind.Step(transform.position, dt);
            float blow = -transform.InverseTransformDirection(Wind.Direction).z * wind.Now; // a turn to plus takes the hem to the back
            Vector3 p = Player.Exists ? transform.InverseTransformPoint(Player.Current.Position) : Vector3.forward * 9f;
            bool here = Mathf.Abs(p.z) < 3f && p.y > -1f && p.y < 1.5f;
            for (int i = 0; i < hinges.Length; i++)
            {
                var (from, to, _) = s_Washing[i];
                float goal = 0f;
                if (!here) side[i] = 0f;
                else if (Mathf.Abs(p.z) > 0.5f) side[i] = Mathf.Sign(p.z);
                else if (side[i] != 0f && p.x > from - 0.15f && p.x < to + 0.15f)
                {
                    // Cloth lies against whoever walks into it, until they are through.
                    float z = side[i] > 0f ? Mathf.Min(0f, p.z - 0.24f) : Mathf.Max(0f, p.z + 0.24f);
                    goal = Mathf.Atan2(-z, 0.62f) * Mathf.Rad2Deg;
                }
                if ((goal == 0f) != (hinges[i].Goal == 0f)) Sfx.Play("sail_flap", transform.TransformPoint(new Vector3((from + to) * 0.5f, 1.4f, 0f)), 0.3f, 1.5f * Vary(), 18f);
                hinges[i].Aim(goal);
                hinges[i].Step(dt, blow * (90f + 60f * Mathf.Sin(Time.time * (1.7f + i * 0.23f) + i * 1.9f)));
            }
        }

        // A hand or a snowball in it: the nearest piece flies up, the others hear about it through the rope.
        void Flap(Vector3 from, float hard)
        {
            if (hinges == null) return;
            Vector3 p = transform.InverseTransformPoint(from);
            float way = p.z >= 0f ? 1f : -1f;
            for (int i = 0; i < hinges.Length; i++)
            {
                float off = Mathf.Max(0f, Mathf.Max(s_Washing[i].from - p.x, p.x - s_Washing[i].to));
                hinges[i].Kick(way * hard * 150f / (1f + 6f * off));
            }
        }

        // ---------------------------------------------------------------- the crab pot
        Transform crab;
        Vector3 crabAt, crabWay;
        float crabRun, rattleAt;
        int rattles, looked;

        string Rummage(Vector3 away)
        {
            rattles = 3;
            rattleAt = Time.time + 0.1f;
            // Now and then somebody is at home. Never the first time.
            if (++looked < 2 || crabRun > 0f || UnityEngine.Random.value > 0.22f || !ThingShapes.Has("crab")) return Line();
            if (crab == null)
            {
                var g = Bank.Spawn("crab", Vector3.zero, Quaternion.identity, null);
                if (g == null) return Line();
                crab = g.transform;
            }
            crabRun = 0.0001f;
            crabWay = Quaternion.Euler(0f, UnityEngine.Random.Range(-35f, 35f), 0f) * away;
            crabAt = transform.position + crabWay * 0.45f;
            crab.localScale = Vector3.one;
            crab.gameObject.SetActive(true);
            Scuttle(0.001f);
            return "Occupied. Sorry. Sorry!";
        }

        void Rattle()
        {
            rattles--;
            rattleAt = Time.time + UnityEngine.Random.Range(0.09f, 0.15f);
            x.V += UnityEngine.Random.Range(-1.1f, 1.1f);
            z.V += UnityEngine.Random.Range(-1.1f, 1.1f);
            Sfx.Play("foot_wood", Focus, 0.25f, 1.7f * Vary(0.12f), 18f);
        }

        // Sideways, of course.
        void Scuttle(float dt)
        {
            crabRun += dt;
            crabAt += crabWay * (dt * 1.5f * Ease(crabRun / 0.2f));
            bool ground = Stand(crabAt + Vector3.up * 0.2f, out Vector3 feet, transform, 0.4f, 1f);
            if (!ground || Wet(feet, 0.05f))
            {
                Vector3 at = new Vector3(crabAt.x, WaterSurface.TryGet(crabAt, out float level, out _) ? level : crabAt.y, crabAt.z);
                Sfx.Play("skip_plip", at, 0.6f, 1.1f, 20f);
                Fx.Play(FxKind.Splash, at, Vector3.up, 0.4f);
                Gone();
                return;
            }
            float dig = Ease((crabRun - 1.3f) / 0.4f); // and into the ground
            crabAt.y = feet.y;
            crab.SetPositionAndRotation(feet + Vector3.up * (0.012f * Mathf.Abs(Mathf.Sin(crabRun * 34f)) - 0.05f * dig), Quaternion.LookRotation(Vector3.Cross(Vector3.up, crabWay)) * Quaternion.Euler(0f, 9f * Mathf.Sin(crabRun * 21f), 0f));
            crab.localScale = Vector3.one * (1f - 0.95f * dig);
            if (crabRun < 1.7f) return;
            Fx.Play(FxKind.Sand, feet, Vector3.up, 0.4f);
            Gone();
        }

        void Gone()
        {
            crabRun = 0f;
            if (crab != null) crab.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- the fishing rod
        /// <summary>In the axes of the rod, as it stands upright: its tip, and the float below it.</summary>
        internal static readonly Vector3 Tip = new Vector3(0f, 2.05f, 0.164f), Cork = new Vector3(0f, 1.1f, 0.33f);
        Transform cork, line;
        /// <summary>Somebody fishes with it, and the float is in the water.</summary>
        internal bool Lent;

        /// <summary>However the rod leans, line and float hang straight down from its tip, and swing a little.</summary>
        void Dangle()
        {
            if (line == null || cork == null) return;
            float t = Time.time + transform.position.x, wide = 1.5f + 5f * Wind.Strength;
            Vector3 up = transform.up, out_ = Flat(up).sqrMagnitude > 0.01f ? Flat(up) : transform.forward;
            Quaternion hang = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(out_)
                * Quaternion.Euler(wide * Mathf.Sin(t * 1.7f) + z.X * 60f, 0f, wide * 0.7f * Mathf.Sin(t * 1.2f + 1f) - x.X * 60f);
            line.localRotation = cork.localRotation = hang;
            cork.localPosition = Tip + hang * (Cork - Tip);
        }

        // ---------------------------------------------------------------- the easel
        Transform[] dabs;
        int dabCount, wetDab;
        float dabbing, dips;
        Vector3 dab;
        Color dabPaint;

        // The painter is sitting right there.
        bool Watched => VillagerSystem.Taken(transform.TransformPoint(new Vector3(0f, 0f, 1.5f)), 1.2f);

        // Every visitor adds a dab. When the picture is full the oldest one is painted over.
        void Dab()
        {
            wetDab = dabCount++ % dabs.Length;
            var d = dabs[wetDab];
            if (d == null)
            {
                d = dabs[wetDab] = ThingShapes.Draw("dab", ThingShapes.Lump(0.12f, 31 + wetDab % 3, 10), ThingShapes.Paint(s_Paints[wetDab % s_Paints.Length]), transform, false).transform;
                d.localRotation = Quaternion.LookRotation(new Vector3(0f, 0.184f, 0.983f)) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-40f, 40f));
            }
            d.localPosition = dab;
            d.localScale = Vector3.zero;
            d.gameObject.SetActive(true);
            dabbing = 0.3f;
            dips = 0.35f; // and the brush comes off the canvas again
            hinges[0].Kick((dabCount & 1) == 0 ? 60f : -60f);
        }

        /// <summary>Takes the brush and chooses the spot that is still missing something.</summary>
        Vector3 Dip()
        {
            // The canvas leans back a little: h is how far up along it.
            float h = UnityEngine.Random.Range(0.08f, 0.5f);
            dab = new Vector3(UnityEngine.Random.Range(-0.31f, 0.31f), 0.734f + 0.983f * h, 0.098f - 0.184f * h);
            dabPaint = ThingShapes.Paint(s_Paints[dabCount % dabs.Length % s_Paints.Length]).GetColor(PaintBrush.Tint);
            dips = 1.4f;
            return transform.TransformPoint(dab);
        }

        void Dabbing(float dt)
        {
            dabbing = Mathf.Max(0f, dabbing - dt);
            float e = Ease(1f - dabbing / 0.3f);
            dabs[wetDab].localScale = new Vector3(0.026f * e, 0.011f * e, 0.004f);
        }

        // ---------------------------------------------------------------- the bees on the hive
        Part[] bees;
        float swarm, swarmFor, humAt;
        int flying;
        bool cross;
        Vector3 round; // what they fly around, in the axes of the hive

        void Swarm(int many, float seconds, bool angry)
        {
            if (bees == null) return;
            if (swarm > 0f) { cross |= angry; return; } // already in the air: they only change their mind
            swarm = 0.0001f;
            round = new Vector3(0f, 0.72f, 0f);
            flying = many;
            swarmFor = seconds;
            cross = angry;
            humAt = 0f;
        }

        // Out, round a few times, and back to the very same spot.
        void Buzz(float dt)
        {
            swarm += dt;
            float t = swarm / swarmFor;
            if (t >= 1f) { Home(); return; }
            if (swarm >= humAt && swarmFor - swarm > 1.2f) { humAt = swarm + 2.5f; Sfx.Play("bees", Focus, cross ? 0.75f : 0.45f, cross ? 1.15f : 1f, 18f); }
            Vector3 middle = new Vector3(0f, 0.72f, 0f);
            if (cross && Player.Exists)
            {
                Vector3 head = transform.InverseTransformPoint(Player.Current.Position + Vector3.up * 1.45f);
                if (head.sqrMagnitude < 36f) middle = head;
            }
            round = Vector3.Lerp(round, middle, 1f - Mathf.Exp(-dt * 2.5f));
            float away = Ease(Mathf.Min(t, 1f - t) * 4f);
            for (int i = 0; i < flying; i++)
            {
                float a = 0.5f * (i - 1.5f) + t * Mathf.PI * 2f * (2 + i % 2), wide = 0.4f + 0.05f * i;
                Vector3 at = round + new Vector3(Mathf.Sin(a) * wide, 0.1f + 0.12f * Mathf.Sin(a * 2f + i) + 0.015f * Mathf.Sin(swarm * 31f + i), Mathf.Cos(a) * wide);
                bees[i].Shift((at - s_Bees[i]) * away);
                bees[i].Turn(Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 12f * Mathf.Sin(swarm * 19f + i)), away * 3f)); // nose first
            }
        }

        void Home()
        {
            swarm = 0f;
            cross = false;
            if (bees != null) foreach (var b in bees) { b.Shift(Vector3.zero); b.Turn(Quaternion.identity); }
        }

        // ---------------------------------------------------------------- the stone bird only moves when nobody looks
        bool met, turned;
        float birdAt;

        string Bird()
        {
            met = true;
            if (!turned) return Line();
            turned = false;
            return "It was looking the other way before. I'm nearly sure.";
        }

        // ---------------------------------------------------------------- hay stays with you for a while
        float itch, itchNext;

        void Itch(float dt)
        {
            itch -= dt;
            if ((itchNext -= dt) > 0f || !Player.Exists) return;
            itchNext = UnityEngine.Random.Range(0.35f, 0.7f);
            var p = Player.Current;
            if (p.Velocity.sqrMagnitude > 0.5f) Fx.Play(kind.Fx, p.Position + Vector3.up * UnityEngine.Random.Range(0.6f, 1.4f), Vector3.down, 0.18f, kind.Tint);
        }

        // ---------------------------------------------------------------- the cairn sways more the higher it gets
        readonly Vector3[] spot = new Vector3[Tall], full = new Vector3[Tall];
        Sway pileX, pileZ;
        Vector3 flyFrom;
        float fly;

        // From the hand onto the pile.
        void Fly(float dt)
        {
            fly += dt / 0.3f;
            if (fly >= 1f) { Land(); return; }
            var t = pebble[stones - 1];
            t.localScale = full[stones - 1] * Ease(fly * 4f);
            t.position = Vector3.Lerp(flyFrom, transform.TransformPoint(spot[stones - 1]), Ease(fly)) + Vector3.up * (0.5f * fly * (1f - fly));
        }

        void Land()
        {
            if (fly <= 0f) return;
            fly = 0f;
            var t = pebble[stones - 1];
            t.localPosition = spot[stones - 1];
            t.localScale = full[stones - 1];
            pileX.V += UnityEngine.Random.Range(-1f, 1f);
            pileZ.V += UnityEngine.Random.Range(-1f, 1f);
            Sfx.Play(kind.Sound, t.position, 0.45f, 1.2f + 0.09f * stones, 22f); // smaller stones, higher notes
            Fx.Play(FxKind.Dust, t.position, Vector3.up, 0.2f);
            Remark(stones switch { 1 => "One for the road.", 3 => "It's holding.", 5 => "Nobody breathe.", Tall => "That is not a cairn any more. That is a dare.", _ => null }, 2.5f);
        }

        void Pile(float dt)
        {
            if (Mathf.Abs(pileX.X) + Mathf.Abs(pileX.V) + Mathf.Abs(pileZ.X) + Mathf.Abs(pileZ.V) < 0.004f) return;
            pileX.Step(dt, 60f, 2.4f);
            pileZ.Step(dt, 60f, 2.4f);
            int n = fly > 0f ? stones - 1 : stones;
            for (int i = 0; i < n; i++)
            {
                float k = 0.02f * (i + 1) * (i + 1) / Tall;
                pebble[i].localPosition = spot[i] + new Vector3(pileX.X * k, 0f, pileZ.X * k);
                pebble[i].localRotation = Quaternion.Euler(pileZ.X * 60f * k, i * 77f, -pileX.X * 60f * k);
            }
        }
    }
}
