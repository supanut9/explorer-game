using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    // Where the eye stands best: over the ground behind the player, clear of the rocks beside the way, where one sees what the hands do, and where two
    // who talk both show their faces. All of it only bends the arm between player and eye. Where the hand points the view stays the hand's own.
    public sealed partial class CameraRig
    {
        // ---------------------------------------------------------------- what can be seen from where
        /// <summary>Nothing solid and no hill between the two.</summary>
        static bool Sees(Vector3 eye, Vector3 p, float grown = 0f)
        {
            if (Physics.Linecast(eye, p, Solid, QueryTriggerInteraction.Ignore)) return false;
            if (!Island.Ready) return true;
            for (int i = 1; i < 6; i++)
            {
                Vector3 q = Vector3.LerpUnclamped(eye, p, i / 6f);
                if (q.y < Island.Height(q.x, q.z) + (i < 5 ? grown : 0f) - 0.05f) return false;
            }
            return true;
        }

        // The drum of a well, a marimba or an easel stop nobody, so no ray feels them. Their boxes tell where they hide a face.
        static readonly List<MeshRenderer> s_Parts = new List<MeshRenderer>(64);
        static readonly Bounds[] s_Airy = new Bounds[16];
        static int s_AiryCount;

        static void Gather(Vector3 middle, Transform partner)
        {
            s_AiryCount = 0;
            for (int i = 0; i < Interactable.All.Count; i++)
            {
                var thing = Interactable.All[i];
                if (thing == null || thing.transform == partner || thing is Villager || (thing.transform.position - middle).sqrMagnitude > 25f) continue;
                thing.GetComponentsInChildren(s_Parts);
                foreach (var part in s_Parts)
                {
                    Bounds b = part.bounds;
                    Vector3 size = b.size;
                    float large = Mathf.Max(size.x, size.y, size.z);
                    if (!part.enabled || large < 0.25f || large > 2.6f || size.x > 0.9f && size.y > 0.9f && size.z > 0.9f) continue;
                    b.extents *= 0.8f;
                    bool known = false;
                    for (int k = 0; k < s_AiryCount && !known; k++) known = (s_Airy[k].center - b.center).sqrMagnitude < 0.01f; // the same thing, simpler, for far away
                    if (known) continue;
                    s_Airy[s_AiryCount++] = b;
                    if (s_AiryCount == s_Airy.Length) { s_Parts.Clear(); return; }
                }
            }
            s_Parts.Clear();
        }

        static float Airy(Vector3 eye, Vector3 dir, float far)
        {
            var ray = new Ray(eye, dir);
            for (int i = 0; i < s_AiryCount; i++) if (s_Airy[i].IntersectRay(ray, out float d) && d < far) far = Mathf.Max(d, 0f);
            return far;
        }

        /// <summary>Like Sees, and nothing airy between them either.</summary>
        static bool Open(Vector3 eye, Vector3 p, float grown)
        {
            Vector3 way = p - eye;
            float far = way.magnitude;
            return Airy(eye, way / far, far) > far - 0.12f && Sees(eye, p, grown);
        }

        /// <summary>0 when nothing is in front of the lens this way, 1 when it touches.</summary>
        static float Close(Vector3 eye, Vector3 dir, float far, bool airy = false)
        {
            float d = Physics.Raycast(eye, dir, out RaycastHit hit, far, Solid, QueryTriggerInteraction.Ignore) ? hit.distance : far;
            if (airy) d = Airy(eye, dir, d);
            if (Island.Ready)
                for (float k = 0.35f; k < d; k += 0.45f)
                {
                    Vector3 q = eye + dir * k;
                    if (q.y < Island.Height(q.x, q.z)) { d = k; break; }
                }
            return 1f - d / far;
        }

        static readonly Vector3[] s_Rim =
        {
            new Vector3(-0.60f, -0.10f, 1f), new Vector3(0.60f, -0.10f, 1f), new Vector3(-0.42f, -0.34f, 1f), new Vector3(0.42f, -0.34f, 1f), new Vector3(0f, 0.36f, 1f), // the first five for a quick look
            new Vector3(0f, -0.20f, 1f), new Vector3(-0.22f, -0.06f, 1f), new Vector3(0.22f, -0.06f, 1f), new Vector3(-0.34f, 0.17f, 1f), new Vector3(0.34f, 0.17f, 1f), new Vector3(-0.66f, 0.30f, 1f), new Vector3(0.66f, 0.30f, 1f)
        };

        /// <summary>How much of the picture is filled by something right in front of the lens, 0 to 5.</summary>
        static float Crowd(Vector3 eye, Quaternion look, float far, int rays = 5)
        {
            float sum = 0f;
            for (int i = 0; i < rays; i++) sum += Close(eye, look * s_Rim[i].normalized, far, rays > 5);
            return sum * 5f / rays;
        }

        /// <summary>How much of the picture is taken by what stands nearer than those it is about, 0 to 1. The back of a notice board, three steps
        /// before the lens, crowds nobody, but it was half the picture.</summary>
        static float Walled(Vector3 eye, Quaternion look, float far)
        {
            int n = 0;
            for (int i = 0; i < 24; i++)
            {
                Vector3 way = look * new Vector3((i % 6 - 2.5f) * 0.25f, (i / 6 - 1.5f) * 0.23f, 1f).normalized;
                if (Physics.Raycast(eye, way, out RaycastHit hit, far, Solid, QueryTriggerInteraction.Ignore) && hit.normal.y < 0.6f) n++; // the floor may be there
            }
            return n / 24f;
        }

        // ---------------------------------------------------------------- the ground behind the player
        const float Clearance = 0.85f;     // air under the lens
        float m_Land = -60f, m_LandV;      // so steep the arm has to stand to keep clear of the ground
        float m_Walk = 1f;                 // 0 where all this does not count: under the wing, in the water, in a talk
        float m_Boots = 1f;                // the same for looking down at the feet
        float m_ArmUp, m_Tip;              // degrees the arm stands above where the hand points, and degrees the view looks further down

        /// <summary>The steepness the arm needs in this direction, so that neither the eye nor the way to it touches the ground.</summary>
        static float Slope(Vector3 pivot, float yaw, float far, float clear)
        {
            if (!Island.Ready) return -60f;
            float s = Mathf.Sin(yaw * Mathf.Deg2Rad), c = Mathf.Cos(yaw * Mathf.Deg2Rad), worst = -1.7f;
            for (int i = 1; i <= 4; i++)
            {
                float k = far * 0.25f * i, x = pivot.x - s * k, z = pivot.z - c * k, land = Island.Height(x, z);
                if (i == 4) land = Mathf.Max(land, Mathf.Max(Island.Height(x + c * 0.8f, z - s * 0.8f), Island.Height(x - c * 0.8f, z + s * 0.8f)) - 0.3f); // a little to both sides of the lens too
                worst = Mathf.Max(worst, (land + clear * (0.4f + 0.15f * i) - pivot.y) / k);
            }
            return Mathf.Max(Mathf.Atan(worst) * Mathf.Rad2Deg, -60f);
        }

        /// <summary>Where the turning point will be in a moment.</summary>
        Vector3 Ahead(Vector3 pivot, float seconds)
        {
            Vector3 next = pivot + RigMath.Flat(Subject.Velocity) * seconds;
            if (Island.Ready && Subject.Feet.y - Island.Height(Subject.Feet.x, Subject.Feet.z) < 0.4f) next.y += Mathf.Clamp(Island.Height(next.x, next.z) - Island.Height(pivot.x, pivot.z), -1.2f, 1.2f);
            return next;
        }

        /// <summary>The larger of the two with a round corner.</summary>
        static float Over(float hand, float land) => -RigMath.SoftMin(-hand, -land, 8f);

        /// <summary>Degrees the arm has to stand up from where the hand points it. Looks ahead, so that the ground never has to push.</summary>
        float LiftArm(Vector3 pivot, float yaw, float hand, float far, bool settle, float dt)
        {
            bool counts = m_TalkLeft <= 0f && !SkyWhale.Ridden && (Subject.State == MoveState.Ground || Subject.State == MoveState.Attached || Subject.State == MoveState.Air && Subject.AirTime < 0.7f);
            float clear = Mathf.Lerp(0.30f, Clearance, RigMath.Smooth(-16f, -2f, hand)), land = Slope(pivot, yaw, far, clear);
            if (RigMath.Flat(Subject.Velocity).sqrMagnitude > 0.6f) land = Mathf.Max(land, Slope(Ahead(pivot, 0.4f), yaw, far, clear));
            if (settle) { m_Land = land; m_LandV = 0f; m_Walk = counts ? 1f : 0f; }
            RigMath.Follow(ref m_Land, ref m_LandV, land, land > m_Land ? 0.13f : 0.4f, dt);
            m_Walk = RigMath.To(m_Walk, counts ? 1f : 0f, 0.22f, dt);
            return Mathf.Clamp((Over(hand, m_Land) - hand) * m_Walk, 0f, Mathf.Max(62f - hand, 0f));
        }

        /// <summary>With the eye high or near, look down as far as it takes to see the boots. Who looks up themselves is left alone.</summary>
        float LookDown(Vector3 eye, float hand, bool settle, float dt)
        {
            bool counts = m_TalkLeft <= 0f && !SkyWhale.Ridden && Subject.State != MoveState.Glide && Subject.State != MoveState.Swim && !Subject.Towed;
            m_Boots = settle ? counts ? 1f : 0f : RigMath.To(m_Boots, counts ? 1f : 0f, 0.22f, dt);
            Vector3 d = eye - m_Point;
            if (!Subject.Swinging) d.y = eye.y - Mathf.Min(m_Point.y, Subject.Feet.y); // downhill and in a fall they are ahead of the view
            float away = Mathf.Sqrt(d.x * d.x + d.z * d.z), down = Mathf.Atan2(d.y, away) * Mathf.Rad2Deg, head = Mathf.Atan2(d.y - 1.55f, away) * Mathf.Rad2Deg;
            float more = Over(0f, down - (m_Fov * 0.5f - 5.5f) - hand) - 1.5f;
            more = Mathf.Clamp(Mathf.Min(more, head + m_Fov * 0.5f - 4f - hand), 0f, 55f) * m_Boots * RigMath.Smooth(-14f, -3f, hand);
            // A trunk can push the lens right in while we wait for the hand to stop. Only reframe the boots on the cut.
            if (settle) m_Tip = more;
            else if (!Comfort.CalmCamera || Subject.Steered || Subject.State != MoveState.Ground)
                m_Tip = RigMath.To(m_Tip, more, 0.09f, dt);
            return hand + m_Tip;
        }

        // ---------------------------------------------------------------- stepping aside while walking
        static readonly float[] s_Asides = { 0f, 17f, -17f, 34f, -34f }, s_Overs = { 0f, 16f, 30f, 50f };
        readonly float[] m_Costs = new float[20];
        float m_Swing, m_SwingV, m_SwingTo, m_Tilt, m_TiltV, m_TiltTo; // degrees round the player and over them, and where that is going
        float m_SwingHold, m_HandTime, m_HandSide, m_HandRate; // the last: degrees a second the hand turns the view
        Vector3 m_WorkAt;
        float m_WorkTime;
        bool m_Drives, m_SwingNew;
        bool Using => Subject.State == MoveState.Ground && !Subject.Steered && HandItem.Current != null && !HandItem.Aiming && GameInput.UseHeld;
        int m_Cost;

        /// <summary>Goes round the player, or over them, where something hides them. True when it was there at once: with less camera movement a step aside is a cut.</summary>
        bool Bend(Vector3 pivot, float hand, float far, bool settle, float dt)
        {
            bool calm = Comfort.CalmCamera, foot = Subject.State == MoveState.Ground && m_Stair == null && !m_Framed && !SkyWhale.Ridden;
            bool walking = foot && m_TalkLeft <= 0f && m_ShowLeft <= 0f && m_GiveLeft <= 0f && !Using;
            if (calm && !Subject.Steered) { m_Yaw += m_Swing; m_Swing = m_SwingV = m_SwingTo = 0f; } // they stand: whatever still turned stops here, and forward leads where the picture shows it
            if (m_Untouched < 0.5f) m_Moved = false;
            m_SwingHold -= dt;
            m_WorkTime = Subject.State == MoveState.Attached ? m_WorkTime + dt : 0f;
            if (m_WorkTime < 0.9f) { m_WorkAt = Subject.Feet; m_Drives = false; } // the body still glides into its place
            if (HandItem.Aiming || Subject.State == MoveState.Air && Subject.AirTime < 1f) { } // a hop changes nothing, and whoever takes aim keeps the view
            else if (calm && foot && !walking) { } // and with less camera movement also whoever talks, looks at something or has it in use
            else if (!walking)
            {
                float side = AtWork(pivot, hand, far, dt);
                m_SwingNew |= side != m_SwingTo;
                m_SwingTo = side;
                m_TiltTo = m_SwingTo != 0f ? Mathf.Clamp(20f - hand, 0f, 9f) : 0f;
                m_Cost = 0;
            }
            else
            {
                m_HandTime = m_HandSide = 0f;
                if (calm && settle) { m_Cost = 0; m_SwingHold = 0f; Seek(pivot, hand, far, m_Costs.Length, true); } // a cut goes to the best place at once, or a second one would follow
                else if (m_HandRate < 16f) Seek(pivot, hand, far, Mathf.CeilToInt(dt * 130f), false); // a hand that really turns the view gets it as it is
            }
            // With less camera movement the view goes round slowly while somebody walks, and with one cut while they stand: then nothing else moves, and it would be the view that turns.
            bool cut = m_SwingNew && calm && (settle || !Subject.Steered);
            m_SwingNew = false;
            if (cut)
            {
                if (!Subject.Steered) { m_Yaw += m_SwingTo; m_SwingTo = 0f; }
                m_Swing = m_SwingTo;
                m_Tilt = m_TiltTo;
                m_SwingV = m_TiltV = 0f;
            }
            float slow = calm ? 0.55f : 0.30f;
            RigMath.Follow(ref m_Swing, ref m_SwingV, m_SwingTo, slow, dt);
            RigMath.Follow(ref m_Tilt, ref m_TiltV, m_TiltTo, slow, dt);
            return cut;
        }

        Vector3 m_Stands;
        bool m_Moved;

        /// <summary>Seek and GiveWay share one cut until the player moves or takes the view again.</summary>
        bool MayCut()
        {
            if (m_Untouched < 0.5f || m_Moved && (Subject.Feet - m_Stands).sqrMagnitude <= 0.16f) return false;
            m_Stands = Subject.Feet;
            m_Moved = true;
            return true;
        }

        /// <summary>Tries a few places every frame. In the open only the first one, where the hand wants the eye. cut: the picture is a new one anyway.</summary>
        void Seek(Vector3 centre, float hand, float far, int tries, bool cut)
        {
            bool stands = Comfort.CalmCamera && !Subject.Steered;
            bool quick = RigMath.Flat(Subject.Velocity).sqrMagnitude > 6f; // who runs is soon somewhere else
            Vector3 pivot = Ahead(centre, quick ? 0.2f : 0.35f), later = quick ? Ahead(centre, 0.65f) : pivot;
            for (int n = tries; n > 0; n--)
            {
                float side_ = s_Asides[m_Cost % 5], over_ = s_Overs[m_Cost / 5];
                m_Costs[m_Cost] = quick ? 0.5f * (Cost(pivot, side_, over_, hand, far) + Cost(later, side_, over_, hand, far)) : Cost(pivot, side_, over_, hand, far);
                if (m_Cost == 0 && m_Costs[0] < 0.14f) { if (m_SwingHold <= 0f && !stands) m_SwingTo = m_TiltTo = 0f; return; }
                if (++m_Cost < m_Costs.Length) continue;
                m_Cost = 0;
                int best = 0;
                float least = float.MaxValue;
                for (int i = 0; i < m_Costs.Length; i++)
                {
                    float c = m_Costs[i];
                    if (s_Asides[i % 5] == m_SwingTo && s_Overs[i / 5] == m_TiltTo) c -= 0.18f; // no going to and fro between two that are as good
                    if (i == 0) c -= 0.16f;
                    if (c < least) { least = c; best = i; }
                }
                float side = s_Asides[best % 5], over = s_Overs[best / 5];
                if (side == m_SwingTo && over == m_TiltTo || best == 0 && (stands || m_SwingHold > 0f) || stands && !cut && !MayCut()) continue;
                // At the edge of the search a broad trunk may still touch the lens. Try the next two angles before showing any of them.
                if (stands && Mathf.Abs(side) == 34f)
                {
                    float sign = Mathf.Sign(side);
                    for (float angle = 51f; angle <= 68f; angle += 17f)
                    {
                        float c = Cost(centre, sign * angle, over, hand, far);
                        if (c < least) { least = c; side = sign * angle; }
                    }
                }
                m_SwingTo = side;
                m_TiltTo = over;
                m_SwingNew = true;
                m_SwingHold = 0.8f;
            }
        }

        float Cost(Vector3 centre, float side, float over, float hand, float far)
        {
            float yaw = m_Yaw + side, arm = Mathf.Min(Over(hand, Slope(centre, yaw, far, Clearance)) + over, 64f);
            Vector3 pivot = Shoulder(centre, m_High), back = RigMath.Ypr(yaw, arm, 0f) * Vector3.back;
            float room = Wide(pivot, back, far);
            Vector3 eye = pivot + back * room;
            float cost = (far - room) * 0.32f + Mathf.Max(arm - Mathf.Max(hand, 14f), 0f) * 0.014f + Mathf.Abs(side) * 0.009f;
            cost += Crowd(eye, RigMath.Ypr(yaw, Mathf.Max(hand, arm - 12f), 0f), 1.8f) * 0.42f;
            Vector3 feet = centre + Vector3.up * (0.35f - m_High);
            if (!Sees(eye, feet)) cost += 0.35f;
            if (!Sees(eye, feet + Vector3.up)) cost += 0.6f;
            return cost;
        }

        /// <summary>Somebody who works with a crank, a rope or an instrument in front of the body, or uses what is in the hand, is seen a little from the side.
        /// Who drives off with the thing is not.</summary>
        float AtWork(Vector3 pivot, float hand, float far, float dt)
        {
            var me = Player.Current;
            if (Comfort.CalmCamera) { m_HandTime = 0f; return m_HandSide = 0f; }
            bool mount = Subject.State == MoveState.Attached, uses = Using, plays = mount && Instrument.Current != null && Instrument.Current.Ridden;
            if (mount && !plays && (Subject.Feet - m_WorkAt).sqrMagnitude > 2.2f) m_Drives = true;
            if (!mount && !uses || m_Drives || Subject.Swinging || Subject.Steered && !plays || SkyWhale.Ridden || m_TalkLeft > 0f || m_ShowLeft > 0f || me == null || me.HandR == null || me.HandL == null) { m_HandTime = m_HandSide = 0f; return 0f; }
            Vector3 hold = (me.HandR.position + me.HandL.position) * 0.5f - Subject.Feet;
            bool stands = me.Head == null || me.Head.position.y - Subject.Feet.y > 0.9f; // who sits looks at the view
            bool busy = uses || (plays || stands) && Vector3.Dot(hold, RigMath.Heading(Subject.Yaw)) > (plays ? 0.12f : 0.27f) && hold.y > 0.3f && hold.y < 1.9f;
            if (!busy) { m_HandTime = Mathf.Max(m_HandTime - dt, 0f); if (m_HandTime <= 0f) m_HandSide = 0f; }
            else if ((m_HandTime = Mathf.Min(m_HandTime + dt, 1f)) > (mount && !plays ? 0.8f : 0.4f) && m_HandSide == 0f && Mathf.Abs(Mathf.DeltaAngle(Subject.Yaw, m_Yaw)) < 30f)
                m_HandSide = Cost(pivot, 40f, 0f, hand, far) <= Cost(pivot, -40f, 0f, hand, far) ? 40f : -40f;
            return m_HandSide;
        }

        // ---------------------------------------------------------------- two who talk
        static readonly float[] s_Angles = { 55f, 42f, 68f, 82f, 30f, 98f, 116f, 136f }, s_Lifts = { 8f, 16f, 27f, 1f, 38f };
        const int Views = 80;
        const float TalkFov = 46f;
        Transform m_Partner;
        Vector3 m_Face, m_TalkFeet, m_TalkFace;
        float m_FaceYaw, m_AwayYaw, m_Grown, m_Brim, m_TalkLeft, m_TalkHand, m_TalkGo, m_TalkBest, m_TalkYaw, m_TalkPitch, m_TalkFar = 3.5f, m_Lean;
        int m_TalkNext;
        bool m_TalkReady, m_TalkAgain, m_TalkCut; // the last two: the explorer has walked a step meanwhile, and the view has cut to the two and has to go back
        /// <summary>The view belongs to two who talk. With less camera movement it never comes nearer than it was, unless it had to cut.</summary>
        bool Talks => m_TalkLeft > 0f && !Subject.Steered && (!Comfort.CalmCamera || m_TalkCut);

        /// <summary>Shows the player and this one together from the freest side. Call it in every frame of the talk; soon after the last call the usual view comes back.
        /// faceYaw, awayYaw: where the face turns to look at the player, and at the thing the words are about. grown: how high the plants stand around them.
        /// brim: how far a hat reaches out beyond the head.</summary>
        internal void Converse(Transform partner, Vector3 face, float faceYaw, float awayYaw, float grown, float brim = 0f)
        {
            m_Brim = brim;
            bool fresh = m_TalkLeft <= 0f || partner != m_Partner;
            m_Partner = partner;
            m_Face = face;
            if (fresh) { m_TalkHand = 0f; m_TalkAgain = m_TalkCut = false; Search(); }
            m_FaceYaw = faceYaw;
            m_AwayYaw = awayYaw;
            m_Grown = grown;
            m_TalkLeft = 0.9f; // long enough for the next line
        }

        void Search() { Gather((Subject.Feet + m_Face) * 0.5f, m_Partner); m_TalkNext = 0; m_TalkBest = float.MinValue; m_TalkReady = false; m_TalkGo = 0f; }

        Vector3 Mine => Player.Exists && Player.Current.Head != null ? Player.Current.Head.position + Vector3.up * 0.04f : Subject.Feet + Vector3.up * 1.25f;
        float TalkHigh => Mathf.Clamp((m_Face.y + Mine.y) * 0.5f - 0.16f - Subject.Feet.y, 0.7f, 1.7f);
        Vector3 HalfWay => Vector3.ClampMagnitude(RigMath.Flat(m_Face - Subject.Feet) * 0.5f, 1.1f);

        /// <summary>True while a talk decides where the view goes.</summary>
        bool Talk(float dt, float turned)
        {
            if (m_TalkLeft <= 0f) return false;
            m_TalkLeft -= dt;
            if (m_TalkCut && (m_TalkLeft <= 0f || Subject.Steered)) { m_TalkCut = false; m_Cut |= m_TalkLeft <= 0f && Comfort.CalmCamera; } // back as it came, but whoever walks off just walks off
            if (Comfort.CalmCamera && m_TalkLeft <= 0f) return true;
            if (!Subject.Steered || Comfort.CalmCamera) m_TalkHand += turned;
            if (Subject.Steered)
            {
                m_TalkNext = -1;
                m_TalkAgain = true;
                return false;
            }
            if (m_TalkNext < 0)
            {
                if (Comfort.CalmCamera && m_PointSpeed.sqrMagnitude > 0.02f) return true;
                Search();
            }
            m_ShowLeft = m_GiveLeft = m_CloseLeft = 0f;
            if (m_TalkHand > 4f) return true; // the player looks around: from here on the view is theirs
            if (Comfort.CalmCamera && m_TalkReady) return true; // one decision per step, even if the speaker turns
            if (m_TalkReady && ((Subject.Feet - m_TalkFeet).sqrMagnitude > 0.3f || (m_Face - m_TalkFace).sqrMagnitude > 0.3f)) { m_TalkAgain = true; Search(); }
            for (int n = Mathf.CeilToInt(dt * 800f); n > 0 && m_TalkNext < Views; n--) Judge(m_TalkNext++);
            if (m_TalkNext < Views) return true;
            if (!m_TalkReady)
            {
                m_TalkReady = true;
                m_TalkFeet = Subject.Feet;
                m_TalkFace = m_Face;
                float best = m_TalkBest;
                if (best <= float.MinValue) { m_TalkYaw = m_Yaw; m_TalkPitch = 24f; m_TalkFar = 3f; }
                else if (m_TalkAgain || Comfort.CalmCamera)
                {
                    // Nobody wants to be swung round after every step, and some not at all: where both can be seen from here, the view stays.
                    float yaw = m_TalkYaw, pitch = m_TalkPitch, far = m_TalkFar;
                    m_TalkBest = float.MinValue;
                    Judge(m_Yaw, m_Pitch, true);
                    if (m_TalkBest < best - 1.3f || m_TalkBest < 2.6f) { m_TalkYaw = yaw; m_TalkPitch = pitch; m_TalkFar = far; }
                    else if (Comfort.CalmCamera) return true;
                    m_TalkBest = best;
                }
                if (Comfort.CalmCamera)
                {
                    if (best > float.MinValue) { m_TalkCut = true; CutTo(m_TalkYaw, m_TalkPitch); }
                    return true;
                }
            }
            if (Comfort.CalmCamera) return true;
            m_TalkGo = Mathf.Min(1f, m_TalkGo + dt / 0.35f);
            m_TurnYaw = Mathf.Clamp(Mathf.DeltaAngle(m_Yaw, m_TalkYaw) * 3f, -110f, 110f) * m_TalkGo;
            m_TurnPitch = Mathf.Clamp((m_TalkPitch - m_Pitch) * 3f, -40f, 40f) * m_TalkGo;
            return true;
        }

        /// <summary>On the way round to that place a post may go by in front of the lens. Creeping in before it and out again would be worse.</summary>
        bool Passes(Vector3 from, Vector3 eye)
        {
            if (m_TalkLeft <= 0f || !m_TalkReady || m_TalkHand > 4f || Mathf.Abs(Mathf.DeltaAngle(m_Yaw, m_TalkYaw)) < 5f || Physics.CheckSphere(eye, 0.25f, Solid, QueryTriggerInteraction.Ignore)) return false;
            Vector3 way = eye - from;
            float far = way.magnitude;
            way /= far;
            bool a = Physics.Raycast(from, way, out RaycastHit front, far, Solid, QueryTriggerInteraction.Ignore), b = Physics.Raycast(eye, -way, out RaycastHit rear, far, Solid, QueryTriggerInteraction.Ignore);
            return a == b && (!a || far - front.distance - rear.distance < 0.5f); // a house has no rear side seen from within
        }

        float m_Fringe, m_FringeFar; // seconds for which the last answer still counts, or a row of scallops would make it flicker; and that answer
        int m_FringeStep;

        /// <summary>The edge of an awning right behind the head stops the ball, and so does a round wall beside the way, but they hide nobody: from the usual
        /// distance, or not much nearer, one sees the whole explorer. Then there is no reason to creep in. Tells how far away the eye may stand, 0: nowhere.</summary>
        float Fringe(Vector3 pivot, Vector3 back, float far, float room, float dt)
        {
            m_Fringe -= dt;
            if (room > (m_Fringe > 0f ? 2.8f : 1.4f) || Subject.State != MoveState.Ground && Subject.State != MoveState.Attached && Subject.State != MoveState.Air) return 0f;
            Vector3 feet = Subject.Feet, half = RigMath.Y(m_Yaw + m_Swing) * new Vector3(0.2f, 1f, 0f), other = RigMath.Y(m_Yaw + m_Swing) * new Vector3(-0.2f, 1f, 0f);
            if (m_Fringe <= 0f) m_FringeStep = 0;
            for (int i = m_FringeStep; i < 4; i++) // once nearer it stays there: hopping between two places would be worse
            {
                float k = far * (1f - 0.15f * i);
                if (k < Mathf.Max(room + 0.3f, 1.1f)) break;
                Vector3 eye = pivot + back * k;
                if (Physics.CheckSphere(eye, i == 0 ? 0.3f : 0.22f, Solid, QueryTriggerInteraction.Ignore) || eye.y < Lowest(eye)) continue;
                if (Physics.Linecast(feet + Vector3.up * 1.42f, eye, Solid, QueryTriggerInteraction.Ignore)) continue; // from inside of a cupboard one sees out, but nobody sees in
                if (!Sees(eye, feet + Vector3.up * 1.42f) || !Sees(eye, feet + half) || !Sees(eye, feet + other) || !Sees(eye, feet + Vector3.up * 0.45f)) continue;
                m_Fringe = 0.25f;
                m_FringeFar = k;
                m_FringeStep = i;
                break;
            }
            if (m_Fringe <= 0f) return 0f;
            float stay = Mathf.Min(m_FringeFar, far);
            if (Physics.CheckSphere(pivot + back * stay, 0.22f, Solid, QueryTriggerInteraction.Ignore)) m_Fringe = 0f; // it waits for something that hides, not inside of a wall
            return m_Fringe > 0f ? stay : 0f;
        }

        void Judge(int i)
        {
            Vector3 to = RigMath.Flat(m_Face - Subject.Feet);
            if (to.sqrMagnitude < 0.01f) return;
            float line = RigMath.Yaw(to), side = (Mathf.DeltaAngle(line, m_Yaw) < 0f) ^ ((i & 1) == 1) ? -1f : 1f;
            Judge(line + side * s_Angles[(i >> 1) % 8], s_Lifts[i / 16], false);
        }

        /// <summary>How well one sees both from there, and whether it is the best place so far. here: the view as it stands now, which may be tighter.</summary>
        void Judge(float yaw, float pitch, bool here)
        {
            Vector3 me = Mine;
            float high = TalkHigh;
            Quaternion look = RigMath.Ypr(yaw, pitch, 0f);
            Vector3 pivot = Shoulder(Subject.Feet + Vector3.up * high + HalfWay, high), back = look * Vector3.back;
            bool stays = here && Comfort.CalmCamera && m_Camera != null;
            float room = stays ? Mathf.Min(m_Reach, 3.5f) : Wide(pivot, back, 3.5f);
            if (room < (here ? 1.4f : 1.7f)) return;
            Vector3 eye = stays ? m_Last.At : pivot + back * room;
            if (stays) look = m_Last.Turn;
            if (Comfort.CalmCamera && m_Camera != null)
            {
                // A face needs room to turn, both in the picture we might keep and in the one we might cut to.
                const float margin = 0.07f;
                Quaternion inverse = Quaternion.Inverse(look);
                float limit = (1f - 2f * margin) * Mathf.Tan((stays ? m_Last.Fov : TalkFov) * 0.5f * Mathf.Deg2Rad);
                bool Outside(Vector3 p)
                {
                    Vector3 v = inverse * (p - eye);
                    return v.z < 0.3f || Mathf.Abs(v.x) > v.z * limit * m_Camera.aspect || Mathf.Abs(v.y) > v.z * limit;
                }
                if (Outside(m_Face) || Outside(me)) return;
            }
            if (eye.y < Lowest(eye) || Physics.CheckSphere(eye, 0.2f, Solid, QueryTriggerInteraction.Ignore)) return;
            Vector3 half = look * Vector3.right * 0.17f;
            Vector3 chin = Vector3.down * 0.17f; // a canvas or the back of a chair may leave only the hair to be seen
            float them = (Open(eye, m_Face, m_Grown) ? 1.1f : 0f) + (Open(eye, m_Face + chin, m_Grown) ? 0.9f : 0f) + (Open(eye, m_Face + half, m_Grown) ? 0.6f : 0f) + (Open(eye, m_Face - half, m_Grown) ? 0.6f : 0f);
            float mine = (Open(eye, me, m_Grown) ? 0.6f : 0f) + (Open(eye, me + chin, m_Grown) ? 0.5f : 0f) + (Open(eye, me + half, m_Grown) ? 0.3f : 0f) + (Open(eye, me - half, m_Grown) ? 0.3f : 0f);
            them *= RigMath.Smooth(0.24f, 0.46f, RigMath.Beside(eye, m_Face, Subject.Feet, me.y - Subject.Feet.y + 0.2f));
            mine *= RigMath.Smooth(0.16f + m_Brim, 0.40f + m_Brim, RigMath.Beside(eye, me, new Vector3(m_Face.x, m_Face.y - 1.2f, m_Face.z), 1.4f));
            if (stays && (mine <= 0f || them <= 0f)) return;
            float turned = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(m_FaceYaw, yaw + 180f)), Mathf.Abs(Mathf.DeltaAngle(m_AwayYaw, yaw + 180f)) - 25f); // 0: they look right into the lens
            float worth = them * (0.4f + 0.6f * RigMath.Smooth(110f, 45f, turned)) + mine;
            if (Island.Ready) worth -= 1.2f * Mathf.Max(Island.Height(eye.x, eye.z) + m_Grown + 0.45f - eye.y, 0f); // not from among the ears of corn
            worth -= VillagerSystem.Hiding(eye, m_Face, false) * 1.2f + (3.5f - room) * 0.4f + Mathf.Abs(pitch - 9f) * 0.012f + Mathf.Abs(Mathf.DeltaAngle(m_Yaw, yaw)) * 0.003f;
            if (worth + 1.6f <= m_TalkBest) return;
            for (int k = 1; k <= 4; k++) // and both down to the knees
            {
                Vector3 low = Vector3.down * (0.23f * k) + half * ((k & 1) == 1 ? 0.8f : -0.8f);
                if (Open(eye, m_Face + low, 0f)) worth += 0.2f;
                if (Open(eye, me + low, 0f)) worth += 0.2f;
            }
            if (worth <= m_TalkBest || (worth -= Crowd(eye, look, 2.3f, s_Rim.Length) * 0.9f) <= m_TalkBest) return;
            if ((worth -= Walled(eye, look, Mathf.Min(Vector3.Distance(eye, me), Vector3.Distance(eye, m_Face)) - 0.3f) * 1.8f) <= m_TalkBest) return;
            m_TalkBest = worth;
            m_TalkYaw = yaw;
            m_TalkPitch = pitch;
            m_TalkFar = room;
        }

        // ---------------------------------------------------------------- one who shows something
        static readonly float[] s_Further = { 0f, 14f, 28f }, s_Down = { 13f, 24f };

        /// <summary>From which side, how far round and from how high one sees the thing best.</summary>
        void ChooseShow(Vector3 to)
        {
            float line = RigMath.Yaw(to), off = Mathf.DeltaAngle(line, m_Yaw), best = float.MinValue, most = 0f, wide = m_ShowWish, before = m_ShowWay, need = m_ShowAt.y - Subject.Feet.y < 0.7f ? 0.68f : 0.5f; // over something low they bend down
            Wishes(out float far, out float high, out _);
            if (!Comfort.CalmCamera || m_CloseLeft <= 0f) high = m_High;
            Vector3 middle = m_Point + Vector3.up * high;
            m_ShowFrom = m_Point;
            Vector3 Eye(float yaw, float pitch, out float room)
            {
                Vector3 back = RigMath.Ypr(yaw, pitch, 0f) * Vector3.back, pivot = Shoulder(m_CloseLeft > 0f ? middle + Nearer(middle, yaw, pitch, high, far) : middle, high);
                return pivot + back * (room = Wide(pivot, back, far));
            }
            for (int i = 0; i < 12; i++)
            {
                float way = (i & 1) == 0 ? 1f : -1f, side = wide + s_Further[(i >> 1) % 3], pitch = Mathf.Max(m_Pitch, s_Down[i / 6]), yaw = line + way * side;
                if (Mathf.DeltaAngle(m_Yaw, yaw) * way < 0f) yaw = m_Yaw; // already further round: the view will stay there, so that is the place to judge
                Quaternion look = RigMath.Ypr(yaw, pitch, 0f);
                Vector3 eye = Eye(yaw, pitch, out float room), p = Vector3.MoveTowards(m_ShowAt, eye, 0.35f);
                float worth = room * 0.3f + (Sees(eye, p) ? 1f : 0f) + 1.4f * RigMath.Smooth(0.15f, need, RigMath.Beside(eye, m_ShowAt, Subject.Feet, 1.5f));
                worth -= Crowd(eye, look, 1.8f) * 0.4f + VillagerSystem.Hiding(eye, m_ShowAt) * 1.2f + s_Further[(i >> 1) % 3] * 0.008f + (pitch - m_Pitch) * 0.008f + Mathf.Abs(Mathf.DeltaAngle(yaw, m_Yaw)) * 0.004f + Mathf.Max(Lowest(eye) - eye.y, 0f);
                worth -= 3f * RigMath.Smooth(1.1f, 0.5f, room); // from inside of the explorer's head one sees the thing very well, too
                if (way * off >= 0f) worth += 0.1f;
                if (way == before) worth += 0.3f; // not to and fro
                if (m_ShowWish > 90f) worth -= 0.8f * way * Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, to), m_ShowAt - Subject.Feet)); // from the front, the hand that holds it is the nearer one
                if (worth <= best) continue;
                Eye(m_Yaw + Mathf.DeltaAngle(m_Yaw, yaw) * 0.55f, pitch, out float between); // on the way there it must not get tight either
                worth -= 1.5f * RigMath.Smooth(1.1f, 0.6f, between);
                if (worth <= best) continue;
                best = worth;
                m_ShowWay = way;
                m_ShowSide = side;
                m_ShowPitch = pitch;
                most = room;
            }
            if (most < 0.8f) m_ShowBlocked = true; // no room for the eye on either side: then the view stays as it is
        }
        float m_ShowPitch = 13f;
        Vector3 m_ShowFrom; // where the explorer stood when the side was chosen
    }
}
