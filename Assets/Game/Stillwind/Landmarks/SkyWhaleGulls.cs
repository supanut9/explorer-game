using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A few gulls use the whale as a ferry. They stand on its stones with the beak in the wind, leave with a word of protest when somebody comes too close or the whale
    /// sings, hang over the meadow for a while and come down again. Everything is counted in the axes of the back, so they travel along.</summary>
    internal sealed unsafe class SkyWhaleGulls
    {
        enum Doing : byte { Stands, Hangs, Lands }

        struct Gull
        {
            public BirdRig Rig;
            public Transform Root;
            public Doing Now;
            public Vector3 At, Speed;
            public float Yaw, Rate, Own, Left, Mood, Glance, Call, Work;
            public int Spot, Habit;
        }

        const float Size = 1.2f, Shy = 2.6f;
        readonly Gull[] all = new Gull[4];
        readonly List<Vector3> spots;
        readonly bool[] taken;
        NativeArray<RigRef> refs;
        Unity.Mathematics.Random dice = new Unity.Mathematics.Random(0x6011u);
        readonly bool ready;
        bool shown;
        float time;

        public SkyWhaleGulls(Transform back, List<Vector3> spots)
        {
            this.spots = spots;
            taken = new bool[spots.Count];
            if (back == null || spots.Count < all.Length + 2) return;
            refs = new NativeArray<RigRef>(all.Length, Allocator.Persistent);
            for (int i = 0; i < all.Length; i++)
            {
                var g = Bank.Spawn("gull", back.position, back.rotation, back);
                if (g == null) return;
                foreach (var a in g.GetComponentsInChildren<Animator>(true)) a.enabled = false;
                var b = new Gull { Root = g.transform, Own = dice.NextFloat(), Spot = -1 };
                b.Rig = new BirdRig(b.Root, "gull", b.Own);
                b.Root.localScale = Vector3.one * Size;
                var skin = b.Rig.Bones.Skin;
                if (skin != null)
                {
                    skin.updateWhenOffscreen = false;
                    skin.skinnedMotionVectors = false;
                    var box = skin.localBounds;
                    box.Expand(Mathf.Max(box.size.x, Mathf.Max(box.size.y, box.size.z)) * 0.8f); // open wings reach far out
                    skin.localBounds = box;
                }
                refs[i] = b.Rig.Ref;
                all[i] = b;
                g.SetActive(false);
            }
            ready = true;
        }

        void Show(bool on)
        {
            if (shown == on) return;
            shown = on;
            for (int i = 0; i < all.Length; i++)
            {
                ref var b = ref all[i];
                b.Root.gameObject.SetActive(on);
                if (!on) continue;
                Leave(ref b);
                b.Spot = Choose(Vector3.zero, 0f);
                b.At = spots[b.Spot];
                b.Yaw = dice.NextFloat(-0.5f, 0.5f);
                b.Speed = Vector3.zero;
                b.Rig.Settle();
                b.Rig.Pose.Fly = 0f;
                Stand(ref b);
            }
        }

        void Leave(ref Gull b) { if (b.Spot >= 0) taken[b.Spot] = false; b.Spot = -1; }

        /// <summary>A free stone, not beside whoever walks here.</summary>
        int Choose(Vector3 player, float apart)
        {
            int pick = 0;
            for (int i = 0; i < 24; i++)
            {
                pick = dice.NextInt(spots.Count);
                if (!taken[pick] && (spots[pick] - player).sqrMagnitude >= apart * apart) break;
            }
            for (int i = 0; taken[pick] && i < spots.Count; i++) pick = (pick + 1) % spots.Count;
            taken[pick] = true;
            return pick;
        }

        void Stand(ref Gull b)
        {
            b.Now = Doing.Stands;
            b.Left = dice.NextFloat(16f, 45f);
            b.Mood = dice.NextFloat(1f, 5f);
            b.Habit = 0;
        }

        void Up(ref Gull b, Vector3 from)
        {
            Leave(ref b);
            Vector3 off = b.At - from;
            off.y = 0f;
            b.Speed = off.normalized * 1.6f + Vector3.up * 2.6f;
            b.Now = Doing.Hangs;
            b.Left = dice.NextFloat(9f, 20f);
            b.Work = 1f;
            Sfx.Play("wing_flap", b.Root.position, 0.45f, dice.NextFloat(0.85f, 1f), 28f);
            if (dice.NextFloat() < 0.6f) Cry(ref b);
        }

        void Cry(ref Gull b)
        {
            b.Call = 0.55f;
            Sfx.Play("gull", b.Root.position, 0.5f, dice.NextFloat(0.95f, 1.15f), 70f);
        }

        /// <summary>Something loud: up they go.</summary>
        public void Rise()
        {
            if (!ready || !shown) return;
            for (int i = 0; i < all.Length; i++) if (all[i].Now == Doing.Stands) all[i].Left = 0.15f + 0.7f * all[i].Own;
        }

        /// <summary>player: where somebody walks, in the axes of the back. ahead: how fast the whale flies.</summary>
        public void Tick(Transform back, bool awake, bool any, Vector3 player, float ahead, float dt)
        {
            if (!ready || back == null) return;
            Show(awake && (SkySystem.View() - back.position).sqrMagnitude < 95f * 95f);
            if (!shown) return;
            time += dt;
            for (int i = 0; i < all.Length; i++)
            {
                ref var b = ref all[i];
                ref var pose = ref b.Rig.Pose;
                b.Call -= dt;
                pose.Call = b.Call > 0f ? 1f : 0f;
                pose.Flat = 1f;
                pose.Leap = -1f;
                float turn = 0f;
                if (b.Now == Doing.Stands) Rest(ref b, ref pose, any, player, dt);
                else turn = Fly(ref b, ref pose, any, player, ahead, dt);
                b.Rate = Mathf.Lerp(b.Rate, turn, 1f - Mathf.Exp(-6f * dt));
                b.Rig.Place(b.At, b.Yaw, Size, Vector3.zero, b.Rate, dt);
                b.Rig.Eyes.Step(dt);
            }
            new SolveRigs { Rigs = (RigRef*)refs.GetUnsafePtr() }.Run(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                all[i].Rig.Write();
                all[i].Root.SetLocalPositionAndRotation(all[i].At, Quaternion.Euler(0f, all[i].Yaw * Mathf.Rad2Deg, 0f));
            }
        }

        void Rest(ref Gull b, ref BirdPose pose, bool any, Vector3 player, float dt)
        {
            pose.Fly = pose.Flap = pose.Flare = pose.Pitch = pose.Bank = 0f;
            float far = any ? (player - b.At).magnitude : 99f;
            b.Left -= dt;
            if (far < Shy || b.Left < 0f) { Up(ref b, any ? player : b.At - Vector3.forward); return; }
            b.Mood -= dt;
            if (b.Mood < 0f)
            {
                b.Habit = b.Habit != 0 ? 0 : dice.NextInt(1, 4); // preens, sits down, or says something
                b.Mood = b.Habit == 2 ? dice.NextFloat(6f, 12f) : b.Habit == 0 ? dice.NextFloat(2f, 6f) : dice.NextFloat(1.6f, 3.2f);
                if (b.Habit == 3) Cry(ref b);
                b.Glance = dice.NextFloat(-1.3f, 1.3f);
            }
            bool wary = far < Shy * 2.4f;
            pose.Preen = !wary && b.Habit == 1 ? 1f : 0f;
            pose.Sit = !wary && b.Habit == 2 ? 1f : 0f;
            pose.HeadLift = wary ? 0.8f : 0f;
            pose.LookWeight = 1f;
            float a = b.Yaw + b.Glance;
            pose.Look = wary ? player : b.At + new Vector3(Mathf.Sin(a) * 3f, 0.4f, Mathf.Cos(a) * 3f);
        }

        float Fly(ref Gull b, ref BirdPose pose, bool any, Vector3 player, float ahead, float dt)
        {
            pose.Preen = pose.Sit = pose.HeadLift = pose.LookWeight = 0f;
            pose.Fly = 1f;
            Vector3 wish;
            float brake = 0f;
            if (b.Now == Doing.Hangs)
            {
                // like gulls over a ferry: beak in the wind, a little to and fro
                float s = time * 0.23f + b.Own * 40f;
                Vector3 goal = new Vector3(Mathf.Sin(s) * 9f, 6.4f + 1.6f * Mathf.Sin(s * 1.7f + 1f) + b.Own, 4f + 10f * Mathf.Cos(s * 0.71f));
                wish = Vector3.ClampMagnitude((goal - b.At) * 0.8f, 4.2f);
                b.Left -= dt;
                if (b.Left < 0f) { b.Spot = Choose(player, any ? 6f : 0f); b.Now = Doing.Lands; }
            }
            else
            {
                Vector3 to = spots[b.Spot] - b.At;
                float wide = new Vector2(to.x, to.z).magnitude;
                if (any && wide > 1f && (player - spots[b.Spot]).sqrMagnitude < Shy * Shy * 1.7f) { Leave(ref b); b.Spot = Choose(player, 6f); }
                to.y += Mathf.Min(wide * 0.45f, 5f);
                wish = Vector3.ClampMagnitude(to * 1.5f, 4.5f);
                brake = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 2.6f, wide));
                if ((spots[b.Spot] - b.At).sqrMagnitude < 0.0016f)
                {
                    b.At = spots[b.Spot];
                    b.Speed = Vector3.zero;
                    b.Rig.Shake();
                    Stand(ref b);
                    return 0f;
                }
            }
            b.Speed = Vector3.Lerp(b.Speed, wish, 1f - Mathf.Exp(-(brake > 0.5f ? 7f : 1.7f) * dt));
            b.At += b.Speed * dt;

            Vector3 air = b.Speed + Vector3.forward * ahead;
            float flat = new Vector2(air.x, air.z).magnitude, turn = 0f;
            if (flat > 0.8f && brake < 0.9f)
            {
                turn = Mathf.Clamp(LifeMath.Wrap(Mathf.Atan2(air.x, air.z) - b.Yaw) * 2.5f, -2.4f, 2.4f);
                b.Yaw = LifeMath.Wrap(b.Yaw + turn * dt);
            }
            pose.Bank = Mathf.Clamp(-Mathf.Atan(flat * turn / 9.81f) - b.Speed.x * 0.07f, -0.8f, 0.8f);
            pose.Pitch = Mathf.Clamp(-Mathf.Atan2(b.Speed.y, Mathf.Max(flat, 3f)) * 0.6f, -0.6f, 0.5f);
            float work = Mathf.Clamp01(0.12f + b.Speed.y * 0.55f + 0.35f * Mathf.Sin(time * 0.7f + b.Own * 30f) + brake * 0.8f);
            b.Work = Mathf.Lerp(b.Work, work, 1f - Mathf.Exp(-2.5f * dt));
            pose.Flap = b.Work;
            pose.Flare = brake;
            return turn;
        }

        public void Dispose()
        {
            for (int i = 0; i < all.Length; i++) { all[i].Rig?.Dispose(); all[i].Rig = null; }
            if (refs.IsCreated) refs.Dispose();
        }
    }
}
