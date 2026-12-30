using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Stillwind
{
    /// <summary>One book sticks out of the shelf. It is about the whale, and it has six pages with a drawing on each. It slides out, turns round and
    /// opens in the hands of whoever wants to read it. Somebody who walks on has put it back.</summary>
    [DisallowMultipleComponent]
    public sealed class WhaleBook : RoomThing
    {
        const float Thick = 0.055f, Deep = 0.17f, High = 0.295f, Board = 0.006f, Wide = 78f, Patience = 14f, TurnTime = 0.5f, Room = 1.12f;
        static readonly string[] s_Pages =
        {
            "Page 1. It was here before the island. It says so itself.",
            "Page 2. It eats clouds. Only the grey ones.",
            "Page 3. It has never once been late, because nobody dares to ask.",
            "Page 4. When it sleeps, the wind lies down beside it.",
            "Page 5. Somebody drew a very small person on its back. It looks a bit like you.",
            "Page 6 is empty. At the bottom, in pencil: “Your turn.”",
        };

        const string Whale = "6 60 10 48 24 41 46 38 66 43 80 54 88 50 92 38 97 36 95 48 90 58 94 66 86 66 80 62 68 72 46 77 22 74 8 68 6 60; 14 71 30 68 44 73; 20 74 34 71; 42 66 46 78 56 84 54 74", Awake = "; 21 55 23 55; 6 62 16 64 24 60";
        // What is drawn on them: soft lines on a sheet of 100 by 100, x to the right and y downwards. After the bar comes what has been drawn in red.
        static readonly string[] s_Drawings =
        {
            Whale + Awake + "; 2 90 10 86 18 90 26 86 34 90 42 86 50 90 58 86 66 90 74 86 82 90 90 86 98 90; 20 97 28 94 36 97 44 94 52 97; 62 14 68 8 76 8 82 14 76 20 68 20 62 14; 72 1 72 4; 58 6 61 8; 86 6 83 8",
            Whale + "; 21 55 23 55; 4 64 14 58 22 66; 4 28 10 18 20 20 26 10 38 12 44 20 54 22 52 31 40 33 24 32 10 33 4 28; 14 28 20 21; 21 29 29 19; 29 29 37 18; 37 29 43 22; 70 18 75 11 84 11 89 17 85 22 74 22 70 18",
            "50 18 70 23 82 40 80 61 65 76 45 79 26 69 18 50 23 31 36 20 50 18; 46 18 45 10 50 6 55 10 54 18; 50 49 50 29; 50 49 64 56; 50 23 50 26; 75 49 78 49; 50 72 50 75; 22 49 25 49; 67 30 65 32; 67 68 65 66; 33 68 35 66; 33 30 35 32; 4 97 30 94 60 97 96 94",
            Whale + "; 19 55 22 57 25 55; 6 62 16 64 24 60; 6 96 34 92 62 96 74 90 68 84 63 89; 30 88 14 86 6 90; 30 26 38 26 30 34 38 34; 44 14 54 14 44 24 54 24; 61 0 74 0 61 12 74 12",
            Whale + Awake + "; 2 94 14 91 26 94 38 91 50 94; 60 90 72 87 84 90|44 25 47 22 50 25 47 28 44 25; 47 28 47 35 43 39; 47 35 51 38; 47 30 41 26; 47 30 54 25; 48 29 56 31 62 28 67 30",
            "",
        };

        Part book;
        Renderer closed;
        Transform open, leaf;
        readonly Transform[] halves = new Transform[2];
        readonly MeshFilter[] ink = new MeshFilter[2];
        MeshFilter red;
        Vector3 stood, at, look;
        float outward, left, turning = 1f, asked;
        int page = -1, words = -1;

        public override float Closely => 6f;
        public override string Prompt => page < 0 ? "Read about the whale" : page < s_Pages.Length - 1 ? "Turn the page" : "Put the book back";
        public override Vector3 Focus => outward > 0.5f && open != null ? open.position + open.up * (High * 0.5f) : transform.position + Vector3.up * 0.12f;
        protected internal override bool Busy => outward > 0.001f;

        void Start()
        {
            book = Piece("book");
            closed = book.Exists ? book.T.GetComponentInChildren<Renderer>() : null;
        }

        // ---------------------------------------------------------------- reading
        public override void Interact(IPlayer player)
        {
            asked = Time.time + 0.6f;
            Touch(player, page >= 0 && open != null ? open.TransformPoint(new Vector3(-Deep * 0.8f, High * 0.35f, 0.05f)) : Focus + transform.forward * 0.1f, Next);
        }

        void Next()
        {
            asked = 0f;
            if (page + 1 >= s_Pages.Length) { Shut(); return; }
            page++;
            left = Patience;
            if (page == 0)
            {
                Make();
                stood = Player.Exists ? Player.Current.Position : transform.position;
                Fx.Play(FxKind.Dust, Focus + transform.forward * 0.12f, transform.forward, 0.35f);
                words = 0;
                Show(ink[1], 0, false);
            }
            else turning = 0f;
            Show(ink[0], page, false);
            Show(red, page, true);
            Sfx.Play("page_turn", Focus, 0.6f, Vary(), 10f);
            Say(s_Pages[page], 5f);
            if (page > 0) Look();
        }

        // Far enough round that the head of the reader does not hide the drawing.
        void Look() => Cam.Rig?.Closer(at + Vector3.up * (High * 0.5f), Closely, 62f);

        void Shut()
        {
            page = -1;
            turning = 1f;
            Sfx.Play("wood_creak", transform.position, 0.12f, 1.8f, 8f);
        }

        protected override void Tick(float dt)
        {
            if (page >= 0)
            {
                bool gone = !Player.Exists || Player.Current.State != MoveState.Ground || LandmarkMath.FlatDistance(Player.Current.Position, stood) > 0.45f;
                if ((left -= dt) <= 0f || gone) Shut();
            }
            float goal = page >= 0 ? 1f : 0f, before = outward;
            if (outward == goal && turning >= 1f && page < 0) return;
            outward = Mathf.MoveTowards(outward, goal, dt * (page >= 0 ? 1.15f : 1.7f));
            if (page >= 0 && outward < 0.62f)
            {
                Player.Current.KeepAway(transform.position, Room); // an open book needs more room than the shelf leaves
                stood = Player.Current.Position;
            }
            if (page >= 0) Hold();
            if (page >= 0 && before < 0.3f && outward >= 0.3f) Look();

            // Out of the shelf, round, and only then open.
            float slide = LandmarkMath.Span(outward, 0f, 0.34f), carry = LandmarkMath.Span(outward, 0.26f, 0.66f), wide = LandmarkMath.Span(outward, 0.62f, 1f);
            bool swapped = open != null && outward > 0.62f;
            Vector3 forth = Home.transform.InverseTransformDirection(transform.forward);
            if (closed != null) closed.enabled = !swapped;
            if (open != null)
            {
                if (open.gameObject.activeSelf != swapped) open.gameObject.SetActive(swapped);
                Vector3 shelf = transform.position + transform.forward * 0.16f + Vector3.down * (High * 0.5f);
                Vector3 now = Vector3.Lerp(shelf, at, carry);
                Quaternion faces = Quaternion.Slerp(Quaternion.LookRotation(transform.forward), Quaternion.LookRotation(look) * Quaternion.Euler(-26f, 0f, 0f), carry);
                open.SetPositionAndRotation(now, faces);
                halves[0].localRotation = Quaternion.Euler(0f, -Wide * wide, 0f);
                halves[1].localRotation = Quaternion.Euler(0f, Wide * wide, 0f);
                if (book.Exists && !swapped)
                {
                    // The closed one goes the same way, with its back to the room at first.
                    book.Shift(forth * (0.16f * slide) + Home.transform.InverseTransformVector(now - shelf));
                    book.Turn(Quaternion.AngleAxis(180f * carry, Home.transform.InverseTransformDirection(Vector3.up)));
                }
                if (turning < 1f)
                {
                    turning = Mathf.Min(1f, turning + dt / TurnTime);
                    leaf.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-Wide + 1f, Wide - 1f, Ease(turning)), 0f);
                    if (turning >= 1f && page >= 0) Show(ink[1], words = page, false); // the next words lie under the leaf that has come over
                }
                bool turns = turning < 1f && swapped;
                if (leaf.gameObject.activeSelf != turns) leaf.gameObject.SetActive(turns);
            }
            else { book.Shift(forth * (0.16f * slide)); }
        }

        // Before the chest of the reader, turned a little to whoever looks over the shoulder. One hand stays on it.
        void Hold()
        {
            IPlayer me = Player.Current;
            Vector3 ahead = LandmarkMath.Flat(transform.position - me.Position);
            ahead = ahead.sqrMagnitude > 0.04f ? ahead.normalized : -transform.forward;
            Vector3 want = me.Position + ahead * 0.50f + Vector3.up * 0.80f;
            Vector3 to = LandmarkMath.Flat(me.Position - want);
            Camera eye = Camera.main;
            if (eye != null) to = to.normalized + LandmarkMath.Flat(eye.transform.position - want).normalized * 0.7f;
            float share = outward < 0.3f ? 1f : 1f - Mathf.Exp(-6f * Time.deltaTime);
            at = Vector3.Lerp(at, want, share);
            look = to.sqrMagnitude > 0.01f ? Vector3.Slerp(look.sqrMagnitude > 0.01f ? look : transform.forward, to.normalized, share) : transform.forward;
            if (outward > 0.66f && open != null && me.Held == null && Time.time > asked) me.Reach(open.TransformPoint(new Vector3(-0.05f, 0.03f, -0.02f)));
        }

        protected override void Greet() { if (page < 0) outward = Mathf.Max(outward, 0.12f); }
        protected internal override void StartOver() { page = -1; turning = 1f; }

        // ---------------------------------------------------------------- the open book: +Z toward the reader, the spine upright at 0
        void Make()
        {
            if (open != null) return;
            open = new GameObject("open book").transform;
            open.SetParent(transform, false);
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f; // the half on the right of the reader is on the side of -X
                halves[i] = new GameObject(i == 0 ? "right half" : "left half").transform;
                halves[i].SetParent(open, false);
                ThingShapes.Draw("cover", PlayMesh.Get("Whale book cover " + i, m => { m.Paint = new Color(1f, 0.5f, 0.35f, 0f); Box(m, new Vector3(s * Thick * 0.5f, 0f, 0f), new Vector3(s * (Thick * 0.5f - Board), High, Deep)); }), ThingShapes.Paint("cloth_plum"), halves[i]);
                ThingShapes.Draw("pages", PlayMesh.Get("Whale book pages " + i, m => Box(m, new Vector3(s * (Thick * 0.5f - Board), 0.006f, 0.002f), new Vector3(0f, High - 0.006f, Deep - 0.009f))), ThingShapes.Paint("paper"), halves[i]);
                ink[i] = Lines(halves[i], new Color(0.055f, 0.06f, 0.16f), "ink");
            }
            red = Lines(halves[0], new Color(0.62f, 0.09f, 0.05f), "red ink");
            leaf = ThingShapes.Draw("leaf", PlayMesh.Get("Whale book leaf", m =>
            {
                const int cuts = 5;
                for (int i = 0; i < cuts; i++)
                {
                    float a = (float)i / cuts, b = (i + 1f) / cuts, far = Deep - 0.011f;
                    Vector3 P(float t, float y) => new Vector3(-0.022f * Mathf.Sin(t * Mathf.PI), y, 0.003f + t * far); // paper bends
                    m.Sheet(P(a, 0.008f), P(a, High - 0.008f), P(b, High - 0.008f), P(b, 0.008f), 0.95f);
                }
            }), ThingShapes.Paint("paper"), open).transform;
            open.gameObject.SetActive(false);
            leaf.gameObject.SetActive(false);
        }

        static MeshFilter Lines(Transform half, Color colour, string name)
        {
            var g = ThingShapes.Draw(name, null, RoomPaint.Of("book " + name, colour, 0.1f), half, false);
            return g.GetComponent<MeshFilter>();
        }

        void Show(MeshFilter on, int n, bool inRed)
        {
            if (on == null) return;
            bool words = on == ink[1];
            on.sharedMesh = PlayMesh.Get($"Whale book {(words ? "words" : inRed ? "red" : "ink")} {n}", m =>
            {
                if (words) Scribble(m, n);
                else
                {
                    string[] both = s_Drawings[n].Split('|');
                    if (inRed ? both.Length > 1 : both[0].Length > 0) Drawing(m, both[inRed ? 1 : 0]);
                    if (n == s_Pages.Length - 1 && !inRed) Drawing(m, "34 95 40 91 46 95 52 91 58 95; 64 95 72 90; 70 90 72 90 72 93");
                }
            });
        }

        // Lines that look written from where the lens is: words of several lengths, and a wide margin.
        static void Scribble(PlayMesh m, int n)
        {
            if (n == s_Pages.Length - 1) return;
            var dice = new System.Random(40 + n);
            for (int row = 0; row < 11; row++)
            {
                float y = 12f + row * 7.4f, x = row == 0 ? 20f : 12f, end = row == 10 ? 46f : 88f;
                while (x < end - 4f)
                {
                    float w = Mathf.Min(5f + 11f * (float)dice.NextDouble(), end - x);
                    var p = new List<Vector2>();
                    for (float t = 0f; t <= w; t += 1.8f) p.Add(new Vector2(x + t, y + (((int)(t / 1.8f) & 1) == 0 ? 0.9f : -0.9f) * (0.5f + (float)dice.NextDouble())));
                    Stroke(m, p, 0.0017f, 1f);
                    x += w + 3.2f;
                }
            }
        }

        static void Drawing(PlayMesh m, string lines)
        {
            foreach (string line in lines.Split(';'))
            {
                string[] w = line.Trim().Split(' ');
                var p = new List<Vector2>();
                for (int i = 0; i + 1 < w.Length; i += 2) p.Add(new Vector2(float.Parse(w[i], CultureInfo.InvariantCulture), float.Parse(w[i + 1], CultureInfo.InvariantCulture)));
                Stroke(m, Soften(p), 0.0029f, -1f);
            }
        }

        static List<Vector2> Soften(List<Vector2> p)
        {
            if (p.Count < 3) return p;
            bool ring = (p[0] - p[p.Count - 1]).sqrMagnitude < 0.01f;
            int n = p.Count - 1;
            var q = new List<Vector2>(n * 5 + 1);
            for (int i = 0; i < n; i++)
            {
                Vector2 a = i > 0 ? p[i - 1] : ring ? p[n - 1] : p[0], b = p[i], c = p[i + 1], d = i + 2 <= n ? p[i + 2] : ring ? p[1] : p[n];
                for (int k = 0; k < 5; k++)
                {
                    float t = k / 5f;
                    q.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t)));
                }
            }
            q.Add(p[n]);
            return q;
        }

        // side -1: the page on the right of the reader, its left edge at the spine. side 1: the other one, its right edge there.
        static void Stroke(PlayMesh m, List<Vector2> p, float thick, float side)
        {
            const float top = High - 0.022f, bottom = 0.022f, from = 0.014f, to = Deep - 0.020f;
            Vector3 On(Vector2 v) => new Vector3(-side * 0.0009f, Mathf.Lerp(top, bottom, v.y * 0.01f), side < 0f ? Mathf.Lerp(from, to, v.x * 0.01f) : Mathf.Lerp(to, from, v.x * 0.01f));
            for (int i = 0; i + 1 < p.Count; i++)
            {
                Vector3 a = On(p[i]), b = On(p[i + 1]), along = b - a;
                if (along.sqrMagnitude < 1e-9f) continue;
                along = along.normalized * (thick * 0.35f);
                Vector3 across = Vector3.Cross(Vector3.right, along).normalized * (thick * 0.5f);
                a -= along; b += along;
                m.Sheet(a - across, a + across, b + across, b - across, 1f);
            }
        }

        static void Box(PlayMesh m, Vector3 a, Vector3 b)
        {
            Vector3 l = Vector3.Min(a, b), h = Vector3.Max(a, b);
            Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? l.x : h.x, y == 0 ? l.y : h.y, z == 0 ? l.z : h.z);
            m.Face(P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), P(1, 0, 0));
            m.Face(P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), P(0, 0, 1));
            m.Face(P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), P(0, 0, 0));
            m.Face(P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1));
            m.Face(P(0, 1, 0), P(0, 1, 1), P(1, 1, 1), P(1, 1, 0));
            m.Face(P(0, 0, 1), P(0, 0, 0), P(1, 0, 0), P(1, 0, 1));
        }
    }
}
