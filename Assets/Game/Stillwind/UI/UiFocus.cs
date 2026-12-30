using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Something that can be chosen with the mouse, the keys or a gamepad. It always shows when it is the chosen one.</summary>
    class UiItem : VisualElement
    {
        /// <summary>What happens on click, Enter or A.</summary>
        public Action Chosen;
        /// <summary>Skipped by keys and ignored by the pointer.</summary>
        public bool Asleep;
        /// <summary>The sound of choosing it. Null for things that make their own.</summary>
        public string ChooseSound = "ui_accept";
        public bool Lit { get; private set; }
        internal UiFocus Owner;
        int press = -1;

        public UiItem(string classes = null, VisualElement parent = null)
        {
            Ui.Dress(this, classes, parent);
            RegisterCallback<PointerMoveEvent>(Moved);
            RegisterCallback<PointerDownEvent>(Pressed);
            RegisterCallback<PointerUpEvent>(Released);
            RegisterCallback<PointerLeaveEvent>(Left);
        }

        /// <summary>Left or right while this is the chosen item. Return true when it means something here.</summary>
        public virtual bool Nudge(int direction) => false;
        /// <summary>Become or stop being the chosen item.</summary>
        protected virtual void Light(bool on) { }
        /// <summary>Pointer pressed on it, at a place inside the item. Sliders use it.</summary>
        protected virtual void Grab(PointerDownEvent e) { }

        internal void SetLit(bool on)
        {
            if (Lit == on) return;
            Lit = on;
            EnableInClassList("lit", on);
            Light(on);
        }

        internal void Choose()
        {
            if (Asleep || Chosen == null) return;
            if (ChooseSound != null) Sfx.Play2D(ChooseSound, 0.7f);
            Chosen();
        }

        bool Usable => !Asleep && Owner != null && Owner.Active;

        void Moved(PointerMoveEvent e)
        {
            if (Usable && !GameInput.Gamepad && (e.deltaPosition.sqrMagnitude > 0.01f || GameInput.PointerMoves)) Owner.Focus(this);
        }

        void Pressed(PointerDownEvent e)
        {
            if (e.button != 0 || !Usable) return;
            Owner.Focus(this);
            press = e.pointerId;
            Grab(e);
            e.StopPropagation();
        }

        void Left(PointerLeaveEvent e) => press = -1;

        void Released(PointerUpEvent e)
        {
            if (e.button != 0 || press != e.pointerId) return;
            press = -1;
            if (Usable) Choose();
            e.StopPropagation();
        }
    }

    /// <summary>A click on something that is no item: down and up at nearly the same place. A finger on a touch pad slips a little in between, so whatever was
    /// pressed keeps the pointer until it is let go. What it does happens then: a press that closes a page would throw a snowball in the game behind it.</summary>
    sealed class UiClick
    {
        const float Slip = 24f;

        readonly VisualElement on;
        Action act, over;
        Rect within;
        Vector2 from;
        int press = -1;

        public UiClick(VisualElement on)
        {
            this.on = on;
            on.RegisterCallback<PointerUpEvent>(Up);
            on.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == press) End(); });
            on.RegisterCallback<PointerCaptureOutEvent>(e => { if (e.pointerId == press) End(); });
        }

        /// <summary>within: letting go anywhere in there counts too. act: what the click does. over: the button comes up again, whether it was a click or not.</summary>
        public void Begin(PointerDownEvent e, Rect within, Action act, Action over = null)
        {
            if (press >= 0) End();
            this.act = act;
            this.over = over;
            this.within = within;
            from = e.position;
            press = e.pointerId;
            on.CapturePointer(press);
            e.StopPropagation();
        }

        void Up(PointerUpEvent e)
        {
            if (e.pointerId != press || e.button != 0) return;
            Action does = act;
            Vector2 to = e.position;
            End();
            e.StopPropagation();
            if ((to - from).sqrMagnitude < Slip * Slip || within.Contains(to)) does?.Invoke();
        }

        void End()
        {
            int id = press;
            Action done = over;
            press = -1;
            act = over = null;
            if (on.HasPointerCapture(id)) on.ReleasePointer(id);
            done?.Invoke();
        }
    }

    /// <summary>Which item of a screen is chosen, and how keys and stick walk from one to the next: always to the nearest thing
    /// in that direction, as the eye would.</summary>
    sealed class UiFocus
    {
        const float FirstWait = 0.38f, NextWait = 0.12f;
        readonly List<UiItem> items = new List<UiItem>();
        Vector2Int held;
        float wait;
        bool active = true, resting;

        public UiItem Now { get; private set; }
        /// <summary>Called when there is nothing further in a direction. Return true when that did something, like turning a page.</summary>
        public Func<Vector2Int, bool> Edge;
        /// <summary>Start again at the other end of a list.</summary>
        public bool Wrap = true;
        /// <summary>Arrow keys and cross only, for screens where the letters already move something else.</summary>
        public bool ArrowsOnly;

        public bool Active
        {
            get => active;
            set { active = value; held = Vector2Int.zero; wait = 0f; resting = true; }
        }

        /// <summary>Whether there is anything to choose at all.</summary>
        public bool Any
        {
            get
            {
                for (int i = 0; i < items.Count; i++) if (!items[i].Asleep) return true;
                return false;
            }
        }

        public void Add(UiItem i) { i.Owner = this; items.Add(i); }

        public void Remove(UiItem i)
        {
            items.Remove(i);
            i.Owner = null;
            if (Now == i) { i.SetLit(false); Now = null; }
        }

        public void Clear()
        {
            Focus(null, true);
            for (int i = 0; i < items.Count; i++) items[i].Owner = null;
            items.Clear();
        }

        public void Focus(UiItem i, bool silent = false)
        {
            if (Now == i) return;
            Now?.SetLit(false);
            Now = i;
            i?.SetLit(true);
            if (i != null && !silent) Sfx.Play2D("ui_move", 0.45f, 0.97f + 0.06f * UiEase.Rand(Time.frameCount));
        }

        /// <summary>What Enter does.</summary>
        public void Choose() { if (active) Now?.Choose(); }

        /// <summary>The next one in the order they were added, and after the last the first: a click on "Arrows".</summary>
        public void Next()
        {
            if (!active) return;
            int at = items.IndexOf(Now);
            for (int i = 1; i <= items.Count; i++)
                if (Usable(items[(at + i) % items.Count])) { Focus(items[(at + i) % items.Count]); return; }
        }

        public void FocusFirst() { for (int i = 0; i < items.Count; i++) if (Usable(items[i])) { Focus(items[i], true); return; } }

        /// <summary>Reads the keys. Call once a frame while the screen is open. True when a press was used.</summary>
        public bool Tick(float dt)
        {
            if (!active) return false;
            Vector2 v = ArrowsOnly ? UiKeys.Arrows() : GameInput.Navigate != null ? GameInput.Navigate.ReadValue<Vector2>() : Vector2.zero;
            Vector2Int way = Vector2Int.zero;
            if (v.sqrMagnitude > 0.2f) way = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2Int(v.x > 0f ? 1 : -1, 0) : new Vector2Int(0, v.y > 0f ? 1 : -1);
            // a key still held from walking must not run through a menu that has just opened
            if (resting) { if (way == Vector2Int.zero) resting = false; else way = Vector2Int.zero; }
            if (way != held) { held = way; wait = 0f; }
            if (way != Vector2Int.zero)
            {
                bool first = wait == 0f;
                wait += dt;
                if (first) { wait = 0.0001f; Walk(way, false); }
                else if (wait > FirstWait) { wait = FirstWait - NextWait; Walk(way, true); }
            }
            // where only the arrows walk, the space bar has a job of its own as well
            if (Now != null && !Now.Asleep && UiKeys.Down(GameInput.Accept) && !(ArrowsOnly && UiKeys.BySpace(GameInput.Accept)))
            {
                UiKeys.Swallow();
                Now.Choose();
                return true;
            }
            return false;
        }

        void Walk(Vector2Int way, bool repeating)
        {
            if (Now == null || !Usable(Now))
            {
                FocusFirst();
                if (Now != null) Sfx.Play2D("ui_move", 0.45f);
                else if (!repeating) Edge?.Invoke(way); // nothing to choose here, but there may be a next page
                return;
            }
            // A slider runs on while the stick is held. A choice does not: "full screen" and "window" took turns.
            if (way.x != 0 && (repeating && Now is InkChoice || Now.Nudge(way.x))) return;
            UiItem next = Nearest(way);
            if (next != null) { Focus(next); return; }
            if (repeating) return; // hold at the end of a list instead of running round and round
            if (Edge != null && Edge(way)) return;
            if (Wrap && way.x == 0 && (next = Farthest(-way)) != null && next != Now) Focus(next);
        }

        static bool Usable(UiItem i) => !i.Asleep && i.panel != null && i.resolvedStyle.display != DisplayStyle.None;

        // The panel's y points down, a stick's y points up.
        UiItem Nearest(Vector2Int way)
        {
            Rect from = Now.worldBound;
            Vector2 centre = from.center, dir = new Vector2(way.x, -way.y);
            UiItem best = null;
            float bestCost = float.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                UiItem it = items[i];
                if (it == Now || !Usable(it)) continue;
                Vector2 to = it.worldBound.center - centre;
                float along = Vector2.Dot(to, dir), across = Mathf.Abs(to.x * dir.y - to.y * dir.x);
                if (along < 6f || across > along * 3.2f) continue;
                float cost = along + across * 2.2f;
                if (cost < bestCost) { bestCost = cost; best = it; }
            }
            return best;
        }

        UiItem Farthest(Vector2Int way)
        {
            Vector2 centre = Now.worldBound.center, dir = new Vector2(way.x, -way.y);
            UiItem best = null;
            float most = 1f;
            for (int i = 0; i < items.Count; i++)
            {
                UiItem it = items[i];
                if (it == Now || !Usable(it)) continue;
                Vector2 to = it.worldBound.center - centre;
                float along = Vector2.Dot(to, dir) - Mathf.Abs(to.x * dir.y - to.y * dir.x);
                if (along > most) { most = along; best = it; }
            }
            return best;
        }
    }
}
