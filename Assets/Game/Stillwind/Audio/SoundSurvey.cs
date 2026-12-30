using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What lies around the listener: which kinds of land, how high up we are, and where water can be heard from.
    /// Looks in one of eight directions per frame, so the whole survey costs a few microseconds.</summary>
    sealed class SoundSurvey
    {
        /// <summary>A stretch of water. Way points to it on the ground; its length is 1 when it lies to one side and 0 when it is all around.</summary>
        public struct Spot { public float Distance; public Vector3 Way; }

        public const float Far = 1000f;
        const int Ways = 8, Biomes = 11;
        static readonly float[] s_Rings = { 6f, 14f, 28f, 50f, 90f, 150f };
        static readonly Vector3[] s_Way = MakeWays();
        static readonly string[] s_Needed = { "plaza", "cherry", "lake_centre", "windmill", "giant_tree", "viewpoint", "lighthouse", "hot_spring" }; // Island asks for these by name

        readonly float[] m_Share = new float[Biomes], m_Raw = new float[Biomes];
        readonly float[] m_ShoreAt = new float[Ways], m_LakeAt = new float[Ways], m_SeaAt = new float[Ways];
        readonly Biome[] m_Near = new Biome[Ways], m_Wide = new Biome[Ways];
        IslandData m_Data;
        Vector3 m_Last, m_LakeCentre, m_FallsAt, m_RuinsAt;
        bool m_HasFalls, m_HasRuins;
        int m_Next, m_Stretch;
        float m_Search;

        /// <summary>The line where sea and land meet.</summary>
        public Spot Shore { get; private set; }
        public Spot Lake { get; private set; }
        public Spot River { get; private set; }
        public Spot Falls { get; private set; }
        /// <summary>0 inland, 1 with nothing but sea in sight.</summary>
        public float SeaShare { get; private set; }
        /// <summary>Metres above the ground or the sea.</summary>
        public float Above { get; private set; }
        /// <summary>Metres to the mossy ruins, the one place with walls all round.</summary>
        public float RuinsDistance { get; private set; } = Far;

        /// <summary>True when there is a complete island to ask about.</summary>
        public bool Mapped { get; private set; }

        public float Share(Biome b) => m_Share[(int)b];

        static Vector3[] MakeWays()
        {
            var ways = new Vector3[Ways];
            for (int i = 0; i < Ways; i++)
            {
                float a = i * Mathf.PI * 2f / Ways;
                ways[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            return ways;
        }

        public void Look(Vector3 ear, float dt)
        {
            bool jumped = (ear - m_Last).sqrMagnitude > 30f * 30f;
            m_Last = ear;
            if (m_Data != Island.Data) { Learn(); jumped = true; }
            if (!Mapped) { Nowhere(); return; }

            float ground = Island.Height(ear.x, ear.z);
            Above = ear.y - Mathf.Max(ground, OnLake(ear.x, ear.z, ground) ? m_Data.lakeLevel : 0f);
            if (jumped) for (int i = 0; i < Ways; i++) Scan(ear, ground, i);
            else { Scan(ear, ground, m_Next); m_Next = (m_Next + 1) % Ways; }

            Gather(ear, jumped ? 1f : 1f - Mathf.Exp(-dt / 1.2f));
            Shore = Nearest(m_ShoreAt, ear.y);
            Lake = Nearest(m_LakeAt, ear.y - m_Data.lakeLevel);
            m_Search -= dt;
            River = AlongRiver(ear, jumped || m_Search <= 0f);
            if (m_Search <= 0f) m_Search = 0.125f;
            Falls = m_HasFalls ? Toward(m_FallsAt, ear) : new Spot { Distance = Far };
            RuinsDistance = m_HasRuins ? Vector3.Distance(m_RuinsAt, ear) : Far;
        }

        /// <summary>No island loaded: a plain meadow, no water.</summary>
        void Nowhere()
        {
            Array.Clear(m_Share, 0, Biomes);
            m_Share[(int)Biome.Meadow] = 1f;
            Shore = Lake = River = Falls = new Spot { Distance = Far };
            SeaShare = 0f;
            Above = 2f;
            RuinsDistance = Far;
        }

        void Learn()
        {
            m_Data = Island.Data;
            Mapped = m_Data != null;
            foreach (var place in s_Needed) Mapped &= Island.HasPlace(place);
            if (!Mapped) return;
            m_LakeCentre = Island.Place("lake_centre");
            m_HasFalls = Island.HasPlace("waterfall");
            m_HasRuins = Island.HasPlace("ruins");
            if (m_HasFalls) m_FallsAt = Island.Place("waterfall") + Vector3.down * 4f; // half way down the drop
            if (m_HasRuins) m_RuinsAt = Island.Place("ruins");
        }

        bool OnLake(float x, float z, float ground)
        {
            if (ground >= m_Data.lakeLevel) return false;
            float lx = (x - m_LakeCentre.x) / 72f, lz = (z - m_LakeCentre.z) / 58f; // same oval as Island.WaterLevel
            return lx * lx + lz * lz < 1f;
        }

        void Scan(Vector3 ear, float ground, int way)
        {
            Vector3 d = s_Way[way];
            float level = m_Data.lakeLevel;
            bool atSea = ground < 0f, afloat = OnLake(ear.x, ear.z, ground);
            float shore = Far, lake = afloat ? 4f : Far, before = ground, at = 0f;
            int sea = 0;
            for (int i = 0; i < s_Rings.Length; i++)
            {
                float ring = s_Rings[i], x = ear.x + d.x * ring, z = ear.z + d.z * ring, h = Island.Height(x, z);
                if (h < 0f) sea++;
                if (shore == Far && (h < 0f) != atSea) shore = Mathf.Lerp(at, ring, before / (before - h));
                if (lake == Far && OnLake(x, z, h)) lake = Mathf.Lerp(at, ring, before > level ? (before - level) / (before - h) : 0.5f);
                before = h;
                at = ring;
            }
            m_ShoreAt[way] = shore;
            m_LakeAt[way] = lake;
            m_SeaAt[way] = (float)sea / s_Rings.Length;
            m_Near[way] = Island.BiomeAt(ear + d * 12f);
            m_Wide[way] = Island.BiomeAt(ear + d * 38f);
        }

        void Gather(Vector3 ear, float pace)
        {
            Array.Clear(m_Raw, 0, Biomes);
            m_Raw[(int)Island.BiomeAt(ear)] += 2f;
            float sea = 0f;
            for (int i = 0; i < Ways; i++)
            {
                m_Raw[(int)m_Near[i]] += 1f;
                m_Raw[(int)m_Wide[i]] += 0.4f;
                sea += m_SeaAt[i];
            }
            const float total = 2f + Ways * 1.4f;
            for (int i = 0; i < Biomes; i++) m_Share[i] += (m_Raw[i] / total - m_Share[i]) * pace;
            SeaShare += (sea / Ways - SeaShare) * pace;
        }

        /// <summary>Closest point of a ring survey. Water on several sides cancels out, so a small islet has the sea all around it.</summary>
        static Spot Nearest(float[] at, float above)
        {
            float best = Far, sum = 0f;
            Vector3 way = Vector3.zero;
            for (int i = 0; i < Ways; i++)
            {
                if (at[i] >= Far) continue;
                float weight = 1f / (1f + at[i] * at[i] / 400f);
                best = Mathf.Min(best, at[i]);
                way += s_Way[i] * weight;
                sum += weight;
            }
            if (sum <= 0f) return new Spot { Distance = Far };
            return new Spot { Distance = Mathf.Sqrt(best * best + above * above), Way = way / sum };
        }

        // Searching all stretches takes a while, so that happens eight times a second; the exact spot on the closest ones is found every frame.
        Spot AlongRiver(Vector3 ear, bool search)
        {
            var r = m_Data.river;
            if (r == null || r.Length < 2) return new Spot { Distance = Far };
            int last = r.Length - 2;
            if (!search) return Closest(r, ear, Mathf.Max(m_Stretch - 1, 0), Mathf.Min(m_Stretch + 1, last));
            return Closest(r, ear, 0, last);
        }

        Spot Closest(IslandData.RiverPoint[] r, Vector3 ear, int from, int to)
        {
            var spot = new Spot { Distance = Far };
            for (int i = from; i <= to; i++)
            {
                Vector3 a = new Vector3(r[i].x, r[i].y, r[i].z), b = new Vector3(r[i + 1].x, r[i + 1].y, r[i + 1].z), ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(ear - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                Spot s = Toward(a + ab * t, ear);
                s.Distance = Mathf.Max(s.Distance - Mathf.Lerp(r[i].w, r[i + 1].w, t) * 0.4f, 0f); // measured from the bank
                if (s.Distance < spot.Distance) { spot = s; m_Stretch = i; }
            }
            return spot;
        }

        static Spot Toward(Vector3 point, Vector3 ear)
        {
            Vector3 way = point - ear;
            float distance = way.magnitude;
            way.y = 0f;
            float flat = way.magnitude;
            // right next to it there is no left or right any more
            return new Spot { Distance = distance, Way = flat > 0.01f ? way * (AudioMath.Ease(1f, 14f, flat) / flat) : Vector3.zero };
        }
    }
}
