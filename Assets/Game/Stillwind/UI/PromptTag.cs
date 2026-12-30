using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>A small paper tag on a thread. It stands above the thing it talks about or beside it, so that the thing, the hands at it and every face can be
    /// seen, and the thread ends at the thing itself. It says which button to use there, and whether to press or to hold it.</summary>
    sealed class PromptTag
    {
        const float Edge = 12f, Ceiling = 24f, Largest = 120f; // Largest: more than this around the spot of a large thing may be covered

        readonly VisualElement layer, anchor, tag, thread, holder;
        readonly Label hold, words;
        readonly KeyCap cap;
        readonly UiDrawing ring, paper;
        readonly TagThing thing = new TagThing();
        string text;
        Vector3 asked, goal, at;    // the spot the game names, where the thread ends, and where it ends right now
        Vector2 tie, tied;          // where the thread is knotted to the paper, seen from the thing: now, and as it was drawn
        Rect room, body, face, sheet, seat, last;
        float progress = -1f, drawn = -1f, lastX, low = 126f, slid, risen, behind, hid, other, tail, deep, trunk, waist;
        int way = -1;
        bool wanted, placed, must, tall;
        int fresh; // pictures until the layout knows how wide the new words are
        Interactable target, hung; // the second: whose the paper was in the last picture
        Transform owner, head, speaker;
        Patience away, alone;
        UiMove seen;
        UiSpring swing;

        /// <summary>Yes or no, but only after it has been so for a while: a post that passes before the lens is nothing to blink for.</summary>
        struct Patience
        {
            public bool On;
            float since;

            public bool Step(bool now, float on, float off, float dt)
            {
                since = now == On ? 0f : since + dt;
                if (since >= (now ? on : off)) Set(now);
                return On;
            }

            public void Set(bool now) { On = now; since = 0f; }
        }

        public PromptTag(VisualElement layer)
        {
            this.layer = layer;
            anchor = Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore });
            Ui.Dress(anchor, "prompt", layer);
            thread = Ui.Dress(new UiDrawing(Thread), "prompt-thread", anchor);
            tag = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "prompt-tag", anchor);
            paper = Ui.Dress(new UiDrawing(Paper), "fill", tag);
            hold = Ui.Text("Hold", "prompt-text prompt-hold", UiFont.Serif, tag);
            holder = Ui.Box("prompt-key", tag);
            ring = Ui.Dress(new UiDrawing(Ring), "prompt-ring", holder);
            cap = new KeyCap(UiKey.Interact, holder);
            words = Ui.Text("", "prompt-text", UiFont.Serif, tag);
            Ui.Show(anchor, false);
        }

        public void Set(string line, Vector3 point, float hold)
        {
            Interactable it = Interactor.Target;
            if (it != target || it == null && (point - asked).sqrMagnitude > 2.5f) { target = it; thing.Take(it, point); way = -1; }
            wanted = true;
            asked = point;
            progress = hold;
            bool holding = it != null && it.Mode == InteractMode.Hold;
            if (line != text || holding != must) Write(line, holding);
        }

        /// <summary>The player speaks another language now.</summary>
        public void Again() => text = null;

        /// <summary>"Pull the lever" becomes "Hold E to pull the lever" when a short press does nothing. "[Move] walk" names another key.</summary>
        void Write(string line, bool holding)
        {
            text = line;
            must = holding;
            UiKey key = UiKey.Interact;
            string first = null;
            bool named = !line.StartsWith("Hold the ", System.StringComparison.Ordinal) && !line.StartsWith("Carry ", System.StringComparison.Ordinal); // no key to press here
            if (line.StartsWith("Hold: ", System.StringComparison.Ordinal)) { line = line.Substring(6); holding = true; }
            line = Lingo.Say(line);
            int open = line.IndexOf('['), close = open < 0 ? -1 : line.IndexOf(']', open);
            if (close > 0 && System.Enum.TryParse(line.Substring(open + 1, close - open - 1), out UiKey other))
            {
                key = other;
                first = line.Substring(0, open).Trim();
                line = line.Substring(close + 1).Trim();
            }
            else if (named && holding && line.Length > 0)
            {
                first = "Hold";
                line = Lingo.Thai ? Lingo.Say("to") + line : "to " + char.ToLowerInvariant(line[0]) + line.Substring(1);
            }
            cap.Use(key);
            hold.text = first ?? "";
            words.text = line;
            Ui.Show(hold, !string.IsNullOrEmpty(first));
            Ui.Show(words, line.Length > 0);
            Ui.Show(holder, named);
            fresh = 2;
        }

        public void Hide() => wanted = false;

        /// <summary>How much of the lower edge belongs to the hint line, a caption and the needle.</summary>
        public float Low { private get; set; } = 73f;

        /// <summary>The name of a place stands over the landscape. Nobody has to press anything while it does.</summary>
        public bool Waits { private get; set; }

        /// <summary>Who has a speech bubble over the head right now, or null.</summary>
        public void Speaks(Transform who) => speaker = who;

        /// <summary>The speech bubble on the screen, and where its tail leaves it.</summary>
        public void Beside(Rect speech, float tailAt) { sheet = speech; tail = tailAt; }

        public void Tick(float dt)
        {
            if (!wanted && !seen.Moving && seen.Now <= 0f) { placed = false; return; }
            Camera eye = Ui.Eye;
            bool show = wanted && !Waits && eye != null && Look(eye, dt);
            seen.Go(show ? 1f : 0f, show ? 0.26f : 0.14f);
            seen.Step(dt);
            Ui.Show(anchor, seen.Now > 0f);
            if (seen.Now <= 0f) { placed = false; return; }
            if (fresh > 0 && fresh-- > 0 && seen.Now < 0.5f) { placed = false; seen.Set(0.001f); } // or it would appear where a shorter one hung and slide across the explorer's back
            cap.Refresh();
            if (eye != null) Hang(eye, show, dt);
            Ui.Size(tag, 0.72f + 0.28f * UiEase.Settle(seen.Now));
            anchor.style.opacity = Mathf.Clamp01(seen.Now * 1.4f);
            if (Mathf.Abs(progress - drawn) > 0.004f) { drawn = progress; ring.MarkDirtyRepaint(); }
        }

        // ---------------------------------------------------------------- where everything is on the screen
        /// <summary>Finds the best place for the paper. False when there is none: the thing cannot be seen, and neither can the explorer.</summary>
        bool Look(Camera eye, float dt)
        {
            Rect r = layer.layout;
            if (!(r.width > 1f)) return false;
            low = placed ? UiEase.Toward(low, Low, 0.2f, dt) : Low;
            room = Rect.MinMaxRect(Edge, Ceiling, r.width - Edge, Mathf.Max(r.height - low, 200f));
            bool person = Body(eye, r);
            Vector2 size = tag.layout.size;
            if (!(size.x > 1f)) size = new Vector2(180f, 52f);
            var who = target as Villager;
            if (who != null && speaker == who.transform)
            {
                // Two talk. Whatever can be done now is written at the edge of what has just been said.
                goal = asked;
                away.Set(false);
                if (!(sheet.width > 0f)) return false;
                Choose(TagPlace.Talk(sheet, tail, Head(eye, r, who), body, size, room, way), dt);
                seat = TagPlace.Under(way, sheet, tail, Head(eye, r, who), size, room);
                return true;
            }
            Bounds box = thing.Box(asked, out Vector3 end);
            tall = false;
            if (who != null || target is PetSpot) box = Alive(who, out end);
            else if (target is Lantern lamp && lamp.FromPlaza > 0f) end = lamp.FlameAt; // the lamp itself, not the air below it
            bool inside = Flat(eye, r, box, end, out Rect it);
            if (inside) last = it; else it = last; // until the paper has made up its mind to go: without a place it would dart into the corner of the screen
            bool blind = !inside || Walled(eye, end, target) && Walled(eye, asked, target);
            if (placed && way >= 0) away.Step(blind, 0.35f, 0.12f, dt); else away.Set(blind);
            if (away.On)
            {
                Vector3 chest = person ? Player.Current.Head.position : default;
                // A trunk or a tent before the explorer is thinned out for them (Veil), so there they can be seen. Behind the wall of a room they cannot.
                bool hidden = !person || Home.Now != null && !Home.Now.Holds(eye.transform.position, 0.1f) && Walled(eye, chest, null);
                if (placed) alone.Step(hidden, 0.25f, 0.12f, dt); else alone.Set(hidden);
                if (alone.On) return false;
                it = body; // near the explorer then
                end = chest;
            }
            goal = end;
            Choose(TagPlace.Best(it, body, face, sheet, size, room, way), dt);
            seat = TagPlace.At(way, it, body, size, room);
            return true;
        }

        /// <summary>Another place has to be the better one for a moment before the paper moves there.</summary>
        void Choose(int best, float dt)
        {
            other = best == way || way < 0 || !placed ? 0f : other + dt;
            if (way < 0 || !placed || other > 0.3f || way >= TagPlace.Ways != best >= TagPlace.Ways) { way = best; other = 0f; }
        }

        /// <summary>The explorer on the screen, hands and all.</summary>
        bool Body(Camera eye, Rect r)
        {
            body = face = default;
            deep = 0f;
            if (!Player.Exists || Player.Current.Head == null) return false;
            IPlayer me = Player.Current;
            Vector3 crown = me.Head.position + Vector3.up * 0.38f, a = eye.WorldToViewportPoint(crown), b = eye.WorldToViewportPoint(me.Position);
            if (a.z < 0.4f || b.z < 0.4f) return false;
            float metre = (eye.WorldToViewportPoint(crown + eye.transform.right).x - a.x) * r.width, half = 0.40f * metre;
            body = Rect.MinMaxRect(Mathf.Min(a.x, b.x) * r.width - half, (1f - Mathf.Max(a.y, b.y)) * r.height, Mathf.Max(a.x, b.x) * r.width + half, (1f - Mathf.Min(a.y, b.y)) * r.height + 6f);
            Reach(eye, r, me.HandL);
            Reach(eye, r, me.HandR);
            face = new Rect(a.x * r.width - 0.22f * metre, (1f - a.y) * r.height, 0.44f * metre, 0.46f * metre);
            deep = Mathf.Min(a.z, b.z);
            trunk = (a.x + b.x) * 0.5f * r.width;
            waist = 0.22f * metre;
            return body.xMax > 0f && body.xMin < r.width && body.yMax > 0f && body.yMin < r.height;
        }

        void Reach(Camera eye, Rect r, Transform hand)
        {
            if (hand == null) return;
            Vector3 v = eye.WorldToViewportPoint(hand.position);
            if (v.z < 0.4f) return;
            float x = v.x * r.width, y = (1f - v.y) * r.height;
            body = Rect.MinMaxRect(Mathf.Min(body.xMin, x - 16f), Mathf.Min(body.yMin, y - 16f), Mathf.Max(body.xMax, x + 16f), Mathf.Max(body.yMax, y + 16f));
        }

        /// <summary>People and animals wear it over the head, never before the face.</summary>
        Bounds Alive(Villager who, out Vector3 end)
        {
            if (who == null)
            {
                end = asked + Vector3.up * 0.24f;
                return new Bounds(asked + Vector3.up * 0.02f, new Vector3(0.4f, 0.44f, 0.4f));
            }
            tall = true;
            if (owner != who.transform) { owner = who.transform; head = Bank.Child(owner, "head"); }
            end = head != null ? head.position + Vector3.up * 0.40f : asked + Vector3.up * 0.5f;
            float foot = Mathf.Min(who.transform.position.y, end.y - 0.6f);
            return new Bounds(new Vector3(end.x, (end.y + foot) * 0.5f, end.z), new Vector3(0.5f, end.y - foot, 0.5f));
        }

        Rect Head(Camera eye, Rect r, Villager who)
        {
            Alive(who, out Vector3 crown);
            Vector3 v = eye.WorldToViewportPoint(crown), beside = eye.WorldToViewportPoint(crown + eye.transform.right * 0.27f);
            if (v.z < 0.3f) return default;
            float half = (beside.x - v.x) * r.width;
            return new Rect(v.x * r.width - half, (1f - v.y) * r.height, half * 2f, half * 1.9f);
        }

        /// <summary>The box as a rectangle on the screen, false when it lies behind the lens or far beside the picture.</summary>
        bool Flat(Camera eye, Rect r, Bounds box, Vector3 end, out Rect on)
        {
            on = default;
            Vector3 v = eye.WorldToViewportPoint(end);
            if (v.z < 0.15f) return false;
            var spot = new Vector2(v.x * r.width, (1f - v.y) * r.height);
            if (spot.x < -70f || spot.x > r.width + 70f || spot.y < -70f || spot.y > r.height + 70f) return false;
            Vector2 min = spot, max = spot;
            for (int i = 0; i < 8; i++)
            {
                Vector3 e = box.extents, c = eye.WorldToViewportPoint(box.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                if (c.z < 0.15f) continue;
                var q = new Vector2(c.x * r.width, (1f - c.y) * r.height);
                min = Vector2.Min(min, q);
                max = Vector2.Max(max, q);
            }
            float most = tall ? 4f * Largest : Largest;
            on = Rect.MinMaxRect(Mathf.Max(min.x, spot.x - Largest), Mathf.Max(min.y, spot.y - Largest), Mathf.Min(max.x, spot.x + Largest), Mathf.Min(max.y, spot.y + most));
            return true;
        }

        /// <summary>Something solid stands between the lens and this point. The thing itself does not count, nor what it stands on or hangs on.</summary>
        static bool Walled(Camera eye, Vector3 p, Interactable own)
        {
            Vector3 from = eye.transform.position, to = p - from;
            float far = to.magnitude;
            bool outside = Home.Now != null && !Home.Now.Holds(from, 0.1f); // the walls of a room are thin, and what hangs on them is near
            float reach = far - (outside ? 0.08f : 0.4f);
            if (reach < 0.4f) return false;
            Vector3 along = to / far;
            if (!Physics.Raycast(from + along * 0.3f, along, out RaycastHit hit, reach - 0.3f, 1, QueryTriggerInteraction.Ignore)) return false;
            return own == null || !hit.transform.IsChildOf(own.transform);
        }

        // ---------------------------------------------------------------- the paper on its thread
        void Hang(Camera eye, bool show, float dt)
        {
            Rect r = layer.layout;
            bool turned = placed && (goal - at).sqrMagnitude > (target != hung ? 0.36f : 2.5f); // it belongs to another thing now, or to one that has jumped
            hung = target;
            Vector3 v = eye.WorldToViewportPoint(at);
            var from = new Vector2(v.x * r.width, (1f - v.y) * r.height);
            at = placed && !turned ? UiEase.Toward(at, goal, 0.05f, dt) : goal;
            v = eye.WorldToViewportPoint(at);
            if (v.z < 0.15f) return;
            var spot = new Vector2(v.x * r.width, (1f - v.y) * r.height);
            if (turned)
            {
                // The paper stays where it is and glides over. Far away it rather disappears here and comes up there.
                if ((seat.center - from - new Vector2(slid, risen)).sqrMagnitude < 340f * 340f) { slid += from.x - spot.x; risen += from.y - spot.y; behind = 1f; }
                else { placed = false; seen.Set(0.001f); }
            }
            Vector2 want = seat.center - spot, size = seat.size;
            bool talk = way >= TagPlace.Ways;
            float hides = talk || away.On ? 1f : Behind(spot, v.z);
            if (show)
            {
                float half = talk ? 0.04f : 0.09f;
                slid = placed ? UiEase.Toward(slid, want.x, half, dt) : want.x;
                risen = placed ? UiEase.Toward(risen, want.y, half, dt) : want.y;
                behind = placed ? UiEase.Toward(behind, hides, 0.08f, dt) : hides;
            }
            // the knot sits where the paper is nearest to the thing
            tie = new Vector2(Mathf.Clamp(0f, slid - size.x * 0.5f + 11f, slid + size.x * 0.5f - 11f), Mathf.Clamp(0f, risen - size.y * 0.5f + 7f, risen + size.y * 0.5f - 7f));
            float hangs = spot.x + slid;
            if (!placed) { lastX = hangs; swing = default; }
            // pulled sideways by its own movement, it swings on the thread
            float speed = dt > 0f ? (hangs - lastX) / dt : 0f;
            lastX = hangs;
            swing.Step(Mathf.Clamp(speed * 0.012f, -9f, 9f), 90f, 7f, dt);
            Ui.Move(anchor, spot.x, spot.y);
            tag.style.left = slid;
            tag.style.top = risen - size.y * 0.5f;
            tag.style.transformOrigin = new TransformOrigin(tie.x - slid + size.x * 0.5f, tie.y - risen + size.y * 0.5f);
            Ui.Turn(tag, talk ? 0f : (tie.y > risen ? -0.35f : 0.8f) * swing.X + Mathf.Sin(Time.unscaledTime * 1.3f) * 0.7f);
            if (!placed || (tie - tied).sqrMagnitude > 0.25f || Mathf.Abs(behind - hid) > 0.02f)
            {
                tied = tie;
                hid = behind;
                thread.MarkDirtyRepaint();
                paper.MarkDirtyRepaint();
            }
            placed = true;
        }

        /// <summary>1 when the spot itself is behind the explorer. No thread leads there then, or it would point at somebody's back or into thin air.</summary>
        float Behind(Vector2 spot, float far)
        {
            if (body.width <= 0f || far < deep - 0.05f || spot.y < body.yMin || spot.y > body.yMax) return 0f;
            return Mathf.InverseLerp(waist + 6f, waist - 8f, Mathf.Abs(spot.x - trunk));
        }

        void Thread(Painter2D p, Rect r)
        {
            // the element lies with its middle 12 and its upper edge 5 points before the thing
            Vector2 spot = new Vector2(12f, 5f), end = spot + tied;
            float seenBy = 1f - hid;
            if (seenBy < 0.02f || tied.sqrMagnitude < 36f) return;
            Vector2 sag = Mathf.Abs(tied.x) > Mathf.Abs(tied.y) ? new Vector2(0f, 7f) : new Vector2(3f, 0f); // beside the thing it hangs through a little
            UiInk.Pen(p, UiColor.Veil(UiColor.Dusk, 0.3f * seenBy), 4f);
            p.BeginPath();
            p.MoveTo(spot);
            p.BezierCurveTo(Vector2.Lerp(spot, end, 0.35f) + sag, Vector2.Lerp(spot, end, 0.65f) + (sag.y > 0f ? sag : -sag * 0.7f), end);
            p.Stroke();
            UiInk.Pen(p, UiColor.Veil(UiColor.Cream, seenBy), 1.8f);
            p.Stroke();
            p.fillColor = UiColor.Veil(UiColor.Cream, seenBy);
            UiInk.Dot(p, spot, 3.6f);
        }

        void Paper(Painter2D p, Rect r)
        {
            p.fillColor = UiColor.Veil(UiColor.Dusk, 0.32f);
            UiInk.Tag(p, r, 10f, 3f, new Vector2(2f, 4f));
            p.Fill();
            p.fillColor = UiColor.Tag;
            UiInk.Tag(p, r, 10f, 3f, Vector2.zero);
            p.Fill();
            if (hid > 0.5f) return; // no thread, no knot
            p.fillColor = UiColor.InkSoft;
            UiInk.Dot(p, new Vector2(tied.x - slid + r.width * 0.5f, tied.y - risen + r.height * 0.5f), 2.6f);
        }

        void Ring(Painter2D p, Rect r)
        {
            if (drawn < 0f) return;
            Vector2 c = r.center;
            float radius = Mathf.Min(r.width, r.height) * 0.5f - 3f;
            p.lineCap = LineCap.Round;
            p.lineWidth = 5f;
            p.strokeColor = UiColor.Hex(0xD9C8A8);
            p.BeginPath();
            p.Arc(c, radius, 0f, 360f);
            p.Stroke();
            if (drawn < 0.01f) return;
            p.strokeColor = UiColor.Coral;
            p.BeginPath();
            p.Arc(c, radius, -90f, -90f + 360f * Mathf.Clamp01(drawn));
            p.Stroke();
        }
    }

    /// <summary>How much room a thing takes in the world: a box around what can be seen of it, and of large things only what is near the spot for the hand.</summary>
    sealed class TagThing
    {
        const float Near = 0.45f;
        static readonly List<Renderer> s_Found = new List<Renderer>(64);
        readonly List<Renderer> parts = new List<Renderer>(16);
        Interactable of;
        float again;
        bool own;

        public void Take(Interactable it, Vector3 spot)
        {
            of = it;
            again = Time.unscaledTime + 0.8f;
            parts.Clear();
            own = false;
            if (it == null) return;
            it.GetComponentsInChildren(false, s_Found);
            foreach (Renderer r in s_Found) if (Solid(r)) parts.Add(r);
            own = parts.Count > 0;
            Transform above = it.transform.parent;
            if (!own && above != null && it is CompassArrow)
            {
                // The arrow of the compass is a part of the dial, and only a spot in the air above it can be used. Everything else that cannot be seen itself, such as an
                // empty frame or the edge of the pier, is tied to its own spot: its neighbour is something else.
                above.GetComponentsInChildren(false, s_Found);
                Renderer best = null;
                float least = 0.9f * 0.9f;
                foreach (Renderer r in s_Found)
                {
                    if (!Solid(r)) continue;
                    Vector3 size = r.bounds.size;
                    float d = r.bounds.SqrDistance(spot);
                    if (d >= least || Mathf.Max(size.x, size.y, size.z) > 4f) continue; // a whole house is one mesh
                    least = d;
                    best = r;
                }
                if (best != null) parts.Add(best);
            }
            s_Found.Clear();
        }

        static bool Solid(Renderer r) => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer);

        /// <summary>end: where the thread is tied, on the thing itself and not in the air above it.</summary>
        public Bounds Box(Vector3 spot, out Vector3 end)
        {
            if (own && Time.unscaledTime > again) Take(of, spot); // a castle of sand grows
            end = spot;
            bool any = false;
            Bounds all = default;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i] == null) continue;
                if (any) all.Encapsulate(parts[i].bounds); else { all = parts[i].bounds; any = true; }
            }
            if (!any || all.SqrDistance(spot) > 2.25f) return new Bounds(spot, Vector3.one * 0.12f);
            Vector3 on = all.ClosestPoint(spot);
            Vector3 min = Vector3.Max(all.min, on - Vector3.one * Near), max = Vector3.Min(all.max, on + Vector3.one * Near);
            if ((on - spot).sqrMagnitude > 0.0004f) on = Vector3.Lerp(on, (min + max) * 0.5f, 0.3f); // a little into it, or the knot hangs over its edge
            end = on;
            all.SetMinMax(min, max);
            return all;
        }
    }

    /// <summary>Which place is best for the paper. All in points of the panel, y downwards.</summary>
    static class TagPlace
    {
        public const int Above = 0, Right = 1, Left = 2, FarRight = 3, FarLeft = 4, Below = 5, Ways = 6, TalkRight = 6, TalkLeft = 7;
        const float Gap = 24f, Beside = 14f;

        /// <summary>The paper in one of the six places around a thing: over it, on either side of it, on either side of the explorer who hides it, or under it.</summary>
        public static Rect At(int way, Rect thing, Rect body, Vector2 size, Rect room)
        {
            Vector2 c = thing.center;
            float w = size.x, h = size.y, x = c.x - w * 0.5f, y = thing.yMin + Mathf.Min(thing.height * 0.4f, 40f) - h * 0.5f - 8f;
            switch (way)
            {
                case Above:
                    y = thing.yMin - Gap - h;
                    if (body.width <= 0f) break;
                    // Out of the explorer's way, as long as it still stands over the thing. Both numbers grow from nothing: whoever stands right before the thing
                    // or just below the paper breathes, and that must not throw it from one side to the other.
                    float side = Mathf.Clamp((c.x - body.center.x) / 16f, -1f, 1f), touch = Mathf.Clamp01(Mathf.Min(body.yMax - y, y + h - body.yMin) / 20f);
                    float need = side > 0f ? body.xMax + Beside - x : x + w - body.xMin + Beside;
                    x += side * touch * Mathf.Clamp(need, 0f, Mathf.Max(w * 0.5f - 22f, 0f));
                    break;
                case Right: x = thing.xMax + Gap; break;
                case Left: x = thing.xMin - Gap - w; break;
                case FarRight: x = Mathf.Max(body.xMax, thing.xMax) + Beside; break;
                case FarLeft: x = Mathf.Min(body.width > 0f ? body.xMin : thing.xMin, thing.xMin) - Beside - w; break;
                default: y = thing.yMax + Gap; break;
            }
            return Inside(x, y, w, h, room);
        }

        static Rect Inside(float x, float y, float w, float h, Rect room) =>
            new Rect(Mathf.Clamp(x, room.xMin, Mathf.Max(room.xMin, room.xMax - w)), Mathf.Clamp(y, room.yMin, Mathf.Max(room.yMin, room.yMax - h)), w, h);

        /// <summary>The place that covers least. now: where the paper is, and stays when nothing else is clearly better.</summary>
        public static int Best(Rect thing, Rect body, Rect face, Rect sheet, Vector2 size, Rect room, int now)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int way = 0; way < Ways; way++)
            {
                float cost = Cost(way, At(way, thing, body, size, room), thing, body, face, sheet) - (way == now ? 0.3f : 0f);
                if (cost >= least) continue;
                least = cost;
                best = way;
            }
            return best;
        }

        public static float Cost(int way, Rect p, Rect thing, Rect body, Rect face, Rect sheet)
        {
            float cost = way == Above ? 0f : way == Below ? 0.6f : way <= Left ? 0.2f : 0.3f;
            if (way != Above && way != Below && body.width > 0f)
            {
                float off = (thing.center.x - body.center.x) / body.width; // rather on the side away from the explorer
                cost += 0.15f * Mathf.Clamp01(0.5f + (way == Right || way == FarRight ? -off : off) * 2f);
            }
            float gapX = Mathf.Max(0f, Mathf.Max(thing.xMin - p.xMax, p.xMin - thing.xMax)), gapY = Mathf.Max(0f, Mathf.Max(thing.yMin - p.yMax, p.yMin - thing.yMax));
            return cost + 4f * Covers(p, thing) + 3f * Covers(p, body) + 3f * Covers(p, face) + 5f * Covers(p, sheet) + 0.0016f * Mathf.Max(gapX, gapY);
        }

        /// <summary>How much of the smaller one of the two is covered, 0 to 1.</summary>
        static float Covers(Rect a, Rect b)
        {
            float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w <= 0f || h <= 0f ? 0f : w * h / Mathf.Max(Mathf.Min(a.width * a.height, b.width * b.height), 1f);
        }

        /// <summary>At the lower edge of a speech bubble, at the end where the tail is not, and clear of the head below.</summary>
        public static Rect Under(int way, Rect sheet, float tail, Rect head, Vector2 size, Rect room)
        {
            float left = Mathf.Min(tail - 22f, head.width > 0f ? head.xMin - 8f : tail), right = Mathf.Max(tail + 22f, head.width > 0f ? head.xMax + 8f : tail);
            float x = way == TalkLeft ? Mathf.Min(left - size.x, sheet.xMin - 10f) : Mathf.Max(right, sheet.xMax + 10f - size.x);
            return Inside(x, sheet.yMax - 9f, size.x, size.y, room);
        }

        public static int Talk(Rect sheet, float tail, Rect head, Rect body, Vector2 size, Rect room, int now)
        {
            float right = Cost(Under(TalkRight, sheet, tail, head, size, room), sheet, head, body) - (now == TalkRight ? 0.3f : 0f);
            float left = Cost(Under(TalkLeft, sheet, tail, head, size, room), sheet, head, body) - (now == TalkLeft ? 0.3f : 0f);
            return left < right ? TalkLeft : TalkRight;
        }

        static float Cost(Rect p, Rect sheet, Rect head, Rect body) =>
            4f * Covers(p, head) + 3f * Covers(p, body) + 0.004f * Mathf.Max(0f, Mathf.Max(p.xMax - sheet.xMax, sheet.xMin - p.xMin));
    }
}
