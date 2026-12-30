using System;
using System.IO;
using System.Threading;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Brings a guest's moves (GuestBot) to the finished game and tells when the picture is there. Between two moves the whole game stands still, so
    /// there is time to think. "move.txt" in the folder holds the next move, "answer.txt" what came of it. See tools/dev/play.sh.</summary>
    [DefaultExecutionOrder(-31000)] // before anything has moved
    sealed class GuestPost : MonoBehaviour
    {
        const double Patience = 7200; // seconds. Nobody comes back after that

        GuestBot guest;
        string move, answer;
        bool asked;

        public static GuestBot Begin(GameObject on, string folder)
        {
            var post = on.AddComponent<GuestPost>();
            post.move = Path.Combine(folder, "move.txt");
            post.answer = Path.Combine(folder, "answer.txt");
            Application.targetFrameRate = 60;
            Time.maximumDeltaTime = 0.05f; // or the game would hurry on after each rest
            post.guest = GuestBot.Begin();
            post.guest.Do("- 1");
            post.asked = true;
            return post.guest;
        }

        void Update()
        {
            if (guest == null || guest.Busy || guest.Done) return;
            if (asked) { asked = false; Say(guest.Last + ".jpg"); return; }
            var since = DateTime.UtcNow;
            while (!File.Exists(move)) // the game stands still
            {
                Thread.Sleep(20);
                if ((DateTime.UtcNow - since).TotalSeconds > Patience) { Application.Quit(); return; }
            }
            string what = File.ReadAllText(move).Trim();
            if (File.Exists(answer)) File.Delete(answer); // nobody has waited for that one: a call was cut off
            File.Delete(move);
            if (what == "stop") { Say("stopped"); guest.Leave(); return; }
            string said = guest.Do(what);
            if (guest.Busy) asked = true; else Say(said);
        }

        // a file that is only half written must not be read
        void Say(string what)
        {
            File.WriteAllText(answer + ".new", what);
            if (File.Exists(answer)) File.Delete(answer);
            File.Move(answer + ".new", answer);
        }
    }
}
