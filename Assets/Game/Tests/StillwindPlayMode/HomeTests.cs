using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>The six furnished houses: one knocks, walks in, uses what is there, sleeps, visits a neighbour and comes out again.</summary>
    public sealed class HomeTests : PlayTest
    {
        static IEnumerable<Home> Homes()
        {
            Assert.That(Home.s_AllIds.Length, Is.EqualTo(6));
            foreach (string id in Home.s_AllIds)
            {
                Home home = Home.Named(id);
                Assert.IsNotNull(home, $"There is no {id} on the island.");
                Assert.IsNotNull(home.Door, $"{id} has no door.");
                yield return home;
            }
        }

        static Interactable[] Things(Home home) => All<Interactable>().Where(i => i.Room == home).OrderBy(i => i.name).ToArray();

        /// <summary>Every place on the floor where somebody fits.</summary>
        static List<Vector3> Floor(Home home)
        {
            var free = new List<Vector3>();
            for (float x = -home.Half.x; x <= home.Half.x; x += 0.2f)
                for (float z = -home.Half.z; z <= home.Half.z; z += 0.2f)
                {
                    Vector3 p = home.transform.TransformPoint(home.Floor + new Vector3(x, 0f, z));
                    if (home.Holds(p + Vector3.up * 0.1f, -0.15f) && Boards(p, out float y) && Mathf.Abs(y - p.y) < 0.15f && Inside.Fits(new Vector3(p.x, y + 0.03f, p.z))) free.Add(new Vector3(p.x, y + 0.02f, p.z));
                }
            Assert.That(free.Count, Is.GreaterThan(4), $"There is nowhere to stand in {home.Id}.");
            return free;
        }

        static float Toward(Vector3 from, Vector3 to) => Quaternion.LookRotation(new Vector3(to.x - from.x, 0f, to.z - from.z)).eulerAngles.y;

        static IEnumerator Press(float seconds = 0.1f)
        {
            GameInput.FakeInteract = true;
            yield return Seconds(seconds);
            GameInput.FakeInteract = false;
        }

        static IEnumerator Leap()
        {
            GameInput.FakeJump = true;
            yield return Seconds(0.1f);
            GameInput.FakeJump = false;
        }

        /// <summary>Before a thing in a room, looking at it, until it is offered. A person tries another place when the first one is no good.</summary>
        static IEnumerator Face(List<Vector3> floor, Interactable it, Action<bool> answer)
        {
            bool offered = false;
            foreach (Vector3 at in floor.OrderBy(p => Mathf.Abs(Flat(p, it.Focus) - 0.75f) + 0.3f * (1f - Vector3.Dot((p - it.Focus).normalized, it.transform.forward))).Where((p, i) => i % 3 == 0).Take(4))
            {
                yield return Put(at, Toward(at, it.Focus), 0.35f);
                yield return Try(() => Interactor.Target == it, 0.5f, so => offered = so);
                if (offered) break;
            }
            answer(offered);
        }

        /// <summary>Beamed into the middle of a room, which is then lit and furnished.</summary>
        static IEnumerator Enter(Home home)
        {
            yield return Put(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f, 0f, 0.5f);
            yield return Until(() => Home.Now == home && Things(home).Length > 0, 3f, $"the furniture of {home.Id}");
        }

        [UnityTest]
        public IEnumerator UsingTheTopInMotionDoesNotFlashACloseView([Values(false, true)] bool turning)
        {
            Comfort.CalmCamera = true;
            Settings.Notify();
            Home home = Home.Named("home_pip");
            yield return Enter(home);
            SpinningTop top = All<SpinningTop>().Single();
            bool found = false;
            yield return Face(Floor(home), top, ok => found = ok);
            Assert.IsTrue(found, "The top was never offered.");
            if (turning) GameInput.FakeLook = new Vector2(0.24f, 0f);
            else GameInput.FakeMove = new Vector2(0f, 0.35f);
            yield return Seconds(0.1f);
            Assert.That(Interactor.Target, Is.EqualTo(top));
            if (turning) Assert.That((float)Inside.Get(Cam.Rig, "m_Untouched"), Is.Zero);
            else Assert.That(Me.MoveInput.sqrMagnitude, Is.GreaterThan(0.01f));
            Camera eye = Cam.Rig.Camera;
            int cuts = 0;
            bool near = false;
            GameInput.FakeInteract = true;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                Vector3 at = eye.transform.position;
                Quaternion turn = eye.transform.rotation;
                float wide = eye.fieldOfView;
                yield return null;
                if (t >= 0.2f) LetGo();
                if (Mathf.Abs(eye.fieldOfView - wide) > 9f || Vector3.Distance(at, eye.transform.position) > 1.2f || Quaternion.Angle(turn, eye.transform.rotation) > 9f) cuts++;
                Assert.IsFalse(near && eye.fieldOfView > 50f, "The near view flashed and went straight back.");
                near |= eye.fieldOfView < 45f;
            }
            Assert.That((float)Inside.Get(top, "w"), Is.GreaterThan(0f), "The press never spun the top.");
            Assert.That(cuts, Is.LessThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator BehindAShutDoorTheIslandFallsQuiet()
        {
            float Walls() { var m = System.Text.RegularExpressions.Regex.Match(AudioDirector.Report(), @"indoors ([0-9.]+)"); return m.Success ? float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0f; }
            float Dull() => UnityEngine.Object.FindObjectsByType<AudioLowPassFilter>().Where(f => f.enabled && f.TryGetComponent(out AudioSource a) && a.isPlaying).Select(f => f.cutoffFrequency).DefaultIfEmpty(22000f).Min();

            Home home = Home.Named("home_wren");
            Vector3 door = home.Door.Focus, yard = door + home.transform.forward * 4f;
            yield return Put(new Vector3(yard.x, Island.Height(yard) + 0.05f, yard.z), 0f, 1.5f);
            yield return Real(0.9f); // sound keeps to the real clock, however fast the test runs
            Assert.That(Walls(), Is.EqualTo(0f), "The island is muffled in the open air.");
            Assert.That(Dull(), Is.GreaterThan(15000f), "The island is muffled in the open air.");
            yield return Enter(home);
            yield return Until(() => Walls() > 0.95f, 4f, "the walls of a house to keep the island out");
            Assert.That(Dull(), Is.LessThan(3000f), "Wind and birds sound as clear in a house as outside.");
            yield return Put(new Vector3(yard.x, Island.Height(yard) + 0.05f, yard.z), 0f, 1.5f);
            yield return Real(0.9f);
            Assert.That(Walls(), Is.EqualTo(0f), "The island stays muffled after one has left the house.");
        }

        /// <summary>The gramophone plays the island's own tune, and the island went on playing it too, some bars apart. In the menu it went on at full volume over the menu's own quiet.</summary>
        [UnityTest]
        public IEnumerator TheGramophoneHasTheRoomToItself()
        {
            float Island_() => (float)Inside.Get(AudioDirector.Current.Music, "m_Aside");
            Home home = Home.Named("home_juno");
            yield return Enter(home);
            var gramophone = UnityEngine.Object.FindAnyObjectByType<Gramophone>();
            gramophone.Interact(Me);
            yield return Until(() => Inside.Get(gramophone, "song") != null, 15f, "the needle to find the groove");
            object song = Inside.Get(gramophone, "song");
            float Loud() => (float)Inside.Get(song, "NowVolume");
            yield return Until(() => Island_() < 0.1f, 8f, "the island's music to make way for the gramophone");
            yield return Until(() => Loud() > 0.4f, 5f, "the record to come up to speed");
            Time.captureDeltaTime = 0f;
            Game.Enter(GameMode.Paused);
            yield return Real(1.5f);
            Assert.That(Loud(), Is.LessThan(0.2f), "Time stands still, and the gramophone plays on as loud as ever.");
            Assert.That(Island_(), Is.LessThan(0.1f), "In the menu the island plays along with the gramophone again.");
            Game.Enter(GameMode.Play);
            yield return Real(0.5f);
            Time.captureDeltaTime = Step;
            Vector3 yard = home.Door.Focus + home.transform.forward * 4f;
            yield return Put(new Vector3(yard.x, Island.Height(yard) + 0.05f, yard.z), 0f, 1.5f);
            yield return Until(() => Island_() > 0.7f, 8f, "the island's music to come back in the open air");
        }

        [UnityTest]
        public IEnumerator FlowersLeaveTheOpenDoorAlone()
        {
            var flowers = All<Curio>().Where(c => c.Prompt == "Smell the flowers").ToArray();
            Assert.IsNotEmpty(flowers);
            Home home = Homes().OrderBy(h => flowers.Min(c => Flat(c.Focus, h.Door.Focus))).First();
            Vector3 door = home.Door.Focus;
            Curio pot = flowers.OrderBy(c => Flat(c.Focus, door)).First();
            Vector3 mat = door + home.transform.forward * 0.65f + Vector3.ProjectOnPlane(pot.Focus - door, Vector3.up).normalized * 0.38f;
            mat.y = Boards(new Vector3(mat.x, door.y - 1.1f, mat.z), out float y) ? Mathf.Max(y, Island.Height(mat)) : Island.Height(mat);
            yield return Put(mat + Vector3.up * 0.03f, Toward(mat, pot.Focus));
            Assert.IsTrue(pot.Available && pot.From(Me.Position), "The flower pot was never in reach of a guest.");
            home.Door.Open(4f);
            yield return Until(() => home.Door.Ajar > 0.8f, 3f, "the door to open");
            Assert.That(Flat(Me.Position, door), Is.LessThan(1.1f));
            Assert.That(Flat(Me.Position, pot.Focus), Is.LessThan(pot.Range));
            Assert.IsFalse(pot.From(Me.Position), "The pot still accepts a press in the doorway.");
            GameInput.FakeInteract = true;
            yield return null;
            LetGo();
            Assert.That(Interactor.Target, Is.Not.EqualTo(pot));
        }

        [UnityTest]
        public IEnumerator OneKnocksWalksInAndWalksOutAgainOfEveryHouse()
        {
            foreach (Home home in Homes())
            {
                Vector3 door = home.Door.Focus, away = home.transform.forward; // every door looks along the front of its house
                Assert.IsFalse(home.Shown, $"{home.Id} is furnished although nobody has knocked.");
                Vector3 mat = door + away * 1.05f;
                mat.y = Boards(new Vector3(mat.x, door.y - 1.1f, mat.z), out float y) ? Mathf.Max(y, Island.Height(mat)) : Island.Height(mat);
                yield return Put(mat + Vector3.up * 0.03f, Toward(mat, door), 0.8f);
                Assert.That(Interactor.Target, Is.EqualTo(home.Door), $"One cannot knock at {home.Id}. {Where()}");
                Assert.That(home.Door.Prompt, Is.EqualTo("Knock"));
                yield return Press();
                yield return Until(() => home.Door.IsOpen, 4f, $"the door of {home.Id} to open");
                Assert.That(home.Shown, $"The door of {home.Id} opens on an empty room.");
                yield return Seconds(0.8f);

                for (float t = 0f; t < 4f && Home.Now != home; t += Time.deltaTime) { Push(-away); yield return null; }
                LetGo();
                Assert.That(Home.Now, Is.EqualTo(home), $"One cannot walk into {home.Id}. {Where()}");
                Assert.That(Things(home).Length, Is.GreaterThanOrEqualTo(3), $"There is hardly anything to do in {home.Id}.");
                foreach (Interactable it in Things(home)) Assert.That(home.Holds(it.Focus, 0.6f), $"'{it.name}' of {home.Id} is outside its walls, at {it.Focus:F2}.");

                Vector3 before = Floor(home).OrderBy(p => Mathf.Abs(Flat(p, door) - 0.75f)).First();
                yield return Put(before, Toward(before, door), 0.6f);
                if (!home.Door.IsOpen)
                {
                    yield return Until(() => Interactor.Target == home.Door, 4f, $"the door of {home.Id} to be offered from inside");
                    Assert.That(home.Door.Prompt, Is.EqualTo("Open the door"));
                    yield return Press();
                    yield return Until(() => home.Door.IsOpen, 3f, $"the door of {home.Id} to open from inside");
                    yield return Seconds(0.8f);
                }
                for (float t = 0f; t < 5f && Flat(Me.Position, door) < 2.6f; t += Time.deltaTime)
                {
                    // first in front of the door, then straight out
                    Vector3 p = Me.Position, way = Vector3.Dot(p - door, away) < 0.1f ? door + away * 0.4f - p : away;
                    Push(way);
                    yield return null;
                }
                LetGo();
                Assert.IsNull(Home.Now, $"One cannot leave {home.Id}. {Where()}");
                yield return Until(() => !home.Shown, 12f, $"the door of {home.Id} to close behind somebody");
                Assert.That(Things(home), Is.Empty, $"The furniture of {home.Id} goes on working behind a closed door.");
            }
        }

        /// <summary>The explorer steps back from the opening door. That took them beside the doorway, and whoever held the key straight on ran against the wall
        /// there, every fifth time. The test above never saw it: it steers to the middle of the door by itself.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverOpensTheDoorAndWalksStraightOnIsOutside()
        {
            string stuck = "";
            int tried = 0;
            foreach (Home home in Homes())
                foreach (float beside in new[] { -0.3f, -0.1f, 0.25f })
                    foreach (float before in new[] { 0.65f, 1.15f })
                    {
                        Vector3 door = home.Door.Focus, away = home.transform.forward, at = door - away * before + home.transform.right * beside;
                        at.y = home.transform.TransformPoint(home.Floor).y + 0.05f;
                        Inside.Do(home.Door, "StartOver");
                        yield return Put(at, Toward(at, at + away), 0.7f);
                        yield return Until(() => Interactor.Target == home.Door, 3f, $"the door of {home.Id} to be offered from inside");
                        yield return Press();
                        yield return Seconds(0.6f);
                        Vector3 from = Me.Position;
                        for (float t = 0f; t < 3f && Vector3.Dot(Me.Position - door, away) < 0.6f; t += Time.deltaTime) { Push(away); yield return null; }
                        LetGo();
                        tried++;
                        if (Vector3.Dot(Me.Position - door, away) < 0.6f) stuck += $"\n{home.Id}: pressed {beside:F2} m beside the middle and {before:F2} m before it, stepped to {Vector3.Dot(from - door, home.transform.right):F2} m beside it";
                    }
            Assert.That(tried, Is.EqualTo(36));
            Assert.That(stuck, Is.Empty, "Whoever goes straight on runs against the wall beside the door:" + stuck);
        }

        static readonly string[] s_Hosts = { "wren", "pip", "bram", "juno" };

        /// <summary>They used to stand on the doorstep until nobody looked. Somebody who waited for Wren in her room never saw her come in.</summary>
        [UnityTest]
        public IEnumerator WhoeverComesHomeWalksInAndSitsDown([ValueSource(nameof(s_Hosts))] string id, [Values(true, false)] bool guest)
        {
            Home home = Home.Named("home_" + id);
            Vector3 door = home.Door.Focus, away = home.transform.forward, low = home.transform.TransformPoint(home.Floor);
            Villager host = UnityEngine.Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).First(v => Inside.Get(v, "Who").ToString().ToLowerInvariant() == id);
            Clock.Paused = true;
            Clock.Hour = 22f;
            yield return Seconds(0.5f);
            if (guest)
            {
                yield return Enter(home);
                Vector3 far = Floor(home).OrderByDescending(p => Flat(p, door)).First();
                yield return Put(far, Toward(far, door), 0.3f);
            }
            else
            {
                Vector3 street = door + away * 5f + home.transform.right * 1.2f;
                yield return Put(Land(street.x, street.z) + Vector3.up * 0.05f, Toward(street, door), 0.5f);
            }
            string How() { object w = Inside.Get(host, "Walk"); return $"They are at {host.transform.position:F1} ({(host.gameObject.activeSelf ? "to be seen" : "away")}), arrived {Inside.Get(w, "Arrived")}, tries {Inside.Get(w, "tries")}, at the door {Inside.Get(host, "AtDoor")}, inside {Inside.Get(host, "inside")}, the player in {(Home.Now != null ? Home.Now.Id : "no room")}. {Where()}"; }
            // back to where they spend the end of the day, and from there home
            Inside.Do(host, "Farewell");
            Inside.Set(host, "inside", false);
            host.gameObject.SetActive(true);
            Stop[] day = VillagerBook.For((Neighbour)Inside.Get(host, "Who")).Day;
            Inside.Class("Walker").GetMethod("Put").Invoke(Inside.Get(host, "Walk"), new object[] { day[Array.FindIndex(day, s => s.Act == Activity.Home) - 1], true });
            yield return Seconds(0.3f);
            Assert.That(Flat(host.transform.position, door), Is.GreaterThan(8f), $"{id} should still be out, but is at {host.transform.position:F1}.");
            Stop step = (Stop)Inside.Get(host, "home");
            for (float w = 0f; w < 110f && Flat(host.transform.position, new Vector3(step.X, 0f, step.Z)) > 1.6f && Inside.Get(host, "coming") == null && host.gameObject.activeSelf; w += Time.deltaTime) yield return null;
            Assert.That(Flat(host.transform.position, new Vector3(step.X, 0f, step.Z)) < 3f || Inside.Get(host, "coming") != null, $"{id} did not walk home to ({step.X:F1}, {step.Z:F1}). {How()}");

            bool came = false;
            string trouble = "";
            float t = 0f;
            Transform[] feet = host.GetComponentsInChildren<Transform>(true).Where(b => b.name is "foot_l" or "foot_r").ToArray();
            Assert.That(feet.Length, Is.EqualTo(2), $"{id} has no feet.");
            for (; t < 30f && !(came && Inside.Get(host, "coming") == null); t += Time.deltaTime)
            {
                object way = Inside.Get(host, "coming");
                came |= way != null;
                if (way != null && (float)Inside.Get(way, "sit") <= 0f && trouble.Length == 0)
                {
                    Vector3 p = host.transform.position;
                    Assert.IsTrue(host.From(p - host.transform.forward), $"{id} cannot be spoken to on the way in.");
                    if (Physics.CheckCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 1.1f, 0.1f, 1, QueryTriggerInteraction.Ignore)) trouble = $"walks through something at {p:F2}";
                    else if (home.Holds(p, -0.35f) && Mathf.Abs(p.y - low.y) > 0.12f) trouble = $"has their feet {p.y - low.y:F2} m above the floor at {p:F2}";
                    else if (home.Holds(p, -0.35f) && feet.Min(f => f.position.y) < low.y) trouble = $"wades {low.y - feet.Min(f => f.position.y):F2} m deep through the floor at {p:F2}";
                }
                yield return null;
            }
            Assert.That(came, $"{id} stands at the door for {t:F0} s and does not go in. {How()}");
            Assert.That(trouble, Is.Empty, $"{id} {trouble}.");
            Assert.That(t, Is.LessThan(29f), $"{id} does not get to their chair: {host.transform.position:F2}.");
            Assert.That(host.Sits && host.isActiveAndEnabled, $"{id} does not sit down at home.");
            Assert.IsTrue(host.From(host.transform.position + host.transform.forward), $"{id} cannot be addressed from in front.");
            Assert.IsFalse(host.From(host.transform.position - host.transform.forward), $"{id} can be addressed through the back of the chair.");
            if (guest) yield break;
            yield return Until(() => !home.Shown, 9f, $"the door to close behind {id}");
            Assert.IsFalse(host.gameObject.activeSelf, $"{id} is still to be seen behind the closed door.");
        }

        /// <summary>For a day every room was drawn behind its closed walls: ten thousand triangles each, all the time.</summary>
        /// <summary>The door and the room behind it have to wake up together, however far away somebody watches.</summary>
        [UnityTest]
        public IEnumerator FromAcrossTheSquareOneSeesThemGoIn([Values(24f, 36f, 44f, 60f)] float far)
        {
            Home home = Home.Named("home_juno");
            Vector3 door = home.Door.Focus, away = home.transform.forward, from = door + away * far;
            Villager host = UnityEngine.Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).First(v => Inside.Get(v, "Who").ToString() == "Juno");
            Clock.Paused = true;
            Clock.Hour = 22f;
            yield return Seconds(0.5f);
            yield return Put(Land(from.x, from.z) + Vector3.up * 0.05f, Toward(from, door), 0.6f);
            Inside.Do(host, "Farewell");
            Inside.Set(host, "inside", false);
            host.gameObject.SetActive(true);
            Inside.Class("Walker").GetMethod("Put").Invoke(Inside.Get(host, "Walk"), new object[] { Inside.Get(host, "home"), true });
            float bare = 0f, most = 0f;
            for (float t = 0f; t < 9f; t += Time.deltaTime)
            {
                bare = home.Door.Ajar > 0.6f && !home.Shown ? bare + Time.deltaTime : 0f;
                most = Mathf.Max(most, bare);
                yield return null;
            }
            Assert.That(most, Is.LessThan(0.5f), $"From {far:F0} m away one sees an open door with no room behind it for {most:F1} s.");
            Assert.That((bool)Inside.Get(host, "inside"), $"Seen from {far:F0} m away, Juno stands at the door for ever. The door is {home.Door.Ajar:F2} open.");
        }

        [UnityTest]
        public IEnumerator ADoorAlmostShutOpensAgainForWhoeverRunsBack([Values(0.12f, 0.05f)] float ajar)
        {
            Home home = Home.Named("home_yours");
            Door door = home.Door;
            Vector3 at = door.Focus, away = home.transform.forward;
            yield return Put(Land(at.x + away.x * 7f, at.z + away.z * 7f) + Vector3.up * 0.1f, Toward(at, at + away), 0.4f);
            door.Open(2.5f);
            yield return Until(() => door.Ajar > 0.9f, 4f, "the door to open");
            yield return Until(() => door.Ajar < ajar, 9f, "the door to close");
            Assert.That(door.Ajar, Is.GreaterThan(0.005f), "It shut in a single picture.");
            yield return Put(Land(at.x + away.x * 1.4f, at.z + away.z * 1.4f) + Vector3.up * 0.4f, Toward(at + away, at), 0f);
            yield return Until(() => door.Ajar > 0.8f, 3f, $"the door to open again when it was {ajar:P0} open");
        }

        [UnityTest]
        public IEnumerator NoDoorClosesWhileSomebodyTakesAPhotograph()
        {
            Home home = Home.Named("home_wren");
            Vector3 at = home.Door.Focus, away = home.transform.forward;
            yield return Put(Land(at.x + away.x * 7f, at.z + away.z * 7f) + Vector3.up * 0.1f, Toward(at, at + away), 0.4f);
            home.Door.Open(1f);
            yield return Until(() => home.Door.Ajar > 0.9f, 4f, "the door to open");
            Game.Enter(GameMode.Photo);
            Time.timeScale = 1f; // or it would take half a minute
            for (float t = 0f; t < 5f; t += Time.deltaTime) yield return null;
            bool open = home.Door.Ajar > 0.9f && home.Shown;
            Game.Enter(GameMode.Play);
            Time.timeScale = 1f;
            Assert.That(open, "The door shut in the middle of a photograph, through whoever stood there.");
            yield return Until(() => home.Door.Ajar < 0.01f, 9f, "the door to close afterwards");
        }

        [UnityTest]
        public IEnumerator ARoomNobodyIsInIsNotDrawn()
        {
            int Drawn(Home h) => h.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled && r.gameObject.activeInHierarchy);
            int Solid(Home h) => h.GetComponentsInChildren<Collider>(true).Count(c => c.enabled && c.gameObject.activeInHierarchy);
            foreach (var h in Homes()) Assert.That(Drawn(h) == 0 && Solid(h) == 0 && !h.Shown, $"{h.Id} is furnished with nobody in it: {Drawn(h)} drawn, {Solid(h)} solid.");
            foreach (var h in Homes())
            {
                yield return Enter(h);
                Assert.That(Drawn(h) > 3 && Solid(h) > 3, $"{h.Id} is bare: {Drawn(h)} drawn, {Solid(h)} solid.");
                Vector3 door = h.Door.Focus, away = h.transform.forward;
                yield return Put(Land(door.x + away.x * 7f, door.z + away.z * 7f) + Vector3.up * 0.1f, 0f, 0.3f);
                yield return Until(() => !h.Shown, 9f, $"{h.Id} to be put away");
                Assert.That(Drawn(h) == 0 && Solid(h) == 0, $"{h.Id} is still there after the visit: {Drawn(h)} drawn, {Solid(h)} solid.");
            }
        }

        /// <summary>A house puts its furniture away when nobody is in. One guest then walked through the village with an invisible cup in the hand.</summary>
        [UnityTest]
        public IEnumerator ACupCarriedOutOfTheHouseStaysInSight()
        {
            bool Seen(Component it) => it.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled && r.gameObject.activeInHierarchy && r.name != "tea");
            Home home = Home.Named("home_wren");
            yield return Enter(home);
            HandItem cup = Things(home).OfType<HandItem>().First(i => i.name == "Cup");
            Transform belongs = cup.transform.parent;
            cup.Interact(Me);
            yield return Until(() => HandItem.Current == cup, 4f, "the cup to be in the hand");
            Vector3 door = home.Door.Focus, away = home.transform.forward;
            yield return Put(Land(door.x + away.x * 8f, door.z + away.z * 8f) + Vector3.up * 0.1f, Toward(door, door + away), 0.5f);
            yield return Until(() => !home.Shown, 9f, "the room to be put away");
            yield return Seconds(0.3f);
            Assert.That(HandItem.Current == cup, $"The cup has left the hand outside the door. {Where()}");
            Assert.That(Seen(cup), $"The cup in the hand cannot be seen outside the house. {Where()}");
            GameInput.FakeInteract = true;
            yield return Seconds(0.1f);
            GameInput.FakeInteract = false;
            yield return Until(() => HandItem.Current == null, 3f, "the cup to be put down");
            Assert.That(Inside.Call("Home", "Reaches", cup), Is.True, $"The cup on the grass cannot be picked up again. {Where()}");
            yield return Until(() => cup.transform.parent == belongs, 30f, "the cup to find its way home");
            yield return Enter(home);
            Assert.That(Seen(cup), $"The cup is gone from its table. {Where()}");
        }

        /// <summary>A guest went out to Wren, and the door fell shut between them and their own view.</summary>
        [UnityTest]
        public IEnumerator TheDoorStaysOpenAsLongAsSomebodyIsWatchedThroughIt()
        {
            Home home = Home.Named("home_wren");
            yield return Enter(home);
            Vector3 door = home.Door.Focus, away = home.transform.forward;
            Vector3 before = Floor(home).OrderBy(p => Mathf.Abs(Flat(p, door) - 0.9f) + Mathf.Abs(Vector3.Dot(p - door, home.transform.right))).First();
            yield return Put(before, Toward(before, door), 0.4f);
            home.Door.Open(4f);
            yield return Seconds(0.9f);
            bool Within(Vector3 p) => Vector3.Dot(p - door, away) < 0f;
            float watched = 0f;
            void Look()
            {
                bool through = Within(Camera.main.transform.position) && !Within(Me.Position);
                if (through) watched += Time.deltaTime;
                Assert.IsFalse(through && home.Door.Ajar < 0.5f, $"The door closes between the explorer and the camera at {Camera.main.transform.position:F1}. {Where()}");
            }
            for (float t = 0f; t < 6f && Vector3.Dot(Me.Position - door, away) < 2.3f; t += Time.deltaTime) { Push(away); Look(); yield return null; }
            LetGo();
            for (float t = 0f; t < 7f; t += Time.deltaTime) { Look(); yield return null; }
            Assert.That(watched, Is.GreaterThan(3f), "The camera was outside all the time, so nothing has been tested.");
            for (float t = 0f; t < 6f && Vector3.Dot(Me.Position - door, away) < 7f; t += Time.deltaTime) { Push(away); Look(); yield return null; }
            LetGo();
            yield return Until(() => home.Door.Ajar <= 0f, 9f, "the door to close behind somebody who has gone"); // for whoever comes back earlier it opens again
            yield return Put(Land(door.x + away.x * 1.2f, door.z + away.z * 1.2f) + Vector3.up * 0.3f, Toward(door, door + away), 1.2f);
            Assert.IsFalse(Within(Camera.main.transform.position), "The camera looks through a door that is shut.");
        }

        /// <summary>A guest who opened Pip's door from inside had it go right through them, and stood in the wood until they gave up.</summary>
        [UnityTest]
        public IEnumerator ADoorGoesThroughNobody([ValueSource(nameof(s_Rooms))] (string id, int least) room)
        {
            Home home = Home.Named("home_" + room.id);
            yield return Enter(home);
            Door door = home.Door;
            Vector3 at = door.Focus, away = home.transform.forward, side = home.transform.right;
            float Between()
            {
                door.Now(out Vector3 a, out Vector3 b);
                a.y = b.y = 0f;
                Vector3 me = Me.Position, line = b - a;
                me.y = 0f;
                return (me - a - line * Mathf.Clamp01(Vector3.Dot(me - a, line) / line.sqrMagnitude)).magnitude;
            }
            List<Vector3> floor = Floor(home).Where(p => Flat(p, at) < 1.1f).ToList();
            Assert.That(floor, Is.Not.Empty, $"There is no room to stand behind the door of {home.Id}.");
            foreach (float aside in new[] { -0.4f, 0f, 0.4f })
            {
                yield return Put(Land(at.x + away.x * 7f, at.z + away.z * 7f) + Vector3.up * 0.3f, Toward(at, at + away), 0.2f); // or somebody looks in through the doorway, and it stays open
                Vector3 want = at - away * 0.4f + side * aside, near = floor.OrderBy(p => Flat(p, want)).First();
                for (float t = 0f; t < 9f && !(door.Ajar <= 0f && door.Available); t += Time.deltaTime) yield return null;
                Assert.That(door.Available, $"The door of {home.Id} does not close again: {door.Ajar:F2} open, {(door.IsOpen ? "held" : "free")}, {Flat(Me.Position, at):F2} m from the player, camera at {Camera.main.transform.position:F1}. {Where()}");
                yield return Enter(home);
                yield return Put(near, Toward(near, at), 0.3f);
                door.Interact(Me);
                float least = 9f;
                for (float t = 0f; t < 4f && door.Ajar < 0.97f; t += Time.deltaTime) { yield return null; if (door.Ajar > 0.02f) least = Mathf.Min(least, Between()); }
                Assert.That(door.Ajar, Is.GreaterThan(0.9f), $"The door of {home.Id} does not open for somebody at {near:F2}. {Where()}");
                Assert.That(least, Is.GreaterThan(0.2f), $"The door of {home.Id} swings through somebody at {near:F2}. {Where()}");
                // against the open leaf, from both sides
                door.Now(out Vector3 hinge, out Vector3 edge);
                Vector3 half = (hinge + edge) * 0.5f, across = Vector3.Cross(Vector3.up, edge - hinge).normalized;
                foreach (float way in new[] { 1f, -1f })
                {
                    Vector3 from = half + across * (0.5f * way);
                    if (!floor.Any(p => Flat(p, from) < 0.2f)) continue;
                    yield return Put(new Vector3(from.x, near.y, from.z), Toward(from, half), 0.4f);
                    Push(half - from);
                    for (float t = 0f; t < 1.2f; t += Time.deltaTime) { yield return null; Assert.That(Between(), Is.GreaterThan(0.15f), $"One can stand in the open door of {home.Id}, {door.Ajar:F2} open, from {hinge:F2} to {edge:F2}, put down at {from:F2}, after {t:F2} s. {Where()}"); }
                    LetGo();
                }
                // and out into the open, or it would be a trap
                yield return Put(near, Toward(near, at), 0.2f);
                for (float t = 0f; t < 7f && Vector3.Dot(Me.Position - at, away) < 1f; t += Time.deltaTime)
                {
                    Vector3 to = Vector3.Dot(Me.Position - at, away) < -0.35f && Mathf.Abs(Vector3.Dot(Me.Position - at, side)) > 0.12f ? at - away * 0.35f - Me.Position : at + away * 1.5f - Me.Position;
                    Push(to);
                    yield return null;
                }
                LetGo();
                Assert.That(Vector3.Dot(Me.Position - at, away), Is.GreaterThan(0.9f), $"Nobody gets out of {home.Id} past the open door. {Where()}");
            }
        }

        /// <summary>A guest who walked in found themselves on the piano stool.</summary>
        [UnityTest]
        public IEnumerator NobodyWalksOverTheFurniture([ValueSource(nameof(s_Rooms))] (string id, int least) room)
        {
            Home home = Home.Named("home_" + room.id);
            yield return Enter(home);
            float low = home.transform.TransformPoint(home.Floor).y;
            List<Vector3> floor = Floor(home);
            foreach (Vector3 at in floor.Where((p, i) => i % Mathf.Max(1, floor.Count / 5) == 0))
                for (int turn = 0; turn < 360; turn += 60)
                {
                    yield return Put(at, turn, 0.1f);
                    float top = Me.Position.y;
                    Assert.That(top - low, Is.LessThan(0.15f), $"Whoever is set down at {at:F2} in {home.Id} ends up on the furniture. {Where()}");
                    Push(Compass(turn));
                    for (float t = 0f; t < 0.9f; t += Time.deltaTime)
                    {
                        yield return null;
                        if (Home.Now == home && Me.State == MoveState.Ground) top = Mathf.Max(top, Me.Position.y);
                    }
                    LetGo();
                    Assert.That(top - low, Is.LessThan(0.33f), $"Walking from {at:F2} towards {turn} degrees in {home.Id} leads up onto the furniture. {Where()}");
                }
        }

        static readonly (string id, int least)[] s_Rooms = { ("wren", 7), ("pip", 5), ("bram", 4), ("yours", 6), ("juno", 4), ("ines", 3) };

        [UnityTest]
        public IEnumerator EverythingInARoomCanBeUsed([ValueSource(nameof(s_Rooms))] (string id, int least) room)
        {
            Home home = Home.Named("home_" + room.id);
            var silent = new List<string>();
            int used = 0;
            yield return Enter(home);
            List<Vector3> floor = Floor(home);
            foreach (Interactable it in Things(home))
            {
                if (it == null || it is Keepsake && !it.Available) continue; // souvenirs come with the journey, and for the upper row of frames one has to look up
                bool offered = false;
                yield return Face(floor, it, so => offered = so);
                if (!offered) { if (it.Available) silent.Add(it.name); continue; }
                used++;
                yield return Press(it.Mode == InteractMode.Hold ? Mathf.Min(it.HoldSeconds, 1.5f) + 0.3f : 0.1f); // the hands of a clock may be held for ever
                yield return Seconds(1.1f);
                for (int k = 0; k < 4 && Me.State == MoveState.Attached; k++) { yield return Leap(); yield return Seconds(1.2f); }
                yield return Until(() => Me.State == MoveState.Ground, 3f, $"'{it.name}' of {home.Id} to let go again"); // a bed may still be bouncing
                Assert.That(Home.Now, Is.EqualTo(home), $"'{it.name}' puts somebody through the wall of {home.Id}. {Where()}");
                if (HandItem.Current != null) { HandItem.Current.Drop(); yield return Seconds(0.3f); }
            }
            Assert.That(silent, Is.Empty, $"In {home.Id} nothing is offered in front of: {string.Join(", ", silent)}");
            Assert.That(used, Is.GreaterThanOrEqualTo(room.least), $"Hardly anything in {home.Id} can be used.");
        }

        /// <summary>Somebody was in their room while they were out. They know, and speak of it the next time one meets them.</summary>
        [UnityTest]
        public IEnumerator WhoeverWasCalledOnWhileOutSpeaksOfIt()
        {
            Clock.Hour = 10.5f;
            Clock.Paused = true;
            yield return Seconds(1f);
            string Told(string model, Fact about) // everything they have to say today
            {
                Villager who = All<Villager>().Single(v => v.name.Contains(model));
                object speech = Inside.Get(who, "Speech");
                for (int n = 0; n < 12; n++) Inside.Do(speech, "Next");
                var book = (VillagerBook)Inside.Get(speech, "book");
                int line = Array.FindIndex(book.Lines, l => l.Needs == about);
                Assert.That(line, Is.GreaterThanOrEqualTo(0), $"{book.Name} has no line for {about}.");
                return (((Said)Inside.Get(speech, "said")).Today >> line & 1) != 0 ? book.Lines[line].Text : null;
            }
            (string home, string model)[] hosts = { ("home_wren", "elder"), ("home_pip", "kid"), ("home_bram", "miller"), ("home_juno", "musician"), ("home_ines", "painter") };
            Assert.IsNull(Told("elder", Fact.Visited), "Wren speaks of a guest who was never there.");
            foreach ((string home, string model) in hosts)
            {
                yield return Enter(Home.Named(home));
                yield return Seconds(0.6f);
                yield return Put(Land(Island.Place("plaza").x, Island.Place("plaza").z), 0f, 0.4f);
                if (model != "elder") { Assert.IsNotNull(Told(model, Fact.Visited), $"The owner of {home} does not notice that somebody was there."); continue; }
                Clock.Day++; // Wren has said everything for today, and tomorrow the visit is an old story
                Assert.IsNull(Told(model, Fact.Visited), "Wren speaks of yesterday's guest.");
                Clock.Day--;
            }
        }

        /// <summary>No way leads out of a closed room, so the red arrow found none. It looked for one again in every picture, with hundreds of questions to the
        /// physics each time, for as long as somebody was in there.</summary>
        [UnityTest]
        public IEnumerator InAClosedRoomTheArrowDoesNotSearchInEveryPicture()
        {
            int shut = 0;
            foreach (Home home in Homes())
            {
                yield return Enter(home);
                yield return Seconds(1.5f);
                var searches = new HashSet<float>();
                bool none = false;
                for (int i = 0; i < 30; i++)
                {
                    Inside.Call("LostNeedle", "Toward", 0, Me.Position);
                    searches.Add((float)Inside.Get("LostNeedle", "s_RoundUntil"));
                    none |= (bool)Inside.Get("LostNeedle", "s_NoWay");
                    yield return null;
                }
Debug.Log($"HomeTests: in {home.Id} the arrow has looked for a way {searches.Count} times in 30 pictures, {(none ? "and found none" : "and found one inside of the room")}");
                Assert.That(searches.Count, Is.LessThan(9), $"In {home.Id} the arrow has looked for a way {searches.Count} times in 30 pictures, that is one second. It should do so now and then.");
                Assert.That(searches.Max(), Is.GreaterThan(Time.time - 0.2f), $"In {home.Id} the arrow has not looked for a way at all, so this measures nothing.");
                if (none) shut++;
            }
            Assert.That(shut, Is.GreaterThan(0), "In every room the arrow has found a way, so this measures nothing.");
        }

        /// <summary>At the ladles the view turned to a side where it had no room, and for a second or two the lens was inside of the explorer. At the barometer
        /// it did so for whoever had looked at it from far round to the side, so half of the tries begin like that.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverUsesSomethingInARoomStaysInSight([ValueSource(nameof(s_Rooms))] (string id, int least) room)
        {
            Home home = Home.Named("home_" + room.id);
            yield return Enter(home);
            List<Vector3> floor = Floor(home);
            var bad = new List<string>();
            var tried = new HashSet<string>();
            var never = new HashSet<string>();
            int aside = 0;
            foreach (Interactable it in Things(home))
            {
                if (it == null || !it.Available || it is MarbleRun) continue; // one rides along with the marble
                string thing = it.name;
                never.Add(thing);
                Vector3 focus = it.Focus;
                List<Vector3> from = floor.Where(p => Flat(p, focus) > 0.3f && Flat(p, focus) < it.Range - 0.15f).OrderBy(p => Mathf.Atan2(p.x - focus.x, p.z - focus.z)).ToList();
                int ways = Mathf.Min(4, from.Count);
                for (int go = 0; go < 2 * ways && it != null && it.Available; go++)
                {
                    int k = go / 2;
                    float side = (go & 1) == 0 ? 0f : (k & 1) == 0 ? 65f : -65f;
                    Vector3 at = from[(int)((k + 0.5f) * from.Count / ways)];
                    yield return Put(at, Toward(at, focus) + side, 0.5f);
                    if (side != 0f)
                    {
                        Me.Teleport(at, Toward(at, focus)); // turns the explorer and leaves the view alone
                        yield return Seconds(0.2f);
                        if (Vector3.Distance(Camera.main.transform.position, Me.Head.position) < 0.9f) continue; // it was tight before
                    }
                    if (Interactor.Target != it) continue;
                    tried.Add(thing);
                    never.Remove(thing);
                    if (side != 0f) aside++;
                    float inside = 0f;
                    string wrong = null;
                    GameInput.FakeInteract = true;
                    for (float t = 0f; t < 2.2f; t += Time.deltaTime)
                    {
                        yield return null;
                        if (t > 0.08f) GameInput.FakeInteract = false;
                        wrong ??= LensCheck.Wrong();
                        if (t > 0.3f && Vector3.Distance(Camera.main.transform.position, Me.Head.position) < 0.6f) inside += Time.deltaTime; // set down with the back to a wall, the view needs a moment
                    }
                    GameInput.FakeInteract = false;
                    float most = side != 0f ? 1f : 0.25f; // from the side of a narrow corner the view needs a moment
                    if (wrong != null || inside > most) bad.Add($"'{thing}', used from {home.transform.InverseTransformPoint(at) - home.Floor:F2}, seen {side:F0} degrees from the side: {(wrong != null ? "the lens is " + wrong + " " : "")}{(inside > most ? $"{inside:F1} s inside of the explorer" : "")}");
                    if (HandItem.Current != null) HandItem.Current.Drop();
                    for (int n = 0; n < 4 && Me.State == MoveState.Attached; n++) { yield return Leap(); yield return Seconds(1f); }
                }
            }
            TestContext.WriteLine($"{home.Id}: tried {string.Join(", ", tried)}; {aside} times from the side; never offered: {string.Join(", ", never)}");
            Assert.That(tried.Count, Is.GreaterThanOrEqualTo(room.id == "pip" ? room.least - 1 : room.least), $"Hardly anything in {home.Id} was tried, never: {string.Join(", ", never)}."); // without the marble run
            Assert.That(bad, Is.Empty, $"In {home.Id} the view goes wrong:\n{string.Join("\n", bad)}");
        }

        /// <summary>Walls and heavy furniture of a room are one model. When the oven stood between the lens and the explorer, the wall vanished with it.</summary>
        [UnityTest]
        public IEnumerator TheWallsOfARoomAreAlwaysThere([ValueSource(nameof(s_Rooms))] (string id, int least) room)
        {
            Home home = Home.Named("home_" + room.id);
            yield return Enter(home);
            Veil veil = All<Veil>().Single();
            MeshRenderer walls = home.GetComponent<MeshRenderer>();
            var hiding = typeof(Veil).GetMethod("Hiding", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(hiding, "Veil finds out in another way now what hides the explorer. The test has to follow.");
            List<Vector3> floor = Floor(home);
            foreach (Vector3 at in floor.Where((p, i) => i % Mathf.Max(1, floor.Count / 8) == 0))
            {
                yield return Put(at, 0f, 0.2f);
                for (int turn = 0; turn < 360; turn += 30) // whatever stands in between, seen from here
                    foreach (float far in new[] { 0.5f, 1.2f, 2f })
                    {
                        Vector3 eye = Me.Position + Compass(turn) * far + Vector3.up * 1.4f;
                        if (home.Holds(eye)) hiding.Invoke(veil, new object[] { eye });
                    }
                for (int n = 0; n < 3; n++)
                {
                    yield return null;
                    Assert.IsFalse(walls.sharedMaterials.Any(m => m.IsKeywordEnabled("_UNVEIL")), $"The walls of {home.Id} are thinned out. {Where()}");
                }
            }
            Assert.That(home.GetComponentsInChildren<Collider>().Where(c => c.name.StartsWith("col_")).All(c => !Veil.Passes(c)), $"The lens may pass through the walls of {home.Id}.");
        }

        [UnityTest]
        public IEnumerator ANightInTheOwnBedBringsTheMorning()
        {
            Home home = Home.Named("home_yours");
            Clock.Hour = 21.5f;
            yield return Enter(home);
            var bed = All<OwnBed>().Single();
            Vector3 beside = Floor(home).OrderBy(p => Flat(p, bed.Focus)).First();
            yield return Put(beside, Toward(beside, bed.Focus), 0.5f);
            yield return Until(() => Interactor.Target == bed, 3f, "the bed to be offered");
            yield return Press();
            yield return Until(() => Me.State == MoveState.Attached, 2f, "the player to lie down");
            yield return Seconds(1.5f);
            Assert.That(Clock.Hour, Is.EqualTo(21.5f).Within(0.3f), "The night is over before anybody has slept.");
            string Hint() => (string)Inside.Get(Inside.Get(Hud.Screen, "hint"), "shown");
            // The first visit reserves the hint line for about six UI seconds including the welcome caption's fade.
            object film = Inside.Get(Hud.Screen, "film");
            yield return Until(() => !(bool)Inside.Get(film, "Speaks"), 8f, "the welcome caption to clear the hint line");
            yield return Until(() => Hint() == "[Jump] get up", 3f, "the line that says how to get up");
            yield return Press();
            yield return Until(() => Hint() != "[Jump] get up", 2f, "the line to go: their eyes are falling shut, and it still offers a jump"); // it goes by the interface's own clock
            yield return Until(() => Clock.Hour < 12f, 8f, "the morning");
            Assert.That(Clock.Hour, Is.EqualTo(6.9f).Within(0.3f), "One wakes up at an odd hour.");
            Assert.That(Clock.Day, Is.EqualTo(2), "The day after a night should be another day.");
            yield return Seconds(2f);
            yield return Leap();
            yield return Until(() => Me.State == MoveState.Ground, 3f, "the player to get up");
            Assert.That(Hint(), Is.Not.EqualTo("[Jump] get up"), "They stand beside the bed and still read how to get up.");
            Assert.That(Home.Now, Is.EqualTo(home), $"Getting up leads through the wall. {Where()}");
            yield return Free("a night in bed", 0.5f);
        }

        /// <summary>After five seconds in bed the line said "[Interact] stop", and that button sleeps until morning.</summary>
        [UnityTest]
        public IEnumerator TheBedHasItsOwnWords()
        {
            Home home = Home.Named("home_yours");
            Clock.Hour = 21.5f;
            yield return Enter(home);
            var bed = All<OwnBed>().Single();
            Vector3 beside = Floor(home).OrderBy(p => Flat(p, bed.Focus)).First();
            yield return Put(beside, Toward(beside, bed.Focus), 0.5f);
            yield return Until(() => Interactor.Target == bed, 3f, "the bed to be offered");
            yield return Press();
            yield return Until(() => Me.State == MoveState.Attached, 2f, "the player to lie down");
            IEnumerator Listen(Func<float, bool> on)
            {
                for (float t = 0f, real = Now; on(Mathf.Min(t, Now - real)); t += Time.deltaTime)
                {
                    string line = (string)Inside.Get(Inside.Get(Hud.Screen, "hint"), "shown") ?? "";
                    Assert.IsFalse(line.Contains("stop"), $"In bed the line says \"{line}\".");
                    yield return null;
                }
            }
            // As long as they lie awake the bed has a line of its own. The lesson about sitting came once they had pressed again, to sleep.
            yield return Listen(t => t < 2f);
            yield return Press();
            yield return Listen(t => t < 9f || Clock.Hour > 21f && t < 40f);
        }

        [UnityTest]
        public IEnumerator InTheEveningTheNeighboursAreAtHomeAndTalk()
        {
            Clock.Hour = 21f;
            Clock.Paused = true;
            yield return Seconds(1f);
            int met = 0;
            foreach (Home home in Homes())
            {
                if (home.Id == "home_yours" || home.Id == "home_ines") continue; // nobody lives there in summer
                yield return Enter(home);
                yield return Seconds(0.5f);
                Villager who = All<Villager>().FirstOrDefault(v => home.Holds(v.transform.position, 0.5f));
                Assert.IsNotNull(who, $"Nobody is at home in {home.Id} at nine in the evening.");
                bool offered = false;
                yield return Face(Floor(home), who, so => offered = so);
                Assert.That(offered, $"One cannot talk to {who.name} at home. {Where()} Offered is {(Interactor.Target != null ? Interactor.Target.name : "nothing")}.");
                if (!VillagerSystem.Talking) yield return Press();
                yield return Until(() => VillagerSystem.Talking, 4f, $"{who.name} to say something");
                met++;
            }
            Assert.That(met, Is.EqualTo(4));
            // In the morning they are out again, and their rooms are empty.
            Clock.Hour = 10f;
            yield return Put(Land(Island.Place("plaza").x, Island.Place("plaza").z), 0f, 6f);
            foreach (Home home in Homes())
                Assert.IsFalse(All<Villager>().Any(v => home.Holds(v.transform.position, 0.2f)), $"Somebody sits in {home.Id} by day.");
        }

        [UnityTest]
        public IEnumerator OwnPhotographsHangOnTheWall()
        {
            Home home = Home.Named("home_yours");
            yield return Enter(home);
            PhotoFrame first = All<PhotoFrame>().OrderBy(f => f.name).First();
            Assert.That(All<PhotoFrame>().Length, Is.GreaterThanOrEqualTo(4), "The frames are missing.");
            Assert.That(first.Prompt, Is.EqualTo("Look at the empty frame"), "A picture hangs there before anybody has taken one.");
            yield return Put(Land(Island.Place("plaza").x, Island.Place("plaza").z), 0f, 1f);

            var red = Enumerable.Repeat(new Color32(200, 40, 30, 255), 640 * 480).ToArray();
            object[] with = { red, 640, 480, null, null };
            Inside.Class("PhotoAlbum").GetMethod("Keep").Invoke(null, with);
            Assert.That(File.Exists((string)with[4]) || with[4] != null, "The photograph has no place on the disk.");
            yield return Enter(home);
            yield return Until(() => All<PhotoFrame>().Any(f => Inside.Get(f, "shown") is string s && s.Length > 0), 8f, "the photograph to be hung up");
            Assert.That(All<PhotoFrame>().Count(f => f.Prompt == "Straighten the picture"), Is.EqualTo(1), "One picture hangs there: it can be straightened, and the other frames are empty.");
            Assert.That(All<PhotoFrame>().Count(f => f.Prompt == "Look at the empty frame"), Is.EqualTo(All<PhotoFrame>().Length - 1), "An empty frame does not say that it is empty.");
        }

        /// <summary>A journey in which all six places are awake, and the whale with them.</summary>
        static Progress.State Awake()
        {
            Progress.State now = Progress.Now;
            foreach (Landmark l in Enum.GetValues(typeof(Landmark))) if (!now.woken.Contains((int)l)) now.woken.Add((int)l);
            now.whaleAwake = true;
            return now;
        }

        [UnityTest]
        public IEnumerator NoWingOpensUnderACeiling()
        {
            Home home = Home.Named("home_pip");
            yield return Enter(home);
            for (int i = 0; i < 4; i++)
            {
                yield return Leap();
                yield return Seconds(0.05f + 0.07f * i);
                GameInput.FakeJump = true;
                for (float t = 0f; t < 1.2f; t += Time.deltaTime)
                {
                    yield return null;
                    if (t > 0.08f) GameInput.FakeJump = false;
                    Assert.That(Me.State, Is.Not.EqualTo(MoveState.Glide), $"The glider opens inside a house. {Where()}");
                }
                LetGo();
                yield return Until(() => Me.State == MoveState.Ground, 2f, "the player to land");
            }
            Assert.That(Home.Now, Is.EqualTo(home), $"Jumping leads out of the house. {Where()}");
        }

        [UnityTest]
        public IEnumerator TheIslandOnTheTableKeepsTheSecretToo()
        {
            Home home = Home.Named("home_yours");
            yield return Enter(home);
            yield return Seconds(0.5f);
            bool Flies() => ((Transform)Inside.Get(All<IslandRelief>().Single(), "whale")).gameObject.activeInHierarchy;
            Assert.IsFalse(Flies(), "A tiny whale flies over the table while everybody still takes the big one for a rock.");
            Progress.Load(Awake());
            yield return Enter(home);
            yield return Seconds(0.5f);
            Assert.IsTrue(Flies(), "The whale is awake, and the island on the table knows nothing of it.");
        }

        /// <summary>The island on the table is made in several pictures, so that nothing stops at the first knock. When the door opens, all of it has to be there.</summary>
        [UnityTest]
        public IEnumerator TheIslandOnTheTableIsReadyWhenTheDoorOpens()
        {
            Home home = Home.Named("home_yours");
            Vector3 door = home.Door.Focus, yard = door + home.transform.forward * 1.3f;
            yield return Put(new Vector3(yard.x, Mathf.Max(Island.Height(yard), home.transform.TransformPoint(home.Floor).y - 0.3f) + 0.1f, yard.z), Toward(yard, door), 0.6f);
            Assert.That(All<IslandRelief>().Count(), Is.Zero, "The room is there already, so this proves nothing.");
            yield return Until(() => Interactor.Target is Door, 3f, "the door to be offered");
            yield return Press();
            yield return Until(() => home.Door.Ajar > 0.05f, 6f, "the door to open");
            var island = (Transform)Inside.Get(All<IslandRelief>().Single(), "island");
            Assert.IsNotNull(island, "The door is opening, and there is no island on the table yet.");
            foreach (string part in new[] { "Land and sea", "Trees", "Village", "River" })
            {
                MeshFilter shape = island.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.name == part);
                Assert.IsTrue(shape != null && shape.sharedMesh != null && shape.sharedMesh.vertexCount > 10, $"The island on the table lacks \"{part}\".");
            }
        }

        [UnityTest]
        public IEnumerator AfterTheMainMenuTheHostStillSitsInTheChair()
        {
            Home home = Home.Named("home_wren");
            Villager Host() => All<Villager>().FirstOrDefault(v => home.Holds(v.transform.position, 0.5f));
            Clock.Hour = 21f;
            yield return Seconds(0.5f);
            yield return Enter(home);
            Assert.IsNotNull(Host(), "Nobody is at home at nine in the evening.");
            SaveSystem.Quiet = false; // the test has a folder of its own
            Inside.Call("Journey", "Rest");
            yield return Until(() => Game.Mode == GameMode.Title, 4f, "the main menu");
            yield return Seconds(2f);
            Inside.GoOn();
            yield return Seconds(1f);
            Assert.That(Home.Now, Is.EqualTo(home), $"One does not go on where one has stopped. {Where()}");
            Assert.That(Clock.Hour, Is.EqualTo(21f).Within(0.5f), "It is another hour after a visit to the main menu.");
            Assert.IsNotNull(Host(), "Whoever lives here is gone after a visit to the main menu.");
        }

        [UnityTest]
        public IEnumerator AfterANightInBedTheWhaleWearsItsScarf()
        {
            Progress.Load(Awake());
            Clock.Hour = 21f;
            yield return Seconds(0.5f);
            Assert.IsFalse(Progress.Has("scarf_worn"), "The scarf is there before the first morning.");
            SkySystem.Current.Travel(6.9f, 0f); // what the bed does
            yield return Frames(3);
            Assert.IsTrue(Progress.Has("scarf_worn"), "A morning after a night in bed does not count as a morning.");
        }

        /// <summary>The morning put the scarf on the whale, also for somebody who was on the way to fetch it: arrow, mark and errand were gone without a word.</summary>
        [UnityTest]
        public IEnumerator AMorningDoesNotEndTheErrand()
        {
            Progress.Load(Awake());
            Progress.Set((string)Inside.Get("NextPlace", "Asked"));
            Clock.Hour = 21f;
            yield return Seconds(0.5f);
            SkySystem.Current.Travel(6.9f, 0f);
            yield return Frames(3);
            Assert.IsFalse(Progress.Has("scarf_worn"), "Wren has asked for the scarf to be lifted, and overnight it is on the whale by itself.");
        }

        /// <summary>The camera has a dial for the hour. Turned back into the night and on again it brought a new morning: the whale wore its scarf before anybody had
        /// asked for it. And a fire that burned by day was one that had burned at night.</summary>
        [UnityTest]
        public IEnumerator ThePhotographersHourIsOnlyBorrowed()
        {
            Progress.Load(Awake());
            Clock.Hour = 10f;
            Campfire fire = Nearest<Campfire>(Land(0f, 88f));
            yield return Put(Land(fire.transform.position.x, fire.transform.position.z - 2f) + Vector3.up * 0.05f, 0f, 1f);
            if (!(bool)Inside.Get(fire, "burning")) { fire.Interact(Me); yield return Seconds(2f); }
            Assert.IsTrue((bool)Inside.Get(fire, "burning"), "The fire does not burn, so this proves nothing about it.");
            Assert.IsFalse(Progress.Found("campfire"), "By day a fire is nothing to write down.");
            Progress.Now.flags.Remove("scarf_worn");
            UiRoot root = All<UiRoot>().Single();
            object photo = Inside.Get(root, "photo");
            Inside.Do(root, "ToPhoto");
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Photo), "The camera does not come out.");
            Time.captureDeltaTime = 0f;
            yield return Real(0.4f);
            foreach (float hour in new[] { 4f, 22f, 10f })
            {
                Inside.Set(photo, "chosenHour", hour);
                yield return Real(2f);
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(Clock.Hour * 15f, hour * 15f)), Is.LessThan(8f), $"The dial says {hour} and it is {Clock.Hour:F1}, so this proves nothing.");
            }
            Game.Enter(GameMode.Play);
            yield return Real(0.5f);
            Assert.That(Clock.Hour, Is.EqualTo(10f).Within(0.2f), "After the photograph it is another hour than before.");
            Assert.IsFalse(Progress.Has("scarf_worn"), "Somebody tried out the light of the night for a photograph, and the whale thinks that a morning has come.");
            Assert.IsFalse(Progress.Found("campfire"), "Somebody turned the dial of the camera to the night, and the journal says that they sat at a fire under the stars.");
        }

        /// <summary>By day somebody turned the dial of the camera to the night. The journal wrote down fireflies, and stars for whoever lay in the grass.</summary>
        [UnityTest]
        public IEnumerator TheNightOnTheDialWritesNoPage()
        {
            Progress.Load(Awake());
            Clock.Hour = 12f;
            WeatherDirector.Current.Clear(600f, 0f);
            UiRoot root = All<UiRoot>().Single();
            object photo = Inside.Get(root, "photo");
            IEnumerator Night()
            {
                Inside.Do(root, "ToPhoto");
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Photo), "The camera does not come out.");
                Time.captureDeltaTime = 0f;
                object world = Inside.Get(photo, "world");
                world.GetType().GetMethod("Show").Invoke(world, new object[] { 0 }); // slow, but it goes on
                yield return Real(0.4f);
                Inside.Set(photo, "chosenHour", 23f);
                yield return Real(2f);
                Assert.IsTrue(Clock.IsNight, $"The dial says 23 and it is {Clock.Hour:F1}, so this proves nothing.");
            }
            IEnumerator Back()
            {
                Game.Enter(GameMode.Play);
                yield return Real(0.5f);
                Time.captureDeltaTime = Step;
                Assert.That(Clock.Hour, Is.EqualTo(12f).Within(0.3f), "After the photograph it is another hour than before.");
            }

            GiantTree tree = All<GiantTree>().Single();
            yield return Put(new Vector3(-213.15f, 28.8f, 39.47f), 286f, 1f);
            yield return Night();
            object flies = Inside.Get(tree, "flies");
            flies.GetType().GetProperty("Amount").SetValue(flies, 1f); // in slow time they would need a while
            yield return Real(1f);
            Assert.IsFalse(Progress.Found("fireflies"), "Somebody tried out the light of the night for a photograph, and the journal says that they saw fireflies.");
            yield return Back();

            LieSpot grass = Nearest<LieSpot>(Land(1.4f, 92f));
            yield return Put(Land(grass.transform.position.x, grass.transform.position.z - 1.2f) + Vector3.up * 0.05f, 0f, 1f);
            grass.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 3f, "the player to lie down");
            yield return Seconds(2f);
            yield return Night();
            Inside.Set(grass, "stars", 3.45f);
            yield return Real(2f);
            Assert.IsFalse(Progress.Found("stargazing"), "Somebody tried out the light of the night for a photograph, and the journal says that they lay below the stars.");
            yield return Back();

            Clock.Hour = 23f; // and now it really is night
            WeatherDirector.Current.Clear(600f, 0f);
            yield return Until(() => Progress.Found("stargazing"), 12f, "the journal to know that somebody lies below the stars");
        }

        /// <summary>Wren's empty cup was in the pack, an apple went into it as well, and there is room for one thing. The cup was gone until the game was closed, and with it
        /// all the tea.</summary>
        [UnityTest]
        public IEnumerator AnAppleDoesNotPushTheCupOutOfTheWorld()
        {
            Home home = Home.Named("home_wren");
            yield return Enter(home);
            HandItem cup = Things(home).OfType<HandItem>().First(i => i.name == "Cup");
            cup.Take(Me);
            HandItem.PutAway();
            Assert.IsFalse(cup.gameObject.activeSelf, "The empty cup does not go into the pack, so this proves nothing.");
            Food.Make(Food.Kind.Apple, Me.Position + Vector3.up).Take(Me);
            HandItem.PutAway();
            Assert.IsTrue(cup.gameObject.activeSelf, "An apple went into the pack, and Wren's cup is nowhere any more.");
            yield return Until(() => (bool)Inside.Get(cup, "Tidy"), 30f, "the cup to stand on its table again");
        }

        /// <summary>Somebody took out the camera while their eyes were falling shut. The night passed behind it, the journal counted it, and with the camera went the morning.</summary>
        [UnityTest]
        public IEnumerator NobodySleepsBehindTheCamera()
        {
            Home home = Home.Named("home_yours");
            Clock.Hour = 21.5f;
            yield return Enter(home);
            var bed = All<OwnBed>().Single();
            bed.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 2f, "the player to lie down");
            yield return Seconds(1.5f);
            yield return Press();
            yield return Seconds(0.3f);
            UiRoot root = All<UiRoot>().Single();
            object photo = Inside.Get(root, "photo");
            Inside.Do(root, "ToPhoto");
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Photo), "The camera does not come out.");
            Time.captureDeltaTime = 0f;
            object world = Inside.Get(photo, "world");
            world.GetType().GetMethod("Show").Invoke(world, new object[] { 0 });
            Inside.Set(bed, "asleep", 1.55f); // in slow time the eyes would take ten seconds
            yield return Real(3.5f);
            Assert.IsFalse(Progress.Has("slept"), "A night has passed behind the camera.");
            Assert.That(Clock.Day, Is.EqualTo(1), "The journal has counted a night behind the camera.");
            Assert.IsFalse((bool)Inside.Get(Hud.Screen, "Dark"), "Behind the camera it has become dark.");
            Game.Enter(GameMode.Play);
            yield return Real(0.5f);
            Time.captureDeltaTime = Step;
            yield return Until(() => Clock.Hour < 12f, 8f, "the morning after the camera was put away");
            Assert.That(Clock.Day, Is.EqualTo(2), "The day after a night should be another day.");
        }

        [UnityTest]
        public IEnumerator AChosenPhotographStaysOnTheWall()
        {
            Home home = Home.Named("home_yours");
            Vector3 plaza = Land(Island.Place("plaza").x, Island.Place("plaza").z);
            string Take(byte red) => (string)Inside.Class("PhotoAlbum").GetMethod("Keep").Invoke(null, new object[] { Enumerable.Repeat(new Color32(red, 90, 60, 255), 320 * 240).ToArray(), 320, 240, null, null });
            PhotoFrame First() => All<PhotoFrame>().OrderBy(f => f.name).First();
            bool Hangs(PhotoFrame f, string file) => (string)Inside.Get(f, "shown") == file && Inside.Get(f, "hung") is Texture2D t && t != null && Inside.Get(f, "picture") is Renderer r && r.enabled;

            string old = Take(200), young = Take(40);
            yield return Enter(home);
            yield return Until(() => Hangs(First(), young), 8f, "the newest photograph to be hung up");
            First().Interact(Me);
            yield return Until(() => Hangs(First(), old), 8f, "the other photograph after somebody has asked for it");

            // While nobody is at home the album takes its prints back.
            yield return Put(plaza, 0f, 1f);
            Inside.Call("PhotoAlbum", "LetGo", old);
            yield return Enter(home);
            yield return Until(() => Hangs(First(), old), 8f, "the chosen photograph to come back");

            // Another sixty photographs do not push it off the wall.
            List<string> Album() => (List<string>)Inside.Get(Inside.Get("SaveSystem", "Extra"), "album");
            for (int i = 0; i < 61; i++) Album().Add("another " + i);
            Take(120);
            Assert.That(Album(), Does.Contain(old), "The album has forgotten the photograph that hangs on the wall.");

            // A new journey begins with empty frames, and they can be filled again.
            yield return Put(plaza, 0f, 1f);
            SaveSystem.DeleteToBackup();
            Progress.Clear();
            yield return Seconds(0.3f);
            string first = Take(250);
            yield return Enter(home);
            yield return Until(() => Hangs(First(), first), 8f, "the first photograph of a new journey to be seen");
        }

        [UnityTest]
        public IEnumerator TheScarfFromWrensRoomFitsTheWhale()
        {
            SkyWhale whale = SkyWhale.Current;
            // The height of its back across the neck, in its own axes.
            float[] Neck() => Enumerable.Range(-4, 9).Select(i => Physics.Raycast(whale.Body.TransformPoint(new Vector3(i * 3f, 12f, 17.9f)), -whale.Body.up, out RaycastHit hit, 30f)
                ? whale.Body.InverseTransformPoint(hit.point).y : -99f).ToArray();
            bool Knitted() => Resources.FindObjectsOfTypeAll<Mesh>().Any(m => m.name == "Scarf of the whale");

            Progress.State now = Awake();
            Progress.Load(now);
            yield return Seconds(1f);
            Assert.IsNull(whale.Scarf, "The whale wears a scarf that nobody has tried on.");
            float[] bare = Neck();

            yield return Enter(Home.Named("home_wren"));
            All<GiantScarf>().Single().Interact(Me);
            yield return Until(() => Progress.Has("scarf_worn"), 4f, "somebody to lift the scarf in Wren's room");
            yield return Until(() => whale.Scarf != null, 3f, "the whale to put it on while the player is indoors");
            yield return Seconds(0.5f);
            float[] warm = Neck();
            for (int i = 0; i < bare.Length; i++) Assert.That(warm[i] - bare[i], Is.InRange(0.1f, 1.5f), $"The scarf does not lie on the back of the whale {(i - 4) * 3} m beside its middle.");

            Me.Teleport(whale.Body.TransformPoint(new Vector3(0f, warm[4] + 0.1f, 17.9f)), whale.Body.eulerAngles.y);
            yield return Seconds(1.5f);
            Vector3 on = whale.Body.InverseTransformPoint(Me.Position);
            Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"One cannot stand on the scarf. {Where()}");
            Assert.That(on.y, Is.EqualTo(warm[4]).Within(0.35f), $"The player sinks into the scarf: {on}.");

            Progress.Clear();
            yield return Seconds(0.3f);
            Assert.IsNull(whale.Scarf, "The whale still wears the scarf in a new journey.");
            Assert.IsFalse(Knitted(), "The scarf of the last journey is left over in the memory.");

            now.flags.Add("scarf_worn");
            Progress.Load(now);
            Assert.IsNotNull(whale.Scarf, "A saved journey in which the whale wears its scarf goes on without it.");
            yield return Seconds(0.5f);
        }

#if UNITY_EDITOR
        /// <summary>Whoever is in a room doesn't see the frames on the outside of its windows. SwPropGone in SwProp.shader picks them out corner by corner: a face of which it takes
        /// only some was stretched across the picture, a dark triangle from the upper right.</summary>
        [UnityTest]
        public IEnumerator NoWindowFrameIsPulledAcrossTheRoom([Values("wren", "pip", "bram", "yours", "juno", "ines")] string id)
        {
            Home home = Home.Named("home_" + id);
            yield return Enter(home);
            Vector4 room = Shader.GetGlobalVector("_SwRoom"), half = Shader.GetGlobalVector("_SwRoomHalf");
            Matrix4x4 to = Shader.GetGlobalMatrix("_SwRoomTo");
            Assert.That(room.x, Is.GreaterThan(0.5f), "The room is not open.");
            var rule = System.Text.RegularExpressions.Regex.Match(File.ReadAllText("Assets/Art/Shaders/SwProp.shader"), @"gap < -([\d.]+) && gap > -([\d.]+)(?: && p\.y < _SwRoomHalf\.y \* 2\.0 \+ ([\d.]+))?");
            Assert.IsTrue(rule.Success, "The rule reads differently now.");
            float Limit(int n) => rule.Groups[n].Success ? float.Parse(rule.Groups[n].Value, System.Globalization.CultureInfo.InvariantCulture) : 1000f;
            float near = Limit(1), far = Limit(2), top = half.y * 2f + Limit(3);
            int gone = 0, torn = 0;
            var where = new HashSet<string>();
            foreach (MeshRenderer r in All<MeshRenderer>())
            {
                if (r.bounds.SqrDistance(home.transform.position) > 36f || !r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) continue;
                Mesh mesh = f.sharedMesh;
                Material[] looks = r.sharedMaterials;
                using var all = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
                Mesh.MeshData data = all[0];
                if (!data.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) continue;
                using var points = new Unity.Collections.NativeArray<Vector3>(data.vertexCount, Unity.Collections.Allocator.Temp);
                using var colours = new Unity.Collections.NativeArray<Color32>(data.vertexCount, Unity.Collections.Allocator.Temp);
                data.GetVertices(points);
                data.GetColors(colours);
                Matrix4x4 m = to * r.localToWorldMatrix;
                bool Taken(int i)
                {
                    if (colours[i].a < 0.9f * 255f) return false;
                    Vector3 p = m.MultiplyPoint3x4(points[i]);
                    float gap = room.z > 0.5f ? half.x - new Vector2(p.x, p.z).magnitude : Mathf.Min(half.x - Mathf.Abs(p.x), half.z - Mathf.Abs(p.z));
                    return gap < -near && gap > -far && p.y < top;
                }
                for (int part = 0; part < Mathf.Min(data.subMeshCount, looks.Length); part++)
                {
                    if (looks[part] == null || looks[part].shader.name != "Stillwind/Prop" || looks[part].GetFloat("_SwaySize") > 0.0001f) continue;
                    for (int level = 0; level < Mathf.Max(1, mesh.lodCount); level++)
                    {
                        int count = mesh.lodCount > 1 ? (int)mesh.GetLod(part, level).indexCount : data.GetSubMesh(part).indexCount;
                        using var index = new Unity.Collections.NativeArray<int>(count, Unity.Collections.Allocator.Temp);
                        if (mesh.lodCount > 1) data.GetIndices(index, part, level); else data.GetIndices(index, part);
                        for (int i = 0; i + 2 < count; i += 3)
                        {
                            int taken = (Taken(index[i]) ? 1 : 0) + (Taken(index[i + 1]) ? 1 : 0) + (Taken(index[i + 2]) ? 1 : 0);
                            if (taken == 3) gone++;
                            else if (taken > 0) { torn++; where.Add($"{r.name}, {looks[part].name}, shape {level}"); }
                        }
                    }
                }
            }
            Debug.Log($"HomeTests: {id}, {gone} faces of window frames are left out, {torn} are torn. {string.Join("; ", where)}");
            Assert.That(torn, Is.Zero, $"{torn} faces are pulled across the picture: {string.Join("; ", where.Take(6))}");
            Assert.That(gone, Is.GreaterThan(20), "The outer frames of the windows are drawn again.");
        }
#endif
    }
}
