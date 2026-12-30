using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The sums behind the hour of the day and the wind.</summary>
    public sealed class TimeTests
    {
        float hour, strength;
        Vector2 scroll;

        [SetUp] public void Remember() { hour = Clock.Hour; strength = Wind.Strength; scroll = Wind.Scroll; }

        [TearDown]
        public void Restore()
        {
            Clock.Hour = hour;
            Wind.Strength = strength;
            Wind.Scroll = scroll;
            Wind.Bind(Island.Data == null ? null : Island.Data.gustBytes);
        }

        [Test]
        public void AForgottenGameLetsTheDisplaySleep()
        {
            Assert.IsTrue(DisplayCare.MayRest(GameMode.Title, 150f), "Nobody has touched the title for minutes.");
            Assert.IsTrue(DisplayCare.MayRest(GameMode.Paused, 150f), "The pause menu has been left alone.");
            Assert.IsFalse(DisplayCare.MayRest(GameMode.Paused, 30f), "Somebody is reading the menu.");
            Assert.IsFalse(DisplayCare.MayRest(GameMode.Play, 600f), "Somebody sits on a bench and looks at the stars.");
            Assert.IsFalse(DisplayCare.MayRest(GameMode.Film, 150f), "Nobody presses a key during a film.");
            Assert.IsTrue(DisplayCare.MayRest(GameMode.Play, 3600f), "The player has left the house.");
        }

        [Test]
        public void TheLightChangesWithoutJumpsAllDayAndOverMidnight()
        {
            const int steps = 4800; // 18 seconds of island time each
            Clock.Hour = 24f - 24f / steps;
            float day = Clock.Daylight, gold = Clock.Golden;
            for (int i = 0; i < steps; i++)
            {
                Clock.Hour = 24f * i / steps;
                Assert.That(Clock.Daylight, Is.EqualTo(day).Within(0.004f), $"Daylight jumps from {day:F3} to {Clock.Daylight:F3} at {Clock.Hour:F2} h.");
                Assert.That(Clock.Golden, Is.EqualTo(gold).Within(0.004f), $"Golden jumps from {gold:F3} to {Clock.Golden:F3} at {Clock.Hour:F2} h.");
                Assert.That(Clock.Daylight, Is.InRange(0f, 1f), $"Daylight leaves 0..1 at {Clock.Hour:F2} h.");
                Assert.That(Clock.Golden, Is.InRange(0f, 1f), $"Golden leaves 0..1 at {Clock.Hour:F2} h.");
                day = Clock.Daylight;
                gold = Clock.Golden;
            }
        }

        [Test]
        public void NightIsDarkAndDayIsNot()
        {
            for (float h = 0f; h < 24f; h += 0.02f)
            {
                Clock.Hour = h;
                if (Clock.IsNight) Assert.That(Clock.Daylight, Is.LessThan(0.25f), $"At {h:F2} h it counts as night, with {Clock.Daylight:P0} of daylight. Animals, lanterns and stars would not agree.");
                else Assert.That(Clock.Daylight, Is.GreaterThan(0.05f), $"At {h:F2} h it counts as day, with {Clock.Daylight:P0} of daylight.");
            }
        }

        [Test]
        public void GoldenLightBelongsToSunriseAndSunset()
        {
            float Gold(float h) { Clock.Hour = h; return Clock.Golden; }
            Assert.That(Enumerable.Range(0, 120).Max(i => Gold(i * 0.1f)), Is.EqualTo(1f).Within(0.05f), "No golden light in the morning.");
            Assert.That(Enumerable.Range(120, 120).Max(i => Gold(i * 0.1f)), Is.EqualTo(1f).Within(0.05f), "No golden light in the evening.");
            foreach (float h in new[] { 0f, 3f, 10f, 12f, 15f, 22f }) Assert.That(Gold(h), Is.Zero, $"Golden light at {h} h.");
        }

        [Test]
        public void TheWindInTheCodeIsTheWindInTheShaders()
        {
            // both sample the same picture; a number changed in only one of them, and grass and sound no longer agree
            string code = File.ReadAllText("Assets/Game/Stillwind/Core/Wind.cs"), shader = File.ReadAllText("Assets/Art/Shaders/SwGlobals.hlsl");
            string[] Numbers(string text, string from, string to, string where)
            {
                Match m = Regex.Match(text, from + @"[\s\S]*?" + to);
                Assert.IsTrue(m.Success, $"The gust formula in {where} looks different now. Teach this test the new form.");
                return Regex.Matches(m.Value, @"\d+\.\d+").Cast<Match>().Select(x => x.Value.TrimEnd('0')).Distinct().OrderBy(x => x).ToArray();
            }
            CollectionAssert.AreEqual(Numbers(shader, @"float SwGust\(", @"\n\}", "SwGlobals.hlsl"), Numbers(code, @"float GustAt\(", @"\n        \}", "Wind.cs"),
                "Wind.GustAt in Wind.cs and SwGust in SwGlobals.hlsl use different numbers.");
        }

        [Test]
        public void TheRealGustsAreNeitherDeadNorWildAndHaveNoSeam()
        {
            Assert.IsTrue(Bank.Asset != null && Bank.Asset.island != null, "Build the Bank with the island first.");
            byte[] gust = Bank.Asset.island.gustBytes;
            Assert.That(gust, Has.Length.EqualTo(256 * 256), "Import the island again: the gusts are missing, and the wind falls back to noise the shaders do not know.");
            float inner = 0f, seam = 0f;
            for (int i = 0; i < 256; i++)
            {
                inner += Mathf.Abs(gust[i * 256 + 100] - gust[i * 256 + 101]) + Mathf.Abs(gust[100 * 256 + i] - gust[101 * 256 + i]);
                seam += Mathf.Abs(gust[i * 256] - gust[i * 256 + 255]) + Mathf.Abs(gust[i] - gust[255 * 256 + i]);
            }
            Assert.That(seam, Is.LessThan(inner * 2.5f + 512f), "The gust picture does not tile: a hard edge would travel over the island.");

            Wind.Bind(gust);
            Wind.Strength = 1f;
            Wind.Scroll = Vector2.zero;
            float low = float.MaxValue, high = 0f;
            for (int x = -380; x <= 380; x += 10)
            for (int z = -380; z <= 380; z += 10)
            {
                float g = Wind.GustAt(new Vector3(x, 0f, z));
                low = Mathf.Min(low, g);
                high = Mathf.Max(high, g);
            }
            Assert.That(low, Is.GreaterThanOrEqualTo(0.3f), "Somewhere on the island the wind is weaker than its floor of 0.3.");
            Assert.That(high, Is.LessThanOrEqualTo(1.45f), "Somewhere on the island the wind is stronger than the formula allows.");
            Assert.That(high - low, Is.GreaterThan(0.35f), $"Calm and gust hardly differ ({low:F2} to {high:F2}): the waves in the grass cannot be seen.");
        }
    }
}
