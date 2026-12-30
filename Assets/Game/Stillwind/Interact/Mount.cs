using UnityEngine;

namespace Stillwind
{
    /// <summary>A thing that takes hold of the player: seats, the boat, the swing, instruments. It guarantees the way out:
    /// interact or jump always lets go, and so do a new game, a missing part or being switched off.
    /// The anchor is where the body touches the thing: the seat under the hips when sitting, the back when lying, the feet
    /// when standing. Its forward is where the person faces; lying down, the feet point forward.</summary>
    public abstract class Mount : Thing
    {
        static Mount s_Held;
        static Transform s_Step;

        /// <summary>Who is on it, or null.</summary>
        protected IPlayer Rider { get; private set; }
        /// <summary>The interact and jump buttons as the rider presses them.</summary>
        protected Press Hand, Leap;
        /// <summary>Seconds since getting on.</summary>
        protected float Since { get; private set; }

        [Tooltip("It stands on something that moves, such as the whale. People then step off in its own axes.")] public bool carried;

        Transform anchor;
        Vector3 onFrom, onTo, stepFrom, stepTo;
        Quaternion turnFrom, turnTo;
        float onTime, stepTime, stepSeconds, stepLift, stepYaw, yawFrom, yawTo;
        bool telling;

        /// <summary>The body follows this point.</summary>
        protected Transform Anchor => anchor != null ? anchor : anchor = Point("anchor", transform);
        public bool Ridden => Rider != null;
        /// <summary>True once the body has arrived.</summary>
        protected bool Settled => onTime >= 1f;
        /// <summary>False when the player may keep something in the hand.</summary>
        protected virtual bool BothHands => true;
        /// <summary>What the player sits, stands or lies on right now, or null.</summary>
        internal static Transform Under => s_Held != null ? s_Held.transform : null;
        protected bool WantsOff => Hand.Down || Leap.Down;
        public override bool Available => base.Available && Rider == null;
        public override bool Regarded => false;
        protected internal override bool Busy => Rider != null;

        /// <summary>With somebody on it: read the controls and move.</summary>
        protected abstract void Ride(float dt);
        /// <summary>Its own motion, with or without a rider.</summary>
        protected virtual void Live(float dt) { }
        /// <summary>The rider has just left, in whatever way.</summary>
        protected virtual void Left() { }

        /// <summary>Takes the player on. at and facing are world space; from then on the anchor belongs to "on" and moves with it.</summary>
        protected void TakeHold(IPlayer player, PlayerPose pose, Transform on, Vector3 at, Quaternion facing, Transform handR = null, Transform handL = null)
        {
            if (s_Held != null && s_Held != this) s_Held.LetGo();
            if (BothHands) HandItem.PutAway();
            Relax(); // whoever wanted another view before
            Rider = player;
            s_Held = this;
            Since = stepSeconds = onTime = 0f;
            Hand.Swallow();
            Leap.Swallow();
            bool upright = pose == PlayerPose.Stand || pose == PlayerPose.Push || pose == PlayerPose.PullLever || pose == PlayerPose.Crouch;
            Vector3 ahead = Flat(player.Forward);
            if (ahead.sqrMagnitude < 0.01f) ahead = facing * Vector3.forward;
            // The body glides from where it stands to its place. A standing person's seat is half a metre up.
            var a = Anchor;
            a.SetParent(on, true);
            a.SetPositionAndRotation(at, facing);
            onTo = a.localPosition;
            turnTo = a.localRotation;
            a.SetPositionAndRotation(player.Position + Vector3.up * (upright ? 0f : pose == PlayerPose.Tow ? 1.1f : 0.5f), Quaternion.LookRotation(ahead, Vector3.up)); // a swimmer hangs below the hands
            onFrom = a.localPosition;
            turnFrom = a.localRotation;
            player.Attach(pose, a, handR, handL);
        }

        protected sealed override void Tick(float dt)
        {
            if (Rider != null)
            {
                Since += dt;
                Hand.Read(GameInput.InteractDown || GameInput.InteractHeld, dt);
                Leap.Read(GameInput.JumpDown || GameInput.JumpHeld, dt);
                if (Rider != Player.Current || Rider.Root == null || Since > 0.7f && Rider.State != MoveState.Attached) Abandon(); // something else moved the player
                else if (stepSeconds > 0f) Step(dt);
                else { Arrive(dt); Ride(dt); }
            }
            Live(dt);
        }

        void Arrive(float dt)
        {
            if (onTime >= 1f) return;
            onTime = Mathf.Min(1f, onTime + dt / 0.42f);
            float e = Ease(onTime);
            Anchor.localPosition = Vector3.Lerp(onFrom, onTo, e);
            Anchor.localRotation = Quaternion.Slerp(turnFrom, turnTo, e);
        }

        /// <summary>Let go here and now, with a push.</summary>
        protected void LetGo(Vector3 velocity = default)
        {
            var rider = Rider;
            if (rider == null) return;
            Abandon();
            if (rider.Root != null) rider.Detach(velocity);
        }

        /// <summary>Let go with a real jump.</summary>
        protected void Fling(Vector3 velocity)
        {
            var rider = Rider;
            if (rider == null) return;
            Abandon();
            if (rider.Root == null) return;
            rider.Detach(velocity);
            rider.Launch(velocity);
        }

        void Abandon()
        {
            if (Rider == null) return;
            Rider = null;
            stepSeconds = 0f;
            if (s_Held == this) s_Held = null;
            Quiet();
            Relax();
            Left();
        }

        /// <summary>Walk or hop to a spot on the ground and let go there. Nothing snaps.</summary>
        protected void StepOff(Vector3 feet, float yaw, float seconds = 0.4f, float lift = 0.08f)
        {
            if (Rider == null || stepSeconds > 0f) return;
            if (s_Step == null) s_Step = new GameObject("Step").transform;
            stepFrom = carried ? transform.InverseTransformPoint(Rider.Position) : Rider.Position;
            stepTo = carried ? transform.InverseTransformPoint(feet) : feet;
            Vector3 f = Flat(Rider.Forward);
            yawFrom = f.sqrMagnitude > 0.05f ? Yaw(f) : yaw;
            yawTo = yaw;
            stepYaw = transform.eulerAngles.y;
            stepTime = 0f;
            stepSeconds = Mathf.Max(0.05f, seconds);
            stepLift = lift;
            s_Step.SetPositionAndRotation(Rider.Position, Quaternion.Euler(0f, yawFrom, 0f));
            Rider.Attach(PlayerPose.Stand, s_Step);
            Quiet();
            Relax();
        }

        protected bool SteppingOff => stepSeconds > 0f;

        void Step(float dt)
        {
            stepTime += dt;
            float t = Mathf.Clamp01(stepTime / stepSeconds), e = Ease(t);
            Vector3 p = Vector3.Lerp(stepFrom, stepTo, e);
            if (carried) p = transform.TransformPoint(p);
            float turned = carried ? transform.eulerAngles.y - stepYaw : 0f;
            s_Step.SetPositionAndRotation(p + Vector3.up * (stepLift * 4f * t * (1f - t)), Quaternion.Euler(0f, Mathf.LerpAngle(yawFrom, yawTo, e) + turned, 0f));
            if (t >= 1f) LetGo();
        }

        /// <summary>A dry, free spot beside the mount, lower than "below". Looks ahead first, then to the sides, then behind.</summary>
        protected bool WayOut(Vector3 from, float yaw, float distance, out Vector3 feet, float below = float.MaxValue)
        {
            for (int i = 0; i < 8; i++)
            {
                float a = i switch { 0 => 0f, 1 => 45f, 2 => -45f, 3 => 90f, 4 => -90f, 5 => 135f, 6 => -135f, _ => 180f };
                Vector3 p = from + Quaternion.Euler(0f, yaw + a, 0f) * Vector3.forward * distance;
                if (Stand(p, out feet, transform, 0.9f, 1.6f) && feet.y < below && !Wet(feet) && Fits(feet)) return true;
            }
            feet = from;
            return false;
        }

        protected override void OnDisable()
        {
            LetGo();
            base.OnDisable();
        }

        protected internal override void StartOver() => LetGo();

        /// <summary>Tells the rider what the button does. The interactor keeps quiet while somebody is on a mount.</summary>
        protected void Tell(string text, Vector3 at, float progress = -1f)
        {
            var hud = Hud.Screen;
            if (hud == null) return;
            hud.Prompt(text, at, progress);
            telling = true;
        }

        protected void Quiet()
        {
            if (!telling) return;
            telling = false;
            Hud.Screen?.ClearPrompt();
        }

        /// <summary>Asks the camera for another view, when there is one.</summary>
        protected static void Frame(float distance, float height, float fov, float side = 0f)
        {
            var rig = Cam.Rig;
            if (rig != null) rig.Frame(distance, height, fov, side);
        }

        /// <summary>The view comes round over the shoulder nearest to it, to where the seat looks.</summary>
        protected static void ShareView(float ahead, float side)
        {
            var rig = Cam.Rig;
            if (rig == null) return;
            float now = Mathf.DeltaAngle(ahead, rig.Yaw);
            if (Mathf.Abs(now) > side + 25f) rig.Behind(ahead + (now < 0f ? -side : side));
        }

        protected static void Relax()
        {
            var rig = Cam.Rig;
            if (rig != null) rig.Relax();
        }

        protected static void Hint(string text, float seconds)
        {
            var hud = Hud.Screen;
            if (hud != null) hud.Hint(text, seconds);
        }
    }
}
