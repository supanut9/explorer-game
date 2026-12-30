using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Goes visiting. It knocks at every door, walks in, uses everything that stands in the room and comes out again. Then it swims out to sea until a dolphin
    /// holds out its fin, and at last it climbs about on the whale in its scarf.</summary>
    public sealed class VisitBot : Robot
    {
        /// <summary>what: names of houses (wren, pip, bram, juno, ines, yours), "sea" and "whale" with commas between, or * for everything.</summary>
        public static VisitBot Begin(string what = "*")
        {
            var b = Make<VisitBot>();
            b.StartCoroutine(b.Play((what == "*" ? "wren,pip,bram,juno,ines,sea,whale,yours" : what).Split(',')));
            return b;
        }

        IEnumerator Play(string[] stops)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            began = Time.time;
            bool evening = false;
            foreach (string stop in stops)
            {
                Doing = stop;
                if (stop == "sea") { yield return Sea(); continue; }
                if (stop == "whale") { yield return Whale(); continue; }
                Home home = Home.Named("home_" + stop);
                if (home == null || home.Door == null) { Complain("there is no house of " + stop); continue; }
                Clock.Hour = (evening = !evening) ? 21f : 11f;
                yield return Visit(home, stop);
            }
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Doing = "done";
            Done = true;
        }

        // ---------------------------------------------------------------- the houses
        IEnumerator Visit(Home home, string name)
        {
            Vector3 way = home.transform.forward, door = home.Door.Focus, yard = door + way * 2.2f, hall = door - way * 1.25f;
            yard.y = Island.Height(yard) + 0.05f;
            Me.Teleport(yard, Quaternion.LookRotation(-way).eulerAngles.y);
            Cam.Rig?.Snap();
            yield return Rest(1.2f); // time for the neighbours to be where the hour wants them
            yield return Face(home.Door);
            yield return Tap();
            yield return Wait(() => home.Door.IsOpen, 4f, "the door of " + name + " to open");
            for (float t = 0f; t < 5f && !(Home.Now == home && Beyond(hall, way) < 0.25f); t += Time.deltaTime) { Steer(hall, false, true); yield return null; }
            yield return Rest(0.6f);
            yield return Still(name + "_00_inside");
            if (Home.Now != home)
            {
                Complain($"the way into {name} ends at {Me.Position:F1}");
                Me.Teleport(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f, 0f);
                yield return Rest(1f);
            }

            int used = 0, all = 0;
            foreach (Interactable it in Interactable.All.Where(i => i != null && i.Room == home).OrderBy(i => i.name).ToList())
            {
                if (it == null || !it.Available && it is Keepsake) continue;
                all++;
                yield return Use(home, it, $"{name}_{all:00}_{it.name.ToLowerInvariant().Replace(' ', '_')}", ok => used += ok ? 1 : 0);
            }
            Note($"{name}: {used} of {all} things used, at {Clock.Hour:F1} h");

            Me.Teleport(new Vector3(hall.x, home.transform.TransformPoint(home.Floor).y + 0.04f, hall.z), Quaternion.LookRotation(way).eulerAngles.y);
            Cam.Rig?.Snap();
            yield return Rest(0.5f);
            if (!home.Door.IsOpen) { yield return Face(home.Door); yield return Tap(); yield return Wait(() => home.Door.IsOpen, 4f, "the door of " + name + " to open from inside"); }
            for (float t = 0f; t < 5f && Beyond(yard, -way) > 0.25f; t += Time.deltaTime) { Steer(yard, false, true); yield return null; }
            yield return Rest(0.5f);
            if (Home.Now != null) Complain($"the way out of {name} ends at {Me.Position:F1}");
        }

        static float Beyond(Vector3 point, Vector3 way) => Vector3.Dot(Me.Position - point, way); // how much of the way is left

        IEnumerator Use(Home home, Interactable it, string name, System.Action<bool> done)
        {
            bool offered = false;
            foreach (Vector3 at in Places(home, it).Take(4))
            {
                Vector3 to = it.Focus - at;
                Me.Teleport(at, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y);
                Cam.Rig?.Snap();
                yield return Rest(0.35f);
                for (float t = 0f; t < 1.2f && Interactor.Target != it; t += Time.deltaTime) { LookAt(it.Focus); yield return null; }
                GameInput.FakeLook = null;
                if (Interactor.Target == it) { offered = true; break; }
            }
            if (!offered)
            {
                if (it.Available) Complain($"{name} is not offered, instead {(Interactor.Target != null ? Interactor.Target.name : "nothing")} from {Me.Position:F1}");
                yield return Still(name + "_x");
                done(false);
                yield break;
            }
            string words = it.Prompt;
            yield return Press(it.Mode == InteractMode.Hold ? Mathf.Min(it.HoldSeconds, 1.6f) + 0.3f : 0.07f);
            yield return Rest(1.3f);
            yield return Still(name);
            for (int i = 0; i < 6 && VillagerSystem.Talking; i++) { yield return Rest(0.8f); yield return Tap(); }
            if (HandItem.Current != null)
            {
                GameInput.FakeUse = true;
                yield return null;
                yield return null;
                GameInput.FakeUse = false;
                yield return Rest(1f);
                yield return Still(name + "_used");
                if (HandItem.Current != null) HandItem.Current.Drop();
            }
            for (int i = 0; i < 5 && Me.State == MoveState.Attached; i++)
            {
                yield return Rest(1f);
                if (i == 0) yield return Still(name + "_on_it");
                GameInput.FakeJump = true;
                yield return null;
                yield return null;
                GameInput.FakeJump = false;
                yield return Rest(1f);
            }
            for (float t = 0f; t < 4f && Me.State != MoveState.Ground; t += Time.deltaTime) yield return null;
            if (Me.State != MoveState.Ground) Complain($"{name} \"{words}\": the player does not get free ({Me.State})");
            if (Home.Now != home)
            {
                Complain($"{name} \"{words}\": the player is outside at {Me.Position:F1}");
                Me.Teleport(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f, 0f);
                yield return Rest(0.8f);
            }
            done(true);
        }

        /// <summary>Where one can stand in this room to use a thing, the best places first and not all in one corner.</summary>
        static List<Vector3> Places(Home home, Interactable it)
        {
            var free = new List<Vector3>();
            for (float x = -home.Half.x; x <= home.Half.x; x += 0.2f)
            for (float z = -home.Half.z; z <= home.Half.z; z += 0.2f)
            {
                Vector3 p = home.transform.TransformPoint(home.Floor + new Vector3(x, 0.04f, z));
                if (home.Holds(p, -0.15f) && PlayerBody.Fits(p)) free.Add(p);
            }
            Vector3 f = it.Focus;
            var best = free.OrderBy(p => Mathf.Abs(new Vector2(p.x - f.x, p.z - f.z).magnitude - 0.75f)).ToList();
            var few = new List<Vector3>();
            foreach (Vector3 p in best) if (few.All(q => (q - p).sqrMagnitude > 0.35f)) few.Add(p);
            return few;
        }

        // ---------------------------------------------------------------- the sea
        IEnumerator Sea()
        {
            Clock.Hour = 16.5f;
            Me.Teleport(new Vector3(165f, -1.1f, -290f), 200f);
            Cam.Rig?.Snap();
            yield return Rest(1f);
            var pod = WildlifeSystem.Current != null ? WildlifeSystem.Current.Dolphins : null;
            if (pod == null || Me.State != MoveState.Swim) { Complain($"no sea or no dolphins ({Me.State})"); yield break; }
            float waited = 0f;
            for (; waited < 70f && !(Interactor.Target is DolphinRide); waited += Time.deltaTime)
            {
                Dolphin near = Enumerable.Range(0, pod.Count).Select(pod.Member).Where(d => !d.Away).OrderBy(d => (d.Position - Me.Position).sqrMagnitude).FirstOrDefault();
                if (near != null) LookAt(near.Position + Vector3.down * 2f);
                if (near != null && Mathf.Repeat(waited, 6f) < Time.deltaTime) Picture($"sea_{waited:00}");
                yield return null;
            }
            GameInput.FakeLook = null;
            if (!(Interactor.Target is DolphinRide)) { Complain($"no fin after {waited:F0} s, the dolphins are {pod.Now}"); yield break; }
            Note($"a fin after {waited:F0} s");
            yield return Tap();
            yield return Wait(() => pod.Ride.Ridden, 3f, "the hand on the fin");
            Vector3 from = Me.Position;
            float top = -9f;
            for (float t = 0f; t < 22f && pod.Ride.Ridden; t += Time.deltaTime)
            {
                GameInput.FakeMove = new Vector2(Mathf.Sin(t * 0.5f) * 0.6f, 1f);
                GameInput.FakeSprint = t > 5f;
                GameInput.FakeJump = t > 4f && Mathf.Repeat(t, 4.5f) < 0.1f;
                if (t > 12f) Clock.Hour = 22f; // the wake glows in the dark
                if (Mathf.Repeat(t, 2.2f) < Time.deltaTime) Picture($"sea_ride_{t:00}");
                top = Mathf.Max(top, Me.Position.y);
                yield return null;
            }
            Release();
            Note($"rode {Vector3.Distance(from, Me.Position):F0} m, {top:F1} m high");
            if (!pod.Ride.Ridden) Complain("the ride was over too early");
            else { yield return Tap(); yield return Wait(() => Me.State == MoveState.Swim, 3f, "swimming after the ride"); }
        }

        // ---------------------------------------------------------------- the whale
        IEnumerator Whale()
        {
            Progress.State now = Progress.Now;
            foreach (Landmark l in System.Enum.GetValues(typeof(Landmark))) if (!now.woken.Contains((int)l)) now.woken.Add((int)l);
            now.whaleAwake = true;
            Progress.Load(now);
            Progress.Set(SkyWhaleScarf.Worn);
            Clock.Hour = 11f;
            Vector3 plaza = Island.Place("plaza");
            Me.Teleport(new Vector3(plaza.x, Island.Height(plaza) + 0.05f, plaza.z), 180f);
            Cam.Rig?.Snap();
            yield return Rest(1f);
            var whale = SkyWhale.Current;
            if (whale == null) { Complain("there is no whale"); yield break; }
            // It is put on while nobody looks: with the back to it.
            for (float t = 0f; t < 30f && !whale.Scarf.HasValue; t += Time.deltaTime) { LookAt(Me.Position - (whale.Body.position - Me.Position)); yield return null; }
            if (!whale.Scarf.HasValue) { Complain("the whale does not wear the scarf"); yield break; }
            foreach (float hour in new[] { 11f, 18.4f, 22f })
            {
                Clock.Hour = hour;
                for (float t = 0f; t < 4f; t += Time.deltaTime) { LookAt(whale.Scarf.Value); yield return null; }
                yield return Still($"whale_{hour:00}");
            }
            Clock.Hour = 10f;
            GameInput.FakeLook = null;
            if (!Progress.Found("scarf")) Note("the page about the scarf was not found from the plaza");
            Me.Teleport(whale.Body.TransformPoint(new Vector3(0f, 5f, 9f)), whale.Body.eulerAngles.y);
            Cam.Rig?.Snap();
            yield return Rest(2.5f);
            yield return Still("whale_back");
            for (float t = 0f; t < 9f && whale.Body.InverseTransformPoint(Me.Position).z < 18f; t += Time.deltaTime) { Steer(whale.Body.TransformPoint(new Vector3(0f, 0f, 21f)), false, true); yield return null; }
            yield return Rest(0.5f);
            yield return Still("whale_on_the_scarf");
            Vector3 at = whale.Body.InverseTransformPoint(Me.Position);
            Note($"on the whale at {at:F1} ({Me.State})");
            if (Mathf.Abs(at.x) > 12f || at.z < 15f || Me.State != MoveState.Ground) Complain("one cannot walk about on the scarf");
            Me.Teleport(new Vector3(plaza.x, Island.Height(plaza) + 0.05f, plaza.z), 0f);
            yield return Rest(1f);
        }

        // A picture is taken in the next frame, so nothing may be moved before that.
        IEnumerator Still(string name)
        {
            string wrong = LensCheck.Wrong();
            if (wrong != null) Complain($"{name}: the lens is {wrong}; {LensCheck.Moment()}");
            else if (Home.Now != null && LensCheck.Unseen() is string lost) Note($"{name}: {lost}; {LensCheck.Moment()}");
            Picture(name);
            yield return null;
            yield return null;
        }

        IEnumerator Wait(System.Func<bool> so, float most, string what)
        {
            float t = 0f;
            for (; t < most && !so(); t += Time.deltaTime) yield return null;
            if (t >= most) Complain($"waited {most:F0} s for {what}");
        }
    }
}
