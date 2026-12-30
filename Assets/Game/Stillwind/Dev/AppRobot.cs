using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Lets one of the robots play the finished game. "-robot menus new -into folder" (or "menus again", "journey windmill,stones", "touch Bell,Swing", "visit wren,sea", "skins 40", "guest -")
    /// saves what is on the screen at every moment worth a picture, then the robot's notes, and closes the game. Saves go to the same folder, never to the
    /// player's own.</summary>
    sealed class AppRobot : MonoBehaviour
    {
        string into, kind, what;
        SkinWatch watch;
        HiddenCamera hidden;
        float change;
        bool wet, count, blind;
        readonly System.Text.StringBuilder stalls = new();
        float before, lost, stop = 0.06f;
        int pictures, stops;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Arguments()
        {
            if (Application.isEditor) return;
            string[] a = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(a, "-robot"), to = Array.IndexOf(a, "-into");
            if (at < 0 || at + 2 >= a.Length || to < 0 || to + 1 >= a.Length) return;
            var g = new GameObject("App robot");
            DontDestroyOnLoad(g);
            var r = g.AddComponent<AppRobot>();
            r.kind = a[at + 1];
            r.what = a[at + 2];
            r.into = a[to + 1];
            Application.runInBackground = true;
            // "-players-folder" leaves it where the game keeps a player's journey, to see that this works, too. Give the app another home for that
            // (CFFIXED_USER_HOME), or the robot plays with the journey of whoever owns the computer.
            if (Array.IndexOf(a, "-players-folder") >= 0) Debug.Log("saves go to " + SaveSystem.Folder + (Directory.Exists(SaveSystem.Folder) ? "" : ", which is not there yet"));
            else
            {
                SaveSystem.Folder = Path.Combine(r.into, "saves");
                Directory.CreateDirectory(SaveSystem.Folder);
            }
            UiRoot.SkipTitle = r.kind != "menus" && r.kind != "guest";
            int s = Array.IndexOf(a, "-stalls");
            r.count = s >= 0;
            if (s >= 0 && s + 1 < a.Length && int.TryParse(a[s + 1], out int ms)) r.stop = ms / 1000f;
            r.blind = Array.IndexOf(a, "-blind") >= 0; // no pictures: each of them takes 0.1 s, and that would be counted, too
            int q = Array.IndexOf(a, "-quality"); // 0 Low, 1 Medium, 2 High. Robots that skip the title never read the settings file
            if (q >= 0 && q + 1 < a.Length && int.TryParse(a[q + 1], out int level))
            {
                Settings.Quality = Mathf.Clamp(level, 0, 2);
                Settings.QualityChosen = true;
                Settings.Notify();
            }
            if (r.kind == "skins" || Array.IndexOf(a, "-figures") >= 0) r.watch = SkinWatch.Begin(r.into);
        }

        IEnumerator Start()
        {
            Robot.Moment += Shoot;
            if (Application.isBatchMode) hidden = new HiddenCamera();
            float half = 0.5f;
            do
            {
                yield return null;
                if (StateList.Share < half || StateList.Ready) continue;
                half = 2f;
                Shoot("00_getting_ready");
            } while (!StateList.Ready);
            Robot robot = kind == "menus" ? MenuBot.Begin(what) : kind == "touch" ? TouchBot.Begin(what) : kind == "skins" ? SkinBot.Begin(what) : kind == "visit" ? VisitBot.Begin(what) : kind == "worth" ? Worth.Begin(what, into) : kind == "guest" ? GuestPost.Begin(gameObject, into) : (Robot)JourneyBot.Begin(what, false);
            while (robot != null && !robot.Done) yield return null;
            if (count) File.WriteAllText(Path.Combine(into, "stalls.txt"), $"{pictures} pictures, {stops} stops longer than {stop * 1000f:F0} ms, {lost:F2} s in them\n{stalls}");
            yield return new WaitForSecondsRealtime(0.5f);
            File.WriteAllText(Path.Combine(into, "notes_" + kind + (kind == "worth" ? "" : "_" + what.Replace('*', '_').Replace(',', '_')) + ".txt"), (robot != null ? robot.Log : "the robot is gone") + (watch != null ? "\n" + watch.Report() : ""));
            Application.Quit();
        }

        // Without a window nothing is drawn but the pictures. While StateList writes down all ways of drawing, everything on the way has to be drawn, and the
        // robot that stays in one place for each thing sees all hours and weathers.
        void LateUpdate()
        {
            if (hidden != null && count && StateList.Ready) Count();
            if (hidden != null && kind == "guest" && Time.frameCount % 3 == 0) hidden.Glance(); // people and animals only move for somebody who looks
            if (hidden == null || !StateList.Recording) return;
            if (Time.frameCount % 4 == 0)
            {
                // half gone as well, as with a wall behind the lens: the robots hardly ever get into such a corner
                if (Time.frameCount % 60 == 0) (Cam.Rig as CameraRig)?.Unveil?.Invoke(0.5f);
                hidden.Glance();
            }
            if (kind != "touch" || WeatherDirector.Current == null || (change -= Time.deltaTime) > 0f) return;
            change = 40f;
            wet = !wet;
            if (wet) WeatherDirector.Current.StartRain(40f, 1f); else WeatherDirector.Current.Clear(40f, 1f);
            Clock.Hour = Mathf.Repeat(Clock.Hour + 5f, 24f);
        }

        // "-stalls" draws every picture and writes down where the game stood still, as it does when something is seen for the first time ("-stalls 25": for more than 25 ms)
        void Count()
        {
            float now = Time.realtimeSinceStartup, took = now - before;
            before = now;
            if (pictures++ > 2 && took > stop)
            {
                stops++;
                lost += took;
                Vector3 at = Player.Current != null ? Player.Current.Position : Vector3.zero;
                stalls.AppendLine($"{now,7:F1} s {took * 1000f,6:F0} ms at ({at.x:F0}, {at.z:F0}) {Game.Mode}");
            }
            hidden.Glance();
        }

        void OnDestroy() => Robot.Moment -= Shoot;

        // Without a window at once: this is the beginning of a frame, and the interface has drawn itself at the end of the last one. Any later the robot has
        // gone on already, and the picture shows an empty bubble because it has just pressed "Go on".
        void Shoot(string name)
        {
            if (blind) return;
            if (hidden == null) { StartCoroutine(Save(name)); return; }
            byte[] picture = hidden.Shoot();
            if (picture != null) File.WriteAllBytes(Path.Combine(into, name + ".jpg"), picture);
        }

        IEnumerator Save(string name)
        {
            yield return new WaitForEndOfFrame();
            Texture2D t = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(into, name + ".jpg"), t.EncodeToJPG(88));
            Destroy(t);
        }
    }
}
