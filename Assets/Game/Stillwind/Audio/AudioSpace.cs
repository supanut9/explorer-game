using UnityEngine;

namespace Stillwind
{
    /// <summary>A light sense of place: one shared reverb that is soft under trees, answers late in the mountains and close between stone walls.
    /// A furnished room only adds a little warmth. Open ground stays dry. Only world sounds pass through it, never music, ambience or menus.</summary>
    sealed class AudioSpace
    {
        /// <summary>Reverb settings in Unity's units: levels in hundredths of a decibel, times in seconds.</summary>
        readonly struct Room
        {
            public readonly int Level, High, Early, Late;
            public readonly float EarlyDelay, LateDelay, Decay, DecayHigh, Diffusion;

            public Room(int level, int high, int early, float earlyDelay, int late, float lateDelay, float decay, float decayHigh, float diffusion)
            {
                Level = level; High = high; Early = early; EarlyDelay = earlyDelay; Late = late; LateDelay = lateDelay;
                Decay = decay; DecayHigh = decayHigh; Diffusion = diffusion;
            }
        }

        const int None = -1, Trees = 0, Peaks = 1, Stone = 2, Indoors = 3;
        static readonly Room[] s_Rooms =
        {
            new Room(-1700, -2600, -2300, 0.045f, -500, 0.040f, 1.35f, 0.5f, 85f),  // trees: short, dull, spread out
            new Room(-1400, -2200, -1500, 0.240f, -900, 0.100f, 2.90f, 0.35f, 35f), // peaks: a gap, then the far wall answers
            new Room(-1500, -900, -900, 0.016f, -350, 0.022f, 1.60f, 0.62f, 90f),   // stone: close walls, a roof half gone
            new Room(-1100, -1500, -600, 0.006f, -700, 0.012f, 0.50f, 0.55f, 100f), // indoors: wood, wool and books swallow most of it
        };

        readonly AudioReverbZone m_Zone;
        int m_Room = None, m_Sent = int.MinValue;
        float m_Amount;

        public AudioSpace(Transform parent)
        {
            var place = new GameObject("Space");
            place.transform.SetParent(parent, false);
            m_Zone = place.AddComponent<AudioReverbZone>();
            m_Zone.minDistance = 4000f; // the whole island, always at full effect
            m_Zone.maxDistance = 5000f;
            m_Zone.reverbPreset = AudioReverbPreset.User;
            m_Zone.room = -10000;
            m_Zone.enabled = false;
        }

        /// <summary>under: 0 in the air, 1 with the ears below the surface, where there is nothing but water.</summary>
        public void Tick(SoundSurvey around, float under, float walls, float dt)
        {
            float near = AudioMath.Ease(45f, 8f, around.Above); // up in the air there is nothing to answer
            float trees = around.Share(Biome.Forest) + 0.6f * around.Share(Biome.Pines) + 0.4f * around.Share(Biome.Cherry);
            float peaks = around.Share(Biome.Snow) + 0.5f * around.Share(Biome.Pines);
            float stone = AudioMath.Ease(26f, 11f, around.RuinsDistance);
            int room = stone > 0.3f ? Stone : peaks > trees ? Peaks : Trees;
            float amount = room == Stone ? stone : AudioMath.Ease(0.15f, 0.75f, room == Peaks ? peaks : trees) * near;
            if (walls > 0.05f) { room = Indoors; amount = walls; }
            amount *= 1f - under;
            if (amount < 0.02f) { room = m_Room; amount = 0f; }

            // The shape of the room only changes while nothing of it can be heard.
            if (room != m_Room && m_Amount <= 0f) Shape(room);
            float goal = room == m_Room ? amount : 0f;
            m_Amount = Mathf.MoveTowards(m_Amount, goal, dt / (walls > 0.05f || m_Room == Indoors ? 0.5f : 1.6f)); // a door is quicker than a forest
            Send();
        }

        void Shape(int room)
        {
            m_Room = room;
            if (room == None) return;
            Room r = s_Rooms[room];
            m_Zone.roomHF = r.High;
            m_Zone.roomLF = -300; // keep the rumble out
            m_Zone.reflections = r.Early;
            m_Zone.reflectionsDelay = r.EarlyDelay;
            m_Zone.reverb = r.Late;
            m_Zone.reverbDelay = r.LateDelay;
            m_Zone.decayTime = r.Decay;
            m_Zone.decayHFRatio = r.DecayHigh;
            m_Zone.diffusion = r.Diffusion;
            m_Zone.density = 100f;
        }

        void Send()
        {
            bool on = m_Room != None && m_Amount > 0.001f;
            int level = on ? Mathf.Max(s_Rooms[m_Room].Level + (int)(2000f * Mathf.Log10(m_Amount)), -10000) : -10000;
            if (Mathf.Abs((float)level - m_Sent) < 25f && on == m_Zone.enabled) return; // steps of a quarter decibel
            m_Sent = level;
            m_Zone.room = level;
            if (on != m_Zone.enabled) m_Zone.enabled = on;
        }
    }
}
