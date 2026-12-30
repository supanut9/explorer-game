using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Goes to one of every kind of thing on the island, uses it like a person would and writes down what came of it: which prompt showed, what
    /// moved, what was to be heard and seen, and whether the player got free again.</summary>
    public sealed class TouchBot : Robot
    {
        readonly Ears ears = new Ears();
        int tried, good;

        /// <summary>what: parts of class names with commas between, or * for everything. skip and count cut the work into portions.</summary>
        public static TouchBot Begin(string what = "*", int skip = 0, int count = 1000)
        {
            var b = Make<TouchBot>();
            b.StartCoroutine(b.Play(what, skip, count));
            return b;
        }

        /// <summary>One of each kind: the same class with the same words on the button counts as one kind.</summary>
        public static List<Interactable> Kinds(string what = "*")
        {
            string[] want = what.Split(',');
            return Interactable.All.Where(i => i != null && !(i is Thing t && t.Roams) && (what == "*" || want.Any(w => i.GetType().Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)))
                .GroupBy(i => i.GetType().Name + "|" + i.Prompt).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.First()).ToList();
        }

        IEnumerator Play(string what, int skip, int count)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            ears.Listen();
            began = Time.time;
            var kinds = Kinds(what).Skip(skip).Take(count).ToList();
            foreach (var it in kinds)
            {
                if (it == null) continue;
                tried++;
                string name = $"{skip + tried:00}_{it.GetType().Name}";
                Doing = name;
                yield return Try(it, name);
            }
            ears.Stop();
            Note($"{good} of {tried} kinds answered");
            Doing = "done";
            Done = true;
        }

        protected override void OnDestroy() { ears.Stop(); base.OnDestroy(); }

        IEnumerator Try(Interactable it, string name)
        {
            for (float t = 0f; t < 20f && !Game.Playing; t += Time.deltaTime) yield return null; // a film has to end first
            string words = it.Prompt;
            if (!Beside(it, out Vector3 feet)) { Complain($"{name} \"{words}\": nowhere to stand near {it.Focus}"); yield break; }
            Vector3 to = it.Focus - feet;
            Me.Teleport(feet, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y);
            Cam.Rig?.Snap();
            yield return Rest(0.6f);
            for (float t = 0f; t < 20f && !Game.Playing; t += Time.deltaTime) yield return null; // arriving can start a film
            yield return Approach(it);
            if (it != null && Interactor.Target != it && Interactor.Target is Villager v && v.Eager)
            {
                // somebody beside it has news, and people come first: listen, as a player would, then try again
                yield return Tap();
                yield return Listen(null);
                Note($"{name}: listened to {v.name} first");
                yield return Approach(it);
            }
            if (it == null) { Note($"{name}: gone before it could be touched"); yield break; }
            if (Interactor.Target != it)
            {
                var other = Interactor.Target;
                Complain($"{name} \"{words}\" at {it.Focus}: no prompt from {Vector3.Distance(Me.Position, it.Focus):F1} m, available {it.Available}, instead {(other != null ? $"{other.GetType().Name} \"{other.Prompt}\"" : "nothing")}");
                Picture(name + "_x");
                yield break;
            }

            words = it.Prompt;
            var root = it.transform;
            var parts = root.GetComponentsInChildren<Transform>().Take(80).ToArray();
            var was = parts.Select(p => p.localToWorldMatrix).ToArray();
            ears.Clear();
            Picture(name + "_0");
            MoveState before = Me.State;
            var states = new StringBuilder(before.ToString());
            float hold = it.Mode == InteractMode.Hold ? it.HoldSeconds + 0.6f : 0f;
            GameInput.FakeInteract = true;
            for (float t = 0f; t < Mathf.Max(hold, 0.07f); t += Time.deltaTime) yield return null;
            GameInput.FakeInteract = false;
            float moved = 0f;
            string squeezed = "";
            foreach (float until in new[] { 0.5f, 1.4f, 2.8f })
            {
                for (float t = until == 0.5f ? 0f : until == 1.4f ? 0.5f : 1.4f; t < until; t += Time.deltaTime)
                {
                    for (int i = 0; i < parts.Length; i++) if (parts[i] != null) moved = Mathf.Max(moved, Difference(was[i], parts[i].localToWorldMatrix));
                    if (!states.ToString().EndsWith(Me.State.ToString())) states.Append(" > ").Append(Me.State);
                    yield return null;
                }
                Picture($"{name}_{until * 10:00}");
                if (Cam.Rig is CameraRig rig && Game.Playing && rig.Reach < 1.7f) squeezed += $" [{until}: {rig.Notes}]";
            }
            string held = squeezed.Length > 0 ? ", VIEW SQUEEZED" + squeezed : "";
            if (HandItem.Current != null)
            {
                var item = HandItem.Current;
                held = $", in hand: \"{item.HeldPrompt}\"";
                GameInput.FakeUse = true;
                yield return Wait(0.7f);
                Picture(name + "_40");
                GameInput.FakeUse = false;
                yield return Wait(0.35f);
                Picture(name + "_44");
                yield return Wait(1f);
                Picture(name + "_54");
                held += HandItem.Current == item ? ", still held after use" : ", used";
                HandItem.PutAway();
            }
            if (!Game.Playing)
            {
                yield return Wait(2f);
                Picture(name + "_50");
                for (float t = 0f; t < 25f && !Game.Playing; t += Time.deltaTime) yield return null;
                held += ", with a film";
            }
            // Somebody is talking: read it all.
            yield return Listen(name + "_60");
            if (Me.State == MoveState.Attached)
            {
                GameInput.FakeMove = new Vector2(0.4f, 0.9f);
                yield return Wait(1.2f);
                Picture(name + "_70");
                GameInput.FakeMove = null;
                if (Me.State == MoveState.Attached) { yield return Tap(); yield return Wait(1.3f); held += Me.State == MoveState.Attached ? "" : ", got up with the button"; }
                else held += ", got up by walking";
                if (Me.State == MoveState.Attached) { GameInput.FakeJump = true; yield return Wait(0.1f); GameInput.FakeJump = false; yield return Wait(1.3f); held += Me.State == MoveState.Attached ? "" : ", got up with a jump"; }
                if (Me.State == MoveState.Attached) { Complain($"{name} \"{words}\": the player does not get free"); Me.Detach(); }
            }
            bool any = moved > 0.01f || ears.Heard.Count > 0 || ears.Seen.Count > 0 || states.Length > before.ToString().Length;
            if (any) good++; else Complain($"{name} \"{words}\": nothing happened");
            Note($"{name} \"{words}\"{(it != null && it.Prompt != words ? $" then \"{it.Prompt}\"" : "")}: moved {moved:F2}, {states}{held}; heard {ears.Say(ears.Heard)}; seen {ears.Say(ears.Seen)}");
            yield return Wait(0.3f);
        }

        /// <summary>A few steps towards it, until the game offers it.</summary>
        IEnumerator Approach(Interactable it)
        {
            for (float t = 0f; t < 4f && it != null && Interactor.Target != it; t += Time.deltaTime)
            {
                Vector3 d = it.Focus - Me.Position;
                d.y = 0f;
                Steer(it.Focus, false, true);
                GameInput.FakeMove *= 0.45f; // softly, or it runs away
                if (d.magnitude < 0.7f) GameInput.FakeMove = null;
                yield return null;
            }
            GameInput.FakeMove = GameInput.FakeLook = null;
        }

        IEnumerator Listen(string picture)
        {
            for (int i = 0; i < 9 && VillagerSystem.Talking; i++) { yield return Tap(); yield return Wait(0.9f); if (i == 0 && picture != null) Picture(picture); }
        }

        IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }

        static float Difference(Matrix4x4 a, Matrix4x4 b)
        {
            float d = 0f;
            for (int i = 0; i < 16; i++) d = Mathf.Max(d, Mathf.Abs(a[i] - b[i]));
            return d;
        }

        /// <summary>A free spot next to it, as near as its reach allows, with nothing in between.</summary>
        internal static bool Beside(Interactable it, out Vector3 feet)
        {
            Vector3 f = it.Focus;
            feet = f;
            Physics.SyncTransforms();
            foreach (float share in new[] { 0.55f, 0.75f, 0.92f, 0.4f })
            for (int k = 0; k < 24; k++)
            {
                // from the front first, then more and more from the side
                float a = LandmarkMath.Yaw(it.transform.forward) + ((k & 1) == 0 ? 1f : -1f) * 15f * ((k + 1) / 2);
                Vector3 p = f + LandmarkMath.FromYaw(a) * Mathf.Max(it.Range * share, 0.55f);
                float land = Island.Ready ? Island.Height(p) : 0f;
                p.y = Physics.Raycast(new Vector3(p.x, f.y + 0.6f, p.z), Vector3.down, out var hit, 3f, 1, QueryTriggerInteraction.Ignore) ? Mathf.Max(hit.point.y, land) : land;
                if (Mathf.Abs(p.y - f.y) > 2f || !PlayerBody.Fits(p)) continue;
                if (Island.Ready && Island.WaterLevel(p.x, p.z, out _) > p.y + 0.5f) continue;
                Vector3 eye = p + Vector3.up * 1.1f, d = f - eye;
                if (Physics.Raycast(eye, d.normalized, out hit, d.magnitude - 0.35f, 1, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(it.transform) && !it.transform.IsChildOf(hit.transform)) continue;
                feet = p + Vector3.up * 0.03f;
                return true;
            }
            return false;
        }

        /// <summary>Listens in on every sound and effect and passes them on.</summary>
        sealed class Ears : ISfx, IFx
        {
            public readonly Dictionary<string, int> Heard = new Dictionary<string, int>(), Seen = new Dictionary<string, int>();
            ISfx sound;
            IFx sight;

            public void Listen() { sound = Sfx.Backend; sight = Fx.Backend; Sfx.Backend = this; Fx.Backend = this; }
            public void Stop() { if (Sfx.Backend == this) Sfx.Backend = sound; if (Fx.Backend == this) Fx.Backend = sight; }
            public void Clear() { Heard.Clear(); Seen.Clear(); }
            public string Say(Dictionary<string, int> d) => d.Count == 0 ? "nothing" : string.Join(", ", d.OrderByDescending(p => p.Value).Take(7).Select(p => p.Value > 1 ? $"{p.Key} x{p.Value}" : p.Key));
            static void Count(Dictionary<string, int> d, string k) { d.TryGetValue(k, out int n); d[k] = n + 1; }
            static bool Near(Vector3 p) => Player.Exists && (p - Me.Position).sqrMagnitude < 100f;

            public void Play(string name, Vector3 p, float volume, float pitch, float range) { if (Near(p) && !name.StartsWith("step_")) Count(Heard, name); sound?.Play(name, p, volume, pitch, range); }
            public void Play2D(string name, float volume, float pitch) { Count(Heard, name); sound?.Play2D(name, volume, pitch); }
            public ISoundLoop Loop(string name, Transform follow, float volume, float range) { if (follow != null && Near(follow.position)) Count(Heard, name + " (loop)"); return sound != null ? sound.Loop(name, follow, volume, range) : null; }
            public void Play(FxKind kind, Vector3 p, Vector3 way, float scale, Color tint) { if (Near(p)) Count(Seen, kind.ToString()); sight?.Play(kind, p, way, scale, tint); }
            public void Ripple(Vector3 p, float radius, float strength) { if (Near(p)) Count(Seen, "ripple"); sight?.Ripple(p, radius, strength); }
            public void Trample(Vector3 p, float radius, float strength, float imprint) => sight?.Trample(p, radius, strength, imprint);
            public void Shake(Vector3 p, float radius) { if (Near(p)) Count(Seen, "leaves shake"); sight?.Shake(p, radius); }
        }
    }
}
