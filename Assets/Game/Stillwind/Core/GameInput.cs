using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Stillwind
{
    /// <summary>All controls in one place, for keyboard and mouse and for gamepads.</summary>
    public static class GameInput
    {
        public static InputAction Move, Look, Jump, Sprint, Walk, WalkOn, Interact, Use, Journal, Map, Photo, Pause, Zoom, Distance, Emote, Up, Down, Accept, Back, Navigate, Shutter, NextFilter;
        static InputActionMap s_Map;
        /// <summary>True while the last thing touched was a gamepad. Prompts switch glyphs by it.</summary>
        public static bool Gamepad { get; private set; }
        /// <summary>The gamepad in the player's hands, not a second one that lies on the table.</summary>
        public static UnityEngine.InputSystem.Gamepad Pad { get; private set; }
        /// <summary>It has just gone: its battery is empty, or the cable fell out. Whoever answers this sets it back.</summary>
        public static bool PadLost { get; set; }
        /// <summary>Set by the test bot. When not null it replaces the player's hands.</summary>
        public static Vector2? FakeMove, FakeLook;
        public static bool FakeJump, FakeInteract, FakeSprint, FakeEmote, FakeUse, FakeWalkOn;

        public static Vector2 MoveValue => FakeMove ?? InHand(Move);
        public static Vector2 LookValue => FakeLook ?? InHand(Look);

        /// <summary>Only what is in the player's hands counts: a desk shakes the mouse, and the worn stick of a gamepad that lies on it never quite rests.</summary>
        static Vector2 InHand(InputAction a)
        {
            InputDevice by = a?.activeControl?.device;
            bool mouse = by is Mouse, pad = by is UnityEngine.InputSystem.Gamepad;
            if (by == null || mouse && Gamepad || pad && (!Gamepad || by != Pad)) return Vector2.zero;
            return a.ReadValue<Vector2>() * (mouse ? 0.05f * Points(by) : 1f);
        }

        internal static bool OnMac => Application.platform is RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor;

        /// <summary>On a Mac the Input System gives only a quarter of the way the pointer goes, and that is meant to be so (Unity's issue UUM-148888). One swipe over the
        /// whole screen turned the view by 35 degrees. The mouse of a test or a robot says what it means.</summary>
        static float Points(InputDevice mouse) => (mouse.native || AnyMouse) && OnMac ? s_Points : 1f;
        /// <summary>A test lets its mouse pass for a real one.</summary>
        internal static bool AnyMouse;

        static Vector2 s_PointerAt;
        static float s_PointerWay, s_MouseWay, s_Points = 4f;
        static int s_PointerFree = -10;

        static Vector2 s_Pointer;
        static float s_PointerMoved = -10f;

        /// <summary>Whether the pointer itself has moved a moment ago. The first news of it that reaches a page never says how far it has come: whoever landed on a row in one
        /// jump, with a pen for example, found it dark. And a row that slides in under a resting pointer must not be chosen by that.</summary>
        public static bool PointerMoves
        {
            get { Follow(); return Time.realtimeSinceStartup - s_PointerMoved < 0.2f; }
        }

        /// <summary>Called once in every picture.</summary>
        internal static void Follow()
        {
            if (Pointer.current == null) return;
            Vector2 at = Pointer.current.position.ReadValue();
            if ((at - s_Pointer).sqrMagnitude < 0.01f) return;
            s_Pointer = at;
            if (Cursor.lockState == CursorLockMode.None) s_PointerMoved = Time.realtimeSinceStartup;
        }

        /// <summary>A quarter of the way, or all of it? A view that turns four times too fast would be worse than one that turns too slowly, and no test can try it. So the
        /// game looks for itself, but only on the title page, before anybody turns a view: nobody shall come out of the settings with another mouse than they went in with.
        /// It writes into the log what it has found.</summary>
        internal static void Compare()
        {
            Mouse m = Mouse.current;
            if (m == null || !m.native || s_MouseWay < 0f) return;
            if (Game.Mode == GameMode.Title)
            {
                Vector2 at = m.position.ReadValue();
                if (Cursor.lockState == CursorLockMode.None && at.x > 3f && at.x < Screen.width - 3f)
                {
                    // whoever comes back from another window comes back at another place
                    if (s_PointerFree == Time.frameCount - 1) Compared(at.x - s_PointerAt.x, m.delta.ReadValue().x);
                    s_PointerFree = Time.frameCount;
                }
                s_PointerAt = at;
                if (s_MouseWay < 150f) return;
            }
            if (s_MouseWay < Enough) return;
            Debug.Log($"Stillwind: for one unit of the mouse the pointer goes {s_PointerWay / s_MouseWay:F2} pixels, in a picture {Screen.width} pixels wide on a screen of {Display.main.systemWidth}.");
            s_MouseWay = -1f;
        }

        const float Enough = 20f;

        /// <summary>How far the pointer went in one picture, in pixels, and what the mouse said about it.</summary>
        static void Compared(float pointer, float mouse)
        {
            if (mouse == 0f) return; // the pointer was put somewhere, nobody moved it
            s_PointerWay += Mathf.Abs(pointer);
            s_MouseWay += Mathf.Abs(mouse);
            // A point of the screen is one pixel or two. So the whole way makes 1 or 2 pixels for each unit, and a quarter of it 4 or 8.
            if (s_MouseWay >= Enough) s_Points = s_PointerWay / s_MouseWay < 2.8f ? 1f : 4f;
        }

        static float s_Rolls, s_Rolled;
        static int s_RolledAt = -100;

        /// <summary>How many notches the wheel goes on in this picture. Two fingers on a trackpad go on rolling for a second after they have left it, and all of that at
        /// once threw the camera from one end to the other: so there are most of them in a second, and what is too much is forgotten.</summary>
        public static float Wheel(float most)
        {
            if (s_RolledAt == Time.frameCount) return s_Rolled;
            if (Time.frameCount - s_RolledAt > 5) s_Rolls = 0f; // nobody has asked for a while
            s_RolledAt = Time.frameCount;
            float roll = Zoom != null ? Zoom.ReadValue<float>() : 0f;
            if (Mathf.Abs(roll) > 10f) roll /= 120f; // some mice count a notch as 120
            if (roll * s_Rolls < 0f) s_Rolls = 0f;
            float keep = roll == 0f ? Mathf.Abs(s_Rolls) : Mathf.Abs(roll - Mathf.Round(roll)) < 0.001f ? 6f : 1.5f; // whole notches come from a wheel, and each of them is meant
            s_Rolls = Mathf.Clamp(s_Rolls + roll, -keep, keep);
            most *= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            s_Rolled = Mathf.Clamp(s_Rolls, -most, most);
            s_Rolls -= s_Rolled;
            return s_Rolled;
        }
        public static bool JumpDown => FakeJump || Pressed(Jump);
        public static bool JumpHeld => FakeJump || Held(Jump);
        public static bool InteractDown => FakeInteract || Pressed(Interact);
        public static bool InteractHeld => FakeInteract || Held(Interact);
        /// <summary>Down or held: throwing, casting, playing.</summary>
        public static bool UseHeld => FakeUse || (Use != null && !Blind && (Use.WasPressedThisFrame() || Use.IsPressed()));

        static float s_BlindUntil;
        /// <summary>The click that brings the window back is no throw. On a Mac the engine may even believe that this button is still down.</summary>
        static bool Blind
        {
            get
            {
                if (s_BlindUntil <= 0f) return false;
                if (Time.unscaledTime < s_BlindUntil || Use.IsPressed()) return true;
                s_BlindUntil = 0f;
                return false;
            }
        }

        /// <summary>Another window was in front, and keys went up there without the game hearing of it: a Cmd that seems to be held for ever would switch off all the others.</summary>
        static void Focus(bool on)
        {
            if (!on) return;
            if (Keyboard.current != null) InputSystem.ResetDevice(Keyboard.current);
            s_Theirs.Clear();
            s_BlindUntil = Time.unscaledTime + 0.3f;
        }
        public static bool EmoteDown => FakeEmote || Pressed(Emote);
        /// <summary>Go on walking by yourself, or stop it.</summary>
        public static bool WalkOnDown => FakeWalkOn || Pressed(WalkOn);
        public static bool SprintHeld => FakeSprint || (Sprint != null && Sprint.IsPressed());
        /// <summary>It is the right Shift. Windows asks a question when that one is held for eight seconds, so a tap has to be enough.</summary>
        public static bool SprintRight => Sprint?.activeControl is KeyControl { keyCode: Key.RightShift };

        /// <summary>Together with Alt, Cmd or the Windows key a key belongs to the computer: Tab goes to another window, Enter fills the screen, R records it. What counts
        /// is the moment of the press: whoever lets go of Alt first means the computer all the same, and whoever takes a picture of the screen keeps the rope in the hand.</summary>
        static readonly HashSet<InputAction> s_Theirs = new HashSet<InputAction>();
        static bool Switching
        {
            get { Keyboard k = Keyboard.current; return k != null && (k.leftAltKey.isPressed || k.rightAltKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed); }
        }
        /// <summary>Its last press was meant for the computer.</summary>
        public static bool Theirs(InputAction a) => s_Theirs.Contains(a);
        static bool Pressed(InputAction a) => a != null && a.WasPressedThisFrame() && !Theirs(a);
        static bool Held(InputAction a) => a != null && a.IsPressed() && !Theirs(a);

        /// <summary>What to print on the button in a prompt: "E" or "X".</summary>
        public static string InteractGlyph => Gamepad ? "X" : "E";
        public static string JumpGlyph => Gamepad ? "A" : "Space";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Enable()
        {
            s_Map?.Dispose();
            s_Theirs.Clear();
            FakeMove = FakeLook = null;
            FakeJump = FakeInteract = FakeSprint = FakeEmote = FakeUse = FakeWalkOn = false;
            var m = s_Map = new InputActionMap("Stillwind");
            Move = m.AddAction("Move", InputActionType.Value);
            Move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            Move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            Move.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone(min=0.12)");
            Look = m.AddAction("Look", InputActionType.Value);
            Look.AddBinding("<Mouse>/delta");
            Look.AddBinding("<Gamepad>/rightStick").WithProcessor("stickDeadzone(min=0.12)");
            Jump = Button("Jump", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            // whoever walks with the arrows finds everything else beside them: the right Shift, the right Ctrl and Enter
            Sprint = Button("Sprint", "<Keyboard>/leftShift", "<Keyboard>/rightShift", "<Gamepad>/leftStickPress", "<Gamepad>/rightTrigger");
            Walk = Button("Walk", "<Keyboard>/leftCtrl", "<Keyboard>/rightCtrl", "<Keyboard>/c"); // on a Mac Ctrl and Space change the keyboard's language, Ctrl and an arrow the desktop
            WalkOn = Button("WalkOn", "<Keyboard>/r");
            Interact = Button("Interact", "<Keyboard>/e", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/buttonWest");
            Use = Button("Use", "<Mouse>/leftButton", "<Gamepad>/buttonNorth", "<Gamepad>/leftTrigger"); // the thumb of the upper button is needed for aiming
            Journal = Button("Journal", "<Keyboard>/tab", "<Keyboard>/j", "<Gamepad>/select");
            Map = Button("Map", "<Keyboard>/m", "<Gamepad>/dpad/right");
            Photo = Button("Photo", "<Keyboard>/p", "<Gamepad>/dpad/up");
            Pause = Button("Pause", "<Keyboard>/escape", "<Gamepad>/start");
            Emote = Button("Emote", "<Keyboard>/g", "<Gamepad>/dpad/down");
            Zoom = m.AddAction("Zoom", InputActionType.Value);
            Zoom.AddBinding("<Mouse>/scroll/y");
            Distance = Button("Distance", "<Gamepad>/rightStickPress");
            Up = Button("Up", "<Keyboard>/e", "<Gamepad>/rightShoulder");
            Down = Button("Down", "<Keyboard>/q", "<Gamepad>/leftShoulder");
            Accept = Button("Accept", "<Keyboard>/enter", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            Back = Button("Back", "<Keyboard>/escape", "<Gamepad>/buttonEast");
            Shutter = Button("Shutter", "<Mouse>/leftButton", "<Keyboard>/space", "<Gamepad>/rightTrigger");
            NextFilter = Button("NextFilter", "<Keyboard>/f", "<Gamepad>/buttonNorth");
            Navigate = m.AddAction("Navigate", InputActionType.Value);
            Navigate.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            Navigate.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            Navigate.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone(min=0.4)");
            Navigate.AddBinding("<Gamepad>/dpad");
            foreach (var a in m.actions) a.performed += Seen;
            m.Enable();
            Pad = null;
            PadLost = false;
            s_BlindUntil = s_PointerWay = s_MouseWay = 0f;
            Application.focusChanged -= Focus;
            Application.focusChanged += Focus;
            InputSystem.onDeviceChange -= Gone;
            InputSystem.onDeviceChange += Gone;

            InputAction Button(string name, params string[] paths)
            {
                var a = m.AddAction(name, InputActionType.Button);
                foreach (var p in paths) a.AddBinding(p);
                return a;
            }
        }

        static void Seen(InputAction.CallbackContext c)
        {
            if (Switching && c.control.device is Keyboard) s_Theirs.Add(c.action); else s_Theirs.Remove(c.action);
            var pad = c.control.device as UnityEngine.InputSystem.Gamepad;
            if (c.valueType == typeof(Vector2))
            {
                // a worn stick trembles beside its middle, and a mouse on a desk moves by a point: nobody means anything by that
                float far = c.ReadValue<Vector2>().sqrMagnitude;
                if (pad != null ? far < 0.1f * 0.1f : Gamepad && c.control.device is Mouse && far < 3f * 3f) return;
            }
            Gamepad = pad != null;
            if (pad == null) return;
            Pad = pad;
            PadLost = false;
        }

        static void Gone(InputDevice device, InputDeviceChange how)
        {
            if (device != Pad || how != InputDeviceChange.Removed && how != InputDeviceChange.Disconnected) return;
            Pad = null;
            if (!Gamepad) return;
            Gamepad = false; // the prompts name keys again, with which one can go on
            PadLost = true;
        }
    }
}
