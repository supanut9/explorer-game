using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    // Everything that rides on the moving body: helping a reach, the head, the face, and the parts that swing.
    public sealed partial class HumanRig
    {
        // ---------------------------------------------------------------- arms with a job
        float m_Hold, m_HelpBend, m_HelpDrop, m_HelpTwist;

        void ApplyHolding(float dt)
        {
            m_Hold = RigMath.To(m_Hold, Mathf.Clamp01(Holding), 0.08f, dt);
            if (m_Hold < 0.002f || State == HumanMotion.Glide || State == HumanMotion.Swim) return;
            Arm now = m_Arm[1];
            var carry = new Arm(15f + now.Pitch * 0.12f, 10f + now.Spread * 0.15f, 15f, 84f + (now.Elbow - 60f) * 0.06f, 2f, 5f);
            m_Arm[1] = Arm.Mix(now, carry, m_Hold * (1f - m_GestureArm[1]));
        }

        readonly float[] m_Fist = new float[2]; // 1 closed around something, 0 at rest, below 0 stretched out
        float m_ClipFist;

        /// <summary>Fingers close around bars, ropes and handles, make loose fists on the run and stretch out to swim, to wave and to touch.</summary>
        void CloseHands(float dt)
        {
            float pose = State switch
            {
                HumanMotion.Glide or HumanMotion.Swing or HumanMotion.Row or HumanMotion.Pull or HumanMotion.Tow => 1f,
                HumanMotion.Ride => 0.8f,
                HumanMotion.Swim => -0.45f,
                HumanMotion.Push => -0.30f,
                HumanMotion.Jump or HumanMotion.Fall => -0.30f,
                HumanMotion.SitBench or HumanMotion.SitGround or HumanMotion.LieDown or HumanMotion.Sleep or HumanMotion.Crouch => 0.30f,
                _ => Mathf.Lerp(Gait(0.18f, 0.60f, 0.85f), -0.35f, m_BalanceNow) + (1f - m_Walk) * Mathf.Lerp(0.05f + 0.04f * Mathf.Sin(m_Breath * 0.7f + Seed), 0.45f, m_WindedNow)
            };
            for (int s = 0; s < 2; s++)
            {
                ref HandGoal g = ref m_Reach[s];
                float fist = Mathf.Lerp(pose, m_ClipFist, m_GestureArm[s]);
                if (g.Handle != null) fist = 1f;
                else if (g.Goal > 0f) fist = Mathf.Lerp(fist, g.Thin ? 0.9f : -0.25f, g.Goal);
                else if (s == Right && m_Hold > 0.01f) fist = Mathf.Lerp(fist, 0.9f, m_Hold);
                m_Fist[s] = m_Fresh ? fist : RigMath.To(m_Fist[s], fist, 0.045f, dt);
                m_L[FingersL + s] = RigMath.Inv(m_Hang[s]) * RigMath.Z(-Side(s) * m_Fist[s] * (m_Fist[s] > 0f ? 64f : 34f)) * m_Hang[s];
            }
        }

        /// <summary>Bend, crouch and turn so a hand gets to its point.</summary>
        void HelpReach(float dt)
        {
            float bend = 0f, drop = 0f, twist = 0f;
            if (OnFeet(State) && Grounded)
                for (int s = 0; s < 2; s++)
                {
                    ref HandGoal g = ref m_Reach[s];
                    if (g.Handle == null && g.Goal <= 0f) continue;
                    Vector3 p = Body(g.Handle != null ? g.Handle.position : g.Point) * (1f / m_K);
                    Vector3 hip = (m_P0[Hips] + m_HipShift) * (1f / m_K), up = (m_P0[ArmL + s * 4] - m_P0[Hips]) * (1f / m_K);
                    float pitch = m_HipPitch + m_ChestPitch, more = 0f, down = 0f;
                    for (int n = 0; n < 4; n++)
                    {
                        Vector3 d = p - (hip + Vector3.down * down + RigMath.X(pitch + more) * up);
                        float dist = d.magnitude, far = dist - 0.41f;
                        if (far <= 0f) break;
                        float low = Mathf.Clamp01(-d.y / dist);
                        more = Mathf.Min(more + far * 75f, 50f);
                        down = Mathf.Min(down + far * low * 0.55f, 0.27f);
                    }
                    bend = Mathf.Max(bend, more);
                    drop = Mathf.Max(drop, down);
                    twist -= Side(s) * Mathf.Clamp01(p.z / 0.35f) * 13f;
                }
            m_HelpBend = RigMath.To(m_HelpBend, bend, 0.065f, dt);
            m_HelpDrop = RigMath.To(m_HelpDrop, drop, 0.065f, dt);
            m_HelpTwist = RigMath.To(m_HelpTwist, twist, 0.065f, dt);
            m_HipPitch += m_HelpBend * 0.45f;
            m_ChestPitch += m_HelpBend * 0.55f;
            m_ChestYaw += m_HelpTwist + m_GazeYaw * m_LookEased * 0.13f;
            m_HipShift.y -= m_HelpDrop * m_K;
            m_HipShift.z -= Mathf.Sin(m_HelpBend * Mathf.Deg2Rad) * 0.10f * m_K;
        }

        // ---------------------------------------------------------------- head
        float m_GazeYaw, m_GazeYawV, m_GazePitch, m_GazePitchV, m_LookEased, m_GlanceYaw, m_GlancePitch, m_GlanceTime;

        void SolveHead(float dt)
        {
            m_GlanceTime -= dt;
            if (m_GlanceTime <= 0f && Detail > 0)
            {
                bool far = Chance() > 0.55f;
                m_GlanceYaw = (Chance() * 2f - 1f) * (far ? 38f : 12f) * Style.life;
                m_GlancePitch = Mathf.Lerp(-9f, 8f, Chance());
                m_GlanceTime = Mathf.Lerp(1.1f, 4.6f, Chance());
            }
            float calm = Mathf.Lerp(1f, 0.25f, m_Walk);
            float yaw = m_GlanceYaw * calm + Mathf.Clamp(m_TurnRate * 0.11f, -34f, 34f), pitch = m_GlancePitch * calm;

            m_LookEased = RigMath.To(m_LookEased, Mathf.Clamp01(LookWeight) * m_LookFree, 0.07f, dt);
            if (m_LookEased > 0.01f)
            {
                Vector3 eyes = m_P[Head] + m_T[Head] * (Vector3.up * (0.17f * m_K));
                Vector3 d = Body(LookTarget) - eyes;
                float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z), to = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                float seen = m_LookEased * RigMath.Smooth(140f, 100f, Mathf.Abs(to));
                yaw = Mathf.Lerp(yaw, Mathf.Clamp(to, -82f, 82f), seen);
                pitch = Mathf.Lerp(pitch, Mathf.Clamp(-Mathf.Atan2(d.y, flat) * Mathf.Rad2Deg, -48f, 46f), seen);
            }
            if (Mathf.Abs(yaw - m_GazeYaw) > 27f && m_NextBlink > 0.4f && Detail > 0) Blink();
            float half = 0.078f / m_LookSpeed;
            RigMath.Follow(ref m_GazeYaw, ref m_GazeYawV, yaw, half, dt);
            RigMath.Follow(ref m_GazePitch, ref m_GazePitchV, pitch, half, dt);
            if (m_Fresh) { m_GazeYaw = yaw; m_GazePitch = pitch; m_GazeYawV = m_GazePitchV = 0f; }
            TurnEyes((yaw - m_GazeYaw) / 24f, (pitch - m_GazePitch) / 20f, dt);

            // The head stays level while the body works, up to what a neck can do.
            m_PoseHeadYaw = RigMath.To(m_PoseHeadYaw, m_HeadYaw, 0.05f, dt);
            m_PoseHeadPitch = RigMath.To(m_PoseHeadPitch, m_HeadPitch, 0.05f, dt);
            m_PoseHeadRoll = RigMath.To(m_PoseHeadRoll, m_HeadRoll, 0.05f, dt);
            Quaternion chest = m_T[Chest], goal = RigMath.Ypr(m_GazeYaw + m_PoseHeadYaw, m_GazePitch + m_PoseHeadPitch, m_PoseHeadRoll - m_GazeYaw * 0.05f);
            m_NeckEased = RigMath.To(m_NeckEased, m_NeckLimit, 0.08f, dt);
            float angle = Quaternion.Angle(chest, goal);
            if (angle > m_NeckEased) goal = Quaternion.Slerp(chest, goal, m_NeckEased / angle);
            m_T[Neck] = Quaternion.Slerp(chest, goal, 0.42f);
            m_T[Head] = goal;
            m_L[Neck] = RigMath.Inv(chest) * m_T[Neck];
            m_L[Head] = RigMath.Inv(m_T[Neck]) * goal;
            m_P[Neck] = m_P[Chest] + chest * m_O[Neck];
            m_P[Head] = m_P[Neck] + m_T[Neck] * m_O[Head];
        }
        float m_PoseHeadYaw, m_PoseHeadPitch, m_PoseHeadRoll, m_NeckEased = 62f;

        float m_EyeX, m_EyeY, m_DartX, m_DartY, m_DartTime;

        /// <summary>The eyes are there first and the head follows. In between they dart about a little, as eyes do. right and down: -1..1.</summary>
        void TurnEyes(float right, float down, float dt)
        {
            m_DartTime -= dt;
            if (m_DartTime <= 0f && Detail > 0)
            {
                float far = m_LookEased > 0.5f ? 0.13f : 0.32f;
                m_DartX = (Chance() * 2f - 1f) * far;
                m_DartY = (Chance() * 2f - 1f) * far * 0.6f;
                m_DartTime = Mathf.Lerp(0.5f, 2.6f, Chance());
            }
            m_EyeX = RigMath.To(m_EyeX, Mathf.Clamp(right + m_DartX, -1f, 1f), 0.022f, dt);
            m_EyeY = RigMath.To(m_EyeY, Mathf.Clamp(down + m_DartY, -1f, 1f), 0.022f, dt);
        }

        // ---------------------------------------------------------------- hair, hems and the backpack
        struct Tail
        {
            public int Bone;
            public Vector3 Rest, Tip, Speed, Aim;   // Rest: unit direction in body space
            public float Length, Omega, Damping, Air, Limit, Level;
            public Tail(int bone, Vector3 rest, float omega, float damping, float air, float limit, float level)
            { Bone = bone; Length = rest.magnitude; Rest = rest.normalized; Omega = omega; Damping = damping; Air = air; Limit = limit; Level = level; Tip = Speed = Aim = Vector3.zero; }
        }

        Tail[] m_Tail = Array.Empty<Tail>();
        float m_PackSize = 1f;
        /// <summary>0..1: lies on their back. Nobody lies down on a backpack, so it is out of the way then.</summary>
        public float OnBack { get; private set; }

        void BindParts()
        {
            Vector3 braid = m_Bone[Hair2] != null ? m_P0[Hair2] - m_P0[Hair1] : new Vector3(0f, -0.11f, -0.05f) * m_K;
            var all = new[]
            {
                //            bone   from the joint to the tip              spring damping air limit level
                new Tail(Pack, new Vector3(0f, -0.07f, -0.10f) * m_K, 24f, 0.40f, 0f, 3.5f, 0.05f), // its straps are sewn to the jacket: any further and it tears loose from them
                new Tail(Hair1, braid, 13.5f, 0.36f, 0.9f, 58f, 0.55f),
                new Tail(Hair2, new Vector3(0f, -0.17f, -0.05f) * m_K, 10.5f, 0.30f, 1.0f, 72f, 0.60f),
                new Tail(HemF, new Vector3(0f, -0.15f, 0.01f) * m_K, 16f, 0.40f, 0.8f, 46f, 0.65f),
                new Tail(HemB, new Vector3(0f, -0.15f, -0.01f) * m_K, 15f, 0.36f, 0.9f, 52f, 0.65f)
            };
            int count = 0;
            foreach (Tail t in all) if (m_Bone[t.Bone] != null) count++;
            m_Tail = new Tail[count];
            count = 0;
            foreach (Tail t in all) if (m_Bone[t.Bone] != null) m_Tail[count++] = t;
        }

        void SettleParts()
        {
            m_GlanceTime = 0f;
            m_LegSwing = m_LegSwingV = Vector3.zero;
            m_ShiftTime = 0f;
        }

        void SwingParts(float dt)
        {
            Quaternion chest = m_Rot * m_T[Chest];
            OnBack = Mathf.Clamp01(((chest * Vector3.forward).y - 0.6f) * 3.3f);
            Vector3 head = chest * Vector3.up; // hair is spread out over whatever one lies on, away from the feet
            head.y = 0.10f;
            head = m_InvRot * head.normalized;
            float pack = 1f - 0.96f * OnBack;
            if (m_Bone[Pack] != null && !Mathf.Approximately(pack, m_PackSize)) m_Bone[Pack].localScale = Vector3.one * (m_PackSize = pack);
            if (m_Tail.Length == 0) return;
            Vector3 wind = Wind.At(m_Pos) * 4.5f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.0125f), 1, 8);
            float h = dt / steps, front = 0f, back = 0f;
            for (int s = 0; s < 2; s++)
            {
                Vector3 thigh = m_P[ShinL + s * 4] - m_P[ThighL + s * 4];
                float lift = Mathf.Atan2(thigh.z, Mathf.Max(-thigh.y, 0.01f)) * Mathf.Rad2Deg;
                front = Mathf.Max(front, lift);
                back = Mathf.Min(back, lift);
            }
            for (int i = 0; i < m_Tail.Length; i++)
            {
                ref Tail t = ref m_Tail[i];
                int p = s_Parent[t.Bone];
                Quaternion parent = m_T[p];
                Vector3 pivot = m_P[p] + parent * m_O[t.Bone], hang = parent * t.Rest;
                float heavy = t.Bone == Hair1 || t.Bone == Hair2 ? Mathf.Clamp01(Wet) : 0f;
                Vector3 dir = Vector3.Lerp(hang, t.Rest, Mathf.Lerp(t.Level, 0.9f, heavy));
                if (t.Bone == HemF) dir = RigMath.X(-front * 0.62f) * dir;
                else if (t.Bone == HemB) dir = RigMath.X(-back * 0.62f) * dir;
                if (OnBack > 0f && (t.Bone == Hair1 || t.Bone == Hair2)) dir = Vector3.Lerp(dir, head, OnBack);
                dir = RigMath.Square(dir, Vector3.zero, hang);
                Vector3 pivotW = World(pivot), aim = pivotW + m_Rot * dir * (t.Length * m_Scale);
                if (m_Fresh || !m_Swung) { t.Tip = t.Aim = aim; t.Speed = m_Velocity; }
                Vector3 from = t.Aim, move = (aim - from) * (1f / dt);
                float w2 = t.Omega * t.Omega, c = 2f * t.Damping * t.Omega, air = t.Air * 2.3f * (1f - 0.75f * heavy);
                Vector3 rush = wind - move;
                // moving air flutters
                Vector3 flutter = m_Rot * new Vector3(Mathf.Sin(m_Time * 13f + i * 1.9f + Seed), 0.6f * Mathf.Sin(m_Time * 17f + i), 0f) * (rush.magnitude * air * 0.22f);
                for (int n = 1; n <= steps; n++)
                {
                    Vector3 goal = Vector3.Lerp(from, aim, (float)n / steps);
                    t.Speed += ((goal - t.Tip) * w2 - (t.Speed - move) * c + (wind - t.Speed) * air + flutter) * h;
                    t.Tip += t.Speed * h;
                }
                t.Aim = aim;
                Vector3 now = m_InvRot * (t.Tip - pivotW);
                now = RigMath.Square(now, Vector3.zero, dir);
                float bent = Vector3.Angle(dir, now);
                if (bent > t.Limit) now = Vector3.Slerp(dir, now, t.Limit / bent);
                if (t.Bone == HemF || t.Bone == HemB)
                {
                    // Cloth rests on the legs and flies away from them. The wind used to blow the tunic right through the trousers.
                    Vector3 off = Vector3.Cross(dir, Vector3.right) * (t.Bone == HemF ? 1f : -1f), side = Vector3.Cross(off, dir);
                    float a = Vector3.Dot(now, off), b = Vector3.Dot(now, side), wide = 0.03f + 0.4f * Mathf.Max(a, 0f), inside = a;
                    a = Mathf.Max(a, 0f);
                    b = Mathf.Clamp(b, -wide, wide);
                    now = dir * Mathf.Sqrt(Mathf.Max(1f - a * a - b * b, 0.01f)) + off * a + side * b;
                    if (inside < 0f) { Vector3 away = m_Rot * off; t.Speed -= away * Mathf.Min(Vector3.Dot(t.Speed - move, away), 0f); }
                }
                Vector3 tip = pivotW + m_Rot * now * (t.Length * m_Scale);
                Vector3 along = m_Rot * now;
                t.Speed -= along * Vector3.Dot(t.Speed - move, along);
                t.Tip = tip;
                m_T[t.Bone] = Quaternion.FromToRotation(hang, now) * parent;
                m_L[t.Bone] = RigMath.Inv(parent) * m_T[t.Bone];
                m_P[t.Bone] = pivot;
            }
        }

        // ---------------------------------------------------------------- face
        SkinnedMeshRenderer m_Face;
        static readonly string[] s_Shapes = { "blink", "smile", "open", "brow_up", "look_l", "look_r", "look_u", "look_d" };
        readonly int[] m_Shape = new int[8];
        readonly float[] m_ShapeNow = new float[8];
        float m_BlinkTime = -1f, m_NextBlink = 2f, m_SmileNow, m_BrowNow, m_MouthNow, m_LidNow;

        void BindFace()
        {
            m_Face = null;
            for (int i = 0; i < s_Shapes.Length; i++) { m_Shape[i] = -1; m_ShapeNow[i] = -1f; }
            Transform face = Bank.Child(Model, "face");
            if (face == null || !face.TryGetComponent(out m_Face) || m_Face.sharedMesh == null) { m_Face = null; return; }
            Mesh mesh = m_Face.sharedMesh;
            for (int i = 0; i < s_Shapes.Length; i++)
            {
                m_Shape[i] = mesh.GetBlendShapeIndex(s_Shapes[i]);
                for (int n = 0; m_Shape[i] < 0 && n < mesh.blendShapeCount; n++)
                    if (mesh.GetBlendShapeName(n).EndsWith(s_Shapes[i], StringComparison.OrdinalIgnoreCase)) m_Shape[i] = n;
            }
        }

        static readonly Dictionary<Material, Material> s_Worn = new Dictionary<Material, Material>();
        static readonly int s_SwayMode = Shader.PropertyToID("_SwayMode");

        /// <summary>Clothes are of the same cloth as flags and curtains, but somebody is inside. The shader has a rule of its own for them.</summary>
        void Clothe()
        {
            foreach (SkinnedMeshRenderer skin in Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Material[] all = skin.sharedMaterials;
                bool any = false;
                for (int i = 0; i < all.Length; i++)
                {
                    Material m = all[i];
                    if (m == null || !m.HasFloat(s_SwayMode) || m.GetFloat(s_SwayMode) != 1f) continue;
                    if (!s_Worn.TryGetValue(m, out Material worn) || worn == null)
                    {
                        s_Worn[m] = worn = new Material(m) { name = m.name, hideFlags = HideFlags.DontSave };
                        worn.SetFloat(s_SwayMode, 2f);
                    }
                    all[i] = worn;
                    any = true;
                }
                if (any) skin.sharedMaterials = all;
            }
        }

        /// <summary>The engine decides by a box around the standing figure whether a part is off screen. Somebody who sits, lies or hangs from
        /// a wing leaves that box, and then the face vanished at the edge of the picture. This one has room for everything a body can do.</summary>
        void Widen()
        {
            foreach (SkinnedMeshRenderer skin in Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Transform about = skin.rootBone != null ? skin.rootBone : skin.transform;
                float full = 2.8f * m_K / Mathf.Max(1e-4f, Mathf.Abs(about.lossyScale.x));
                skin.localBounds = new Bounds(about.InverseTransformPoint(Model.position + Model.up * (0.7f * m_K)), Vector3.one * full);
            }
        }

        void MoveFace(float dt)
        {
            m_NextBlink -= dt;
            if (m_BlinkTime < 0f && m_NextBlink <= 0f) m_BlinkTime = 0f;
            float shut = 0f;
            if (m_BlinkTime >= 0f)
            {
                m_BlinkTime += dt;
                shut = m_BlinkTime < 0.055f ? m_BlinkTime / 0.055f : 1f - (m_BlinkTime - 0.075f) / 0.095f;
                if (m_BlinkTime > 0.17f) { m_BlinkTime = -1f; m_NextBlink = Chance() < 0.16f ? 0.12f : Mathf.Lerp(1.7f, 5.2f, Chance()); }
            }
            if (m_Face == null) return;
            float word = Mathf.Abs(Mathf.Sin(m_Time * 9.7f + Seed)) * (0.45f + 0.55f * Mathf.Abs(Mathf.Sin(m_Time * 5.3f + Seed * 2f)));
            float pause = RigMath.Smooth(-0.75f, -0.35f, Mathf.Sin(m_Time * 1.9f + Seed) + 0.4f * Mathf.Sin(m_Time * 3.1f));
            m_MouthNow = RigMath.To(m_MouthNow, Mathf.Max(m_Talk * word * pause * 0.85f, m_ClipMouth), 0.022f, dt);
            m_SmileNow = RigMath.To(m_SmileNow, Mathf.Clamp01(Mathf.Max(Smile, m_ClipSmile)), 0.09f, dt);
            m_BrowNow = RigMath.To(m_BrowNow, Mathf.Max(m_ClipBrow, m_Talk * 0.35f * Mathf.Max(0f, Mathf.Sin(m_Time * 2.3f + Seed))), 0.06f, dt);
            m_LidNow = Mathf.MoveTowards(m_LidNow, m_ClipEyes, dt * (State == HumanMotion.Sleep ? 1.8f : 14f)); // eyes fall shut slowly in bed, // also when a yawn is cut short
            shut = Mathf.Clamp01(Mathf.Max(shut, m_LidNow));
            SetShape(0, shut);
            SetShape(1, m_SmileNow);
            SetShape(2, m_MouthNow);
            SetShape(3, m_BrowNow);
            float open = 1f - shut;
            SetShape(4, Mathf.Max(-m_EyeX, 0f) * open);
            SetShape(5, Mathf.Max(m_EyeX, 0f) * open);
            SetShape(6, Mathf.Max(-m_EyeY, 0f) * open);
            SetShape(7, Mathf.Max(m_EyeY, 0f) * open);
        }

        void SetShape(int i, float value)
        {
            value = Mathf.Round(value * 100f);
            if (m_Shape[i] < 0 || value == m_ShapeNow[i]) return;
            m_ShapeNow[i] = value;
            m_Face.SetBlendShapeWeight(m_Shape[i], value);
        }
    }
}
