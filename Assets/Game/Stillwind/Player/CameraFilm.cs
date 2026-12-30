using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>One picture: where the camera stands, which way it looks and how wide.</summary>
    struct CameraView
    {
        public Vector3 At;
        public Quaternion Turn;
        public float Fov;

        public static CameraView Mix(in CameraView a, in CameraView b, float t) =>
            new CameraView { At = Vector3.Lerp(a.At, b.At, t), Turn = Quaternion.Slerp(a.Turn, b.Turn, t), Fov = Mathf.Lerp(a.Fov, b.Fov, t) };
    }

    /// <summary>Plays short films: straight cuts between eased glides, a short dip to black on the way in and out. Holding the
    /// interact button ends one early. Films that overlap wait for each other.</summary>
    sealed class CameraFilm
    {
        sealed class Reel { public Shot[] Shots; public Action Done; }

        const float Dark = 0.22f, Light = 0.42f, SkipAfter = 0.7f;

        readonly Queue<Reel> m_Next = new Queue<Reel>();
        Reel m_Reel;
        int m_Shot;                       // -1 before the first cut
        float m_Time, m_Leave, m_End, m_Skip;
        bool m_Ending, m_Black, m_Let, m_Told, m_Handing;

        public bool Running => m_Reel != null;
        /// <summary>The explorer is not part of this shot.</summary>
        public bool Without { get; private set; }
        /// <summary>The last film ended close to where the player's own view is, so the camera can simply fly there.</summary>
        public bool Soft { get; private set; }

        /// <summary>dark: the screen is black already, so there is nothing to dip away from.</summary>
        public void Play(Shot[] shots, Action done, bool dark)
        {
            var reel = new Reel { Shots = shots, Done = done };
            if (Running) { m_Next.Enqueue(reel); return; }
            Load(reel, dark);
            Game.Enter(GameMode.Film);
        }

        void Load(Reel reel, bool cut)
        {
            m_Reel = reel;
            m_Shot = -1;
            m_Time = m_Skip = 0f;
            m_Ending = m_Let = m_Told = Soft = false;
            m_Leave = cut || Hud.Screen == null ? 0f : Dark;
            if (m_Leave > 0f) Veil(true, Dark);
        }

        void Veil(bool on, float seconds)
        {
            m_Black = on;
            Hud.Screen?.Fade(on ? 1f : 0f, seconds);
        }

        /// <summary>view comes in as the player's own picture and leaves as the film's. False while the film does not own the screen.</summary>
        public bool Tick(float dt, ref CameraView view)
        {
            if (!Running) return false;
            if (Game.Mode == GameMode.Film)
            {
                if (m_Leave > 0f)
                {
                    m_Leave -= dt;
                    if (m_Leave > 0f) return false;
                }
                m_Time += m_Shot < 0 ? 0f : dt;
                if (m_Shot < 0) Cut(0);
                while (!m_Ending && m_Time >= Length(m_Shot) && m_Shot + 1 < m_Reel.Shots.Length)
                {
                    m_Time -= Length(m_Shot);
                    Cut(m_Shot + 1);
                }
                if (m_Black && !m_Ending) Veil(false, Light);
                ReadSkip(dt);
                float left = m_Shot + 1 < m_Reel.Shots.Length ? 100f : Length(m_Shot) - m_Time;
                if (!m_Ending && (left <= Dark || m_Skip >= SkipAfter)) Close(left, view);
                if (m_Ending && (m_End -= dt) <= 0f) return Finish(ref view);
            }
            if (m_Shot < 0) return false;
            view = Picture(m_Reel.Shots[m_Shot], m_Time / Length(m_Shot));
            return true;
        }

        float Length(int shot) => Mathf.Max(m_Reel.Shots[shot].Seconds, 0.05f);

        void Cut(int shot)
        {
            m_Shot = shot;
            Shot s = m_Reel.Shots[shot];
            Without = s.Alone || s.Tidy && s.Track == null && EdgeCuts(s);
            if (!string.IsNullOrEmpty(s.Caption)) Hud.Screen?.Caption(s.Caption, Mathf.Max(s.Seconds - 0.8f, 1f));
        }

        // Half a head at the bottom of the picture looks like a mistake. True when that happens anywhere in this shot.
        static bool EdgeCuts(in Shot s)
        {
            if (!Player.Exists) return false;
            Vector3 feet = Player.Current.Position;
            float wide = Screen.width / (float)Mathf.Max(Screen.height, 1);
            for (int i = 0; i <= 8; i++)
            {
                CameraView v = Picture(s, i / 8f);
                Quaternion back = Quaternion.Inverse(v.Turn);
                Vector3 across = v.Turn * new Vector3(0.38f, 0f, 0f);
                float up = Mathf.Tan(v.Fov * 0.5f * Mathf.Deg2Rad), side = up * wide;
                int left = 0, right = 0, low = 0, high = 0, near = 0, seen = 0;
                for (int k = 0; k < 6; k++)
                {
                    Vector3 p = back * (feet + new Vector3(0f, k / 2 * 0.8f, 0f) + ((k & 1) == 0 ? -across : across) - v.At);
                    if (p.z < 0.4f) { near++; continue; }
                    float x = p.x / (p.z * side), y = p.y / (p.z * up);
                    if (x < -1f) left++; else if (x > 1f) right++; else if (y < -1f) low++; else if (y > 1f) high++; else if (Mathf.Abs(x) < 0.97f && Mathf.Abs(y) < 0.97f) seen++;
                }
                if (seen < 6 && left < 6 && right < 6 && low < 6 && high < 6 && near < 6) return true;
            }
            return false;
        }

        static CameraView Picture(in Shot s, float t)
        {
            t = Mathf.Clamp01(t);
            bool calm = Comfort.CalmCamera;
            float e = calm ? Still(s, t) : Mathf.Lerp(t, RigMath.Smooth01(t), 0.7f); // soft at both ends, never quite still
            Vector3 at = Vector3.Lerp(s.From, s.To, e), look = Vector3.Lerp(s.LookFrom, s.LookTo, e);
            if (s.Track != null)
            {
                look = s.Track.TransformPoint(look);
                if (s.Rides) at = s.Track.TransformPoint(at);
            }
            Vector3 way = look - at;
            if (way.sqrMagnitude < 1e-4f) way = Vector3.forward;
            float now = Time.time;
            Quaternion hand = calm ? Quaternion.identity : RigMath.Ypr(0.16f * RigMath.Drift(now * 0.6f, 1f), 0.12f * RigMath.Drift(now * 0.5f, 4f), 0.10f * RigMath.Drift(now * 0.4f, 7f));
            return new CameraView { At = at, Turn = Quaternion.LookRotation(way, Vector3.up) * hand, Fov = Mathf.Lerp(Lens(s.FovFrom), Lens(s.FovTo), e) };
        }

        /// <summary>For stomachs that take no view that moves by itself a film is a row of still pictures: the last one of a shot, and before it the first one when the two
        /// differ so much that the cut between them looks like one. What follows somebody stays in the middle.</summary>
        static float Still(in Shot s, float t)
        {
            if (s.Track != null) return 0.5f;
            if (s.Rest.HasValue) return s.Rest.Value;
            Vector3 from = s.LookFrom - s.From, to = s.LookTo - s.To;
            bool alike = Vector3.Angle(from, to) < 20f && (s.To - s.From).magnitude < 0.5f * Mathf.Min(from.magnitude, to.magnitude);
            return alike || s.Seconds < 3f || t >= 0.5f ? 1f : 0f;
        }

        static float Lens(float fov) => fov < 2f ? 50f : fov;

        /// <summary>The button may still be down from whatever started the film, so it has to come up once first.</summary>
        void ReadSkip(float dt)
        {
            bool held = GameInput.InteractHeld;
            if (!held) m_Let = true;
            m_Skip = held && m_Let ? m_Skip + dt : 0f;
            if (m_Told || m_Ending || !(held && m_Let || GameInput.JumpDown || GameInput.MoveValue.sqrMagnitude > 0.3f || GameInput.Pause != null && GameInput.Pause.WasPressedThisFrame())) return;
            m_Told = true;
            Hud.Screen?.Hint("Hold [Interact] to skip", 2.6f);
        }

        void Close(float left, in CameraView home)
        {
            m_Ending = true;
            CameraView last = Picture(m_Reel.Shots[m_Reel.Shots.Length - 1], 1f);
            Soft = !Comfort.CalmCamera && m_Next.Count == 0 && m_Skip < SkipAfter && (last.At - home.At).sqrMagnitude < 49f && Quaternion.Angle(last.Turn, home.Turn) < 55f;
            m_End = m_Skip >= SkipAfter || left > Dark ? Dark : Mathf.Max(left, 0.01f);
            if (!Soft) Veil(true, m_End);
            if (m_Skip >= SkipAfter) Hud.Screen?.Caption(null, 0f);
        }

        /// <summary>The curtain. Returns true when the next film already has the screen.</summary>
        bool Finish(ref CameraView view)
        {
            Reel old = m_Reel;
            m_Reel = null;
            if (m_Next.Count > 0)
            {
                Load(m_Next.Dequeue(), true);
                m_Black = true;
                m_Handing = true;
                old.Done?.Invoke();
                m_Handing = false;
                Game.Enter(GameMode.Film);
                Cut(0);
                view = Picture(m_Reel.Shots[0], 0f);
                return true;
            }
            if (m_Black) Veil(false, Light);
            Game.Enter(GameMode.Play);
            old.Done?.Invoke();
            return false;
        }

        /// <summary>Somebody else changed the mode: end now, and tell everybody who waits.</summary>
        public void ModeChanged(GameMode mode)
        {
            if (!Running || m_Handing || mode != GameMode.Title && mode != GameMode.Play) return;
            Reel old = m_Reel;
            m_Reel = null;
            Soft = false;
            if (m_Black && mode == GameMode.Play) Veil(false, Light);
            old.Done?.Invoke();
            for (int i = 0; i < 16 && m_Next.Count > 0; i++) m_Next.Dequeue().Done?.Invoke();
        }
    }
}
