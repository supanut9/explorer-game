using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The numbers that decide how looking around feels.</summary>
    [Serializable]
    public sealed class CameraFeel
    {
        public float distance = 4.6f, nearest = 2.5f, farthest = 8f;
        [Tooltip("Metres above the feet the view turns around.")] public float height = 1.5f;
        [Tooltip("Degrees the view looks down when nobody touches it.")] public float rest = 10f;
        public float lowest = -50f, highest = 75f;

        [Header("Looking")]
        [Tooltip("Degrees for each unit of mouse movement.")] public float mouse = 2.2f;
        [Tooltip("Degrees a second with the stick at the rim.")] public float stickYaw = 190f;
        public float stickPitch = 120f;
        [Tooltip("Seconds without looking around until the view drifts back behind the player, and how fast.")] public float returnAfter = 1.2f;
        public float returnSpeed = 48f;

        [Header("Lens")]
        public float fov = 52f;
        public float sprintFov = 6f, glideFov = 10f;

        [Tooltip("Lock and hide the mouse pointer while playing.")] public bool ownPointer = true;
    }

    /// <summary>What the camera knows about whom it follows. Filled in every frame before the camera moves.</summary>
    struct CameraSubject
    {
        public Vector3 Feet, Velocity;
        /// <summary>Where the body faces, how far the wing leans and how steeply the path climbs, in degrees.</summary>
        public float Yaw, Bank, Slope;
        /// <summary>-1 slow, 1 a full dive.</summary>
        public float Dive;
        public float AirTime;
        public MoveState State;
        /// <summary>Going to and fro on something: the view stays calm in the middle.</summary>
        public bool Swinging;
        public bool Rowing;
        /// <summary>Pulled over the water at speed, with leaps: the view takes them softly.</summary>
        public bool Towed;
        /// <summary>The player pushes the stick.</summary>
        public bool Steered;
    }

    /// <summary>The eye behind the player: turns with the mouse or the stick, follows softly, keeps out of walls and drifts back
    /// behind the player when nobody looks around. It moves the camera while playing, reading the journal, pausing and in films.
    /// In the title and in photo mode the camera belongs to somebody else.</summary>
    [DefaultExecutionOrder(40), DisallowMultipleComponent, AddComponentMenu("")]
    public sealed partial class CameraRig : MonoBehaviour, ICameraRig
    {
        const int Solid = 1; // the default layer

        internal CameraFeel Feel = new CameraFeel();
        internal CameraSubject Subject;
        /// <summary>Told 0..1 how much of the player to show when the camera comes very close.</summary>
        internal Action<float> Unveil;
        internal Action<bool> LeaveOut; // the explorer is not part of this shot, and neither is their shadow

        readonly CameraFilm m_Film = new CameraFilm();
        readonly RaycastHit[] m_Hits = new RaycastHit[24];
        Camera m_Camera;

        float m_Yaw, m_Pitch = 10f, m_Zoom;
        Vector2 m_Stick;
        float m_Untouched, m_Idle, m_Sway;

        Vector3 m_Point, m_PointSpeed;     // the feet, followed softly
        float m_Takeoff, m_Tall = 0.085f;  // height where the last jump began; how lazily the view follows up and down
        Transform m_Seat;
        float m_Side, m_Tight, m_High, m_Distance, m_Fov, m_Roll, m_Reach, m_Blocked, m_Ride;
        bool m_Settle = true, m_Cut = true, m_Mine, m_WasFilm;
        WindingStair m_Stair;
        float m_RideTime;
        float RideSide => Mathf.Sin(m_RideTime * 0.09f);
        float m_Bearing;
        readonly HashSet<Collider> m_Rails = new HashSet<Collider>(); // one looks between their bars
        float m_SnapTime = -10f;

        bool m_Framed;
        float m_FrameDistance, m_FrameHeight, m_FrameFov, m_FrameSide;

        Vector3 m_ShowAt;                  // something the player should not hide
        float m_ShowLeft, m_ShowSide, m_ShowWish, m_ShowWay, m_ShowGo, m_RefusedLeft;
        Vector3 m_Refused;
        float m_CloseLeft, m_Close;        // the same thing is small: the view leans in
        float m_BehindLeft, m_BehindYaw;
        bool m_BehindSeat;
        bool m_ShowBlocked;                // a wall is in the way of that: rather see anything at all
        Vector3 m_ShowFeet;                // where the explorer stood when somebody last asked for it
        bool m_StepHurts;                  // the step over the shoulder would press the lens into something
        float m_TurnYaw, m_TurnPitch;      // degrees a second the view would like to turn by itself
        float m_AutoYaw, m_AutoPitch;      // and what it does
        Vector3 m_Pulled, m_PullMelt, m_PullMeltV; // how far the turning point is pulled down, and what the eye does not know of it yet
        bool m_Unseen;                     // a film hid this view in the last picture
        float m_Free = 100f, m_Far = 1f;   // how much room there is behind the player, and how much is wanted
        float m_GiveLeft, m_GiveYaw, m_GivePitch, m_GiveGo, m_GiveWait;
        static readonly float[] s_Turns = { 0f, 20f, -20f, 40f, -40f, 62f, -62f, 90f, -90f, 130f, -130f }, s_Tilts = { 0f, 24f, 40f, 62f, -9f }; // the last two: out of a crevice, and from under a roof

        CameraView m_Last, m_From;
        float m_Blend = 1f, m_BlendTime = 1f;
        bool m_WantClose, m_WasClose;      // with less camera movement: the view stands near a small thing

        struct Quake { public float Strength, Left, Length; public float Power => Left > 0f ? Strength * Mathf.Pow(Left / Length, 1.5f) : 0f; }
        readonly Quake[] m_Quakes = new Quake[4];

        // ---------------------------------------------------------------- what others may ask for
        public Camera Camera { get { if (m_Camera == null) Find(); return m_Camera; } }
        /// <summary>Where a stick that is pushed forward leads to. That is where the view looks, but on a winding stair with less camera movement (Climb).</summary>
        public float Yaw => m_Yaw + m_Round;
        float m_Round;
        /// <summary>How far down the hand points the view, in degrees, for tests.</summary>
        public float HandPitch => m_Pitch;
        public bool InFilm => m_Film.Running;
        /// <summary>For tests: how near the eye had to come, and what it would like.</summary>
        internal float Reach => m_Reach;
        /// <summary>The view turns to something, or leans in on it: nothing else should lie over the picture.</summary>
        internal bool Shows => m_CloseLeft > 0f || m_ShowLeft > 0f && !m_ShowBlocked;
        internal Vector3 Shown => m_ShowAt;
        internal string Notes => $"yaw {m_Yaw:F0} pitch {m_Pitch:F0} reach {m_Reach:F1} free {m_Free:F1} of {m_Far:F1} arm +{m_ArmUp:F0} aside {m_Swing:F0} over {m_Tilt:F0} show {Mathf.Max(m_ShowLeft, 0f):F1} give {Mathf.Max(m_GiveLeft, 0f):F1} untouched {m_Untouched:F1}";

        public void PlayFilm(Shot[] shots, Action done = null)
        {
            if (shots == null || shots.Length == 0 || Camera == null || Game.Mode == GameMode.Title) { done?.Invoke(); return; }
            m_Film.Play(shots, done, Time.unscaledTime - m_SnapTime < 0.5f);
        }

        public void Shake(float strength, float seconds = 0.4f)
        {
            if (Comfort.CalmCamera) return;
            if (!(strength > 0f) || !(seconds > 0f)) return;
            int k = 0;
            for (int i = 1; i < m_Quakes.Length; i++) if (m_Quakes[i].Power < m_Quakes[k].Power) k = i;
            m_Quakes[k] = new Quake { Strength = Mathf.Min(strength, 1f), Left = seconds, Length = seconds };
        }

        public void Frame(float distance, float height, float fov, float side = 0f)
        {
            m_Framed = true;
            m_FrameDistance = distance;
            m_FrameHeight = height;
            m_FrameFov = fov;
            m_FrameSide = side;
        }

        public void Relax() => m_Framed = false;

        public void Regard(Vector3 point, float seconds, float side = 34f) => Look(point, seconds, side);

        public void Toward(Vector3 point, float seconds)
        {
            m_FarAt = point;
            m_FarLeft = seconds;
            m_FarGo = m_ShowLeft = m_CloseLeft = 0f; // what was looked at until now has been seen
        }
        Vector3 m_FarAt;
        float m_FarLeft, m_FarGo;

        bool Look(Vector3 point, float seconds, float side)
        {
            // Whoever turned the view away from it has seen enough. Those who ask in every picture go unheard until they have been silent for a while.
            if (m_RefusedLeft > 0f && (point - m_Refused).sqrMagnitude < 1f) { m_Refused = point; m_RefusedLeft = 0.5f; return false; }
            // Whoever wants to see it from further round is heard, although the view is already on its way to a smaller wish.
            m_ShowFeet = Subject.Feet;
            if (m_ShowLeft <= 0f || (point - m_ShowAt).sqrMagnitude > 1f || side > m_ShowWish + 4f) { m_ShowWay = m_ShowGo = 0f; m_WantClose = m_ShowBlocked = false; m_ShowSide = m_ShowWish = side; }
            m_ShowAt = point;
            m_ShowLeft = seconds;
            return true;
        }

        public void Closer(Vector3 point, float seconds, float side = 0f)
        {
            if (Comfort.CalmCamera && (Subject.Steered || m_Untouched <= 0f || Player.Exists && Player.Current.MoveInput.sqrMagnitude > 0.01f)) return;
            if (!Look(point, seconds, side > 0f ? side : point.y - Subject.Feet.y > 1.2f ? 52f : 40f)) return;
            if (Comfort.CalmCamera && m_CloseLeft <= 0f) m_WantClose = true;
            else m_CloseLeft = seconds;
        }

        public void Behind(float yaw, float give = 0f)
        {
            // A wall behind the back: from beside it, as far round as they allow, or the view stays where it is.
            float off = 0f, side = Mathf.DeltaAngle(yaw, m_Yaw) < 0f ? -1f : 1f;
            while (Freedom(yaw + off, m_Pitch) < 2.4f)
            {
                off = off * side > 0f ? -off : -off + 15f * side;
                if (Mathf.Abs(off) > give) return;
            }
            m_BehindYaw = yaw + off;
            m_BehindLeft = 3f;
            m_BehindSeat = false;
        }

        /// <summary>Behind the player at once, with nothing left over from before.</summary>
        public void Snap()
        {
            m_BehindLeft = 0f;
            m_Cut = true;
            m_SnapTime = Time.unscaledTime;
            m_Pitch = Feel.rest;
            m_Untouched = m_Idle = m_ShowLeft = m_FarLeft = m_CloseLeft = m_GiveLeft = m_GiveWait = m_AutoYaw = m_AutoPitch = m_TalkLeft = m_SwingTo = m_TiltTo = 0f;
            m_Framed = false;
            m_Round = 0f;
            if (Player.Exists) m_Yaw = RigMath.Yaw(Player.Current.Forward);
        }

        /// <summary>With less camera movement the view does not swing round by itself. Where it has to look somewhere else it is there at once, like a cut in a film.</summary>
        void CutTo(float yaw, float pitch)
        {
            m_Yaw = yaw;
            m_Pitch = Mathf.Clamp(pitch, Feel.lowest, Feel.highest);
            m_AutoYaw = m_AutoPitch = m_TurnYaw = m_TurnPitch = 0f;
            m_BehindLeft = m_GiveLeft = 0f;
            m_Cut = true;
        }

        /// <summary>It is in the picture as the view stands, with nothing and nobody before it.</summary>
        bool InPicture(Vector3 p)
        {
            Vector3 eye = m_Last.At, way = Quaternion.Inverse(m_Last.Turn) * (p - eye);
            float high = Mathf.Tan(m_Last.Fov * 0.5f * Mathf.Deg2Rad) * way.z, wide = high * (m_Camera != null ? m_Camera.aspect : 1.6f);
            return way.z > 0.3f && Mathf.Abs(way.x) < 0.85f * wide && Mathf.Abs(way.y) < 0.8f * high && Sees(eye, Vector3.MoveTowards(p, eye, 0.35f)) && RigMath.Beside(eye, p, Subject.Feet, 1.5f) > 0.26f;
        }

        // ---------------------------------------------------------------- setting up
        void OnEnable() => Game.ModeChanged += OnMode;

        void Start()
        {
            foreach (var c in FindObjectsByType<Collider>(FindObjectsInactive.Include)) if (c.name.StartsWith("col_rail", StringComparison.Ordinal)) m_Rails.Add(c);
        }

        void OnDisable()
        {
            Game.ModeChanged -= OnMode;
            m_Film.ModeChanged(GameMode.Title);
            if (Feel.ownPointer && Cursor.lockState == CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        void OnMode(GameMode from, GameMode to) => m_Film.ModeChanged(to);

        bool Find()
        {
            m_Camera = Camera.main;
            if (m_Camera == null && this != null && isActiveAndEnabled)
            {
                var g = new GameObject("Main Camera") { tag = "MainCamera" };
                m_Camera = g.AddComponent<Camera>();
                m_Camera.farClipPlane = 3200f;
                if (FindAnyObjectByType<AudioListener>() == null) g.AddComponent<AudioListener>();
            }
            if (m_Camera == null) return false;
            m_Camera.nearClipPlane = Mathf.Min(m_Camera.nearClipPlane, 0.1f);
            return true;
        }

        // ---------------------------------------------------------------- looking around, early in the frame
        /// <summary>Reads the mouse or the stick. Called before the player moves, so that forward already means the new forward.</summary>
        internal void Look(float dt, bool playing)
        {
            if (dt <= 0f) return;
            if (m_Zoom <= 0f) m_Zoom = Feel.distance;
            if (!playing) { m_Stick = Vector2.zero; m_Untouched = m_AutoYaw = m_AutoPitch = 0f; return; }

            Vector2 look = GameInput.LookValue, turn;
            if (GameInput.Gamepad || GameInput.FakeLook.HasValue)
            {
                look = Vector2.ClampMagnitude(look, 1f);
                look *= look.magnitude; // fine in the middle, quick at the rim
                m_Stick = Vector2.Lerp(m_Stick, look, RigMath.Ease(dt, 0.04f));
                turn = new Vector2(m_Stick.x * Feel.stickYaw, m_Stick.y * Feel.stickPitch) * dt;
            }
            else
            {
                m_Stick = Vector2.zero;
                turn = Vector2.ClampMagnitude(look, 30f) * Feel.mouse;
            }
            turn *= Mathf.Max(Settings.LookSpeed, 0.05f);
            m_Yaw += turn.x;
            m_Pitch += Settings.InvertY ? turn.y : -turn.y;

            float scroll = GameInput.Wheel(9f);
            if (scroll != 0f) m_Zoom = Mathf.Clamp(m_Zoom * Mathf.Exp(-0.10f * scroll), Feel.nearest, Feel.farthest);
            // a gamepad has no wheel: a click of its right stick goes from near to usual to far, and round again
            bool click = GameInput.Distance != null && GameInput.Distance.WasPressedThisFrame();
            if (click) m_Zoom = m_Zoom < Feel.distance * 0.85f ? Feel.distance : m_Zoom < Feel.distance * 1.2f ? Feel.distance * 1.45f : Feel.distance * 0.65f;

            bool touched = look.sqrMagnitude > 1e-6f || scroll != 0f || click;
            m_Untouched = touched ? 0f : m_Untouched + dt;
            m_HandRate = RigMath.To(m_HandRate, turn.magnitude / dt, 0.12f, dt);
            m_Idle = touched || Subject.Steered || Subject.State == MoveState.Glide || Subject.State == MoveState.Air ? 0f : m_Idle + dt;
            m_TurnYaw = m_TurnPitch = 0f;
            if (!Talk(dt, turn.magnitude) && !Wind(dt)) { Return(dt); StepAside(dt, touched); ComeRound(dt, touched); Turn(dt, touched); }
            else { m_FarLeft = 0f; Turn(dt, touched); }
            // what the view does by itself begins and ends softly, and is over at once when the hand takes it
            m_AutoYaw = RigMath.To(m_AutoYaw, m_TurnYaw, touched ? 0.02f : 0.07f, dt);
            m_AutoPitch = RigMath.To(m_AutoPitch, m_TurnPitch, touched ? 0.02f : 0.07f, dt);
            m_Yaw += m_AutoYaw * dt;
            m_Pitch += m_AutoPitch * dt;
            if (SkyWhale.Ridden && m_Idle > 3f && !Comfort.CalmCamera)
            {
                // slowly around the whole animal: first over its back, then from the side, where head and wings show
                m_RideTime += dt;
                float ahead = LandmarkMath.Yaw(SkyWhale.Current.Body.forward) + 82f * RideSide, go = Mathf.Clamp01((m_Idle - 3f) / 3f) * dt;
                m_Yaw += Mathf.Clamp(Mathf.DeltaAngle(m_Yaw, ahead) * 0.4f, -14f, 14f) * go;
                m_Pitch += Mathf.Clamp((21f - 8f * Mathf.Abs(RideSide) - m_Pitch) * 0.4f, -7f, 7f) * go;
            }
            else if (!SkyWhale.Ridden) m_RideTime = 0f;
            m_Pitch = Mathf.Clamp(m_Pitch, Feel.lowest, Feel.highest);
            m_Yaw = Mathf.Repeat(m_Yaw + 180f, 360f) - 180f;
        }

        /// <summary>On a stair around a tower the view goes round with the climber, whatever the hand does. Left alone it settles behind them and
        /// a little to the outside, over the rail.</summary>
        bool Wind(float dt)
        {
            var stair = Subject.State == MoveState.Ground || Subject.State == MoveState.Air ? WindingStair.At(Subject.Feet) : null;
            bool on = stair != null && stair == m_Stair;
            m_Stair = stair;
            if (stair == null || !Comfort.CalmCamera)
            {
                if (Mathf.Abs(m_Round) > 12f) CutTo(Yaw, m_Pitch); // off the stair: the picture shows again where forward leads
                m_Round = 0f;
            }
            if (stair == null) return false;
            float bearing = RigMath.Yaw(Subject.Feet - stair.Foot), by = on ? Mathf.DeltaAngle(m_Bearing, bearing) : 0f;
            m_Bearing = bearing;
            float round = Mathf.DeltaAngle(bearing, Subject.Yaw), side = Mathf.Sign(round);
            // Whoever stands at the rail and looks out, jumps off, or walks up to the lamp does not go round the tower: they keep their view.
            bool climbs = m_Untouched > 0.4f && Subject.Steered && Subject.State != MoveState.Air && Mathf.Abs(Mathf.Sin(round * Mathf.Deg2Rad)) > 0.5f;
            if (Comfort.CalmCamera) { Climb(dt, by, climbs ? bearing + side * 106f : Yaw + by, climbs ? side : 0f); return true; }
            m_Yaw += by;
            if (!climbs) return true;
            m_TurnYaw = Mathf.Clamp(Mathf.DeltaAngle(m_Yaw, bearing + side * 106f) * 3f, -170f, 170f);
            m_TurnPitch = Mathf.Clamp((Feel.rest - 0.35f * Subject.Slope - m_Pitch) * 1.5f, -30f, 30f);
            return true;
        }

        /// <summary>With less camera movement the island does not rush past behind the tower. Forward still leads on along the stair, but the picture stands. It looks from outside at
        /// the climber who comes along, lets them pass, and is further ahead again before the tower hides them, as in a film.</summary>
        void Climb(float dt, float by, float ahead, float side)
        {
            m_Round += by + Mathf.Clamp(Mathf.DeltaAngle(Yaw + by, ahead) * 3f, -170f, 170f) * dt;
            if (m_Untouched < 0.1f) m_Round = RigMath.To(m_Round, 0f, 0.2f, dt); // a hand on the view: forward is what one sees
            if (side != 0f ? side * m_Round < 8f && side * m_Round > -115f : Mathf.Abs(m_Round) < 115f) return;
            float to = Yaw;
            CutTo(to + 95f * side, side != 0f ? Feel.rest - 0.35f * Subject.Slope : m_Pitch);
            m_Round = to - m_Yaw;
        }

        /// <summary>Left alone, the view swings back behind a moving player: the more across the picture they go, the quicker.
        /// Somebody who runs straight at the camera is left in peace.</summary>
        void Return(float dt)
        {
            float speed = RigMath.Flat(Subject.Velocity).magnitude;
            bool glide = Subject.State == MoveState.Glide, foot = Subject.State == MoveState.Ground;
            if (Subject.State == MoveState.Air && Subject.Velocity.y < -9f && m_Untouched > 0.3f)
            {
                m_TurnPitch += Mathf.Clamp((36f - m_Pitch) * 2f, -20f, Comfort.CalmCamera ? 15f : 45f); // a long fall: look where it ends
                return;
            }
            float wait = glide ? Feel.returnAfter * 0.5f : Feel.returnAfter;
            if (m_Untouched < wait || Subject.Swinging || !(Subject.Steered || glide)) return;
            float go = Mathf.Clamp01((m_Untouched - wait) / 0.8f) * RigMath.Smooth(0.6f, 4f, speed) * (glide ? 2.2f : GameInput.Gamepad ? 1f : 0.6f);
            // whoever is pulled hangs a little turned toward what pulls: behind their back the view would go round and round, and the dolphin after it
            float way = Subject.Towed ? RigMath.Yaw(Subject.Velocity) : Subject.Rowing && Mount.Under != null ? RigMath.Yaw(Mount.Under.forward) : Subject.Yaw;
            m_TurnYaw += Mathf.Sin(Mathf.DeltaAngle(m_Yaw, way) * Mathf.Deg2Rad) * Feel.returnSpeed * go;
            float rest = Feel.rest + (glide ? 3f + 11f * Mathf.Max(Subject.Dive, 0f) : foot ? Mathf.Clamp(-Subject.Slope * 0.35f, -11f, 14f) : Subject.Towed ? -1f : 3f);
            m_TurnPitch += Mathf.Clamp((rest - m_Pitch) * 0.9f, -16f, 16f) * go;
        }

        /// <summary>What a good camera operator does without being asked: shows the thing in the player's hands, and looks for a better place when
        /// there is a wall behind the player. Any touch of the mouse or the stick ends it.</summary>
        void StepAside(float dt, bool touched)
        {
            m_RefusedLeft -= dt;
            if (Subject.Steered && m_WantClose && Comfort.CalmCamera) { m_WantClose = false; m_ShowLeft = 0f; }
            if (touched && m_ShowLeft > 0f) { m_Refused = m_ShowAt; m_RefusedLeft = 0.5f; }
            if (touched || Subject.Swinging || SkyWhale.Ridden) { m_ShowLeft = m_CloseLeft = m_GiveLeft = 0f; return; }
            m_ShowLeft -= dt;
            if (m_ShowLeft > 0f && RigMath.Flat(Subject.Feet - m_ShowFeet).sqrMagnitude > 1.6f * 1.6f && RigMath.Flat(m_ShowAt - Subject.Feet).magnitude > RigMath.Flat(m_ShowAt - m_ShowFeet).magnitude + 0.8f) m_ShowLeft = m_CloseLeft = 0f; // they have gone on
            m_CloseLeft = Subject.Steered && m_Close > 0.3f ? 0f : m_CloseLeft - dt;
            if (Subject.Steered && Subject.State != MoveState.Attached || m_Untouched < 0.12f) { m_GiveLeft = 0f; return; }
            if (m_ShowLeft <= 0f || m_ShowBlocked && m_GiveLeft <= 0f && Arrived) m_ShowBlocked = false; // where they stand now there may be room
            bool show = m_ShowLeft > 0f && !m_ShowBlocked;
            if (show && Comfort.CalmCamera) ShowAtOnce(dt);
            else if (show) Show(dt);
            if (!show || m_Free < 1.3f) GiveWay(dt); else m_GiveLeft = 0f;
        }

        void Turn(float dt, bool touched)
        {
            float room = 1f;
            if (m_FarLeft > 0f) GoRound(dt, touched, ref room);
            m_Ahead = RigMath.To(m_Ahead, room, room < m_Ahead ? 0.08f : 0.3f, dt);
        }
        float m_Ahead = 1f; // how much of the distance is left while the view turns past a wall

        void GoRound(float dt, bool touched, ref float room)
        {
            m_FarLeft -= dt;
            Vector3 way = RigMath.Flat(m_FarAt - Subject.Feet);
            if (touched || way.sqrMagnitude < 4f || Subject.State == MoveState.Attached) { m_FarLeft = 0f; return; }
            m_FarGo = Mathf.Min(1f, m_FarGo + dt / 0.35f);
            float off = Mathf.DeltaAngle(m_Yaw, RigMath.Yaw(way)), quick = Comfort.CalmCamera ? 45f : 140f, up = Mathf.Atan2(m_FarAt.y - Subject.Feet.y - 1.5f, way.magnitude) * Mathf.Rad2Deg;
            if (Comfort.CalmCamera && Subject.State == MoveState.Ground)
            {
                if (Subject.Steered) return; // nobody is turned round in the middle of a step
                m_FarLeft = 0f;
                if (Mathf.Abs(off) > 35f) CutTo(m_Yaw + off - Mathf.Sign(off) * 10f, Mathf.Clamp(Feel.rest - 0.6f * up, -20f, 24f));
                return;
            }
            m_TurnYaw = Mathf.Abs(off) < 12f ? 0f : Mathf.Clamp((off - Mathf.Sign(off) * 9f) * 3f, -quick, quick) * m_FarGo; // it stands beside the explorer's head, not behind it
            m_TurnPitch = Mathf.Clamp((Mathf.Clamp(Feel.rest - 0.6f * up, -20f, 24f) - m_Pitch) * 2f, -45f, 45f) * m_FarGo;
            // In the hollow of the old tree its bark filled the picture: the eye comes closer before it gets there.
            for (float on = 12f; on <= 60f; on += 12f)
                room = Mathf.Min(room, Wide(m_Pivot, RigMath.Ypr(m_Yaw + Mathf.Clamp(off, -on, on), m_Pitch + m_ArmUp, 0f) * Vector3.back, m_Distance) / m_Distance);
            room = Mathf.Max(room, 0.3f);
        }

        void ComeRound(float dt, bool touched)
        {
            if (m_BehindLeft <= 0f) return;
            float off = Mathf.DeltaAngle(m_Yaw, m_BehindYaw), go = Mathf.Clamp01((3f - m_BehindLeft) / 0.5f);
            m_BehindLeft -= dt;
            bool seat = Subject.State == MoveState.Attached, up = m_BehindSeat && !seat; // off the seat again
            m_BehindSeat |= seat;
            if (touched || up || Mathf.Abs(off) < 3f || !seat && (Comfort.CalmCamera || m_BehindLeft < 2.8f) && (Subject.Steered || Subject.State != MoveState.Ground)) { m_BehindLeft = 0f; return; }
            if (Comfort.CalmCamera) { CutTo(m_BehindYaw, m_Pitch); return; }
            m_TurnYaw = Mathf.Clamp(off * 2.2f, -115f, 115f) * go;
        }

        /// <summary>The same for those who want less camera movement: what is in the picture already stays where it is, everything else comes with one cut.</summary>
        void ShowAtOnce(float dt)
        {
            if (m_ShowGo >= 1f) return;
            m_ShowGo += dt; // whoever reaches for a thing walks up to it first
            if (m_ShowGo < 0.15f || m_PointSpeed.sqrMagnitude > 0.02f && m_ShowGo < 0.6f) return;
            m_ShowGo = 1f;
            Vector3 to = RigMath.Flat(m_ShowWish > 90f && Player.Exists ? Player.Current.Forward : m_ShowAt - Subject.Feet);
            bool near = m_WantClose;
            m_WantClose = false;
            if (to.sqrMagnitude < 0.02f || !near && m_ShowWish <= 90f && InPicture(m_ShowAt)) return;
            if (near) m_CloseLeft = m_ShowLeft;
            ChooseShow(to);
            if (m_ShowBlocked) { m_CloseLeft = 0f; return; }
            float yaw = RigMath.Yaw(to) + m_ShowWay * m_ShowSide;
            if (near && Mathf.DeltaAngle(m_Yaw, yaw) * m_ShowWay < 0f) yaw = m_Yaw; // the place ChooseShow actually tried
            CutTo(yaw, near || m_ShowAt.y - Subject.Feet.y < 1.3f ? Mathf.Max(m_Pitch, m_ShowPitch) : m_Pitch);
        }

        void Show(float dt)
        {
            // More than half way round: it sits on the explorer, and is looked at from the front.
            Vector3 to = RigMath.Flat(m_ShowWish > 90f && Player.Exists ? Player.Current.Forward : m_ShowAt - Subject.Feet);
            if (to.sqrMagnitude < 0.02f) return;
            float line = RigMath.Yaw(to);
            if (m_ShowWay == 0f || (m_Point - m_ShowFrom).sqrMagnitude > 0.35f * 0.35f || Arrived) ChooseShow(to); // whoever reaches for a thing walks up to it first
            m_ShowGo = Mathf.Min(1f, m_ShowGo + dt / 0.4f);
            float rest = Mathf.DeltaAngle(m_Yaw, line + m_ShowWay * m_ShowSide);
            if (rest * m_ShowWay > 0f) // from further round one sees it already
            {
                if (Narrows(rest)) m_ShowGo = Mathf.Min(m_ShowGo, 0.2f); // and if it goes on after all, then softly
                else m_TurnYaw += Mathf.Clamp(rest * 2.4f, -75f, 75f) * m_ShowGo;
            }
            if (m_ShowAt.y - Subject.Feet.y < 1.3f && m_Pitch < m_ShowPitch) m_TurnPitch += Mathf.Min((m_ShowPitch - m_Pitch) * 1.8f, 22f) * m_ShowGo;
        }

        /// <summary>The explorer stands still again, and not where the side was chosen.</summary>
        bool Arrived => m_PointSpeed.sqrMagnitude < 0.02f && (m_Point - m_ShowFrom).sqrMagnitude > 0.08f * 0.08f;

        /// <summary>Turning on would press the eye against a wall. What is only narrow may be passed.</summary>
        bool Narrows(float rest)
        {
            float RoomAt(float turn) => Wide(m_Pivot, RigMath.Ypr(m_Yaw + turn, m_Pitch + m_ArmUp, 0f) * Vector3.back, m_Distance);
            float near = RoomAt(Mathf.Clamp(rest, -14f, 14f)), enough = Mathf.Min(1.2f, m_Free - 0.15f);
            return near < enough && RoomAt(Mathf.Clamp(rest, -28f, 28f)) < enough;
        }
        Vector3 m_Pivot; // what the eye turned around in the last picture

        void GiveWay(float dt)
        {
            if (m_GiveLeft <= 0f)
            {
                if (m_Free > (Comfort.CalmCamera ? Mathf.Min(0.4f * m_Far, 1.5f) : Mathf.Min(0.55f * m_Far, 2.3f)) || (m_GiveWait -= dt) > 0f) return;
                m_GiveWait = 0.35f;
                float now = Mathf.Min(m_Free, m_Far), best = now + 0.8f;
                foreach (float tilt in s_Tilts)
                foreach (float turn in s_Turns)
                {
                    float pitch = tilt != 0f ? tilt : m_Pitch, worth = Mathf.Min(Freedom(m_Yaw + turn, pitch), m_Far) - Mathf.Abs(turn) * 0.012f - Mathf.Abs(pitch - m_Pitch) * 0.016f;
                    if (worth <= best) continue;
                    best = worth;
                    m_GiveYaw = m_Yaw + turn;
                    m_GivePitch = pitch;
                    m_GiveLeft = 2f;
                    m_GiveGo = 0f;
                }
                if (m_GiveLeft <= 0f) return;
                if (Comfort.CalmCamera) { if (MayCut()) CutTo(m_GiveYaw, m_GivePitch); m_GiveLeft = 0f; m_GiveWait = 2f; return; }
            }
            if (m_ShowLeft > 0f && !m_ShowBlocked) { m_ShowBlocked = true; m_TurnYaw = m_TurnPitch = 0f; } // or the two would pull to and fro
            m_GiveLeft -= dt;
            m_GiveGo = Mathf.Min(1f, m_GiveGo + dt / 0.3f);
            float yaw = Mathf.DeltaAngle(m_Yaw, m_GiveYaw), tip = m_GivePitch - m_Pitch;
            float lost = 1f + 1.2f * RigMath.Smooth(1.3f, 0.6f, m_Reach); // nobody to be seen: round quickly
            m_TurnYaw += Mathf.Clamp(yaw * 3f * lost, -120f * lost, 120f * lost) * m_GiveGo;
            m_TurnPitch += Mathf.Clamp(tip * 3f * lost, -60f * lost, 60f * lost) * m_GiveGo;
            if (Mathf.Abs(yaw) < 1.5f && Mathf.Abs(tip) < 1.5f) m_GiveLeft = 0f;
        }

        /// <summary>For tests: the room in every direction, and what is in the way.</summary>
        public string Around()
        {
            var t = new System.Text.StringBuilder(Notes);
            Vector3 pivot = Shoulder(m_Point + Vector3.up * m_High, m_High);
            t.Append($"; feet {Subject.Feet}, turning point {pivot.y - Subject.Feet.y:F2} above them, wanted {m_High:F2}\n");
            foreach (float tilt in s_Tilts)
            {
                foreach (float turn in s_Turns)
                {
                    float pitch = tilt != 0f ? tilt : m_Pitch;
                    Vector3 back = RigMath.Ypr(m_Yaw + turn, pitch, 0f) * Vector3.back;
                    m_Blocker = null;
                    Wide(pivot, back, m_Distance);
                    t.Append($"{turn:F0}/{pitch:F0}: {Freedom(m_Yaw + turn, pitch):F1} {(m_Blocker != null ? m_Blocker.name + " of " + m_Blocker.transform.root.name + (m_Blocker.transform.parent != null ? "/" + m_Blocker.transform.parent.name : "") : "")}; ");
                }
                t.Append('\n');
            }
            return t.ToString();
        }
        Collider m_Blocker;

        /// <summary>How far back the eye could go when looking this way.</summary>
        float Freedom(float yaw, float pitch)
        {
            Vector3 pivot = Shoulder(m_Point + Vector3.up * m_High, m_High);
            float arm = Mathf.Max(pitch, Slope(pivot, yaw, m_Distance, 0.6f));
            Vector3 back = RigMath.Ypr(yaw, arm, 0f) * Vector3.back;
            float room = Wide(pivot, back, m_Distance);
            Vector3 end = pivot + back * room;
            return room - 1.5f * Mathf.Max(Lowest(end) - end.y, 0f) - 0.02f * (arm - pitch);
        }

        // ---------------------------------------------------------------- moving, late in the frame
        void LateUpdate()
        {
            GameMode mode = Game.Mode;
            Pointer(mode);
            bool mine = mode == GameMode.Play || mode == GameMode.Film || mode == GameMode.Journal || mode == GameMode.Paused;
            if (!mine || m_Camera == null && !Find())
            {
                m_Mine = false;
                if (mode == GameMode.Photo && m_Camera != null) Unveil?.Invoke(Seen(m_Camera.transform.position)); // with a wall behind the lens nobody was there, and so it stayed in every picture
                return;
            }
            Transform eye = m_Camera.transform;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt <= 0f)
            {
                if (!m_WasFilm) Unveil?.Invoke(Seen(eye.position)); // whoever has just come back or is about to go does it to the end, also behind the pause page
                return;
            }

            if (!m_Mine)
            {
                m_Mine = true;
                m_Last = new CameraView { At = eye.position, Turn = eye.rotation, Fov = m_Camera.fieldOfView };
                float far = (m_Last.At - Subject.Feet).magnitude;
                if (far > (Comfort.CalmCamera ? 3f : 60f)) m_Cut = true;
                else if (!m_Cut) BlendFrom(m_Last, Mathf.Clamp(0.5f + far * 0.05f, 0.7f, 2.2f));
                m_Settle = true;
            }
            bool near = Comfort.CalmCamera && m_CloseLeft > 0f && !m_ShowBlocked;
            if (near != m_WasClose) { m_WasClose = near; m_Cut |= Comfort.CalmCamera; } // up to a small thing and back again: no ride either
            if (m_Cut) { m_Cut = false; m_Settle = true; m_BlendTime = m_Blend; }

            CameraView view = Orbit(dt, m_WasFilm && m_Film.Running);
            bool film = m_Film.Tick(dt, ref view);
            if (m_WasFilm && !film)
            {
                m_Settle = true;
                view = Orbit(dt, false);
                if (m_Film.Soft) BlendFrom(m_Last, 1.5f); else m_BlendTime = m_Blend;
            }
            m_WasFilm = film;
            if (film) m_BlendTime = m_Blend;
            if (m_BlendTime < m_Blend)
            {
                m_BlendTime += dt;
                view = CameraView.Mix(m_From, view, RigMath.Smooth01(m_BlendTime / m_Blend));
            }
            m_Last = view;
            Tremble(ref view, dt);
            eye.SetPositionAndRotation(view.At, view.Turn);
            m_Camera.fieldOfView = view.Fov;
            Unveil?.Invoke(film ? 1f : Seen(view.At));
            LeaveOut?.Invoke(film && m_Film.Without);
        }

        void BlendFrom(in CameraView from, float seconds) { m_From = from; m_Blend = seconds; m_BlendTime = 0f; }

        void Pointer(GameMode mode)
        {
            if (!Feel.ownPointer || !Application.isFocused) return;
            bool free = mode == GameMode.Title || mode == GameMode.Journal || mode == GameMode.Paused;
            CursorLockMode want = free ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != want) Cursor.lockState = want;
            if (Cursor.visible != free) Cursor.visible = free;
        }

        /// <summary>The ground moved under the player: go along at once instead of trailing behind.</summary>
        internal void Carry(Vector3 move, float yaw)
        {
            m_Point += move;
            m_Takeoff += move.y;
            m_Yaw += yaw;
        }

        void Wishes(out float distance, out float height, out float fov)
        {
            float speed = RigMath.Flat(Subject.Velocity).magnitude;
            bool glide = Subject.State == MoveState.Glide;
            if (Talks) { distance = m_TalkReady && m_TalkHand <= 4f ? m_TalkFar : 3.5f; height = TalkHigh; fov = TalkFov; return; }
            if (m_Framed)
            {
                distance = m_FrameDistance * Mathf.Clamp(m_Zoom / Feel.distance, 0.7f, 1.5f);
                height = m_FrameHeight;
                fov = m_FrameFov > 1f ? m_FrameFov : Feel.fov;
                return;
            }
            if (m_CloseLeft > 0f && m_ShowWish > 90f) { distance = 2.35f; height = 1.06f; fov = 40f; return; } // the face belongs in the picture
            if (m_CloseLeft > 0f) { distance = Mathf.Min(m_Zoom, 1.9f); height = Mathf.Clamp(m_ShowAt.y - Subject.Feet.y + 0.12f, 0.8f, 1.4f); fov = 40f; return; }
            if (Home.Now != null) { distance = Mathf.Min(m_Zoom, 3.1f); height = 1.28f; fov = 60f; return; } // between four walls: nearer, wider, and below the beams
            float sprint = Subject.State == MoveState.Ground || Subject.State == MoveState.Air ? RigMath.Smooth(5.7f, 7.6f, speed) : 0f;
            distance = glide ? Mathf.Max(m_Zoom, 4f) * 1.38f : m_Zoom * (1f + 0.05f * sprint);
            height = glide ? Feel.height + 0.15f : Subject.State == MoveState.Swim ? Feel.height - 0.1f : Feel.height;
            fov = Feel.fov + Feel.sprintFov * sprint;
            if (glide) fov += Feel.glideFov * (0.4f + 0.6f * RigMath.Smooth(8f, 15f, speed));
            else if (Subject.State == MoveState.Air && !Comfort.CalmCamera) fov += 6f * RigMath.Smooth(9f, 22f, -Subject.Velocity.y);
        }

        /// <summary>The player's own view. blind: a film hides it anyway, so save the work of looking for walls.</summary>
        CameraView Orbit(float dt, bool blind)
        {
            if (m_Zoom <= 0f) m_Zoom = Feel.distance;
            if ((Subject.Feet - m_Point).sqrMagnitude > 144f) m_Settle = true;
            Wishes(out float distance, out float height, out float fov);
            // carried by the whale and content to watch: step back until the whole animal is in the picture
            bool ride = SkyWhale.Ridden && m_Idle > 3f && !Comfort.CalmCamera;
            m_Ride = RigMath.To(m_Ride, ride ? 1f : 0f, ride ? 1.5f : 0.22f, dt);
            distance = Mathf.Lerp(distance, 15f + 31f * Mathf.Abs(RideSide), m_Ride);
            height += 2.5f * m_Ride;
            bool settle = m_Settle;
            if (settle)
            {
                m_Point = Subject.Feet;
                m_PointSpeed = Vector3.zero;
                m_Takeoff = m_Point.y;
                m_StepHurts = false;
                m_Fringe = 0f;
                m_Side = m_Tight = m_Roll = m_Sway = m_Blocked = m_Swing = m_SwingV = m_SwingTo = m_Tilt = m_TiltV = m_TiltTo = 0f;
                m_Lean = Talks ? 1f : 0f;
                m_Close = m_CloseLeft > 0f ? 1f : 0f;
                m_Distance = distance;
                m_High = height;
                m_Fov = fov;
            }
            Track(dt);
            m_Distance = RigMath.To(m_Distance, distance, 0.17f, dt);
            m_High = RigMath.To(m_High, height, 0.2f, dt);
            m_Fov = RigMath.To(m_Fov, fov, 0.2f, dt);
            m_Roll = RigMath.To(m_Roll, Subject.State == MoveState.Glide && !Comfort.CalmCamera ? -Subject.Bank * 0.13f : 0f, 0.16f, dt);
            m_Sway = RigMath.To(m_Sway, m_Idle > 6f && !Comfort.CalmCamera ? 1f : 0f, m_Idle > 6f ? 1.8f : 0.2f, dt); // left alone, the picture breathes

            float now = Time.time;
            float yaw = m_Yaw + 1.7f * m_Sway * RigMath.Drift(now * 0.23f, 2f), hand = m_Pitch + 0.9f * m_Sway * RigMath.Drift(now * 0.31f, 5f);
            m_Lean = RigMath.To(m_Lean, Talks ? 1f : 0f, 0.24f, dt); // the view turns around the middle of two who talk
            m_Tight = RigMath.To(m_Tight, blind || m_StepHurts ? 0f : RigMath.Smooth(1.9f, 0.9f, m_Free), 0.16f, dt); // squeezed in: look over the shoulder
            float high = m_High + 0.40f * RigMath.Smooth(0f, -45f, m_Pitch) + 0.14f * m_Tight, far = m_Distance * m_Ahead * (1f + 0.02f * m_Sway * RigMath.Drift(now * 0.19f, 9f));
            m_Close = RigMath.To(m_Close, m_CloseLeft > 0f && !blind ? 1f : 0f, 0.3f, dt);
            Vector3 centre = m_Point + Vector3.up * high + HalfWay * m_Lean;
            Vector3 shift = m_CloseLeft > 0f && !blind ? Nearer(centre, yaw + m_Swing, hand + m_ArmUp, high, far) : Vector3.zero;
            m_Shift = settle ? shift : Vector3.Lerp(m_Shift, shift, RigMath.Ease(dt, 0.25f));
            centre += m_Shift;
            if (!blind)
            {
                float was = m_Yaw;
                if (Bend(centre, hand, far, settle, dt)) { settle = true; m_BlendTime = m_Blend; }
                yaw += m_Yaw - was;
                m_ArmUp = LiftArm(centre, yaw + m_Swing, hand, far, settle, dt) + m_Tilt;
            }
            yaw += m_Swing;
            float arm = Mathf.Min(hand + m_ArmUp, Mathf.Max(hand, 66f));
            if (hand < 0f && arm > hand) far *= Mathf.Min(Mathf.Cos(hand * Mathf.Deg2Rad) / Mathf.Cos(arm * Mathf.Deg2Rad), 1f); // looking up from low over the ground, the eye comes nearer
            Vector3 back = RigMath.Ypr(yaw, arm, 0f) * Vector3.back, right = RigMath.Y(yaw) * Vector3.right;
            // a little more room on the side the player moves to
            m_Side = RigMath.To(m_Side, (Subject.Swinging ? 0f : Mathf.Clamp(Vector3.Dot(Subject.Velocity, right) * 0.10f, -0.7f, 0.7f)) + (m_Framed ? m_FrameSide : 0f), 0.35f, dt);
            Vector3 pivot = centre + right * (m_Side + 0.30f * m_Tight);
            if (!blind)
            {
                Vector3 free = pivot;
                m_Pivot = pivot = Shoulder(pivot, high);
                Yield(pivot - free, settle || m_Unseen, dt);
                float hard = Room(pivot, back, far, 0.15f), soft = Airy(hard, Room(pivot, back, far, 0.32f)); // as in Wide
                bool passes = false;
                if (soft < far - 0.1f)
                {
                    float open = Passes(pivot, pivot + back * far) ? far : Fringe(pivot, back, far, soft, dt);
                    if (passes = open > soft) hard = soft = open;
                }
                else m_Fringe = 0f; // nothing in the way: the next wall begins anew
                // Whether it is really tight is judged without the step to the shoulder, or that step could keep itself up.
                m_Free = m_Tight < 0.02f || passes ? soft : Wide(Shoulder(free - right * (0.30f * m_Tight) - Vector3.up * (0.14f * m_Tight), high - 0.14f * m_Tight), back, far);
                m_StepHurts = !passes && m_Free < 1.9f && Wide(Shoulder(free + (1f - m_Tight) * (0.30f * right + 0.14f * Vector3.up), high + 0.14f * (1f - m_Tight)), back, far) < m_Free + (m_StepHurts ? 0.05f : -0.05f);
                m_Far = far;
                if (settle) m_Reach = soft;
                else if (soft < m_Reach) { m_Reach = RigMath.To(m_Reach, soft, 0.03f, dt); m_Blocked = 0.15f; }
                else if ((m_Blocked -= dt) <= 0f) m_Reach = RigMath.To(m_Reach, soft, 0.28f, dt);
                m_Reach = Mathf.Max(Mathf.Min(m_Reach, hard), 0.2f);
                m_Settle = false;
            }
            m_Unseen = blind;
            Vector3 at = pivot + back * m_Reach;
            float late = blind ? 0f : m_PullMelt.magnitude;
            if (late > 0.002f) at += m_PullMelt * (Room(at, m_PullMelt * (1f / late), late, 0.12f) / late); // softly, but never up into what hangs there
            at.y = Mathf.Max(at.y, Lowest(at));
            float down = LookDown(at, hand, settle, dt);
            if (m_Close > 0.001f) Lean(at, ref yaw, ref down);
            return new CameraView { At = at, Turn = RigMath.Ypr(yaw, down, 0f) * RigMath.Z(m_Roll), Fov = m_Fov };
        }

        /// <summary>The view turns around a point between the explorer and the small thing. Where that would leave the eye no room, or bring it
        /// too close to the explorer, it goes on turning around the explorer.</summary>
        Vector3 Nearer(Vector3 centre, float yaw, float pitch, float high, float far)
        {
            Vector3 shift = Vector3.ClampMagnitude(RigMath.Flat(m_ShowAt - m_Point) * 0.6f, 0.6f), back = RigMath.Ypr(yaw, pitch, 0f) * Vector3.back;
            float Away(Vector3 by)
            {
                Vector3 around = Shoulder(centre + by, high);
                return RigMath.Flat(around + back * Wide(around, back, far) - Subject.Feet).magnitude;
            }
            float near = Away(shift);
            return near < 1.1f && Away(Vector3.zero) > near + 0.3f ? Vector3.zero : shift;
        }
        Vector3 m_Shift;

        /// <summary>The small thing itself comes nearer to the middle of the picture, also when furniture behind the player has pushed the eye in.</summary>
        void Lean(Vector3 at, ref float yaw, ref float down)
        {
            Vector3 to = m_ShowAt - at;
            float flat = RigMath.Flat(to).magnitude, go = 0.6f * m_Close * RigMath.Smooth(0.15f, 0.5f, flat);
            if (go <= 0f) return;
            yaw += Mathf.Clamp(Mathf.DeltaAngle(yaw, RigMath.Yaw(to)), -40f, 40f) * go;
            down = Mathf.Lerp(down, Mathf.Clamp(-Mathf.Atan2(to.y, flat) * Mathf.Rad2Deg, -35f, 50f), go);
        }

        /// <summary>The point the eye turns around, pulled down to the player when something hangs above them.</summary>
        Vector3 Shoulder(Vector3 pivot, float high)
        {
            Vector3 body = Subject.Feet + Vector3.up * Mathf.Min(1.15f, high), way = pivot - body;
            float length = way.magnitude;
            return length > 0.05f ? body + way * (Room(body, way * (1f / length), length, 0.18f) / length) : pivot;
        }

        /// <summary>A branch or a lintel pulls that point down from one frame to the next. The eye comes after it softly.</summary>
        void Yield(Vector3 pulled, bool settle, float dt)
        {
            Vector3 jump = pulled - m_Pulled;
            m_Pulled = pulled;
            if (settle) { m_PullMelt = m_PullMeltV = Vector3.zero; return; }
            float size = jump.magnitude, most = 1.5f * dt;
            if (size > most) m_PullMelt -= jump * (1f - most / size);
            RigMath.Fade(ref m_PullMelt, ref m_PullMeltV, 0.06f, dt);
        }

        void Track(float dt)
        {
            m_Seat = Subject.State == MoveState.Attached ? Mount.Under : null;
            Vector3 feet = Subject.Feet;
            MoveState state = Subject.State;
            // A jump does not shake the picture: the view waits for the landing, unless the way goes far up or down.
            if (state != MoveState.Air || feet.y < m_Takeoff) m_Takeoff = feet.y;
            // Close behind somebody there is no room for that: they would leave the picture.
            float y = feet.y - Mathf.Min((feet.y - m_Takeoff) * 0.6f, 0.75f) * RigMath.Smooth(1.2f, 3.6f, m_Reach);
            if (Subject.Towed && WaterSurface.TryGet(feet, out float sea, out _)) y = sea - 1.1f + 0.74f * Mathf.Max(y - sea + 1.1f, 0f); // the view leaps a little lower, and it does not dive
            float across = Subject.Swinging ? 0.32f : 0.06f;
            float tall = Subject.Swinging ? 0.32f : Subject.Towed ? 0.18f : state == MoveState.Swim ? 0.20f : state == MoveState.Glide ? 0.07f : state == MoveState.Air ? 0.11f : 0.085f;
            float shot = state == MoveState.Air ? RigMath.Smooth(7f, 16f, Mathf.Abs(Subject.Velocity.y)) : 0f; // thrown up by a toadstool, or in a long fall
            tall = Mathf.Lerp(tall, 0.035f, shot);
            m_Tall = tall > m_Tall ? RigMath.To(m_Tall, tall, 0.05f, dt) : RigMath.To(m_Tall, tall, Mathf.Lerp(0.25f, 0.04f, shot), dt);
            RigMath.Follow(ref m_Point.x, ref m_PointSpeed.x, feet.x, across, dt);
            RigMath.Follow(ref m_Point.z, ref m_PointSpeed.z, feet.z, across, dt);
            RigMath.Follow(ref m_Point.y, ref m_PointSpeed.y, y, m_Tall, dt);
            float late = y - m_Point.y, most = 0.32f * Mathf.Max(m_Reach, 0.7f);
            if (state != MoveState.Attached && Mathf.Abs(late) > most) m_Point.y = y - Mathf.Sign(late) * most;
        }

        // ---------------------------------------------------------------- walls
        /// <summary>The room for the eye with some air around it. A ball that already touches something at the start does not feel it (close under
        /// a roof, say), so a smaller one goes along.</summary>
        float Wide(Vector3 from, Vector3 dir, float far) => Airy(Room(from, dir, far, 0.15f), Room(from, dir, far, 0.32f));

        /// <summary>The thick ball leaves air around the eye. But right beside a wall it does not get anywhere, although there is room for the eye itself.</summary>
        static float Airy(float thin, float thick) => Mathf.Min(Mathf.Max(thick, thin * 0.7f), thin);

        /// <summary>How far a ball gets before something solid stops it.</summary>
        float Room(Vector3 from, Vector3 dir, float far, float radius)
        {
            int n = Physics.SphereCastNonAlloc(from, radius, dir, m_Hits, far, Solid, QueryTriggerInteraction.Ignore);
            float best = far;
            for (int i = 0; i < n; i++)
            {
                float d = m_Hits[i].distance;
                if (d <= 0f || d >= best) continue;
                Collider c = m_Hits[i].collider;
                if (PlayerBody.Loose(c) || m_Rails.Contains(c) || Veil.Yields(c)) continue;
                if (m_Seat != null && c.transform.IsChildOf(m_Seat)) continue; // the frame of a swing or the mast of a boat only passes by
                // Trunks, posts and people pass by in front of the lens without pushing it, unless it would end up inside of them.
                Bounds b = c.bounds;
                if ((b.size.x < 1.1f && b.size.z < 1.1f || Veil.Passes(c)) && !Door.Leaf(c))
                {
                    b.Expand(0.35f);
                    if (!b.Contains(from + dir * far)) continue;
                }
                best = d;
                m_Blocker = c;
            }
            return best;
        }

        static float Lowest(Vector3 p)
        {
            if (!Island.Ready) return -10000f;
            float low = Island.Height(p.x, p.z) + 0.28f;
            return WaterSurface.TryGet(p, out float water, out _) ? Mathf.Max(low, water + 0.25f) : low;
        }

        /// <summary>0 when the lens is inside the player, 1 at a polite distance.</summary>
        float Seen(Vector3 eye)
        {
            Vector3 d = eye - Subject.Feet;
            d.y -= Mathf.Clamp(d.y, 0.45f, 1.35f);
            return RigMath.Polite(d.magnitude);
        }

        void Tremble(ref CameraView view, float dt)
        {
            float power = 0f;
            for (int i = 0; i < m_Quakes.Length; i++)
            {
                m_Quakes[i].Left -= dt;
                power = Mathf.Max(power, m_Quakes[i].Power);
            }
            if (power < 1e-4f) return;
            float t = Time.time * 17f, a = power * 9f, m = power * 0.16f;
            view.At += view.Turn * new Vector3(Noise(t, 1f) * m, Noise(t, 2f) * m, 0f);
            view.Turn *= RigMath.Ypr(Noise(t, 3f) * a, Noise(t, 4f) * a, Noise(t, 5f) * a * 0.7f);
        }

        static float Noise(float t, float row) => Mathf.PerlinNoise(t, row * 13.7f) - 0.5f;
    }
}
