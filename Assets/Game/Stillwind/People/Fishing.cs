using UnityEngine;

namespace Stillwind
{
    sealed class Fishing : Pastime
    {
        const int Points = 14;
        static readonly Vector3 s_Rod = new Vector3(8f, 1.36f, -268.2f);
        static readonly Vector3 s_Grip = new Vector3(0f, 0.63f, 0f); // in the axes of the rod
        static readonly Vector3 s_Hand = new Vector3(0.19f, 0f, 0.31f); // where Tam holds it, in Tam's own axes: as far out as the arm is comfortable
        readonly GameObject fish;
        readonly Vector3 line = new Vector3(7.5f, 0f, -270.8f);
        Transform rod, cork, parked, handle; // the rod, its float, what else hangs from its tip while nobody fishes, and the place for the hand
        Curio thing; // the same rod for everybody else
        Vector3 stoodAt; // where it leans on the bollard while nobody fishes
        Quaternion stood;
        LineRenderer thread;
        float wait = 4f, dip, leap, slack = 0.45f, tilt = 19f, pulled;
        int catches;
        string saying; // what Tam has to say to it, as soon as the fish has fallen back
        bool looked, cast;

        public Fishing(Villager v) : base(v)
        {
            fish = VillagerSystem.Spawn("fish", line, v.transform) ?? VillagerSystem.Spawn("fish_a", line, v.transform);
            if (fish != null) fish.SetActive(false);
        }

        /// <summary>The rod is a prop like any other. Its float comes off and goes into the water, the line follows it.</summary>
        void TakeRod()
        {
            looked = true;
            foreach (var i in Interactable.All)
                if (i is Curio c && i.name.StartsWith("fishing rod") && (i.transform.position - s_Rod).sqrMagnitude < 1f) { thing = c; rod = i.transform; rod.GetPositionAndRotation(out stoodAt, out stood); break; }
            if (rod == null) return;
            handle = new GameObject("Tam's hand").transform;
            handle.SetParent(rod, false);
            handle.localPosition = s_Grip;
            cork = rod.Find("float");
            parked = rod.Find("parked line");
            thread = ThingShapes.Line("Tam's line", v.transform, "cloth_cream", 0.008f, Points);
            thread.enabled = false;
        }

        /// <summary>Out with the line, or back to the tip of the rod.</summary>
        void Cast(bool away)
        {
            cast = away;
            if (!away) { v.Rig.Grip(HumanRig.Right, null); if (thing != null) thing.StandAt(stoodAt, stood); }
            if (thing != null) thing.Lent = away;
            if (parked != null) parked.gameObject.SetActive(!away);
            if (thread != null) thread.enabled = away && cork != null;
            if (cork == null) return;
            cork.localScale = Vector3.one * (away ? 1.9f : 1f); // seen from the pier it is small enough
        }

        /// <summary>It leans against Tam's knee, out over the water. A bite draws the tip down, whoever pulls gets it up again.</summary>
        void Lean(Vector3 water, float dt)
        {
            if (thing == null) return;
            pulled = Mathf.Max(pulled - dt, 0f);
            tilt = Mathf.Lerp(tilt, pulled > 0f ? 6f : dip > 0f ? 27f + 2f * Mathf.Sin(dip * 17f) : 19f + Mathf.Sin(Time.time * 0.9f), 1f - Mathf.Exp(-9f * dt));
            Vector3 hand = v.transform.TransformPoint(s_Hand), out_ = water - hand;
            out_.y = 0f;
            Quaternion turn = Quaternion.LookRotation(out_) * Quaternion.Euler(tilt, 0f, -3f);
            Vector3 butt = hand - turn * s_Grip; // it turns in the hand, so the butt slides over the boards
            butt.y = s_Rod.y;
            thing.StandAt(butt, turn);
        }

        void Hang(Vector3 water, float dt)
        {
            if (cork == null) return;
            float t = Time.time;
            bool bite = dip > 0f;
            Vector3 at = water + Vector3.up * (bite ? -0.14f + Mathf.Sin(12f * dip) * 0.08f : 0.03f + 0.02f * Mathf.Sin(t * 3f));
            if (bite) at += new Vector3(Mathf.Sin(t * 9f), 0f, Mathf.Cos(t * 7f)) * 0.05f;
            cork.SetPositionAndRotation(at, Quaternion.Euler(6f * Mathf.Sin(t * 1.7f), 0f, 6f * Mathf.Cos(t * 1.3f)));
            slack = Mathf.Lerp(slack, bite ? 0.02f : 0.45f, 1f - Mathf.Exp(-(bite ? 14f : 3f) * dt)); // a fish pulls it straight
            Vector3 from = rod.TransformPoint(Curio.Tip), to = cork.TransformPoint(new Vector3(0f, 0.087f, 0f));
            Vector3 sway = new Vector3(Mathf.Sin(t * 1.1f), 0f, 0.4f * Mathf.Sin(t * 1.9f)) * (0.12f * slack);
            for (int i = 0; i < Points; i++)
            {
                float f = i / (Points - 1f), belly = 4f * f * (1f - f);
                thread.SetPosition(i, Vector3.Lerp(from, to, f) + (sway + Vector3.down * slack) * belly);
            }
        }

        public override bool Busy => leap > 0f;
        public override bool Occupied => leap > 0f; // whatever Tam said now would be cut off by the fish
        public override bool Pause => Busy;
        public override bool Hold => true;
        public override bool Urgent => true;
        public override string Offer => dip > 0f && v.At(Activity.Fish) ? VillagerBook.Pull : null;

        public override void Pull(IPlayer player, float progress)
        {
            dip = Mathf.Max(1f, dip);
            pulled = 0.2f;
            if (progress < 0.15f) { player.LookAt(line, 1f); Cam.Rig?.Regard(Float, 3.6f); } // something is about to come out of the water, and it is not Tam
            v.Rig.Nudge(Vector3.back * (0.025f * progress));
        }

        public override void Accept(IPlayer player)
        {
            if (dip <= 0f) return;
            player.Reach(rod != null ? rod.TransformPoint(s_Grip + Vector3.up * 0.25f) : s_Rod + Vector3.up * 0.65f);
            dip = 0f; wait = 7.5f; pulled = 0.8f;
            v.Rig.Gesture("cheer");
            saying = VillagerBook.Catches[catches % VillagerBook.Catches.Length];
            if (catches++ % VillagerBook.Catches.Length == 0)
            {
                leap = 1f;
                Cam.Rig?.Regard(Float, 2.4f);
                Fx.Play(FxKind.Splash, line, Vector3.up);
                Sfx.Play("splash_small", line, 0.6f, 1f, 30f);
                if (fish != null) fish.SetActive(true);
            }
            else Say();
        }

        // His words turn the view to the two of them. Said at once they hid the only big fish of the island.
        void Say()
        {
            if (saying == null) return;
            v.Speech.Say(saying);
            saying = null;
        }

        Vector3 Float => new Vector3(line.x, (WaterSurface.TryGet(line, out float y, out _) ? y : 0f) + 0.6f, line.z);

        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            bool here = v.At(Activity.Fish);
            if (here && !looked) TakeRod();
            if (cast != here) Cast(here);
            if (v.At(Activity.Nets) && !v.Speech.Showing) // Tam stands turned to whoever is talked to, with the net behind
            {
                Vector3 net = new Vector3(14.6f, 1.65f + 0.16f * Mathf.Sin(Time.time * 3f), -238.4f);
                v.Rig.Reach(HumanRig.Left, net, 0.85f);
                v.Rig.Reach(HumanRig.Right, net + Vector3.right * 0.24f, 0.65f);
            }
            if (!here) { dip = 0f; return; }
            Vector3 water = line;
            if (WaterSurface.TryGet(line, out float y, out _)) water.y = y;
            if (leap > 0f)
            {
                leap = Mathf.Max(0f, leap - dt);
                float t = 1f - leap;
                Vector3 p = water + new Vector3(-2.6f * t, 9f * t * (1f - t), -0.6f * t);
                if (fish != null) fish.transform.SetPositionAndRotation(p, Quaternion.LookRotation(new Vector3(-2.6f, 9f - 18f * t, -0.6f)));
                if (leap <= 0.12f) Say();
                if (leap <= 0f)
                {
                    if (fish != null) fish.SetActive(false);
                    Fx.Play(FxKind.SplashBig, p, Vector3.up);
                    Sfx.Play("splash_big", p, 0.55f, 1.25f, 45f);
                    Fx.Ripple(p, 1.3f);
                }
            }
            if (dip > 0f) dip -= dt;
            else if (!v.Speech.Telling && v.Distance <= 10f && (wait -= dt) <= 0f)
            {
                dip = 4f; wait = 5.5f;
                Fx.Ripple(water);
                v.Rig.Gesture("point");
            }
            if (v.Sits) Lean(water, dt); // Tam puts it out after sitting down
            Hang(water, dt);
            v.Rig.Grip(HumanRig.Right, v.Sits && !v.Speech.Telling ? handle : null); // who tells of a fish needs both hands
            if (!v.Speech.Telling) v.Rig.LookAt(water);
        }

        public override void Pack() { if (cast) Cast(false); }

        public override void Reset()
        {
            catches = 0; leap = dip = pulled = 0f; wait = 4f;
            if (fish != null) fish.SetActive(false);
        }
    }
}
