using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>The robots play the way a person does, with the stick and the buttons. When one of them is in trouble, so is a player.</summary>
    public sealed class RobotTests : PlayTest
    {
        /// <summary>Waits for a robot. On trouble its whole notebook is in the message.</summary>
        static IEnumerator Watch(Robot robot, float most)
        {
            float t = 0f;
            for (; t < most && !robot.Done; t += Time.deltaTime) yield return null;
            Assert.IsTrue(robot.Done, $"After {most:F0} s the robot was still busy with '{robot.Doing}'. {Where()}\n{robot.Log}");
            Assert.That(robot.Trouble, Is.Empty, $"The robot got into trouble. Its notes:\n{robot.Log}");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator ARobotWakesTheWindmillAndTheStones()
        {
            yield return Watch(JourneyBot.Begin("windmill,stones", false), 420f);
            foreach (Landmark l in new[] { Landmark.Windmill, Landmark.Stones })
            {
                Assert.IsTrue(Progress.IsAwake(l) && LandmarkSite.Of(l).IsAwake, $"The robot is content, but {l} still sleeps.\n{Robot.Playing.Log}");
                Assert.IsTrue(Progress.Found(l == Landmark.Windmill ? "windmill" : "stones"), $"{l} is awake, but its page in the journal is empty.");
            }
            yield return Until(() => Game.Playing, 30f, "the last film to end");
            yield return Safe(5f, "waking two landmarks");
        }

        /// <summary>Takes about a quarter of an hour of the game's time, so it only runs when it is asked for by name.</summary>
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator ARobotPlaysTheWholeJourneyOnFoot()
        {
            // a filter with only an assembly name counts as asking for every test in it, the explicit ones too
            if (Before > 0) Assert.Ignore("Not played among other tests. Ask for it with TestRun.Play(name: \"TheWholeJourney\").");
            yield return Watch(JourneyBot.Begin(), 3000f);
            Assert.IsTrue(Progress.AllAwake, $"Only {Progress.WokenCount} of six landmarks are awake.\n{Robot.Playing.Log}");
            Assert.IsTrue(Progress.Now.whaleAwake, $"The whale still sleeps.\n{Robot.Playing.Log}");
        }

        /// <summary>The way in that everybody takes: title, choice of the explorer, film, pier, journal, camera, pause, and once more after a restart.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator ARobotFindsItsWayThroughTheMenus()
        {
            System.Type bot = typeof(Progress).Assembly.GetType("Stillwind.MenuBot");
            if (bot == null) Assert.Ignore("This game has no MenuBot.");
            float music = Settings.Music;
            try
            {
                foreach (string part in new[] { "new", "again" })
                {
                    yield return Load(true);
                    Time.captureDeltaTime = 0f; // its fingers and the menus live on real time
                    Application.targetFrameRate = 60;
                    var robot = (Robot)bot.GetMethod("Begin").Invoke(null, new object[] { part });
                    for (float t = 0f; t < 240f && !robot.Done; t += Time.unscaledDeltaTime) yield return null;
                    Assert.IsTrue(robot.Done, $"After 240 s the robot was still busy with '{robot.Doing}' in part \"{part}\". {Where()}\n{robot.Log}");
                    Assert.That(robot.Trouble, Is.Empty, $"The robot got into trouble in part \"{part}\". Its notes:\n{robot.Log}");
                    Object.Destroy(robot.gameObject);
                    yield return Frames(2);
                }
            }
            finally { Settings.Music = music; }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator ARobotUsesTenKindsOfThings()
        {
            const string ten = "Chest,Door,Lantern,Pinwheel,Seat,WindChime,WellCrank,Telescope,Campfire,Curio";
            string[] kinds = ten.Split(',');
            foreach (string kind in kinds) Assert.That(TouchBot.Kinds(kind), Is.Not.Empty, $"There is no {kind} on the island any more. Put one back, or give this test another kind.");
            // one of each class: the first ten kinds of a class with many prompts would fill the whole list
            foreach (string kind in kinds)
            {
                TouchBot robot = TouchBot.Begin(kind, 0, 1);
                yield return Watch(robot, 60f);
                yield return Until(() => Game.Playing, 30f, $"the game to go on after the {kind}");
                Object.Destroy(robot.gameObject);
                yield return Frames(2);
                Assert.That(Me.State, Is.Not.EqualTo(MoveState.Attached), $"After the {kind} the player is not free. {Where()}");
            }
        }
    }
}
