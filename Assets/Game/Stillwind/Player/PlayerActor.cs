using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The player. Put this one component on an empty object: it brings the body, the movement, the scarf, the glider and
    /// the camera, and answers for all of them as Player.Current and Cam.Rig.</summary>
    [DefaultExecutionOrder(-50), DisallowMultipleComponent, AddComponentMenu("Stillwind/Player Actor")]
    public sealed class PlayerActor : MonoBehaviour, IPlayer
    {
        public PlayerFeel feel = new PlayerFeel();
        public CameraFeel view = new CameraFeel();

        Transform m_Root;
        PlayerMotor m_Motor;
        PlayerPresenter m_Show;
        PlayerHands m_Hands;
        Footsteps m_Steps;
        CameraRig m_Camera;
        int m_Character = -1, m_Rescues;
        bool m_JumpWas = true, m_SprintWas, m_ByRight, m_Latched, m_Pushed, m_Glided, m_Rose;
        float m_SprintTime, m_Noise, m_Rescue, m_RescueAge = 100f, m_HomeAge = 100f;
        bool m_Homeward;

        // ---------------------------------------------------------------- IPlayer
        public Transform Root => m_Root;
        public Transform Head => m_Show.Head;
        internal float Drawn => m_Show.Drawn;
        public Transform HandR => m_Show.HandR;
        public Transform HandL => m_Show.HandL;
        public Vector3 Position => m_Motor.Position;
        public Vector3 Velocity => m_Motor.WorldVelocity;
        public Vector3 Forward => RigMath.Heading(m_Motor.Yaw);
        public MoveState State => m_Motor.State;
        public float Noise => m_Noise;
        public Vector3 MoveInput { get; private set; }
        public bool Hurries { get; private set; }
        public Vector2 RawInput { get; private set; }
        public bool InteractHeld => Game.Playing && !m_Stale && GameInput.InteractHeld;
        bool m_Stale; // the key that closed a menu is still down
        public bool JumpPressed { get; private set; }

        public void Teleport(Vector3 feet, float yaw)
        {
            WalksOn = false;
            m_Hands.Interrupt();
            m_Show.Release();
            m_Motor.Teleport(feet, yaw);
            m_Root.SetPositionAndRotation(m_Motor.Position, RigMath.Y(m_Motor.Yaw));
            m_Show.Jumped();
        }

        public void Launch(Vector3 velocity)
        {
            m_Hands.StandUp();
            m_Show.Release();
            m_Motor.Launch(velocity);
        }

        public void Reach(Vector3 point, Action onTouch = null) => m_Hands.Reach(point, onTouch);
        public void Stroke(Func<Vector3> where, float seconds) => m_Hands.Stroke(where, seconds);
        public void Brush(Vector3 tip, Color paint) => m_Hands.Brush(tip, paint);

        public void Attach(PlayerPose pose, Transform anchor, Transform handR = null, Transform handL = null)
        {
            if (anchor == null) return;
            WalksOn = false;
            m_Pose = pose;
            m_Hands.Interrupt();
            m_Motor.Grab();
            m_Show.Take(pose, anchor, handR, handL);
        }

        public void Detach(Vector3 exitVelocity = default)
        {
            if (m_Motor.State != MoveState.Attached) return;
            WalksOn = false; // who has let go of the big wheel has arrived
            m_Show.CatchUp();
            m_Show.Release();
            m_Motor.LetGo(exitVelocity);
        }

        public void Hold(Transform item) => m_Hands.Hold(item);
        public Transform Held => m_Hands.Held;
        public bool HandBusy => m_Hands.AtWork;
        public void Throw(Action<Vector3, Vector3> release) => m_Hands.Throw(release);
        public void LookAt(Vector3 point, float seconds) => m_Hands.LookAt(point, seconds);
        public void KeepAway(Vector3 from, float distance) => m_Hands.KeepAway(from, distance);
        public void Emote(string name) => m_Hands.Emote(name);

        // ---------------------------------------------------------------- setting up
        void Awake()
        {
            m_Root = transform;
            m_Root.localScale = Vector3.one;
            var body = new PlayerBody(m_Root);
            m_Motor = new PlayerMotor(body, feel) { Position = m_Root.position, Yaw = m_Root.eulerAngles.y };
            m_Camera = new GameObject("Camera Rig").AddComponent<CameraRig>();
            m_Camera.gameObject.AddComponent<Veil>();
            m_Camera.Feel = view;
            m_Show = gameObject.AddComponent<PlayerPresenter>();
            m_Show.Begin(this, m_Motor, m_Camera);
            m_Hands = new PlayerHands(m_Motor, m_Show.HandR);
            m_Steps = new Footsteps(m_Motor, m_Root);
            var life = new PlayerLife(m_Motor, m_Hands, feel);
            m_Hands.Life = life;
            m_Show.Meet(m_Hands, life, m_Steps);
            m_Motor.Jumped += m_Steps.Jump;
            m_Motor.Vaulted += m_Steps.Jump;
            m_Motor.Landed += OnLanded;
            m_Motor.Skidded += m_Steps.Skid;
            m_Motor.Bumped += OnBumped;
            m_Motor.EnteredWater += OnWater;
            m_Motor.LeftWater += m_Steps.Leave;
            m_Motor.GliderOpened += m_Steps.Open;
            m_Motor.GliderClosed += m_Steps.Close;
            Dress(Progress.Now.character);
            Progress.Reset += OnReset;
            Player.Current = this;
            Cam.Rig = m_Camera;
        }

        void Start()
        {
            Progress.State s = Progress.Now;
            if (s.hasPosition) Teleport(s.position, s.yaw);
            else if (Island.Ready && Island.HasPlace("arrival")) Teleport(Landing(Island.Place("arrival")), 0f);
            else Teleport(m_Root.position, m_Root.eulerAngles.y);
            m_Camera.Snap();
        }

        /// <summary>The first dry boards or sand from a point on, toward the village.</summary>
        static Vector3 Landing(Vector3 p)
        {
            for (int i = 0; i < 24; i++)
            {
                Vector3 at = p + Vector3.forward * i;
                float ground = Island.Height(at.x, at.z);
                bool deck = Physics.Raycast(new Vector3(at.x, Mathf.Max(ground, 0f) + 6f, at.z), Vector3.down, out RaycastHit h, 20f, 1, QueryTriggerInteraction.Ignore) && h.normal.y > 0.8f;
                at.y = deck ? h.point.y : ground;
                if (WaterSurface.Depth(at) < -0.1f) return at + (deck ? Vector3.forward * 0.6f : Vector3.zero);
            }
            return p;
        }

        void OnDestroy()
        {
            Progress.Reset -= OnReset;
            if (ReferenceEquals(Player.Current, this)) Player.Current = null;
            if (m_Camera != null)
            {
                if (ReferenceEquals(Cam.Rig, m_Camera)) Cam.Rig = null;
                Destroy(m_Camera.gameObject);
            }
        }

        /// <summary>0 explorer_f, 1 explorer_m. Also remembered for the save file.</summary>
        public void SetCharacter(int character)
        {
            Progress.Now.character = character;
            if (character != m_Character) Dress(character);
        }

        void Dress(int character)
        {
            m_Character = character;
            m_Show.Dress(character);
        }

        void OnReset()
        {
            m_Glided = m_Rose = false;
            Dress(Progress.Now.character);
        }

        // ---------------------------------------------------------------- every frame
        /// <summary>In the air while the world waits for a photograph, a film or a menu.</summary>
        internal bool Frozen => m_Motor.State == MoveState.Glide ? !Game.Playing
            : m_Motor.State == MoveState.Air && (Game.Mode == GameMode.Photo || Game.Mode == GameMode.Journal || Game.Mode == GameMode.Paused);

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (Progress.Now.character != m_Character) Dress(Progress.Now.character);
            bool playing = Game.Playing;
            m_Camera.Look(dt, playing);
            Wish wish = Read(dt, playing);
            bool steered = MoveInput.sqrMagnitude > 0.01f;
            m_Hands.Tick(Mathf.Min(dt, 0.1f), steered);
            if (!Frozen) m_Motor.Tick(dt, wish);
            m_Root.SetPositionAndRotation(m_Motor.Position, RigMath.Y(m_Motor.Yaw));
            Listen(dt);
            Remember();
            ComeHome(dt);
            Rescue(dt);
        }

        /// <summary>They walk on although nobody holds a key.</summary>
        internal bool WalksOn { get; private set; }
        PlayerPose m_Pose; // while something holds them

        Wish Read(float dt, bool playing)
        {
            Vector2 stick = playing ? Vector2.ClampMagnitude(GameInput.MoveValue, 1f) : Vector2.zero;
            // Not everybody can keep a key down all the way to the mountain. A tap goes on by itself, where the view looks, until they steer or reach for something.
            // A cart, the big wheel, a ball of snow and a boat go on in the same way. The wing flies by itself anyway, and after it they walk on.
            bool pushed = stick.sqrMagnitude > 0.04f, free = m_Motor.State != MoveState.Attached || m_Pose == PlayerPose.Push || m_Pose == PlayerPose.Row;
            if (playing && GameInput.WalkOnDown && free && (WalksOn || m_Motor.State != MoveState.Glide)) { WalksOn = !WalksOn; m_Pushed = pushed; } // the key that was down already may come up
            else if (!playing || pushed && !m_Pushed || !free || GameInput.InteractDown) WalksOn = false;
            m_Pushed &= pushed;
            if (WalksOn && !pushed && m_Motor.State != MoveState.Glide) stick = Vector2.up;
            RawInput = stick;
            MoveInput = RigMath.Y(m_Camera.Yaw) * new Vector3(stick.x, 0f, stick.y);

            // a button that was down before the game went on does not count
            m_Stale = !playing || m_Stale && GameInput.InteractHeld;
            bool jump = GameInput.JumpDown || GameInput.JumpHeld;
            JumpPressed = playing && jump && !m_JumpWas;
            m_JumpWas = jump || !playing;

            bool sprint = playing && GameInput.SprintHeld;
            if (sprint && !m_SprintWas) m_ByRight = GameInput.SprintRight;
            if (GameInput.Gamepad || WalksOn || m_ByRight)
            {
                // a click of the stick, or a tap on the right Shift, keeps sprinting until the stick is let go, holding the trigger sprints for as long as it is held
                if (sprint && !m_SprintWas) { m_Latched = !m_Latched; m_SprintTime = 0f; }
                if (sprint) m_SprintTime += dt;
                else if (m_SprintWas && m_SprintTime > 0.3f) m_Latched = false;
                if (stick.sqrMagnitude < 0.2f) m_Latched = false;
            }
            else m_Latched = false;
            m_SprintWas = sprint;
            Hurries = sprint || m_Latched;

            if (playing && m_Motor.State != MoveState.Attached && GameInput.EmoteDown) m_Hands.NextEmote();
            return new Wish
            {
                Move = MoveInput, Stick = stick, View = m_Camera.Yaw,
                Sprint = Hurries, Stroll = GameInput.Walk != null && GameInput.Walk.IsPressed(),
                Jump = JumpPressed, JumpHeld = playing && jump
            };
        }

        /// <summary>What an animal with good ears makes of all this.</summary>
        void Listen(float dt)
        {
            float speed = RigMath.Flat(m_Motor.Velocity).magnitude, loud = m_Motor.State switch
            {
                MoveState.Ground => m_Motor.Sliding ? 0.7f : speed < feel.walk ? 0.25f * speed / feel.walk : speed < feel.run ? Mathf.Lerp(0.25f, 0.6f, (speed - feel.walk) / (feel.run - feel.walk)) : Mathf.Lerp(0.6f, 1f, (speed - feel.run) / (feel.sprint - feel.run)),
                MoveState.Glide => 0.35f,
                MoveState.Swim => Mathf.Lerp(0.08f, 0.6f, speed / feel.crawl),
                MoveState.Air => 0.2f,
                _ => Mathf.Min(speed * 0.08f, 0.35f)
            };
            m_Noise = Mathf.Clamp01(RigMath.To(m_Noise, loud, loud > m_Noise ? 0.06f : 0.25f, dt));
        }

        void OnLanded(float speed)
        {
            m_Steps.Land(speed);
            m_Noise = Mathf.Max(m_Noise, Mathf.Clamp01(speed / 13f));
        }

        void OnBumped(float speed) { m_Steps.Bump(m_Motor.Body.HitPoint); m_Noise = 1f; }
        void OnWater(float speed) { m_Steps.Enter(speed); m_Noise = Mathf.Max(m_Noise, Mathf.Clamp01(speed / 9f)); }

        void Remember()
        {
            if (m_Motor.State != MoveState.Glide || !Game.Playing) return;
            if (!m_Glided && m_Motor.GlideTime > 1.2f) { m_Glided = true; Progress.Discover("glide"); }
            if (!m_Rose && m_Motor.Lifted > 8f) { m_Rose = true; Progress.Discover("updraft"); }
        }

        /// <summary>Fallen out of the world, or stuck: close the eyes for a moment and wake up on the last safe spot.</summary>
        void Rescue(float dt)
        {
            m_RescueAge += dt;
            if (m_Rescue <= 0f && (!m_Motor.Lost || !Game.Playing)) return; // not while a page or the camera is open
            IHud hud = Hud.Screen;
            if (m_Rescue <= 0f)
            {
                m_Rescue = hud != null ? 0.4f : 0.01f;
                hud?.Fade(1f, 0.35f);
            }
            m_Rescue -= dt;
            if (m_Rescue > 0f) return;
            m_Rescue = 0f;
            m_Rescues = m_RescueAge < 12f ? m_Rescues + 1 : 0;
            m_RescueAge = 0f;
            // a safe spot that keeps failing is not one
            bool home = m_Rescues > 1 && Island.Ready && Island.HasPlace("arrival");
            Teleport(home ? Landing(Island.Place("arrival")) : m_Motor.SafeSpot, home ? 0f : m_Motor.SafeYaw);
            m_Camera.Snap();
            hud?.Fade(0f, 0.6f);
            hud?.Caption("You were stuck. The wind carried you back.", 4f);
        }

        /// <summary>Nobody is held back by a wall out there. Something turns them round, the view as well, and it says so.</summary>
        void ComeHome(float dt)
        {
            m_HomeAge += dt;
            bool glide = m_Motor.State == MoveState.Glide, past = PlayerMotor.Homeward(m_Motor.Position).sqrMagnitude > 0.0025f;
            if (!past) m_Homeward = false;
            if (!past || !Game.Playing || !glide && m_Motor.State != MoveState.Swim) return;
            if (!m_Homeward) { m_Homeward = true; m_Camera.Toward(Vector3.up * 40f, 4f); } // the middle of the island
            if (m_HomeAge < 45f) return;
            m_HomeAge = 0f;
            Hud.Screen?.Caption(glide ? "The wind turns you round. Home is that way." : "The current carries you home.", 3.5f);
        }
    }
}
