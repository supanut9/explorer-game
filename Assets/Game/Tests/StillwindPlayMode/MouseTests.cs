using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace Stillwind
{
    /// <summary>Somebody who takes the mouse wherever there is something to click. All robots use the keys, so for a long time nobody had ever clicked.</summary>
    public sealed class MouseTests : PlayTest
    {
        Mouse mouse;
        Vector2 at;

        void Plug()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            mouse = InputSystem.AddDevice<Mouse>("The test's mouse");
            at = new Vector2(8f, 8f);
            Time.captureDeltaTime = 0f; // menus run by the clock on the wall
        }

        static VisualElement Page => All<UIDocument>().First(d => d.rootVisualElement != null).rootVisualElement;

        /// <summary>The thing of this kind with these words on it that can be seen now.</summary>
        static VisualElement Find(string kind, string words) => Page.Query<VisualElement>().ToList().FirstOrDefault(v =>
            v.GetType().Name == kind && Seen(v) && (words == null || v.Query<TextElement>().ToList().Any(t => t.text == words)));

        static bool Seen(VisualElement v)
        {
            if (v.worldBound.width < 2f || v.worldBound.height < 2f) return false;
            for (VisualElement p = v; p != null; p = p.parent) if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.opacity < 0.5f) return false;
            return true;
        }

        static Vector2 Pixel(VisualElement on, Vector2 p)
        {
            Rect all = on.panel.visualTree.worldBound;
            return new Vector2(p.x * Screen.width / all.width, Screen.height - p.y * Screen.height / all.height);
        }

        void Queue(Vector2 to, bool down)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = to, delta = to - at }.WithButton(MouseButton.Left, down));
            at = to;
        }

        IEnumerator Glide(Vector2 to, bool down = false)
        {
            Vector2 from = at;
            for (int i = 1; i <= 4; i++) { Queue(Vector2.Lerp(from, to, i / 4f), down); yield return null; }
            for (int i = 0; i < 3; i++) { Queue(to + Vector2.right * (2 - i), down); yield return null; } // a hand that comes to rest
            yield return null;
        }

        IEnumerator Click(VisualElement what, string name) { yield return Click(what, name, what?.worldBound.center ?? default); }

        IEnumerator Click(VisualElement what, string name, Vector2 place)
        {
            Assert.IsNotNull(what, $"There is no {name} to click on.");
            yield return Glide(Pixel(what, place));
            Queue(at, true);
            yield return Frames(2);
            Queue(at, false);
            yield return Frames(3);
        }

        /// <summary>The pointer's news needs a picture or two until it is there.</summary>
        IEnumerator Notices(VisualElement what, string name)
        {
            for (float end = Now + 0.6f; Now < end && !(bool)Inside.Get(what, "Lit");) yield return null;
            VisualElement top = what.panel.Pick(new Vector2(at.x * what.panel.visualTree.worldBound.width / Screen.width, (Screen.height - at.y) * what.panel.visualTree.worldBound.height / Screen.height));
            Assert.IsTrue((bool)Inside.Get(what, "Lit"), $"The mouse is on the {name}, and it does not notice. On top lies {(top == null ? "nothing" : top.GetType().Name + " " + string.Join(".", top.GetClasses()))}. Asleep {Inside.Get(what, "Asleep")}, page active {Inside.Get(Inside.Get(what, "Owner"), "Active")}.");
        }

        static VisualElement Part(VisualElement of, string name) => (VisualElement)Inside.Get(of, name);

        [UnityTest, Timeout(600000)]
        public IEnumerator TheTitleAndTheSettingsCanBeClicked()
        {
            int quality = Settings.Quality;
            bool picked = Settings.QualityChosen;
            float speed = Settings.LookSpeed;
            yield return Load(true);
            Plug();
            object root = All<UiRoot>().Single(), settings = Inside.Get(root, "settings");
            bool Open() => (bool)Inside.Get(settings, "Open");
            try
            {
                yield return Until(() => Find("HangingTag", "Settings") != null, 40f, "the tags to hang on their rope");
                yield return Real(2.5f); // they swing in one after the other
                VisualElement tag = Find("HangingTag", "Settings");
                yield return Glide(Pixel(tag, tag.worldBound.center));
                yield return Notices(tag, "tag \"Settings\"");
                yield return Click(tag, "tag \"Settings\"");
                yield return Until(Open, 5f, "the settings to open after a click");
                yield return Real(1f);

                // a choice: right arrow, left arrow, and the word itself
                VisualElement row = Find("InkChoice", "Picture quality");
                int was = Settings.Quality;
                yield return Click(row, "arrow to the right", Part(row, "more").worldBound.center);
                Assert.That(Settings.Quality, Is.EqualTo((was + 1) % 3), "A click on the right arrow does not go on.");
                yield return Click(row, "arrow to the left", Part(row, "less").worldBound.center);
                Assert.That(Settings.Quality, Is.EqualTo(was), "A click on the left arrow does not go back.");
                yield return Click(row, "word", Part(row, "word").worldBound.center);
                Assert.That(Settings.Quality, Is.EqualTo((was + 1) % 3), "A click on the word does not go on.");
                yield return Click(row, "arrow to the left", Part(row, "less").worldBound.center);

                VisualElement tick = Find("InkTick", "Bigger text");
                yield return Click(tick, "\"Bigger text\"");
                Assert.IsTrue(Comfort.LargeText, "A click does not make the text bigger.");
                yield return Real(0.5f);
                yield return Click(Find("InkTick", "Bigger text"), "\"Bigger text\"");
                Assert.IsFalse(Comfort.LargeText, "The second click does not take it back.");
                yield return Real(0.5f);

                // a slider follows the hand, also beyond its end
                VisualElement slider = Find("InkSlider", "Camera speed");
                Rect track = Part(slider, "track").worldBound;
                Vector2 Place(float t) => Pixel(slider, new Vector2(Mathf.LerpUnclamped(track.xMin + 12f, track.xMax - 12f, t), track.center.y));
                float Value() => (float)Inside.Get(slider, "Value");
                yield return Glide(Place(0.8f));
                Queue(at, true);
                yield return Frames(2);
                Assert.That(Value(), Is.EqualTo(0.8f).Within(0.04f), "The slider does not jump to the pointer.");
                yield return Glide(Place(0.3f), true);
                Assert.That(Value(), Is.EqualTo(0.3f).Within(0.04f), "The slider does not follow the pointer.");
                yield return Glide(Place(-0.4f), true);
                Assert.That(Value(), Is.EqualTo(0f).Within(0.001f), "The slider does not reach its end.");
                Queue(at, false);
                yield return Frames(3);
                yield return Glide(Place(0.6f));
                Assert.That(Value(), Is.EqualTo(0f).Within(0.001f), "The button has come up, and the slider still follows.");

                yield return Click(Find("InkButton", "Done"), "\"Done\"");
                yield return Until(() => !Open(), 5f, "the settings to close after a click");
                yield return Real(1f);
                yield return Click(Find("HangingTag", "ไทย"), "tag \"ไทย\"");
                Assert.That(Settings.Language, Is.EqualTo(1), "The tag \"ไทย\" does not change the language.");
                yield return Real(0.5f);
                yield return Click(Find("HangingTag", "English"), "tag \"English\"");
                Assert.That(Settings.Language, Is.EqualTo(0), "Nobody finds the way back to English with the mouse.");
                yield return Real(0.5f);

                yield return Click(Find("HangingTag", "New Game"), "tag \"New Game\"");
                yield return Until(() => Find("Spot", "The one in teal") != null, 10f, "the two explorers to stand on the pier");
                yield return Real(1.2f);
                yield return Click(Find("Spot", "The one in teal"), "explorer in teal");
                yield return Until(() => Game.Mode == GameMode.Film, 12f, "the journey to begin after a click on an explorer");
                Assert.That(Progress.Now.character, Is.EqualTo(1), "Somebody else goes on the journey than the one who was clicked on.");
            }
            finally
            {
                Settings.Quality = quality;
                Settings.QualityChosen = picked;
                Settings.LookSpeed = speed;
                Settings.Language = 0;
                Comfort.LargeText = false;
                Settings.Notify();
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ThePauseMenuTheJournalAndTheCameraCanBeClicked()
        {
            Progress.Load(new Progress.State { found = Journal.All.Take(12).Select(d => d.Id).ToList() });
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            object root = All<UiRoot>().Single(), book = Inside.Get(root, "journal"), photo = Inside.Get(root, "photo");
            int Spread() => (int)Inside.Get(book, "spread");
            bool Still() => (float)Inside.Get(book, "turning") < 0f;

            Inside.Do(root, "ToPause");
            yield return Until(() => Find("InkButton", "Journal") != null, 5f, "the pause menu");
            yield return Real(0.8f);
            yield return Glide(Pixel(Find("InkButton", "Journal"), Find("InkButton", "Journal").worldBound.center));
            yield return Notices(Find("InkButton", "Journal"), "row \"Journal\"");
            yield return Click(Find("InkButton", "Journal"), "\"Journal\"");
            yield return Until(() => Game.Mode == GameMode.Journal, 5f, "the journal to open after a click");
            yield return Real(1.5f);
            int first = Spread();
            yield return Click(Part2(book, "forth"), "corner to turn the page");
            yield return Until(() => Spread() == first + 1 && Still(), 6f, "the page to turn after a click on its corner");
            yield return Click(Part2(book, "back"), "corner to turn back");
            yield return Until(() => Spread() == first && Still(), 6f, "the page to turn back");
            var tabs = (Array)Inside.Get(book, "tabs");
            yield return Click((VisualElement)tabs.GetValue(tabs.Length - 1), "last tab");
            yield return Until(() => Spread() > first + 1 && Still(), 6f, "the book to open at a tab that was clicked on");

            Inside.Do(root, "ToPlay");
            yield return Real(1f);
            Inside.Do(root, "ToPause");
            yield return Real(1.2f);
            yield return Click(Find("InkButton", "Take a photo"), "\"Take a photo\"");
            yield return Until(() => Game.Mode == GameMode.Photo, 5f, "the camera to come out after a click");
            yield return Real(1.5f);
            Inside.Set(photo, "pointer", true); // what the journal key does here
            yield return Real(0.3f);
            VisualElement zoom = Find("InkSlider", "Zoom");
            Assert.IsNotNull(zoom, "There is no zoom to be seen.");
            Rect track = Part(zoom, "track").worldBound;
            yield return Click(zoom, "zoom", new Vector2(Mathf.Lerp(track.xMin + 12f, track.xMax - 12f, 0.7f), track.center.y));
            Assert.That((float)Inside.Get(zoom, "Value"), Is.EqualTo(0.7f).Within(0.05f), "The zoom does not follow a click.");
            yield return Click(Find("InkButton", "Close the camera"), "\"Close the camera\"");
            yield return Until(() => Game.Mode != GameMode.Photo, 8f, "the camera to be put away after a click");

            Inside.Do(root, "ToPause");
            yield return Real(1.2f);
            yield return Click(Find("InkButton", "Continue"), "\"Continue\"");
            yield return Until(() => Game.Mode == GameMode.Play, 5f, "the game to go on after a click");
        }

        /// <summary>Whoever landed on a tag in one jump found it dark until the next small movement. But a row that comes to a resting pointer by itself must stay dark.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator AJumpIsEnoughAndARestingMouseChoosesNothing()
        {
            yield return Load(true);
            Plug();
            object settings = Inside.Get(All<UiRoot>().Single(), "settings");
            bool Open() => (bool)Inside.Get(settings, "Open");
            yield return Until(() => Find("HangingTag", "Settings") != null, 40f, "the tags to hang on their rope");
            yield return Real(2.5f);
            VisualElement tag = Find("HangingTag", "Settings");
            Queue(at + Vector2.one, false);
            yield return Frames(3);
            Queue(Pixel(tag, tag.worldBound.center), false);
            yield return Frames(2);
            yield return Notices(tag, "tag \"Settings\"");

            yield return Click(tag, "tag \"Settings\"");
            yield return Until(Open, 5f, "the settings to open");
            yield return Real(1f);
            Vector2 row = Pixel(Find("InkTick", "Show tips"), Find("InkTick", "Show tips").worldBound.center);
            yield return Click(Find("InkButton", "Done"), "\"Done\"");
            yield return Until(() => !Open(), 5f, "the settings to close");
            yield return Glide(row);
            yield return Real(0.6f);
            Inside.Do(tag, "Choose"); // as with a key
            yield return Until(Open, 5f, "the settings to open again");
            yield return Real(1.2f);
            VisualElement under = Find("InkTick", "Show tips");
            Assert.IsFalse((bool)Inside.Get(under, "Lit"), "Nobody has touched the mouse, and the row that came to it is chosen.");
            Queue(at + Vector2.right, false);
            yield return Frames(2);
            yield return Notices(under, "row \"Show tips\"");
        }

        static VisualElement Part2(object of, string name) => (VisualElement)Inside.Get(of, name);

        /// <summary>Two fingers on a trackpad: strong at first, then dying away.</summary>
        IEnumerator Swipe(float notches, float seconds)
        {
            for (float t = 0f; t < seconds; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
            {
                float left = 1f - t / seconds;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at, scroll = new Vector2(0f, notches * left * left) });
                yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
            yield return Frames(2);
        }

        /// <summary>A wheel: one step in one picture, and nothing in the next.</summary>
        IEnumerator Notch(float way)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at, scroll = new Vector2(0f, way) });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
            yield return null;
        }

        /// <summary>With the same swipe the photo camera and the telescope went from one end to the other.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OneSwipeIsNotTheWholeZoom()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            object root = All<UiRoot>().Single(), photo = Inside.Get(root, "photo");
            Inside.Do(root, "ToPhoto");
            yield return Until(() => Game.Mode == GameMode.Photo, 5f, "the camera to come out");
            yield return Real(1.5f);
            object zoom = Inside.Get(photo, "zoom");
            float Zoom() => (float)Inside.Get(zoom, "Value");
            float before = Zoom();
            yield return Notch(1f);
            yield return Real(0.3f);
            Assert.That(Zoom() - before, Is.EqualTo(0.022f).Within(0.004f), "One notch of the wheel in front of the photo camera.");
            before = Zoom();
            yield return Swipe(4f, 0.4f);
            yield return Real(0.5f);
            Assert.That(Zoom() - before, Is.InRange(0.08f, 0.45f), "One swipe in front of the photo camera, as a share of the whole zoom.");
            Inside.Do(photo, "Leave");
            yield return Until(() => Game.Mode == GameMode.Play, 8f, "the camera to be put away");

            Telescope scope = All<Telescope>().OrderBy(s => Flat(s.transform.position, new Vector3(-5.4f, 0f, 93.8f))).First();
            Vector3 behind = scope.transform.position - scope.transform.forward * 1.1f;
            yield return Put(Land(behind.x, behind.z) + Vector3.up * 0.05f, scope.transform.eulerAngles.y, 1f);
            scope.Interact(Me);
            yield return Until(() => (bool)Inside.Get(scope, "looking"), 6f, "somebody to look through the telescope");
            yield return Real(1f);
            Inside.Set(scope, "goFov", 26f); // as wide as it goes
            yield return Swipe(4f, 0.4f);
            yield return Real(0.5f);
            Assert.That((float)Inside.Get(scope, "goFov"), Is.InRange(9f, 22f), "One swipe behind the telescope: it goes from 26 to 5.");
        }

        /// <summary>Since one swipe is one page, whoever turned a wheel on and on got one page as well, and so did somebody with five quick swipes.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RollingOnTurnsPageAfterPage()
        {
            Plug();
            object root = All<UiRoot>().Single(), book = Inside.Get(root, "journal");
            int Spread() => (int)Inside.Get(book, "spread");
            IEnumerator Lies() => Until(() => (float)Inside.Get(book, "turning") < 0f, 8f, "the page to lie still");
            Inside.Do(root, "ToJournal");
            yield return Until(() => Game.Mode == GameMode.Journal, 5f, "the journal to open");
            yield return Real(1.5f);
            for (int i = 0; i < 30 && Spread() > 0; i++) { yield return Swipe(3f, 0.5f); yield return Lies(); yield return Real(0.3f); }
            Assert.That(Spread(), Is.EqualTo(0), "It does not turn back to the first page.");
            for (int i = 0; i < 14; i++) { yield return Notch(-1f); yield return Real(0.13f); }
            yield return Lies();
            Assert.That(Spread(), Is.InRange(3, 7), "Fourteen notches of a wheel in about two seconds.");

            for (int i = 0; i < 30 && Spread() > 0; i++) { yield return Swipe(3f, 0.5f); yield return Lies(); yield return Real(0.3f); }
            for (int i = 0; i < 4; i++) { yield return Swipe(-3f, 0.6f); yield return Real(0.2f); }
            yield return Lies();
            Assert.That(Spread(), Is.EqualTo(4), "Four swipes, one after the other, in the same direction.");
        }

        /// <summary>Two fingers on a trackpad go on rolling for a second after they have left it. The camera flew from one end to the other, and the book turned four pages.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OneSwipeIsOneSwipe()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            object rig = Cam.Rig;
            float Zoom() => (float)Inside.Get(rig, "m_Zoom");

            float before = Zoom();
            yield return Notch(1f);
            yield return Real(0.4f);
            Assert.That(before / Zoom(), Is.EqualTo(Mathf.Exp(0.1f)).Within(0.02f), "One notch of the wheel does not bring the camera one step closer.");
            before = Zoom();
            for (int i = 0; i < 4; i++) yield return Notch(-1f);
            yield return Real(1f);
            Assert.That(Zoom() / before, Is.EqualTo(Mathf.Exp(0.4f)).Within(0.04f), "Four quick notches of a wheel are four steps.");
            Inside.Set(rig, "m_Zoom", 8f); // as far away as it goes, or it would stop at the near end by itself
            yield return Swipe(4f, 0.4f);
            yield return Real(0.5f);
            float most = 8f / Zoom();
            Assert.That(most, Is.GreaterThan(1.12f), "A swipe hardly moves the camera.");
            Assert.That(most, Is.LessThan(2.2f), $"One swipe brings the camera {most:F1} times closer.");

            object root = All<UiRoot>().Single(), book = Inside.Get(root, "journal");
            Inside.Do(root, "ToJournal");
            yield return Until(() => Game.Mode == GameMode.Journal, 5f, "the journal to open");
            yield return Real(1.5f);
            int first = (int)Inside.Get(book, "spread");
            yield return Swipe(-3f, 1.3f);
            yield return Until(() => (float)Inside.Get(book, "turning") < 0f, 6f, "the page to lie still");
            Assert.That((int)Inside.Get(book, "spread"), Is.EqualTo(first + 1), "One swipe should turn one page.");
            yield return Real(0.4f);
            yield return Swipe(3f, 1.3f);
            yield return Until(() => (float)Inside.Get(book, "turning") < 0f, 6f, "the page to lie still");
            Assert.That((int)Inside.Get(book, "spread"), Is.EqualTo(first), "The next swipe should turn it back.");
        }

        /// <summary>A click brings the window back to the front. That click is no throw, and a key that went up behind another window is up.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WhoComesBackToTheWindowDoesNothingByAccident()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            var keys = InputSystem.AddDevice<Keyboard>("The test's keyboard");
            // the engine's own message, so that it also shows whether the game listens to it
            MethodInfo tell = typeof(Application).GetMethod("InvokeFocusChanged", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(tell, "Unity has another way now to say which window is in front.");
            void Front(bool on) => tell.Invoke(null, new object[] { on });
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.LeftMeta));
            yield return Frames(3);
            Assert.That(GameInput.MoveValue.magnitude, Is.GreaterThan(0.5f), "The key W does nothing.");
            Front(false);
            Front(true); // both keys went up elsewhere, and nobody told the game
            yield return Frames(3);
            Assert.That(GameInput.MoveValue.magnitude, Is.LessThan(0.01f), "The explorer walks on although nobody holds a key.");

            Front(false);
            Front(true);
            Queue(at, true);
            yield return Frames(2);
            Assert.IsFalse(GameInput.UseHeld, "The click that brings the window back is taken for a throw.");
            yield return Real(0.6f);
            Assert.IsFalse(GameInput.UseHeld, "The button is still down from that click, and it is taken for a throw.");
            Queue(at, false);
            yield return Frames(2);
            Queue(at, true);
            yield return Frames(2);
            Assert.IsTrue(GameInput.UseHeld, "Afterwards the mouse button does nothing any more.");
            Queue(at, false);
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.E));
            yield return Frames(2);
            Assert.IsTrue(GameInput.InteractHeld, "Afterwards the key E does nothing any more.");
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(2);
        }

        /// <summary>On a Mac the Input System gives a quarter of the way the pointer goes. A real mouse is made up for, and what a robot says is taken at its word.</summary>
        [UnityTest]
        public IEnumerator AMouseOnAMacIsNotFourTimesTooSlow()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 0.5f);
            Plug();
            FieldInfo real = Inside.Class("GameInput").GetField("AnyMouse", BindingFlags.Static | BindingFlags.NonPublic);
            bool mac = Application.platform is RuntimePlatform.OSXEditor or RuntimePlatform.OSXPlayer;
            var turns = new float[2];
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    real.SetValue(null, i == 1);
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = at, delta = new Vector2(10f, 0f) });
                    yield return null;
                    turns[i] = GameInput.LookValue.x;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
                    yield return Frames(2);
                }
            }
            finally { real.SetValue(null, false); }
            Assert.That(turns[0], Is.EqualTo(0.5f).Within(0.001f), "The mouse of a robot is no longer taken at its word.");
            Assert.That(turns[1], Is.EqualTo(mac ? 2f : 0.5f).Within(0.001f), $"A real mouse on {Application.platform}.");
        }

        /// <summary>Unity says that a Mac gives a quarter of the way. The game looks for itself on the title page: here a hand moves the pointer, with as many pixels for each unit
        /// as an old screen has and a new one, for the whole way and for a quarter of it.</summary>
        [Test]
        public void TheGameFindsOutHowFarAMouseGoes([Values(1f, 2f, 4f, 8f)] float pixels)
        {
            FieldInfo Field(string name) => Inside.Class("GameInput").GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            string[] names = { "s_PointerWay", "s_MouseWay", "s_Points" };
            object[] before = names.Select(n => Field(n).GetValue(null)).ToArray();
            try
            {
                Field("s_PointerWay").SetValue(null, 0f);
                Field("s_MouseWay").SetValue(null, 0f);
                Field("s_Points").SetValue(null, pixels < 3f ? 4f : 1f); // it has to change its mind
                Inside.Call("GameInput", "Compared", 700f, 0f); // the pointer is put somewhere, and nobody moved the mouse
                float last = 0f;
                for (int pictures = 0; pictures < 60; pictures++)
                {
                    float way = 1f + pictures % 4;
                    Inside.Call("GameInput", "Compared", last * pixels, way); // the pointer comes one picture late
                    last = way;
                    if (pictures == 12) Assert.That(Field("s_Points").GetValue(null), Is.EqualTo(pixels < 3f ? 1f : 4f), "It does not know yet, and the first view will soon be turned.");
                }
                Assert.That(Field("s_Points").GetValue(null), Is.EqualTo(pixels < 3f ? 1f : 4f), $"The pointer goes {pixels} pixels for one unit of the mouse.");
            }
            finally { for (int i = 0; i < names.Length; i++) Field(names[i]).SetValue(null, before[i]); }
        }

        // ---- one hand on the mouse, and none on the keys
        void Press(MouseButton button, bool down) => InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(button, down));

        static bool Reads(string words) => Page.Query<TextElement>().ToList().Any(t => t.text == words && Seen(t));

        /// <summary>The journal with everything in it, open where the cards are.</summary>
        IEnumerator OpenBook()
        {
            Progress.Load(new Progress.State { found = Journal.All.Select(d => d.Id).ToList() });
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            object root = All<UiRoot>().Single(), book = Inside.Get(root, "journal");
            Inside.Do(root, "ToJournal");
            yield return Until(() => Game.Mode == GameMode.Journal, 5f, "the journal to open");
            yield return Real(1.2f);
            Inside.Set(book, "spread", 2);
            Inside.Do(book, "Settle", true);
            yield return Frames(4);
        }

        /// <summary>A click in the dark beside the book, with a finger that slips a little on the touch pad.</summary>
        IEnumerator ClickBesideTheBook()
        {
            VisualElement book = Part2(Inside.Get(All<UiRoot>().Single(), "journal"), "book");
            yield return Glide(Pixel(book, new Vector2(book.worldBound.xMin * 0.4f, book.worldBound.center.y)));
            Queue(at, true);
            yield return Frames(2);
            Queue(at + new Vector2(3f, -2f), true);
            yield return null;
            Queue(at, false);
            yield return Frames(3);
        }

        /// <summary>To a key in the line at the lower edge. On its way down the pointer crosses a card, and the line is written anew: so it looks twice.</summary>
        IEnumerator PointAt(string words, bool cap = false)
        {
            for (int i = 0; i < 2; i++)
            {
                VisualElement key = Find("KeyButton", words);
                Assert.IsNotNull(key, $"\"{words}\" at the lower edge is no button.");
                TextElement part = key.Query<TextElement>().ToList().First(t => t.ClassListContains("key") == cap);
                yield return Glide(Pixel(key, part.worldBound.center));
                yield return Real(0.12f);
            }
            Assert.IsTrue(Find("KeyButton", words).ClassListContains("lit"), $"\"{words}\" does not light up under the pointer.");
        }

        IEnumerator ClickKey(string words, bool cap = false)
        {
            yield return PointAt(words, cap);
            Queue(at, true);
            yield return Frames(2);
            Queue(at, false);
            yield return Frames(3);
        }

        static readonly string[] s_WaysOut = { "beside the book", "on the key", "on its words" };

        /// <summary>Somebody with one hand, and that one on the mouse, could open the journal and never close it: a click beside the book did nothing, and neither did one on "Esc close the book".</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheJournalClosesWithAClick([ValueSource(nameof(s_WaysOut))] string where)
        {
            yield return OpenBook();
            object journal = Inside.Get(All<UiRoot>().Single(), "journal");
            VisualElement book = Part2(journal, "book");
            var tabs = (Array)Inside.Get(journal, "tabs");
            Rect paper = book.worldBound, first = ((VisualElement)tabs.GetValue(0)).worldBound, second = ((VisualElement)tabs.GetValue(1)).worldBound;
            yield return Click(book, "cover", new Vector2(paper.center.x, paper.yMin + 10f));
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "A click on the cover closes the book.");
            yield return Click(book, "gap between two tabs", new Vector2(paper.xMax + 60f, (first.yMax + second.yMin) * 0.5f));
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "Whoever misses a tab by a hair closes the book.");
            if (where == "beside the book") yield return ClickBesideTheBook();
            else yield return ClickKey("close the book", where == "on the key");
            yield return Until(() => Game.Mode == GameMode.Play, 4f, $"the journal to close after a click {where}");
            yield return Frames(3);
            Assert.IsFalse(GameInput.UseHeld, "The click that closed the book goes on in the game.");
        }

        /// <summary>A double click, as from a desktop, took the card up and put it away again at once.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ACardHeldCloseGoesBackWithAClickAnywhere([Values("on the card", "beside it", "on the key")] string where)
        {
            yield return OpenBook();
            object view = Inside.Get(Inside.Get(All<UiRoot>().Single(), "journal"), "view");
            bool Close() => (bool)Inside.Get(view, "Open");
            VisualElement card = Find("EntryCard", null);
            yield return Click(card, "card in the journal");
            Assert.IsTrue(Close(), "A click on a card does not bring it closer.");
            Queue(at, true);
            yield return null;
            Queue(at, false);
            yield return Real(0.9f);
            Assert.IsTrue(Close(), "The second click of a double click puts the card away again.");
            VisualElement big = Part2(view, "card");
            if (where == "on the key") yield return ClickKey("put it back");
            else yield return Click(big, "enlarged card", where == "on the card" ? big.worldBound.center : new Vector2(big.worldBound.xMin - 60f, big.worldBound.center.y));
            yield return Real(0.4f);
            Assert.IsFalse(Close(), $"A click {where} does not put the card back.");
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "The same click closed the whole book.");
            yield return ClickBesideTheBook();
            yield return Until(() => Game.Mode == GameMode.Play, 4f, "the journal to close after the next click");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheKeysBelowTheBookAreButtons()
        {
            yield return OpenBook();
            object book = Inside.Get(All<UiRoot>().Single(), "journal"), view = Inside.Get(book, "view");
            int Spread() => (int)Inside.Get(book, "spread");
            bool Still() => (float)Inside.Get(book, "turning") < 0f;
            yield return ClickKey("turn the page");
            yield return Until(() => Spread() == 3 && Still(), 6f, "the page to turn after a click on \"turn the page\"");
            yield return ClickKey("map");
            yield return Until(() => Spread() == 0 && Still(), 6f, "the map after a click on \"map\"");
            Inside.Set(book, "spread", 2);
            Inside.Do(book, "Settle", true);
            yield return Frames(4);
            VisualElement card = Find("EntryCard", null);
            yield return Glide(Pixel(card, card.worldBound.center));
            yield return Until(() => Find("KeyButton", "look closer") != null, 2f, "the line to say how to look closer at the card under the pointer");
            yield return ClickKey("look closer");
            yield return Real(0.6f);
            Assert.IsTrue((bool)Inside.Get(view, "Open"), "A click on \"look closer\" brings no card closer.");
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal));
        }

        /// <summary>After the first click of a double click on "turn the page" the line below said something shorter and had moved, so the second one met whatever had come to lie under the pointer.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ADoubleClickOnTurnThePageOnlyTurnsPages([Values(0, 2, 7)] int from, [Values] bool large)
        {
            Comfort.LargeText = large;
            Settings.Notify();
            yield return OpenBook();
            object book = Inside.Get(All<UiRoot>().Single(), "journal");
            Inside.Set(book, "spread", from);
            Inside.Do(book, "Settle", true);
            yield return Frames(4);
            yield return Glide(new Vector2(Screen.width * 0.02f, Screen.height * 0.5f)); // off every card, so that the line has its usual words
            yield return Real(0.5f);
            VisualElement first = Find("KeyButton", "turn the page");
            Assert.IsNotNull(first, "There is no \"turn the page\" below the book.");
            float place = first.worldBound.xMin;
            yield return PointAt("turn the page");
            for (int i = 0; i < 2; i++)
            {
                Queue(at, true);
                yield return Real(0.05f);
                Queue(at, false);
                yield return Real(0.13f);
            }
            yield return Real(2.5f);
            Assert.That(Game.Mode, Is.EqualTo(GameMode.Journal), "The second of two quick clicks has closed the book.");
            Assert.That((int)Inside.Get(book, "spread"), Is.InRange(Mathf.Min(from + 1, 8), Mathf.Min(from + 2, 8)), "Two quick clicks have led to a strange page.");
            Assert.That(Find("KeyButton", "turn the page").worldBound.xMin, Is.EqualTo(place).Within(1.5f), "The first key below the book has moved away from under the pointer.");
        }

        static readonly string[] s_Lined = { "settings", "credits", "choice", "pause" };

        /// <summary>At the lower edge of every page stands which key does what. For a hand on the mouse each of them is a button.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheKeysAtTheLowerEdgeAreButtons([ValueSource(nameof(s_Lined))] string page)
        {
            string words = page == "settings" ? "done" : page == "credits" ? "close" : page == "choice" ? "back" : "continue";
            Func<bool> open;
            if (page == "pause")
            {
                yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
                Plug();
                Inside.Do(All<UiRoot>().Single(), "ToPause");
                open = () => Game.Mode == GameMode.Paused;
            }
            else
            {
                yield return Load(true);
                Plug();
                object root = All<UiRoot>().Single(), title = Inside.Get(root, "title"), sheet = page == "choice" ? Inside.Get(title, "choice") : Inside.Get(root, page);
                yield return Until(() => Find("HangingTag", "Settings") != null, 40f, "the tags to hang on their rope");
                yield return Real(2.5f);
                Inside.Do(title, page == "settings" ? "OpenSettings" : page == "credits" ? "OpenCredits" : "NewJourney");
                open = () => (bool)Inside.Get(sheet, "Open");
            }
            yield return Until(() => Find("KeyButton", words) != null, 8f, $"\"{words}\" at the lower edge to be a button");
            yield return Real(1.2f);
            yield return PointAt(words);
            Assert.IsTrue(open(), "It is enough to point at it, and the page goes.");
            yield return ClickKey(words);
            yield return Until(() => !open(), 4f, $"the page to go after a click on \"{words}\"");
        }

        /// <summary>The keys of the pause page still stood there when the settings lay on top, and two lines of words ran through each other.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OnlyThePageOnTopNamesItsKeys()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            Inside.Do(All<UiRoot>().Single(), "ToPause");
            yield return Real(1.2f);
            int Lines() => Page.Query<VisualElement>().ToList().Count(v => v.GetType().Name == "KeyLine" && Seen(v) && v.Query<TextElement>().ToList().Any(Seen));
            Assert.That(Lines(), Is.EqualTo(1), "The pause page has one line of keys.");
            yield return Click(Find("InkButton", "Settings"), "\"Settings\"");
            yield return Real(1.2f);
            Assert.That(Lines(), Is.EqualTo(1), "The settings lie on the pause page, and both name their keys at the same place.");
            yield return Click(Find("InkButton", "Done"), "\"Done\"");
            yield return Real(0.8f);
            Assert.IsTrue(Lines() == 1 && Reads("continue"), "The pause page has lost its line of keys.");
        }

        // ---- the photo camera
        /// <summary>There the mouse turns the view. Whoever clicked on the rows of the menu did it in vain, because only the long line of keys said how the pointer comes back.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheRightButtonBringsThePointerToThePhotoCamera()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            object root = All<UiRoot>().Single(), photo = Inside.Get(root, "photo");
            bool Pointer() => (bool)Inside.Get(photo, "Pointer");
            IEnumerator Right()
            {
                Press(MouseButton.Right, true);
                yield return Frames(2);
                Press(MouseButton.Right, false);
                yield return Real(0.3f);
            }
            Inside.Do(root, "ToPhoto");
            yield return Until(() => Game.Mode == GameMode.Photo, 5f, "the camera to come out");
            yield return Real(1.2f);
            Assert.IsTrue(Reads("use the mouse in the menu"), "Nothing on the screen says how to use the mouse in the menu.");
            Assert.IsFalse(Pointer(), "The camera comes out with a pointer, and the mouse turns nothing.");
            yield return Right();
            Assert.IsTrue(Pointer(), "The right button brings no pointer.");
            VisualElement look = Find("InkChoice", "Colours");
            int was = (int)Inside.Get(look, "Index");
            yield return Click(look, "arrow beside the colours", Part(look, "more").worldBound.center);
            Assert.That((int)Inside.Get(look, "Index"), Is.Not.EqualTo(was), "The pointer is there, and a click on a row does nothing.");
            yield return ClickKey("look around with the mouse");
            Assert.IsFalse(Pointer(), "A click on \"look around with the mouse\" does not give the mouse back to the view.");
            yield return Right();
            yield return ClickKey("close");
            yield return Until(() => Game.Mode == GameMode.Play, 8f, "the camera to be put away after a click on \"close\"");
        }

        /// <summary>A hidden window draws nothing, and then the end of a picture never comes.</summary>
        sealed class Ending : MonoBehaviour
        {
            public bool Came;
            IEnumerator Start() { yield return new WaitForEndOfFrame(); Came = true; }
        }

        static IEnumerator Draws()
        {
            var end = new GameObject("The end of a picture").AddComponent<Ending>();
            yield return Real(0.6f);
            bool came = end.Came;
            UnityEngine.Object.Destroy(end.gameObject);
            if (!came) Assert.Ignore("Nothing is drawn here, so nobody can take a photo.");
        }

        /// <summary>When no picture came out nothing happened and nobody said a word. broken: the computer gives no picture, or it never says that the picture is ready.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator APhotoThatFailsIsSaidAndHidesNothing([Values("no picture", "no end")] string broken)
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            object root = All<UiRoot>().Single(), photo = Inside.Get(root, "photo");
            Inside.Do(root, "ToPhoto");
            yield return Until(() => Game.Mode == GameMode.Photo, 5f, "the camera to come out");
            yield return Real(1.2f);
            if (broken == "no picture") yield return Draws();
            object usual = Inside.Get(photo, "capture");
            Inside.Set(photo, "capture", (Func<Texture2D>)(() => null));
            Inside.Do(photo, "Snap");
            if (broken == "no end") Inside.Set(photo, "film", (int)Inside.Get(photo, "film") + 1); // whoever waits for this picture waits for ever
            yield return Real(0.1f);
            yield return Until(() => !(bool)Inside.Get(photo, "shooting"), 3f, "the camera to give up");
            yield return Real(0.3f);
            Assert.That(Page.resolvedStyle.display, Is.Not.EqualTo(DisplayStyle.None), "The whole interface has stayed away.");
            Assert.IsTrue(Reads("The photo did not come out. Please try once more."), "Nobody says that there is no photo.");
            Assert.IsFalse(Sharpness.Current != null && (bool)Inside.Get(Sharpness.Current, "m_Fine"), "The world goes on being drawn as finely as for a photo.");
            Inside.Set(photo, "capture", usual);
            yield return Real(4.5f);
            Assert.IsFalse(Reads("The photo did not come out. Please try once more."), "The words never go.");
        }

        /// <summary>Space took a photo, and for more than a second there was only a pale card.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator APhotoIsSeenAsSoonAsItIsTaken()
        {
            yield return Put(Land(52f, -24f) + Vector3.up * 0.05f, 0f, 1f);
            Plug();
            var keys = InputSystem.AddDevice<Keyboard>("The test's keyboard");
            object root = All<UiRoot>().Single(), photo = Inside.Get(root, "photo"), print = Inside.Get(photo, "print");
            Inside.Do(root, "ToPhoto");
            yield return Until(() => Game.Mode == GameMode.Photo, 5f, "the camera to come out");
            yield return Real(1.2f);
            yield return Draws();
            VisualElement card = Part2(print, "card"), picture = Part2(print, "picture"), pale = Part2(print, "pale");
            bool There() => Seen(card) && pale.resolvedStyle.opacity < 0.6f && picture.resolvedStyle.backgroundImage.texture != null;
            float from = Now;
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            while (!There() && Now - from < 4f) yield return null;
            Assert.That(Now - from, Is.LessThan(0.7f), "Nobody can see yet that a photo was taken.");
            yield return Until(() => pale.resolvedStyle.opacity < 0.02f, 1.2f, "the photo to have its full colours");
        }
    }
}
