using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What a body is doing. Stand, Walk, Run, Land and Talk share one gait that follows the velocity,
    /// so anybody who only walks about can stay in Stand.</summary>
    public enum HumanMotion { Stand, Walk, Run, Jump, Fall, Land, Glide, Swim, SitBench, SitGround, LieDown, Row, Push, Pull, Swing, Ride, Crouch, Talk, Tow, Sleep }

    /// <summary>Finds the ground close to a point. Return false when there is none within reach.</summary>
    public delegate bool GroundSampler(Vector3 near, out Vector3 point, out Vector3 normal);

    /// <summary>Small differences that make people move like themselves.</summary>
    [Serializable]
    public struct HumanStyle
    {
        /// <summary>Multipliers around 1: hip movement, up and down, arm swing, distance between the feet, step rate, idle life.</summary>
        public float sway, bounce, arms, width, tempo, life;
        /// <summary>Degrees the back is bent forward. 0 upright, 14 an old gardener.</summary>
        public float stoop;

        public HumanStyle(float sway, float bounce, float arms, float width, float tempo, float life, float stoop)
        { this.sway = sway; this.bounce = bounce; this.arms = arms; this.width = width; this.tempo = tempo; this.life = life; this.stoop = stoop; }

        public static readonly HumanStyle Normal = new HumanStyle(1f, 1f, 1f, 1f, 1f, 1f, 0f);
        public static readonly HumanStyle Light = new HumanStyle(1.2f, 1.1f, 1.05f, 0.95f, 1.03f, 1.1f, 0f);
        public static readonly HumanStyle Sturdy = new HumanStyle(0.8f, 0.95f, 1f, 1.15f, 0.97f, 0.9f, 1f);
        public static readonly HumanStyle Old = new HumanStyle(0.7f, 0.6f, 0.6f, 1.12f, 0.88f, 0.7f, 13f);
        public static readonly HumanStyle Child = new HumanStyle(1.15f, 1.5f, 1.3f, 1f, 1.12f, 1.6f, -2f);
    }

    /// <summary>
    /// Moves a person without any animation clips: walking with planted feet, jumping, sitting, talking, looking about.
    /// Not a component. Its owner moves the model's transform (feet on the ground, facing +Z) and calls Tick once a frame:
    /// <code>
    /// var rig = new HumanRig { Style = HumanStyle.Old, Seed = 7 };
    /// rig.Bind(model.transform);            // once, on a freshly spawned model; it finds the bones by name
    /// // every frame, after moving the model:
    /// rig.State = HumanMotion.Stand;        // speed and turning are read from the model's own movement
    /// rig.LookAt(player.Head.position);     // or rig.LookAhead()
    /// rig.Talk(speaking ? 1f : 0f);
    /// rig.Tick(Time.deltaTime);
    /// // now and then:
    /// rig.Gesture("wave");                  // wave cheer stretch pack nod shake point shrug think clap bow scratch yawn doze laugh throw rain rub shiver shade dry
    /// </code>
    /// No Animator, no allocations after Bind, about 0.02 ms per person. For people far away set Detail to 0 and tick every
    /// second frame with the time added up.
    /// </summary>
    public sealed partial class HumanRig
    {
        public const int Left = 0, Right = 1;

        // ---------------------------------------------------------------- what the owner tells the body
        public HumanMotion State = HumanMotion.Stand;
        /// <summary>Whoever sits lays the hands on the thighs. With thick thighs and a round belly that place is further out, higher and further forward: by so much, in metres of a body 1.5 m tall.</summary>
        public Vector3 Lap;
        /// <summary>True: velocity and turning come from how the model moves. Writing Velocity turns it off.</summary>
        public bool AutoMotion = true;
        /// <summary>World velocity over the ground in m/s.</summary>
        public Vector3 Velocity { get => m_Velocity; set { m_Velocity = value; AutoMotion = false; } }
        /// <summary>Degrees a second, to the right. Used when AutoMotion is off.</summary>
        public float TurnRate { get => m_TurnRate; set => m_TurnRate = value; }
        /// <summary>False lifts the feet off the ground even in a standing state, for instance while being carried.</summary>
        public bool Grounded = true;
        /// <summary>Where the feet find ground. The default asks the island's height map, which costs almost nothing.</summary>
        public GroundSampler Ground = IslandGround;
        public HumanStyle Style = HumanStyle.Normal;
        /// <summary>Any number. Two people with different seeds never breathe, blink or fidget together.</summary>
        public float Seed;
        /// <summary>2 everything, 1 no fidgeting and no swinging hair, 0 legs and arms only.</summary>
        public int Detail = 2;

        /// <summary>World point the head turns to. Set LookWeight above 0 or call LookAt.</summary>
        public Vector3 LookTarget;
        public float LookWeight;
        public void LookAt(Vector3 point, float weight = 1f) { LookTarget = point; LookWeight = weight; }
        public void LookAhead() => LookWeight = 0f;

        /// <summary>0..1, how cheerful the face is.</summary>
        public float Smile = 0.15f;
        /// <summary>Above 0 the mouth moves and the hands help the words.</summary>
        public void Talk(float amount) => m_TalkGoal = Mathf.Clamp01(amount);
        public void Blink() { if (m_BlinkTime < 0f) m_BlinkTime = 0f; }
        /// <summary>0..1: the right arm carries something small in front of the body.</summary>
        public float Holding;

        // What only the player's body is told. Left at 0 nothing of it shows. Changes are eased.
        /// <summary>0..1: on something narrow, arms out.</summary>
        public float Balance;
        /// <summary>1 while the heels are in the ground: the feet slide along instead of stepping.</summary>
        public float Skid;
        /// <summary>0..1: out of breath. Whoever stands still then rests the hands on the knees.</summary>
        public float Winded;
        /// <summary>0..1: heavy, dripping hair.</summary>
        public float Wet;
        /// <summary>Asked before the body fidgets: a gesture that suits the place, or null for any.</summary>
        public Func<string> Suggest;
        /// <summary>How soon it fidgets. 1 is as usual.</summary>
        public float Restless = 1f;

        /// <summary>Stretch a hand (Left or Right) toward a world point. Stays until called again; weight 0 lets go.
        /// The body bends and turns to help. Weight changes are eased.</summary>
        public void Reach(int hand, Vector3 point, float weight)
        {
            m_Reach[hand].Point = point;
            m_Reach[hand].Goal = Mathf.Clamp01(weight);
        }

        /// <summary>Keep a hand on something that moves, for as long as it is set. Null lets go.</summary>
        public void Grip(int hand, Transform handle) => m_Reach[hand].Handle = handle;

        /// <summary>The hand that reaches is closed around something thin, a brush for example.</summary>
        public void Pinch(int hand, bool thin) => m_Reach[hand].Thin = thin;

        /// <summary>Tell the knees about a landing. speed is how fast the ground was hit, in m/s.</summary>
        public void Land(float speed)
        {
            m_SquashV -= Mathf.Clamp(speed * 0.40f, 0.25f, 4.6f);
            if (speed > 11f) m_Heavy = Mathf.Clamp01((speed - 9f) / 8f);
        }

        /// <summary>A soft push on the upper body, in m/s, for bumps and gusts.</summary>
        public void Nudge(Vector3 push) => m_LeanV += RigMath.Inv(m_Rot) * push * 14f;

        /// <summary>World height of the water surface, for Swim.</summary>
        public float WaterLevel;
        /// <summary>0..1 while gliding: legs forward, ready to touch down.</summary>
        public float Flare;
        /// <summary>Metres of air under the feet, so the legs reach for the ground before it arrives.</summary>
        public float GroundDistance = 100f;

        // ---------------------------------------------------------------- what the body tells its owner
        public bool Bound { get; private set; }
        public Transform Model { get; private set; }
        /// <summary>A foot took weight: which foot, where, and how hard from 0 to 1. For steps, dust and prints.</summary>
        public event Action<int, Vector3, float> Footfall;
        /// <summary>A hand pulled through the water while swimming: which hand and where.</summary>
        public event Action<int, Vector3> Stroke;
        /// <summary>1 while a swimming stroke pushes, 0 between strokes.</summary>
        public float StrokePower { get; private set; }
        public bool Gesturing => m_Gesture >= 0;
        public float Size => m_K * m_Scale;

        public Vector3 HeadPosition => World(m_P[Head] + m_T[Head] * (Vector3.up * (0.17f * m_K)));
        public Quaternion HeadRotation => m_Rot * m_T[Head];
        public Vector3 ChestPosition => World(m_P[Chest]);
        public Quaternion ChestRotation => m_Rot * m_T[Chest];
        public Vector3 HipsPosition => World(m_P[Hips]);
        public Quaternion HipsRotation => m_Rot * m_T[Hips];
        /// <summary>Middle of the palm. Rotation: +Z along the fingers, +Y out of the thumb side, so a held stick stands up.</summary>
        public Vector3 Palm(int hand) => World(m_P[HandL + hand * 4] + m_T[HandL + hand * 4] * m_Palm0[hand]);
        public Quaternion PalmRotation(int hand) => m_Rot * m_T[HandL + hand * 4] * m_PalmRest[hand];
        /// <summary>World position of an arm joint: 0 shoulder, 1 elbow, 2 wrist.</summary>
        public Vector3 ArmJoint(int hand, int joint) => World(m_P[ArmL + hand * 4 + joint]);
        /// <summary>World position of a foot joint, and whether that foot carries weight.</summary>
        public Vector3 FootPosition(int foot) => World(m_P[FootL + foot * 4]);
        public bool FootDown(int foot) => m_Foot[foot].Down;
        /// <summary>The transform of a bone by its name in the model, or null.</summary>
        public Transform Bone(string name) { for (int i = 0; i < N; i++) if (s_Names[i] == name) return m_Bone[i]; return null; }

        // ---------------------------------------------------------------- skeleton
        const int Root = 0, Hips = 1, Spine = 2, Chest = 3, Neck = 4, Head = 5,
            ShoulderL = 6, ArmL = 7, ForeL = 8, HandL = 9, ShoulderR = 10, ArmR = 11, ForeR = 12, HandR = 13,
            ThighL = 14, ShinL = 15, FootL = 16, ToeL = 17, ThighR = 18, ShinR = 19, FootR = 20, ToeR = 21,
            Pack = 22, Hair1 = 23, Hair2 = 24, HemF = 25, HemB = 26, FingersL = 27, N = 29;
        static readonly string[] s_Names =
        {
            "root", "hips", "spine", "chest", "neck", "head",
            "shoulder_l", "arm_l", "forearm_l", "hand_l", "shoulder_r", "arm_r", "forearm_r", "hand_r",
            "thigh_l", "shin_l", "foot_l", "toe_l", "thigh_r", "shin_r", "foot_r", "toe_r",
            "pack", "hair_1", "hair_2", "hem_f", "hem_b", "fingers_l", "fingers_r"
        };
        static readonly int[] s_Parent = { -1, 0, 1, 2, 3, 4, 3, 6, 7, 8, 3, 10, 11, 12, 1, 14, 15, 16, 1, 18, 19, 20, 3, 5, 23, 1, 1, HandL, HandR };
        const float ExplorerLegs = 0.565f; // hip joint height all numbers were tuned for

        readonly Transform[] m_Bone = new Transform[N];
        readonly Vector3[] m_P0 = new Vector3[N];        // rest position, body space
        readonly Vector3[] m_O = new Vector3[N];         // rest offset from the parent joint
        readonly Quaternion[] m_Pre = new Quaternion[N]; // local rotation = pre * delta * post, whatever axes the importer chose
        readonly Quaternion[] m_Post = new Quaternion[N];
        readonly Quaternion[] m_L = new Quaternion[N];   // delta from rest, in the parent's frame
        readonly Quaternion[] m_T = new Quaternion[N];   // delta from rest, body space
        readonly Vector3[] m_P = new Vector3[N];         // joint position, body space
        Matrix4x4 m_ToHipsParent;
        float m_K = 1f, m_RootK = 1f, m_Scale = 1f;

        readonly float[] m_Thigh = new float[2], m_Shin = new float[2], m_Upper = new float[2], m_Fore = new float[2];
        readonly Quaternion[] m_ThighRest = new Quaternion[2], m_ShinRest = new Quaternion[2], m_ArmRest = new Quaternion[2], m_ForeRest = new Quaternion[2];
        readonly Quaternion[] m_Hang = new Quaternion[2]; // turns the rest arm so it hangs straight down
        readonly Vector3[] m_Palm0 = new Vector3[2];
        readonly Quaternion[] m_PalmRest = new Quaternion[2];
        // foot geometry from the ground point under the ankle
        readonly Vector3[] m_Ankle0 = new Vector3[2], m_Toe0 = new Vector3[2], m_Heel0 = new Vector3[2], m_RollAxis = new Vector3[2], m_FootFwd = new Vector3[2];

        // ---------------------------------------------------------------- state
        Vector3 m_Pos, m_LastPos, m_Velocity, m_LastVelocity, m_Acc;
        Quaternion m_Rot = Quaternion.identity, m_InvRot = Quaternion.identity;
        float m_Yaw, m_LastYaw, m_TurnRate, m_Time, m_StateTime, m_PoseSpeed, m_Walk, m_Run, m_Sprint;
        HumanMotion m_Last = HumanMotion.Stand;
        bool m_Fresh = true;
        bool m_Swung; // hair, scarf ends and hems moved in the last frame

        static float Side(int side) => side == 0 ? -1f : 1f; // the character's own left is -X
        static bool Plain(HumanMotion s) => s <= HumanMotion.Run || s == HumanMotion.Land || s == HumanMotion.Talk;
        static bool OnFeet(HumanMotion s) => Plain(s) || s == HumanMotion.Push || s == HumanMotion.Pull || s == HumanMotion.Crouch;
        Vector3 World(Vector3 body) => m_Pos + m_Rot * (body * m_Scale);
        Vector3 Body(Vector3 world) => (m_InvRot * (world - m_Pos)) * (1f / m_Scale);

        /// <summary>Default ground: the baked height map, or flat ground at the feet when there is no island.</summary>
        public static bool IslandGround(Vector3 near, out Vector3 point, out Vector3 normal)
        {
            if (!Island.Ready) { point = near; normal = Vector3.up; return true; }
            point = new Vector3(near.x, Island.Height(near.x, near.z), near.z);
            normal = Island.Normal(near.x, near.z, 0.3f);
            return Mathf.Abs(point.y - near.y) < 0.6f;
        }

        // ---------------------------------------------------------------- binding
        /// <summary>Learn a freshly spawned model that still stands in its rest pose. Any uniform scale must already be set.
        /// Returns false when it is not one of our people.</summary>
        public bool Bind(Transform model)
        {
            Bound = false;
            Model = model;
            if (model == null) return false;
            for (int i = 0; i < N; i++) m_Bone[i] = Bank.Child(model, s_Names[i]);
            if (m_Bone[Hips] == null || m_Bone[Chest] == null || m_Bone[Head] == null || m_Bone[ThighL] == null || m_Bone[ThighR] == null
                || m_Bone[FootL] == null || m_Bone[FootR] == null || m_Bone[HandL] == null || m_Bone[HandR] == null) return false;

            // The body stands along its own hips and head, even when the importer left a turned root behind.
            Quaternion toModel = RigMath.Inv(model.rotation);
            Vector3 up = m_Bone[Head].position - m_Bone[Hips].position;
            Vector3 right = m_Bone[ThighR].position - m_Bone[ThighL].position;
            Quaternion frame = toModel * Quaternion.LookRotation(Vector3.Cross(right, up), up);
            frame = Quaternion.Angle(frame, Quaternion.identity) < 25f ? Quaternion.identity : Quaternion.LookRotation(Axis(frame * Vector3.forward), Axis(frame * Vector3.up));
            Quaternion toBody = RigMath.Inv(frame) * toModel;

            for (int i = 0; i < N; i++)
            {
                m_L[i] = m_T[i] = Quaternion.identity;
                Transform b = m_Bone[i];
                int p = s_Parent[i];
                if (b == null)
                {
                    m_P0[i] = p < 0 ? Vector3.zero : m_P0[p];
                    m_Pre[i] = m_Post[i] = Quaternion.identity;
                }
                else
                {
                    m_P0[i] = toBody * (b.position - model.position);
                    m_Post[i] = toBody * b.rotation;
                    Transform above = b.parent != null ? b.parent : model;
                    // the topmost bone hangs under something this rig never turns
                    bool top = p < 0 || (p == Root && m_Bone[Root] == null);
                    m_Pre[i] = RigMath.Inv((top ? toModel : toBody) * above.rotation);
                }
                m_O[i] = p < 0 ? Vector3.zero : m_P0[i] - m_P0[p];
                m_P[i] = m_P0[i];
            }
            m_Scale = 1f;
            m_K = Mathf.Max(0.05f, (m_P0[ThighL].y + m_P0[ThighR].y) * 0.5f / ExplorerLegs);
            m_RootK = Mathf.Sqrt(m_K);
            if (m_Bone[Root] != null && m_Bone[Root].parent != null)
            {
                Transform above = m_Bone[Root].parent;
                m_Bone[Root].SetLocalPositionAndRotation(above.InverseTransformPoint(model.position + model.rotation * m_P0[Root]), m_Pre[Root] * m_Post[Root]);
            }
            Transform hp = m_Bone[Hips].parent != null ? m_Bone[Hips].parent : model;
            m_ToHipsParent = hp.worldToLocalMatrix * Matrix4x4.TRS(model.position, model.rotation, Vector3.one);

            for (int s = 0; s < 2; s++) BindLimbs(s);
            BindParts();
            BindFace();
            Widen();
            Clothe();
            if (model.TryGetComponent(out Animator animator)) animator.enabled = false;
            Bound = true;
            m_Fresh = true;
            m_Last = State;
            return true;
        }

        static Vector3 Axis(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            if (x >= y && x >= z) return new Vector3(Mathf.Sign(v.x), 0f, 0f);
            return y >= z ? new Vector3(0f, Mathf.Sign(v.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z));
        }

        void BindLimbs(int s)
        {
            int leg = ThighL + s * 4, arm = ArmL + s * 4;
            Vector3 hip = m_P0[leg], knee = m_P0[leg + 1], ankle = m_P0[leg + 2];
            m_Thigh[s] = Mathf.Max(0.01f, (knee - hip).magnitude);
            m_Shin[s] = Mathf.Max(0.01f, (ankle - knee).magnitude);
            Vector3 down = (ankle - hip).normalized;
            Vector3 hinge = Vector3.Cross(down, RigMath.Square(Vector3.forward, down, Vector3.forward));
            m_ThighRest[s] = RigMath.Inv(Quaternion.LookRotation(knee - hip, hinge));
            m_ShinRest[s] = RigMath.Inv(Quaternion.LookRotation(ankle - knee, hinge));

            Vector3 shoulder = m_P0[arm], elbow = m_P0[arm + 1], wrist = m_P0[arm + 2];
            m_Upper[s] = Mathf.Max(0.01f, (elbow - shoulder).magnitude);
            m_Fore[s] = Mathf.Max(0.01f, (wrist - elbow).magnitude);
            Vector3 along = (wrist - shoulder).normalized;
            hinge = Vector3.Cross(along, RigMath.Square(Vector3.back, along, Vector3.back));
            m_ArmRest[s] = RigMath.Inv(Quaternion.LookRotation(elbow - shoulder, hinge));
            m_ForeRest[s] = RigMath.Inv(Quaternion.LookRotation(wrist - elbow, hinge));
            m_Hang[s] = Quaternion.FromToRotation(elbow - shoulder, Vector3.down);
            Vector3 fingers = (wrist - elbow).normalized;
            m_Palm0[s] = fingers * (0.055f * m_K);
            m_PalmRest[s] = Quaternion.LookRotation(fingers, Vector3.forward);

            Vector3 ground = new Vector3(ankle.x, 0f, ankle.z);
            Vector3 toe = m_Bone[leg + 3] != null ? m_P0[leg + 3] - ground : new Vector3(Side(s) * 0.012f, 0.034f, 0.096f) * m_K;
            m_FootFwd[s] = RigMath.Flat(toe).normalized;
            m_RollAxis[s] = Vector3.Cross(Vector3.up, m_FootFwd[s]);
            m_Ankle0[s] = new Vector3(0f, ankle.y, 0f);
            m_Toe0[s] = toe;
            m_Heel0[s] = m_FootFwd[s] * (-0.62f * ankle.y);
        }

        // ---------------------------------------------------------------- every frame
        /// <summary>Forget all momentum and stand on the spot. Call after a teleport.</summary>
        public void Snap() => m_Fresh = true;

        /// <summary>Call right after putting the model somewhere else on purpose, onto a bench or off a swing: the body stays where it
        /// is in the world and flows over to its new place instead of jumping there.</summary>
        public void Melt(float halfLife = 0.10f)
        {
            if (!Bound || m_Fresh) return;
            Vector3 pos = m_Pos;
            Quaternion rot = m_Rot;
            float yaw = m_Yaw;
            Model.GetPositionAndRotation(out m_Pos, out m_Rot);
            m_InvRot = RigMath.Inv(m_Rot);
            m_Yaw = RigMath.Yaw(m_Rot * Vector3.forward);
            Quaternion turn = m_InvRot * rot;
            m_HipOut = Body(pos + rot * ((m_P0[Hips] + m_HipOut) * m_Scale)) - m_P0[Hips];
            m_HipOut2 = Body(pos + rot * ((m_P0[Hips] + m_HipOut2) * m_Scale)) - m_P0[Hips];
            m_Out[0] = turn * m_Out[0];
            m_Out2[0] = turn * m_Out2[0];
            for (int s = 0; s < 2; s++)
            {
                m_FootOut[s] = Body(pos + rot * (m_FootOut[s] * m_Scale));
                m_FootOut2[s] = Body(pos + rot * (m_FootOut2[s] * m_Scale));
                m_FootRotOut[s] = turn * m_FootRotOut[s];
                m_Reach[s].Last = Body(pos + rot * (m_Reach[s].Last * m_Scale));
                m_PalmOut[s] = Body(pos + rot * (m_PalmOut[s] * m_Scale));
            }
            m_GazeYaw = Mathf.Clamp(Mathf.DeltaAngle(m_Yaw, yaw + m_GazeYaw), -90f, 90f);
            m_LastPos = m_Pos;
            m_LastYaw = m_Yaw;
            m_StartFade = m_FadeFeet = true;
            m_FadeHalf = m_FootHalf = halfLife;
        }

        /// <summary>The ground itself moved (a boat, a whale's back): take the planted feet and the hair along.</summary>
        public void Carry(Vector3 pivot, Vector3 move, Quaternion turn)
        {
            float yaw = RigMath.Yaw(turn * Vector3.forward);
            for (int i = 0; i < 2; i++)
            {
                ref Foot f = ref m_Foot[i];
                f.Ground = pivot + move + turn * (f.Ground - pivot);
                float goal = f.Goal.y;
                f.Goal = pivot + move + turn * (f.Goal - pivot);
                f.LandY += f.Goal.y - goal;
                f.Lift = pivot + move + turn * (f.Lift - pivot);
                f.Normal = turn * f.Normal;
                f.Yaw += yaw;
                f.GoalYaw += yaw;
            }
            for (int i = 0; i < m_Tail.Length; i++)
            {
                m_Tail[i].Tip = pivot + move + turn * (m_Tail[i].Tip - pivot);
                m_Tail[i].Aim = pivot + move + turn * (m_Tail[i].Aim - pivot);
            }
            m_LastPos = pivot + move + turn * (m_LastPos - pivot);
            m_LastYaw += yaw;
        }

        /// <summary>Pose the whole body for this frame. The model's transform must already be where it belongs.</summary>
        public void Tick(float dt)
        {
            if (!Bound || Model == null) return;
            Model.GetPositionAndRotation(out m_Pos, out m_Rot);
            m_InvRot = RigMath.Inv(m_Rot);
            m_Yaw = RigMath.Yaw(m_Rot * Vector3.forward);
            dt = Mathf.Min(dt, 0.1f);
            if (dt < 1e-5f) { if (!m_Fresh) return; dt = 1e-3f; }
            Sense(dt);
            ClearPose();

            bool feet = OnFeet(State) && Grounded;
            if (State != m_Last || feet != m_WasOnFeet) ChangeState(feet);
            m_StateTime += dt;
            m_WasOnFeet = feet;
            if (feet) UpdateFeet(dt);
            Pose(dt);
            ApplyGesture(dt);
            ApplyHolding(dt);
            HelpReach(dt);
            BlendStates(dt);

            SolveTorso(feet, dt);
            SolveHead(dt);
            for (int s = 0; s < 2; s++) { SolveLeg(s); SolveArm(s, dt); }
            KeepPose();
            CloseHands(dt);
            if (Detail > 1) SwingParts(dt);
            m_Swung = Detail > 1;
            Write();
            if (Detail > 0) MoveFace(dt);
            m_Fresh = false;
        }

        void Sense(float dt)
        {
            if (!m_Fresh && (m_Pos - m_LastPos).sqrMagnitude > 9f) m_Fresh = true;
            if (m_Fresh) Settle();
            m_Time += dt;
            if (AutoMotion)
            {
                m_Velocity = RigMath.To(m_Velocity, (m_Pos - m_LastPos) / dt, 0.045f, dt);
                m_TurnRate = RigMath.To(m_TurnRate, Mathf.DeltaAngle(m_LastYaw, m_Yaw) / dt, 0.05f, dt);
            }
            Vector3 acc = Vector3.ClampMagnitude((m_Velocity - m_LastVelocity) / dt, 45f);
            m_Acc = RigMath.To(m_Acc, acc, 0.035f, dt);
            m_LastVelocity = m_Velocity;
            m_LastPos = m_Pos;
            m_LastYaw = m_Yaw;

            // legs of another length move like the explorer's at another speed
            float speed = RigMath.Flat(m_Velocity).magnitude / m_RootK;
            m_PoseSpeed = RigMath.To(m_PoseSpeed, speed, 0.055f, dt);
            m_Walk = RigMath.Smooth(0.08f, 0.95f, m_PoseSpeed);
            m_Run = RigMath.Smooth(2.3f, 4.6f, m_PoseSpeed);
            m_Sprint = RigMath.Smooth(5.5f, 7.5f, m_PoseSpeed);

            // lean into starts, stops and turns, with a little overshoot
            Vector3 a = m_InvRot * m_Acc;
            bool grounded = OnFeet(State) && Grounded;
            Vector3 lean = grounded ? new Vector3(Mathf.Clamp(a.x * 1.25f, -19f, 19f), 0f, Mathf.Clamp(a.z * 0.75f, -13f, 15f)) : new Vector3(Mathf.Clamp(a.x * 0.5f, -12f, 12f), 0f, Mathf.Clamp(a.z * 0.4f, -9f, 9f));
            RigMath.Spring(ref m_Lean, ref m_LeanV, lean, 12f, 0.68f, dt);
            m_Lean = Vector3.ClampMagnitude(m_Lean, 26f);
            RigMath.Spring(ref m_Squash, ref m_SquashV, 0f, 15.5f, 0.52f, dt);
            m_Squash = Mathf.Clamp(m_Squash, -0.21f, 0.05f);
            m_Heavy = Mathf.Max(0f, m_Heavy - dt * (m_Heavy > 0.5f ? 1.1f : 2.6f));
            m_Talk = RigMath.To(m_Talk, m_TalkGoal, 0.08f, dt);
        }

        Vector3 m_Lean, m_LeanV; // degrees: x to the right, z forward
        float m_Squash, m_SquashV, m_Heavy, m_Talk, m_TalkGoal;
        bool m_WasOnFeet = true;

        void Settle()
        {
            m_LastPos = m_Pos;
            m_LastYaw = m_Yaw;
            if (AutoMotion) { m_Velocity = Vector3.zero; m_TurnRate = 0f; }
            m_LastVelocity = m_Velocity;
            m_Acc = m_Lean = m_LeanV = Vector3.zero;
            m_Squash = m_SquashV = m_Heavy = 0f;
            m_PoseSpeed = RigMath.Flat(m_Velocity).magnitude / m_RootK;
            m_Striding = false;
            m_StateTime = 0f;
            m_Last = State;
            m_WasOnFeet = OnFeet(State) && Grounded;
            m_Fading = false;
            StandStill();
            SettleParts();
        }

        // ---------------------------------------------------------------- the pose being built, body space
        struct Arm
        {
            // degrees from an arm that hangs straight down: forward, outward, elbow turned out(-) or in(+), elbow bend, wrist toward the palm, wrist toward the thumb
            public float Pitch, Spread, Twist, Elbow, Flex, Cock;
            public Arm(float pitch, float spread, float twist, float elbow, float flex = 6f, float cock = 0f) { Pitch = pitch; Spread = spread; Twist = twist; Elbow = elbow; Flex = flex; Cock = cock; }
            public static Arm Mix(in Arm a, in Arm b, float t) => new Arm(a.Pitch + (b.Pitch - a.Pitch) * t, a.Spread + (b.Spread - a.Spread) * t, a.Twist + (b.Twist - a.Twist) * t,
                a.Elbow + (b.Elbow - a.Elbow) * t, a.Flex + (b.Flex - a.Flex) * t, a.Cock + (b.Cock - a.Cock) * t);
        }

        struct HandGoal { public Vector3 Point; public float Goal, Weight; public Transform Handle; public Vector3 Last; public bool Thin; }

        readonly Arm[] m_Arm = new Arm[2];
        readonly HandGoal[] m_Reach = new HandGoal[2];
        readonly Vector3[] m_PoseHand = new Vector3[2];  // hand goals that belong to a pose (knees, bar), body space
        readonly float[] m_PoseHandGoal = new float[2], m_PoseHandWeight = new float[2];
        readonly Vector3[] m_PoseHandWas = new Vector3[2], m_HandOff = new Vector3[2], m_HandOffV = new Vector3[2], m_PalmOut = new Vector3[2]; // what is left of the way to a new one
        readonly Vector3[] m_Elbow = new Vector3[2];     // where the elbows point, chest space
        readonly Vector3[] m_AnkleGoal = new Vector3[2], m_Knee = new Vector3[2];
        readonly Quaternion[] m_FootGoal = new Quaternion[2];
        readonly float[] m_Toe = new float[2], m_ShoulderUp = new float[2], m_ShoulderFwd = new float[2];
        readonly float[] m_PalmUp = new float[2], m_PalmTurn = new float[2]; // degrees the forearm rolls, for hands held out
        Vector3 m_HipShift;
        float m_HipYaw, m_HipPitch, m_HipRoll, m_HipTwist, m_ChestYaw, m_ChestPitch, m_ChestRoll; // the chest turns on top of the hips, twist rolls the body around the spine
        float m_HeadYaw, m_HeadPitch, m_HeadRoll, m_NeckLimit, m_LookFree, m_LookSpeed;

        void ClearPose()
        {
            m_HipShift = Vector3.zero;
            m_HipYaw = m_HipPitch = m_HipRoll = m_HipTwist = m_ChestYaw = m_ChestPitch = m_ChestRoll = 0f;
            m_HeadYaw = m_HeadPitch = m_HeadRoll = 0f;
            m_NeckLimit = 62f; m_LookFree = 1f; m_LookSpeed = 1f;
            for (int s = 0; s < 2; s++)
            {
                m_Arm[s] = new Arm(3f, 8f, 10f, 14f);
                m_PoseHandGoal[s] = 0f;
                m_Elbow[s] = new Vector3(Side(s) * 0.55f, -0.75f, -0.38f);
                m_Knee[s] = new Vector3(Side(s) * 0.10f, 0f, 1f);
                m_Toe[s] = m_ShoulderUp[s] = m_ShoulderFwd[s] = m_PalmUp[s] = 0f;
            }
        }

        // ---------------------------------------------------------------- moving from one state to the next
        // The new pose starts at once; what is left of the old one, speed included, melts away on top of it.
        const int BlendCount = 11;
        static readonly int[] s_Blend = { Hips, Spine, Chest, ShoulderL, ShoulderR, ArmL, ArmR, ForeL, ForeR, HandL, HandR };
        readonly Quaternion[] m_Out = new Quaternion[BlendCount], m_Out2 = new Quaternion[BlendCount];
        readonly Vector3[] m_Off = new Vector3[BlendCount], m_OffV = new Vector3[BlendCount];
        readonly Vector3[] m_FootOut = new Vector3[2], m_FootOut2 = new Vector3[2], m_FootOff = new Vector3[2], m_FootOffV = new Vector3[2], m_FootTurn = new Vector3[2], m_FootTurnV = new Vector3[2];
        readonly Quaternion[] m_FootRotOut = new Quaternion[2];
        Vector3 m_HipOut, m_HipOut2, m_HipOff, m_HipOffV;
        float m_OutDt = 1f / 60f, m_FadeHalf = 0.1f, m_FootHalf = 0.05f;
        bool m_Fading, m_StartFade, m_FadeFeet;

        void ChangeState(bool feet)
        {
            HumanMotion from = m_Last;
            m_Last = State;
            bool sameGait = feet && m_WasOnFeet && Plain(State) && Plain(from);
            if (feet && !m_WasOnFeet) FindFeet();
            if (sameGait) return;
            m_StateTime = 0f;
            m_StartFade = true;
            m_FadeFeet = !(feet && m_WasOnFeet);
            switch (State)
            {
                case HumanMotion.Jump: m_FadeHalf = 0.055f; m_FootHalf = 0.06f; break;
                case HumanMotion.Fall: m_FadeHalf = 0.11f; m_FootHalf = 0.10f; break;
                case HumanMotion.Glide: m_FadeHalf = 0.09f; m_FootHalf = 0.11f; break;
                case HumanMotion.Swim: m_FadeHalf = 0.12f; m_FootHalf = 0.12f; break;
                default: m_FadeHalf = feet ? 0.075f : 0.115f; m_FootHalf = feet ? 0.04f : 0.11f; break;
            }
            EnterState(from);
        }

        void BlendStates(float dt)
        {
            // turn the pose numbers into rotations
            m_L[Hips] = RigMath.Ypr(m_HipYaw, m_HipPitch, m_HipRoll) * RigMath.Y(m_HipTwist);
            m_L[Spine] = RigMath.Ypr(m_ChestYaw * 0.45f, m_ChestPitch * 0.45f, m_ChestRoll * 0.45f);
            m_L[Chest] = RigMath.Ypr(m_ChestYaw * 0.55f, m_ChestPitch * 0.55f, m_ChestRoll * 0.55f);
            for (int s = 0; s < 2; s++)
            {
                float side = Side(s);
                int a = ShoulderL + s * 4;
                Arm m = m_Arm[s];
                Quaternion hang = m_Hang[s], back = RigMath.Inv(hang);
                m_L[a] = RigMath.Ypr(-side * m_ShoulderFwd[s], 0f, side * m_ShoulderUp[s]);
                m_L[a + 1] = RigMath.X(-m.Pitch) * RigMath.Z(side * m.Spread) * RigMath.Y(-side * m.Twist) * hang;
                m_L[a + 2] = back * RigMath.X(-Mathf.Max(m.Elbow, 0f)) * hang;
                m_L[a + 3] = back * RigMath.X(-m.Cock) * RigMath.Z(-side * m.Flex) * hang;
            }

            if (m_StartFade)
            {
                m_StartFade = false;
                m_Fading = true;
                float v = 0.7f / Mathf.Max(m_OutDt, 1e-3f);
                for (int i = 0; i < BlendCount; i++)
                {
                    m_Off[i] = RigMath.ToVector(m_Out[i] * RigMath.Inv(m_L[s_Blend[i]]));
                    m_OffV[i] = Vector3.ClampMagnitude(RigMath.ToVector(m_Out[i] * RigMath.Inv(m_Out2[i])) * v, 9f);
                }
                m_Drop = m_DropMelt = m_DropMeltV = 0f; // part of what was shown, so the fade has it now
                m_HipOff = m_HipOut - m_HipShift;
                m_HipOffV = Vector3.ClampMagnitude((m_HipOut - m_HipOut2) * v, 2f);
                for (int s = 0; s < 2; s++)
                {
                    m_FootOff[s] = m_FadeFeet ? m_FootOut[s] - m_AnkleGoal[s] : Vector3.zero;
                    m_FootOffV[s] = m_FadeFeet && !m_WasOnFeet ? Vector3.ClampMagnitude((m_FootOut[s] - m_FootOut2[s]) * v, 3f) : Vector3.zero;
                    m_FootTurn[s] = m_FadeFeet ? RigMath.ToVector(m_FootRotOut[s] * RigMath.Inv(m_FootGoal[s])) : Vector3.zero;
                    m_FootTurnV[s] = Vector3.zero;
                }
            }
            if (m_Fading)
            {
                float left = m_HipOff.sqrMagnitude * 60f;
                for (int i = 0; i < BlendCount; i++)
                {
                    RigMath.Fade(ref m_Off[i], ref m_OffV[i], m_FadeHalf, dt);
                    left += m_Off[i].sqrMagnitude;
                    m_L[s_Blend[i]] = RigMath.FromVector(m_Off[i]) * m_L[s_Blend[i]];
                }
                RigMath.Fade(ref m_HipOff, ref m_HipOffV, m_FadeHalf, dt);
                m_HipShift += m_HipOff;
                for (int s = 0; s < 2; s++)
                {
                    RigMath.Fade(ref m_FootOff[s], ref m_FootOffV[s], m_FootHalf, dt);
                    RigMath.Fade(ref m_FootTurn[s], ref m_FootTurnV[s], m_FootHalf, dt);
                    left += m_FootOff[s].sqrMagnitude * 60f + m_FootTurn[s].sqrMagnitude;
                    m_AnkleGoal[s] += m_FootOff[s];
                    m_FootGoal[s] = RigMath.FromVector(m_FootTurn[s]) * m_FootGoal[s];
                }
                if (left < 1e-5f) m_Fading = false;
            }
            for (int i = 0; i < BlendCount; i++) { m_Out2[i] = m_Out[i]; m_Out[i] = m_L[s_Blend[i]]; }
            m_OutDt = dt;
        }

        /// <summary>Remember the pose as it was really shown, reach limits included.</summary>
        void KeepPose()
        {
            m_HipOut2 = m_HipOut;
            m_HipOut = m_P[Hips] - m_P0[Hips];
            for (int s = 0; s < 2; s++)
            {
                m_FootOut2[s] = m_FootOut[s]; m_FootOut[s] = m_P[FootL + s * 4]; m_FootRotOut[s] = m_T[FootL + s * 4];
                m_PalmOut[s] = m_P[HandL + s * 4] + m_T[HandL + s * 4] * m_Palm0[s];
            }
        }

        // ---------------------------------------------------------------- solvers
        void SolveTorso(bool feet, float dt)
        {
            m_T[Root] = Quaternion.identity;
            m_P[Root] = m_P0[Root];
            m_T[Hips] = m_L[Hips];
            Vector3 hip = m_P0[Hips] + m_HipShift;
            if (feet) hip.y = HipHeight(hip, dt);
            m_P[Hips] = hip;
            Forward(Spine);
            Forward(Chest);
            for (int s = 0; s < 2; s++) { Forward(ShoulderL + s * 4); m_P[ArmL + s * 4] = m_P[ShoulderL + s * 4] + m_T[ShoulderL + s * 4] * m_O[ArmL + s * 4]; }
        }

        void Forward(int b)
        {
            int p = s_Parent[b];
            m_T[b] = m_T[p] * m_L[b];
            m_P[b] = m_P[p] + m_T[p] * m_O[b];
        }

        void SolveLeg(int s)
        {
            int b = ThighL + s * 4;
            Vector3 hip = m_P[Hips] + m_T[Hips] * m_O[b];
            Bend(hip, m_AnkleGoal[s], m_Thigh[s], m_Shin[s], m_Knee[s], out Vector3 knee, out Vector3 ankle, out Vector3 hinge);
            m_T[b] = Quaternion.LookRotation(knee - hip, hinge) * m_ThighRest[s];
            m_T[b + 1] = Quaternion.LookRotation(ankle - knee, hinge) * m_ShinRest[s];
            m_T[b + 2] = m_FootGoal[s];
            m_L[b + 3] = RigMath.About(m_RollAxis[s], -m_Toe[s]);
            m_T[b + 3] = m_T[b + 2] * m_L[b + 3];
            m_P[b] = hip; m_P[b + 1] = knee; m_P[b + 2] = ankle; m_P[b + 3] = ankle + m_T[b + 2] * m_O[b + 3];
            m_L[b] = RigMath.Inv(m_T[Hips]) * m_T[b];
            m_L[b + 1] = RigMath.Inv(m_T[b]) * m_T[b + 1];
            m_L[b + 2] = RigMath.Inv(m_T[b + 1]) * m_T[b + 2];
        }

        /// <summary>Two bones from start toward goal, the middle joint pointing along pole.</summary>
        static void Bend(Vector3 start, Vector3 goal, float a, float b, Vector3 pole, out Vector3 middle, out Vector3 end, out Vector3 hinge)
        {
            Vector3 d = goal - start;
            float dist = d.magnitude;
            Vector3 dir = dist > 1e-4f ? d * (1f / dist) : Vector3.down;
            dist = Mathf.Clamp(dist, Mathf.Abs(a - b) + 0.12f * (a + b), (a + b) * 0.9985f);
            Vector3 p = RigMath.Square(pole, dir, RigMath.Square(Vector3.forward, dir, Vector3.up));
            float x = (a * a - b * b + dist * dist) / (2f * dist);
            float y = Mathf.Sqrt(Mathf.Max(a * a - x * x, 0f));
            middle = start + dir * x + p * y;
            end = start + dir * dist;
            hinge = Vector3.Cross(dir, p);
        }

        void SolveArm(int s, float dt)
        {
            int b = ArmL + s * 4;
            m_T[b] = m_T[b - 1] * m_L[b];
            m_T[b + 1] = m_T[b] * m_L[b + 1];

            // a pose may rest the hand somewhere; reaching and holding on win over that
            m_PoseHandWeight[s] = RigMath.To(m_PoseHandWeight[s], m_PoseHandGoal[s], 0.055f, dt);
            if (m_PoseHandWeight[s] > 0.002f)
            {
                // from the lap to the chin, from the bar into the water: the hand travels to its next place instead of being there at once
                float most = (0.06f + 4f * dt) * m_K;
                if (m_Fresh || m_PoseHandWeight[s] < 0.05f) m_HandOff[s] = m_HandOffV[s] = Vector3.zero;
                else if ((m_PoseHand[s] - m_PoseHandWas[s]).sqrMagnitude > most * most) { m_HandOff[s] = m_PalmOut[s] - m_PoseHand[s]; m_HandOffV[s] = Vector3.zero; }
                RigMath.Fade(ref m_HandOff[s], ref m_HandOffV[s], 0.075f, dt);
                PullHand(s, m_PoseHand[s] + m_HandOff[s], 0.055f, m_PoseHandWeight[s], false);
            }
            m_PoseHandWas[s] = m_PoseHand[s];
            ref HandGoal g = ref m_Reach[s];
            bool grip = g.Handle != null;
            float goal = grip ? 1f : g.Goal;
            g.Weight = RigMath.To(g.Weight, goal, goal > g.Weight ? 0.05f : 0.075f, dt);
            if (g.Weight > 0.002f)
            {
                if (goal > 0f || g.Handle != null) g.Last = Body(grip ? g.Handle.position : g.Point);
                PullHand(s, g.Last, grip ? 0.055f : 0.085f, RigMath.Smooth01(g.Weight), !grip);
            }

            m_PalmTurn[s] = RigMath.To(m_PalmTurn[s], m_PalmUp[s], 0.05f, dt);
            if (Mathf.Abs(m_PalmTurn[s]) > 0.1f)
            {
                // half of it in the forearm, half in the wrist
                Quaternion roll = RigMath.Inv(m_Hang[s]) * RigMath.Y(Side(s) * m_PalmTurn[s] * 0.5f) * m_Hang[s];
                m_T[b + 1] *= roll;
                m_L[b + 2] = roll * m_L[b + 2];
            }

            m_T[b + 2] = m_T[b + 1] * m_L[b + 2];
            m_P[b + 1] = m_P[b] + m_T[b] * m_O[b + 1];
            m_P[b + 2] = m_P[b + 1] + m_T[b + 1] * m_O[b + 2];
            m_L[b] = RigMath.Inv(m_T[b - 1]) * m_T[b];
            m_L[b + 1] = RigMath.Inv(m_T[b]) * m_T[b + 1];
        }

        void PullHand(int s, Vector3 goal, float palm, float weight, bool flat)
        {
            int b = ArmL + s * 4;
            float grip = palm * m_K;
            Bend(m_P[b], goal, m_Upper[s], m_Fore[s] + grip, m_T[Chest] * m_Elbow[s], out Vector3 elbow, out Vector3 end, out Vector3 hinge);
            Quaternion upper = Quaternion.LookRotation(elbow - m_P[b], hinge) * m_ArmRest[s];
            Quaternion fore = Quaternion.LookRotation(end - elbow, hinge) * m_ForeRest[s];
            m_T[b] = Quaternion.Slerp(m_T[b], upper, weight);
            m_T[b + 1] = Quaternion.Slerp(m_T[b + 1], fore, weight);
            m_L[b + 2] = Quaternion.Slerp(m_L[b + 2], flat ? RigMath.Inv(m_Hang[s]) * RigMath.Z(Side(s) * 14f) * m_Hang[s] : Quaternion.identity, weight);
        }

        void Write()
        {
            m_Bone[Hips].SetLocalPositionAndRotation(m_ToHipsParent.MultiplyPoint3x4(m_P[Hips]), m_Pre[Hips] * m_L[Hips] * m_Post[Hips]);
            int last = Detail > 1 ? N : Pack;
            for (int i = Spine; i < last; i++)
                if (m_Bone[i] is { } bone) bone.localRotation = m_Pre[i] * m_L[i] * m_Post[i];
        }
    }
}
