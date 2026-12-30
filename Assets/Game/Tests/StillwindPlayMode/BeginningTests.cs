using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Where a journey begins and where it goes on.</summary>
    public sealed class BeginningTests : PlayTest
    {
        /// <summary>On their feet, on something solid, above the water.</summary>
        static void StandsOnBoards(string when)
        {
            Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"{when} the player does not stand. {Where()}");
            Assert.That(WaterSurface.Depth(Me.Position), Is.LessThan(0f), $"{when} the feet are under water. {Where()}");
            Assert.IsTrue(Boards(Me.Position, out float y), $"{when} there is nothing solid under the feet: is 'arrival' still over the pier? {Where()}");
            Assert.That(Me.Position.y, Is.EqualTo(y).Within(0.12f), $"{when} the feet are not on the boards at {y:F2}. {Where()}");
        }

        [UnityTest]
        public IEnumerator ANewJourneyBeginsOnThePierAboveTheWater()
        {
            Inside.NewJourney(0);
            StandsOnBoards("As soon as the journey has begun");
            yield return Seconds(2f);
            StandsOnBoards("Two seconds after the beginning");
            Vector3 pier = Island.Place("arrival");
            Assert.That(Flat(Me.Position, pier), Is.LessThan(1.5f), $"The journey began at 'arrival' {pier:F1}, but the player has moved away. {Where()}");
        }

        [UnityTest]
        public IEnumerator TheArrivalFilmEndsWithThePlayerFreeOnThePier()
        {
            Inside.NewJourney(1);
            yield return Until(() => Game.Mode == GameMode.Film, 3f, "the arrival film to begin");
            yield return Until(() => Game.Playing, 30f, "the arrival film to end");
            StandsOnBoards("After the arrival film");
            Assert.That(Progress.Now.character, Is.EqualTo(1), "The journey was begun with the second explorer, and somebody else went ashore.");
            // toward the village
            Vector3 from = Me.Position;
            yield return Go(Vector3.forward, 2f);
            Assert.That(Me.Position.z - from.z, Is.GreaterThan(5f), $"Two seconds of running north on the pier should lead at least 5 m on. {Where()}");
            StandsOnBoards("After a run along the pier");
        }

        [UnityTest]
        public IEnumerator TheExplorersOnTheChoiceScreenStandOnTheDeck()
        {
            Vector3 pier = Island.Place("arrival");
            // the arrival itself, the middle of the stage 3.4 m further on, and the two who stand there
            foreach (Vector3 at in new[] { pier, new Vector3(pier.x, 0f, pier.z + 3.4f), new Vector3(pier.x - 0.82f, 0f, pier.z + 3.4f), new Vector3(pier.x + 0.82f, 0f, pier.z + 3.4f) })
            {
                Vector3 deck = Inside.OnDeck(at);
                Assert.IsTrue(Boards(deck, out float boards), $"Journey.OnDeck finds nothing solid at ({at.x:F2}, {at.z:F2}) and answers {deck.y:F2}. Move 'arrival' over the pier in tools/world/layout.py.");
                Assert.That(deck.y, Is.EqualTo(boards).Within(0.05f), $"Journey.OnDeck answers {deck.y:F2} at ({at.x:F2}, {at.z:F2}), but the boards are at {boards:F2}.");
                Assert.That(deck.y, Is.EqualTo(1.4f).Within(0.2f), $"The pier lies at about 1.4 m, and Journey.OnDeck answers {deck.y:F2} at ({at.x:F2}, {at.z:F2}).");
                Assert.That(WaterSurface.Depth(deck), Is.LessThan(-0.2f), $"The sea washes over the deck at ({at.x:F2}, {at.z:F2}).");
                Assert.IsTrue(Inside.Fits(deck), $"Somebody standing at {deck:F2} would be inside something.");
            }
            yield break;
        }

        // ---- saves that say something odd
        static readonly string[] s_Odd = { "in the sea", "40 m in the air", "inside a house", "under the ground", "inside the mountain", "no number at all", "far outside the map" };

        static Vector3 Odd(string what)
        {
            switch (what)
            {
                case "in the sea": return new Vector3(6f, -3f, -310f);
                case "40 m in the air": return Land(75f, 9f) + Vector3.up * 40f;
                case "inside a house":
                    foreach (Door d in All<Door>()) if (d.Prompt == "Knock") return d.transform.position + Vector3.up * 0.5f;
                    Assert.Fail("No house with a door to knock on was found.");
                    return default;
                case "under the ground": return Land(75f, 9f) - Vector3.up * 8f;
                case "inside the mountain": return Land(26f, 214f) - Vector3.up * 60f;
                case "far outside the map": return new Vector3(5000f, 1f, -5000f);
                default: return Vector3.zero;
            }
        }

        [UnityTest]
        public IEnumerator ASaveWithAnOddPlaceStillEndsSomewhereSafe([ValueSource(nameof(s_Odd))] string place)
        {
            var s = new Progress.State { position = Odd(place), yaw = 30f, hasPosition = true };
            s.found.Add("village");
            string text = Paper(s, 2);
            if (place == "no number at all") text = Regex.Replace(text, "\"position\":\\{[^}]*\\}", "\"position\":{\"x\":NaN,\"y\":NaN,\"z\":NaN}");
            File.WriteAllText(Path.Combine(Folder, "stillwind-save.json"), text);

            if (SaveSystem.Load()) Inside.GoOn();
            else
            {
                // refusing the whole file is an answer too, as long as nothing is lost
                Assert.IsFalse(SaveSystem.Exists, "A save that cannot be loaded has to be put aside, or the title offers it again.");
                Assert.That(Directory.GetFiles(Folder, "stillwind-save.*-*.json"), Has.Length.EqualTo(1), "The save that could not be loaded is gone instead of put aside.");
                Inside.NewJourney(0);
            }
            yield return Safe(5f, $"going on from a save with a place {place}");
            if (Me.State == MoveState.Ground && place != "inside a house") yield return Free($"going on from a save with a place {place}", 1.5f);
        }

        /// <summary>A save file as the game writes it.</summary>
        internal static string Paper(Progress.State s, int day) => "{\"version\":1,\"day\":" + day + ",\"progress\":" + JsonUtility.ToJson(s) + "}";

        /// <summary>The arrow's sentence lay over the lesson, and after nine seconds the lesson counted as read. Nobody ever saw it.</summary>
        [UnityTest]
        public IEnumerator ALessonUnderAnotherMessageComesAfterIt()
        {
            yield return Load(false);
            var late = new Progress.State { hour = 22f, playSeconds = 4000f, woken = new List<int> { 0, 1, 2, 3, 4 } };
            foreach (string f in new[] { "move", "look", "sprint", "jump", "glide", "journal", "photo", "off", "soft", "throw", "rise", "shut" }) late.flags.Add("hint_" + f);
            Progress.Load(late);
            Clock.Paused = true;
            Clock.Hour = 22f;
            yield return Put(Land(60f, 140f), 330f);
            object line = Inside.Get(Hud.Screen, "hint"), lessons = Inside.Get(Hud.Screen, "hints");
            string Shown() => (string)Inside.Get(line, "shown") ?? "";
            yield return Until(() => (int)Inside.Get(lessons, "now") >= 0, 30f, "the lesson about the dark mountain to begin");
            Hud.Screen.Hint("Something else first.", 11f);
            yield return Until(() => Shown().StartsWith("Something"), 5f, "the other message");
            yield return Until(() => Shown().StartsWith("It is dark"), 40f, "the lesson after the message");
            float since = Now, read = 0f; // the interface has its own clock
            for (; read < 12f && Shown().StartsWith("It is dark"); read = Now - since) yield return null;
            Assert.That(read, Is.GreaterThan(5f), "The lesson leaves before anybody has read it.");
        }

        /// <summary>Somebody late in the story, who has learnt everything except this.</summary>
        IEnumerator Late(string except, params int[] woken)
        {
            yield return Load(false);
            var late = new Progress.State { hour = 11f, playSeconds = 4000f, woken = new List<int>(woken) };
            foreach (string f in new[] { "move", "look", "sprint", "jump", "glide", "journal", "photo", "off", "soft", "throw", "rise", "dark", "steep", "shut" }) if (f != except) late.flags.Add("hint_" + f);
            Progress.Load(late);
            Clock.Paused = true;
        }

        /// <summary>"Too steep to climb" came back after another message, when the explorer had long been on level ground again.</summary>
        [UnityTest]
        public IEnumerator ALessonThatNoLongerFitsDoesNotComeBack()
        {
            yield return Late("steep", 0, 1, 2);
            yield return Put(Land(303.4f, 161.4f) + Vector3.up * 0.05f, -119f, 1f); // before a slope of more than 55 degrees
            object line = Inside.Get(Hud.Screen, "hint");
            string Shown() => (string)Inside.Get(line, "shown") ?? "";
            IEnumerator Run(Func<bool> until, float most, string what)
            {
                float end = Now + most;
                while (!until())
                {
                    Push(Compass(-119f));
                    Assert.That(Now, Is.LessThan(end), $"Waited for {what}. {Where()}");
                    yield return null;
                }
            }
            yield return Run(() => Shown().StartsWith("Too steep"), 25f, "the lesson about steep slopes");
            float read = Now + 1.6f;
            yield return Run(() => Now > read, 5f, "somebody to begin to read it");
            Hud.Screen.Hint("Something else first.", 3f);
            yield return Run(() => Shown().StartsWith("Something"), 5f, "the other message");
            LetGo();
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
            for (float t = Now + 6f; Now < t;) { yield return null; Assert.IsFalse(Shown().StartsWith("Too steep"), "On level ground one reads that it is too steep."); }
        }

        /// <summary>The words about the dark mountain were used up on hills far away from it.</summary>
        [UnityTest]
        public IEnumerator TheDarkMountainIsOnlyDarkOnTheMountain()
        {
            yield return Late("dark", 0, 1, 2, 3, 4);
            Clock.Hour = 22f;
            object lessons = Inside.Get(Hud.Screen, "hints");
            foreach (var (x, z, there) in new[] { (238f, 182f, false), (60f, 140f, true), (-176f, 226f, false), (5f, 80f, true) })
            {
                yield return Put(Land(x, z) + Vector3.up * 0.05f, 0f, 0.6f);
                if (there) { yield return Until(() => (bool)Inside.Get(lessons, "dark"), 8f, $"the dark at ({x}, {z})"); continue; }
                yield return Real(1f);
                Assert.IsFalse((bool)Inside.Get(lessons, "dark"), $"At ({x}, {z}) one is told about the dark mountain, and that is far away.");
            }
        }

        /// <summary>Whoever looks for the three lights read the same sentence most of the time.</summary>
        [UnityTest]
        public IEnumerator WhoeverLooksForTheLightsIsNotToldAllTheTime()
        {
            yield return Late("", 0, 1, 2);
            yield return Put(Land(-178f, 28f) + Vector3.up * 0.05f, 0f, 1f);
            object line = Inside.Get(Hud.Screen, "hint"), needle = Inside.Get(Hud.Screen, "needle");
            var points = needle.GetType().GetMethod("Tick");
            var says = line.GetType().GetMethod("Tick");
            string todo = (string)Inside.Class("NextPlace").GetMethod("Todo").Invoke(null, new object[] { (int)Landmark.GiantTree });
            int told = 0, times = 0;
            bool was = false;
            for (int i = 0; i < 2400; i++) // four minutes
            {
                points.Invoke(needle, new object[] { 0.1f, false, false });
                says.Invoke(line, new object[] { 0.1f, 0f, false });
                bool now = (string)Inside.Get(line, "shown") == todo;
                if (now) told++;
                if (now && !was) times++;
                was = now;
            }
            Debug.Log($"BeginningTests: at the old tree the sentence stands there for {told / 24f:F0} % of four minutes, {times} times");
            Assert.That(times, Is.GreaterThan(1), "Nobody says what there is to do at the old tree.");
            Assert.That(told / 2400f, Is.LessThan(0.5f), "The same sentence stands there most of the time.");
        }

        /// <summary>One player looked behind four wrong doors for the whale's scarf: nobody had said which house is Wren's.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WrenSaysWhereTheScarfLies()
        {
            yield return Late("", 0, 1, 2, 3, 4, 5);
            Progress.Now.whaleAwake = true;
            Clock.Hour = 17f;
            yield return Seconds(1f);
            object needle = Inside.Get(Hud.Screen, "needle"), line = Inside.Get(Hud.Screen, "hint");
            var points = needle.GetType().GetMethod("Tick");
            bool On() => (bool)Inside.Get(needle, "on");
            void Pass(float seconds, bool? never = null)
            {
                for (float t = 0f; t < seconds && (never != null || !On()); t += 0.1f)
                {
                    points.Invoke(needle, new object[] { 0.1f, false, false });
                    if (never != null) Assert.IsFalse(On(), "An arrow points somewhere, and there is nothing left to do.");
                }
            }
            string Shown() => (string)Inside.Get(line, "shown") ?? "";
            Villager wren = All<Villager>().First(v => v.name.Contains("elder"));
            bool near = false;
            for (int k = 0; k < 12 && !near; k++)
            {
                Vector3 from = wren.transform.position + Compass(k * 30f) * 1.4f;
                from = Land(from.x, from.z);
                if (!Inside.Fits(from + Vector3.up * 0.05f)) continue;
                near = true;
                yield return Put(from + Vector3.up * 0.03f, k * 30f + 180f, 0.4f);
            }
            Assert.That(near, "There is no room beside Wren.");
            Pass(200f, true); // nobody has asked for anything yet
            for (int i = 0; i < 16 && !Progress.Has("asked_scarf"); i++) { wren.Interact(Me); yield return Seconds(1f); }
            Assert.That(Progress.Has("asked_scarf"), "Wren talks and talks and never asks for the scarf.");
            yield return Until(() => On() && (int)Inside.Get(needle, "goal") == 6, 40f, "the arrow to Wren's house");
            yield return Until(() => Shown().Contains("red letterbox"), 20f, "the words about the red letterbox");
            float Seen() => (float)Inside.Get(Inside.Get(needle, "seen"), "Now");
            yield return Until(() => Seen() > 0.4f, 10f, "the arrow to be seen");
            yield return Put(Land(8.34f, -177.22f) + Vector3.up * 0.05f, 5f, 0.5f);
            yield return Until(() => Seen() < 0.02f, 10f, "the arrow to go once one stands before the door");
            yield return Put(Land(0f, -208f) + Vector3.up * 0.05f, 0f, 0.5f);
            Progress.Set((string)Inside.Get("SkyWhaleScarf", "Worn"));
            points.Invoke(needle, new object[] { 0.1f, false, false });
            Pass(300f, true);
        }

        /// <summary>Whoever has flown on the whale might think that this was all. After a while the arrow knows better, also if Wren was never asked.</summary>
        [UnityTest]
        public IEnumerator AfterTheFlightOneThingIsLeft()
        {
            yield return Late("", 0, 1, 2, 3, 4, 5);
            Progress.Now.whaleAwake = true;
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
            object needle = Inside.Get(Hud.Screen, "needle");
            var points = needle.GetType().GetMethod("Tick");
            for (int i = 0; i < 100; i++) points.Invoke(needle, new object[] { 0.1f, false, false });
            Assert.IsFalse((bool)Inside.Get(needle, "on"), "The scarf is nobody's business before Wren or the whale have made it one.");
            Progress.Now.found.Add("sky_back");
            float t = 0f;
            for (; t < 200f && !(bool)Inside.Get(needle, "on"); t += 0.1f) points.Invoke(needle, new object[] { 0.1f, false, false });
            Assert.That((bool)Inside.Get(needle, "on"), "Nobody says that something is left.");
            Assert.That((int)Inside.Get(needle, "goal"), Is.EqualTo(6), "The arrow shows the way to something else.");
            Assert.That(t, Is.GreaterThan(30f), "Hardly back on the ground, one is sent on an errand.");
        }

        /// <summary>Whoever landed in the village after the flight read "Go in and lift the scarf" and had never heard of any scarf. And whoever had lifted it was still told to.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheFirstWordsAboutTheErrandSayWhatItIsFor()
        {
            yield return Late("", 0, 1, 2, 3, 4, 5);
            Progress.Now.whaleAwake = true;
            yield return Put(Land(0f, -208f) + Vector3.up * 0.05f, 0f, 0.5f); // on the square, about thirty metres before the door
            object needle = Inside.Get(Hud.Screen, "needle"), line = Inside.Get(Hud.Screen, "hint");
            var points = needle.GetType().GetMethod("Tick");
            // The flight comes later than the whale. Right after loading the arrow speaks in another way, and that one had always said the right thing.
            for (int i = 0; i < 100; i++) points.Invoke(needle, new object[] { 0.1f, false, false });
            Progress.Now.found.Add("sky_back");
            string Said() => (string)Inside.Get(needle, "said") ?? "";
            bool Busy() => (bool)Inside.Get(line, "Busy");
            IEnumerator More()
            {
                for (float end = Now + 40f; Busy() && Now < end;) yield return null; // the interface has its own clock, and long sentences stay longer now
                Assert.IsFalse(Busy(), $"The last words do not go: {(string)Inside.Get(line, "shown")}");
                string before = Said();
                for (int i = 0; i < 6000 && (Said() == before || !Busy()); i++) points.Invoke(needle, new object[] { 0.1f, false, false });
                Assert.That(Busy(), "Nobody says anything more.");
            }
            yield return More();
            Assert.That(Said(), Does.Contain("for the whale"), "The first words about the errand do not say what it is for.");
            yield return More();
            Assert.That(Said(), Does.Contain("lift the scarf"), "Nobody says what there is to do in Wren's house.");
            Progress.Set((string)Inside.Get("SkyWhaleScarf", "Worn"));
            points.Invoke(needle, new object[] { 0.1f, false, false });
            Assert.IsFalse(Busy(), "It is done, and one is still told to do it.");
        }

        /// <summary>Nobody had ever told anybody how to come down again.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverGlidesForLongIsToldHowToComeDown()
        {
            yield return Late("shut", 0, 1, 2, 3);
            Me.Teleport(Land(-200f, -100f) + Vector3.up * 150f, 90f);
            Cam.Rig.Snap();
            yield return Seconds(0.3f);
            IEnumerator Jump() { GameInput.FakeJump = true; yield return Seconds(0.1f); GameInput.FakeJump = false; }
            yield return Jump();
            yield return Until(() => Me.State == MoveState.Glide, 2f, "the glider to open");
            object line = Inside.Get(Hud.Screen, "hint");
            yield return Until(() => ((string)Inside.Get(line, "shown") ?? "").StartsWith("[Jump] closes"), 45f, "the lesson about closing the glider");
            Assert.That(Me.State, Is.EqualTo(MoveState.Glide));
            yield return Jump();
            yield return Seconds(0.2f);
            Assert.That(Me.State, Is.Not.EqualTo(MoveState.Glide), "The lesson says that [Jump] closes the glider, and it stays open.");
            yield return Until(() => Progress.Has("hint_shut"), 12f, "the lesson to count as learnt");
        }

        /// <summary>However its settings were saved: the interface must not wipe away the island before it draws itself.</summary>
        [UnityTest]
        public IEnumerator TheInterfaceLeavesTheIslandOnTheScreen()
        {
            var panel = Resources.Load<UnityEngine.UIElements.PanelSettings>("Stillwind/Panel");
            Assert.IsTrue(panel.targetTexture == null, "a picture tool is still at work");
            panel.clearColor = true;
            yield return Load(true);
            bool wipes = panel.clearColor;
            panel.clearColor = false;
            Assert.IsFalse(wipes);
        }

        /// <summary>A stick that trembles, a mouse somebody bumps into, a second gamepad on the table: none of them is the hand that plays. And when the battery of the
        /// right one is empty, the game waits.</summary>
        [UnityTest]
        public IEnumerator AWornGamepadDoesNotTakeOver()
        {
            yield return Late("", 0);
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
            var behind = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var inEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("The test's mouse");
            var pad = InputSystem.AddDevice<Gamepad>("The test's gamepad");
            var other = InputSystem.AddDevice<Gamepad>("Another gamepad on the table");
            IEnumerator Slide(float far) { InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(far, 0f) }); yield return Frames(2); }
            IEnumerator Stick(Gamepad of, float x, float y = 0f) { InputSystem.QueueStateEvent(of, new GamepadState { leftStick = new Vector2(x, y), rightStick = new Vector2(x, y) }); yield return Frames(2); }
            float Drift() => GameInput.MoveValue.magnitude + GameInput.LookValue.magnitude;
            float creeps = 0f; // two dead zones lie one in the other: a stick has to rest more than 0.22 beside its middle before anything of it arrives
            try
            {
                yield return Slide(30f);
                Assert.IsFalse(GameInput.Gamepad, "Somebody moves the mouse, and the game thinks of a gamepad.");
                for (int i = 0; i < 12; i++) { yield return Stick(pad, 0.23f + 0.01f * (i % 4), 0.02f * (i % 3)); creeps = Mathf.Max(creeps, Drift()); }
                Assert.IsFalse(GameInput.Gamepad, "A stick that trembles beside its middle takes over from the mouse.");
                Assert.That(creeps, Is.LessThan(0.001f), "Somebody plays with the mouse, and the worn stick of a gamepad on the table walks or looks about.");
                yield return Stick(pad, 0.7f);
                Assert.IsTrue(GameInput.Gamepad, "The game does not notice a gamepad.");
                Assert.That(GameInput.Pad, Is.SameAs(pad));
                yield return Stick(pad, 0f);
                for (int i = 0; i < 12; i++) { yield return Stick(other, 0.23f + 0.01f * (i % 4)); creeps = Mathf.Max(creeps, Drift()); }
                Assert.That(GameInput.Pad, Is.SameAs(pad), "A gamepad that lies on the table gives its names to the buttons.");
                Assert.That(creeps, Is.LessThan(0.001f), "The worn stick of a second gamepad on the table walks or looks about.");
                yield return Slide(1f);
                Assert.IsTrue(GameInput.Gamepad, "One point of a mouse that somebody has bumped into takes over from the gamepad.");
                Assert.That(GameInput.LookValue.magnitude, Is.LessThan(0.01f), "One point of the mouse counts as a stick that is pushed all the way.");
                yield return Stick(pad, 0f);
                yield return Frames(3);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Play));
                InputSystem.RemoveDevice(pad);
                yield return Frames(4);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Paused), "The battery of the gamepad is empty, and the game goes on without anybody.");
                Assert.IsFalse(GameInput.Gamepad, "The gamepad is gone, and the page still names its buttons.");
            }
            finally
            {
                InputSystem.settings.backgroundBehavior = behind;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = inEditor;
#endif
                foreach (InputDevice d in new InputDevice[] { mouse, pad, other }) if (d.added) InputSystem.RemoveDevice(d);
                Game.Enter(GameMode.Play);
            }
        }

        /// <summary>For whoever has only the right hand for the keys, or the mouse in the left. And the key that closes a menu must not use the bench behind it.</summary>
        [UnityTest]
        public IEnumerator TheOtherHandHasKeysToo()
        {
            yield return Late("", 0);
            var behind = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var inEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keys = InputSystem.AddDevice<Keyboard>("The test's keyboard");
            IEnumerator Down(params Key[] which) { InputSystem.QueueStateEvent(keys, new KeyboardState(which)); yield return Frames(2); }
            try
            {
                yield return Put(Land(261f, 3f), 0f, 1f);
                foreach (var (key, does, what) in new (Key, Func<bool>, string)[]
                {
                    (Key.E, () => GameInput.InteractHeld, "uses"), (Key.Enter, () => GameInput.InteractHeld, "uses"), (Key.NumpadEnter, () => GameInput.InteractHeld, "uses"),
                    (Key.LeftShift, () => GameInput.SprintHeld, "runs"), (Key.RightShift, () => GameInput.SprintHeld, "runs"),
                    (Key.LeftCtrl, () => GameInput.Walk.IsPressed(), "walks softly"), (Key.RightCtrl, () => GameInput.Walk.IsPressed(), "walks softly"),
                    (Key.C, () => GameInput.Walk.IsPressed(), "walks softly")
                })
                {
                    Assert.IsFalse(does(), $"Without any key somebody {what}.");
                    yield return Down(key);
                    Assert.IsTrue(does(), $"Nobody {what} with {key}.");
                    yield return Down();
                    Assert.IsFalse(does(), $"{key} has come up, and somebody still {what}.");
                }
                yield return Down(Key.R);
                yield return Down();
                Assert.IsTrue((bool)Inside.Get(Me, "WalksOn"), "Nobody walks on by themselves with R.");
                yield return Down(Key.W);
                yield return Down();
                Assert.IsFalse((bool)Inside.Get(Me, "WalksOn"), "A direction does not end the walk.");

                // together with Alt a key belongs to the computer: Enter fills the screen, R records it
                foreach (Key key in new[] { Key.Enter, Key.R, Key.Space })
                {
                    yield return Down(Key.LeftAlt);
                    yield return Down(Key.LeftAlt, key);
                    void Nothing(string when) => Assert.IsFalse(GameInput.InteractDown || GameInput.JumpDown || GameInput.InteractHeld || GameInput.JumpHeld || (bool)Inside.Get(Me, "WalksOn"), $"Alt and {key} also do something in the game{when}.");
                    Nothing("");
                    yield return Down(key);
                    Nothing(" when Alt comes up first");
                    yield return Down();
                    Nothing(" afterwards");
                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.LeftAlt)); // quick fingers: all of it within one picture
                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.LeftAlt, key));
                    InputSystem.QueueStateEvent(keys, new KeyboardState());
                    for (int i = 0; i < 3; i++) { yield return null; Nothing(" within one picture"); }
                }
                // but whoever holds a rope and takes a picture of the screen keeps the rope
                yield return Down(Key.E);
                yield return Down(Key.E, Key.LeftMeta);
                Assert.IsTrue(GameInput.InteractHeld, "Cmd goes down, and the hand lets go of what it held.");
                yield return Down();
                Assert.IsFalse(GameInput.InteractHeld);
                // Windows asks a question when the right Shift is held for eight seconds, so a tap is enough
                bool Runs() => (bool)Inside.Get(Me, "Hurries");
                yield return Down(Key.UpArrow);
                yield return Seconds(0.4f);
                yield return Down(Key.UpArrow, Key.RightShift);
                yield return Down(Key.UpArrow);
                yield return Seconds(0.5f);
                Assert.IsTrue(Runs(), "A tap on the right Shift does not run on.");
                yield return Down();
                yield return Seconds(0.2f);
                yield return Down(Key.UpArrow);
                yield return Seconds(0.2f);
                Assert.IsFalse(Runs(), "They stood still in between, and still they run.");
                yield return Down(Key.UpArrow, Key.LeftShift);
                yield return Down(Key.UpArrow);
                yield return Seconds(0.2f);
                Assert.IsFalse(Runs(), "The left Shift has come up, and still they run.");
                yield return Down();

                Seat seat = All<Seat>().OrderBy(s => Flat(s.transform.position, new Vector3(-10.53f, 0f, -211.83f))).First(); // on the first one sits Wren
                yield return Put(seat.transform.position + seat.transform.forward * 0.9f + Vector3.up * 0.1f, seat.transform.eulerAngles.y + 180f, 0.8f);
                yield return Until(() => Interactor.Target is Seat, 5f, "the bench to be offered");
                Time.captureDeltaTime = 0f;
                Inside.Do(All<UiRoot>().Single(), "ToPause");
                yield return Real(0.8f);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Paused));
                yield return Down(Key.Enter);
                yield return Real(0.8f);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Play), "Enter does not go on with the game.");
                Assert.IsFalse(Me.InteractHeld, "The key that closed the menu counts as held, and whoever turns the big wheel lets go of it.");
                Assert.That(Me.State, Is.EqualTo(MoveState.Ground), "The key that closed the menu has also sat down on the bench behind it.");
                yield return Down();
                yield return Real(0.3f);
                yield return Down(Key.Enter);
                yield return Down();
                yield return Real(1f);
                Assert.That(Me.State, Is.EqualTo(MoveState.Attached), $"Nobody sits down with Enter. {Where()}");
            }
            finally
            {
                Time.captureDeltaTime = Step;
                InputSystem.settings.backgroundBehavior = behind;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = inEditor;
#endif
                if (keys.added) InputSystem.RemoveDevice(keys);
                Game.Enter(GameMode.Play);
            }
        }

        /// <summary>A thirteenth row came to the slip in the pause menu. It has to fit on the paper, in both languages and in large letters.</summary>
        [UnityTest]
        public IEnumerator EveryKeyOnTheSlipCanBeRead([Values(false, true)] bool large, [Values(0, 1)] int language)
        {
            yield return Late("", 0);
            int spoken = Settings.Language;
            bool big = Comfort.LargeText;
            try
            {
                Time.captureDeltaTime = 0f;
                Comfort.LargeText = large;
                Settings.Language = language;
                Settings.Notify();
                UiRoot root = All<UiRoot>().Single();
                Inside.Do(root, "ToPause");
                yield return Real(1.2f);
                var slip = (VisualElement)Inside.Get(Inside.Get(root, "pause"), "slip");
                Rect paper = slip.worldBound, screen = slip.panel.visualTree.worldBound;
                Assert.That(paper.yMin >= screen.yMin - 1f && paper.yMax <= screen.yMax + 1f, $"The slip hangs over the edge of the screen: from {paper.yMin:F0} to {paper.yMax:F0} of {screen.yMax:F0}.");
                var rows = slip.Query<VisualElement>(className: "slip-row").ToList().Where(r => r.resolvedStyle.display != DisplayStyle.None).ToArray();
                Assert.That(rows.Length, Is.EqualTo(13), "Some keys are missing from the slip.");
                var printed = new List<string>();
                foreach (VisualElement row in rows)
                {
                    Label text = row.Query<Label>(className: "slip-text").First();
                    float needs = text.MeasureTextSize(text.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                    Assert.That(needs, Is.LessThan(text.contentRect.width + 1f), $"\"{text.text}\" does not fit into its row.");
                    Assert.That(row.worldBound.yMax, Is.LessThan(paper.yMax - 8f), $"\"{text.text}\" stands below the edge of the paper.");
                    Assert.That(text.worldBound.xMax, Is.LessThan(paper.xMax - 6f), $"\"{text.text}\" runs over the edge of the paper.");
                    var cap = row.Query<TextElement>(className: "key").First();
                    Assert.IsTrue(cap != null && !string.IsNullOrWhiteSpace(cap.text), $"Beside \"{text.text}\" there is no key.");
                    Assert.That(cap.worldBound.xMin, Is.GreaterThan(paper.xMin + 6f), $"The key {cap.text} of \"{text.text}\" hangs over the edge of the paper.");
                    Assert.That(cap.worldBound.xMax, Is.LessThan(text.worldBound.xMin + 1f), $"The key {cap.text} lies over \"{text.text}\".");
                    printed.Add(cap.text);
                }
                Assert.That(printed, Does.Contain("R"), "The key that walks on by itself is not on the slip.");
            }
            finally
            {
                Time.captureDeltaTime = Step;
                Comfort.LargeText = big;
                Settings.Language = spoken;
                Settings.Notify();
                Game.Enter(GameMode.Play);
            }
        }

        /// <summary>With the stick held to the side, "Full screen" and "Window" took turns three times in half a second. A volume may run on.</summary>
        [UnityTest]
        public IEnumerator AChoiceChangesOnceHoweverLongTheStickIsHeld()
        {
            yield return Late("", 0);
            Type of = Inside.Class("UiFocus");
            object page = Inside.Get(All<UiRoot>().Single(), "settings"), focus = Inside.Get(page, "focus");
            int language = Settings.Language;
            float speed = Settings.LookSpeed;
            try
            {
                page.GetType().GetMethod("Begin").Invoke(page, new object[] { null, false }); // reflection needs the optional slipToo argument
                yield return Real(0.8f);
                object choice = Inside.Get(page, "language"), slider = Inside.Get(page, "speed");
                void Walk(object row, int times)
                {
                    of.GetMethod("Focus").Invoke(focus, new[] { row, true });
                    for (int i = 0; i < times; i++) of.GetMethod("Walk", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(focus, new object[] { new Vector2Int(1, 0), i > 0 });
                }
                Walk(choice, 4);
                Assert.That(Settings.Language, Is.EqualTo(1 - language), "Held for a while, the stick has changed the language more than once.");
                Assert.That(Inside.Get(focus, "Now"), Is.SameAs(choice), "Held for a while, the stick has left the row.");
                Walk(choice, 1);
                Assert.That(Settings.Language, Is.EqualTo(language), "A second push does not change it back.");
                Walk(slider, 4);
                Assert.That(Settings.LookSpeed, Is.GreaterThan(speed * 1.3f), "A slider should run on while the stick is held.");
            }
            finally
            {
                Settings.Language = language;
                Settings.LookSpeed = speed;
                Settings.Notify();
            }
        }

        /// <summary>Whoever was stuck and pressed Esc in the moment of being carried away sat before a black screen: the pause page had stopped the time, and with it whoever
        /// carried them. Now the page waits until their eyes are open again.</summary>
        [UnityTest]
        public IEnumerator NoPageOpensWhileTheEyesAreShut()
        {
            yield return Late("", 0);
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 2.5f);
            Vector3 stood = Me.Position;
            object motor = Inside.Get(Me, "m_Motor");
            motor.GetType().GetProperty("Lost").SetValue(motor, true);
            yield return Until(() => (bool)Inside.Get(Hud.Screen, "Dark"), 2f, "the eyes to fall shut");
            Time.captureDeltaTime = 0f; // a page lives on real time
            Inside.Class("GameInput").GetProperty("PadLost").SetValue(null, true); // the battery of the gamepad is empty: the page comes as soon as it may
            float black = 0f;
            for (float end = Now + 3f, last = Now; Now < end;)
            {
                yield return null;
                if (Game.Mode == GameMode.Paused && (bool)Inside.Get(Hud.Screen, "Dark")) black += Now - last;
                last = Now;
            }
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Paused), "The page has not opened at all.");
            Assert.That(black, Is.LessThan(0.8f), "The pause page lies below a black sheet.");
            Assert.IsFalse((bool)Inside.Get(Hud.Screen, "Dark"), "The pause page still lies below a black sheet.");
            Assert.That(Flat(Me.Position, stood), Is.LessThan(3f), $"Nobody was carried back. {Where()}");
        }

        /// <summary>There was no key for the map. M opens it, leads to it from every other page, and on the map it closes the book.</summary>
        [UnityTest]
        public IEnumerator TheMapHasAKeyOfItsOwn()
        {
            yield return Late("", 0);
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
            Time.captureDeltaTime = 0f; // the journal stops the time of the island and lives on real time
            var behind = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var inEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keys = InputSystem.AddDevice<Keyboard>("The test's keyboard");
            var pad = InputSystem.AddDevice<Gamepad>("The test's gamepad");
            object journal = Inside.Get(All<UiRoot>().First(), "journal");
            IEnumerator Press(Key key)
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(key));
                yield return Frames(3);
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return Real(1.1f);
            }
            IEnumerator Both(Key with, Key key)
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(with, key));
                yield return Frames(3);
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return Real(0.5f);
            }
            int Page() => (int)Inside.Get(journal, "spread");
            try
            {
                yield return Press(Key.M);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "M does not open the map.");
                Assert.That(Page(), Is.EqualTo(0), "M opens the book, but not at the map.");
                yield return Press(Key.E);
                Assert.That(Page(), Is.EqualTo(1), "The page was not turned.");
                yield return Press(Key.M);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "M closes the book on another page than the map.");
                Assert.That(Page(), Is.EqualTo(0), "M does not lead from another page to the map.");
                // Together with Alt or Cmd the keys belong to the computer
                foreach (var (with, key) in new[] { (Key.LeftMeta, Key.M), (Key.LeftAlt, Key.Tab), (Key.LeftMeta, Key.Tab), (Key.LeftAlt, Key.Escape) })
                {
                    yield return Both(with, key);
                    Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), $"{with} and {key} are for the windows of the computer, and here they close the book.");
                }
                yield return Press(Key.M);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Play), "On the map M does not close the book.");
                foreach (var (with, key) in new[] { (Key.LeftMeta, Key.M), (Key.LeftAlt, Key.Tab), (Key.LeftAlt, Key.Escape) })
                {
                    yield return Both(with, key);
                    Assert.That(Game.Mode, Is.EqualTo(GameMode.Play), $"{with} and {key} are for the windows of the computer, and here they open a page.");
                }
                InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.DpadRight));
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return Real(1.1f);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "The right arrow of a gamepad does not open the map.");
                Assert.That(Page(), Is.EqualTo(0), "A gamepad opens the book, but not at the map.");
                yield return Press(Key.Escape);
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Play), "Escape does not close the book.");
            }
            finally
            {
                InputSystem.RemoveDevice(keys);
                InputSystem.RemoveDevice(pad);
                InputSystem.settings.backgroundBehavior = behind;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = inEditor;
#endif
            }
        }

        /// <summary>A large blank triangle lay across the journal while a page turned: the painter had put one corner of the leaf at the corner of the book.</summary>
        [Test]
        public void ATurningPageIsNoWiderThanItself()
        {
            object journal = Inside.Get(All<UiRoot>().First(), "journal");
            MethodInfo curl = journal.GetType().GetMethod("Curl", BindingFlags.Instance | BindingFlags.NonPublic);
            float all = (float)Inside.Get(journal, "TurnTime"), worst = 0f;
            string where = "";
            foreach (int to in new[] { 1, 0 })
                for (int k = 1; k < 24; k++)
                {
                    Inside.Set(journal, "from", 1 - to);
                    Inside.Set(journal, "to", to);
                    Inside.Set(journal, "turning", all * k / 24f);
                    using var pen = new Painter2D();
                    curl.Invoke(journal, new object[] { pen, new Rect(0f, 0f, 1340f, 868f) });
                    var drawn = ScriptableObject.CreateInstance<VectorImage>();
                    Assert.That(pen.SaveToVectorImage(drawn), "Nothing was drawn.");
                    float t = k / 24f, angle = t * t * (3f - 2f * t) * Mathf.PI, most = Mathf.Abs(Mathf.Cos(angle)) * 652f + 58f * Mathf.Sin(angle) * 2f + 6f; // the leaf, and its shadow
                    if (drawn.width - most > worst) { worst = drawn.width - most; where = $"{k}/24 of the way {(to > 0 ? "forward" : "back")} the drawing is {drawn.width:F0} wide, the leaf with its shadow {most:F0}"; }
                    UnityEngine.Object.DestroyImmediate(drawn);
                }
            Inside.Set(journal, "turning", -1f);
            Assert.That(worst, Is.LessThanOrEqualTo(0f), where);
        }

        /// <summary>In the first picture of a caption its place is not known yet. The tag with the key jumped up and slid down again.</summary>
        [UnityTest]
        public IEnumerator ACaptionTakesOnlyTheLowerEdge()
        {
            yield return Late("", 0);
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            object tag = Inside.Get(Hud.Screen, "prompt");
            float rest = (float)Inside.Get(tag, "Low");
            for (int k = 0; k < 3; k++)
            {
                Hud.Screen.Caption("The wind is back in the grass.", 1f);
                float most = 0f;
                for (float t = Now + 2.5f; Now < t;) { yield return null; most = Mathf.Max(most, (float)Inside.Get(tag, "Low")); }
                Assert.That(most, Is.InRange(rest + 5f, 330f), $"The tag with the key keeps {most:F0} of 1000 points above the lower edge while a caption stands there, {rest:F0} without one.");
            }
        }
    }
}
