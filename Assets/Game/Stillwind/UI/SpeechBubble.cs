using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Paper speech bubble over somebody's head. The words write themselves, with a breath at every comma and stop.</summary>
    sealed class SpeechBubble
    {
        const int LineLength = 32, ThaiLength = 30;
        const float Speed = 44f, TailHeight = 18f, Margin = 26f;

        readonly VisualElement layer, bubble, tail;
        readonly Phrase who, room, live;
        Transform speaker, head;
        string said, called, wrapped = "";
        int shown;
        float wait, height, tailX;
        Vector2 at;
        bool wanted, placed, thai;
        UiMove seen;

        public SpeechBubble(VisualElement layer)
        {
            this.layer = layer;
            bubble = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "bubble", layer);
            Ui.Dress(new UiDrawing(Paper), "fill", bubble);
            tail = Ui.Dress(Ui.Loose(new UiDrawing(Tail)), "bubble-tail", bubble);
            who = Ui.Text("", "bubble-name", UiFont.Serif, bubble);
            VisualElement box = Ui.Box(null, bubble);
            // an invisible copy of the whole text keeps the paper at its final size while the words arrive
            room = Ui.Text("", "bubble-text bubble-room", UiFont.Serif, box);
            live = Ui.Text("", "bubble-text bubble-live", UiFont.Serif, box);
            Ui.Show(bubble, false);
        }

        public void Say(Transform from, string name, string text)
        {
            if (string.IsNullOrEmpty(text) || from == null) { wanted = false; return; }
            if (wanted && from == speaker && text == said) return;
            bool stays = wanted && from == speaker;
            if (from != speaker) { speaker = from; head = Bank.Child(from, "head"); height = head == null ? Tall(from) : Crown(from, head); }
            said = text;
            called = name;
            Fill();
            wait = stays ? 0.05f : 0.2f;
            wanted = true;
            if (!stays) { placed = false; seen.Set(0f); }
        }

        void Fill()
        {
            string words = Lingo.Say(said);
            thai = Lingo.HasThai(words);
            wrapped = Lingo.Wrap(words, thai ? ThaiLength : LineLength);
            who.text = string.IsNullOrEmpty(called) ? "" : Lingo.Say(called).ToUpperInvariant();
            Ui.Show(who, who.text.Length > 0);
            room.text = wrapped;
            live.text = "";
            live.Wear(thai);
            shown = 0;
        }

        /// <summary>Says it once more, because the player speaks another language now.</summary>
        public void Again() { if (said != null) Fill(); }

        public void Hide() => wanted = false;

        /// <summary>There is paper on the screen.</summary>
        public bool Up => wanted || seen.Now > 0f;

        /// <summary>Where the paper lies on the screen, empty as long as there is none, and where its tail leaves it.</summary>
        public Rect Sheet => Up && placed ? new Rect(at, bubble.layout.size) : default;
        public float TailAt => at.x + tailX;

        /// <summary>True once every word is on the paper.</summary>
        public bool Finished => shown >= wrapped.Length;

        public void Tick(float dt)
        {
            if (!wanted && !seen.Moving && seen.Now <= 0f) return;
            if (speaker == null) wanted = false;
            Rect r = layer.layout, own = bubble.layout;
            bool sized = own.width > 40f && !float.IsNaN(own.width);
            seen.Go(wanted && sized ? 1f : 0f, wanted ? 0.24f : 0.16f);
            seen.Step(dt);
            bool up = wanted || seen.Now > 0f;
            Ui.Show(bubble, up);
            if (!up) return;
            bubble.style.opacity = Mathf.Clamp01(seen.Now * 1.6f);
            Camera eye = Ui.Eye;
            if (!sized || eye == null || speaker == null) return;

            Vector3 v = eye.WorldToViewportPoint(Mouth());
            if (v.z < 0.1f) { v.x = v.x < 0.5f ? 1.2f : -0.2f; v.y = 0.55f; } // behind us: wait at the edge of the screen
            Vector2 tip = new Vector2(v.x * r.width, (1f - v.y) * r.height);
            // the box follows softly, the tail points at the speaker as far as it can
            var goal = new Vector2(Mathf.Clamp(tip.x - own.width * 0.5f, Margin, Mathf.Max(Margin, r.width - own.width - Margin)),
                Mathf.Clamp(tip.y - own.height - TailHeight, Margin, Mathf.Max(Margin, r.height - own.height - 90f)));
            goal.x = Aside(eye, r, own, tip, goal);
            if (!placed) { at = goal; tailX = own.width * 0.5f; placed = true; }
            at.x = UiEase.Toward(at.x, goal.x, 0.06f, dt);
            at.y = UiEase.Toward(at.y, goal.y, 0.06f, dt);
            Ui.Move(bubble, at.x, at.y);
            tailX = UiEase.Toward(tailX, Mathf.Clamp(tip.x - at.x, 30f, own.width - 30f), 0.05f, dt);
            Ui.Move(tail, tailX, 0f);
            float s = 0.6f + 0.4f * UiEase.Settle(seen.Now);
            if (seen.Moving) bubble.style.transformOrigin = new TransformOrigin(tailX, own.height + TailHeight);
            Ui.Size(bubble, s);
            Write(dt);
        }

        /// <summary>Whoever listens often stands nearer to the lens than whoever speaks. Then the paper moves over, so that it does not lie on their face.</summary>
        float Aside(Camera eye, Rect r, Rect own, Vector2 tip, Vector2 goal)
        {
            if (!Player.Exists || Player.Current.Head == null) return goal.x;
            Vector3 face = Player.Current.Head.position + Vector3.up * 0.2f, v = eye.WorldToViewportPoint(face), beside = eye.WorldToViewportPoint(face + eye.transform.right * 0.34f);
            if (v.z < 0.3f) return goal.x;
            float x = v.x * r.width, y = (1f - v.y) * r.height, wide = (beside.x - v.x) * r.width + 6f;
            if (y + wide < goal.y || y - wide > goal.y + own.height || x + wide < goal.x || x - wide > goal.x + own.width) return goal.x;
            float left = x - wide - own.width, right = x + wide, low = Mathf.Max(tip.x - own.width + 34f, Margin), high = Mathf.Min(tip.x - 34f, r.width - own.width - Margin); // the tail stays on the paper
            if (low > high) return goal.x;
            left = Mathf.Clamp(left, low, high);
            right = Mathf.Clamp(right, low, high);
            return tip.x < x ? left : right;
        }

        void Write(float dt)
        {
            if (shown >= wrapped.Length || seen.Now < 0.6f) return;
            wait -= dt;
            int before = shown;
            while (wait <= 0f && shown < wrapped.Length)
            {
                char c = wrapped[shown];
                shown += thai ? Lingo.Cluster(wrapped, shown) : 1; // a Thai letter comes with everything that is written on it
                bool last = shown >= wrapped.Length;
                wait += !last && (c == '.' || c == '!' || c == '?') ? 0.30f : !last && (c == ',' || c == ';' || c == ':') ? 0.14f : !last && thai && c == ' ' ? 0.12f : 1f / Speed;
            }
            if (shown != before) live.SetText(wrapped.AsSpan(0, shown));
        }

        Vector3 Mouth() => (head != null ? head : speaker).position + Vector3.up * height;

        static readonly System.Collections.Generic.Dictionary<Mesh, float> s_Crowns = new System.Collections.Generic.Dictionary<Mesh, float>();

        /// <summary>From the neck to just above the hair or the hat, so that the paper does not lie on Tam's straw hat.</summary>
        static float Crown(Transform from, Transform head)
        {
            float top = 0.42f;
            foreach (var skin in from.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Mesh mesh = skin.sharedMesh;
                int bone = System.Array.IndexOf(skin.bones, head), neck = System.Array.IndexOf(skin.bones, head.parent);
                if (mesh == null || !mesh.isReadable || bone < 0 || neck < 0) continue;
                if (!s_Crowns.TryGetValue(mesh, out float high))
                {
                    var poses = mesh.bindposes;
                    Vector3 at = poses[bone].inverse.MultiplyPoint3x4(Vector3.zero), up = (at - poses[neck].inverse.MultiplyPoint3x4(Vector3.zero)).normalized;
                    var corners = mesh.vertices;
                    var weights = mesh.boneWeights;
                    for (int i = 0; i < corners.Length; i++)
                        if (weights[i].boneIndex0 == bone && weights[i].weight0 > 0.5f) high = Mathf.Max(high, Vector3.Dot(corners[i] - at, up));
                    s_Crowns[mesh] = high;
                }
                top = Mathf.Max(top, high * skin.transform.lossyScale.y + 0.05f);
            }
            return Mathf.Min(top, 1.2f);
        }

        /// <summary>How tall somebody without a head bone is.</summary>
        static float Tall(Transform t)
        {
            var body = t.GetComponentInChildren<Renderer>();
            return body != null ? Mathf.Clamp(body.bounds.max.y - t.position.y + 0.15f, 0.3f, 6f) : 1.7f;
        }

        static void Paper(Painter2D p, Rect r)
        {
            p.fillColor = UiColor.Veil(UiColor.Dusk, 0.30f);
            UiInk.Rounded(p, r, 15f, new Vector2(3f, 5f));
            p.Fill();
            p.fillColor = UiColor.Card;
            UiInk.Rounded(p, r, 15f, Vector2.zero);
            p.Fill();
        }

        static void Tail(Painter2D p, Rect r)
        {
            float w = r.width, h = r.height, c = w * 0.5f;
            p.fillColor = UiColor.Card;
            p.BeginPath();
            p.MoveTo(new Vector2(0f, 0f));
            p.LineTo(new Vector2(w, 0f));
            p.QuadraticCurveTo(new Vector2(c + 5f, h * 0.35f), new Vector2(c, h));
            p.QuadraticCurveTo(new Vector2(c - 5f, h * 0.35f), new Vector2(0f, 0f));
            p.ClosePath();
            p.Fill();
        }
    }
}
