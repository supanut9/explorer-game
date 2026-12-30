using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>What still moved, or went missing, when somebody changed the settings.</summary>
    public sealed class ComfortTests : PlayTest
    {
        static readonly string[] s_Ways = { "swing", "fall", "glide", "dolphin" };

        /// <summary>Somebody who had asked for less camera movement saw the world grow and shrink with every swing, and the horizon went over with the wing.</summary>
        [UnityTest]
        public IEnumerator WithLessCameraMovementTheViewStaysAsWideAndTheHorizonStaysLevel([ValueSource(nameof(s_Ways))] string way)
        {
            bool calm = Comfort.CalmCamera;
            Progress.State before = Progress.Now;
            try
            {
                Comfort.CalmCamera = true;
                Settings.Notify();
                Progress.Load(new Progress.State { woken = { 0, 1, 2, 3, 4 } }); // the windmill beside the swing has already woken
                Camera eye = Cam.Rig.Camera;
                float low = float.MaxValue, high = 0f, left = 0f, right = 0f;
                void Look()
                {
                    Assert.IsTrue(Game.Playing && !Cam.Rig.InFilm, $"A film took the place of the {way}. {Where()}");
                    low = Mathf.Min(low, eye.fieldOfView);
                    high = Mathf.Max(high, eye.fieldOfView);
                    float roll = Mathf.DeltaAngle(0f, eye.transform.eulerAngles.z);
                    left = Mathf.Min(left, roll);
                    right = Mathf.Max(right, roll);
                }

                if (way == "swing")
                {
                    SwingSeat swing = Nearest<SwingSeat>(Island.Place("swing"));
                    yield return Put(swing.transform.position - swing.transform.forward * 0.9f, swing.transform.eulerAngles.y);
                    swing.Interact(Me);
                    yield return Seconds(1f);
                    float top = 0f;
                    for (float t = 0f; t < 7f; t += Time.deltaTime)
                    {
                        GameInput.FakeMove = (float)Inside.Get(swing, "w") >= 0f ? Vector2.up : Vector2.down;
                        yield return null;
                        Look();
                        Assert.IsTrue(swing.Ridden, $"The explorer came off the swing. {Where()}");
                        top = Mathf.Max(top, Mathf.Abs((float)Inside.Get(swing, "a")));
                    }
                    Assert.That(top, Is.GreaterThan(0.5f), "The swing hardly moved.");
                }
                else if (way == "dolphin")
                {
                    yield return Put(new Vector3(165f, -1.1f, -290f), 200f, 1f);
                    yield return Until(() => Interactor.Target is DolphinRide, 45f, "a dolphin to show its fin");
                    var fin = (DolphinRide)Interactor.Target;
                    fin.Interact(Me);
                    yield return Seconds(1f);
                    float slow = float.MaxValue, fast = 0f;
                    for (float t = 0f; t < 7f; t += Time.deltaTime)
                    {
                        GameInput.FakeMove = t < 3f ? Vector2.down : Vector2.up;
                        GameInput.FakeSprint = t >= 3f;
                        yield return null;
                        Look();
                        Assert.IsTrue(fin.Ridden, $"The rider let go of the fin. {Where()}");
                        float speed = WildlifeSystem.Current.Dolphins.Friend.Speed;
                        slow = Mathf.Min(slow, speed);
                        fast = Mathf.Max(fast, speed);
                    }
                    Assert.That(fast - slow, Is.GreaterThan(4f), "The dolphin hardly changed its pace.");
                }
                else if (way == "fall")
                {
                    yield return Put(Land(-200f, -100f) + Vector3.up * 150f, 90f, 0.2f);
                    Look(); // keep the width at the top too: after a second one is already falling as fast as one can
                    yield return Seconds(0.8f);
                    for (float t = 0f; t < 3.5f; t += Time.deltaTime)
                    {
                        yield return null;
                        Look();
                        Assert.That(Me.State, Is.EqualTo(MoveState.Air), $"The fall is already over. {Where()}");
                    }
                    Assert.That(Me.Velocity.y, Is.LessThan(-22f), "The explorer never fell at full speed.");
                }
                else
                {
                    yield return Put(Land(-200f, -100f) + Vector3.up * 150f, 90f, 0.3f);
                    GameInput.FakeJump = true;
                    yield return null;
                    GameInput.FakeJump = false;
                    yield return Until(() => Me.State == MoveState.Glide, 2f, "the glider to open");
                    yield return Seconds(1f);
                    object motor = Inside.Get(Me, "m_Motor");
                    float bank = 0f;
                    for (float t = 0f; t < 7f; t += Time.deltaTime)
                    {
                        GameInput.FakeMove = t < 2f ? Vector2.right : t < 5f ? Vector2.up : Vector2.left;
                        yield return null;
                        Look();
                        Assert.That(Me.State, Is.EqualTo(MoveState.Glide), $"The glider folded up. {Where()}");
                        bank = Mathf.Max(bank, Mathf.Abs((float)Inside.Get(motor, "Bank")));
                    }
                    Assert.That(bank, Is.GreaterThan(20f), "The wing never leant into a turn.");
                }
                Assert.That(high - low, Is.LessThanOrEqualTo(1.5f), $"During the {way} the view changes from {low:F1} to {high:F1} degrees.");
                Assert.That(right - left, Is.LessThanOrEqualTo(0.3f), $"During the {way} the horizon tips from {left:F2} to {right:F2} degrees.");
            }
            finally
            {
                LetGo();
                Progress.Load(before);
                Comfort.CalmCamera = calm;
                Settings.Notify();
            }
        }

        /// <summary>Whoever stood still on the whale saw the view draw far away and go round them, even with less camera movement.</summary>
        [UnityTest]
        public IEnumerator TheViewStaysBesideSomebodyWhoStandsStillOnTheWhale()
        {
            bool calm = Comfort.CalmCamera;
            Progress.State before = Progress.Now;
            try
            {
                Comfort.CalmCamera = true;
                Settings.Notify();
                Progress.Load(new Progress.State { woken = { 0, 1, 2, 3, 4, 5 }, whaleAwake = true });
                yield return Until(() => SkyWhale.Current.Now == SkyWhale.Doing.Swimming, 10f, "the whale to swim");
                yield return Seconds(1f);
                // Where the visitor lands, so there is no need to call it from the ground and wait for it to come.
                Transform back = SkyWhale.Current.Body;
                GameInput.FakeMove = GameInput.FakeLook = Vector2.zero;
                yield return Put(back.TransformPoint(new Vector3(0f, 5f, 9f)), back.eulerAngles.y);
                yield return Until(() => SkyWhale.Ridden, 5f, "the explorer to stand on the whale");
                float Across() => Mathf.DeltaAngle(back.eulerAngles.y, Cam.Rig.Yaw);
                float from = Across();
                for (float t = 0f; t < 9f; t += Time.deltaTime)
                {
                    yield return null;
                    Assert.IsTrue(SkyWhale.Ridden, $"The whale has lost its rider. {Where()}");
                    float far = Vector3.Distance(Cam.Rig.Camera.transform.position, Me.Position);
                    Assert.That(far, Is.LessThanOrEqualTo(9f), $"After {t:F1} s the view has drawn {far:F1} m away from the rider.");
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(from, Across())), Is.LessThan(8f), "The view goes round the rider while nobody touches the stick.");
                }
            }
            finally
            {
                LetGo();
                Progress.Load(before);
                Comfort.CalmCamera = calm;
                Settings.Notify();
            }
        }

        static string Shown() => (string)Inside.Get(Inside.Get(Hud.Screen, "hint"), "shown") ?? "";

        /// <summary>Somebody who asked for tips again had to wait more than a minute for the first one.</summary>
        [UnityTest]
        public IEnumerator WhoeverAsksForTipsAgainIsSoonShownTheWay()
        {
            bool tips = Settings.Hints;
            Progress.State before = Progress.Now;
            float step = Time.captureDeltaTime;
            try
            {
                var late = new Progress.State { playSeconds = 4000f, woken = { 0 } };
                foreach (string f in new[] { "move", "look", "sprint", "jump", "glide", "journal", "photo", "off", "soft", "throw", "rise", "dark", "steep", "shut" }) late.flags.Add("hint_" + f);
                Progress.Load(late);
                yield return Put(Land(52f, -24f) + Vector3.up * 0.05f);
                Time.captureDeltaTime = 0f;
                object needle = Inside.Get(Hud.Screen, "needle");
                bool Help() => (bool)Inside.Get(needle, "on") || Shown().Length > 0 && Shown() == (string)Inside.Get(needle, "said");
                Settings.Hints = true;
                Settings.Notify();
                yield return Until(Help, 10f, "the first directions"); // use up the help that comes with loading a journey
                Settings.Hints = false;
                Settings.Notify();
                yield return Real(3f);
                Assert.IsFalse((bool)Inside.Get(needle, "on") || Shown().Length > 0, "The arrow or its words stayed after tips were turned off.");
                Settings.Hints = true;
                Settings.Notify();
                float end = Now + 6f;
                while (Now < end && !Help()) yield return null;
                Assert.IsTrue(Help(), "Six seconds after asking for tips again there is still no arrow and no word about where to go.");
            }
            finally
            {
                Time.captureDeltaTime = step;
                Progress.Load(before);
                Settings.Hints = tips;
                Settings.Notify();
            }
        }

        /// <summary>Whoever waved without tips could not tell whether the whale had seen them.</summary>
        [UnityTest]
        public IEnumerator TheWhaleAnswersAWaveEvenWithoutTips()
        {
            bool tips = Settings.Hints;
            float step = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 0f;
                Settings.Hints = false;
                Settings.Notify();
                const string answer = "It has seen you. It is on its way.";
                Inside.Call("SkyWhale", "Tell", answer);
                yield return Real(0.7f);
                Assert.That(Shown(), Is.EqualTo(answer), "The explorer waves and there is no word that the whale is coming.");
            }
            finally { Time.captureDeltaTime = step; Settings.Hints = tips; Settings.Notify(); }
        }

        /// <summary>Without tips a soft stroke rang the bell and nothing said why it went on sleeping.</summary>
        [UnityTest]
        public IEnumerator WhoeverRingsTooSoftlyIsToldEvenWithoutTips()
        {
            bool tips = Settings.Hints;
            float step = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 0f;
                Settings.Hints = false;
                Settings.Notify();
                var bell = (SummitBell)LandmarkSite.Of(Landmark.SummitBell);
                Assert.IsFalse(bell.IsAwake, "The bell is already awake before the first stroke.");
                Inside.Class("SummitBell").GetMethod("Struck", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(bell, new object[] { 0.2f });
                yield return Real(0.7f);
                Assert.That(Shown(), Is.EqualTo("Pull the log back further, then let go."), "The bell goes on sleeping and nobody says to pull the log back further.");
            }
            finally { Time.captureDeltaTime = step; Settings.Hints = tips; Settings.Notify(); }
        }

        /// <summary>The wide letters of a place that had just woken disappeared when somebody changed the language.</summary>
        [UnityTest]
        public IEnumerator TheNameOfAPlaceStaysInSightWhenTheLanguageChanges()
        {
            int language = Settings.Language;
            float step = Time.captureDeltaTime;
            Progress.State before = Progress.Now;
            try
            {
                Time.captureDeltaTime = 0f;
                Settings.Language = Lingo.English;
                Settings.Notify();
                Progress.Load(new Progress.State());
                object cards = Inside.Get(Hud.Screen, "toasts");
                var letters = (VisualElement)Inside.Get(cards, "letters");
                string Name() => string.Concat(letters.Children().OfType<Label>().Select(l => l.text));
                Discovery mill = Journal.All.First(d => d.Id == "windmill");
                Progress.Discover(mill.Id);
                yield return Until(() => letters.childCount > 0, 8f, "the wide letters of the windmill");
                yield return Real(4f);
                Assert.That(Name(), Is.EqualTo(mill.Title.ToUpperInvariant().Replace(" ", "")), "The windmill's name was missing even before the change of language.");
                Settings.Language = Lingo.ThaiLanguage;
                Settings.Notify();
                yield return Real(0.3f);
                Assert.IsTrue(Lingo.HasThai(Name()), "The name of the windmill has not appeared in Thai.");
                Assert.That(Name(), Is.EqualTo(Lingo.Say(mill.Title).Replace(Lingo.Gap.ToString(), "").Replace(" ", "")), "Some letters of the Thai name are missing.");
                Assert.That(letters.parent.resolvedStyle.display, Is.Not.EqualTo(DisplayStyle.None), "The name was put away as soon as the language changed.");
                Assert.That(letters.parent.resolvedStyle.opacity, Is.GreaterThan(0.9f), "The whole name faded away when the language changed.");
                for (int i = 0; i < letters.childCount; i++)
                    Assert.That(letters[i].resolvedStyle.opacity, Is.GreaterThan(0.9f), $"Letter {i + 1} of the windmill's name is invisible after the change to Thai.");
            }
            finally
            {
                Time.captureDeltaTime = step;
                Progress.Load(before);
                Settings.Language = language;
                Settings.Notify();
            }
        }

        // ---- hands that cannot hold a key down
        static readonly string[] s_Grips = { "bell", "lever", "wheel" };

        /// <summary>The bell, the mill and the lighthouse wanted a key held down for two to five seconds without a break. Whoever cannot do that never came to the end of the story.</summary>
        [UnityTest]
        public IEnumerator ATapIsAsGoodAsAHeldKey([ValueSource(nameof(s_Grips))] string what, [Values(false, true)] bool held)
        {
            Interactable grip = what == "bell" ? All<BellStriker>().Single() : what == "lever" ? (Interactable)All<WindmillLever>().Single() : All<LampWheel>().Single();
            LandmarkSite site = LandmarkSite.Of(what == "bell" ? Landmark.SummitBell : what == "lever" ? Landmark.Windmill : Landmark.Lighthouse);
            bool On() => (bool)Inside.Get(grip, "Held");
            string Says() => (string)Inside.Get(Inside.Get(Hud.Screen, "prompt"), "text") ?? "";
            IEnumerator Before()
            {
                Vector3 way = what == "lever" ? (Vector3)Inside.Get(grip, "Facing") : what == "bell" ? (Vector3)Inside.Get(grip, "Ahead") : -(Vector3)Inside.Get(grip, "Front");
                Vector3 at = what == "lever" ? (Vector3)Inside.Get(grip, "Stand") : grip.Focus - way * 0.75f;
                Assert.That(Physics.Raycast(new Vector3(at.x, grip.Focus.y + 0.2f, at.z), Vector3.down, out RaycastHit floor, 4f, 1, QueryTriggerInteraction.Ignore), $"There is no floor before the {what}.");
                yield return Put(floor.point + Vector3.up * 0.05f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0.8f);
                yield return Until(() => Game.Playing && Interactor.Target == grip, 20f, $"the {what} to be offered");
            }
            IEnumerator Tap(float seconds)
            {
                GameInput.FakeInteract = true;
                yield return Seconds(seconds);
                GameInput.FakeInteract = false;
            }
            void Afresh() // lever and wheel remember how far they have come
            {
                if (what != "bell") Inside.Set(grip, "notch", 0);
                if (what == "wheel") Inside.Set(grip, "turned", 0f);
            }
            yield return Before();
            Assert.IsFalse(site.IsAwake, "The place is awake before anybody has touched it.");
            if (held)
            {
                yield return Tap(0.8f);
                Assert.IsTrue(On(), $"The key is down, and the hands are not on the {what}. {Where()}");
                yield return Seconds(0.3f);
                Assert.IsFalse(On(), $"The key came up after 0.8 s, and the hands are still on the {what}.");
                yield return Seconds(1.2f);
                yield return Before();
                GameInput.FakeInteract = true;
                yield return Seconds(1f);
                Assert.That(Says(), Does.StartWith("Hold"), "Whoever holds the key is told something else.");
                if (what == "bell") { yield return Until(() => ((BellStriker)grip).Pull > 0.97f, 14f, "the log to come all the way back"); GameInput.FakeInteract = false; }
            }
            else
            {
                yield return Tap(0.1f);
                yield return Seconds(1.2f);
                Assert.IsTrue(On(), $"The hands let go of the {what} although nobody has asked them to.");
                Assert.That(Says(), Is.EqualTo("Press [Interact] to let go"), "Nothing says how to let go.");
                yield return Tap(0.1f);
                yield return Seconds(0.1f);
                Assert.IsFalse(On(), $"A second press does not let go of the {what}.");
                yield return Seconds(1.4f);
                Assert.IsFalse(On(), $"The press that let go of the {what} took hold of it again.");
                // The tip had said "hold". Whoever does so after the first tap was let down by it.
                Afresh();
                yield return Before();
                yield return Tap(0.1f);
                yield return Seconds(0.4f);
                GameInput.FakeInteract = true;
                yield return Seconds(0.8f);
                Assert.IsTrue(On(), $"After a tap the key is held down, and the hands let go of the {what}.");
                Assert.That(Says(), Does.StartWith("Hold"), "Whoever holds the key is told something else.");
                GameInput.FakeInteract = false;
                yield return Seconds(0.1f);
                Assert.IsFalse(On(), $"The held key came up, and the hands are still on the {what}.");
                foreach (string way in new[] { "a jump", "a step" })
                {
                    yield return Seconds(1.2f);
                    Afresh();
                    yield return Before();
                    yield return Tap(0.1f);
                    yield return Seconds(0.6f);
                    Assert.IsTrue(On(), $"Nobody holds the {what}, so {way} proves nothing.");
                    if (way == "a jump") GameInput.FakeJump = true; else GameInput.FakeMove = Vector2.down;
                    yield return Seconds(way == "a jump" ? 0.07f : 0.4f);
                    LetGo();
                    yield return Frames(2);
                    Assert.IsFalse(On(), $"After {way} the hands are still on the {what}.");
                }
                Assert.IsFalse(site.IsAwake, "The place woke up although the hands let go at once.");
                yield return Seconds(1.2f);
                Afresh();
                yield return Before();
                yield return Tap(0.1f);
                if (what == "bell")
                {
                    yield return Until(() => ((BellStriker)grip).Pull > 0.97f, 14f, "the log to come all the way back");
                    yield return Frames(2);
                    Assert.That(Says(), Is.EqualTo("Press [Interact] now!"), "Nothing says that it is time to let go.");
                    yield return Tap(0.1f);
                }
            }
            yield return Until(() => site.IsAwake, 14f, $"the place to wake up after the {what}");
        }

        // ---- films
        /// <summary>Counts the pictures in which the view moves by itself. A cut moves it in a single one.</summary>
        sealed class Stillness
        {
            Vector3 at, way, up;
            float fov;
            bool begun;
            int run;
            public int Longest, Cuts, All;
            public void Look()
            {
                Camera c = Camera.main;
                Vector3 p = c.transform.position, f = c.transform.forward, u = c.transform.up;
                bool moves = begun && ((p - at).magnitude > 0.001f || ((f - way).magnitude + (u - up).magnitude) * Mathf.Rad2Deg > 0.02f || Mathf.Abs(c.fieldOfView - fov) > 0.01f);
                run = moves ? run + 1 : 0;
                if (run == 1) Cuts++;
                Longest = Mathf.Max(Longest, run);
                All++;
                begun = true;
                at = p; way = f; up = u; fov = c.fieldOfView;
            }
        }

        static readonly (Landmark, bool)[] s_Films = { (Landmark.Windmill, true), (Landmark.Windmill, false), (Landmark.Stones, true), (Landmark.Sluice, true), (Landmark.GiantTree, true), (Landmark.Lighthouse, true), (Landmark.SummitBell, true) };

        /// <summary>Whoever had asked for less camera movement was flown over hills and round towers in every film.</summary>
        [UnityTest]
        public IEnumerator WithLessCameraMovementAFilmIsARowOfStillPictures([ValueSource(nameof(s_Films))] (Landmark which, bool calm) film)
        {
            bool calm = Comfort.CalmCamera;
            try
            {
                Comfort.CalmCamera = film.calm;
                Settings.Notify();
                yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
                LandmarkSite.Of(film.which).WakeUp();
                yield return Until(() => Cam.Rig.InFilm && (int)Inside.Get(Inside.Get(Cam.Rig, "m_Film"), "m_Shot") >= 0, 10f, $"the film of {film.which}");
                var eye = new Stillness();
                float t = 0f;
                yield return Frames(2);
                foreach (var clearing in Resources.FindObjectsOfTypeAll(Inside.Class("FilmClearing"))) // plants that were to go for this film
                    Assert.IsTrue((bool)Inside.Get(clearing, "gone"), $"In the film of {film.which} nobody has taken the plants out of the picture.");
                for (; t < 60f && Cam.Rig.InFilm; t += Time.deltaTime) { eye.Look(); yield return null; }
                for (float after = 0f; after < 2f; after += Time.deltaTime) { eye.Look(); yield return null; } // the way back is no flight either
                Debug.Log($"ComfortTests: the film of {film.which}, {(film.calm ? "calm" : "as usual")}: {t:F1} s, {eye.Cuts} cuts or movements, the longest over {eye.Longest} of {eye.All} pictures");
                Assert.That(t, Is.InRange(4f, 59f), "The film did not run as it should.");
                if (!film.calm) { Assert.That(eye.Longest, Is.GreaterThan(30), "Even as usual nothing moves, so this measures nothing."); yield break; }
                Assert.That(eye.Longest, Is.LessThan(2), $"In the film of {film.which} the view moves by itself for {eye.Longest / 30f:F1} s.");
                Assert.That(eye.Cuts, Is.GreaterThan(1), "The film shows one single picture.");
                Assert.That(eye.Cuts, Is.LessThan(t / 1.2f), $"{eye.Cuts} cuts in {t:F1} s: it flickers like a broken lamp.");
            }
            finally { Comfort.CalmCamera = calm; Settings.Notify(); }
        }

        /// <summary>The first film of a journey ends beside the explorer, and there the view glides back into the game.</summary>
        [UnityTest]
        public IEnumerator WithLessCameraMovementTheArrivalEndsWithACut([Values(true, false)] bool still)
        {
            Comfort.CalmCamera = still;
            Settings.Notify();
            Inside.NewJourney(0);
            yield return Until(() => Cam.Rig.InFilm && (int)Inside.Get(Inside.Get(Cam.Rig, "m_Film"), "m_Shot") >= 0, 10f, "the opening film");
            yield return Frames(2);
            var eye = new Stillness();
            for (float t = 0f; t < 60f && Cam.Rig.InFilm; t += Time.deltaTime) { if (still) eye.Look(); yield return null; }
            for (float after = 0f; after < 2f; after += Time.deltaTime) { eye.Look(); yield return null; }
            Debug.Log($"ComfortTests: the arrival{(still ? " with less camera movement" : "")}: {eye.Cuts} cuts or movements, the longest over {eye.Longest} of {eye.All} pictures");
            if (still) Assert.That(eye.Longest, Is.LessThan(2), $"In the opening film or after it the view moves by itself for {eye.Longest / 30f:F1} s.");
            else Assert.That(eye.Longest, Is.GreaterThan(20), "Even as usual the film ends with a cut, so this measures nothing.");
        }

        /// <summary>The photo camera flew back to the explorer, up to 25 m far and round by any turn, whatever was asked for.</summary>
        [UnityTest]
        public IEnumerator WithLessCameraMovementThePhotoCameraComesBackAtOnce([Values(true, false)] bool still)
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
            Comfort.CalmCamera = still;
            Settings.Notify();
            yield return Seconds(0.5f);
            UiRoot root = All<UiRoot>().Single();
            Inside.Do(root, "ToPhoto");
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Photo), "The camera does not come out.");
            Time.captureDeltaTime = 0f;
            try
            {
                yield return Real(0.3f);
                object photo = Inside.Get(root, "photo");
                Inside.Set(photo, "at", Cam.Rig.Camera.transform.position + Vector3.right * 6f + Vector3.up * 2f);
                yield return Real(1.2f);
                var eye = new Stillness();
                eye.Look();
                yield return null;
                Inside.Do(photo, "Leave");
                for (float end = Now + 10f; Game.Mode != GameMode.Play && Now < end;) { eye.Look(); yield return null; }
                Assert.That(Game.Mode, Is.EqualTo(GameMode.Play), "The camera is not put away.");
                for (float end = Now + 1f; Now < end;) { eye.Look(); yield return null; }
                Debug.Log($"ComfortTests: the photo camera comes back{(still ? " with less camera movement" : "")}: the longest movement over {eye.Longest} of {eye.All} pictures");
                if (still) Assert.That(eye.Longest, Is.LessThan(3), $"The view flies home through {eye.Longest} pictures.");
                else Assert.That(eye.Longest, Is.GreaterThan(8), "Even as usual there is no flight, so this measures nothing.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>Behind the title the island goes by. Whoever has asked for less camera movement sees it in pictures.</summary>
        [UnityTest]
        public IEnumerator WithLessCameraMovementTheTitleShowsStillPictures([Values(true, false)] bool still)
        {
            bool calm = Comfort.CalmCamera;
            try
            {
                Comfort.CalmCamera = still;
                yield return Load(true);
                Time.captureDeltaTime = 0f;
                object title = Inside.Get(All<UiRoot>().Single(), "title"), flight = Inside.Get(title, "flight");
                yield return Until(() => (bool)Inside.Get(flight, "ready"), 20f, "the title to fly over the island");
                Comfort.CalmCamera = still; // the settings that were read with the title
                yield return Real(2.5f);
                var places = new List<Vector3>();
                for (int path = 0; path < (still ? 6 : 1); path++)
                {
                    var eye = new Stillness();
                    Vector3 lens = Camera.main.transform.position;
                    Assert.IsTrue(places.All(p => Vector3.Distance(p, lens) > 5f), $"The title shows the same picture again after {path} others.");
                    places.Add(lens);
                    for (float end = Now + 1.2f; Now < end;) { eye.Look(); yield return null; }
                    if (still) Assert.That(eye.Cuts, Is.Zero, $"Behind the title the view moves in picture {(int)Inside.Get(flight, "path")}.");
                    else Assert.That(eye.Longest, Is.GreaterThan(5), "Even as usual nothing moves, so this measures nothing.");
                    Inside.Set(flight, "age", 100f); // on to the next one
                    yield return Real(0.4f);
                }
            }
            finally { Time.captureDeltaTime = Step; Comfort.CalmCamera = calm; Settings.Notify(); }
        }

        // ---- time to read
        /// <summary>Whoever called a hint decided how long it stays, and some of them were gone before half of the people had read them.</summary>
        [UnityTest]
        public IEnumerator WhatIsSaidStaysLongEnoughToBeRead()
        {
            const string words = "Pull the log back further, then let go. It is heavy, and it takes its time.";
            float step = Time.captureDeltaTime, reading = (float)Inside.Call("VillagerSpeech", "Reading", words);
            Assert.That(reading, Is.GreaterThan(5f));
            try
            {
                Time.captureDeltaTime = 0f;
                object film = Inside.Get(Hud.Screen, "film");
                foreach (string how in new[] { "hint", "caption" })
                {
                    if (how == "hint") Hud.Screen.Hint(words, 0.5f); else Hud.Screen.Caption(words, 0.5f);
                    bool There() => how == "hint" ? Shown() == words : (string)Inside.Get(film, "text") == words && (float)Inside.Get(film, "left") > 0f;
                    yield return Until(There, 6f, $"the {how}");
                    float stood = 0f; // by the clock of the interface, which takes no step longer than a twentieth of a second
                    for (; stood < 20f && There(); stood += Mathf.Min(Time.unscaledDeltaTime, 0.05f)) yield return null;
                    Assert.That(stood, Is.InRange(reading - 0.7f, reading + 1.5f), $"The {how} of {words.Length} letters should stay for about {reading:F1} s.");
                }
            }
            finally { Time.captureDeltaTime = step; }
        }

        /// <summary>Wren tells it only once, and four and a half seconds were not enough for the longest sentence.</summary>
        [UnityTest]
        public IEnumerator TheStoryOfTheWhaleIsToldSlowlyEnough()
        {
            Clock.Paused = true;
            Clock.Hour = 7f;
            yield return Seconds(1f);
            Villager wren = All<Villager>().Single(v => v.name.Contains("elder"));
            Seat bench = All<Seat>().OrderBy(s => Flat(s.transform.position, wren.transform.position)).First();
            Vector3 place = Land(bench.transform.position.x, bench.transform.position.z) + bench.transform.forward * 0.75f - (wren.transform.position - bench.transform.position) * 0.8f;
            yield return Put(new Vector3(place.x, bench.transform.position.y + 0.1f, place.z), bench.transform.eulerAngles.y, 0.5f);
            bench.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 3f, "the explorer to sit down");
            object film = Inside.Get(Hud.Screen, "film");
            string[] story = (string[])Inside.Get("VillagerBook", "Legend");
            string Now() => (string)Inside.Get(film, "text");
            try
            {
                Time.captureDeltaTime = 0f; // the lines come by the clock of the game and go by the clock of the interface: here both have to be the same
                for (int i = 0; i < story.Length; i++)
                {
                    int line = i;
                    yield return Until(() => Now() == story[line], 25f, $"line {i + 1} of the story");
                    float stood = 0f, most = (float)Inside.Call("VillagerSpeech", "Reading", story[i]);
                    for (; stood < 20f && Now() == story[line] && (float)Inside.Get(film, "left") > 0f; stood += Mathf.Min(Time.unscaledDeltaTime, 0.05f)) yield return null;
                    Assert.That(stood, Is.GreaterThan(Mathf.Max(4.5f, most) - 0.6f), $"\"{story[i]}\" was gone too soon.");
                }
                yield return Until(() => Progress.Has("legend"), 5f, "the end of the story");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        // ---- the song of the stones
        /// <summary>From stone to stone it is up to 17 m. Whoever walks slowly heard the song begin again on the way, every time. And on a slow computer the stones were
        /// less patient than on a fast one.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheStonesWaitForSlowFeet([Values(30, 10)] int pictures)
        {
            Time.captureDeltaTime = 1f / pictures;
            SingingStones site = All<SingingStones>().Single();
            string Stage() => Inside.Get(site, "stage").ToString();
            int Right() => (int)Inside.Get(site, "step");
            Vector3 centre = site.transform.position;
            yield return Put(Land(centre.x, centre.z - 6.5f), 0f, 0.5f);
            yield return Until(() => Stage() == "Listen" && Game.Playing, 30f, "the stones to sing for the first time");
            float from = Time.time;
            yield return Until(() => Stage() != "Listen", 20f, "the stones to sing again for somebody who does nothing");
            Assert.That(Time.time - from, Is.InRange(9f, 13f), "Whoever does nothing should hear the song again after about 11 s.");

            IEnumerator First()
            {
                yield return Until(() => Stage() == "Listen", 25f, "the song to end");
                site.NextStone.Interact(Me);
                yield return Until(() => Right() == 1, 3f, "the first stone to count");
                from = Time.time;
            }
            yield return First();
            yield return Until(() => Stage() != "Listen", 20f, "the song for somebody who has stopped and does not know how it goes on");
            Assert.That(Time.time - from, Is.InRange(9f, 13f), "Whoever stands there and does not know how it goes on should hear the song again after about 11 s.");

            yield return First();
            float way = 0f;
            Vector3 last = Me.Position;
            while (Stage() == "Listen" && Time.time - from < 26f)
            {
                Vector3 goal = centre + Compass(Mathf.Floor((Time.time - from) / 7f) * 144f) * 5f, to = goal - Me.Position; // to and fro between the stones, slowly
                Vector3 stick = Quaternion.Euler(0f, -Cam.Rig.Yaw, 0f) * new Vector3(to.x, 0f, to.z).normalized;
                GameInput.FakeMove = new Vector2(stick.x, stick.z) * 0.3f;
                yield return null;
                way += Flat(last, Me.Position);
                last = Me.Position;
            }
            LetGo();
            Assert.That(Time.time - from, Is.GreaterThan(25f), "It is their third song, and it still begins again before slow feet are at the next stone.");
            Assert.That(Right(), Is.EqualTo(1), "The stone that was right is forgotten.");
            Assert.That(way / 26f, Is.InRange(0.5f, 2.5f), "These are no slow feet, so this proves nothing.");
        }

        /// <summary>Whoever touches a wrong stone during the song is asked to wait. When they touch the first one then, they begin, and "wait" is not true any more.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverKnowsTheSongIsToldSoAtOnce()
        {
            SingingStones site = All<SingingStones>().Single();
            string Stage() => Inside.Get(site, "stage").ToString();
            Vector3 centre = site.transform.position;
            yield return Put(Land(centre.x, centre.z - 6.5f), 0f, 0.5f);
            yield return Until(() => Stage() == "Listen" && Game.Playing, 30f, "the stones to sing for the first time");
            yield return Until(() => Stage() == "Song" && (int)Inside.Get(site, "note") >= 0, 30f, "the second song");
            ((SingingStone[])Inside.Get(site, "stones")).First(x => x != site.NextStone).Interact(Me);
            yield return Until(() => (Shown() ?? "").StartsWith("They are still singing"), 2.5f, "the tip for early hands");
            Assert.That(Stage(), Is.EqualTo("Song"));
            site.NextStone.Interact(Me);
            yield return Until(() => (Shown() ?? "").StartsWith("Yes, that one is first"), 2.5f, "the word that they may begin");
            Assert.That((int)Inside.Get(site, "step"), Is.EqualTo(1), "The first stone does not count.");
        }

        /// <summary>"They are still singing" stayed for six seconds, long after it had become the player's turn.</summary>
        [UnityTest]
        public IEnumerator TheTipOfTheStonesGoesWithTheirSong()
        {
            SingingStones site = All<SingingStones>().Single();
            string Stage() => Inside.Get(site, "stage").ToString();
            Vector3 centre = site.transform.position;
            yield return Put(Land(centre.x, centre.z - 6.5f), 0f, 0.5f);
            yield return Until(() => Stage() == "Listen" && Game.Playing, 30f, "the stones to sing for the first time");
            yield return Until(() => Stage() == "Song" && (int)Inside.Get(site, "note") == 4, 40f, "the last note of the second song");
            var wrong = ((SingingStone[])Inside.Get(site, "stones"))[2];
            wrong.Interact(Me);
            yield return Until(() => (Shown() ?? "").StartsWith("They are still singing"), 1.6f, "the tip for early hands");
            yield return Until(() => Stage() == "Listen", 6f, "the end of the song");
            yield return Until(() => Shown() == "Now touch the stones in the same order as the song.", 1.5f, "the tip that says whose turn it is");
        }

        /// <summary>What a villager says stays twice as long as most people need. The story, the fish and the duet waited for all of it.</summary>
        [UnityTest]
        public IEnumerator WhatAVillagerSaysStaysAndNobodyWaitsForIt()
        {
            Clock.Paused = true;
            Clock.Hour = 7f;
            yield return Seconds(1f);
            Villager wren = All<Villager>().Single(v => v.name.Contains("elder"));
            object speech = Inside.Get(wren, "Speech"), film = Inside.Get(Hud.Screen, "film");
            const string words = "Sit with me for a while. I know a story that you will like.";
            float reading = (float)Inside.Call("VillagerSpeech", "Reading", words);
            void Say() => speech.GetType().GetMethod("Say").Invoke(speech, new object[] { words, null, Mention.You, false });
            bool Is_(string what) => (bool)Inside.Get(speech, what);
            Seat bench = All<Seat>().OrderBy(s => Flat(s.transform.position, wren.transform.position)).First();
            Vector3 place = Land(bench.transform.position.x, bench.transform.position.z) + bench.transform.forward * 0.75f - (wren.transform.position - bench.transform.position) * 0.8f;
            yield return Put(new Vector3(place.x, bench.transform.position.y + 0.1f, place.z), bench.transform.eulerAngles.y + 180f, 0.5f);
            Say();
            float from = Time.time;
            yield return Until(() => !Is_("Telling"), 20f, "most people to have read it");
            Assert.That(Time.time - from, Is.EqualTo(reading).Within(0.3f), "They wait too long, or not long enough.");
            Assert.IsTrue(Is_("Showing"), "Whoever reads slowly has not finished yet, and the words are gone.");
            yield return Until(() => !Is_("Showing"), 20f, "the words to go");
            Assert.That(Time.time - from, Is.EqualTo(2f * reading).Within(0.4f), "The words do not stay as long as they should.");
            // and now the story
            bench.Interact(Me);
            yield return Until(() => Me.State == MoveState.Attached, 3f, "the explorer to sit down");
            Say();
            from = Time.time;
            string first = ((string[])Inside.Get("VillagerBook", "Legend"))[0];
            yield return Until(() => (string)Inside.Get(film, "text") == first, 30f, "the story");
            Assert.That(Time.time - from, Is.InRange(reading + 1f, reading + 2.6f), "The story does not begin when Wren has asked somebody to sit down.");
            Assert.IsFalse(Is_("Showing"), "There are two things to read at the same time.");
        }

        // ---- a title that stands still when somebody has to look for a switch
        static VisualElement Page => All<UIDocument>().First(d => d.rootVisualElement != null).rootVisualElement;

        /// <summary>Neither it nor anything around it is hidden.</summary>
        static bool There(VisualElement v)
        {
            for (VisualElement e = v; e != null; e = e.parent) if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.opacity < 0.1f) return false;
            return v != null && v.worldBound.width > 1f;
        }

        static IEnumerator Watch(Stillness eye, float seconds) { for (float end = Now + seconds; Now < end;) { eye.Look(); yield return null; } }

        static readonly string[] s_Sheets = { "settings", "credits", "choice" };

        /// <summary>The island went by behind the settings too. Whoever gets dizzy had to look for "Less camera movement" before a moving picture.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BehindAPageOfTheTitleTheViewComesToRest([ValueSource(nameof(s_Sheets))] string page)
        {
            try
            {
                yield return Load(true);
                Time.captureDeltaTime = 0f;
                object root = All<UiRoot>().Single(), title = Inside.Get(root, "title"), sheet = page == "choice" ? Inside.Get(title, "choice") : Inside.Get(root, page);
                bool Open() => (bool)Inside.Get(sheet, "Open");
                yield return Until(() => (bool)Inside.Get(Inside.Get(title, "flight"), "ready"), 20f, "the title to fly over the island");
                yield return Real(2.5f);
                var before = new Stillness();
                yield return Watch(before, 1.2f);
                Assert.That(before.Longest, Is.GreaterThan(5), "Nothing moves behind the title itself, so this measures nothing.");
                Inside.Do(title, page == "settings" ? "OpenSettings" : page == "credits" ? "OpenCredits" : "NewJourney");
                yield return Until(Open, 3f, $"the {page} to open");
                yield return Real(page == "choice" ? 8f : 1.6f); // before the choice the picture changes to the pier, and that glides in
                var during = new Stillness();
                yield return Watch(during, 1.5f);
                Assert.IsTrue(Open(), $"The {page} closed by itself.");
                Assert.That(during.Cuts, Is.Zero, $"Behind the {page} the view goes on moving: {during.Longest} of {during.All} pictures in a row.");
                Inside.Do(sheet, page == "choice" ? "GoBack" : "PutAway");
                yield return Until(() => !Open(), 4f, $"the {page} to close");
                yield return Real(2.5f);
                var after = new Stillness();
                yield return Watch(after, 1.2f);
                Assert.That(after.Longest, Is.GreaterThan(5), $"After the {page} the flight does not go on.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>Before a journey had begun nobody could look up a single key, and somebody with one hand found out by accident that R walks on by itself.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheSettingsOfTheTitleNameEveryKey([Values(0, 1)] int language, [Values(false, true)] bool large)
        {
            try
            {
                yield return Load(true);
                Settings.Language = language;
                Comfort.LargeText = large;
                Settings.Notify();
                Time.captureDeltaTime = 0f;
                object root = All<UiRoot>().Single(), title = Inside.Get(root, "title"), settings = Inside.Get(root, "settings");
                yield return Until(() => (bool)Inside.Get(Inside.Get(title, "flight"), "ready"), 20f, "the title to fly over the island");
                yield return Real(2.5f);
                Inside.Do(title, "OpenSettings");
                yield return Real(1.6f);
                VisualElement Slip() => Page.Query<VisualElement>(className: "slip").ToList().SingleOrDefault(There);
                VisualElement slip = Slip(), sheet = (VisualElement)Inside.Get(settings, "sheet");
                Assert.IsNotNull(slip, "Beside the settings of the title there is no slip with the keys.");
                Rect all = Page.worldBound, keys = slip.worldBound, page = sheet.worldBound;
                foreach (var (what, r) in new[] { ("slip", keys), ("sheet", page) })
                    Assert.IsTrue(r.xMin >= all.xMin && r.xMax <= all.xMax && r.yMin >= all.yMin && r.yMax <= all.yMax, $"The {what} hangs over the edge of the screen: {r} of {all}.");
                Assert.IsFalse(keys.Overlaps(page), $"The slip {keys} lies on the settings {page}.");
                string[] printed = slip.Query<TextElement>(className: "key").ToList().Where(There).Select(t => t.text).ToArray();
                Assert.That(printed, Does.Contain("R"), "The key that walks on by itself is not on the slip.");
                Assert.That(printed, Does.Contain(Lingo.Key("Right Shift")), "The key that runs after a single tap is not on the slip.");
                Assert.That(string.Join("\n", WordCheck.Look()), Is.Empty);
                Inside.Do(settings, "PutAway");
                yield return Until(() => !(bool)Inside.Get(settings, "Open"), 4f, "the settings to close");
                yield return Real(0.8f);
                Assert.IsNull(Slip(), "The slip stays there after the settings have gone.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        // ---- one thing at a time
        /// <summary>Somebody who has played for an hour and been told everything, only not this.</summary>
        static Progress.State Old(params string[] untold)
        {
            var s = new Progress.State { playSeconds = 4000f, woken = { 0 } };
            foreach (string f in new[] { "move", "look", "sprint", "jump", "glide", "journal", "photo", "off", "soft", "throw", "rise", "dark", "steep", "shut", "on", "fast" })
                if (!untold.Contains(f)) s.flags.Add("hint_" + f);
            return s;
        }

        /// <summary>Nobody says where to go next, so that the line belongs to the lessons.</summary>
        static void NoArrow() => Inside.Set(Inside.Get(Hud.Screen, "needle"), "wait", 1000f);

        /// <summary>Walks round in a circle with a key held down, until something has happened or the time is up.</summary>
        static IEnumerator Stroll(Func<bool> so, float most, Action<bool> answer)
        {
            float t = 0f;
            for (float end = Now + most; Now < end && !so(); t += Time.deltaTime) { Push(Compass(t * 40f)); yield return null; }
            bool did = so();
            LetGo();
            answer(did);
        }

        /// <summary>The red arrow came back in the middle of a talk and lay over the words.</summary>
        [UnityTest]
        public IEnumerator TheRedArrowStepsBackWhileSomebodyTalks()
        {
            Progress.Load(Old());
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f);
            Time.captureDeltaTime = 0f;
            try
            {
                var arrow = (VisualElement)Inside.Get(Inside.Get(Hud.Screen, "needle"), "needle");
                yield return Until(() => There(arrow), 14f, "the red arrow");
                yield return Real(1f);
                Hud.Screen.Say(Me.Root, "Bram", "Good morning. The wind comes from the sea today, and it smells of salt.");
                yield return Real(0.7f);
                for (float end = Now + 2.5f; Now < end;) { Assert.IsFalse(There(arrow), "Somebody talks, and the red arrow points somewhere else."); yield return null; }
                Hud.Screen.Say(null, null, null);
                yield return Until(() => There(arrow), 4f, "the red arrow after the talk");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>The name of a place stood over the island in wide letters, and below it a tip began to teach something else.</summary>
        [UnityTest]
        public IEnumerator SmallLinesWaitForWhatStandsInLargeLetters([Values("title", "caption")] string large)
        {
            const string tip = "Pull the log back further, then let go.";
            Settings.Hints = false; // no lessons and no arrow
            Settings.Notify();
            Progress.Load(Old());
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f);
            Time.captureDeltaTime = 0f;
            try
            {
                object toasts = Inside.Get(Hud.Screen, "toasts"), film = Inside.Get(Hud.Screen, "film");
                bool Stands() => large == "caption" ? (bool)Inside.Get(film, "Speaks") : Inside.Get(toasts, "now") is object news && (bool)Inside.Get(news, "Big");
                if (large == "title") Progress.Discover("windmill"); else Hud.Screen.Caption("The wind has come home.", 3f);
                yield return Until(Stands, 6f, $"the {large}");
                yield return Real(0.2f);
                Hud.Screen.Hint(tip, 4f);
                float seen = 0f;
                for (float from = Now; Stands() && Now - from < 20f; seen = Now - from)
                {
                    Assert.That(Shown(), Is.Empty, $"The {large} still stands there, and the small line below it says something else.");
                    yield return null;
                }
                Assert.That(seen, Is.GreaterThan(1.5f), $"The {large} was gone at once, so this proves nothing.");
                yield return Until(() => Shown() == tip, 4f, $"the tip after the {large}");
                float stood = 0f;
                for (; stood < 9f && Shown() == tip; stood += Mathf.Min(Time.unscaledDeltaTime, 0.05f)) yield return null;
                Assert.That(stood, Is.GreaterThan(3f), "The tip has waited, but its time ran on, and nobody could read it.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>"Hold Shift to run" came while somebody was swimming.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RunningIsTaughtOnLandAndNotInTheSea()
        {
            const string run = "Hold [Sprint] to run";
            Progress.Load(Old("sprint"));
            var sea = new Vector3(165f, -1.1f, -290f);
            yield return Put(sea, 90f, 1f);
            yield return Until(() => Me.State == MoveState.Swim, 5f, "the explorer to swim");
            Time.captureDeltaTime = 0f;
            try
            {
                NoArrow();
                Inside.Set(Inside.Get(Hud.Screen, "hints"), "walked", 30f); // a long way to the sea
                bool told = false;
                yield return Stroll(() => Shown() == run, 6f, so => told = so);
                Assert.That(Me.State, Is.EqualTo(MoveState.Swim), $"This was not swum. {Where()}");
                Assert.IsFalse(told, "Somebody swims and is told how to run.");
                yield return Put(Land(261f, 3f) + Vector3.up * 0.05f, 0f, 1f);
                yield return Stroll(() => Shown() == run, 8f, so => told = so);
                Assert.IsTrue(told, "On land nobody is told how to run.");
                yield return Put(sea, 90f, 1f);
                yield return Until(() => Shown() != run, 3f, "the lesson about running to go in the water");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>For somebody with one hand it is the best key of the game, and only those who opened the pause page heard of it.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoeverHoldsAKeyForLongHearsOfTheOneThatWalksOn()
        {
            const string on = "Press [WalkOn] once and you walk on by yourself, wherever you look.", fast = "Now tap [Sprint] to run, and tap it again to walk.";
            IEnumerator Tap() { GameInput.FakeWalkOn = true; yield return null; GameInput.FakeWalkOn = false; yield return null; }
            bool Walks() => (bool)Inside.Get(Me, "WalksOn");
            Progress.Load(Old("on", "fast"));
            yield return Put(Land(261f, 3f) + Vector3.up * 0.05f, 0f, 1f);
            Time.captureDeltaTime = 0f;
            try
            {
                NoArrow();
                bool told = false;
                float from = Now;
                yield return Stroll(() => Shown() == on, 14f, so => told = so);
                Assert.IsTrue(told, "A key has been down for fourteen seconds, and nobody says that a single tap is enough.");
                Assert.That(Now - from, Is.GreaterThan(5.5f), "It is said after a few steps already.");
                yield return Real(1f);
                yield return Tap();
                Assert.IsTrue(Walks(), $"One tap, and nobody walks on. {Where()}");
                yield return Until(() => Progress.Has("hint_on") && Shown() != on, 3f, "the words to go as soon as the key has been used");
                GameInput.FakeLook = new Vector2(0.5f, 0f); // where the view looks, there they go: round in a circle
                yield return Until(() => Shown() == fast, 12f, "a word about running, for somebody who walks on by themselves");
                yield return Real(0.5f);
                GameInput.FakeSprint = true;
                yield return Frames(3);
                GameInput.FakeSprint = false;
                yield return Until(() => Progress.Has("hint_fast") && Shown() != fast, 5f, "the words to go when somebody runs after a tap");
                Assert.IsTrue(Walks() && Me.Hurries, $"One tap, and nobody runs. {Where()}");
                LetGo();
                yield return Tap();
                // whoever finds the key alone is never told
                Progress.Load(Old("on"));
                yield return Put(Land(261f, 3f) + Vector3.up * 0.05f, 0f, 1f);
                NoArrow();
                yield return Tap();
                yield return Real(0.6f);
                yield return Tap();
                yield return Stroll(() => Shown() == on, 10f, so => told = so);
                Assert.IsFalse(told, "Somebody who has just used the key is told that there is one.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>"Hold Ctrl to walk softly. Animals stay longer." came, and there was no animal far and wide.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator SoftStepsAreTaughtOnlyWhereAnAnimalCanBeSeen()
        {
            const string soft = "Hold [Walk] to walk softly. Animals stay longer.";
            void Fright() => typeof(Animal).GetProperty("ScaredAt").SetValue(null, Time.time); // one has just run away
            Animal[] Shy() => WildlifeSystem.Current.Animals.Where(a => a.Exists && a.Present && !a.Concealed && !(a is Dog) && !(a is Dolphin)).ToArray();
            float Near(Vector3 p) => Shy().Select(a => Vector3.Distance(a.Position, p)).DefaultIfEmpty(999f).Min();
            Progress.Load(Old("soft"));
            yield return Seconds(1f);
            Vector3 empty = default;
            float most = 0f;
            for (int x = -220; x <= 260; x += 20)
                for (int z = -200; z <= 180; z += 20)
                {
                    Vector3 p = Land(x, z) + Vector3.up * 0.05f;
                    if (p.y < 3f || p.y > 45f || WaterSurface.Depth(p) > 0f || Island.Normal(x, z, 1f).y < 0.95f || !Inside.Fits(p)) continue;
                    float near = Near(p);
                    if (near > most) { most = near; empty = p; }
                }
            Assert.That(most, Is.GreaterThan(30f), "There are animals everywhere, so this proves nothing.");
            yield return Put(empty, 0f, 1f);
            Time.captureDeltaTime = 0f;
            try
            {
                NoArrow();
                Inside.Set(Inside.Get(Hud.Screen, "hints"), "played", 100f);
                Fright();
                for (float end = Now + 6f; Now < end;)
                {
                    if (Shown() == soft) Assert.That(Near(Me.Position), Is.LessThan(20f), "Nobody is there who could be frightened, and still there is a word about soft steps.");
                    yield return null;
                }
                bool told = false;
                foreach (Animal sheep in Shy().Where(a => a.Kind.Contains("sheep")).OrderBy(a => a.Position.x).Take(6))
                {
                    for (int k = 0; k < 4 && !told; k++)
                    {
                        Vector3 from = sheep.Position + Compass(k * 90f) * 8f;
                        from = Land(from.x, from.z) + Vector3.up * 0.05f;
                        if (!Inside.Fits(from) || WaterSurface.Depth(from) > 0f) continue;
                        yield return Put(from, k * 90f + 180f, 0.3f);
                        Fright();
                        for (float end = Now + 2.5f; Now < end && !told;) { told = Shown() == soft; yield return null; }
                    }
                    if (told) break;
                }
                Assert.IsTrue(told, "A sheep stands before somebody who has just frightened another one, and nobody says how to come nearer.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        // ---- the paper tags
        static object Tag => Inside.Get(Hud.Screen, "prompt");
        static VisualElement Paper => (VisualElement)Inside.Get(Tag, "tag");
        static bool Hangs { get { var a = (VisualElement)Inside.Get(Tag, "anchor"); return a.resolvedStyle.display != DisplayStyle.None && a.resolvedStyle.opacity > 0.5f; } }

        [UnityTest]
        public IEnumerator LookingUpDoesNotSendTheTagIntoTheCorner()
        {
            Settings.Hints = false;
            Settings.Notify();
            SandCastle castle = All<SandCastle>().First();
            Vector3 at = castle.Focus - castle.transform.forward * 1.2f;
            yield return Put(Land(at.x, at.z) + Vector3.up * 0.05f, castle.transform.eulerAngles.y);
            yield return Until(() => Interactor.Target == castle && Hangs, 15f, "the tag at the sand castle");
            yield return Real(0.5f);
            Assert.IsTrue(Hangs && Interactor.Target == castle);
            var anchor = (VisualElement)Inside.Get(Tag, "anchor");
            Vector2 corner = Page.worldBound.min;
            float Away() => Vector2.Distance(corner, Paper.worldBound.min);
            Assert.That(Away(), Is.GreaterThan(150f), "The paper began in the corner.");
            float start = Now, pitch = (float)Inside.Get(Cam.Rig, "m_Pitch");
            int outside = 0;
            float nearest = Away();
            do
            {
                Inside.Set(Cam.Rig, "m_Pitch", Mathf.Lerp(pitch, -45f, (Now - start) / 0.5f));
                Inside.Set(Cam.Rig, "m_Untouched", 0f);
                yield return null;
                if (anchor.resolvedStyle.display == DisplayStyle.None) continue;
                nearest = Mathf.Min(nearest, Away());
                if (Hangs && Interactor.Target == castle && OnPage(castle.Label).y > Page.worldBound.yMax + 70f) outside++;
            } while (Now - start < 1.1f);
            Assert.That(nearest, Is.GreaterThanOrEqualTo(150f), "The paper flew into the corner when looking up.");
            Assert.That(outside, Is.GreaterThan(2), "The spot never went well below the picture while the tag hung there.");
        }

        [UnityTest]
        public IEnumerator EachTagIsTiedToItsOwnThing()
        {
            object thing = Inside.Get(Tag, "thing");
            void Check(Interactable it)
            {
                Vector3 spot = it.Label;
                Inside.Do(thing, "Take", it, spot);
                object[] args = { spot, null };
                Bounds box = (Bounds)thing.GetType().GetMethod("Box").Invoke(thing, args);
                Assert.IsTrue(box.Contains(spot), $"{it.name}: {spot:F2} lies outside {box}.");
                Assert.That(Vector3.Distance(spot, (Vector3)args[1]), Is.LessThanOrEqualTo(0.6f), it.name);
            }

            Check(All<Seat>().Single(s => s.name.Contains("Pier Edge")));
            Home pip = Home.Named("home_pip");
            yield return Put(pip.transform.TransformPoint(pip.Floor) + Vector3.up * 0.05f);
            Check(All<SpinningTop>().Single());

            // One photograph next door used to take all the other threads.
            object[] photo = { new Color32[640 * 480], 640, 480, null, null };
            Inside.Class("PhotoAlbum").GetMethod("Keep").Invoke(null, photo);
            Home home = Home.Named("home_yours");
            yield return Put(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.05f);
            yield return Until(() => All<PhotoFrame>().Any(f => Inside.Get(f, "picture") is Renderer r && r.enabled), 8f, "one picture on the wall");
            var empty = All<PhotoFrame>().Where(f => f.Prompt == "Look at the empty frame").ToArray();
            Assert.IsNotEmpty(empty);
            foreach (PhotoFrame frame in empty) Check(frame);
        }

        /// <summary>A point of the world in points of the page, z its depth.</summary>
        static Vector3 OnPage(Vector3 p)
        {
            Vector3 v = Cam.Rig.Camera.WorldToViewportPoint(p);
            Rect all = Page.worldBound;
            return new Vector3(all.xMin + v.x * all.width, all.yMin + (1f - v.y) * all.height, v.z);
        }

        static Rect OnPage(Bounds box)
        {
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                Vector2 p = OnPage(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>What there is to see at the spot the tag talks about: the thing itself, of a large one only the part round that spot. An arrow has no body of
        /// its own, so the nearest thing beside it counts.</summary>
        static Bounds Body(Interactable it)
        {
            Vector3 spot = it.Label;
            var own = it.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();
            if (own.Length == 0 && it is CompassArrow && it.transform.parent != null) own = it.transform.parent.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.bounds.size.magnitude < 4f).OrderBy(r => r.bounds.SqrDistance(spot)).Take(1).ToArray();
            if (own.Length == 0) return new Bounds(spot, Vector3.one * 0.15f);
            Bounds all = own[0].bounds;
            foreach (Renderer r in own) all.Encapsulate(r.bounds);
            Vector3 on = all.ClosestPoint(spot);
            var part = new Bounds();
            part.SetMinMax(Vector3.Max(all.min, on - Vector3.one * 0.3f), Vector3.Min(all.max, on + Vector3.one * 0.3f));
            return part;
        }

        /// <summary>How much of the second one lies under the first, 0 to 1.</summary>
        static float Hidden(Rect paper, Rect what)
        {
            float w = Mathf.Min(paper.xMax, what.xMax) - Mathf.Max(paper.xMin, what.xMin), h = Mathf.Min(paper.yMax, what.yMax) - Mathf.Max(paper.yMin, what.yMin);
            return w <= 0f || h <= 0f ? 0f : w * h / Mathf.Max(what.width * what.height, 1f);
        }

        /// <summary>A head on the page, seen from the joint of the neck up.</summary>
        static Rect HeadOf(Transform neck) => OnPage(new Bounds(neck.position + Vector3.up * 0.18f, new Vector3(0.24f, 0.3f, 0.24f)));

        /// <summary>The tag of a kite in the grass, of a sand castle and of the arrow in the compass lay on the very thing it talked about.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator ATagDoesNotCoverWhatItTalksAbout()
        {
            Clock.Paused = true;
            Settings.Hints = false;
            Settings.Notify();
            var plaza = new Vector3(0f, 0f, -208f);
            var things = new List<Interactable>();
            things.AddRange(All<CompassArrow>());
            things.AddRange(All<SandCastle>().Take(1));
            things.AddRange(All<KiteLine>().OrderBy(k => k.transform.position.x).Take(1));
            things.AddRange(All<SwingSeat>().Take(1));
            things.AddRange(All<Curio>().Where(c => c.name.StartsWith("crystal")).OrderBy(c => c.transform.position.x).Take(1));
            things.AddRange(All<Chest>().OrderBy(c => c.name).Take(2));
            things.AddRange(All<Curio>().Where(c => Flat(c.transform.position, plaza) < 60f).GroupBy(c => c.Prompt).OrderBy(g => g.Key).Select(g => g.OrderBy(c => c.transform.position.x).First()).Take(10));
            int asked = 0;
            var bad = new List<string>();
            foreach (Interactable it in things)
                for (int k = 0; k < 6; k++)
                {
                    float far = Mathf.Min(it.Range * 0.6f, 1.3f);
                    Vector3 spot = it.Focus, from = spot + Compass(k * 60f) * far;
                    from = Boards(new Vector3(from.x, spot.y, from.z), out float deck) ? new Vector3(from.x, deck + 0.05f, from.z) : Land(from.x, from.z) + Vector3.up * 0.05f;
                    if (!Inside.Fits(from) || Mathf.Abs(from.y - spot.y) > 1.6f) continue;
                    yield return Put(from, k * 60f + 180f, 0.6f);
                    yield return Real(0.6f); // the interface has its own clock
                    if (Interactor.Target != it || !Hangs) continue;
                    Vector3 seen = OnPage(spot);
                    if (seen.z < 0.5f || !Page.worldBound.Contains(new Vector2(seen.x, seen.y))) continue;
                    asked++;
                    Rect paper = Paper.worldBound, body = OnPage(Body(it));
                    float covers = Hidden(paper, body), face = Hidden(paper, HeadOf(Me.Head));
                    Debug.Log($"ComfortTests: \"{it.Prompt}\" ({it.name}) from {k * 60} degrees: the tag covers {covers:P0} of it and {face:P0} of the explorer's head; paper {paper}, thing {body}");
                    if (covers > 0.2f) bad.Add($"\"{it.Prompt}\" covers {covers:P0} of {it.name}, seen from {k * 60} degrees");
                    if (face > 0.2f) bad.Add($"\"{it.Prompt}\" covers {face:P0} of the explorer's head, seen from {k * 60} degrees");
                    break;
                }
            Assert.That(asked, Is.GreaterThan(6), $"Only {asked} of {things.Count} things could be used, so this proves little.");
            Assert.That(string.Join("\n", bad), Is.Empty);
        }

        /// <summary>Whoever swung had "swing forward and back" across the whole body.</summary>
        [UnityTest]
        public IEnumerator TheTagAtTheSwingLeavesTheRiderInSight()
        {
            SwingSeat swing = Nearest<SwingSeat>(Island.Place("swing"));
            yield return Put(swing.transform.position - swing.transform.forward * 0.9f, swing.transform.eulerAngles.y);
            swing.Interact(Me);
            yield return Until(() => swing.Ridden, 3f, "the explorer to sit on the swing");
            Time.captureDeltaTime = 0f;
            try
            {
                yield return Real(0.6f); // the tag that asked them to sit down goes first
                yield return Until(() => Hangs, 12f, "the tag that says how to swing");
                yield return Real(0.5f);
                int pictures = 0;
                float worst = 0f;
                for (float end = Now + 2f; Now < end && Hangs; pictures++)
                {
                    Rect head = HeadOf(Me.Head), all = Rect.MinMaxRect(head.xMin, head.yMin, head.xMax, OnPage(Me.Position).y);
                    worst = Mathf.Max(worst, Hidden(Paper.worldBound, all));
                    yield return null;
                }
                Assert.That(pictures, Is.GreaterThan(10), "The tag was gone at once, so this proves nothing.");
                Assert.That(worst, Is.LessThan(0.15f), $"The tag covers {worst:P0} of the rider.");
            }
            finally { Time.captureDeltaTime = Step; }
        }

        /// <summary>In the first moments in a house the lens is still outside, and the tag of the table inside hung on the outer wall. A post that passes by is nothing to blink for.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ATagDoesNotHangOnAWallBeforeItsThing()
        {
            Clock.Paused = true;
            Settings.Hints = false;
            Settings.Notify();
            var plaza = new Vector3(0f, 0f, -208f);
            GameObject wall = null;
            int proved = 0;
            foreach (Curio it in All<Curio>().Where(c => Flat(c.transform.position, plaza) < 60f).OrderBy(c => c.name).ThenBy(c => c.transform.position.x))
            {
                if (proved >= 2) break;
                for (int k = 0; k < 8; k++)
                {
                    // the thing is ahead and to the right, so that the explorer does not stand before it
                    Quaternion way = Quaternion.Euler(0f, k * 45f, 0f);
                    Vector3 from = it.Focus - way * new Vector3(0.95f, 0f, 0.5f);
                    from = Land(from.x, from.z) + Vector3.up * 0.05f;
                    if (!Inside.Fits(from) || Mathf.Abs(from.y - it.transform.position.y) > 0.6f) continue;
                    Time.captureDeltaTime = Step;
                    yield return Put(from, k * 45f, 0.8f);
                    yield return Real(0.6f);
                    Transform lens = Cam.Rig.Camera.transform;
                    Vector3 spot = it.Focus, to = (lens.position - spot).normalized, eye = lens.position;
                    if (Interactor.Target != it || !Hangs || Physics.Linecast(spot + to * 0.7f, eye - to * 0.4f, 1, QueryTriggerInteraction.Ignore)) continue;
                    Vector3 tied = (Vector3)Inside.Get(Tag, "goal");
                    if (Vector3.Distance(tied, spot) > 1f) continue;
                    Time.captureDeltaTime = 0f;
                    void Wall()
                    {
                        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        wall.layer = 0;
                        wall.transform.SetPositionAndRotation(spot + to * 0.75f, Quaternion.LookRotation(to));
                        wall.transform.localScale = new Vector3(0.8f, 1.8f, 0.06f);
                        Physics.SyncTransforms();
                    }
                    bool AtIt() => Hangs && Vector3.Distance((Vector3)Inside.Get(Tag, "goal"), tied) < 0.3f;
                    Wall();
                    yield return Real(0.15f);
                    UnityEngine.Object.Destroy(wall);
                    for (float end = Now + 0.6f; Now < end;) { Assert.IsTrue(AtIt(), $"Something passed before the lens for a moment, and the tag of {it.name} left its thing."); yield return null; }
                    Wall();
                    yield return Real(1.2f);
                    if (Vector3.Distance(lens.position, eye) > 0.4f || Interactor.Target != it) { UnityEngine.Object.Destroy(wall); continue; } // the view has stepped aside
                    Assert.IsFalse(AtIt(), $"There is a wall before {it.name}, and its tag hangs on that.");
                    UnityEngine.Object.Destroy(wall);
                    yield return Until(AtIt, 3f, "the tag to come back when the wall is gone");
                    proved++;
                    break;
                }
            }
            Time.captureDeltaTime = Step;
            Assert.That(proved, Is.GreaterThan(0), "No thing was found that a wall can be put before, so this proves nothing.");
        }

        /// <summary>In a talk "Go on" stuck to the forehead of whoever had just spoken.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator InATalkTheTagStandsAtTheEdgeOfTheBubble()
        {
            Clock.Paused = true;
            Settings.Hints = false;
            Settings.Notify();
            int talks = 0;
            foreach (Villager who in All<Villager>().Where(v => v.isActiveAndEnabled && !v.name.Contains("kid")).OrderBy(v => v.name)) // Pip runs about
            {
                if (talks >= 3) break;
                object speech = Inside.Get(who, "Speech");
                Transform neck = Bank.Child(who.transform, "head");
                foreach (float turn in new[] { 0f, 35f, -35f, 70f, -70f })
                {
                    float yaw = who.transform.eulerAngles.y + turn;
                    Vector3 feet = who.transform.position, at = feet + Compass(yaw) * 1.4f;
                    at = Boards(new Vector3(at.x, feet.y, at.z), out float deck) ? new Vector3(at.x, deck + 0.05f, at.z) : Land(at.x, at.z) + Vector3.up * 0.05f;
                    if (!Inside.Fits(at) || WaterSurface.Depth(at) > 0.2f || Mathf.Abs(at.y - feet.y) > 1f) continue;
                    Time.captureDeltaTime = Step;
                    yield return Put(at, yaw + 180f, 0.6f);
                    speech.GetType().GetMethod("Say").Invoke(speech, new object[] { "Sit with me for a while. I know a story that you will like, and it is a long one.", null, Mention.You, false });
                    Time.captureDeltaTime = 0f;
                    var bubble = (VisualElement)Inside.Get(Inside.Get(Hud.Screen, "bubble"), "bubble");
                    float end = Now + 3f;
                    while (Now < end && !(Interactor.Target == who && Hangs && There(bubble))) yield return null;
                    if (Now >= end) continue; // from here somebody else or a thing is nearer
                    yield return Real(0.8f);
                    int pictures = 0;
                    for (end = Now + 1.5f; Now < end && Interactor.Target == who && Hangs && There(bubble); pictures++)
                    {
                        Rect paper = Paper.worldBound, words = bubble.worldBound;
                        string where = $"{who.name}, seen from {turn} degrees: the tag {paper}, the bubble {words}";
                        Assert.That(Hidden(paper, HeadOf(neck)), Is.LessThan(0.15f), "The tag lies on the face of " + where);
                        Assert.That(Hidden(paper, HeadOf(Me.Head)), Is.LessThan(0.15f), "The tag lies on the explorer's head. " + where);
                        Assert.That(Mathf.Abs(paper.yMin - words.yMax), Is.LessThan(45f), "The tag does not stand at the lower edge of the bubble. " + where);
                        Assert.That(Mathf.Max(paper.xMin - words.xMax, words.xMin - paper.xMax), Is.LessThan(45f), "The tag stands far beside the bubble. " + where);
                        yield return null;
                    }
                    if (pictures < 10) continue;
                    talks++;
                    break;
                }
            }
            Time.captureDeltaTime = Step;
            Assert.That(talks, Is.GreaterThan(1), "Hardly anybody could be talked to, so this proves nothing.");
        }
    }
}
