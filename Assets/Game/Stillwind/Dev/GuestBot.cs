using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Stillwind
{
    /// <summary>Hands for a player who is not at the computer and gets nothing but pictures, for example an AI that has never seen the game. They press
    /// keys and move a mouse that are not there, each time for as long as they are told. See tools/dev/play.sh.</summary>
    public sealed class GuestBot : Robot
    {
        struct Step { public Key[] Hold; public bool Left, Right; public float Seconds; public Vector2 Way; public Vector2? At; }

        static readonly Dictionary<string, Key> s_Names = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase)
        {
            ["Shift"] = Key.LeftShift, ["Ctrl"] = Key.LeftCtrl, ["Esc"] = Key.Escape, ["Return"] = Key.Enter,
            ["Up"] = Key.UpArrow, ["Down"] = Key.DownArrow, ["Left"] = Key.LeftArrow, ["Right"] = Key.RightArrow,
        };

        Keyboard keys;
        Mouse mouse;
        InputSettings.BackgroundBehavior behind;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode inEditor;
#endif
        public bool Busy { get; private set; }
        /// <summary>The name of the last picture, and how many were taken on the way to it.</summary>
        public string Last { get; private set; } = "";
        int moves;
        List<Step> due;

        public static GuestBot Begin() => Make<GuestBot>();
        /// <summary>The guest has played enough.</summary>
        internal void Leave() => Done = true;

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
            keys = InputSystem.AddDevice<Keyboard>("Guest's keyboard");
            mouse = InputSystem.AddDevice<Mouse>("Guest's mouse");
            Doing = "a guest plays";
        }

        protected override void OnDestroy()
        {
            if (keys != null) InputSystem.RemoveDevice(keys);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
            InputSystem.settings.backgroundBehavior = behind;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = inEditor;
#endif
            base.OnDestroy();
        }

        /// <summary>"W 2; W+Shift 3 200 0; E": what to hold, how many seconds, how far the mouse goes meanwhile (right, up). A "-" holds nothing.</summary>
        public string Do(string what)
        {
            if (Busy) return "still busy with " + Last;
            var steps = new List<Step>();
            foreach (string part in what.Split(';'))
            {
                string[] w = part.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) continue;
                var s = new Step { Seconds = 0.12f };
                var hold = new List<Key>();
                foreach (string name in w[0].Split('+'))
                {
                    if (name == "-" || name.Length == 0) continue;
                    if (name.Equals("LMB", StringComparison.OrdinalIgnoreCase)) s.Left = true;
                    else if (name.Equals("RMB", StringComparison.OrdinalIgnoreCase)) s.Right = true;
                    else if (name[0] == '@')
                    {
                        string[] at = name.Substring(1).Split(',');
                        if (at.Length != 2 || !Number(at[0], out float px) || !Number(at[1], out float py)) return $"\"{name}\" should be a place in the picture, as in @640,400.";
                        s.At = new Vector2(px, py);
                    }
                    else if (s_Names.TryGetValue(name, out Key k) || Enum.TryParse(char.IsDigit(name[0]) ? "Digit" + name : name, true, out k) && k != Key.None) hold.Add(k); // a bare 1 would be read as the first key of the list, the space bar
                    else return $"There is no key called \"{name}\".";
                }
                s.Hold = hold.ToArray();
                float x = 0f, y = 0f;
                if (w.Length > 1 && !Number(w[1], out s.Seconds) || w.Length > 2 && !Number(w[2], out x) || w.Length > 3 && !Number(w[3], out y)) return $"\"{part.Trim()}\" should be: keys seconds right up";
                s.Seconds = Mathf.Clamp(s.Seconds, 0.03f, 20f);
                s.Way = new Vector2(x, y);
                steps.Add(s);
            }
            if (steps.Count == 0) return "Nothing to do.";
            Busy = true;
            Last = $"{++moves:000}";
            Note($"{Last} {what}");
            due = steps;
            return Last;
        }

        // In the Editor the order comes while the game stands still. What was started right then sometimes never went on.
        void Update()
        {
            if (due == null) return;
            var steps = due;
            due = null;
            StartCoroutine(Play(steps));
        }

        static bool Number(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        IEnumerator Play(List<Step> steps)
        {
            float all = 0f, next = 1f;
            int between = 0;
            foreach (Step s in steps)
            {
                Vector2 gone = Vector2.zero, from = pointer;
                int frames = 0;
                for (float t = 0f; t < s.Seconds || frames < 2; frames++)
                {
                    InputSystem.QueueStateEvent(keys, new KeyboardState(s.Hold));
                    Vector2 due = s.Way * Mathf.Clamp01(t / s.Seconds);
                    if (s.At is Vector2 there && UiRoot.Points) pointer = Vector2.Lerp(from, there, t / s.Seconds + 0.1f); // otherwise the real one is held fast, too
                    Move(due - gone, s);
                    gone = due;
                    yield return null;
                    float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f); // after standing still, and on a slow computer, the clock on the wall is ahead of the game
                    t += dt;
                    all += dt;
                    if (all < next) continue;
                    next += 1f;
                    Picture($"{Last}_{++between:00}");
                }
                if (s.At is Vector2 goal && UiRoot.Points) pointer = goal;
                Move(s.Way - gone, s);
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Pixel(pointer) });
                yield return null;
            }
            // what a short press sets off, a page or a menu, has to be there before the picture is taken
            for (float t = steps[steps.Count - 1].Seconds < 0.2f ? 0f : 1f; t < 0.7f; t += Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f)) yield return null;
            yield return null;
            Picture(Last);
            yield return null;
            Busy = false;
        }

        Vector2 pointer = new Vector2(640f, 790f);

        /// <summary>From a place in the picture of 1280 x 800, counted from its upper left corner, to one on the screen, counted from below.</summary>
        static Vector2 Pixel(Vector2 p)
        {
            RenderTexture page = Resources.Load<UnityEngine.UIElements.PanelSettings>("Stillwind/Panel").targetTexture;
            float wide = page != null ? page.width : Screen.width, high = page != null ? page.height : Screen.height;
            return new Vector2(p.x * wide / 1280f, Screen.height - p.y * high / 800f);
        }

        void Move(Vector2 way, Step s) => InputSystem.QueueStateEvent(mouse, new MouseState { position = Pixel(pointer), delta = way }.WithButton(MouseButton.Left, s.Left).WithButton(MouseButton.Right, s.Right));
    }
}
