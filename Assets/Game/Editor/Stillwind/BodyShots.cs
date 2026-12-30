using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Pictures of the explorer's body from close by, in everything it can do. See BodyBot.</summary>
    public static class BodyShots
    {
        static System.Action<string> s_Shoot;

        /// <summary>scenes: "*" or some of stand,walk,run,stop,sprint,jump,turn,glide,bank,fall,swim,sit,swing,gestures,storm. character: 0 her, 1 him. Ask Bot.JourneyState whether it is done.</summary>
        public static string Begin(string folder, string scenes = "*", int character = 0, int width = 640, int height = 480)
        {
            Time.captureDeltaTime = 1f / 60f;
            Robot.Moment -= s_Shoot;
            s_Shoot = name => Shots.Game($"{folder}/{name}.jpg", width, height);
            Robot.Moment += s_Shoot;
            BodyBot.Begin(scenes, character);
            return "it shows " + scenes;
        }
    }
}
