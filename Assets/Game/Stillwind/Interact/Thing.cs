using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Something on the island that answers to touch. ThingClock wakes it when the player comes near and lets it
    /// sleep when they leave, so a whole village of these costs next to nothing.</summary>
    public abstract partial class Thing : Interactable
    {
        internal bool IsAwake;
        Action onTouch, arrived;
        float touchBy, greetedAt = -10f;

        /// <summary>Within this distance of the player or the camera the thing is awake and gets Tick.</summary>
        protected internal virtual float WakeRadius => 40f;
        /// <summary>True while it is in the middle of something that should finish even if the player runs off.</summary>
        protected internal virtual bool Busy => false;
        /// <summary>True for things that go where the player is, such as "the nearest tree".</summary>
        protected internal virtual bool Roams => false;
        /// <summary>0..1 when the thing counts its own hold progress, below 0 to let the interactor count.</summary>
        public virtual float HoldProgress => -1f;

        /// <summary>Every frame while awake. dt is never 0 and never above 0.05.</summary>
        protected virtual void Tick(float dt) { }
        protected internal virtual void WokeUp() { }
        protected internal virtual void FellAsleep() { }
        /// <summary>Now and then while asleep, several times a second at most. For things that find their way home.</summary>
        protected internal virtual void Dream() { }
        /// <summary>The story starts over or another save was loaded: put things back the way Progress remembers them.</summary>
        protected internal virtual void StartOver() { }
        /// <summary>Something flew, rolled or floated into it.</summary>
        public virtual void Bump(Vector3 point, Vector3 velocity) { }
        /// <summary>A small motion that says "yes, you can touch me", when the player first looks at it.</summary>
        protected virtual void Greet() { }

        protected override void OnEnable()
        {
            base.OnEnable();
            ThingClock.Add(this);
        }

        protected override void OnDisable()
        {
            onTouch = null;
            ThingClock.Remove(this);
            base.OnDisable();
        }

        public override void Focused(bool on)
        {
            if (!on || Time.time - greetedAt < 1.5f) return;
            greetedAt = Time.time;
            Greet();
        }

        internal void Run(float dt)
        {
            if (onTouch != null && Time.time > touchBy) Arrive();
            Tick(dt);
        }

        /// <summary>The player reaches out and then happens when the hand arrives, or a moment later if the arm is busy.</summary>
        protected void Touch(IPlayer player, Vector3 point, Action then)
        {
            onTouch = then;
            touchBy = Time.time + 0.55f;
            player.Reach(point, arrived ??= Arrive);
        }

        void Arrive()
        {
            var then = onTouch;
            onTouch = null;
            then?.Invoke();
        }
    }
}
