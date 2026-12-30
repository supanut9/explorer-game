using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace Stillwind
{
    enum UiKey { Move, Look, Jump, Interact, Journal, Photo, Pause, Back, Accept, Up, Down, Zoom, Shutter, NextFilter, Emote, Arrows, Sprint, Walk, Use, Forward, Map, Distance, WalkOn, RightButton, RightShift }

    /// <summary>Questions about the controls that only the interface asks. Everything still comes from GameInput.</summary>
    static class UiKeys
    {
        static int s_Quiet = -1;

        // what the makers print on the lower, right, left and upper button, the shoulders, the right trigger, the two small ones, the left trigger and a click of the right stick
        static readonly string[] s_Xbox = { "A", "B", "X", "Y", "LB", "RB", "RT", "View", "Menu", "LT", "RS" }, s_DualShock = { "Cross", "Circle", "Square", "Triangle", "L1", "R1", "R2", "Share", "Options", "L2", "R3" },
            s_DualSense = { "Cross", "Circle", "Square", "Triangle", "L1", "R1", "R2", "Create", "Options", "L2", "R3" }, s_Switch = { "B", "A", "Y", "X", "L", "R", "ZR", "Minus", "Plus", "ZL", "RS" };
        const string Usual = "WASDEQPFGMRC";
        static readonly string[] s_Letters = new string[Usual.Length];
        static string[] s_Buttons = s_Xbox;
        static string s_Walk, s_Layout;
        static Gamepad s_Pad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Quiet = -1; s_Buttons = s_Xbox; s_Walk = s_Layout = null; s_Pad = null; }

        /// <summary>What is printed on the key or button, for the device in the player's hands.</summary>
        public static string Glyph(UiKey k)
        {
            bool pad = GameInput.Gamepad;
            if (pad) Buttons(); else Prints();
            switch (k)
            {
                case UiKey.Move: return pad ? "Left stick" : s_Walk;
                case UiKey.Forward: return pad ? "Left stick up" : s_Letters[0];
                case UiKey.Look: return pad ? "Right stick" : "Mouse";
                case UiKey.Jump: return pad ? s_Buttons[0] : "Space";
                case UiKey.Interact: return pad ? s_Buttons[2] : s_Letters[4];
                case UiKey.Journal: return pad ? s_Buttons[7] : "Tab";
                case UiKey.Map: return pad ? "D-pad right" : s_Letters[9];
                case UiKey.Photo: return pad ? "D-pad up" : s_Letters[6];
                case UiKey.Pause: return pad ? s_Buttons[8] : "Esc";
                case UiKey.Back: return pad ? s_Buttons[1] : "Esc";
                case UiKey.Accept: return pad ? s_Buttons[0] : "Enter";
                case UiKey.Up: return pad ? s_Buttons[5] : s_Letters[4];
                case UiKey.Down: return pad ? s_Buttons[4] : s_Letters[5];
                case UiKey.Zoom: return pad ? "D-pad" : "Wheel";
                case UiKey.Shutter: return pad ? s_Buttons[6] : "Space";
                case UiKey.NextFilter: return pad ? s_Buttons[3] : s_Letters[7];
                case UiKey.Emote: return pad ? "D-pad down" : s_Letters[8];
                case UiKey.Arrows: return pad ? "D-pad" : "Arrows";
                case UiKey.Sprint: return pad ? s_Buttons[6] : "Shift";
                case UiKey.Walk: return pad ? "Left stick" : GameInput.OnMac ? s_Letters[11] : "Ctrl"; // both work everywhere
                case UiKey.WalkOn: return pad ? "" : s_Letters[10];
                case UiKey.Use: return !pad ? "Left button" : GameInput.Use != null && GameInput.Use.IsPressed() && GameInput.Use.activeControl == GameInput.Pad?.buttonNorth ? s_Buttons[3] : s_Buttons[9]; // both do it: "let go of" the one that is held
                case UiKey.RightButton: return pad ? s_Buttons[7] : "Right button"; // on a gamepad the button of the journal does it alone
                case UiKey.RightShift: return pad ? s_Buttons[6] : "Right Shift"; // a tap on it is enough, the left one is held
                case UiKey.Distance: return pad ? s_Buttons[10] : "Wheel";
                default: return "";
            }
        }

        static void Buttons()
        {
            Gamepad g = GameInput.Pad ?? Gamepad.current;
            if (g == null || g == s_Pad) return;
            s_Pad = g;
            string make = g.layout ?? "";
            bool Is(string part) => make.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0;
            s_Buttons = Is("DualSense") ? s_DualSense : Is("DualShock") ? s_DualShock : Is("Switch") ? s_Switch : s_Xbox;
        }

        /// <summary>The keys are bound by their place, and a French keyboard prints Z Q S D there. Thai and Russian keyboards carry the Latin letters too.</summary>
        static void Prints()
        {
            Keyboard k = Keyboard.current;
            string layout = k != null ? k.keyboardLayout : null;
            if (s_Walk != null && layout == s_Layout) return;
            s_Layout = layout;
            bool latin = k != null;
            for (int i = 0; i < Usual.Length; i++)
            {
                string name = k != null ? k[Place(i)].displayName : null;
                latin &= name != null && name.Length == 1 && name[0] > ' ' && name[0] < 127;
                s_Letters[i] = latin ? name.ToUpperInvariant() : "";
            }
            if (!latin) for (int i = 0; i < Usual.Length; i++) s_Letters[i] = Usual[i].ToString();
            s_Walk = s_Letters[0] + " " + s_Letters[1] + " " + s_Letters[2] + " " + s_Letters[3];
        }

        static Key Place(int i)
        {
            switch (Usual[i])
            {
                case 'W': return Key.W;
                case 'A': return Key.A;
                case 'S': return Key.S;
                case 'D': return Key.D;
                case 'E': return Key.E;
                case 'Q': return Key.Q;
                case 'P': return Key.P;
                case 'F': return Key.F;
                case 'M': return Key.M;
                case 'R': return Key.R;
                case 'C': return Key.C;
                default: return Key.G;
            }
        }

        /// <summary>Pressed in this frame, and no other screen has used up the frame's presses. Together with Alt or Cmd a key belongs to the computer: Tab goes to
        /// another window, M puts this one away, Enter makes it fill the screen.</summary>
        public static bool Down(InputAction a) => a != null && s_Quiet != Time.frameCount && a.WasPressedThisFrame() && !GameInput.Theirs(a);
        public static bool Held(InputAction a) => a != null && a.IsPressed();
        /// <summary>Uses up every press of this frame, so one key never closes one screen and opens another.</summary>
        public static void Swallow() => s_Quiet = Time.frameCount;
        /// <summary>True when the press came from a gamepad: its cross means "photo" while walking and "next" in a menu.</summary>
        public static bool ByPad(InputAction a) => a.activeControl != null && a.activeControl.device is Gamepad;
        public static bool ByMouse(InputAction a) => a.activeControl != null && a.activeControl.device is Mouse;
        /// <summary>The right mouse button, pressed in this frame. No action uses it.</summary>
        public static bool RightButton => s_Quiet != Time.frameCount && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
        public static bool BySpace(InputAction a) => a.activeControl is KeyControl key && key.keyCode == Key.Space;

        /// <summary>Walking keys and left stick only.</summary>
        public static Vector2 Letters()
        {
            if (GameInput.FakeMove.HasValue) return GameInput.FakeMove.Value;
            Vector2 v = Vector2.zero;
            if (GameInput.Move == null) return v;
            var controls = GameInput.Move.controls;
            for (int i = 0; i < controls.Count; i++)
            {
                if (controls[i] is StickControl) { if (GameInput.Move.activeControl == controls[i]) v += GameInput.Move.ReadValue<Vector2>(); } // with the dead zone
                else if (controls[i] is KeyControl key && key.isPressed) v += Way(key.keyCode, false);
            }
            return Vector2.ClampMagnitude(v, 1f);
        }

        /// <summary>Arrow keys and the gamepad's cross only.</summary>
        public static Vector2 Arrows()
        {
            Vector2 v = Vector2.zero;
            if (GameInput.Navigate == null) return v;
            var controls = GameInput.Navigate.controls;
            for (int i = 0; i < controls.Count; i++)
            {
                if (controls[i] is DpadControl cross) v += cross.ReadValue();
                else if (controls[i] is KeyControl key && key.isPressed) v += Way(key.keyCode, true);
            }
            return Vector2.ClampMagnitude(v, 1f);
        }

        static Vector2 Way(Key k, bool arrows)
        {
            if (arrows)
                switch (k)
                {
                    case Key.UpArrow: return Vector2.up;
                    case Key.DownArrow: return Vector2.down;
                    case Key.LeftArrow: return Vector2.left;
                    case Key.RightArrow: return Vector2.right;
                    default: return Vector2.zero;
                }
            switch (k)
            {
                case Key.W: return Vector2.up;
                case Key.S: return Vector2.down;
                case Key.A: return Vector2.left;
                case Key.D: return Vector2.right;
                default: return Vector2.zero;
            }
        }
    }

    /// <summary>A small key drawn on paper. Changes its letter when the player switches between keyboard and gamepad.</summary>
    sealed class KeyCap : Phrase
    {
        UiKey key;
        string printed;

        public KeyCap(UiKey key, VisualElement parent = null) : base(UiKeys.Glyph(key), UiFont.Serif)
        {
            this.key = key;
            printed = UiKeys.Glyph(key);
            Ui.Dress(this, "key", parent);
        }

        /// <summary>"Mouse" and "Arrows" are words, "Esc" and "E" stand on the keyboard.</summary>
        protected override string Speak(string words)
        {
            string said = Lingo.Key(words);
            EnableInClassList("key-thai", said.Length > 0 && said[0] >= '\u0E00' && said[0] <= '\u0E7F'); // it has marks below the line
            return said;
        }

        /// <summary>Shows another key from now on.</summary>
        public void Use(UiKey other) { key = other; Refresh(); }

        /// <summary>True when the letter changed.</summary>
        public bool Refresh()
        {
            string now = UiKeys.Glyph(key);
            if (now == printed) return false;
            text = printed = now;
            return true;
        }
    }

    /// <summary>A line of text with keys in it: "[Jump] jump, and again to glide". A dark strip behind it keeps it readable on snow and sand. On a page with a
    /// free pointer every key is a button as well, together with its words: whoever plays with one hand on the mouse needs no keyboard there.</summary>
    sealed class KeyLine : VisualElement
    {
        /// <summary>One key and the words that belong to it.</summary>
        sealed class KeyButton : VisualElement
        {
            public readonly UiKey Key;

            public KeyButton(UiKey key, KeyLine line, VisualElement parent)
            {
                Key = key;
                Ui.Dress(this, "key-spot", parent);
                RegisterCallback<PointerEnterEvent>(_ => line.Over(this));
                RegisterCallback<PointerMoveEvent>(_ => line.Over(this)); // the page was not ready yet when the pointer came
                RegisterCallback<PointerLeaveEvent>(_ => line.Off(this));
                RegisterCallback<PointerDownEvent>(e => line.Pressed(this, e));
            }
        }

        readonly List<KeyCap> caps = new List<KeyCap>();
        readonly UiFont font;
        readonly string textClass;
        readonly VisualElement strip;
        readonly UiClick click;
        VisualElement pair;
        KeyButton spot, lit;
        System.Func<UiKey, System.Action> does;
        string pattern;

        public KeyLine(string classes, string textClass, UiFont font, VisualElement parent = null)
        {
            this.font = font;
            this.textClass = textClass;
            pickingMode = PickingMode.Ignore;
            Ui.Dress(this, "key-line " + classes, parent);
            strip = Ui.Box("strip key-strip", this);
            click = new UiClick(strip); // the strip stays when the line is written anew between down and up
            Ui.Show(strip, false);
        }

        /// <summary>What a click on a key of this line does right now, or null when it does nothing. Set it before the first line; without it the line is only read.</summary>
        public System.Func<UiKey, System.Action> Does
        {
            get => does;
            set { does = value; strip.pickingMode = value != null ? PickingMode.Position : PickingMode.Ignore; } // a click between two keys goes nowhere, and not to the dark behind the page
        }

        void Over(KeyButton s)
        {
            if (lit == s || GameInput.Gamepad || does(s.Key) == null) return;
            Off(lit);
            lit = s;
            s.AddToClassList("lit");
            Sfx.Play2D("ui_move", 0.3f, 1.04f);
        }

        void Off(KeyButton s)
        {
            if (s == null) return;
            s.RemoveFromClassList("lit");
            s.RemoveFromClassList("down");
            if (lit == s) lit = null;
        }

        void Pressed(KeyButton s, PointerDownEvent e)
        {
            if (e.button != 0) return;
            e.StopPropagation();
            System.Action act = does(s.Key);
            if (act == null) return;
            s.AddToClassList("down");
            UiKey key = s.Key;
            click.Begin(e, s.worldBound, () => { if (does(key) != null) act(); }, () => s.RemoveFromClassList("down")); // unless the page was put away meanwhile
        }

        public void Set(string line)
        {
            if (line == pattern) return;
            pattern = line;
            Again();
        }

        /// <summary>Writes the line once more, because the player speaks another language now.</summary>
        public void Again()
        {
            string line = Lingo.Say(pattern);
            strip.Clear();
            caps.Clear();
            lit = spot = null;
            Ui.Show(strip, !string.IsNullOrEmpty(line));
            if (string.IsNullOrEmpty(line)) return;
            int at = 0;
            pair = null;
            while (at < line.Length)
            {
                int open = line.IndexOf('[', at), close = open < 0 ? -1 : line.IndexOf(']', open);
                if (close < 0 || !System.Enum.TryParse(line.Substring(open + 1, close - open - 1), out UiKey key))
                {
                    Words(line.Substring(at));
                    return;
                }
                Words(line.Substring(at, open - at), true);
                pair ??= Ui.Box("key-pair", strip);
                if (does != null) spot = new KeyButton(key, this, pair);
                caps.Add(new KeyCap(key, spot ?? pair));
                at = close + 1;
            }
        }

        void Words(string words, bool more = false)
        {
            words = words.Trim();
            if (words.Length == 0) return;
            string place = pair == null ? more ? " key-next" : "" : ".,!?:;".IndexOf(words[0]) >= 0 ? " key-ends" : ""; // a key in the middle of a sentence
            spot?.AddToClassList("key-said");
            Ui.Text(words, textClass + place, font, spot ?? pair ?? strip);
            pair = spot = null; // the next key begins the next pair, and a line that is too long breaks between pairs
        }

        public void Refresh()
        {
            for (int i = 0; i < caps.Count; i++) caps[i].Refresh();
            if (lit != null && GameInput.Gamepad) Off(lit); // the pointer has gone
        }
    }
}
