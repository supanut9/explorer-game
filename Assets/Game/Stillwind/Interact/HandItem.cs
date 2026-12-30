using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Something small enough to carry: an apple, a loaf, a flat stone, a snowball. On the ground it is picked up
    /// like anything else. In the hand it can be aimed and thrown, and each kind does one more thing of its own.</summary>
    public abstract class HandItem : Thing
    {
        /// <summary>What the player carries, or null.</summary>
        public static HandItem Current { get; private set; }
        /// <summary>True while the player takes aim; the interactor then leaves the buttons alone.</summary>
        public static bool Aiming => Current != null && Current.aiming;

        static readonly Vector3[] s_Ring = new Vector3[25];
        static LineRenderer s_Mark;

        Action<Vector3, Vector3> release;
        Action takeNow;
        IPlayer taker;
        Vector3 aim;
        float charge, takenAt, still, throwBy;
        bool aiming, byUse;

        public bool Carried => Current == this;
        public override bool Available => base.Available && Current != this;
        public override bool Regarded => false;
        public override float Range => 1.7f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.28f;

        /// <summary>What the interact button does with it while nothing else is in reach.</summary>
        public abstract string HeldPrompt { get; }
        /// <summary>True when the interact button aims and throws too. False when it calls Act.</summary>
        protected virtual bool InteractThrows => false;
        /// <summary>True when a quick tap of the use button calls Act, and only holding it throws.</summary>
        protected virtual bool TapActs => false;
        protected virtual void Act(IPlayer player) { }
        /// <summary>Speed and direction it leaves the hand with. charge is 0..1.</summary>
        protected abstract Vector3 Toss(Vector3 aim, float charge);
        /// <summary>It is in the hand now: switch physics off.</summary>
        protected abstract void Taken();
        /// <summary>It flies.</summary>
        protected abstract void Thrown(Vector3 from, Vector3 velocity);
        /// <summary>It was let go without a throw.</summary>
        protected abstract void Dropped(Vector3 at);

        public override void Interact(IPlayer player)
        {
            taker = player;
            Touch(player, transform.position, takeNow ??= TakeNow);
        }

        void TakeNow() { if (taker != null && Player.Exists && taker == Player.Current) Take(taker); }

        public void Take(IPlayer player)
        {
            if (Current == this) return;
            if (Current != null) Current.Drop();
            Current = this;
            aiming = false;
            throwBy = still = 0f;
            takenAt = Time.time;
            Taken();
            player.Hold(transform);
            Sfx.Play("pick_up", transform.position, 0.7f, Vary(), 20f);
        }

        /// <summary>True for small dry things that fit into the backpack while both hands are needed.</summary>
        protected virtual bool Packs => false;
        static HandItem s_Packed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void EmptyPack() => s_Packed = null;

        /// <summary>Both hands are needed: it goes into the pack and comes back by itself, or it is put down.</summary>
        public static void PutAway()
        {
            var it = Current;
            if (it == null) return;
            if (!it.Packs) { it.Drop(); return; }
            var before = s_Packed; // there is room for one thing: what is in there already is put down
            it.Empty();
            it.gameObject.SetActive(false);
            s_Packed = it;
            if (before is null || before == null || before == it) return;
            before.gameObject.SetActive(true);
            before.transform.position = AtTheFeet(before.transform.position);
            before.Dropped(before.transform.position);
        }

        static Vector3 AtTheFeet(Vector3 otherwise) => Player.Exists ? Player.Current.Position + Player.Current.Forward * 0.4f + Vector3.up * 0.35f : otherwise;

        /// <summary>A new journey begins with an empty pack: what was in it is an ordinary thing again and starts over like all the others.</summary>
        internal static void TurnOut()
        {
            var it = s_Packed;
            s_Packed = null;
            if (it != null) it.gameObject.SetActive(true);
        }

        /// <summary>The hands are free again.</summary>
        internal static void Unpack(IPlayer player)
        {
            if (s_Packed is null) return;
            var it = s_Packed;
            s_Packed = null;
            if (it == null) return;
            it.transform.position = player.Position + Vector3.up * 0.8f;
            it.gameObject.SetActive(true);
            it.Take(player);
        }

        public void Drop()
        {
            if (Current != this) return;
            Vector3 at = AtTheFeet(transform.position);
            Empty();
            Dropped(at);
        }

        /// <summary>The hand is empty again. The item stays where it is until somebody moves it.</summary>
        protected void Empty()
        {
            if (Current != this) return;
            Current = null;
            aiming = false;
            throwBy = 0f;
            Mark(false);
            if (Player.Exists && (Player.Current.Held == transform || Player.Current.Held == null)) Player.Current.Hold(null);
            transform.SetParent(null, true);
        }

        protected override void OnDisable()
        {
            if (gameObject.scene.isLoaded) Empty();
            else if (Current == this) { Current = null; aiming = false; } // the island is closing: nothing may be moved about any more
            base.OnDisable();
        }

        /// <summary>Runs every frame while it is carried. free: the interact button has nothing better to do.</summary>
        internal void Carry(IPlayer player, in Press hand, in Press use, bool free, float dt)
        {
            if (player.Held != null && player.Held != transform && Time.time - takenAt > 0.5f) { Drop(); return; }
            still = player.Velocity.sqrMagnitude < 0.05f ? still + dt : 0f;
            if (throwBy > 0f)
            {
                if (Time.time > throwBy) Release(player.Position + Vector3.up * 1.15f + player.Forward * 0.35f, aim);
                return;
            }
            if (!aiming)
            {
                if (use.Down || free && InteractThrows && hand.Down) { aiming = true; byUse = use.Down; charge = 0f; }
                else if (free && hand.Down) Act(player);
                return;
            }
            Press button = byUse ? use : hand;
            if (button.Held) { charge = Mathf.Min(1f, charge + dt / 0.9f); Aim(player); return; }
            aiming = false;
            Mark(false);
            if (!button.Up) return; // paused, or taken away in some other manner: no throw
            if (byUse && TapActs && button.Seconds < 0.22f) { Act(player); return; }
            Aim(player);
            Mark(false);
            throwBy = Time.time + 1.1f;
            player.Throw(release ??= Release);
        }

        /// <summary>Takes the mark off the ground while nobody can throw. over: the aim is given up too, not only for a hop.</summary>
        internal void Lower(bool over)
        {
            if (!aiming) return;
            Mark(false);
            if (over) aiming = false;
        }

        /// <summary>The prompt beside the hand: just after taking it, while aiming, and when the player stands and wonders.</summary>
        internal bool Whisper(IPlayer player, out string text, out Vector3 at, out float progress)
        {
            // The button that throws is the one that is held right now. A tap still does what the item is for.
            bool throws = aiming && !(byUse && TapActs && charge < 0.25f);
            text = !throws ? HeldPrompt : byUse ? "Let go of [Use] to throw" : "Let go of [Interact] to throw";
            progress = throws ? charge : -1f;
            at = (player.HandR != null ? player.HandR.position : player.Position + Vector3.up) + Vector3.up * 0.32f;
            return throwBy <= 0f && (aiming || Time.time - takenAt < 6f || still > 1.5f);
        }

        void Release(Vector3 from, Vector3 _)
        {
            if (Current != this || throwBy <= 0f) return;
            Vector3 v = Toss(aim, charge);
            Empty();
            transform.position = from;
            Sfx.Play("stone_throw", from, 0.6f, Vary(), 20f);
            Thrown(from, v);
        }

        void Aim(IPlayer player)
        {
            Vector3 d = Eye(out var eye) ? eye.forward : player.Forward;
            // The camera looks a little down on the player. A level throw should not need a look at the sky.
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg + 14f, -20f, 55f);
            aim = Quaternion.Euler(-pitch, Yaw(d), 0f) * Vector3.forward;
            Vector3 from = player.Position + Vector3.up * 1.15f + Flat(aim).normalized * 0.35f;
            if (!Land(from, Toss(aim, charge), out Vector3 hit)) { Mark(false); return; }
            player.LookAt(hit, 0.3f);
            Mark(true);
            if (s_Mark == null) return;
            float r = 0.32f + 0.05f * Mathf.Sin(Time.time * 5f);
            Vector3 n = Wet(hit - Vector3.up * 0.1f, 0f) || !Island.Ready ? Vector3.up : Island.Normal(hit.x, hit.z);
            for (int i = 0; i < s_Ring.Length; i++)
            {
                float a = i * Mathf.PI * 2f / (s_Ring.Length - 1);
                Vector3 q = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), n).normalized * r;
                s_Ring[i] = hit + q + n * 0.05f;
            }
            s_Mark.SetPositions(s_Ring);
        }

        /// <summary>Where something thrown first meets water or ground.</summary>
        static bool Land(Vector3 p, Vector3 v, out Vector3 hit)
        {
            const float step = 0.045f;
            for (int i = 0; i < 80 && Island.Ready; i++)
            {
                v.y += Physics.gravity.y * step;
                p += v * step;
                float floor = Island.Height(p.x, p.z);
                float water = Island.WaterLevel(p.x, p.z, out var kind);
                if (kind != WaterKind.None && water > floor) floor = water;
                if (p.y > floor) continue;
                hit = new Vector3(p.x, floor, p.z);
                return true;
            }
            hit = p;
            return false;
        }

        static void Mark(bool on)
        {
            if (on && s_Mark == null) s_Mark = ThingShapes.Line("Throw mark", null, "rune_glow", 0.035f, s_Ring.Length);
            if (s_Mark != null && s_Mark.enabled != on) s_Mark.enabled = on;
        }
    }
}
