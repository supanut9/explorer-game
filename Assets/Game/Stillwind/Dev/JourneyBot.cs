using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Plays the whole journey like a person: it only has the stick, the camera and the buttons. It walks from landmark to landmark, wakes all six,
    /// meets the whale and rides it. It writes down how long everything took and every place where it got stuck. Nothing in the game needs it.</summary>
    public sealed class JourneyBot : Robot
    {
        public const string Everything = "windmill,stones,sluice,tree,bell,lighthouse,whale";

        /// <summary>The robot that is playing right now, or null.</summary>
        public static JourneyBot Current { get; private set; }

        readonly Wayfinder finder = new Wayfinder();
        List<Vector3> way;
        int at;
        float walked, stuck, lastWay;
        int stops, hops;
        Vector3 last;
        bool jumps;

        /// <summary>Starts playing. legs: names out of Everything, in the order to play them; "bell@20.5" sets the clock first. from: walk there from where the player stands, or begin beside each place.</summary>
        public static JourneyBot Begin(string legs = Everything, bool walk = true)
        {
            Current = Make<JourneyBot>();
            Current.StartCoroutine(Current.Play(legs.Split(','), walk));
            return Current;
        }

        protected override void OnDestroy() { base.OnDestroy(); if (Current == this) Current = null; }

        // ---------------------------------------------------------------- the journey
        IEnumerator Play(string[] legs, bool walk)
        {
            began = Time.time;
            while (!Player.Exists || !Game.Playing) yield return null;
            began = Time.time;
            last = Me.Position;
            foreach (string wish in legs)
            {
                string leg = wish.Split('@')[0];
                if (leg != wish) Clock.Hour = float.Parse(wish.Substring(leg.Length + 1), System.Globalization.CultureInfo.InvariantCulture);
                float t = Time.time, far = walked;
                int s = stops, hopped = hops;
                Doing = leg;
                Note($"-- {leg}, from {Me.Position}");
                if (!walk) yield return Beside(leg);
                switch (leg)
                {
                    case "windmill": yield return Windmill(); break;
                    case "stones": yield return Stones(); break;
                    case "sluice": yield return Sluice(); break;
                    case "tree": yield return Tree(); break;
                    case "lighthouse": yield return Lighthouse(); break;
                    case "bell": yield return Bell(); break;
                    case "whale": yield return Whale(); break;
                    default: // a place on the map
                        if (Island.HasPlace(leg)) yield return Walk(Island.Place(leg), 3f); else Complain($"no place called {leg}");
                        break;
                }
                Release();
                Note($"-- {leg} took {Time.time - t:F0} s, {walked - far:F0} m on foot, stuck {stops - s} times, hopped {hops - hopped} times");
            }
            Doing = "done";
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Done = true;
        }

        IEnumerator Beside(string leg)
        {
            string place = leg == "tree" ? "giant_tree" : leg == "bell" ? "summit" : leg == "whale" ? "stones" : leg;
            if (!Island.HasPlace(place)) yield break;
            Vector3 p = Island.Place(place), best = p;
            for (int i = 0; i < 24; i++)
            {
                var q = Island.Ground(p + Quaternion.Euler(0f, 15f * i, 0f) * Vector3.back * 22f);
                if (!Island.Walkable(q.x, q.z) || !PlayerBody.Fits(q)) continue;
                best = q;
                break;
            }
            Me.Teleport(best + Vector3.up * 0.05f, Quaternion.LookRotation(p - best).eulerAngles.y);
            Cam.Rig?.Snap();
            last = best;
            yield return Rest(0.6f);
        }

        IEnumerator Windmill()
        {
            var mill = LandmarkSite.Of(Landmark.Windmill) as Windmill;
            if (mill == null) { Complain("no windmill"); yield break; }
            yield return Reach(mill.Lever);
            yield return Hold(() => mill.IsAwake, 12f);
            yield return Wake(mill);
        }

        IEnumerator Stones()
        {
            var ring = LandmarkSite.Of(Landmark.Stones) as SingingStones;
            if (ring == null) { Complain("no stones"); yield break; }
            yield return Walk(ring.transform.position, 3f);
            yield return Rest(7f); // listen to the song once
            for (int n = 0; n < 12 && !ring.IsAwake; n++)
            {
                var stone = ring.NextStone;
                if (stone == null) { yield return Rest(0.5f); continue; }
                yield return Reach(stone);
                yield return Tap();
                for (float t = 0f; t < 2.5f && ring.NextStone == stone; t += Time.deltaTime) yield return null;
            }
            yield return Wake(ring);
        }

        IEnumerator Sluice()
        {
            var gate = LandmarkSite.Of(Landmark.Sluice) as Sluice;
            if (gate == null) { Complain("no sluice"); yield break; }
            yield return Reach(gate.Bar);
            yield return Tap();
            for (float t = 0f; t < 45f && !gate.IsAwake; t += Time.deltaTime)
            {
                GameInput.FakeMove = Vector2.up;
                yield return null;
            }
            GameInput.FakeMove = null;
            yield return Wake(gate);
        }

        IEnumerator Tree()
        {
            var tree = LandmarkSite.Of(Landmark.GiantTree) as GiantTree;
            if (tree == null) { Complain("no tree"); yield break; }
            foreach (var w in tree.Wisps)
            {
                float t0 = Time.time;
                while (!w.IsFollowing && !w.IsHome && Time.time - t0 < 90f)
                {
                    // one that is running away flies too high to walk to
                    Vector3 under = Island.Ground(w.At);
                    yield return Walk(w.At.y - under.y > 2.5f ? under : w.At, 2.2f, () => w.IsFollowing || Interactor.Target == w, 20f);
                    if (Interactor.Target == w) yield return Tap();
                    yield return Rest(0.3f);
                }
                if (!w.IsFollowing && !w.IsHome) Complain($"{w.name} would not come");
            }
            yield return Walk(tree.transform.position + tree.transform.forward * 9f, 2f);
            for (float t = 0f; t < 25f && !tree.IsAwake; t += Time.deltaTime) yield return null;
            yield return Wake(tree);
        }

        IEnumerator Bell()
        {
            var shrine = LandmarkSite.Of(Landmark.SummitBell) as SummitBell;
            if (shrine == null) { Complain("no bell"); yield break; }
            yield return Reach(shrine.Striker);
            yield return Hold(() => shrine.Striker.Pull > 0.97f, 12f);
            for (float t = 0f; t < 6f && !shrine.IsAwake; t += Time.deltaTime) yield return null;
            yield return Wake(shrine);
        }

        // Up the stair around the tower, along the gallery to the wheel, and down again under the wing.
        IEnumerator Lighthouse()
        {
            var tower = LandmarkSite.Of(Landmark.Lighthouse) as Lighthouse;
            if (tower == null) { Complain("no lighthouse"); yield break; }
            const float high = 20f, sweep = 690f;
            Vector3 Step(float k)
            {
                float a = (-90f + sweep * k) * Mathf.Deg2Rad, r = 3.25f + Mathf.Pow(1f - k, 1.25f);
                return tower.transform.TransformPoint(-r * Mathf.Cos(a), high * k, -r * Mathf.Sin(a));
            }
            yield return Walk(Step(0f) + (Step(0f) - tower.transform.position).normalized * 1.2f, 1.2f);
            var stair = new List<Vector3>();
            for (int i = 0; i <= 46; i++) stair.Add(Step(i / 46f));
            yield return Follow(stair, 0.9f, null, 90f);
            Vector3 wheel = tower.transform.InverseTransformPoint(tower.Wheel.Focus);
            var gallery = new List<Vector3>();
            float goal = Mathf.Atan2(-wheel.z, -wheel.x) * Mathf.Rad2Deg, now = -90f + sweep;
            float left = Mathf.Repeat(goal - now, 360f);
            for (float a = 0f; a <= left; a += 12f)
            {
                float b = (now + a) * Mathf.Deg2Rad;
                gallery.Add(tower.transform.TransformPoint(-3.25f * Mathf.Cos(b), high, -3.25f * Mathf.Sin(b)));
            }
            yield return Follow(gallery, 0.7f, null, 30f);
            yield return Face(tower.Wheel);
            yield return Hold(() => tower.IsAwake, 20f);
            yield return Wake(tower);
            yield return Leap(LandmarkOut(tower.transform.position));
        }

        static Vector3 LandmarkOut(Vector3 middle) { var d = Player.Current.Position - middle; d.y = 0f; return d.normalized; }

        IEnumerator Whale()
        {
            var whale = SkyWhale.Current;
            if (whale == null) { Complain("no whale"); yield break; }
            if (!Progress.AllAwake) foreach (Landmark l in Enum.GetValues(typeof(Landmark))) Progress.Wake(l);
            float t = 0f;
            for (; t < 90f && whale.Now == SkyWhale.Doing.Asleep; t += Time.deltaTime)
            {
                if (t > 24f) LookAt(whale.Flight.Position + Vector3.down * 8f); // "Look up."
                yield return null;
            }
            GameInput.FakeLook = null;
            if (whale.Now == SkyWhale.Doing.Asleep) { Complain("the whale did not wake"); yield break; }
            Note($"the whale wakes, {t:F0} s after the last landmark");
            while (!Game.Playing || whale.Now == SkyWhale.Doing.Waking) yield return null;
            yield return Rest(6f);
            yield return Walk(new Vector3(10f, 0f, -70f), 3f);
            GameInput.FakeEmote = true; yield return null; GameInput.FakeEmote = false;
            for (t = 0f; t < 100f && whale.Now != SkyWhale.Doing.Waiting; t += Time.deltaTime) yield return null;
            if (whale.Now != SkyWhale.Doing.Waiting) { Complain($"the whale did not come, it is {whale.Now}"); yield break; }
            Note($"it waits after {t:F0} s, {LandmarkMath.FlatDistance(Me.Position, whale.Column.transform.position):F0} m away");
            for (t = 0f; t < 60f && !whale.PlayerOnBack; t += Time.deltaTime)
            {
                Vector3 to = whale.Column.transform.position - Me.Position;
                to.y = 0f;
                if (Me.State == MoveState.Ground && to.magnitude > 1.5f) Steer(Me.Position + to, to.magnitude > 9f, true); else GameInput.FakeMove = null;
                yield return null;
            }
            Release();
            if (!whale.PlayerOnBack) { Complain("could not get onto its back"); yield break; }
            Note($"on its back after {t:F0} s");
            yield return Rest(1.5f);
            Seat bench = null;
            foreach (var s in whale.Body.GetComponentsInChildren<Seat>()) bench = s;
            if (bench == null) Complain("no bench on its back");
            else
            {
                for (t = 0f; t < 12f && Interactor.Target != bench; t += Time.deltaTime) { Steer(bench.Focus, false, true); yield return null; }
                GameInput.FakeMove = null;
                if (Interactor.Target == bench) { yield return Tap(); yield return Rest(2f); Note($"on the bench: {Me.State}"); }
                else Complain($"could not reach the bench, {Vector3.Distance(Me.Position, bench.Focus):F1} m away");
            }
            yield return Rest(35f);
            if (!whale.PlayerOnBack) Complain($"fell off at {Me.Position}");
            // stand up, over the edge and home under the wing
            for (t = 0f; t < 3f && Me.State == MoveState.Attached; t += Time.deltaTime) { GameInput.FakeMove = Vector2.up; yield return null; }
            Note($"jumps off {Me.Position.y - Island.Height(Me.Position):F0} m over the ground");
            Vector3 side = whale.Body.right;
            yield return Leap(side, 14f);
        }

        // ---------------------------------------------------------------- doing things
        IEnumerator Wake(LandmarkSite site)
        {
            if (!site.IsAwake) { Complain($"{site.Id} still sleeps"); yield break; }
            float t = 0f;
            for (; t < 40f && !Game.Playing; t += Time.deltaTime) yield return null;
            Note($"{site.Id} is awake, its film took {t:F1} s");
            yield return Rest(1f);
        }

        /// <summary>Goes to a thing until its prompt shows.</summary>
        IEnumerator Reach(Interactable thing)
        {
            if (thing == null) { Complain($"nothing to reach in {Doing}"); yield break; }
            yield return Walk(thing.Focus, 1.3f, () => Interactor.Target == thing);
            yield return Face(thing);
        }

        // Over the rail, and down under the wing.
        IEnumerator Leap(Vector3 way, float most = 6f)
        {
            // A jump, and in the air the wing opens. On the way to the edge it may take a few hops.
            float t = 0f, air = 0f;
            for (; t < most && air < 1.2f; t += Time.deltaTime)
            {
                air = Me.State == MoveState.Ground ? 0f : air + Time.deltaTime;
                if (air > 0.2f && !Physics.Raycast(Me.Position + Vector3.up * 0.3f, Vector3.down, 4f)) break; // over the edge: from a tower there is no time to lose
                Steer(Me.Position + way * 5f, true, true);
                GameInput.FakeJump = Mathf.Repeat(t, 1.1f) < 0.45f && (Me.State == MoveState.Ground || Me.Velocity.y > 0f); // held until the top, like a thumb would
                yield return null;
            }
            if (t >= most) { Complain("could not get over the edge"); Release(); yield break; }
            yield return Land(way);
        }

        IEnumerator Land(Vector3 heading)
        {
            float t = 0f, high = Me.Position.y;
            Vector3 from = Me.Position;
            bool flew = false;
            GameInput.FakeJump = false;
            yield return null;
            for (; t < 90f && (Me.State == MoveState.Air || Me.State == MoveState.Glide); t += Time.deltaTime)
            {
                flew |= Me.State == MoveState.Glide;
                GameInput.FakeJump = Me.State == MoveState.Air && t > 0.1f && Mathf.Repeat(t, 0.5f) < 0.12f + (t < 0.5f ? 0.12f : 0f); // opens the wing
                // home is over land
                Vector3 to = Island.WaterLevel(Me.Position.x + heading.x * 60f, Me.Position.z + heading.z * 60f, out _) > Island.Height(Me.Position + heading * 60f) ? -Me.Position : heading;
                Steer(Me.Position + new Vector3(to.x, 0f, to.z).normalized * 20f, false, false);
                yield return null;
            }
            Release();
            Note($"down after {t:F1} s, {LandmarkMath.FlatDistance(from, Me.Position):F0} m far and {high - Me.Position.y:F0} m deep, {(flew ? "gliding" : "falling")}, now {Me.State}");
        }

        // ---------------------------------------------------------------- walking
        IEnumerator Walk(Vector3 goal, float near, Func<bool> until = null, float most = 400f)
        {
            float until_ = Time.time + most;
            if (goal.y < 0.5f && Island.Ready) goal.y = Mathf.Max(Island.Height(goal), 0f);
            for (int tries = 0; tries < 6 && Time.time < until_; tries++)
            {
                if (until != null && until() || LandmarkMath.FlatDistance(Me.Position, goal) < near) { GameInput.FakeMove = null; yield break; }
                way = finder.Way(Me.Position, goal, Mathf.Max(near * 0.7f, 0.75f));
                if (way == null)
                {
                    Complain($"no way from {Me.Position} to {goal} ({finder.Looked} cells)");
                    yield break;
                }
                yield return Follow(way, near, until, until_ - Time.time, goal);
                if (!jumps) yield break;
            }
        }

        // Runs along the points. jumps is true afterwards when it got stuck on the way.
        IEnumerator Follow(List<Vector3> points, float near, Func<bool> until, float most, Vector3? goal = null)
        {
            way = points;
            at = 0;
            jumps = false;
            stuck = 0f;
            lastWay = float.MaxValue;
            float began_ = Time.time;
            Vector3 end = points[points.Count - 1];
            while (Time.time - began_ < most)
            {
                if (until != null && until()) break;
                if (!Game.Playing) { GameInput.FakeMove = null; yield return null; continue; }
                Vector3 p = Me.Position;
                if (goal.HasValue && LandmarkMath.FlatDistance(p, goal.Value) < near) break;
                while (at < way.Count - 1 && (LandmarkMath.FlatDistance(p, way[at]) < 0.8f && Mathf.Abs(p.y - way[at].y) < 1.5f || Nearer(p))) at++;
                if (at >= way.Count - 1 && LandmarkMath.FlatDistance(p, end) < 0.6f) break;
                // as far ahead as one can see
                int aim = at;
                if (goal.HasValue) while (aim < way.Count - 1 && aim < at + 5 && Mathf.Abs(way[aim + 1].y - p.y) < 1.4f && Wayfinder.Clear(p + Vector3.up * 0.1f, way[aim + 1] + Vector3.up * 0.1f)) aim++;
                float left = way.Count - at;
                bool quick = left > 9f && goal.HasValue;
                float was = stuck;
                if (left < lastWay - 0.5f) { lastWay = left; stuck = 0f; } else stuck += Time.deltaTime;
                if (stuck > 1.6f && was <= 1.6f) { hops++; Note($"stopped at {p:F1} and needs a hop, on the way to {way[aim]:F1}"); }
                Steer(way[aim], quick, goal.HasValue);
                GameInput.FakeJump = stuck > 1.6f && stuck < 1.75f;
                if (stuck > 3.2f)
                {
                    stops++;
                    Vector3 to = (way[aim] - p).normalized;
                    string wall = Physics.SphereCast(p + Vector3.up * 0.9f, 0.3f, to, out var h, 1.5f, 1, QueryTriggerInteraction.Ignore) ? h.collider.name : "nothing solid";
                    if (wall != "nothing solid" && h.collider.transform.parent != null) wall = h.collider.transform.parent.name + "/" + wall;
                    Note($"stuck at {p}, {Me.State}, on the way to {way[aim]}, in front: {wall}");
                    finder.Avoid(way[Mathf.Min(at, way.Count - 1)]);
                    jumps = true;
                    break;
                }
                yield return null;
            }
            GameInput.FakeMove = GameInput.FakeLook = null;
            GameInput.FakeSprint = GameInput.FakeJump = false;
        }

        bool Nearer(Vector3 p) => LandmarkMath.FlatDistance(p, way[at + 1]) < LandmarkMath.FlatDistance(p, way[at]) && Mathf.Abs(p.y - way[at + 1].y) < 1.5f;

        void Update()
        {
            if (!Player.Exists) return;
            float d = LandmarkMath.FlatDistance(last, Me.Position);
            if (d < 3f && Me.State == MoveState.Ground) walked += d;
            last = Me.Position;
        }
    }
}
