using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Stillwind
{
    /// <summary>Goes through the menus with a keyboard that is not there, the way a person would: begins a journey, plays a little, rests, goes on, and
    /// after a restart goes on again and starts anew. Each time it compares what came back with what it left. It needs a folder of its own, so no
    /// real journey is ever touched.</summary>
    public sealed class MenuBot : Robot
    {
        [Serializable]
        sealed class Left
        {
            public int character, day;
            public float hour, music;
            public Vector3 position;
            public List<int> woken;
            public List<string> found, flags;
        }

        Keyboard keys;
        Gamepad pad;
        UnityEngine.Camera shaped;
        InputSettings.BackgroundBehavior behind;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode inEditor;
#endif
        static string Paper => Path.Combine(SaveSystem.Folder, "expected.json");

        /// <summary>part: "new" for the first visit, "again" after the game was closed and opened once more, "title" for a look at the title only, "thai" for the first visit in Thai, "pad" for the way through with a gamepad.</summary>
        public static MenuBot Begin(string part)
        {
            var b = Make<MenuBot>();
            b.StartCoroutine(part == "again" ? b.Again() : part == "title" ? b.Title() : part == "pad" || part == "thaipad" ? b.WithPad(part == "thaipad") : b.First(part == "thai"));
            return b;
        }

        protected override void Awake()
        {
            base.Awake();
            // keys count although the window may be behind others
            behind = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            inEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            keys = InputSystem.AddDevice<Keyboard>("Robot's keyboard");
            // the hidden Editor's window is 4 to 3: without this, labels in the pictures sit too far from the middle
            shaped = Application.isEditor ? UnityEngine.Camera.main : null;
            if (shaped != null) shaped.aspect = 1.6f;
        }

        protected override void OnDestroy()
        {
            if (shaped != null) shaped.ResetAspect();
            if (keys != null) InputSystem.RemoveDevice(keys);
            if (pad != null) InputSystem.RemoveDevice(pad);
            InputSystem.settings.backgroundBehavior = behind;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = inEditor;
#endif
            base.OnDestroy();
        }

        // ---- fingers
        IEnumerator Press(Key k, float seconds = 0.06f)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Wait(seconds);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Wait(0.12f);
        }

        // seconds as the interface counts them: on a slow computer it takes smaller steps than the clock on the wall
        static float Step => Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        static IEnumerator Wait(float seconds) { int n = 0; for (float t = 0f; t < seconds || n < 3; t += Step, n++) yield return null; }

        IEnumerator Until(Func<bool> so, float most, string what)
        {
            float t = 0f;
            for (; t < most && !so(); t += Step) yield return null;
            if (t >= most) Complain($"waited {most:F0} s for {what}, and it is still {Game.Mode}");
            else Note($"{what} after {t:F1} s");
        }

        IEnumerator Push(GamepadButton b, float seconds = 0.06f)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState(b));
            yield return Wait(seconds);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Wait(0.12f);
        }

        IEnumerator Stick(Vector2 left, Vector2 right, float seconds)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = left, rightStick = right });
            yield return Wait(seconds);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Wait(0.12f);
        }

        static bool At(GameMode m) => Game.Mode == m;

        void Check(string what, bool good, string seen) { if (good) Note($"ok    {what}: {seen}"); else Complain($"{what}: {seen}"); }

        /// <summary>A picture, and a look at every word that is on it.</summary>
        new void Picture(string name)
        {
            Robot.Picture(name);
            foreach (string word in WordCheck.Look()) Complain($"{name}: {word}");
        }

        /// <summary>Only looks whether the title is written right.</summary>
        IEnumerator Title()
        {
            yield return Until(() => At(GameMode.Title) && Player.Exists, 10f, "the title");
            yield return Wait(5.2f);
            Picture("01_title_" + DateTime.Now.ToString("HHmmss"));
            yield return null;
            End();
        }

        // ---- without a keyboard
        IEnumerator WithPad(bool thai)
        {
            pad = InputSystem.AddDevice<Gamepad>("Robot's gamepad");
            Doing = "title";
            yield return Until(() => At(GameMode.Title) && Player.Exists, 10f, "the title");
            yield return Wait(5f);
            yield return Push(GamepadButton.DpadRight);
            yield return Push(GamepadButton.DpadLeft);
            Check("the game noticed the gamepad", GameInput.Gamepad, $"{GameInput.InteractGlyph}, {GameInput.JumpGlyph}");
            if (thai)
            {
                for (int i = 0; i < 3; i++) yield return Push(GamepadButton.DpadRight);
                yield return Push(GamepadButton.South);
                Check("the tag changes the language", Lingo.Thai, $"language {Settings.Language}");
                yield return Wait(2f);
                Picture("40_title_thai");
                for (int i = 0; i < 3; i++) yield return Push(GamepadButton.DpadLeft);
            }
            yield return Push(GamepadButton.South);
            yield return Wait(3f);
            Picture("41_who");
            yield return Push(GamepadButton.South);
            yield return Until(() => !At(GameMode.Title), 8f, "leaving the title");
            yield return Until(() => At(GameMode.Film), 4f, "the film");
            yield return Wait(1.5f);
            yield return Push(GamepadButton.West, 1.3f);
            yield return Until(() => At(GameMode.Play), 5f, "the end of the film by holding X");
            yield return Wait(1f);
            Ashore();
            Vector3 from = Me.Position;
            float yaw = Cam.Rig.Yaw;
            yield return Stick(Vector2.up, Vector2.zero, 2f);
            Check("the left stick walks", Vector3.Distance(from, Me.Position) > 3f, $"{Vector3.Distance(from, Me.Position):F1} m in 2 s");
            yield return Stick(Vector2.zero, new Vector2(1f, 0f), 0.8f);
            Check("the right stick looks", Mathf.Abs(Mathf.DeltaAngle(yaw, Cam.Rig.Yaw)) > 25f, $"{Mathf.DeltaAngle(yaw, Cam.Rig.Yaw):F0} degrees in 0.8 s");
            float high = Me.Position.y, top = high;
            InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.South));
            for (float t = 0f; t < 0.7f; t += Step) { top = Mathf.Max(top, Me.Position.y); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Wait(0.8f);
            Check("A jumps", top > high + 0.7f, $"{top - high:F2} m high");
            Picture("42_walk");
            yield return Push(GamepadButton.Select);
            yield return Wait(1.4f);
            Check("View opens the journal", At(GameMode.Journal), $"{Game.Mode}");
            yield return Push(GamepadButton.RightShoulder);
            yield return Wait(1f);
            Picture("43_journal");
            yield return Push(GamepadButton.RightTrigger);
            yield return Wait(1f);
            Picture("43_journal_tab");
            yield return Push(GamepadButton.East);
            yield return Wait(0.9f);
            Check("B closes it", At(GameMode.Play), $"{Game.Mode}");
            yield return Push(GamepadButton.DpadUp);
            yield return Wait(1.2f);
            Check("up takes out the camera", At(GameMode.Photo), $"{Game.Mode}");
            Picture("44_photo");
            yield return Push(GamepadButton.East);
            yield return Wait(1.2f);
            Check("B puts it away", At(GameMode.Play), $"{Game.Mode}");
            yield return Push(GamepadButton.Start);
            yield return Wait(1.1f);
            Check("Menu pauses", At(GameMode.Paused) && Time.timeScale < 0.01f, $"{Game.Mode}");
            Picture("45_pause");
            yield return Push(GamepadButton.East);
            yield return Wait(0.8f);
            Check("B goes on", At(GameMode.Play) && Time.timeScale > 0.9f, $"{Game.Mode}, time runs at {Time.timeScale:F1}");
            End();
        }

        // ---- the first visit
        IEnumerator First(bool thai)
        {
            Doing = "title";
            yield return Until(() => At(GameMode.Title) && Player.Exists, 10f, "the title");
            Check("no journey yet", !SaveSystem.Exists, SaveSystem.Folder);
            yield return Wait(5.2f);
            Picture("01_title");
            if (thai) yield return OtherLanguage();

            Doing = "settings";
            yield return Press(Key.RightArrow);
            yield return Press(Key.Enter);
            yield return Wait(1f);
            float before = Settings.Music;
            yield return Press(Key.DownArrow);
            for (int i = 0; i < 4; i++) yield return Press(Key.LeftArrow);
            yield return Wait(0.3f);
            Picture("02_settings");
            yield return Big("02_settings");
            Check("music turned down with the arrow keys", Settings.Music < before - 0.1f, $"{before:F2} to {Settings.Music:F2}");
            yield return Press(Key.Escape);
            yield return Wait(0.6f);
            yield return Press(Key.RightArrow);
            yield return Press(Key.Enter);
            yield return Wait(1f);
            Picture("02_credits");
            yield return Press(Key.Escape);
            yield return Wait(0.6f);
            yield return Press(Key.LeftArrow);

            yield return Explorer(Key.LeftArrow, Key.RightArrow, 1, "03");
            yield return Film("04");
            Check("the one in blue went ashore", Progress.Now.character == 1, $"character {Progress.Now.character}");
            yield return Wait(1.2f);
            Picture("05_ashore");
            Ashore();

            Doing = "walking";
            Vector3 from = Me.Position;
            yield return Press(Key.W, 3f);
            Check("W walks", Vector3.Distance(from, Me.Position) > 4f, $"{Vector3.Distance(from, Me.Position):F1} m in 3 s");
            Picture("06_walk");
            yield return Press(Key.Space);
            yield return Wait(1.2f);

            Doing = "living a little";
            Progress.Wake(Landmark.Windmill);
            Progress.Discover("windmill");
            Progress.Set("menu_bot");
            yield return Wait(0.5f);
            yield return Until(() => At(GameMode.Play), 20f, "playing");
            Clock.Hour = 16.5f;
            Vector3 square = Journey.OnDeck(Island.Place("plaza") + new Vector3(3f, 0f, -6f));
            Me.Teleport(square, 40f);
            Cam.Rig?.Snap();
            yield return Wait(1.5f);
            var left = new Left
            {
                character = Progress.Now.character, day = Clock.Day, hour = Clock.Hour, position = Me.Position, music = Settings.Music,
                woken = new List<int>(Progress.Now.woken), found = new List<string>(Progress.Now.found), flags = new List<string>(Progress.Now.flags)
            };

            yield return Books("07");
            yield return Camera("08");
            yield return ToTitle("10");
            Check("the journey is on the disk", SaveSystem.Exists, Path.GetFileName(SaveSystem.Folder));
            File.WriteAllText(Paper, JsonUtility.ToJson(left, true));
            yield return Wait(4.6f);
            Picture("11_title_with_continue");

            Doing = "going on";
            yield return Press(Key.Enter);
            yield return Until(() => At(GameMode.Play), 6f, "playing again");
            yield return Wait(1.8f);
            Picture("12_continued");
            Compare(left);
            yield return Wait(6f);
            Picture("13_where_next"); // by now the game says what comes next
            if (thai) Check("everything has its Thai", Lingo.Missing.Count == 0, Lingo.Missing.Count == 0 ? "nothing was shown in English" : string.Join(" | ", Lingo.Missing));
            End();
        }

        /// <summary>The tag in the other language, three to the right of "New Game", and back again.</summary>
        IEnumerator OtherLanguage()
        {
            Doing = "the other language";
            for (int i = 0; i < 3; i++) yield return Press(Key.RightArrow);
            yield return Press(Key.Enter);
            Check("the tag changes the language", Lingo.Thai, $"language {Settings.Language}");
            yield return Wait(2f);
            Picture("01_title_thai");
            for (int i = 0; i < 3; i++) yield return Press(Key.LeftArrow);
        }

        // ---- after a restart
        IEnumerator Again()
        {
            Doing = "title";
            yield return Until(() => At(GameMode.Title) && Player.Exists, 10f, "the title");
            Check("there is a journey", SaveSystem.Exists, SaveSystem.Folder);
            var left = JsonUtility.FromJson<Left>(File.ReadAllText(Paper));
            yield return Wait(5.2f);
            Picture("21_title");
            Check("settings kept", Mathf.Abs(Settings.Music - left.music) < 0.01f, $"music {Settings.Music:F2}, was {left.music:F2}");
            yield return Press(Key.Enter);
            yield return Until(() => At(GameMode.Play), 6f, "playing");
            yield return Wait(1.8f);
            Picture("22_continued");
            Compare(left);
            LandmarkSite mill = LandmarkSite.Of(Landmark.Windmill);
            Check("the windmill still turns", mill != null && mill.IsAwake, mill != null ? $"awake {mill.IsAwake}" : "no windmill");

            yield return ToTitle("23");
            yield return Wait(4.6f);
            yield return Explorer(Key.RightArrow, Key.LeftArrow, 0, "24");
            yield return Film("25", true);
            Doing = "a new journey";
            yield return Wait(1f);
            Picture("26_new");
            Progress.State s = Progress.Now;
            Check("a clean book", s.woken.Count == 0 && s.flags.Count == 0 && !s.whaleAwake, $"{s.woken.Count} landmarks, {s.flags.Count} flags, {s.found.Count} entries");
            Check("the windmill sleeps again", mill != null && !mill.IsAwake, "");
            Check("morning of the first day", Clock.Day == 1 && Mathf.Abs(Clock.Hour - 9.2f) < 0.5f, $"day {Clock.Day}, {Clock.Hour:F2} h");
            Check("the one in red", s.character == 0, $"character {s.character}");
            Vector3 pier = Island.Place("arrival");
            Ashore();
            Check("on the pier", new Vector2(Me.Position.x - pier.x, Me.Position.z - pier.z).magnitude < 3f, $"{Me.Position}");
            string[] old = Directory.GetFiles(SaveSystem.Folder, "stillwind-save.before-*.json");
            Check("the earlier journey was put away", old.Length == 1, $"{old.Length} file");
            End();
        }

        void Ashore() => Check("dry feet", Me.State == MoveState.Ground && WaterSurface.Depth(Me.Position) < 0f, $"{Me.State} at {Me.Position}");

        void Compare(Left a)
        {
            Progress.State s = Progress.Now;
            Check("same place", Vector3.Distance(a.position, Me.Position) < 0.6f, $"{Me.Position}, was {a.position}");
            Check("same hour", Mathf.Abs(Mathf.DeltaAngle(a.hour * 15f, Clock.Hour * 15f)) < 6f && a.day == Clock.Day, $"day {Clock.Day}, {Clock.Hour:F2} h, was {a.hour:F2} h");
            Check("same explorer", a.character == s.character, $"{s.character}");
            Check("same landmarks", string.Join(",", a.woken) == string.Join(",", s.woken), string.Join(",", s.woken));
            Check("nothing forgotten", a.found.TrueForAll(s.found.Contains) && a.flags.TrueForAll(s.flags.Contains), $"{s.found.Count} entries, {s.flags.Count} flags");
        }

        IEnumerator Explorer(Key toFresh, Key other, int who, string name)
        {
            Doing = "choosing";
            yield return Press(toFresh);
            yield return Press(Key.Enter);
            yield return Wait(3.2f);
            Picture(name + "_who");
            yield return Press(other);
            yield return Wait(0.7f);
            Picture(name + "_who_other");
            yield return Press(Key.Enter);
            yield return Wait(0.9f);
            Picture(name + "_who_chosen");
            yield return Until(() => !At(GameMode.Title), 6f, "leaving the title");
        }

        IEnumerator Film(string name, bool skip = false)
        {
            Doing = "film";
            yield return Until(() => At(GameMode.Film), 4f, "the film");
            if (skip)
            {
                yield return Wait(1.5f);
                yield return Press(Key.E, 1.3f);
                yield return Until(() => At(GameMode.Play), 5f, "the end of the film by holding E");
                yield break;
            }
            yield return Wait(3f);
            Picture(name + "a_film");
            yield return Wait(5f);
            Picture(name + "b_film");
            yield return Wait(5f);
            Picture(name + "c_film");
            yield return Until(() => At(GameMode.Play), 20f, "the end of the film");
        }

        /// <summary>Journal and pause, with time standing still.</summary>
        // the same screen with the bigger letters of the settings
        IEnumerator Big(string name)
        {
            yield return Wait(0.25f); // the picture before this one is still being taken
            Comfort.LargeText = true;
            Settings.Notify();
            yield return Wait(0.4f);
            Picture(name + "_big");
            yield return Wait(0.25f);
            Comfort.LargeText = false;
            Settings.Notify();
            yield return Wait(0.2f);
        }

        IEnumerator Books(string name)
        {
            Doing = "journal";
            yield return Press(Key.Tab);
            yield return Wait(1.6f);
            Check("the journal opens", At(GameMode.Journal), $"{Game.Mode}");
            Picture(name + "_journal");
            yield return Big(name + "_journal");
            for (int i = 0; i < 3; i++)
            {
                yield return Press(Key.E);
                yield return Wait(1.1f);
                Picture($"{name}_journal_{i + 2}");
            }
            yield return Big(name + "_journal_4");
            // back again, and a closer look at the first thing there is
            for (int i = 0; i < 3; i++) { yield return Press(Key.Q); yield return Wait(1.1f); }
            yield return Press(Key.RightArrow);
            yield return Wait(0.5f);
            Picture(name + "_journal_chosen");
            yield return Press(Key.Enter);
            yield return Wait(1.4f);
            Picture(name + "_journal_closer");
            if (At(GameMode.Journal)) yield return Press(Key.Tab);
            yield return Wait(0.5f);
            // the book opens at whatever is new, so turn back until nothing is left to turn
            for (int i = 0; i < 6; i++) { yield return Press(Key.Q); yield return Wait(0.8f); }
            yield return Wait(0.6f);
            Picture(name + "_journal_map");
            yield return Big(name + "_journal_map");
            if (At(GameMode.Journal)) yield return Press(Key.Tab);
            yield return Wait(0.8f);
            Check("and closes", At(GameMode.Play) && Time.timeScale > 0.9f, $"{Game.Mode}, time runs at {Time.timeScale:F1}");
        }

        IEnumerator Camera(string name)
        {
            Doing = "photo";
            yield return Press(Key.P);
            yield return Wait(1f);
            Check("the camera comes out", At(GameMode.Photo), $"{Game.Mode}");
            Picture(name + "_photo");
            yield return Press(Key.F);
            yield return Press(Key.F);
            yield return Press(Key.D, 0.5f);
            yield return Wait(0.6f);
            Picture(name + "_photo_look");
            for (int i = 0; i < 4; i++) yield return Press(Key.DownArrow);
            yield return Press(Key.Enter);
            yield return Wait(0.6f);
            Picture(name + "_photo_more");
            yield return Big(name + "_photo_more");
            if (!Application.isBatchMode) // without a window there is nothing to photograph
            {
                int before = PhotoAlbum.Count;
                yield return Press(Key.Space);
                yield return Wait(1.6f);
                Picture(name + "_photo_print");
                PhotoAlbum.Flush();
                int files = Directory.Exists(PhotoAlbum.Folder) ? Directory.GetFiles(PhotoAlbum.Folder).Length : 0;
                Check("a picture was kept", PhotoAlbum.Count == before + 1 && files > 0, $"{PhotoAlbum.Count} pictures, {files} files");
            }
            yield return Press(Key.P);
            yield return Wait(1.2f);
            Check("and goes away again", At(GameMode.Play) && Time.timeScale > 0.9f, $"{Game.Mode}, time runs at {Time.timeScale:F1}");
        }

        IEnumerator ToTitle(string name)
        {
            Doing = "resting";
            yield return Press(Key.Escape);
            yield return Wait(1.2f);
            Check("time stands still in the pause", At(GameMode.Paused) && Time.timeScale < 0.01f, $"{Game.Mode}, time runs at {Time.timeScale:F2}");
            Picture(name + "_pause");
            yield return Big(name + "_pause");
            yield return Press(Key.UpArrow);
            yield return Press(Key.Enter);
            yield return Until(() => At(GameMode.Title), 6f, "the title again");
            Check("time runs again", Time.timeScale > 0.9f || Time.timeScale > 0f, $"{Time.timeScale:F2}");
        }

        void Letters() { string s = UiFonts.Check(); Check("every letter", !s.Contains("WRONG"), s); }

        void End()
        {
            Letters();
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Doing = "done";
            Done = true;
        }
    }
}
