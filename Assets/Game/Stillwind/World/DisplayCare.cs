using UnityEngine;
using UnityEngine.InputSystem;

namespace Stillwind
{
    /// <summary>The engine keeps the display on for as long as a game runs. That is right while somebody plays or sits on a bench and looks at the stars. But a game
    /// that was left at its title or in the pause menu should not keep a computer awake and unlocked all night, so after a while without a key,
    /// a movement of the mouse or a gamepad the display may go to sleep again. So does a
    /// game that lies in the background, and a robot without a window.</summary>
    public sealed class DisplayCare : MonoBehaviour
    {
        public const float InMenus = 120f, InTheWorld = 900f; // seconds without a sign of life
        float quiet;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Make()
        {
            if (Application.isEditor) return;
            var g = new GameObject("Display");
            DontDestroyOnLoad(g);
            g.AddComponent<DisplayCare>();
        }

        void Update()
        {
            quiet = Touched() ? 0f : quiet + Time.unscaledDeltaTime;
            Rest(Application.isBatchMode || !Application.isFocused || MayRest(Game.Mode, quiet));
        }

        /// <summary>In the background nothing is updated any more, so the wish to keep the display on would hold until somebody comes back.</summary>
        void OnApplicationFocus(bool on) { if (!on) Rest(true); }

        static void Rest(bool may)
        {
            int wish = may ? SleepTimeout.SystemSetting : SleepTimeout.NeverSleep;
            if (Screen.sleepTimeout != wish) Screen.sleepTimeout = wish;
        }

        public static bool MayRest(GameMode mode, float quiet) =>
            quiet > (mode == GameMode.Title || mode == GameMode.Paused || mode == GameMode.Journal ? InMenus : InTheWorld);

        static bool Touched()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.isPressed) return true;
            if (Mouse.current != null && (Mouse.current.delta.ReadValue().sqrMagnitude > 0f || Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed)) return true;
            if (Gamepad.current == null) return false;
            foreach (var c in Gamepad.current.allControls) if (c is UnityEngine.InputSystem.Controls.ButtonControl b && b.isPressed) return true;
            return Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.05f || Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.05f;
        }
    }
}
