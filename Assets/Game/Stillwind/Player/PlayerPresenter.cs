using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Everything you see of the player. Late in the frame, when benches, boats and whales have moved, it puts the body where
    /// the motor or the anchor says, lets the rig pose it, and hangs scarf, wing and hands on it. Lives next to PlayerActor.</summary>
    [DefaultExecutionOrder(30), DisallowMultipleComponent, AddComponentMenu("")]
    sealed class PlayerPresenter : MonoBehaviour
    {

        PlayerActor m_Actor;
        PlayerMotor m_Motor;
        PlayerHands m_Hands;
        PlayerLife m_Life;
        PackLamp m_Lamp;
        Footsteps m_Steps;
        CameraRig m_Camera;

        Transform m_Root, m_Model;
        HumanRig m_Rig;
        ScarfCloth m_Scarf;
        GliderView m_Wing;
        BodyFade m_Fade;

        Vector3 m_WingAt, m_Was;
        float m_WingLead, m_BankWas;

        // what holds the player
        Transform m_Anchor;
        PlayerPose m_Pose;
        Transform m_HeldOn;     // the boat or whale the anchor is part of
        Vector3 m_HeldFrom;     // in its axes, or in the world when the anchor stands alone
        float m_HeldTime;
        float m_Melt;
        // what they stand on meanwhile
        Transform m_Deck;
        Vector3 m_DeckPoint, m_DeckWas, m_DeckSpeed;
        Quaternion m_DeckTurn;

        public Transform Head { get; private set; }
        public Transform HandR { get; private set; }
        PaintBrush m_Brush;
        public Transform HandL { get; private set; }
        public HumanRig Rig => m_Rig;

        public void Begin(PlayerActor actor, PlayerMotor motor, CameraRig camera)
        {
            m_Actor = actor;
            m_Motor = motor;
            m_Camera = camera;
            m_Root = actor.transform;
            Head = Socket("Head", new Vector3(0f, 1.30f, 0f));
            HandR = Socket("HandR", new Vector3(0.3f, 0.75f, 0f));
            HandL = Socket("HandL", new Vector3(-0.3f, 0.75f, 0f));
        }

        public void Meet(PlayerHands hands, PlayerLife life, Footsteps steps)
        {
            m_Hands = hands;
            m_Life = life;
            m_Steps = steps;
            m_Motor.Landed += OnLanded;
            m_Motor.GliderOpened += OnOpened;
            m_Motor.GliderClosed += OnClosed;
            m_Motor.Bumped += OnBumped;
            m_Camera.Unveil = Show;
            m_Camera.LeaveOut = Vanish;
        }

        Transform Socket(string name, Vector3 at)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(m_Root, false);
            t.localPosition = at;
            return t;
        }

        // ---------------------------------------------------------------- who it is
        /// <summary>Builds the chosen explorer: 0 explorer_f, 1 explorer_m. Also replaces the one before.</summary>
        public void Dress(int character)
        {
            Undress();
            bool second = character == 1;
            GameObject prefab = Bank.Model(second ? "explorer_m" : "explorer_f");
            if (prefab == null) prefab = Bank.Model(second ? "explorer_f" : "explorer_m");
            m_Model = new GameObject("Explorer").transform;
            m_Model.SetParent(m_Root, false);
            GameObject body = prefab != null ? Instantiate(prefab, m_Model, false) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            if (prefab != null) body.name = prefab.name;
            else
            {
                body.name = "Nobody yet"; // the game can be walked through before the explorer has been drawn
                body.transform.SetParent(m_Model, false);
                body.transform.localPosition = Vector3.up * 0.775f;
                body.transform.localScale = new Vector3(0.45f, 0.775f, 0.45f);
            }
            foreach (Collider c in body.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }

            m_Rig = new HumanRig { Seed = second ? 4.1f : 1.7f, Style = second ? HumanStyle.Normal : HumanStyle.Light, Ground = FindGround, Smile = 0.3f };
            if (m_Rig.Bind(m_Model))
            {
                m_Rig.Footfall += OnStep;
                m_Rig.Stroke += OnStroke;
                Material main = ScarfCloth.Colour(second), stripe = Bank.Material("cloth_cream");
                m_Scarf = new ScarfCloth(m_Root, m_Rig, main != null ? main : Plain(second), stripe, second);
            }
            m_Wing = new GliderView(m_Root);
            m_Lamp = m_Rig.Bound ? new PackLamp(m_Model, m_Rig) : null;
            m_Fade = new BodyFade(System.Array.FindAll(m_Root.GetComponentsInChildren<Renderer>(true), r => !r.transform.IsChildOf(HandR) && !r.transform.IsChildOf(HandL))); // not what the hands carry
            m_Hands.Use(m_Rig);
            m_Life.Use(m_Rig);
            if (m_Motor.State == MoveState.Glide) OnOpened();
            if (m_Anchor != null) Grip(null, null);
            Jumped();
        }

        void Undress()
        {
            m_With?.Show(1f);
            m_With?.Forget();
            m_With = null;
            m_Fade?.Show(1f);
            m_Fade?.Forget();
            m_Fade = null;
            m_Scarf?.Destroy();
            m_Scarf = null;
            m_Lamp?.Forget();
            m_Lamp = null;
            m_Wing?.Destroy();
            m_Wing = null;
            if (m_Model == null) return;
            m_Model.gameObject.SetActive(false);
            Destroy(m_Model.gameObject);
            m_Model = null;
        }

        static Material Plain(bool second)
        {
            Shader s = Bank.Shader("Stillwind/Prop");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) return null;
            var m = new Material(s) { name = "Scarf" };
            Color c = second ? new Color(0.86f, 0.60f, 0.16f) : new Color(0.24f, 0.60f, 0.58f);
            if (m.HasProperty("_Tint")) m.SetColor("_Tint", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            return m;
        }

        // ---------------------------------------------------------------- being held
        public void Take(PlayerPose pose, Transform anchor, Transform handR, Transform handL)
        {
            m_Anchor = anchor;
            m_Pose = pose;
            m_HeldOn = anchor.parent;
            m_HeldFrom = m_HeldOn != null ? m_HeldOn.InverseTransformPoint(m_Motor.Position) : m_Motor.Position;
            bool there = m_HeldOn == null && (anchor.position + anchor.rotation * FeetOf(pose) - m_Motor.Position).sqrMagnitude < 1e-3f;
            m_HeldTime = there ? 1f : 0f;
            m_Deck = null;
            m_DeckSpeed = Vector3.zero;
            m_Melt = 0.09f;
            Grip(handR, handL);
        }

        /// <summary>To where the anchor is at this moment, for somebody who lets go in the middle of a frame.</summary>
        public void CatchUp() { if (m_Anchor != null) FollowAnchor(0f); }

        public void Release()
        {
            if (m_Anchor is null) return;
            m_Anchor = null;
            m_Melt = 0.09f;
            Grip(null, null);
        }

        void Grip(Transform right, Transform left)
        {
            m_Rig.Grip(HumanRig.Right, right);
            m_Rig.Grip(HumanRig.Left, left);
        }

        /// <summary>From the point the body rests on to the feet, in the anchor's frame.</summary>
        static Vector3 FeetOf(PlayerPose pose) => pose switch
        {
            PlayerPose.SitBench => new Vector3(0f, -0.46f, 0.12f),
            PlayerPose.Swing => new Vector3(0f, -0.46f, 0.12f),
            PlayerPose.Ride => new Vector3(0f, -0.46f, 0f),
            PlayerPose.Row => new Vector3(0f, -0.30f, 0f),
            PlayerPose.Tow => new Vector3(0f, -1.25f, -0.45f), // as deep as a swimmer hangs, so that letting go is swimming
            _ => Vector3.zero
        };

        void FollowAnchor(float dt)
        {
            m_Anchor.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            Vector3 feet = at + turn * FeetOf(m_Pose), ahead = RigMath.Flat(turn * Vector3.forward);
            m_HeldTime += dt;
            if (m_HeldTime < 0.35f) feet = Vector3.Lerp(m_HeldOn != null ? m_HeldOn.TransformPoint(m_HeldFrom) : m_HeldFrom, feet, RigMath.Smooth01(m_HeldTime / 0.35f));
            m_Motor.Carried(feet, ahead.sqrMagnitude > 0.02f ? RigMath.Yaw(ahead) : m_Motor.Yaw, dt);
        }

        /// <summary>Held upright on a whale or a boat, steps are taken on its deck and not on the world that rushes by below.</summary>
        void RideAlong(float dt)
        {
            HumanMotion pose = PoseOf(m_Pose);
            bool upright = pose == HumanMotion.Stand || pose == HumanMotion.Push || pose == HumanMotion.Pull || pose == HumanMotion.Crouch;
            Vector3 feet = m_Motor.Position, speed = Vector3.zero;
            Transform on = upright && Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, out RaycastHit h, 1f, 1, QueryTriggerInteraction.Ignore) ? h.collider.transform : null;
            if (on != null && on == m_Deck)
            {
                Vector3 move = on.TransformPoint(m_DeckPoint) - m_DeckWas;
                if (move.sqrMagnitude > 1e-7f && move.sqrMagnitude < 9f)
                {
                    m_Rig.Carry(m_DeckWas, move, on.rotation * RigMath.Inv(m_DeckTurn));
                    speed = move * (1f / dt);
                }
            }
            m_DeckSpeed = RigMath.To(m_DeckSpeed, speed, 0.05f, dt); // as soft as the motor measures its own
            m_Deck = on;
            if (on == null) return;
            m_DeckPoint = on.InverseTransformPoint(feet);
            m_DeckWas = feet;
            m_DeckTurn = on.rotation;
        }

        /// <summary>The player is somewhere else all of a sudden: nothing may trail behind.</summary>
        public void Jumped()
        {
            m_Melt = 0f;
            m_Was = m_Motor.Position;
            m_Rig?.Snap();
            m_Scarf?.Snap();
            if (m_Motor.State != MoveState.Glide) m_Wing?.Stow();
            m_Life.Forget();
        }

        // ---------------------------------------------------------------- every frame
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (m_Motor == null || m_Rig == null || dt <= 0f) return;
            if (m_Motor.State == MoveState.Attached)
            {
                if (m_Anchor == null) m_Actor.Detach(); // whatever it was is gone
                else { FollowAnchor(dt); RideAlong(dt); }
            }
            else if (m_Motor.RideGround(dt, out Vector3 pivot, out Vector3 move, out Quaternion turn))
            {
                m_Rig.Carry(pivot, move, turn);
                m_Camera.Carry(move, RigMath.Yaw(turn * Vector3.forward));
                m_Was += move;
            }
            Place();
            Tell(dt);
            m_Rig.Tick(dt);
            Hang(dt);
            m_Steps.Tick(dt);
            Brief();
            m_Was = m_Motor.Position;
        }

        void Place()
        {
            Vector3 feet = m_Motor.Position;
            Quaternion turn = RigMath.Y(m_Motor.Yaw);
            m_Root.SetPositionAndRotation(feet, turn);
            if (m_Motor.State == MoveState.Attached && m_Anchor != null) m_Anchor.GetPositionAndRotation(out feet, out turn);
            else if (m_Motor.State == MoveState.Glide)
            {
                // the body hangs from the bar, so it tilts around the hands
                Vector3 grip = m_Rig.GlideGrip, bar = feet + turn * grip;
                turn *= RigMath.Ypr(0f, 5f * m_Motor.Dive - 9f * m_Motor.Flare, -0.82f * m_Motor.Bank);
                feet = bar - turn * grip;
            }
            else feet.y += m_Motor.StepOffset;
            m_Model.SetPositionAndRotation(feet, turn);
            if (m_Melt <= 0f) return;
            m_Rig.Melt(m_Melt);
            m_Melt = 0f;
        }

        /// <summary>Tells the body what is going on.</summary>
        void Tell(float dt)
        {
            Vector3 v = m_Motor.State == MoveState.Attached ? m_Motor.Velocity - m_DeckSpeed : m_Motor.Velocity;
            bool sliding = m_Motor.State == MoveState.Ground && m_Motor.Sliding;
            m_Rig.State = m_Motor.State switch
            {
                MoveState.Ground => sliding || m_Hands.Kneeling ? HumanMotion.Crouch : m_Hands.Sitting ? HumanMotion.SitGround : HumanMotion.Stand,
                MoveState.Air => v.y > 0.8f ? HumanMotion.Jump : HumanMotion.Fall,
                MoveState.Glide => HumanMotion.Glide,
                MoveState.Swim => HumanMotion.Swim,
                _ => PoseOf(m_Pose)
            };
            bool skid = m_Motor.State == MoveState.Ground && m_Motor.Skidding;
            if (sliding || skid) m_Rig.Carry(m_Was, m_Motor.Position - m_Was, Quaternion.identity); // the feet skate along
            if (sliding) v = Vector3.zero;
            m_Rig.Skid = skid ? 1f : 0f;
            m_Rig.Velocity = v;
            m_Rig.TurnRate = m_Motor.TurnRate;
            m_Rig.Grounded = m_Motor.State == MoveState.Ground || m_Motor.State == MoveState.Attached;
            m_Rig.WaterLevel = m_Motor.Surface;
            m_Rig.Flare = m_Motor.Flare;
            m_Rig.GroundDistance = m_Motor.State == MoveState.Air || m_Motor.State == MoveState.Glide ? m_Motor.Clearance : 0f;
            m_Rig.IdleActs = !m_Hands.Reaching && Game.Mode != GameMode.Film;
            m_Life.Tick(dt, m_Actor.MoveInput.sqrMagnitude > 0.01f);
        }

        static HumanMotion PoseOf(PlayerPose pose) => pose switch
        {
            PlayerPose.SitBench => HumanMotion.SitBench,
            PlayerPose.SitGround => HumanMotion.SitGround,
            PlayerPose.LieDown => HumanMotion.LieDown,
            PlayerPose.Row => HumanMotion.Row,
            PlayerPose.Push => HumanMotion.Push,
            PlayerPose.PullLever => HumanMotion.Pull,
            PlayerPose.Swing => HumanMotion.Swing,
            PlayerPose.Ride => HumanMotion.Ride,
            PlayerPose.Crouch => HumanMotion.Crouch,
            PlayerPose.Tow => HumanMotion.Tow,
            PlayerPose.Sleep => HumanMotion.Sleep,
            _ => HumanMotion.Stand
        };

        /// <summary>Pulled through the water by something.</summary>
        internal bool Towed => m_Pose == PlayerPose.Tow && m_Motor.State == MoveState.Attached;

        /// <summary>Hands, head, scarf and wing go where the body went.</summary>
        void Hang(float dt)
        {
            if (m_Rig.Bound)
            {
                m_Motor.Pull = m_Rig.StrokePower;
                Head.SetPositionAndRotation(m_Rig.HeadPosition, m_Rig.HeadRotation);
                HandR.SetPositionAndRotation(m_Rig.Palm(HumanRig.Right), m_Rig.PalmRotation(HumanRig.Right));
                HandL.SetPositionAndRotation(m_Rig.Palm(HumanRig.Left), m_Rig.PalmRotation(HumanRig.Left));
                bool paints = m_Hands.Paints(out int hand, out Vector3 tip, out Color paint);
                if (paints) m_Brush ??= new PaintBrush(m_Root);
                m_Brush?.Hold(paints, m_Rig.Palm(hand), tip, paint, dt);
            }
            MoveState state = m_Motor.State;
            if (m_Scarf != null)
            {
                float floor = state == MoveState.Swim ? m_Motor.Surface - 0.03f : Towed ? m_Motor.Position.y + 0.9f : state == MoveState.Ground || state == MoveState.Attached ? m_Motor.Position.y + 0.01f : m_Motor.Position.y - m_Motor.Clearance;
                m_Scarf.Breeze = m_Actor.Frozen ? -m_Motor.Velocity : Vector3.zero;
                bool swims = state == MoveState.Swim, lies = state == MoveState.Attached && m_Rig.Bound && (m_Rig.OnBack > 0.4f || (m_Rig.ChestRotation * Vector3.up).y < 0.4f);
                m_ScarfFlat = Mathf.MoveTowards(m_ScarfFlat, swims || lies ? 1f : 0f, dt * 2.2f);
                m_ScarfWet = Mathf.MoveTowards(m_ScarfWet, swims ? 1f : 0f, dt * 2.2f);
                m_Scarf.Tick(dt, m_Rig, floor, m_ScarfFlat, m_ScarfWet);
            }
            m_Lamp?.Tick(dt, state == MoveState.Swim || Towed, m_Rig.Bound ? m_Rig.OnBack : 0f);
            if (!m_Wing.Visible) return;
            bool up = state == MoveState.Glide;
            float size = m_Rig.Bound ? m_Rig.Size : 1f, rate = Mathf.Clamp((m_Motor.Bank - m_BankWas) / dt, -240f, 240f);
            m_BankWas = m_Motor.Bank;
            m_WingLead = RigMath.To(m_WingLead, up ? rate * 0.07f : 0f, 0.07f, dt); // the wing leans first, the body follows
            m_WingAt = RigMath.To(m_WingAt, up ? m_Rig.GlideGrip : Pack * size, up ? 0.025f : 0.07f, dt);
            float pitch = 6f * m_Motor.Dive - 17f * m_Motor.Flare - 1.1f * Mathf.Clamp(m_Motor.Rising, 0f, 8f);
            m_Wing.Tick(dt, m_Model.position + m_Model.rotation * m_WingAt, m_Model.rotation, size, m_WingLead, up ? pitch : 0f, m_Motor.AirSpeed);
        }
        static readonly Vector3 Pack = new Vector3(0f, 1.02f, -0.20f);
        float m_ScarfFlat, m_ScarfWet;

        void Brief()
        {
            Vector3 n = m_Motor.Floor.Found ? m_Motor.Floor.Normal : Vector3.up, way = RigMath.Heading(m_Motor.Yaw);
            bool rest = m_Motor.State == MoveState.Attached;
            m_Camera.Subject = new CameraSubject
            {
                Feet = m_Motor.Position,
                Velocity = m_Motor.WorldVelocity,
                Yaw = m_Motor.Yaw,
                Bank = m_Motor.State == MoveState.Glide ? m_Motor.Bank : 0f,
                Dive = m_Motor.State == MoveState.Glide ? m_Motor.Dive : 0f,
                Slope = m_Motor.State == MoveState.Ground ? Mathf.Atan2(-(n.x * way.x + n.z * way.z), Mathf.Max(n.y, 0.1f)) * Mathf.Rad2Deg : 0f,
                AirTime = m_Motor.AirTime,
                State = m_Motor.State,
                Swinging = rest && m_Pose == PlayerPose.Swing,
                Rowing = rest && m_Pose == PlayerPose.Row,
                Towed = Towed,
                Steered = m_Actor.MoveInput.sqrMagnitude > 0.01f
            };
        }

        bool FindGround(Vector3 near, out Vector3 point, out Vector3 normal)
        {
            bool hit = Physics.Raycast(near + Vector3.up * 0.5f, Vector3.down, out RaycastHit h, 1f, 1, QueryTriggerInteraction.Ignore);
            if (hit && !PlayerBody.Buried(h.point))
            {
                point = h.point;
                normal = h.normal.y > 0.6f ? h.normal : Vector3.up;
                if ((normal.y < 0.985f || point.y < near.y - 0.03f) && !(Island.Ready && Mathf.Abs(Island.Height(point.x, point.z) - point.y) < 0.02f)) Span(near, ref point, ref normal);
                return true;
            }
            if (Island.Ready) return HumanRig.IslandGround(near, out point, out normal);
            point = near;
            normal = Vector3.up;
            return false;
        }

        /// <summary>A thin ray finds the gaps and the rounded edges between boards. A sole is wider than those and stands across them, so four
        /// more rays around it say how high and how steep the ground is for a foot.</summary>
        static void Span(Vector3 near, ref Vector3 point, ref Vector3 normal)
        {
            float middle = point.y, x = Slope(near, new Vector3(0.06f, 0f, 0f), middle, ref point.y), z = Slope(near, new Vector3(0f, 0f, 0.06f), middle, ref point.y);
            normal = new Vector3(-x, 1f, -z).normalized;
        }

        /// <summary>Rise per metre along one direction, 0 at the edge of a step. Lifts height to where a sole would rest.</summary>
        static float Slope(Vector3 near, Vector3 side, float middle, ref float height)
        {
            if (!Physics.Raycast(near + side + Vector3.up * 0.5f, Vector3.down, out RaycastHit a, 1f, 1, QueryTriggerInteraction.Ignore)
                || !Physics.Raycast(near - side + Vector3.up * 0.5f, Vector3.down, out RaycastHit b, 1f, 1, QueryTriggerInteraction.Ignore)) return 0f;
            float up = (a.point.y - b.point.y) / (2f * side.magnitude);
            // Steep and even is a slope, as on the roots of the old tree. Steep, and the middle as high as one of the ends, is a step.
            bool step = Mathf.Abs(up) > 1.3f || Mathf.Abs(up) > 0.75f && Mathf.Abs(middle - (a.point.y + b.point.y) * 0.5f) > 0.25f * Mathf.Abs(a.point.y - b.point.y);
            height = Mathf.Max(height, step ? Mathf.Max(a.point.y, b.point.y) : (a.point.y + b.point.y) * 0.5f);
            return step ? 0f : up;
        }

        // ---------------------------------------------------------------- news
        void OnStep(int foot, Vector3 p, float force)
        {
            if (m_Motor.State == MoveState.Ground && !m_Motor.Sliding || m_Motor.State == MoveState.Attached) m_Steps.Step(p, force);
        }

        void OnStroke(int hand, Vector3 p) { if (m_Motor.State == MoveState.Swim) m_Steps.Stroke(p); }

        void OnLanded(float speed)
        {
            m_Rig.Land(speed);
            if (speed > 9f) m_Camera.Shake(0.30f * Mathf.InverseLerp(7f, 24f, speed), 0.28f);
        }

        void OnOpened()
        {
            m_BankWas = m_Motor.Bank;
            m_WingLead = 0f;
            m_WingAt = Pack;
            m_Wing.Open();
        }

        void OnClosed() => m_Wing.Close();

        void OnBumped(float speed)
        {
            m_Rig.Nudge(m_Motor.Body.HitNormal * Mathf.Min(speed * 0.5f, 4f));
            m_Camera.Shake(Mathf.Clamp(speed * 0.02f, 0.05f, 0.25f), 0.3f);
        }

        // ---------------------------------------------------------------- not in this shot
        readonly List<Renderer> m_Away = new List<Renderer>();
        bool m_Gone;

        void Vanish(bool gone)
        {
            if (gone == m_Gone) return;
            m_Gone = gone;
            if (gone) foreach (var r in m_Root.GetComponentsInChildren<Renderer>()) { if (!r.forceRenderingOff) { r.forceRenderingOff = true; m_Away.Add(r); } } // with whatever the hands hold
            else { foreach (var r in m_Away) if (r != null) r.forceRenderingOff = false; m_Away.Clear(); }
        }

        // ---------------------------------------------------------------- too close to see past
        float m_Left = 1f;
        bool m_Close;
        BodyFade m_With;    // what they carry: a cup, a lantern, a brush
        Transform m_Carried;

        /// <summary>Drawn whole or not at all: a head of fine dots that fills a third of the picture hides as much as a real one. The way from one to the other is short.</summary>
        void Show(float amount)
        {
            m_Close = amount < (m_Close ? 0.93f : 0.8f); // about 0.87 m from the body, and back at 0.95 m
            float dt = Mathf.Min(Time.timeScale < 0.9f ? Time.unscaledDeltaTime : Time.deltaTime, 0.1f);
            m_Left = Game.Mode == GameMode.Film && amount >= 1f ? 1f : Mathf.MoveTowards(m_Left, m_Close ? 0f : 1f, dt / (m_Close ? 0.16f : 0.25f)); // a film begins in the dark, with the player's own view
            m_Fade?.Show(m_Left);
            if (m_With != null && (m_Left >= 1f || m_Carried != m_Hands.Held)) { m_With.Show(1f); m_With.Forget(); m_With = null; }
            if (m_Left >= 1f || m_Fade == null) return;
            if (m_With == null)
            {
                m_Carried = m_Hands.Held;
                m_With = new BodyFade(System.Array.FindAll(m_Root.GetComponentsInChildren<Renderer>(true), r => !m_Fade.Has(r) && (r is MeshRenderer || r is SkinnedMeshRenderer)));
            }
            m_With.Show(m_Left);
        }

        /// <summary>How much of the explorer is drawn while the lens is close: 1 all, 0 nothing.</summary>
        internal float Drawn => m_Fade?.Left ?? 1f;
    }
}
