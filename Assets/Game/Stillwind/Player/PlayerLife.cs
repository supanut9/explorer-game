using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Stillwind
{
    /// <summary>What the explorer does without being asked: catches the rain, rubs cold hands, looks after birds, runs out of breath, drips
    /// after a swim and sits down when a rest gets long. Only the body shows it. The motor never hears of it, so it costs nobody a jump.</summary>
    sealed class PlayerLife
    {
        const float SitsAfter = 80f;
        static readonly int s_Sun = Shader.PropertyToID("_SwSunDir");

        readonly PlayerMotor m_Motor;
        readonly PlayerHands m_Hands;
        readonly PlayerFeel m_Feel;
        readonly Func<string> m_Suggest;
        HumanRig m_Rig;

        float m_Effort, m_Calm, m_Still;          // how much running is in the legs; seconds of doing little, and nothing
        float m_ProbeIn, m_PlaceIn;
        bool m_Narrow, m_Roof, m_Cold;
        float m_HourWas, m_Wet, m_DripIn, m_Ashore = -1f, m_ShakeLeft;

        public PlayerLife(PlayerMotor motor, PlayerHands hands, PlayerFeel feel)
        {
            m_Motor = motor;
            m_Hands = hands;
            m_Feel = feel;
            m_Suggest = Suggest;
        }

        /// <summary>The body all this shows on. It starts rested and dry.</summary>
        public void Use(HumanRig rig)
        {
            m_Rig = rig;
            rig.Suggest = m_Suggest;
            m_Wet = 0f;
            Forget();
        }

        /// <summary>Somewhere else all of a sudden.</summary>
        public void Forget()
        {
            m_Effort = m_Calm = m_Still = m_ProbeIn = m_PlaceIn = m_SeeLeft = m_ShakeLeft = 0f;
            m_Ashore = -1f;
            m_Narrow = false;
            if (!Game.Playing) m_Wet = 0f; // another journey. Who is fished out of the water stays wet
        }

        public void Tick(float dt, bool steered)
        {
            MoveState state = m_Motor.State;
            bool ground = state == MoveState.Ground && !m_Motor.Sliding, busy = m_Hands.Busy, film = Game.Mode == GameMode.Film;
            float speed = RigMath.Flat(m_Motor.Velocity).magnitude;
            bool calm = Game.Playing && !steered && !busy && speed < 0.3f;
            m_Calm = calm && (ground || state == MoveState.Attached) ? m_Calm + dt : 0f;
            m_Still = calm && ground && m_Hands.Held == null ? m_Still + dt : 0f;
            if (m_Calm <= 0f) m_SeeLeft = 0f;

            // about nine seconds of sprinting take the breath away
            float work = ground && speed > 0.5f * (m_Feel.run + m_Feel.sprint) ? 1f / 9f : state == MoveState.Swim && speed > 0.8f * m_Feel.crawl ? 1f / 22f : speed > 3.5f ? -1f / 16f : -1f / 7f;
            m_Effort = Mathf.Clamp01(m_Effort + work * dt);
            m_Rig.Winded = film ? 0f : RigMath.Smooth(0.5f, 1f, m_Effort) * (busy || m_Hands.Sitting ? 0.4f : 1f);

            Feel(dt, ground);
            m_Rig.Balance = m_Narrow && ground && !film && !busy && !m_Hands.Sitting ? 1f : 0f;
            m_Rig.Restless = m_Cold || Weather.Rain > 0.15f && !m_Roof ? 1.5f : 1f;
            Drip(dt, state, ground && calm);

            if (m_Still < SitsAfter || m_Hands.Sitting) return;
            m_Still = SitsAfter - 15f;
            if (Inviting) m_Hands.Emote("sit");
        }

        /// <summary>Looks around now and then: an edge on either side, a roof above, snow.</summary>
        void Feel(float dt, bool ground)
        {
            Vector3 feet = m_Motor.Position;
            if ((m_ProbeIn -= dt) <= 0f)
            {
                m_ProbeIn = 0.1f;
                Vector3 side = RigMath.Heading(m_Motor.Yaw + 90f) * 0.42f;
                m_Narrow = ground && m_Motor.Floor.Collider != null && PlayerBody.Air(feet + side, 1.2f, out _) > 0.7f && PlayerBody.Air(feet - side, 1.2f, out _) > 0.7f;
            }
            if ((m_PlaceIn -= dt) > 0f) return;
            m_PlaceIn = 1f;
            m_Roof = Physics.Raycast(feet + Vector3.up * 1.6f, Vector3.up, 14f, 1, QueryTriggerInteraction.Ignore);
            m_Cold = !m_Roof && (Weather.Snowfall > 0.15f || Island.Ready && Island.BiomeAt(feet) == Biome.Snow);
        }

        /// <summary>Level, dry, warm and not on something that moves.</summary>
        bool Inviting => m_Motor.Floor.Normal.y > 0.94f && m_Motor.Frame.sqrMagnitude < 0.01f && m_Motor.Wading < 0.01f && !m_Narrow && !m_Cold && (m_Roof || Weather.Wetness < 0.3f);

        // ---------------------------------------------------------------- small movements for the place and the weather
        string Suggest()
        {
            if (!Game.Playing || m_Motor.State != MoveState.Ground) return null;
            float r = Random.value;
            if (Weather.Rain > 0.15f && !m_Roof) return r < 0.6f ? "rain" : r < 0.75f ? "shiver" : null;
            if (m_Cold) return r < 0.45f ? "rub" : r < 0.75f ? "shiver" : r < 0.9f && Weather.Snowfall > 0.15f ? "rain" : null; // snowflakes are caught the same way
            if (m_Wet > 0.4f) return r < 0.5f ? "shiver" : null;
            if (r < 0.55f && Dazzled) return "shade";
            return Clock.IsNight && r < 0.35f ? "yawn" : null;
        }

        /// <summary>The sun stands low, right ahead, and nothing hides it.</summary>
        bool Dazzled
        {
            get
            {
                Vector3 sun = Shader.GetGlobalVector(s_Sun);
                if (Clock.Daylight < 0.1f || Weather.Clouds > 0.7f || sun.y < 0.04f || sun.y > 0.46f) return false;
                return Mathf.Abs(Mathf.DeltaAngle(m_Motor.Yaw, RigMath.Yaw(sun))) < 55f && !Physics.Raycast(m_Rig.HeadPosition + RigMath.Flat(sun) * 0.3f, sun, 50f, 1, QueryTriggerInteraction.Ignore);
            }
        }

        // ---------------------------------------------------------------- birds and the whale
        float m_SeeLeft, m_SeeIn;
        Animal m_Bird; // null while it is the whale

        /// <summary>Something in the sky that is worth a look, once nothing else is going on.</summary>
        public bool Watching(float dt, out Vector3 point)
        {
            if (m_SeeLeft > 0f)
            {
                m_SeeLeft -= dt;
                if ((m_Bird != null ? Flies(m_Bird, out point) : Whale(out point)) && m_SeeLeft > 0f) return true;
                m_SeeLeft = 0f;
                m_SeeIn = Random.Range(8f, 20f);
                return false;
            }
            point = default;
            if (m_Calm < 3f || (m_SeeIn -= dt) > 0f) return false;
            m_SeeIn = 1.5f;
            m_Bird = null;
            if (Whale(out point)) { m_SeeLeft = Random.Range(5f, 9f); return true; }
            if (WildlifeSystem.Current == null) return false;
            var all = WildlifeSystem.Current.Animals;
            float near = 42f * 42f;
            for (int i = 0; i < all.Count; i++)
            {
                Animal a = all[i];
                if (!(a is Bird) || !Flies(a, out Vector3 at)) continue;
                float d = (at - m_Motor.Position).sqrMagnitude;
                if (d >= near) continue;
                near = d;
                m_Bird = a;
                point = at;
            }
            if (m_Bird == null) return false;
            m_SeeLeft = Random.Range(2.5f, 5.5f);
            return true;
        }

        bool Flies(Animal a, out Vector3 at) { at = a.Position; return a.Present && Ahead(at, 3f, 60f); }

        bool Whale(out Vector3 at)
        {
            SkyWhale whale = SkyWhale.Current;
            Transform body = whale != null && !SkyWhale.Ridden && whale.Now != SkyWhale.Doing.Asleep ? whale.Body : null; // asleep it is a rock like any other
            at = body != null ? body.position : default;
            return body != null && Ahead(at, 14f, 320f);
        }

        bool Ahead(Vector3 at, float above, float far)
        {
            Vector3 d = at - m_Motor.Position;
            return d.y > above && d.sqrMagnitude < far * far && Mathf.Abs(Mathf.DeltaAngle(m_Motor.Yaw, RigMath.Yaw(d))) < 95f;
        }

        // ---------------------------------------------------------------- wet through
        void Drip(float dt, MoveState state, bool resting)
        {
            bool water = state == MoveState.Swim || state == MoveState.Attached && WaterSurface.Depth(m_Motor.Position) > 0.9f; // or pulled through it
            if (water)
            {
                m_Wet = RigMath.To(m_Wet, 1f, 0.4f, dt);
                m_Ashore = 0f;
            }
            else
            {
                float rain = m_Roof ? 0f : 0.55f * Weather.Rain;
                float hours = Mathf.Repeat(Clock.Real - m_HourWas + 24f, 24f); // on a bench the hours fly
                m_Wet = m_Wet < rain ? Mathf.MoveTowards(m_Wet, rain, dt / 30f) : Mathf.Max(m_Wet - Mathf.Max(dt / 45f, hours < 12f ? hours * 1.2f : 0f), 0f);
            }
            m_HourWas = Clock.Real;
            m_Rig.Wet = m_Wet;
            if (water || !Game.Playing) return;

            // out of the water and standing about: shake it off
            if (m_Ashore >= 0f && m_Motor.Wading < 0.05f && m_Hands.Held == null)
            {
                m_Ashore = resting ? m_Ashore + dt : 0f;
                if (m_Ashore > 0.7f && !m_Rig.Gesturing && m_Wet > 0.5f) { m_Rig.Gesture("dry"); m_ShakeLeft = 0.75f; m_Ashore = -1f; }
                else if (m_Wet <= 0.5f) m_Ashore = -1f;
            }
            m_DripIn -= dt;
            if (m_ShakeLeft > 0f)
            {
                m_ShakeLeft -= dt;
                if (!m_Rig.Gesturing) m_ShakeLeft = 0f; // walked on
                if (m_ShakeLeft > 0.5f || m_DripIn > 0f) return;
                m_DripIn = 0.16f;
                m_Wet *= 0.85f;
                Fx.Play(FxKind.Splash, m_Rig.HeadPosition, Vector3.up * 0.6f + Random.insideUnitSphere, 0.32f);
                Sfx.Play("splash_small", m_Rig.HeadPosition, 0.10f, Random.Range(1.4f, 1.7f), 14f);
                return;
            }
            if (m_Wet < 0.15f || m_DripIn > 0f || AtSea()) return;
            m_DripIn = Mathf.Lerp(1.3f, 0.16f, m_Wet) * Random.Range(0.6f, 1.4f);
            Vector3 from = Random.Range(0, 4) switch
            {
                0 => m_Rig.Palm(HumanRig.Left),
                1 => m_Rig.Palm(HumanRig.Right),
                2 => m_Rig.HeadPosition - RigMath.Heading(m_Motor.Yaw) * 0.12f,
                _ => m_Rig.HipsPosition
            };
            Fx.Play(FxKind.Splash, from, Vector3.down, 0.12f);
        }

        /// <summary>In the water, or carried just above it: a dolphin is so fast that drops would hang in the air as white lines.</summary>
        bool AtSea()
        {
            if (m_Motor.State != MoveState.Swim && m_Motor.State != MoveState.Attached) return false;
            Vector3 p = m_Rig.HipsPosition;
            return WaterSurface.TryGet(p, out float level, out _) && p.y < level + 3.5f && Island.Height(p) < level - 0.8f;
        }
    }
}
