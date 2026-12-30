using System;
using UnityEngine;

namespace Stillwind
{
    public enum MoveState { Ground, Air, Glide, Swim, Attached }
    /// <summary>Body positions for things that take hold of the player.</summary>
    public enum PlayerPose { Stand, SitBench, SitGround, LieDown, Row, Push, PullLever, Swing, Ride, Crouch, Tow, Sleep }

    /// <summary>What the rest of the game may ask of the player character.</summary>
    public interface IPlayer
    {
        Transform Root { get; }
        Transform Head { get; }
        Transform HandR { get; }
        Transform HandL { get; }
        Vector3 Position { get; }          // feet
        Vector3 Velocity { get; }
        Vector3 Forward { get; }
        MoveState State { get; }
        /// <summary>0 perfectly still, 1 sprinting. Animals judge you by it.</summary>
        float Noise { get; }
        /// <summary>Stick or WASD, camera relative, on the ground plane. Still readable while attached.</summary>
        Vector3 MoveInput { get; }
        /// <summary>Raw stick or WASD, x right, y forward.</summary>
        Vector2 RawInput { get; }
        /// <summary>In a hurry: the button is held, or the stick was clicked and has not been let go of since.</summary>
        bool Hurries { get; }
        bool InteractHeld { get; }
        bool JumpPressed { get; }
        void Teleport(Vector3 feet, float yaw);
        void Launch(Vector3 velocity);
        /// <summary>Turn toward a point and touch it with the nearest hand; onTouch fires when the hand arrives.</summary>
        void Reach(Vector3 point, Action onTouch = null);
        /// <summary>Keeps the nearest hand on something that moves, such as a warm furry back. Kneels when it is low. Walking on ends it.</summary>
        void Stroke(Func<Vector3> where, float seconds);
        /// <summary>A brush in the hand that reaches, its tip right there. Asked for again and again while somebody paints.</summary>
        void Brush(Vector3 tip, Color paint);
        /// <summary>Hold on to a moving anchor. The body follows it in the given pose until Detach.</summary>
        void Attach(PlayerPose pose, Transform anchor, Transform handR = null, Transform handL = null);
        void Detach(Vector3 exitVelocity = default);
        /// <summary>Carry something small in the right hand. Pass null to empty the hand.</summary>
        void Hold(Transform item);
        Transform Held { get; }
        /// <summary>A hand is at something, or on its way there: a warm back, a canvas, a door. Nothing else may ask for it then.</summary>
        bool HandBusy { get; }
        /// <summary>Throwing motion; release fires at the moment the hand lets go, with the aim direction.</summary>
        void Throw(Action<Vector3, Vector3> release);
        void LookAt(Vector3 point, float seconds);
        /// <summary>Step back until this far away, for as long as it is called and nobody steers.</summary>
        void KeepAway(Vector3 from, float distance);
        void Emote(string name);           // wave, cheer, sit, stretch
    }

    public static class Player
    {
        public static IPlayer Current;
        public static bool Exists => Current != null && Current.Root != null;
    }

    /// <summary>One camera move of a short film: glide from one view to another while looking at something.</summary>
    [Serializable]
    public struct Shot
    {
        public Vector3 From, To, LookFrom, LookTo;
        public float Seconds, FovFrom, FovTo;
        public string Caption;
        /// <summary>Set to keep something that moves in the picture: the looks are then points in its own axes. With Rides the camera goes along too.</summary>
        public Transform Track;
        public bool Rides;
        /// <summary>When the edge of the picture would cut through the explorer, they are left out of it.</summary>
        public bool Tidy;
        /// <summary>The picture is about something else: the explorer is never in it.</summary>
        public bool Alone;
        /// <summary>With "Less camera movement" a shot is a still picture. How far along the way it is best, 0 to 1; without it that is worked out.</summary>
        public float? Rest;
        public Shot(Vector3 from, Vector3 to, Vector3 look, float seconds, float fov = 50f, string caption = null)
        { From = from; To = to; LookFrom = LookTo = look; Seconds = seconds; FovFrom = FovTo = fov; Caption = caption; Track = null; Rides = Tidy = Alone = false; Rest = null; }
    }

    public interface ICameraRig
    {
        Camera Camera { get; }
        /// <summary>Yaw the player currently looks along, in degrees.</summary>
        float Yaw { get; }
        bool InFilm { get; }
        void PlayFilm(Shot[] shots, Action done = null);
        void Shake(float strength, float seconds = 0.4f);
        /// <summary>Pull back, widen or offset the view while something is going on. side: metres to its right. Call Relax to return.</summary>
        void Frame(float distance, float height, float fov, float side = 0f);
        void Relax();
        /// <summary>Step aside until the player no longer hides this point. Whoever looks around themselves is left alone.</summary>
        void Regard(Vector3 point, float seconds, float side = 34f);
        /// <summary>Turn until something further away is in the picture, even when it is behind. For what has just flown off. Any touch of the view ends it.</summary>
        void Toward(Vector3 point, float seconds);
        /// <summary>Like Regard, and lean in, because it is small. Walking on or looking around ends it. side: 0 lets the view choose; more
        /// than 90 means that it sits on the explorer, who is then looked at from the front.</summary>
        void Closer(Vector3 point, float seconds, float side = 0f);
        /// <summary>Come round until the view looks along this yaw, to share what somebody on a seat looks at, or somebody who stands still. A hand on
        /// the mouse ends it. give: how many degrees beside that will do when a wall is in the way.</summary>
        void Behind(float yaw, float give = 0f);
        void Snap();
    }

    public static class Cam { public static ICameraRig Rig; }

    /// <summary>Sound effects by file name, for example Sfx.Play("bell_small", pos). Numbered files are picked at random.</summary>
    public interface ISfx
    {
        void Play(string name, Vector3 position, float volume, float pitch, float range);
        void Play2D(string name, float volume, float pitch);
        /// <summary>A looping sound that follows a transform. Dispose it to fade out and stop.</summary>
        ISoundLoop Loop(string name, Transform follow, float volume, float range);
    }

    public interface ISoundLoop : IDisposable { float Volume { get; set; } float Pitch { get; set; } }

    public static class Sfx
    {
        public static ISfx Backend;
        public static void Play(string name, Vector3 position, float volume = 1f, float pitch = 1f, float range = 40f) => Backend?.Play(name, position, volume, pitch, range);
        public static void Play2D(string name, float volume = 1f, float pitch = 1f) => Backend?.Play2D(name, volume, pitch);
        public static ISoundLoop Loop(string name, Transform follow, float volume = 1f, float range = 40f) => Backend?.Loop(name, follow, volume, range) ?? Silent.Instance;

        sealed class Silent : ISoundLoop
        {
            public static readonly Silent Instance = new Silent();
            public float Volume { get; set; }
            public float Pitch { get; set; }
            public void Dispose() { }
        }
    }

    /// <summary>Messages on screen.</summary>
    public interface IHud
    {
        /// <summary>Show what the interact button does right now. progress is 0..1 for hold actions, below 0 for a tap.</summary>
        void Prompt(string text, Vector3 worldPoint, float progress);
        void ClearPrompt();
        /// <summary>A card with something new. sketch: the name of a small drawing in UiSketch, for things that have no page in the journal.</summary>
        void Toast(string title, string body, string sketch = null);
        /// <summary>Speech bubble above a villager. Null text hides it.</summary>
        void Say(Transform speaker, string name, string text);
        void Caption(string text, float seconds);
        void Hint(string text, float seconds);
        void Fade(float to, float seconds, Action done = null);
        /// <summary>Wide letters are on the screen, or come next. Whoever has nothing urgent to say waits.</summary>
        bool Loud { get; }
    }

    public static class Hud { public static IHud Screen; }

    public enum FxKind { Dust, Leaves, Petals, Splash, SplashBig, Ripple, Sparkle, Snow, Hearts, Notes, Smoke, Embers, WindRing, GlowBurst, Feathers, Grass, Sand }

    /// <summary>One-shot visual effects.</summary>
    public interface IFx
    {
        void Play(FxKind kind, Vector3 position, Vector3 direction, float scale, Color tint);
        /// <summary>A disturbance in water, for splashes, wading and skipping stones.</summary>
        void Ripple(Vector3 position, float radius, float strength);
        /// <summary>Press plants down (and leave footprints in sand and snow) around a point.</summary>
        void Trample(Vector3 position, float radius, float strength, float imprint);
        /// <summary>Make trees and bushes near a point rustle.</summary>
        void Shake(Vector3 position, float radius);
    }

    public static class Fx
    {
        public static IFx Backend;
        public static void Play(FxKind kind, Vector3 position, Vector3 direction = default, float scale = 1f) => Backend?.Play(kind, position, direction, scale, Color.white);
        public static void Play(FxKind kind, Vector3 position, Vector3 direction, float scale, Color tint) => Backend?.Play(kind, position, direction, scale, tint);
        public static void Ripple(Vector3 position, float radius = 0.4f, float strength = 1f) => Backend?.Ripple(position, radius, strength);
        public static void Trample(Vector3 position, float radius, float strength = 1f, float imprint = 0f) => Backend?.Trample(position, radius, strength, imprint);
        public static void Shake(Vector3 position, float radius = 2.5f) => Backend?.Shake(position, radius);
    }

    public enum GameMode { Title, Play, Film, Photo, Journal, Paused }

    /// <summary>Which mode the game is in. Input, camera and UI all listen to this.</summary>
    public static class Game
    {
        public static GameMode Mode { get; private set; } = GameMode.Title;
        public static event Action<GameMode, GameMode> ModeChanged;
        public static bool Playing => Mode == GameMode.Play;
        public static void Enter(GameMode m)
        {
            if (m == Mode) return;
            var old = Mode;
            Mode = m;
            ModeChanged?.Invoke(old, m);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Mode = GameMode.Title; ModeChanged = null;
            Player.Current = null; Cam.Rig = null; Sfx.Backend = null; Hud.Screen = null; Fx.Backend = null;
        }
    }
}
