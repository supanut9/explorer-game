using UnityEngine;

namespace Stillwind
{
    sealed class Tag : Pastime
    {
        int corner;
        float choose, breath, game, jump, hop, follow, trailWait, rest, laugh, chaseSpeck, stopped;
        bool chasing, separated;
        Stop target;
        public Tag(Villager v) : base(v) { target = v.Walk.Stop; }

        static bool Village(Vector3 p) => Mathf.Abs(p.x) < 22f && Mathf.Abs(p.z + 208f) < 20f;

        public override bool Busy => game > 0f;
        public override bool Chasing => Busy;
        public override bool Occupied => Busy;
        public override bool Invites => v.Speech.Greets;
        public override string Offer => !Busy && rest <= 0f && Village(v.Position) && !Clock.IsNight && Clock.Hour < 18.9f ? VillagerBook.Tag : null; // time for one more before going home

        public override void Accept(IPlayer player)
        {
            Hud.Screen?.Caption(VillagerBook.Race, 2.5f);
            game = 40f;
            choose = breath = laugh = 0f;
            chasing = separated = false;
            v.Rig.Gesture("laugh");
        }

        public override void Reset()
        {
            choose = breath = game = jump = hop = follow = trailWait = rest = laugh = chaseSpeck = stopped = 0f;
            chasing = separated = false;
            target = v.Walk.Stop;
        }

        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            choose -= dt; rest -= dt; laugh -= dt; trailWait -= dt;
            if (Busy)
            {
                game -= dt;
                if (game <= 0f || player == null || !Village(player.Position) || plan.Act == Activity.Home)
                { Finish(); return; }
                Chase(dt, player, ref pace);
            }
            else
            {
                if (plan.Act != Activity.Run) { target = plan; choose = 0f; return; }
                if (follow > 0f) follow -= dt;
                if (choose <= 0f && player != null && Village(player.Position) && v.Distance < 6f && trailWait <= 0f)
                {
                    follow = 4.5f; trailWait = 21f;
                }
                if (follow > 0f && player != null && Village(player.Position))
                {
                    if (choose <= 0f)
                    {
                        target = Towards(player.Position - player.Forward * 1.8f);
                        choose = 0.65f;
                    }
                }
                else if (v.At(Activity.Well) && breath <= 0f) { choose = 2.2f; breath = 9f; }
                else if (choose <= 0f && (v.Walk.Arrived || v.Walk.Failed || target.Act == Activity.Follow))
                {
                    target = VillagerBook.Circuit[corner++ % VillagerBook.Circuit.Length];
                    if (target.Act == Activity.Hop && (target.Z > -208f ? Clock.Hour < 11.5f : Clock.Hour >= 16f))
                        target = VillagerBook.Circuit[corner++ % VillagerBook.Circuit.Length];
                    choose = 0.75f;
                    if (corner % 3 == 0 && target.Act == Activity.Run)
                    {
                        v.Rig.Gesture("point");
                        chaseSpeck = 2.6f;
                    }
                }
                if (chaseSpeck > 0f)
                {
                    chaseSpeck -= dt;
                    pace *= 1.28f;
                    v.Rig.LookAt(v.Position + v.transform.forward * 1.8f +
                        v.transform.right * Mathf.Sin(chaseSpeck * 5f) + Vector3.up * 0.3f);
                }
                breath -= dt;
                Wait(dt, player, ref pace);
            }
            plan = target;
            jump -= dt;
            if (jump <= 0f && !v.Walk.Seated && !v.Speech.Showing && !v.Walk.Arrived)
            {
                jump = 4.8f - Progress.WokenCount * 0.48f;
                hop = 0.52f;
            }
            if (hop > 0f)
            {
                hop = Mathf.Max(0f, hop - dt);
                float t = hop / 0.52f;
                v.Lift = 4f * t * (1f - t) * (0.21f + Progress.WokenCount * 0.04f);
                if (hop == 0f) v.Rig.Land(2.5f);
            }
        }

        // Somebody comes up and wants something: a moment on the spot, or nobody would ever get hold of them. Then there is running to be done again.
        void Wait(float dt, IPlayer player, ref float pace)
        {
            if (player == null || v.Distance > 6f) { stopped = 0f; return; }
            Vector3 to = v.Position - player.Position;
            to.y = 0f;
            if (stopped > 3.5f || v.Distance > 3.4f || Vector3.Dot(to.normalized, player.Forward) < 0.55f) return;
            stopped += dt;
            pace = 0f;
            v.Rig.LookAt(player.Position + Vector3.up);
        }

        void Chase(float dt, IPlayer player, ref float pace)
        {
            if (v.Distance > 1.65f) separated = true;
            if (!chasing && game < 38f) separated = true;
            if (separated && v.Distance <= 1.3f)
            {
                if (chasing) { Finish(); return; }
                Progress.Set("tag");
                TagSlate.OneMore();
                Hud.Screen?.Caption(VillagerBook.Caught, 2.5f);
                chasing = true; separated = false;
                game = Mathf.Min(game, 16f);
                breath = 1.65f; choose = 0f;
                v.Rig.Gesture("laugh");
            }
            if (chasing)
            {
                breath -= dt;
                if (breath <= 0f) separated = true;
                pace = breath > 0f ? 0f : 4.45f;
                if (choose <= 0f)
                {
                    target = Towards(player.Position);
                    choose = 0.45f;
                }
                return;
            }
            if (laugh <= 0f)
            {
                v.Rig.Gesture("laugh");
                laugh = 4f;
            }
            if (laugh > 2.4f) v.Rig.LookAt(player.Position + Vector3.up);
            pace = Mathf.Lerp(0.32f, 4.35f, Mathf.InverseLerp(22f, 34f, game));
            if (choose > 0f) return;
            choose = 1.55f;
            Vector3 away = v.Position - player.Position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.1f) away = v.transform.forward;
            Vector3 dodge = Quaternion.Euler(0f, (++corner & 1) == 0 ? 53f : -53f, 0f) * away.normalized;
            Vector3 aim = v.Position + dodge * 7f;
            if (Mathf.Abs(aim.x) > 13f || Mathf.Abs(aim.z + 208f) > 10f)
                aim = new Vector3(-v.Position.x * 0.6f, 0f, -208f + ((corner & 1) == 0 ? 6f : -6f));
            target = Towards(aim);
        }

        static Stop Towards(Vector3 at) => new Stop(0f, Mathf.Round(at.x), Mathf.Round(at.z), 0f, Activity.Follow);

        void Finish()
        {
            if (chasing && v.Distance <= 1.3f) Hud.Screen?.Caption(VillagerBook.Even, 2.6f);
            else if (v.Distance < 10f) Hud.Screen?.Caption(VillagerBook.Rest, 2.6f);
            Reset();
            rest = 12f;
        }
    }
}
