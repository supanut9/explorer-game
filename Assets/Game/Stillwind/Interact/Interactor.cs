using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Decides what the interact button does: picks the best thing in front of the player, shows the prompt and passes
    /// on taps and holds. One in the scene is enough, it brings its helpers along.</summary>
    [DefaultExecutionOrder(-35)]
    public sealed class Interactor : MonoBehaviour
    {
        /// <summary>What the button would use right now, or null.</summary>
        public static Interactable Target { get; private set; }
        /// <summary>Raised when the choice changes, for outlines and other highlights.</summary>
        public static event Action<Interactable> TargetChanged;
        static Interactor s_Current;

        readonly List<Interactable> near = new List<Interactable>(32);
        Thing.Press hand, use;
        float progress, scan, air, quiet, chosenAt, roof = float.PositiveInfinity;
        Interactable read; // what the button was offered for until a moment ago
        float readFrom, readTo;
        bool attached, spent, shown, shores;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Target = null; TargetChanged = null; s_Current = null; }

        void Awake()
        {
            if (s_Current != null && s_Current != this) { Destroy(this); return; }
            s_Current = this;
            Bring<ThingClock>();
            Bring<FireLights>();
            Bring<LampLighter>();
            Bring<ShakeTree>();
            Bring<SnowPatch>();
            Bring<PlaceWatcher>();
        }

        void Bring<T>() where T : MonoBehaviour
        {
            if (FindAnyObjectByType<T>() == null) new GameObject(typeof(T).Name).AddComponent<T>().transform.SetParent(transform, false);
        }

        void OnDisable() { Choose(null); Hush(); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!shores && Island.Ready) { shores = true; StoneSkipper.FindShores(transform); }
            hand.Read(GameInput.InteractDown || GameInput.InteractHeld, dt);
            use.Read(GameInput.UseHeld, dt);
            var item = HandItem.Current;
            if (!Game.Playing || !Player.Exists) { if (item != null) item.Lower(true); Choose(null); Hush(); return; }
            IPlayer player = Player.Current;

            if (player.State == MoveState.Attached)
            {
                // Whatever holds the player owns the buttons now. A press that ends it must not start the next thing.
                attached = true;
                hand.Swallow();
                Choose(null);
                Hush();
                if (item != null) item.Carry(player, default, use, false, dt);
                return;
            }
            if (attached) { attached = false; quiet = 0.25f; hand.Swallow(); }
            else if (item == null && quiet <= 0f && player.State == MoveState.Ground && player.Held == null) HandItem.Unpack(player);
            quiet -= dt;

            bool steady = player.State == MoveState.Ground || player.State == MoveState.Swim;
            air = steady ? 0f : air + dt; // a bump in the path is not a jump
            if (air > 0.18f)
            {
                // What the hand holds can be thrown in a jump too. Under the wing both hands are busy.
                if (item != null) { if (player.State == MoveState.Air) item.Carry(player, hand, use, false, dt); else item.Lower(false); }
                Choose(null);
                Hush();
                return;
            }

            scan -= dt;
            if (scan <= 0f) { scan = 0.2f; Gather(player.Position); }
            Choose(HandItem.Aiming ? null : Pick(player));
            if (hand.Down && quiet <= 0f && item == null && Meant(player)) Choose(read);

            if (item != null)
            {
                item.Carry(player, hand, use, Target == null && quiet <= 0f, dt);
                if (Target == null)
                {
                    item = HandItem.Current;
                    if (item != null && item.Whisper(player, out string text, out Vector3 at, out float p)) Show(text, at, p); else Hush();
                    return;
                }
            }
            if (Target == null) { Hush(); return; }
            if (Target.Mode == InteractMode.Tap) Tap(player); else Hold(player, dt);
        }

        /// <summary>Somebody reads "Read the sign", presses, and has taken one more step meanwhile: they still mean the sign, and not the stool that is nearer now.</summary>
        bool Meant(IPlayer player)
        {
            if (read == null || read == Target || Time.time - readTo > 0.25f || readTo - readFrom < 0.2f || !read.Available || !read.From(player.Position) || !Home.Reaches(read)) return false;
            Vector3 d = read.Focus - player.Position;
            return new Vector2(d.x, d.z).magnitude < read.Range + (read.Mode == InteractMode.Hold ? 0.35f : 0.6f) && d.y < 2.6f;
        }

        void Tap(IPlayer player)
        {
            Show(Target.Prompt, Target.Label, -1f);
            if (!hand.Down || quiet > 0f) return;
            Look(Target, 1.8f);
            Target.Interact(player);
        }

        static void Look(Interactable at, float seconds)
        {
            if (at.Closely > 0f) Cam.Rig?.Closer(at.Focus, Mathf.Max(at.Closely, seconds));
            else if (at.Regarded) Cam.Rig?.Regard(at.Focus, seconds);
        }

        void Hold(IPlayer player, float dt)
        {
            var it = Target;
            if (hand.Down)
            {
                spent = false;
                Look(it, Mathf.Min(it.HoldSeconds, 6f) + 1.4f);
            }
            else if (hand.Held && !spent && it.HoldSeconds > 6f) Look(it, 1.4f); // as long as somebody turns the hands of the tall clock, and not for hours after
            if (hand.Held && !spent && quiet <= 0f)
            {
                progress += dt / Mathf.Max(0.05f, it.HoldSeconds);
                it.Holding(player, Mathf.Clamp01(progress));
                if (progress >= 1f)
                {
                    progress = 0f;
                    spent = true;
                    it.Interact(player);
                    return;
                }
            }
            else progress = Mathf.MoveTowards(progress, 0f, dt * 3f);
            float own = it is Thing t ? t.HoldProgress : -1f;
            Show(it.Prompt, it.Label, own >= 0f ? own : progress);
        }

        // Everything within a few steps, looked up five times a second. The list is short, so choosing can happen every frame.
        void Gather(Vector3 feet)
        {
            near.Clear();
            var all = Interactable.All;
            for (int i = 0; i < all.Count; i++)
            {
                var it = all[i];
                if (it == null) continue;
                if (it is Thing t && t.Roams) { near.Add(it); continue; }
                float r = it.Range + 7f;
                if ((it.transform.position - feet).sqrMagnitude < r * r) near.Add(it);
            }
            // a pier, a bridge or a floor overhead: its upper side, seen from above, because not every one of them has an underside
            roof = Physics.Raycast(feet + Vector3.up * 3.6f, Vector3.down, out RaycastHit h, 2f, 1, QueryTriggerInteraction.Ignore) && !PlayerBody.Loose(h.collider) ? h.point.y - 0.05f : float.PositiveInfinity;
        }

        Interactable Pick(IPlayer player)
        {
            Vector3 feet = player.Position, ahead = player.Forward, eye = feet + Vector3.up * 1.4f, look = ahead;
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            if (cam != null) { eye = cam.transform.position; look = cam.transform.forward; }
            Vector3 gaze = new Vector3(look.x, 0f, look.z);
            gaze = gaze.sqrMagnitude > 0.01f ? gaze.normalized : ahead;
            bool keep = Target != null && (hand.Held && progress > 0f || Time.time - chosenAt < 0.15f);
            Interactable best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < near.Count; i++)
            {
                var it = near[i];
                if (it == null || !it.Available || !it.From(feet) || !Home.Reaches(it)) continue;
                bool mine = it == Target;
                Vector3 focus = it.Focus, to = focus - feet;
                if (focus.y > roof) continue; // it stands up there
                float reach = it.Range + (mine ? 0.35f : 0f);
                float high = to.y < 0f ? -to.y : Mathf.Max(0f, to.y - 1.5f); // the body itself covers the first metre and a half
                float flat = Mathf.Sqrt(to.x * to.x + to.z * to.z), d = Mathf.Sqrt(flat * flat + high * high);
                if (d > reach) continue;
                if (mine && keep) return it;
                float face = Toward(to, ahead, flat);
                if (face < -0.26f && flat > 0.8f && !mine && player.State != MoveState.Swim) continue; // behind the back. Whoever floats only turns the head
                float view = Vector3.Dot((focus - eye).normalized, look);
                float score = 1f - d / reach * 0.9f + face * 0.5f + Toward(to, gaze, flat) * 0.5f + Mathf.InverseLerp(0.6f, 1f, view) * 0.2f + (!mine ? 0f : it.Room != null ? 0.07f : 0.25f); // indoors things stand a hand's width apart
                if (it is Thing t && t.Roams) score -= 0.9f; // snow and trees are everywhere, whatever stands in them comes first
                else if (it is Campfire fire && fire.Burning) score -= 0.9f; // whoever comes to a fire wants to sit down beside it, not to put it out
                else if (it is PetSpot) score -= 0.2f; // the dog goes wherever the player goes, and wants to be stroked there
                else if (it is Villager v && v.Eager) score += 0.35f; // people come before the things they are busy with, until they have told their news
                if (score <= bestScore) continue;
                bestScore = score;
                best = it;
            }
            return best;
        }

        // 1 straight ahead, 0 at the side, -1 behind, seen from where the explorer stands. From the camera, five metres back, all neighbours lie almost in one line.
        static float Toward(Vector3 to, Vector3 way, float flat) =>
            flat > 0.3f ? 1f - Mathf.Acos(Mathf.Clamp((to.x * way.x + to.z * way.z) / flat, -1f, 1f)) / (Mathf.PI * 0.5f) : 1f;

        void Choose(Interactable it)
        {
            if (it == Target && !(it is null ^ Target is null)) return;
            var old = Target;
            if (old != null) { read = old; readFrom = chosenAt; readTo = Time.time; }
            Target = it;
            progress = 0f;
            spent = hand.Held; // a hold has to start on the thing itself
            chosenAt = Time.time;
            if (old != null) old.Focused(false);
            if (it != null) it.Focused(true);
            TargetChanged?.Invoke(it);
        }

        void Show(string text, Vector3 at, float p)
        {
            var hud = Hud.Screen;
            if (hud == null || string.IsNullOrEmpty(text)) return;
            hud.Prompt(text, at, p);
            shown = true;
        }

        void Hush()
        {
            if (!shown) return;
            shown = false;
            Hud.Screen?.ClearPrompt();
        }
    }
}
