using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What the player's hands and eyes are busy with: reaching for things, carrying one, throwing it, waving, sitting down
    /// and glancing at whatever is interesting nearby.</summary>
    sealed class PlayerHands
    {
        const float Near = 0.60f;      // from here a hand gets everywhere without a step
        const float Close = 0.40f;     // any closer the knees are in it
        const float Petted = 0.42f;    // stroking an animal from here, its face stays free
        const float LongReach = 0.44f; // after this long the hand counts as there, however far it got
        const float Kept = 0.25f;      // things that hold the hand ask for it at least this often

        readonly PlayerMotor m_Motor;
        readonly Transform m_Socket;
        HumanRig m_Rig;

        public PlayerHands(PlayerMotor motor, Transform rightHand) { m_Motor = motor; m_Socket = rightHand; }

        /// <summary>The body these hands belong to. Changes when the player picks the other explorer.</summary>
        public void Use(HumanRig rig) => m_Rig = rig;

        // ---------------------------------------------------------------- reaching
        Action m_Touch;
        Vector3 m_Point;
        Vector3 m_Ask, m_Lag;          // the same point as the body sees it, and how far the hand is still behind it
        int m_Hand;
        float m_ReachTime = -1f, m_Since, m_Stay;
        bool m_Arrived, m_Low;
        bool m_Mouth;                  // what the right hand holds goes to the own mouth
        Func<Vector3> m_Stroke;
        float m_StrokeLeft;

        public bool Reaching => m_ReachTime >= 0f;
        /// <summary>Reaching, stroking or throwing.</summary>
        public bool Busy => Reaching || m_StrokeLeft > 0f || m_ThrowTime >= 0f;
        /// <summary>The same without a hand that is only held out, such as for a butterfly.</summary>
        public bool AtWork => m_StrokeLeft > 0f || m_Touch != null || m_ThrowTime >= 0f || m_Shows > 0f;
        /// <summary>Knows what flies by.</summary>
        public PlayerLife Life;
        /// <summary>Down on the haunches, because what the hands do is near the ground.</summary>
        public bool Kneeling => m_Low && (Reaching || m_StrokeLeft > 0f) && m_Motor.State == MoveState.Ground && !m_Motor.Sliding;

        public void Stroke(Func<Vector3> where, float seconds)
        {
            if (where == null || seconds <= 0f || m_Motor.State != MoveState.Ground) return;
            int there = Reaching && !m_Mouth ? m_Hand : -1;
            FinishReach();
            EndStroke(); // the other hand may be next
            Sitting = false;
            Vector3 p = where();
            Choose(p, false);
            if (there >= 0 && !m_Mouth && (Held == null || there == HumanRig.Left)) m_Hand = there; // unless one has just got there with nothing in it: a brush must not hop from hand to hand
            m_Point = p;
            m_Stroke = where;
            m_StrokeLeft = seconds;
        }

        void Choose(Vector3 point, bool eats)
        {
            Vector3 d = RigMath.Y(-m_Motor.Yaw) * (point - m_Motor.Position);
            m_Mouth = eats && Held != null && (point - m_Rig.HeadPosition).sqrMagnitude < 0.42f * 0.42f;
            m_Hand = !m_Mouth && (d.x < -0.10f || Held != null && (d.x < 0.30f || m_Paints > 0f)) ? HumanRig.Left : HumanRig.Right;
            m_Low = d.y < 0.56f;
        }

        void EndStroke()
        {
            if (m_Stroke == null) return;
            m_StrokeLeft = 0f;
            m_Stroke = null;
            m_Rig.Reach(m_Hand, m_Point, 0f);
        }

        void MoveStroke(float dt, bool steered)
        {
            if (m_Stroke == null) return;
            m_StrokeLeft -= dt;
            m_Point = m_Stroke();
            Vector3 flat = RigMath.Flat(m_Point - m_Motor.Position);
            if (steered || m_Motor.State != MoveState.Ground || m_StrokeLeft <= 0f || flat.sqrMagnitude > 2.4f) { EndStroke(); return; }
            if (flat.sqrMagnitude > 0.02f)
            {
                m_Motor.Face(RigMath.Yaw(flat));
                // An arm's length away, or the animal's face disappears behind the knees of whoever strokes it.
                float far = flat.magnitude;
                if (far < Petted - 0.03f && RoomBehind(flat / far)) m_Motor.StepTo(flat * (-Mathf.Min((Petted - far) * 5f + 0.2f, 1.1f) / far));
            }
            m_Rig.Reach(m_Hand, m_Point, 1f);
        }

        /// <summary>Every call to onTouch happens exactly once: when the hand arrives, or when something else comes first.</summary>
        public void Reach(Vector3 point, Action onTouch)
        {
            if (onTouch == null && RigMath.Flat(point - m_Motor.Position).sqrMagnitude > 4f) return; // nobody winds a gramophone while running away from it
            bool same = Reaching && !m_Arrived && onTouch == m_Touch && (point - m_Point).sqrMagnitude < 0.25f;
            if (same) { m_Point = point; return; }
            // Kept there by asking again and again: a crank, a brush, a butterfly. To let go in between makes the hand tremble.
            Vector3 ask = point - m_Motor.Position;
            if (Reaching && m_Arrived && onTouch == null && (ask - m_Ask).sqrMagnitude < 0.04f)
            {
                m_Lag += m_Ask - ask;
                m_Ask = ask;
                m_Point = point;
                m_Since = 0f;
                m_Stay = Kept;
                return;
            }
            FinishReach();
            EndStroke();
            Sitting = false; // nobody shuffles over there on the seat of the trousers
            Choose(point, onTouch == null); // food and tea are only held there, whoever wants to touch something says so
            m_Point = point;
            m_Touch = onTouch;
            m_ReachTime = 0f;
            m_Arrived = false;
        }

        /// <summary>Lets go at once. Somebody waiting for the touch still hears about it.</summary>
        void FinishReach()
        {
            if (!Reaching) return;
            m_ReachTime = -1f;
            m_Rig.Reach(m_Hand, m_Point, 0f);
            Action touch = m_Touch;
            m_Touch = null;
            touch?.Invoke();
        }

        void MoveReach(float dt, bool steered)
        {
            if (!Reaching) return;
            m_ReachTime += dt;
            if (m_Arrived)
            {
                m_Since += dt;
                if (m_Since > m_Stay) { FinishReach(); return; }
                m_Lag *= Mathf.Exp(-dt * 24f); // it glides from one ladle to the next
                if (m_Stay == Kept) StepUp(steered, 0f);
                m_Rig.Reach(m_Hand, m_Point + m_Lag, 1f);
                return;
            }
            float far = StepUp(steered, m_ReachTime);
            m_Rig.Reach(m_Hand, m_Point, 1f);
            bool there = m_ReachTime > 0.13f && (m_Rig.Palm(m_Hand) - m_Point).sqrMagnitude < 0.12f * 0.12f;
            if (!there && m_ReachTime < LongReach && far < 2.6f) return;
            m_Arrived = true;
            m_Since = 0f;
            m_Stay = m_Touch == null ? Kept : 0.14f;
            m_Ask = m_Point - m_Motor.Position;
            m_Lag = Vector3.zero;
            Action touch = m_Touch;
            m_Touch = null;
            touch?.Invoke();
        }

        /// <summary>Toward the thing, and up to it or back from it until the hand gets there. since is how long that has been going on. Returns how far away it is.</summary>
        float StepUp(bool steered, float since)
        {
            Vector3 flat = RigMath.Flat(m_Point - m_Motor.Position);
            float far = flat.magnitude;
            if (m_Motor.State != MoveState.Ground || m_Motor.Sliding || steered || m_Mouth || far <= 0.1f) return far;
            m_Motor.Face(RigMath.Yaw(flat));
            // Above the shoulder an arm gets less far, but any closer the hand covers the face.
            float high = (m_Point.y - m_Motor.Position.y - 1f) / 0.25f, gap = far - Mathf.Lerp(Near, 0.52f, high), tight = Mathf.Lerp(Close, 0.50f, high) - far;
            if (gap > 0.03f && since < 0.40f) m_Motor.StepTo(flat * (Mathf.Min(gap * 8f, 2.6f) / far));
            else if (tight > 0f && since < 0.30f && RoomBehind(flat / far)) m_Motor.StepTo(flat * (-Mathf.Min(tight * 8f + 0.3f, 1.6f) / far));
            return far;
        }

        /// <summary>Half a step back is fine, unless that is where the pier ends.</summary>
        bool RoomBehind(Vector3 ahead)
        {
            Vector3 at = m_Motor.Position - ahead * 0.4f;
            if (Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, 0.8f, 1, QueryTriggerInteraction.Ignore)) return true;
            // On a slope the land may be out of the reach of that ray.
            return Island.Ready && Mathf.Abs(Island.Height(at.x, at.z) - at.y) < 0.4f && WaterSurface.Depth(at) < 0.3f;
        }

        /// <summary>Half a step back from somebody who stands too near, with the eyes on them.</summary>
        public void KeepAway(Vector3 from, float distance)
        {
            if (m_Motor.State != MoveState.Ground || m_Motor.Sliding || Busy || Sitting) return;
            Vector3 flat = RigMath.Flat(from - m_Motor.Position);
            float far = flat.magnitude, tight = distance - far;
            if (tight < 0.03f) return;
            Vector3 ahead = far > 0.05f ? flat / far : RigMath.Heading(m_Motor.Yaw);
            if (!RoomBehind(ahead)) return;
            m_Motor.Face(RigMath.Yaw(ahead));
            m_Motor.StepTo(ahead * -Mathf.Min(tight * 5f + 0.3f, 1.4f));
        }

        // ---------------------------------------------------------------- carrying
        Transform m_Item;
        Vector3 m_ItemFrom;
        Quaternion m_ItemTurn;
        float m_ItemTime;

        public Transform Held => m_Item != null ? m_Item : null;

        public void Hold(Transform item)
        {
            if (item != null && item == m_Item) return;
            if (m_Item != null && m_Item.parent == m_Socket) m_Item.SetParent(null, true);
            m_Item = item;
            if (item == null) { m_Item = null; return; }
            item.SetParent(m_Socket, true);
            item.GetLocalPositionAndRotation(out m_ItemFrom, out m_ItemTurn);
            m_ItemTime = 0f;
        }

        void Carry(float dt)
        {
            if (m_Item != null && m_Item.parent != m_Socket) m_Item = null; // somebody else has it now
            m_Rig.Holding = m_Item != null ? 1f : 0f;
            if (m_Item == null || m_ItemTime >= 1f) return;
            m_ItemTime = Mathf.Min(1f, m_ItemTime + dt / 0.18f);
            float e = RigMath.Smooth01(m_ItemTime);
            m_Item.SetLocalPositionAndRotation(Vector3.Lerp(m_ItemFrom, Vector3.zero, e), Quaternion.Slerp(m_ItemTurn, Quaternion.identity, e));
        }

        // ---------------------------------------------------------------- painting
        Vector3 m_Tip;
        Color m_Paint;
        float m_Paints;

        public void Brush(Vector3 tip, Color paint)
        {
            // Whoever carries something has one hand left to paint with. They only learn now that it is a brush they reach out with.
            if (m_Paints <= 0f && Held != null && !m_Mouth && m_Hand == HumanRig.Right && (Reaching || m_StrokeLeft > 0f)) { m_Rig.Reach(m_Hand, m_Point, 0f); m_Hand = HumanRig.Left; }
            m_Tip = tip;
            m_Paint = paint;
            m_Paints = 0.25f;
        }

        /// <summary>Somebody paints: which hand has the brush, where its tip is, and what colour is on it.</summary>
        public bool Paints(out int hand, out Vector3 tip, out Color paint)
        {
            hand = m_Hand;
            tip = m_Tip;
            paint = m_Paint;
            return m_Paints > 0f && !m_Mouth && (Reaching || m_StrokeLeft > 0f); // nobody eats with a brush in the same hand
        }

        void Pinch(float dt)
        {
            m_Paints -= dt;
            bool paints = Paints(out int hand, out _, out _);
            for (int h = 0; h < 2; h++) m_Rig.Pinch(h, paints && h == hand);
        }

        // ---------------------------------------------------------------- throwing
        Action<Vector3, Vector3> m_Release;
        float m_ThrowTime = -1f, m_ThrowYaw;

        public void Throw(Action<Vector3, Vector3> release)
        {
            LetFly();
            Sitting = false;
            m_Release = release;
            m_ThrowTime = 0f;
            m_ThrowYaw = RigMath.Yaw(Aim());
            m_Rig.Gesture("throw");
        }

        void MoveThrow(float dt)
        {
            if (m_ThrowTime < 0f) return;
            m_ThrowTime += dt;
            m_Motor.Face(m_ThrowYaw);
            if (m_ThrowTime >= HumanRig.ThrowRelease) LetFly();
        }

        void LetFly()
        {
            m_ThrowTime = -1f;
            Action<Vector3, Vector3> release = m_Release;
            m_Release = null;
            release?.Invoke(m_Socket.position, Aim());
        }

        /// <summary>From the hand to whatever is in the middle of the screen.</summary>
        Vector3 Aim()
        {
            Camera eye = Cam.Rig != null ? Cam.Rig.Camera : null;
            if (eye == null) return RigMath.Heading(m_Motor.Yaw);
            Transform t = eye.transform;
            return (t.position + t.forward * 24f - m_Socket.position).normalized;
        }

        // ---------------------------------------------------------------- emotes
        static readonly string[] s_Emotes = { "wave", "cheer", "stretch", "sit" };
        int m_NextEmote;
        float m_EmoteTime = 100f, m_Shows; // seconds for which a wave or a cheer needs the arms

        /// <summary>Sitting on the ground until the player moves on.</summary>
        public bool Sitting { get; private set; }

        public void Emote(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (name != "sit") { m_Rig.Gesture(name); m_Shows = 1.5f; return; }
            Sitting = m_Motor.State == MoveState.Ground && !m_Motor.Sliding;
        }

        /// <summary>The emote button waves first. Pressed again soon, it goes through the others.</summary>
        public void NextEmote()
        {
            if (m_EmoteTime > 6f) m_NextEmote = 0;
            m_EmoteTime = 0f;
            if (Sitting) { Sitting = false; m_NextEmote = 0; return; }
            Emote(s_Emotes[m_NextEmote]);
            m_NextEmote = (m_NextEmote + 1) % s_Emotes.Length;
        }

        public void StandUp() => Sitting = false;

        // ---------------------------------------------------------------- looking
        Vector3 m_LookPoint;
        float m_LookTime, m_Check, m_Dwell;
        Interactable m_Seen;

        public void LookAt(Vector3 point, float seconds) { m_LookPoint = point; m_LookTime = seconds; }

        void Look(float dt)
        {
            m_LookTime -= dt;
            if (Reaching && m_Mouth) { m_Rig.LookAt(m_Rig.HeadPosition + RigMath.Heading(m_Motor.Yaw) * 2f + Vector3.down * 0.3f); return; }
            bool lens = Game.Mode == GameMode.Photo && m_LookTime > 0f; // in a photograph the eyes go where the photographer wants them
            if ((Reaching || m_StrokeLeft > 0f) && !lens) { m_Rig.LookAt(m_Point); return; }
            if (m_LookTime > 0f) { m_Rig.LookAt(m_LookPoint); return; }
            m_Check -= dt;
            m_Dwell += dt;
            if (m_Check <= 0f) { m_Check = 0.35f; Notice(); }
            // new things hold the eye for a moment, then it wanders on
            if (m_Seen != null && m_Dwell < 2.6f) { m_Rig.LookAt(m_Seen.Focus, 0.85f); return; }
            Camera eye = Cam.Rig != null ? Cam.Rig.Camera : null;
            bool idle = m_Motor.State == MoveState.Ground && m_Motor.Velocity.sqrMagnitude < 0.3f || m_Motor.State == MoveState.Attached;
            if (eye == null || !idle || !Game.Playing) { m_Rig.LookAhead(); return; }
            if (Life != null && Life.Watching(dt, out Vector3 up)) { m_Rig.LookAt(up, 0.8f); return; }
            // standing about, the explorer looks where the player looks
            Vector3 way = eye.transform.forward;
            float off = Mathf.Abs(Mathf.DeltaAngle(m_Motor.Yaw, RigMath.Yaw(way)));
            way.y += 0.12f;
            m_Rig.LookAt(m_Rig.HeadPosition + way * 12f, 0.6f * RigMath.Smooth(115f, 80f, off));
        }

        void Notice()
        {
            Interactable best = null;
            float near = 4.2f * 4.2f;
            Vector3 feet = m_Motor.Position, ahead = RigMath.Heading(m_Motor.Yaw);
            var all = Interactable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Interactable it = all[i];
                if (it == null) continue;
                Vector3 d = it.transform.position - feet;
                float m = d.x * d.x + d.y * d.y + d.z * d.z;
                if (m >= near || m < 0.2f || d.x * ahead.x + d.z * ahead.z < 0f || it.transform == m_Item) continue;
                near = m;
                best = it;
            }
            if (best == m_Seen) { if (m_Dwell > 9f && m_Motor.Velocity.sqrMagnitude < 0.3f) m_Dwell = 0f; return; }
            m_Seen = best;
            m_Dwell = 0f;
        }

        // ---------------------------------------------------------------- every frame
        /// <summary>steered: the player moves the stick, which always wins over what the hands would like the feet to do.</summary>
        public void Tick(float dt, bool steered)
        {
            m_EmoteTime += dt;
            m_Shows -= dt;
            if (steered || m_Motor.State != MoveState.Ground || m_Motor.Sliding) Sitting = false;
            if (steered) m_Low = false;
            MoveReach(dt, steered);
            MoveStroke(dt, steered);
            Pinch(dt);
            MoveThrow(dt);
            Carry(dt);
            Look(dt);
            Attend(steered);
        }

        /// <summary>Nobody talks over the shoulder: standing still, the body follows a look that goes far to the side.</summary>
        void Attend(bool steered)
        {
            bool free = m_LookTime > 0f && !steered && !Sitting && !Reaching && m_StrokeLeft <= 0f && m_Motor.State == MoveState.Ground && !m_Motor.Sliding && m_Motor.Velocity.sqrMagnitude < 0.3f;
            if (!free) { m_Attends = false; return; }
            float to = RigMath.Yaw(m_LookPoint - m_Motor.Position);
            m_Attends = Mathf.Abs(Mathf.DeltaAngle(m_Motor.Yaw, to)) > (m_Attends ? 6f : 40f);
            if (m_Attends) m_Motor.Face(to);
        }
        bool m_Attends;

        /// <summary>Somewhere else all of a sudden: finish what was going on.</summary>
        public void Interrupt()
        {
            Sitting = false;
            FinishReach();
            EndStroke();
            m_Paints = 0f;
            if (m_ThrowTime >= 0f) LetFly();
        }
    }
}
