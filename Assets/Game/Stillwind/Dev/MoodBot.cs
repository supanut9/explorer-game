using System.Collections;
using System.Globalization;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Goes to a place, waits for an hour and a kind of weather, walks a little and takes pictures: for looking at light, rain, mist and footprints.</summary>
    public sealed class MoodBot : Robot
    {
        /// <summary>One stop is "name x z yaw hour weather walk wait [side far up]" with spaces between, stops are separated by commas. weather: clear, fair, cloudy, rain or - to leave it
        /// alone. walk and wait are seconds. With side (degrees around the player, 0 from the front), far and up there is a second picture from there.</summary>
        public static MoodBot Begin(string stops)
        {
            var b = Make<MoodBot>();
            b.StartCoroutine(b.Play(stops.Split(',')));
            return b;
        }

        static float N(string[] w, int i, float otherwise = 0f) => i < w.Length && float.TryParse(w[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : otherwise;

        IEnumerator Play(string[] stops)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            began = Time.time;
            foreach (string stop in stops)
            {
                string[] w = stop.Trim().Split(' ');
                if (w.Length < 8) { Complain("cannot read \"" + stop + "\""); continue; }
                Doing = w[0];
                float x = N(w, 1), z = N(w, 2), yaw = N(w, 3);
                Clock.Hour = N(w, 4);
                Clock.Paused = true;
                if (WeatherDirector.Current != null)
                {
                    if (w[5] == "rain") WeatherDirector.Current.StartRain(600f, 1f);
                    else if (w[5] == "clear") WeatherDirector.Current.Clear(600f, 1f);
                }
                Me.Teleport(new Vector3(x, Island.Height(x, z) + 0.03f, z), yaw);
                Cam.Rig?.Snap();
                yield return Rest(0.6f);
                GameInput.FakeMove = Vector2.up;
                for (float t = 0f; t < N(w, 6); t += Time.deltaTime) yield return null;
                yield return Rest(Mathf.Max(0.1f, N(w, 7)));
                Picture(w[0]);
                if (w.Length > 9)
                {
                    Vector3 p = Me.Position;
                    Picture(w[0] + "_b", p + Quaternion.Euler(0f, Me.Yaw() + N(w, 8), 0f) * Vector3.forward * N(w, 9, 3f) + Vector3.up * N(w, 10, 1.2f), p + Vector3.up * 0.9f, 50f);
                }
                Note($"{w[0]}: rain {Weather.Rain:F2}, wet {Weather.Wetness:F2}, clouds {Weather.Clouds:F2}, fog {Weather.Fog:F2}, {Interactor.Target?.Prompt}");
                yield return null;
                yield return null;
            }
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Done = true;
        }
    }
}
