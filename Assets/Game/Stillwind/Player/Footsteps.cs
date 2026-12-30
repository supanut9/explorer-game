using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What the world hears and sees of the player's feet: steps, dust, prints, bent grass, splashes, landings, and the
    /// wind and cloth of the glider.</summary>
    sealed class Footsteps
    {
        static readonly string[] s_Sound = { "foot_grass", "foot_dirt", "foot_sand", "foot_stone", "foot_snow", "foot_wood", "foot_water", "foot_grass" }; // by GroundKind
        static readonly string[] s_Soft = { "floating", "haystack", "mushroom", "whale", "tent", "hammock", "sack", "lily", "moss" };
        static readonly string[] s_Stone = { "stone", "rock", "boulder", "cliff", "ruin", "stair", "sluice", "lighthouse", "shrine", "compass", "cairn", "sea_", "spring", "brazier", "pebble", "crystal", "wall", "tower", "plaza", "cobble", "well" };
        static readonly string[] s_Wood = { "pier", "dock", "deck", "bridge", "plank", "wood", "boat", "raft", "house", "home", "mill", "stall", "gazebo", "gate", "crate", "barrel", "bench", "table", "stool", "chest", "cart", "fence", "log", "stump", "drift", "tree", "trunk", "branch", "swing", "sign", "capstan", "marimba", "barrow", "floor" };
        const byte Unknown = 255;
        static readonly Dictionary<Collider, byte> s_Known = new Dictionary<Collider, byte>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Known.Clear(); Fell = null; }

        readonly PlayerMotor m_Motor;
        readonly Transform m_Follow;
        float m_Puff, m_Skim, m_Wake;

        public Footsteps(PlayerMotor motor, Transform follow) { m_Motor = motor; m_Follow = follow; }

        // ---------------------------------------------------------------- the ground
        /// <summary>What a foot stands on. c may be null for the open island.</summary>
        public static GroundKind Surface(Vector3 p, Collider c)
        {
            byte k = Unknown;
            if (c != null && !s_Known.TryGetValue(c, out k))
            {
                if (s_Known.Count > 400) s_Known.Clear();
                s_Known[c] = k = Recognise(c.transform);
            }
            if (k != Unknown) return (GroundKind)k;
            if (!Island.Ready) return c != null ? GroundKind.Wood : GroundKind.Grass;
            if (c != null && p.y > Island.Height(p.x, p.z) + 0.3f) return GroundKind.Wood; // something built
            GroundKind g = Island.Surface(p.x, p.z);
            if (g == GroundKind.Dirt && p.y < 2.1f && Island.BiomeAt(p) == Biome.Beach) return GroundKind.Sand; // over the beach the way is trodden sand
            return g == GroundKind.Water ? GroundKind.Sand : g; // the bed of a river
        }

        /// <summary>By the name of the thing or of what it is part of, then by its material.</summary>
        static byte Recognise(Transform t)
        {
            Transform up = t;
            for (int i = 0; i < 5 && up != null; i++, up = up.parent)
            {
                byte k = ByName(up.name);
                if (k != Unknown) return k;
            }
            Renderer r = t.GetComponentInParent<Renderer>();
            Material m = r != null ? r.sharedMaterial : null;
            return m != null ? ByName(m.name) : Unknown;
        }

        static byte ByName(string name)
        {
            name = name.ToLowerInvariant();
            foreach (string s in s_Soft) if (name.Contains(s)) return (byte)GroundKind.Grass;
            foreach (string s in s_Stone) if (name.Contains(s)) return (byte)GroundKind.Stone;
            foreach (string s in s_Wood) if (name.Contains(s)) return (byte)GroundKind.Wood;
            return name.Contains("snow") ? (byte)GroundKind.Snow : name.Contains("sand") ? (byte)GroundKind.Sand : Unknown;
        }

        GroundKind Here(Vector3 p)
        {
            if (m_Motor.Wading > 0.04f) return GroundKind.Water;
            bool hit = Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out RaycastHit h, 0.6f, 1, QueryTriggerInteraction.Ignore);
            return Surface(p, !hit ? m_Motor.Floor.Collider : PlayerBody.Buried(h.point) ? null : h.collider);
        }

        // ---------------------------------------------------------------- steps
        /// <summary>Somebody's boot has just come down here, pointing along this yaw. For whatever lies on the floor.</summary>
        internal static event System.Action<Vector3, float> Fell;

        public void Step(Vector3 p, float force)
        {
            Fell?.Invoke(p, m_Motor.Yaw);
            float speed = RigMath.Flat(m_Motor.Velocity).magnitude, pace = Mathf.Clamp01(speed / 7.6f);
            GroundKind g = Here(p);
            Sound(g, p, Mathf.Lerp(0.30f, 0.72f, pace) * (0.72f + 0.28f * force), 1f + 0.05f * pace);
            Vector3 way = RigMath.Heading(m_Motor.Yaw), kick = Vector3.up * 0.5f - way * 0.8f;
            Print(g, p, 0.6f + 0.4f * pace);
            switch (g)
            {
                case GroundKind.Water:
                    var top = new Vector3(p.x, p.y + m_Motor.Wading, p.z);
                    Fx.Ripple(top, 0.35f + 0.45f * pace, 0.45f + 0.5f * pace);
                    if (speed > 1.2f) Fx.Play(FxKind.Splash, top, Vector3.up + way * 0.5f, 0.35f + 0.55f * pace);
                    break;
                case GroundKind.Sand: if (speed > 1.5f) Fx.Play(FxKind.Sand, p, kick, 0.35f + 0.5f * pace); break;
                case GroundKind.Snow: Fx.Play(FxKind.Snow, p, kick, 0.3f + 0.5f * pace); break;
                case GroundKind.Leaves: if (speed > 1.5f) Fx.Play(FxKind.Leaves, p, kick, 0.3f + 0.4f * pace); break;
                case GroundKind.Grass: if (speed > 5.6f) Fx.Play(FxKind.Grass, p, kick, 0.45f); break;
                default: if (speed > 3f && !Wet) Fx.Play(FxKind.Dust, p, kick, g == GroundKind.Dirt ? 0.35f + 0.55f * pace : 0.25f + 0.3f * pace, DustOf(g)); break;
            }
        }

        static bool Wet => Weather.Wetness > 0.35f;

        /// <summary>Dust has the colour of the ground it comes from. Stone and boards have little of it.</summary>
        static Color DustOf(GroundKind g) => g == GroundKind.Stone ? new Color(1.02f, 1.10f, 1.24f, 0.55f) : g == GroundKind.Wood ? new Color(1f, 1f, 1.05f, 0.45f) : Color.white;

        void Sound(GroundKind g, Vector3 p, float volume, float pitch) => Sfx.Play(s_Sound[(int)g & 7], p, volume, pitch * Random.Range(0.94f, 1.07f), 22f);

        void Print(GroundKind g, Vector3 p, float strength)
        {
            bool soft = g == GroundKind.Sand || g == GroundKind.Snow;
            if (soft) TrampleMap.Stamp(p, 0.19f, strength, 1f, RigMath.Heading(m_Motor.Yaw)); // a boot print that points where the boot went
            else if (g == GroundKind.Grass || g == GroundKind.Leaves || g == GroundKind.Dirt) Fx.Trample(p, 0.24f, strength, 0f);
        }

        // ---------------------------------------------------------------- jumping and landing
        public void Jump()
        {
            Vector3 p = m_Motor.Position;
            Sfx.Play("jump_cloth", p + Vector3.up, 0.42f, Random.Range(0.95f, 1.08f), 20f);
            GroundKind g = Here(p);
            Sound(g, p, 0.3f, 1.08f);
            if (g == GroundKind.Dirt && !Wet) Fx.Play(FxKind.Dust, p, Vector3.up, 0.5f);
        }

        public void Land(float speed)
        {
            Vector3 p = m_Motor.Position;
            GroundKind g = Here(p);
            float hard = Mathf.InverseLerp(2f, 16f, speed);
            if (speed < 1.2f) { Sound(g, p, 0.25f, 1f); return; }
            Sfx.Play(speed > 12f ? "land_hard" : "land_soft", p, Mathf.Lerp(0.28f, 0.85f, hard), Random.Range(0.96f, 1.05f), 30f);
            Sound(g, p, Mathf.Lerp(0.3f, 0.7f, hard), 0.94f);
            Print(g, p + RigMath.Heading(m_Motor.Yaw + 90f) * 0.09f, 1f);
            Print(g, p - RigMath.Heading(m_Motor.Yaw + 90f) * 0.09f, 1f);
            if (speed < 4f) return;
            FxKind k = g == GroundKind.Water ? FxKind.Splash : g == GroundKind.Sand ? FxKind.Sand : g == GroundKind.Snow ? FxKind.Snow : g == GroundKind.Grass ? FxKind.Grass : g == GroundKind.Leaves ? FxKind.Leaves : FxKind.Dust;
            Color tint = k == FxKind.Dust ? DustOf(g) : Color.white;
            Fx.Play(k, p + Vector3.up * (0.04f + m_Motor.Wading), Vector3.up, 0.5f + 0.8f * hard, tint);
            if (speed > 14f)
            {
                // from high up it flies to both sides
                Vector3 side = RigMath.Heading(m_Motor.Yaw + 90f);
                Fx.Play(k, p + side * 0.3f + Vector3.up * (0.04f + m_Motor.Wading), side + Vector3.up * 0.4f, 0.8f, tint);
                Fx.Play(k, p - side * 0.3f + Vector3.up * (0.04f + m_Motor.Wading), Vector3.up * 0.4f - side, 0.8f, tint);
            }
            if (g == GroundKind.Grass || g == GroundKind.Leaves) Fx.Trample(p, 0.45f + 0.5f * hard, 1f);
            if (g == GroundKind.Water) Fx.Ripple(p + Vector3.up * m_Motor.Wading, 0.9f, 1f);
        }

        public void Skid()
        {
            Sound(Here(m_Motor.Position), m_Motor.Position, 0.5f, 0.82f);
            m_Puff = 0f;
        }

        public void Bump(Vector3 at)
        {
            Sfx.Play("land_soft", at, 0.7f, 0.9f, 30f);
            Fx.Play(FxKind.Dust, at, Vector3.up, 0.6f);
        }

        // ---------------------------------------------------------------- water
        public void Enter(float speed)
        {
            Vector3 top = m_Motor.Position;
            top.y = m_Motor.Surface;
            if (speed < 1f) { Fx.Ripple(top, 0.7f, 0.5f); return; } // just waded in
            bool big = speed > 7f;
            Sfx.Play(big ? "splash_big" : "splash_small", top, Mathf.Lerp(0.4f, 0.95f, speed / 14f), Random.Range(0.95f, 1.06f), 45f);
            Fx.Play(big ? FxKind.SplashBig : FxKind.Splash, top, Vector3.up, Mathf.Lerp(0.8f, 1.6f, speed / 18f));
            Fx.Ripple(top, big ? 2.2f : 1.3f, 1f);
        }

        public void Leave()
        {
            Vector3 top = m_Motor.Position;
            top.y = m_Motor.Surface;
            Sfx.Play("splash_small", top, 0.4f, 1.1f, 25f);
            Fx.Play(FxKind.Splash, top, Vector3.up, 0.6f);
            Fx.Ripple(top, 0.9f, 0.7f);
        }

        public void Stroke(Vector3 hand)
        {
            float pace = Mathf.Clamp01(m_Motor.Stroke.magnitude / 2.9f);
            hand.y = m_Motor.Surface;
            Sfx.Play("swim_stroke", hand, 0.22f + 0.28f * pace, Random.Range(0.94f, 1.08f), 22f);
            Fx.Ripple(hand, 0.45f + 0.35f * pace, 0.5f + 0.3f * pace);
            if (pace > 0.65f) Fx.Play(FxKind.Splash, hand, Vector3.up + RigMath.Heading(m_Motor.Yaw), 0.4f);
        }

        // ---------------------------------------------------------------- the glider
        public void Open()
        {
            Sfx.Play("glide_open", m_Follow.position + Vector3.up * 1.6f, 0.75f, Random.Range(0.97f, 1.04f), 40f);
        }

        public void Close()
        {
            Sfx.Play("glide_close", m_Follow.position + Vector3.up * 1.6f, 0.6f, Random.Range(0.97f, 1.04f), 30f);
        }

        // ---------------------------------------------------------------- what goes on between the steps
        public void Tick(float dt)
        {
            m_Puff -= dt;
            Vector3 p = m_Motor.Position;
            if ((m_Motor.Sliding || m_Motor.Skidding) && m_Puff <= 0f)
            {
                m_Puff = m_Motor.Sliding ? 0.09f : 0.05f;
                GroundKind g = Here(p);
                Fx.Play(g == GroundKind.Sand ? FxKind.Sand : g == GroundKind.Snow ? FxKind.Snow : g == GroundKind.Water ? FxKind.Splash : FxKind.Dust, p, Vector3.up * 0.6f - m_Motor.Velocity * 0.1f, 0.55f);
                if (m_Motor.Sliding) Sound(g, p, 0.22f, 0.72f);
            }
            if (m_Motor.State == MoveState.Swim)
            {
                m_Wake -= dt;
                if (m_Wake <= 0f)
                {
                    float pace = Mathf.Clamp01(m_Motor.Stroke.magnitude / 2.9f);
                    m_Wake = Mathf.Lerp(0.85f, 0.32f, pace);
                    Fx.Ripple(new Vector3(p.x, m_Motor.Surface, p.z), 0.5f + 0.4f * pace, 0.25f + 0.4f * pace);
                }
            }
            if (m_Motor.State != MoveState.Glide) return;
            // low over the sea the toes draw a line into the water
            m_Skim -= dt;
            if (m_Skim > 0f || m_Motor.Clearance > 0.9f || WaterSurface.Depth(p + Vector3.down * 0.9f) <= 0f) return;
            m_Skim = 0.09f;
            p.y += WaterSurface.Depth(p);
            Fx.Ripple(p, 0.4f, 0.6f);
            if (m_Motor.Clearance < 0.45f) Fx.Play(FxKind.Splash, p, Vector3.up - RigMath.Heading(m_Motor.Yaw), 0.35f);
        }
    }
}
