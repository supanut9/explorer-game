using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Lets somebody play who sees only what is on the screen. The game runs for exactly as long as the guest holds a key and then stands still, so
    /// there is time to think. No places, names or states are told, only pictures are taken.</summary>
    public static class Guest
    {
        static GuestBot s_Bot;
        static string s_Folder;

        public static string Begin(string folder, int width = 1280, int height = 800)
        {
            if (!Application.isPlaying) return "not playing";
            Time.captureDeltaTime = 0f; // menus live in real time
            Directory.CreateDirectory(folder);
            s_Folder = folder;
            Shots.UiOn(width, height);
            Debug.Log(UiSetup.Shape(width, height)); // or labels stand beside the things they belong to
            Robot.Moment -= Take;
            Robot.Moment += Take;
            s_Bot = GuestBot.Begin();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            return Do("- 1");
        }

        public static string Do(string what)
        {
            if (s_Bot == null) return "nobody plays";
            string said = s_Bot.Do(what);
            if (s_Bot.Busy) EditorApplication.isPaused = false;
            return said;
        }

        /// <summary>The guest has gone. The game runs by itself again.</summary>
        public static string End()
        {
            if (s_Bot != null) Object.Destroy(s_Bot.gameObject);
            s_Bot = null;
            EditorApplication.update -= Tick;
            Robot.Moment -= Take;
            Shots.UiOff();
            EditorApplication.isPaused = false;
            return "the game runs by itself again";
        }

        public static string Seen() => s_Bot == null ? "nobody plays" : s_Bot.Busy ? "busy" : $"{s_Folder}/{s_Bot.Last}.jpg";

        static void Take(string name) => Shots.Game($"{s_Folder}/{name}.jpg");

        static void Tick()
        {
            if (!EditorApplication.isPlaying || s_Bot == null) { EditorApplication.update -= Tick; Robot.Moment -= Take; return; }
            if (s_Bot.Busy == EditorApplication.isPaused) EditorApplication.isPaused = !s_Bot.Busy; // said again until it is so: once "go on" was not heard, and a guest waited for nothing
        }
    }
}
