using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>What was done on the island is still there tomorrow, and nothing on the disk can break the game.</summary>
    public sealed class SaveTests : PlayTest
    {
        string SaveFile => Path.Combine(Folder, "stillwind-save.json");

        /// <summary>A journey well under way, standing on the square in the evening of the third day.</summary>
        IEnumerator LiveALittle()
        {
            Progress.Wake(Landmark.Windmill);
            Progress.Wake(Landmark.Stones);
            Progress.WakeWhale();
            foreach (string id in new[] { "windmill", "stones", "village", "whale" }) Progress.Discover(id);
            Progress.Set("chest_test");
            Clock.Day = 3;
            Clock.Hour = 17.25f;
            yield return Put(Land(75f, 9f), 40f, 1.5f);
        }

        [UnityTest]
        public IEnumerator SavingAndLoadingBringsEverythingBack()
        {
            yield return LiveALittle();
            Vector3 stood = Me.Position;
            SaveSystem.Save();
            string before = JsonUtility.ToJson(Progress.Now, true);
            float hour = Clock.Hour;
            Assert.IsTrue(SaveSystem.Exists, "SaveSystem.Save wrote no file.");

            // another life altogether
            Progress.Clear();
            Clock.Day = 9;
            Clock.Hour = 3f;
            yield return Put(Land(26f, 214f), 0f, 1f);
            Assert.IsFalse(LandmarkSite.Of(Landmark.Windmill).IsAwake, "Progress.Clear has to put the windmill back to sleep.");

            Assert.IsTrue(SaveSystem.Load(), "The save that was just written cannot be read.");
            Assert.That(JsonUtility.ToJson(Progress.Now, true), Is.EqualTo(before), "Progress is not what it was when it was saved. Is a new field of Progress.State missing from the file, or changed while loading?");
            Assert.That(Clock.Day, Is.EqualTo(3), "The day of the journey was not saved.");
            Assert.That(Clock.Hour, Is.EqualTo(hour).Within(0.01f), "The hour of the day was not saved.");
            Inside.GoOn();
            yield return Seconds(1f);
            foreach (Landmark l in new[] { Landmark.Windmill, Landmark.Stones }) Assert.IsTrue(LandmarkSite.Of(l).IsAwake, $"{l} was awake when the journey was saved and sleeps after loading.");
            foreach (Landmark l in new[] { Landmark.Sluice, Landmark.GiantTree, Landmark.Lighthouse, Landmark.SummitBell }) Assert.IsFalse(LandmarkSite.Of(l).IsAwake, $"{l} slept when the journey was saved and is awake after loading.");
            Assert.That(SkyWhale.Current.Now, Is.Not.EqualTo(SkyWhale.Doing.Asleep), "The whale was awake when the journey was saved and sleeps after loading.");
            Assert.That(Vector3.Distance(stood, Me.Position), Is.LessThan(0.6f), $"The journey was saved at {stood:F1} and goes on somewhere else. {Where()}");
            Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"After loading the player should stand where they stood. {Where()}");
        }

        /// <summary>The journey is written down in the moment in which the whale wakes, and the film takes most of a minute. Whoever quits before its
        /// page is in the book, or loses the power, still gets to see the ending.</summary>
        [UnityTest]
        public IEnumerator AnEndingThatWasCutOffComesAgain()
        {
            yield return Put(Land(75f, 9f), 40f, 1.5f);
            Progress.Now.woken.Clear();
            for (int i = 0; i < 6; i++) Progress.Now.woken.Add(i);
            Progress.WakeWhale();
            SaveSystem.Save();
            Progress.Clear();
            yield return Seconds(0.5f);
            Assert.IsTrue(SaveSystem.Load(), "The save that was just written cannot be read.");
            Inside.GoOn();
            yield return Seconds(1f);
            Assert.IsTrue(Progress.AllAwake, "The six places have to stay awake.");
            Assert.That(SkyWhale.Current.Now, Is.EqualTo(SkyWhale.Doing.Asleep), "The game was closed during the ending, and the whale just swims about afterwards: nobody will ever see it wake.");

            // once its page is written it has been seen
            Progress.WakeWhale();
            Progress.Discover("whale");
            SaveSystem.Save();
            Progress.Clear();
            yield return Seconds(0.5f);
            Assert.IsTrue(SaveSystem.Load(), "The save that was just written cannot be read.");
            Inside.GoOn();
            yield return Seconds(1f);
            Assert.That(SkyWhale.Current.Now, Is.Not.EqualTo(SkyWhale.Doing.Asleep), "The ending was seen, and the whale sleeps again after loading.");
        }

        [UnityTest]
        public IEnumerator ASaveMadeInTheAirRemembersTheLastSolidGround()
        {
            yield return Put(Land(75f, 9f), 0f, 1.5f);
            Vector3 stood = Me.Position;
            SaveSystem.Save();
            Me.Teleport(stood + new Vector3(60f, 70f, 0f), 0f);
            yield return Seconds(0.5f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Air), $"70 m up the player should be falling. {Where()}");
            SaveSystem.Save();
            Assert.That(Vector3.Distance(Progress.Now.position, stood), Is.LessThan(2f), $"A save made while falling should keep the last solid spot {stood:F1}, not {Progress.Now.position:F1}.");
        }

        /// <summary>Far out in the rowboat somebody stood up for a moment, and that was kept as solid ground. The next time they stood in the middle of the sea, because the
        /// boat is back at its mooring by then.</summary>
        [UnityTest]
        public IEnumerator WhoeverStoodInARowboatDoesNotWakeUpInTheSea()
        {
            yield return Put(Land(75f, 9f), 0f, 1.5f);
            Vector3 stood = Me.Position;
            SaveSystem.Save(); // looks for safe ground at once, however fast the computer is
            int boats = 0;
            foreach (Rowboat boat in All<Rowboat>().Where(b => b.isActiveAndEnabled).OrderBy(b => b.transform.position.x))
            {
                // In the middle of the boat, on its boards.
                Vector3 seat = boat.transform.TransformPoint((Vector3)Inside.Get(boat, "bench"));
                yield return Put(seat + Vector3.up * 0.4f, boat.transform.eulerAngles.y, 1.5f);
                if (Me.State != MoveState.Ground || Flat(Me.Position, boat.transform.position) > 1.5f) continue;
                boats++;
                SaveSystem.Save();
                Assert.That(Vector3.Distance(Progress.Now.position, stood), Is.LessThan(2f), $"The game would go on in {boat.name} at {Progress.Now.position:F1}, wherever that boat is by then.");
            }
            Assert.That(boats, Is.GreaterThan(0), $"Nobody can stand in a rowboat, so this proves nothing. {Where()}");
        }

        static readonly string[] s_Damage = { "empty", "one bracket", "cut in the middle", "not JSON", "a list", "no version", "zeros" };

        [UnityTest]
        public IEnumerator ADamagedSaveIsPutAsideAndNothingElseHappens([ValueSource(nameof(s_Damage))] string damage)
        {
            string whole = BeginningTests.Paper(new Progress.State { hour = 12f }, 2), text = damage switch
            {
                "empty" => "",
                "one bracket" => "{",
                "cut in the middle" => whole.Substring(0, whole.Length / 2),
                "not JSON" => "The wind ate this file.",
                "a list" => "[1, 2, 3]",
                "no version" => whole.Replace("\"version\":1,", ""),
                _ => new string('\0', 400) // what a power cut leaves behind
            };
            File.WriteAllText(SaveFile, text);
            Progress.Set("still_here");

            Assert.IsFalse(SaveSystem.Load(), $"A save that is {damage} was read as if it were a journey.");
            Assert.IsTrue(Progress.Has("still_here"), "A save that cannot be read must not touch the journey in memory.");
            Assert.IsFalse(SaveSystem.Exists, "The damaged save is still in its place, so the title goes on offering it.");
            string[] aside = Directory.GetFiles(Folder, "stillwind-save.damaged-*.json");
            Assert.That(aside, Has.Length.EqualTo(1), "A damaged save has to be put aside, never thrown away.");
            Assert.That(File.ReadAllText(aside[0]), Is.EqualTo(text), "The save that was put aside is not the same any more.");

            // and life goes on
            SaveSystem.Save();
            Assert.IsTrue(SaveSystem.Exists && SaveSystem.Load(), "After a damaged save the next one cannot be written or read.");
            Assert.IsTrue(Progress.Has("still_here"), "The save written after a damaged one is not complete.");
            yield break;
        }

        [UnityTest]
        public IEnumerator ASaveFromANewerGameIsKeptForIt()
        {
            string text = BeginningTests.Paper(new Progress.State(), 2).Replace("\"version\":1", "\"version\":99");
            File.WriteAllText(SaveFile, text);
            Assert.IsFalse(SaveSystem.Load(), "A save of version 99 was read by a game that cannot know what is in it.");
            string[] aside = Directory.GetFiles(Folder, "stillwind-save.newer-*.json");
            Assert.That(aside, Has.Length.EqualTo(1), "A save from a newer game has to be put aside, never thrown away.");
            Assert.That(File.ReadAllText(aside[0]), Is.EqualTo(text), "The save that was put aside is not the same any more.");
            yield break;
        }

        [UnityTest]
        public IEnumerator ASaveThatWasInterruptedBetweenWritingAndSwappingIsFound()
        {
            File.WriteAllText(SaveFile + ".tmp", BeginningTests.Paper(new Progress.State { hour = 12f, flags = { "survived" } }, 4));
            Assert.IsTrue(SaveSystem.Exists, "The game was stopped after the new save was written and before it got its name. The title has to offer it.");
            Assert.IsTrue(SaveSystem.Load(), "The save that never got its name cannot be read.");
            Assert.IsTrue(Progress.Has("survived") && Clock.Day == 4, "The save that never got its name was not read completely.");
            yield break;
        }

        [UnityTest]
        public IEnumerator SavingTwiceInARowKeepsTheLaterState()
        {
            for (int i = 0; i < 20; i++) { Progress.Now.yaw = i; Clock.Day = i + 1; SaveSystem.Save(); }
            Progress.Set("last");
            SaveSystem.Save();
            Assert.IsTrue(SaveSystem.Exists && SaveSystem.Load(), "After twenty quick saves the file cannot be read.");
            Assert.IsTrue(Progress.Has("last") && Clock.Day == 20, $"An older save landed on top of a newer one: day {Clock.Day} instead of 20.");
            Assert.That(Directory.GetFiles(Folder, "*.tmp"), Is.Empty, "Saving left unfinished files behind.");
            yield break;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ANewJourneyForgetsTheOldOne()
        {
            foreach (Landmark l in System.Enum.GetValues(typeof(Landmark))) Progress.Wake(l);
            Progress.WakeWhale();
            foreach (Discovery d in Journal.All) Progress.Discover(d.Id);
            Progress.Set("fox_friend");
            Progress.Set("first_aurora_shown"); // or the first night after the bell drives the rain away for its lights
            WeatherDirector.Current.StartRain(600f, 0.5f);
            Clock.Day = 6;
            Clock.Hour = 22f;

            // one chest opened by hand, and the nearest doors standing open
            Chest chest = null;
            Vector3 feet = default;
            foreach (Chest c in All<Chest>().Where(c => c.Available)) if (PlaceTests.Beside(c, out feet)) { chest = c; break; }
            Assert.IsNotNull(chest, "No chest with room to stand beside it was found.");
            yield return Put(feet);
            chest.Interact(Me);
            yield return Until(() => Progress.Now.flags.Any(f => f.StartsWith("chest_")), 8f, $"the chest '{chest.name}' at {chest.transform.position:F0} to open");
            Door door = Nearest<Door>(Land(2f, -200f));
            yield return Put(door.Focus + (Land(2f, -200f) - door.Focus).normalized * 3f + Vector3.up);
            door.Open(500f);
            yield return Seconds(6f);
            Assert.IsTrue(door.IsOpen, $"The door of '{door.name}' closed by itself after 6 of 500 s.");
            Assert.That(Weather.Rain, Is.GreaterThan(0.2f), "It should be raining by now.");
            Assert.That(Island.RiverFill, Is.GreaterThan(0f), "The lake gate is open, and the river is still dry.");
            SaveSystem.Save();

            Inside.NewJourney(0);
            Progress.State s = Progress.Now;
            Assert.That(s.woken.Count + s.flags.Count + s.found.Count, Is.Zero, $"The new book is not empty: landmarks {s.woken.Count}, flags {string.Join(",", s.flags)}, entries {string.Join(",", s.found)}.");
            Assert.IsFalse(s.whaleAwake, "The whale is still awake in the new book.");
            Assert.That(Directory.GetFiles(Folder, "stillwind-save.before-*.json"), Has.Length.EqualTo(1), "The earlier journey has to be put away under another name.");
            yield return Seconds(1f);

            Assert.That(Clock.Day, Is.EqualTo(1), "A new journey begins on the first day.");
            Assert.That(Clock.Hour, Is.EqualTo(9.2f).Within(0.2f), "A new journey begins at 9.2 h.");
            foreach (Landmark l in System.Enum.GetValues(typeof(Landmark))) Assert.IsFalse(LandmarkSite.Of(l).IsAwake, $"{l} is still awake in the new journey.");
            SkyWhale whale = SkyWhale.Current;
            Assert.That(whale.Now, Is.EqualTo(SkyWhale.Doing.Asleep), "The whale is still awake in the new journey.");
            Assert.That(Vector3.Distance(whale.Flight.Position, whale.sleepsAt), Is.LessThan(3f), $"The whale sleeps at {whale.Flight.Position:F0}, not in its shell at {whale.sleepsAt:F0}.");
            Assert.That(Island.RiverFill, Is.LessThan(0.02f), "The river is still full, although nobody has opened the lake gate.");
            Assert.That(Wind.Strength, Is.LessThan(0.35f), "The wind is still up, although nobody has woken anything.");
            Assert.That(new[] { Weather.Rain, Weather.Snowfall, Weather.Wetness, Weather.SnowCover, Weather.Aurora, Weather.Rainbow }.Max(), Is.LessThan(0.1f),
                $"The weather of the old journey goes on: rain {Weather.Rain:F2}, snow {Weather.Snowfall:F2}, wet {Weather.Wetness:F2}, snow cover {Weather.SnowCover:F2}, aurora {Weather.Aurora:F2}, rainbow {Weather.Rainbow:F2}.");
            Assert.IsFalse(door.IsOpen, $"The door of '{door.name}' is still open.");
            Assert.That(chest.Prompt, Is.EqualTo("Open the chest"), $"The chest '{chest.name}' is still open.");
            Fox fox = WildlifeSystem.Current.Fox;
            if (fox != null && fox.Present) Assert.IsFalse(fox.IsFriend, "The fox is still the friend of somebody it has never met.");
        }

        /// <summary>Files from before the game could choose a quality by itself do not say who has chosen it. High was always somebody's own wish.</summary>
        [UnityTest]
        public IEnumerator WhoeverHadPickedHighKeepsItAfterAnUpdate([Values(0, 1, 2)] int quality)
        {
            bool quiet = SaveSystem.Quiet, picked = Settings.QualityChosen;
            int was = Settings.Quality, language = Settings.Language;
            string file = Path.Combine(Folder, "stillwind-settings.json");
            try
            {
                Settings.Quality = quality;
                Settings.QualityChosen = true;
                SaveSystem.Quiet = false;
                Inside.Call("SaveSystem", "SaveSettings");
                Inside.Call("SaveSystem", "Flush");
                string text = File.ReadAllText(file), old = System.Text.RegularExpressions.Regex.Replace(text, "\\s*\"qualityChosen\": (true|false),?", "");
                Assert.That(old, Is.Not.EqualTo(text), "The file does not say who chose the quality, so this proves nothing.");
                File.WriteAllText(file, old);
                Settings.Quality = 1;
                Settings.QualityChosen = false;
                Inside.Call("SaveSystem", "LoadSettings");
                Assert.That(Settings.Quality, Is.EqualTo(quality), "The quality of the older file was not taken over.");
                Assert.That(Settings.QualityChosen, Is.EqualTo(quality != 1), "Medium is where everybody starts, but in those days nobody had High or Low without having picked it.");
            }
            finally
            {
                SaveSystem.Quiet = quiet;
                Settings.Quality = was;
                Settings.QualityChosen = picked;
                Settings.Language = language;
                Settings.Notify();
            }
            yield break;
        }

        /// <summary>On one hot afternoon the game took the light picture by itself, and from then on it stayed so for ever. Now it tries again, once.</summary>
        [UnityTest]
        public IEnumerator ALightPictureIsTriedAgainOnce()
        {
            bool quiet = SaveSystem.Quiet, picked = Settings.QualityChosen;
            int was = Settings.Quality, light = Settings.Lightened, language = Settings.Language;
            void Again(int quality, int lightened, bool chosen)
            {
                Settings.Quality = quality;
                Settings.Lightened = lightened;
                Settings.QualityChosen = chosen;
                SaveSystem.Quiet = false;
                Inside.Call("SaveSystem", "SaveSettings");
                Inside.Call("SaveSystem", "Flush");
                Settings.Quality = 2;
                Settings.Lightened = 0;
                Settings.QualityChosen = !chosen;
                Inside.Call("SaveSystem", "LoadSettings");
                Assert.That(Settings.QualityChosen, Is.EqualTo(chosen), $"Who chose quality {quality}?");
            }
            try
            {
                Again(0, 1, false);
                Assert.That(Settings.Quality, Is.EqualTo(1), "After one slow afternoon the picture stays light for ever.");
                Assert.That(Settings.Lightened, Is.EqualTo(1), "The game forgets that it had to help, and tries again every day.");
                Again(0, 2, false);
                Assert.That(Settings.Quality, Is.EqualTo(0), "Twice in a row it was too much for this computer, and the game still begins with the heavy picture.");
                // for two days the game took the light picture without counting it
                Again(0, 0, false);
                string file = Path.Combine(Folder, "stillwind-settings.json"), text = File.ReadAllText(file), old = System.Text.RegularExpressions.Regex.Replace(text, ",?\\s*\"lightened\": 0", "");
                Assert.That(old, Is.Not.EqualTo(text), "The file does not say how often the game had to help, so this proves nothing.");
                File.WriteAllText(file, old);
                Settings.Quality = 2;
                Settings.Lightened = 0;
                Inside.Call("SaveSystem", "LoadSettings");
                Assert.That((Settings.Quality, Settings.Lightened, Settings.QualityChosen), Is.EqualTo((1, 1, false)), "A light picture that nobody had picked stays for ever.");
                foreach (int quality in new[] { 0, 1, 2 })
                    foreach (int light1 in new[] { 0, 1, 2 })
                    {
                        Again(quality, light1, true);
                        Assert.That(Settings.Quality, Is.EqualTo(quality), $"Somebody picked quality {quality}, and next time they have another one.");
                    }
            }
            finally
            {
                SaveSystem.Quiet = quiet;
                Settings.Quality = was;
                Settings.QualityChosen = picked;
                Settings.Lightened = light;
                Settings.Language = language;
                Settings.Notify();
            }
            yield break;
        }

        /// <summary>A mouse on a Mac turned the view four times too slowly. Whoever had made up for that would now be whirled round.</summary>
        [UnityTest]
        public IEnumerator ACameraMadeFastForASlowMouseIsNotFourTimesAsFastNow()
        {
            bool quiet = SaveSystem.Quiet;
            float speed = Settings.LookSpeed;
            int language = Settings.Language;
            string file = Path.Combine(Folder, "stillwind-settings.json");
            try
            {
                Settings.LookSpeed = 2.5f;
                SaveSystem.Quiet = false;
                Inside.Call("SaveSystem", "SaveSettings");
                Inside.Call("SaveSystem", "Flush");
                Settings.LookSpeed = 1f;
                Inside.Call("SaveSystem", "LoadSettings");
                Assert.That(Settings.LookSpeed, Is.EqualTo(2.5f).Within(0.001f), "Whoever chooses a fast camera now has a slow one after starting again.");
                string text = File.ReadAllText(file), old = System.Text.RegularExpressions.Regex.Replace(text, ",?\\s*\"mouse\": 1", "");
                Assert.That(old, Is.Not.EqualTo(text), "The file does not say from which time it is, so this proves nothing.");
                File.WriteAllText(file, old);
                Inside.Call("SaveSystem", "LoadSettings");
                bool mac = Application.platform is RuntimePlatform.OSXEditor or RuntimePlatform.OSXPlayer;
                Assert.That(Settings.LookSpeed, Is.EqualTo(mac ? 1f : 2.5f).Within(0.001f), "The speed from an older file.");
            }
            finally
            {
                SaveSystem.Quiet = quiet;
                Settings.LookSpeed = speed;
                Settings.Language = language;
                Settings.Notify();
            }
            yield break;
        }

        /// <summary>Next time the game chose the picture quality again, and the slowest turn of the head was twice as fast.</summary>
        [UnityTest]
        public IEnumerator TheGameRemembersWhoChoseThePictureQualityAndHowSlowlyToLookAround([Values(true, false)] bool chosen)
        {
            bool quiet = SaveSystem.Quiet, picked = Settings.QualityChosen;
            float speed = Settings.LookSpeed;
            int language = Settings.Language;
            try
            {
                Settings.QualityChosen = chosen;
                Settings.LookSpeed = 0.1f;
                SaveSystem.Quiet = false;
                Inside.Call("SaveSystem", "SaveSettings");
                Inside.Call("SaveSystem", "Flush");
                Assert.IsTrue(File.Exists(Path.Combine(Folder, "stillwind-settings.json")), "The settings were never written down.");

                Settings.QualityChosen = !chosen;
                Settings.LookSpeed = 1f;
                Inside.Call("SaveSystem", "LoadSettings");
                Assert.That(Settings.QualityChosen, Is.EqualTo(chosen), chosen
                    ? "The game can change the picture quality although the player chose it."
                    : "The game thinks the player chose the picture quality and will no longer help a slow computer.");
                Assert.That(Settings.LookSpeed, Is.EqualTo(0.1f).Within(0.0001f), "Whoever chose the slowest turn of the head looks round faster after starting again.");
            }
            finally
            {
                SaveSystem.Quiet = quiet;
                Settings.QualityChosen = picked;
                Settings.LookSpeed = speed;
                Settings.Language = language;
                Settings.Notify();
            }
            yield break;
        }
    }
}
