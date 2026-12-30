using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind.EditorTools
{
    /// <summary>Writes every frame of a scene to disk for a video, thirty for each second of the game. One camera stays the whole time, because some
    /// effects build on the frame before. The pictures are packed on other threads.</summary>
    public static class FilmRoll
    {
        static GameObject s_Go;
        static Camera s_Cam;
        static RenderTexture s_Target;
        static Texture2D s_Page;
        static string s_Folder, s_Reel = "";
        static int s_Seen, s_Films, s_Frame, s_Tail, s_Taken, s_Step = 1;
        static bool s_Filming;
        static readonly SemaphoreSlim s_Room = new SemaphoreSlim(6);
        static readonly List<string> s_Notes = new List<string>();

        /// <summary>Plays short scenes and films them, see TrailerBot. step 15 keeps only every fifteenth picture, for a rehearsal.</summary>
        public static string Scenes(string folder, string scenes, int step = 1, int width = 1920, int height = 1080)
        {
            if (!Application.isPlaying) return "not playing";
            s_Step = step;
            Open(folder, width, height);
            Robot.Moment -= Take;
            Robot.Moment += Take;
            TrailerBot.Begin(scenes);
            return "it plays " + scenes;
        }

        /// <summary>Plays the journey and films only the game's own films in it, and what happens in the few seconds after each.</summary>
        public static string Films(string folder, string legs, bool walk = false, int step = 1, int width = 1920, int height = 1080)
        {
            if (!Application.isPlaying) return "not playing";
            s_Step = step;
            Open(folder, width, height);
            Robot.Moment -= Take;
            s_Films = s_Tail = 0;
            s_Filming = false;
            JourneyBot.Begin(legs, walk);
            UnityEditor.EditorApplication.update -= Watch;
            UnityEditor.EditorApplication.update += Watch;
            return "it plays " + legs;
        }

        public static string Notes() => $"{s_Taken} pictures; " + string.Join("; ", s_Notes);

        static void Open(string folder, int width, int height)
        {
            Close();
            s_Folder = folder;
            s_Taken = 0;
            s_Reel = "";
            s_Notes.Clear();
            Time.captureDeltaTime = 1f / 30f;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            s_Go = new GameObject("Film camera") { hideFlags = HideFlags.HideAndDontSave };
            s_Target = ScreenLike.Make(width, height);
            s_Page = new Texture2D(width, height, TextureFormat.RGB24, false);
            s_Cam = s_Go.AddComponent<Camera>();
            s_Cam.enabled = false;
            s_Cam.nearClipPlane = 0.12f; s_Cam.farClipPlane = 3200f; s_Cam.allowHDR = true; s_Cam.allowMSAA = true;
            var extra = s_Cam.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing = true; extra.dithering = true;
            s_Cam.targetTexture = s_Target;
        }

        static void Close()
        {
            if (s_Cam != null) s_Cam.targetTexture = null;
            if (s_Go != null) Object.DestroyImmediate(s_Go);
            if (s_Target != null) { s_Target.Release(); Object.DestroyImmediate(s_Target); }
            if (s_Page != null) Object.DestroyImmediate(s_Page);
        }

        static void Watch()
        {
            if (!Application.isPlaying || Robot.Playing == null || Robot.Playing.Done) { UnityEditor.EditorApplication.update -= Watch; return; }
            if (Time.frameCount == s_Seen) return;
            s_Seen = Time.frameCount;
            bool film = Game.Mode == GameMode.Film;
            if (film && !s_Filming)
            {
                s_Films++;
                s_Frame = 0;
                s_Reel = $"{s_Films}_{Robot.Playing.Doing}";
                s_Notes.Add($"{s_Reel} from {Time.time:F1} s");
            }
            if (film) s_Tail = 75; else if (s_Tail > 0) s_Tail--;
            s_Filming = film;
            if (film || s_Tail > 0) Take($"{s_Reel}/{s_Frame++:0000}");
        }

        static void Take(string name)
        {
            Camera eye = Camera.main;
            if (s_Cam == null || eye == null) return;
            string reel = Path.GetDirectoryName(name);
            if (!int.TryParse(Path.GetFileName(name), out int number) || number % s_Step != 0) return; // another robot's picture has a name instead
            bool first = s_Step > 1 || name.EndsWith("0000");
            if (first) Directory.CreateDirectory($"{s_Folder}/{reel}");
            s_Go.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
            s_Cam.fieldOfView = eye.fieldOfView;
            // a background Editor draws no frames of its own, so nobody has bent the skins to the bones yet
            if (first || s_Taken % 20 == 0) foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>()) skin.forceMatrixRecalculationPerRender = true;
            for (int i = first ? 3 : 1; i > 0; i--) s_Cam.Render();
            ScreenLike.Read(s_Target, s_Page);
            byte[] raw = s_Page.GetRawTextureData();
            uint w = (uint)s_Page.width, h = (uint)s_Page.height;
            GraphicsFormat format = s_Page.graphicsFormat;
            string file = $"{s_Folder}/{name}.jpg";
            s_Taken++;
            s_Room.Wait();
            Task.Run(() =>
            {
                try { File.WriteAllBytes(file, ImageConversion.EncodeArrayToJPG(raw, format, w, h, 0, 90)); }
                finally { s_Room.Release(); }
            });
        }
    }
}
