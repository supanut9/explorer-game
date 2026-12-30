using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The game in Thai: every sentence has its words, every letter is in the fonts, and lines end where a Thai reader would end them.</summary>
    public sealed class ThaiTests
    {
        const int Widest = 30; // letters to a line in a speech bubble, SpeechBubble.ThaiLength
        int before;

        [SetUp]
        public void SpeakThai()
        {
            before = Settings.Language;
            Settings.Language = Lingo.ThaiLanguage;
            typeof(Lingo).GetMethod("Forget", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null); // or it would answer from the words it read before they were changed
        }

        [TearDown] public void SpeakAsBefore() { Settings.Language = before; Lingo.Missing.Clear(); }

        /// <summary>Everything in the tables that is a sentence or a name, and not the name of a sound or a bone.</summary>
        static IEnumerable<(string where, string text)> Told()
        {
            foreach (string type in new[] { "VillagerBook", "Journey", "Curio" })
                foreach (var (where, text) in TextTests.Said(type))
                    if (text.Contains(' ') || Regex.IsMatch(text, "[.!?]$")) yield return (where, Regex.Replace(text, @"\{\d[^}]*\}", "7")); // the number that will stand there
            foreach (Discovery d in Journal.All) foreach (string text in new[] { d.Title, d.Hint, d.Note }) yield return ("journal " + d.Id, text);
        }

        static string Plain(string s) => s.Replace(Lingo.Gap.ToString(), "").Replace('\u00A0', ' ');

        [Test]
        public void EverythingThatIsToldHasItsThai()
        {
            var told = Told().ToList();
            Assert.That(told.Count, Is.GreaterThan(300), "Hardly any texts were found. Have the tables been built another way? Teach this test to read them.");
            var bad = told.Where(t => !Lingo.HasThai(Lingo.Say(t.text))).Select(t => $"{t.where}: \"{t.text}\"").Distinct().ToArray();
            Assert.That(bad, Is.Empty, "Write their Thai into tools/words/thai_*.txt and run tools/words/thai.py:\n" + string.Join("\n", bad));
        }

        /// <summary>The keys and buttons that have names and no letters. For every maker of gamepads: "D-pad right" stood in English beside its Thai neighbours, and nothing noticed.</summary>
        [Test]
        public void EveryKeyThatHasANameHasItsThaiName([Values("", "s_Xbox", "s_DualShock", "s_DualSense", "s_Switch")] string maker)
        {
            const BindingFlags hidden = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Assembly game = typeof(Progress).Assembly;
            Type keys = game.GetType("Stillwind.UiKeys"), key = game.GetType("Stillwind.UiKey");
            FieldInfo buttons = keys.GetField("s_Buttons", hidden);
            PropertyInfo pad = typeof(GameInput).GetProperty("Gamepad");
            object usual = buttons.GetValue(null);
            bool held = GameInput.Gamepad;
            // what the makers print on them, in every country
            string[] printed = { "Tab", "Esc", "Enter", "Space", "Shift", "Ctrl", "View", "Menu", "Share", "Create", "Options", "Minus", "Plus", "Cross", "Circle", "Square", "Triangle" };
            try
            {
                pad.SetValue(null, maker != "");
                if (maker != "") buttons.SetValue(null, keys.GetField(maker, hidden).GetValue(null));
                foreach (object k in Enum.GetValues(key))
                {
                    string name = (string)keys.GetMethod("Glyph", hidden).Invoke(null, new[] { k });
                    if (maker != "" && k.ToString() == "WalkOn") { Assert.That(name, Is.Empty, "A gamepad has a button for it now: it belongs on the slip."); continue; } // a stick is easy to hold, and the slip leaves it out
                    Assert.That(name, Is.Not.Empty, $"{k} has no name.");
                    if (!name.Any(char.IsLower) || printed.Contains(name) || maker == "" && Regex.IsMatch(name, "^. . . .$")) continue;
                    Assert.IsTrue(Lingo.HasThai(Lingo.Key(name)), $"\"{name}\" for {k} has no Thai name in tools/words/thai_1_game.txt.");
                }
            }
            finally { pad.SetValue(null, held); buttons.SetValue(null, usual); }
        }

        /// <summary>The journal shows only the first sentence of some hints until one comes near. Cut in two, one of them had no Thai any more and lost its second half for good.</summary>
        [Test]
        public void EveryHintOfTheJournalHasItsThaiInEveryPartOfTheStory([Values(0, 3, 6)] int woken, [Values(false, true)] bool whale)
        {
            Progress.State usual = Progress.Now;
            MethodInfo clue = typeof(Progress).Assembly.GetType("Stillwind.NextPlace").GetMethod("Clue", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            try
            {
                var state = new Progress.State { whaleAwake = whale };
                for (int i = 0; i < woken; i++) state.woken.Add(i);
                Progress.Now = state;
                foreach (Discovery d in Journal.All)
                {
                    string said = (string)clue.Invoke(null, new object[] { d });
                    Assert.That(Lingo.HasThai(Lingo.Say(said)), $"{d.Id} shows \"{said}\", and there is no Thai for it.");
                }
            }
            finally { Progress.Now = usual; }
        }

        [Test]
        public void EveryThaiLetterIsInTheFonts()
        {
            Type letters = typeof(Progress).Assembly.GetType("Stillwind.UiLetters");
            string Of(string name) => (string)letters.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            var known = new HashSet<char>(Of("All") + Of("Thai") + Lingo.Gap + "\u00A0\r\n");
            string file = Resources.Load<TextAsset>("Stillwind/Thai").text;
            var strange = file.Where(c => !known.Contains(c)).Distinct().Select(c => $"'{c}' (U+{(int)c:X4})").ToArray();
            Assert.That(strange, Is.Empty, "These letters would appear late or as an empty box. Add them to UiLetters.Thai: " + string.Join(", ", strange));
        }

        [Test]
        public void ThaiLinesFitTheirBubble()
        {
            var bad = new List<string>();
            foreach (var (where, text) in Told().Where(t => t.where.StartsWith("VillagerBook")))
            {
                string[] rows = Lingo.Wrap(Lingo.Say(text), Widest).Split('\n');
                if (rows.Length > 3) bad.Add($"{where} has {rows.Length} lines: {string.Join(" / ", rows)}");
                foreach (string row in rows)
                {
                    int wide = row.Count(c => !Lingo.Mark(c));
                    if (wide > Widest + 3) bad.Add($"{where} has a line of {wide} letters: {row}");
                    if (row.Length > 0 && (Lingo.Mark(row[0]) || "\u0E30\u0E32\u0E33\u0E45\u0E46".IndexOf(row[0]) >= 0)) bad.Add($"{where} has a line that begins in the middle of a word: {row}");
                }
            }
            Assert.That(bad, Is.Empty, "Shorten these in tools/words/thai_2_people.txt:\n" + string.Join("\n", bad));
        }

        [Test]
        public void LinesEndOnlyBetweenWords()
        {
            string words = string.Join(Lingo.Gap.ToString(), "\u0E2B\u0E34\u0E19", "\u0E23\u0E49\u0E2D\u0E07", "\u0E40\u0E1E\u0E25\u0E07", "\u0E14\u0E31\u0E07"); // stones, sing, song, loud
            string wrapped = Lingo.Wrap(words, 7);
            Assert.That(wrapped.Split('\n').Length, Is.GreaterThan(1), "Nothing was wrapped: " + wrapped);
            Assert.AreEqual(Plain(words), wrapped.Replace("\n", ""), "Letters were lost or added.");
            var whole = new HashSet<string>(words.Split(Lingo.Gap));
            foreach (string row in wrapped.Split('\n'))
            {
                string rest = row;
                while (rest.Length > 0)
                {
                    string first = whole.FirstOrDefault(w => rest.StartsWith(w, StringComparison.Ordinal));
                    Assert.IsNotNull(first, $"The line \"{row}\" is not made of whole words.");
                    rest = rest.Substring(first.Length);
                }
            }
        }

        [Test]
        public void NumbersAndNamesFindTheirPlace()
        {
            Assert.AreEqual("3 \u0E08\u0E32\u0E01 12", Plain(Lingo.Say("3 of 12")));
            Assert.That(Plain(Lingo.Say("Talk to Wren")), Does.Contain("\u0E40\u0E23\u0E47\u0E19"), "Wren's name is missing in Thai.");
            string snow = Plain(Lingo.Say("Your biggest snowball yet: 1.4 metres"));
            Assert.That(snow, Does.Contain("1.4").And.Not.Contain("metres"), snow);
        }

        [Test]
        public void EnglishStaysEnglish()
        {
            Settings.Language = Lingo.English;
            Assert.AreEqual("Talk to Wren", Lingo.Say("Talk to Wren"));
            Assert.That(Lingo.Missing, Is.Empty);
        }

        [Test]
        public void AForgottenTextIsShownInEnglishAndNoted()
        {
            const string forgotten = "Nobody has translated this sentence yet";
            Assert.AreEqual(forgotten, Lingo.Say(forgotten));
            Assert.That(Lingo.Missing, Does.Contain(forgotten), "Then nobody would notice what is missing.");
        }
    }
}
