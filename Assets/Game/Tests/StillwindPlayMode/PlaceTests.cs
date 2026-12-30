using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>Everything somebody is sent to has something to stand on.</summary>
    public sealed class PlaceTests : PlayTest
    {
        // these four are water, and meant to be
        static readonly HashSet<string> s_Water = new HashSet<string> { "lake_centre", "waterfall", "hot_spring", "beach" };

        [UnityTest]
        public IEnumerator TheRockInTheSkyKeepsItsSecret()
        {
            SkyWhale whale = SkyWhale.Current;
            Assert.IsNotNull(whale, "There is no rock in the sky.");
            Vector3 over = whale.Body.TransformPoint(new Vector3(0f, 12f, 12.5f));
            Assert.That(Physics.Raycast(over, Vector3.down, out RaycastHit top, 30f, 1), "The rock in the sky cannot be stood on.");
            yield return Put(top.point + Vector3.up * 0.1f, 0f, 2f);
            Assert.That(Me.State == MoveState.Ground && Me.Position.y > 90f, $"Nobody stands on the rock in the sky. {Where()}");
            Assert.That(Progress.Found("sky_back"), Is.False, "The journal says that the rock is alive while it is still asleep.");
        }

        [UnityTest]
        public IEnumerator EveryNamedPlaceHasGroundOrADeckAboveTheWater()
        {
            var bad = new StringBuilder();
            foreach (IslandData.Place p in Island.Data.places)
            {
                if (s_Water.Contains(p.name)) continue;
                Vector3 at = Inside.OnDeck(new Vector3(p.x, p.y, p.z));
                float land = Island.Height(p.x, p.z), wet = WaterSurface.Depth(new Vector3(p.x, land, p.z));
                if (wet > 0f && !Boards(at, out _)) bad.AppendLine($"'{p.name}' ({p.x}, {p.z}): {wet:F1} m of water and no deck over it");
                else if (WaterSurface.Depth(at) > 0f) bad.AppendLine($"'{p.name}' ({p.x}, {p.z}): the highest thing to stand on is {WaterSurface.Depth(at):F1} m under water");
            }
            Assert.That(bad.Length, Is.Zero, "Move these places in tools/world/layout.py, or build something under them:\n" + bad);
            yield break;
        }

        [UnityTest]
        public IEnumerator VillagersSpendTheirDayOnDryLand()
        {
            var bad = new StringBuilder();
            foreach (Neighbour who in Enum.GetValues(typeof(Neighbour)))
            {
                var day = VillagerBook.For(who).Day;
                Assert.That(day, Is.Not.Null.And.Not.Empty, $"{who} has no plan for the day in VillagerBook.");
                foreach (var stop in day)
                {
                    Vector3 land = Land(stop.X, stop.Z);
                    if (WaterSurface.Depth(land) < 0.15f) continue;
                    Vector3 deck = Inside.OnDeck(land);
                    if (!Boards(deck, out _) || WaterSurface.Depth(deck) > 0f) bad.AppendLine($"{who} at {stop.Hour:F1} h ({stop.Act}) at ({stop.X}, {stop.Z}): {WaterSurface.Depth(land):F1} m of water, no deck");
                }
            }
            Assert.That(bad.Length, Is.Zero, "Move these stops in VillagerBook:\n" + bad);
            yield break;
        }

        [UnityTest]
        public IEnumerator SeatsChestsAndInstrumentsCanBeReachedOnFoot()
        {
            Physics.SyncTransforms();
            var bad = new StringBuilder();
            int seen = 0;
            foreach (Interactable it in Interactable.All.Where(i => i is Seat || i is Chest || i is SwingSeat || i is Instrument || i is Telescope || i is WellCrank || i is Campfire).ToArray())
            {
                seen++;
                if (!Beside(it, out _)) bad.AppendLine($"{it.GetType().Name} '{it.name}' at {it.transform.position:F1}");
            }
            Assert.That(seen, Is.GreaterThan(20), "Only a few seats, chests and instruments were found: is the scene complete?");
            Assert.That(bad.Length, Is.Zero, "Nobody can stand next to these. Move them, or what is in the way:\n" + bad);
            yield break;
        }

        /// <summary>With the robots' own way finder, which feels the same walls and slopes as the player's body.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryPlaceCanBeReachedOnFoot([Values(false, true)] bool riverFull)
        {
            if (riverFull)
            {
                Progress.Wake(Landmark.Sluice);
                yield return Until(() => Island.RiverFill > 0.99f, 30f, "the river to fill after the lake gate has opened");
            }
            Physics.SyncTransforms();
            Type type = Inside.Class("Wayfinder");
            object finder = Activator.CreateInstance(type);
            var way = type.GetMethod("Way");
            Vector3 pier = Inside.OnDeck(Island.Place("arrival"));
            var bad = new StringBuilder();
            foreach (IslandData.Place p in Island.Data.places)
            {
                if (s_Water.Contains(p.name) || p.name == "islet") continue; // one has to row there
                var goal = new Vector3(p.x, Mathf.Max(p.y, Island.Height(p.x, p.z)), p.z);
                // eight metres: some places are the middle of a building
                var path = (List<Vector3>)way.Invoke(finder, new object[] { pier, goal, 8f });
                // a bridge is higher than the land that the place was measured on
                if (path == null) path = (List<Vector3>)way.Invoke(finder, new object[] { pier, Inside.OnDeck(goal), 8f });
                if (path == null || path.Count == 0) bad.AppendLine($"'{p.name}' at {goal:F0}: no way at all");
                else if (Flat(path[path.Count - 1], goal) > 9f) bad.AppendLine($"'{p.name}' at {goal:F0}: the way ends {Flat(path[path.Count - 1], goal):F0} m before it, at {path[path.Count - 1]:F0}");
                yield return null;
            }
            Assert.That(bad.Length, Is.Zero, $"Nobody can walk there from the pier{(riverFull ? " once the river runs" : "")}. Look for a fence, a rock or a slope in the way:\n{bad}");
        }

        /// <summary>Like somebody who knows nothing but the red arrow: straight on where it points, with a jump, and then a few steps to the side, when something is in the way.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverFollowsTheArrowGetsThere([Values(false, true)] bool riverFull)
        {
            if (riverFull)
            {
                Island.RiverFill = 1f;
                yield return Frames(2);
            }
            var toward = Inside.Class("LostNeedle").GetMethod("Toward", BindingFlags.Static | BindingFlags.NonPublic);
            var left = Inside.Class("LostNeedle").GetMethod("Left", BindingFlags.Static | BindingFlags.NonPublic);
            string[] places = { "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit" };
            var bad = new StringBuilder();
            var told = new StringBuilder();
            yield return Put(Inside.OnDeck(Island.Place("arrival")));
            for (int goal = 0; goal < places.Length; goal++)
            {
                Vector3 there = Island.Place(places[goal]), was = Me.Position;
                float time = 0f, still = 0f, walked = 0f, most = 60f + 1.2f * Flat(was, there), side = 1f;
                int stops = 0;
                var trail = new List<string>();
                while ((float)left.Invoke(null, new object[] { goal, Me.Position }) > 28f && time < most && stops < 25)
                {
                    var next = (Vector3)toward.Invoke(null, new object[] { goal, Me.Position });
                    Push(next - Me.Position, true);
                    if ((int)(time / 2f) >= trail.Count) trail.Add($"{Me.Position:F0} {Me.State} > ({next.x:F0}, {next.z:F0})");
                    yield return null;
                    time += Time.deltaTime;
                    float step = Flat(was, Me.Position);
                    was = Me.Position;
                    walked += step;
                    still = step < 1.2f * Time.deltaTime ? still + Time.deltaTime : 0f;
                    if (still < 0.8f) continue;
                    stops++;
                    told.Append($"[{Me.Position:F0} > ({next.x:F0}, {next.z:F0})] ");
                    still = 0f;
                    if (stops % 2 == 1) // a fence: over it
                    {
                        GameInput.FakeJump = true;
                        yield return Seconds(0.15f);
                        GameInput.FakeJump = false;
                        yield return Go(next - Me.Position, 0.9f, true);
                        was = Me.Position;
                        time += 1f;
                        continue;
                    }
                    side = -side;
                    Vector3 way = Vector3.Cross(Vector3.up, next - Me.Position).normalized * side;
                    yield return Go(way - (next - Me.Position).normalized * 0.4f, 0.5f + 0.15f * stops);
                    was = Me.Position;
                    time += 0.5f + 0.15f * stops;
                }
                LetGo();
                told.Append($"{places[goal]}: {walked:F0} m in {time:F0} s, {stops} times something in the way; ");
                float rest = (float)left.Invoke(null, new object[] { goal, Me.Position });
                if (rest > 28f) { bad.AppendLine($"{places[goal]}: after {time:F0} s and {walked:F0} m at {Me.Position:F0}, still {Flat(Me.Position, there):F0} m away, {rest:F0} m to walk, {stops} times against something. The last seconds: {string.Join(", ", trail.Skip(trail.Count - 14))}"); yield return Put(Beside(there)); }
            }
            Debug.Log("Following the arrow: " + told);
            Assert.That(bad.Length, Is.Zero, "The red arrow leads into a dead end. Has the island changed? Then: tools/dev/unity.sh Bot.Ways\n" + bad + told);
        }

        static Vector3 Beside(Vector3 place)
        {
            for (float r = 6f; r < 28f; r += 2f)
            for (int i = 0; i < 16; i++)
            {
                Vector3 p = place + Compass(i * 22.5f) * r;
                p.y = Island.Height(p.x, p.z) + 0.05f;
                if (WaterSurface.Depth(p) <= 0f && Island.Normal(p.x, p.z).y > 0.8f && Inside.Fits(p)) return p;
            }
            return Inside.OnDeck(place);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator VillagersFindTheWayFromStopToStop()
        {
            // the grids the villagers really walk on, when they are ready
            Type type = Inside.Class("VillageGrid");
            VillagerSystem system = All<VillagerSystem>().Single();
            Array Grids() => (Array)Inside.Get(system, "grids");
            bool Ready(object g) => !(bool)Inside.Get(g, "InUse") || (bool)Inside.Get(g, "Ready");
            yield return Until(() => Grids() != null && Grids().Cast<object>().All(Ready), 60f, "the villagers' maps to be drawn");

            // people are no walls: where they happen to stand now says nothing about the way
            foreach (Villager v in All<Villager>()) foreach (Collider c in v.GetComponentsInChildren<Collider>()) c.enabled = false;
            Physics.SyncTransforms();
            bool Standable(Vector3 p) => (bool)type.GetMethod("Standable").Invoke(null, new object[] { p });
            bool Blocked(Vector3 from, Vector3 to, bool sitting) => (bool)type.GetMethod("Blocked").Invoke(null, new object[] { from, to, sitting, null });
            bool Free(Vector3 from, Vector3 to) => (bool)type.GetMethod("Free").Invoke(null, new object[] { from, to });

            var bad = new StringBuilder();
            var route = new int[512]; // as long as the one a villager keeps in mind
            foreach (Neighbour who in Enum.GetValues(typeof(Neighbour)))
            {
                object grid = Grids().GetValue(who == Neighbour.Ines ? 0 : who == Neighbour.Sol ? 1 : 2); // as in VillagerSystem.Populate
                var search = (VillagePath)type.GetMethod("NewSearch").Invoke(grid, null);
                var day = (Stop[])VillagerBook.For(who).Day.Clone();
                var home = (Stop)Inside.Get(All<Villager>().Single(v => (Neighbour)Inside.Get(v, "Who") == who), "home"); // right at their door, not the rough place in the book
                for (int i = 0; i < day.Length; i++) if (day[i].Act == Activity.Home) day[i] = new Stop(day[i].Hour, home.X, home.Z, home.Yaw, Activity.Home);
                // the cells between which a walker looks for the way, and where they end up
                int[] Ends(Vector3 a, Vector3 b) { var args = new object[] { a, b, -1, null, 0, 0 }; type.GetMethod("Ends").Invoke(grid, args); return new[] { (int)args[4], (int)args[5] }; }
                var feet = new Vector3[day.Length];
                for (int i = 0; i < day.Length; i++)
                {
                    Stop s = day[i];
                    string stop = $"{who} at {s.Hour:F1} h, {s.Act} at ({s.X}, {s.Z})";
                    // where somebody stands before sitting down, and then the same questions as at the end of Walker.Tick
                    object walker = Activator.CreateInstance(Inside.Class("Walker"), grid, s);
                    Vector3 seat = (Vector3)Inside.Get(walker, "seat"), before = (Vector3)Inside.Get(walker, "approach");
                    int cell = Ends(i > 0 ? feet[i - 1] : before, before)[1];
                    if (cell < 0) cell = Ends(before, before)[1];
                    feet[i] = before;
                    if (cell < 0) { bad.AppendLine(stop + ": no free spot within 3 m"); continue; }
                    var at = (Vector3)type.GetMethod("Point").Invoke(grid, new object[] { cell });
                    if ((at - before).sqrMagnitude < 12.5f && Standable(before) && Free(at, before)) at = before;
                    feet[i] = at;
                    if ((bool)Inside.Get(walker, "HasSeat"))
                    {
                        if ((at - seat).sqrMagnitude > 3.2f) bad.AppendLine($"{stop}: the seat is {(at - seat).magnitude:F1} m from the nearest free spot, too far to sit down");
                        else if (Blocked(at, seat, true)) bad.AppendLine($"{stop}: something stands between {at:F1} and the seat");
                    }
                    else if (s.Act == Activity.Home && (at - before).sqrMagnitude > 2.25f) bad.AppendLine($"{stop}: the nearest free spot is {(at - before).magnitude:F1} m from the door, too far to go in");
                }
                for (int i = 0; i < day.Length; i++)
                {
                    int next = (i + 1) % day.Length, n;
                    int[] ends = Ends(feet[i], feet[next]);
                    search.Begin(ends[0], ends[1]);
                    while ((n = search.Step(4000, route)) < 0) { }
                    if (n == 0) bad.AppendLine($"{who} finds no way from ({day[i].X}, {day[i].Z}, {day[i].Act}) to ({day[next].X}, {day[next].Z}, {day[next].Act}) at {day[next].Hour:F1} h");
                }
                yield return null;
            }
            Assert.That(bad.Length, Is.Zero, "These villagers will stand and wait. Move the stop in VillagerBook, or what is in the way:\n" + bad);
        }

        /// <summary>Every walk of everybody's day, with the small steps of a fast computer and the long ones of a slow one, worked out at once instead of waited for.
        /// Tam's way down from the pier was repaired and the day below went well, at 15 pictures a second. At 60 they still stood there, and only a picture showed it.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryWalkOfTheDayArrivesAtAnyPictureRate()
        {
            Clock.Paused = true;
            VillagerSystem system = All<VillagerSystem>().Single();
            Array Grids() => (Array)Inside.Get(system, "grids");
            yield return Until(() => Grids() != null && Grids().Cast<object>().All(g => !(bool)Inside.Get(g, "InUse") || (bool)Inside.Get(g, "Ready")), 60f, "the villagers' maps to be drawn");
            Type type = Inside.Class("Walker");
            var around = typeof(VillagerSystem).GetField("s_Around", BindingFlags.NonPublic | BindingFlags.Static);
            var people = All<Villager>().Concat(UnityEngine.Object.FindObjectsByType<Villager>(FindObjectsInactive.Include)).Distinct().ToArray();
            var bad = new StringBuilder();
            int walks = 0;
            foreach (Neighbour who in Enum.GetValues(typeof(Neighbour)))
            {
                Villager self = people.Single(v => (Neighbour)Inside.Get(v, "Who") == who);
                object grid = Grids().GetValue(who == Neighbour.Ines ? 0 : who == Neighbour.Sol ? 1 : 2); // as in VillagerSystem.Populate
                float pace = VillagerBook.For(who).Pace;
                var home = (Stop)Inside.Get(self, "home");
                Stop[] day = VillagerBook.For(who).Day.Select(d => d.Act == Activity.Home ? new Stop(d.Hour, home.X, home.Z, home.Yaw, Activity.Home) : d).ToArray();
                foreach (int pictures in new[] { 240, 60, 30, 15 })
                {
                    object nobody = around.GetValue(null);
                    around.SetValue(null, null); // the others stand somewhere else at that hour
                    object walker = Activator.CreateInstance(type, grid, day[0]);
                    var tick = (Action<float, float, IPlayer, bool>)Delegate.CreateDelegate(typeof(Action<float, float, IPlayer, bool>), walker, type.GetMethod("Tick"));
                    var search = (Action<int>)Delegate.CreateDelegate(typeof(Action<int>), walker, type.GetMethod("Search"));
                    var there = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), walker, type.GetProperty("Arrived").GetGetMethod());
                    var at = (Func<Vector3>)Delegate.CreateDelegate(typeof(Func<Vector3>), walker, type.GetProperty("Position").GetGetMethod());
                    void Walk(Stop to)
                    {
                        Vector3 start = at(), goal = new Vector3(to.X, 0f, to.Z), last = start;
                        float time = 0f, still = 0f, longest = 0f, most = Flat(start, goal) / pace * 2f + 25f;
                        Vector3 stuck = start;
                        type.GetMethod("Go").Invoke(walker, new object[] { to });
                        while (!there() && time < most)
                        {
                            tick(1f / pictures, pace, null, false);
                            search(100000);
                            time += 1f / pictures;
                            still = (at() - last).sqrMagnitude < 1e-8f ? still + 1f / pictures : 0f;
                            last = at();
                            if (still > longest) { longest = still; stuck = last; }
                        }
                        walks++;
                        string way = $"{who} from ({start.x:F1}, {start.z:F1}) to {to.Act} at ({to.X:F1}, {to.Z:F1}), {pictures} pictures a second";
                        if (!there() || Flat(at(), goal) > 1.8f) bad.AppendLine($"{way}: after {time:F0} s at {at():F2}");
                        else if (longest > 6f) bad.AppendLine($"{way}: stood still for {longest:F0} s at {stuck:F2}");
                        type.GetMethod("Put").Invoke(walker, new object[] { to, true });
                    }
                    for (int i = 1; i <= day.Length; i++) Walk(day[i % day.Length]);
                    // the day may call somebody away anywhere, and a talk ends where it ends
                    var cells = (bool[])Inside.Get(grid, "cells");
                    var parts = (int[])Inside.Get(grid, "parts");
                    var cell = (Func<Vector3, int>)Delegate.CreateDelegate(typeof(Func<Vector3, int>), grid, Inside.Class("VillageGrid").GetMethod("Cell"));
                    var random = new System.Random(pictures);
                    for (int n = 0; n < 40; n++)
                    {
                        Stop near = day[random.Next(day.Length)], to = day[random.Next(day.Length)];
                        Vector3 from = new Vector3(near.X, 0f, near.Z) + Compass(random.Next(360)) * (3f + 30f * (float)random.NextDouble());
                        object goal = Inside.Class("VillageGrid").GetMethod("Ground").Invoke(null, new object[] { to.X, to.Z });
                        int c = cell(from), end = (int)Inside.Class("VillageGrid").GetMethod("Nearest").Invoke(grid, new[] { goal, -1 });
                        if (c < 0 || !cells[c] || end < 0 || parts[c] != parts[end]) continue; // outside the map, in a wall, or in a pocket without a way out
                        object feet = Inside.Class("VillageGrid").GetMethod("Ground").Invoke(null, new object[] { from.x, from.z });
                        if (!(bool)Inside.Class("VillageGrid").GetMethod("Standable").Invoke(null, new[] { feet })) continue; // right beside the pier
                        type.GetMethod("Put").Invoke(walker, new object[] { new Stop(0f, from.x, from.z, 0f, Activity.Nets), true });
                        Walk(to);
                    }
                    around.SetValue(null, nobody);
                    yield return null;
                }
            }
            Debug.Log($"{walks} walks worked out");
            Assert.That(walks, Is.GreaterThan(400), "Hardly anybody went anywhere.");
            Assert.That(bad.Length, Is.Zero, $"Of {walks} walks these do not arrive:\n" + bad);
        }

        /// <summary>Tam stood at the end of the pier from noon till night, Pip did not find their own porch, and Juno stumbled over the stool they had just got up from.
        /// Every way was free on the map. Nobody had watched them for a whole day.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator EverybodyInTheVillageGetsWhereTheDayWantsThem()
        {
            Clock.Paused = true;
            Clock.Hour = 4.5f;
            yield return Put(Land(-20f, -215f) + Vector3.up * 0.05f, 0f, 0.5f);
            var them = All<Villager>().Concat(UnityEngine.Object.FindObjectsByType<Villager>(FindObjectsInactive.Include)).Distinct()
                .Where(v => (Neighbour)Inside.Get(v, "Who") is Neighbour.Wren or Neighbour.Tam or Neighbour.Bram or Neighbour.Juno).ToArray();
            Assert.That(them.Length, Is.EqualTo(4), "Four of them have their day in the village. Pip only runs around.");
            var late = new float[them.Length];
            var plans = new Stop[them.Length];
            var bad = new StringBuilder();
            int walks = 0;
            Clock.Paused = false;
            Time.captureDeltaTime = 1f / 15f; // a slow computer takes long strides, and those touch what small ones miss
            while (Clock.Hour < 21.5f)
            {
                for (int i = 0; i < them.Length; i++)
                {
                    var plan = (Stop)Inside.Do(them[i], "Plan");
                    if (plan.X != plans[i].X || plan.Z != plans[i].Z) { plans[i] = plan; late[i] = 0f; walks++; }
                    if (late[i] < 0f) continue;
                    var p = (Vector3)Inside.Get(Inside.Get(them[i], "Walk"), "Position");
                    if ((bool)Inside.Get(them[i], "inside") || Flat(p, new Vector3(plan.X, 0f, plan.Z)) < 1.6f) late[i] = 0f;
                    else if ((late[i] += Time.deltaTime) > 120f)
                    {
                        bad.AppendLine($"{them[i].name} wants to {plan.Act} at ({plan.X:F0}, {plan.Z:F0}) and is still at {p:F1} at {Clock.Hour:F1} h");
                        late[i] = -1f;
                    }
                }
                yield return null;
            }
            Assert.That(walks, Is.GreaterThan(15), "The day went by without anybody going anywhere.");
            Assert.That(bad.Length, Is.Zero, "They stand somewhere on the way for minutes:\n" + bad);
        }

        /// <summary>A dry spot within reach where a person fits.</summary>
        internal static bool Beside(Interactable it, out Vector3 feet)
        {
            Vector3 f = it.Focus;
            foreach (float share in new[] { 0.5f, 0.7f, 0.9f })
            for (int k = 0; k < 24; k++)
            {
                Vector3 p = f + Compass(k * 15f) * Mathf.Max(it.Range * share, 0.55f);
                float land = Island.Height(p.x, p.z);
                p.y = Physics.Raycast(new Vector3(p.x, f.y + 0.6f, p.z), Vector3.down, out RaycastHit h, 3f, 1, QueryTriggerInteraction.Ignore) ? Mathf.Max(h.point.y, land) : land;
                feet = p;
                if (Mathf.Abs(p.y - f.y) < 2f && WaterSurface.Depth(p) < 0.5f && Inside.Fits(p)) return true;
            }
            feet = f;
            return false;
        }
    }
}
