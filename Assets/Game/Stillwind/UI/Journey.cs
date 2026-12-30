using UnityEngine;

namespace Stillwind
{
    /// <summary>Where a journey starts, goes on and rests: the way from the title into the world and back.</summary>
    static class Journey
    {
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];
        static readonly string[] s_Lines = { "The great wind left years ago. Six places fell asleep.", "Wake them up. Start here, at the old windmill.", "The windmill is on the hill to your left, behind the sail." };

        static Shot[] s_Film;
        static float s_Age, s_Length, s_CutAt;
        static int s_Line;
        static bool s_Running;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Film = null; s_Running = false; }

        /// <summary>Highest thing to stand on at a spot, or the ground, or the sea.</summary>
        public static Vector3 OnDeck(Vector3 p)
        {
            float best = Island.Ready ? Island.Height(p.x, p.z) : 0f;
            bool found = false;
            Transform self = Player.Exists ? Player.Current.Root : null;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, Mathf.Max(best, 0f) + 9f, p.z), Vector3.down, s_Hits, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (self != null && s_Hits[i].transform.IsChildOf(self)) continue;
                if (s_Hits[i].normal.y < 0.6f || (found && s_Hits[i].point.y <= best)) continue;
                best = found ? s_Hits[i].point.y : Mathf.Max(best, s_Hits[i].point.y);
                found = true;
            }
            if (!found && best < 0f) best = 1.2f; // the pier as it was drawn on the plan
            p.y = best;
            return p;
        }

        /// <summary>A new journey. The screen is dark when this is called.</summary>
        public static void Begin(int character)
        {
            SaveSystem.DeleteToBackup();
            Progress.Now.character = character;
            Progress.Clear();
            Clock.Day = 1;
            Clock.Hour = Progress.Now.hour;
            Vector3 pier = OnDeck(Island.HasPlace("arrival") ? Island.Place("arrival") : Vector3.zero);
            PutPlayer(pier, 0f);
            Arrive(pier);
        }

        /// <summary>Goes on where the last visit ended.</summary>
        public static void Resume()
        {
            SaveSystem.TryAgain();
            Progress.State s = Progress.Now;
            Clock.Hour = s.hour;
            if (s.hasPosition) PutPlayer(Beside(s.position), s.yaw);
            else PutPlayer(OnDeck(Island.HasPlace("arrival") ? Island.Place("arrival") : Vector3.zero), 0f);
            Game.Enter(GameMode.Play);
            Hud.Screen?.Fade(0f, 1.6f);
        }

        /// <summary>The saved spot, or the nearest one beside it with room for a person: a newer version of the island may have a house there.</summary>
        static Vector3 Beside(Vector3 at)
        {
            if (!Island.Ready || PlayerBody.Fits(at + Vector3.up * 0.05f)) return at;
            for (float r = 0.6f; r < 15f; r += 0.6f)
            for (int i = 0; i < 12; i++)
            {
                float a = (i + r) * Mathf.PI / 6f;
                Vector3 p = new Vector3(at.x + Mathf.Sin(a) * r, 0f, at.z + Mathf.Cos(a) * r);
                p.y = Island.Height(p.x, p.z) + 0.05f;
                if (Mathf.Abs(p.y - at.y) < 4f && Island.Normal(p.x, p.z).y > 0.8f && WaterSurface.Depth(p) < 0.2f && PlayerBody.Fits(p)) return p;
            }
            return at;
        }

        static void PutPlayer(Vector3 feet, float yaw)
        {
            if (Player.Exists) Player.Current.Teleport(feet, yaw);
            Cam.Rig?.Snap();
        }

        // ---- the arrival film: sea and island, the still windmill, and somebody on a pier
        static void Arrive(Vector3 pier)
        {
            Game.Enter(GameMode.Play);
            Hud.Screen?.Fade(0f, 2.2f);
            s_Running = true;
            if (Cam.Rig == null || !Island.HasPlace("windmill")) { Finish(); return; }

            Vector3 mill = Island.Place("windmill");
            Vector3 from = new Vector3(mill.x + 34f, 0f, mill.z - 26f), to = new Vector3(mill.x + 27f, 0f, mill.z - 20f);
            from.y = Mathf.Max(TitleFlight.Floor(from.x, from.z) + 9f, mill.y + 2f);
            to.y = Mathf.Max(TitleFlight.Floor(to.x, to.z) + 10f, mill.y + 4f);
            s_Film = new[]
            {
                new Shot(new Vector3(pier.x - 52f, 30f, pier.z - 98f), new Vector3(pier.x - 22f, 22f, pier.z - 82f), new Vector3(0f, 34f, -60f), 5.6f, 45f, s_Lines[0]) { FovTo = 43f },
                new Shot(from, to, mill + Vector3.up * 11f, 5f, 41f, s_Lines[1]) { FovTo = 38f },
                new Shot(pier + new Vector3(0.5f, 1.35f, -5.4f), pier + new Vector3(1.1f, 2f, -4.4f), pier + new Vector3(0f, 2.2f, 18f), 5.4f, 46f, s_Lines[2]) { LookTo = pier + new Vector3(-5f, 3f, 14f), FovTo = 50f } // ends with the windmill in the picture, where the first arrow points
            };
            s_Length = 0f;
            foreach (Shot s in s_Film) s_Length += s.Seconds;
            s_Age = s_CutAt = 0f;
            s_Line = 0;
            SkySystem.Haze = 0.45f; // from so far out at sea the whole island would lie behind a white veil
            Cam.Rig.PlayFilm(s_Film, Finish);
            if (s_Running && Game.Mode == GameMode.Play) Game.Enter(GameMode.Film);
        }

        /// <summary>Speaks the lines of the film, also when the camera does not, and makes sure that it ends.</summary>
        public static void Tick(float dt)
        {
            if (!s_Running) return;
            s_Age += dt;
            if (s_Line < s_Film.Length && s_Age >= s_CutAt)
            {
                Shot s = s_Film[s_Line++];
                Hud.Screen?.Caption(s.Caption, s.Seconds - 0.8f);
                s_CutAt += s.Seconds;
                if (s_Line == s_Film.Length) SkySystem.Haze = 1f; // it comes back while the last one runs, too slowly to see
            }
            if (s_Age > s_Length + 3f) Finish();
        }

        static void Finish()
        {
            if (!s_Running) return; // already over, and the player may be reading by now
            s_Running = false;
            s_Film = null;
            SkySystem.Haze = 1f;
            Game.Enter(GameMode.Play);
            SaveSystem.Save();
        }

        /// <summary>Writes everything down and goes back to the title.</summary>
        public static void Rest()
        {
            Hud.Screen?.Fade(1f, 1.1f, () =>
            {
                SaveSystem.Save();
                Game.Enter(GameMode.Title);
                Hud.Screen?.Fade(0f, 1.8f);
            });
        }
    }
}
