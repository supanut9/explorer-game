using System.Globalization;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What one villager has told, and the bubble with the words that are being said now.</summary>
    sealed class VillagerSpeech
    {
        // A visit is over once the player has been this far away for this long.
        const float Leaves = 14f, Forgets = 10f;

        readonly Villager v;
        readonly VillagerSystem system;
        readonly VillagerBook book;
        readonly bool voiced;
        Said said;
        float reading, slow, speaking, mumble, near = -100f, last, since, gestureAt;
        int word; // syllables left in it
        int day, visits, lines;
        bool parted, fresh;
        string gesture;

        public bool Showing => reading > 0f;
        /// <summary>Most people are still reading. After that the words stay for whoever needs longer, but nobody else waits for them.</summary>
        public bool Telling => reading > slow;
        /// <summary>Said in passing. The camera stays with the player and nobody waits for it to end.</summary>
        public bool Aside { get; private set; }
        public Villager Who => v;
        /// <summary>Where the words come from.</summary>
        public Vector3 Face => v.transform.position + Vector3.up;
        public bool Met { get; private set; }
        /// <summary>Something has happened since that they have not talked about yet.</summary>
        public bool News { get; private set; }
        /// <summary>They have said goodbye, and nothing new has happened since.</summary>
        public bool Done => parted && !News;
        /// <summary>They have had their say and can be asked for something else. A first hello is enough for a first visit.</summary>
        public bool Warm => lines > (fresh ? 0 : 1) || Done;
        /// <summary>The first hello is still to be read.</summary>
        public bool Greets => fresh && lines == 1 && Showing;
        /// <summary>They just played or posed. Next time there is something to say first.</summary>
        public void Cool() { lines = 1; fresh = false; }
        /// <summary>Third visit of the day.</summary>
        public bool Again => visits == 3;
        /// <summary>What the words are about. The eyes go there for a moment.</summary>
        public Mention Look { get; private set; }
        public bool Glancing => Showing && Look != Mention.You && since > 0.25f && since < 0.25f + Mathf.Max(1.7f, 0.45f * (since + reading - slow));
        public bool Pointing { get; private set; }

        public VillagerSpeech(Villager owner, VillagerSystem system)
        {
            v = owner; this.system = system; book = v.Book;
            voiced = Bank.Clips(book.Voice).Length > 0;
            Reset();
        }

        public void Reset()
        {
            Close();
            Met = Progress.Has(book.MetFlag);
            said = default;
            said.Turn = (int)(Progress.Now.playSeconds / 240); // who comes back another evening does not hear the same small talk first
            day = Clock.Day; near = -100f;
            visits = lines = 0;
            parted = News = fresh = false;
            foreach (string flag in Progress.Now.flags)
                if (flag.StartsWith(book.ToldFlag, System.StringComparison.Ordinal) &&
                    ulong.TryParse(flag.Substring(book.ToldFlag.Length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong told)) said.Ever = told;
            if (Met && said.Ever == 0) said.Ever = book.Old(system.Now(v), system.Latest);
            Ask();
        }

        void Remember()
        {
            Progress.Now.flags.RemoveAll(f => f.StartsWith(book.ToldFlag, System.StringComparison.Ordinal));
            Progress.Set(book.ToldFlag + said.Ever.ToString("x", CultureInfo.InvariantCulture));
            Ask();
        }

        /// <summary>Whoever has asked for the scarf: from then on the map and the red arrow know where it lies.</summary>
        void Ask()
        {
            for (int i = 0; i < book.Lines.Length; i++)
                if (book.Lines[i].Not == Fact.Scarf && (said.Ever >> i & 1) != 0 && !Progress.Has(NextPlace.Asked)) Progress.Set(NextPlace.Asked);
        }

        void Begin()
        {
            if (day != Clock.Day) { day = Clock.Day; visits = 0; said.Today = 0; }
            if (lines++ == 0) { visits++; said.Turn++; }
        }

        /// <summary>Seconds a text stays.</summary>
        internal static float Reading(string text) => 1.65f + text.Length * 0.063f;

        /// <summary>The next line, or the first hello.</summary>
        public void Next()
        {
            Begin();
            if (!Met)
            {
                Met = fresh = true;
                Progress.Set(book.MetFlag);
                said.Ever |= book.Old(system.Now(v), system.Latest);
                Remember();
                Say(book.Hello, "nod");
                return;
            }
            int i = book.Next(system.Now(v) & ~Fact.Gift, system.Latest, Progress.Found, said);
            if (i < 0) { parted = true; Close(); }
            else Tell(i);
        }

        /// <summary>The line that thanks for what the player brings, or -1. Not at the very moment at which most people have read a sentence: they are just pressing the key
        /// to go on, and that would give the bread away.</summary>
        public int Thanks(Fact gift) => Met && gift != Fact.None && reading <= Mathf.Max(slow - 2f, 0f) ? book.Thanks(gift, day == Clock.Day ? said : default) : -1;

        public void Tell(int i)
        {
            if (lines == 0) Begin();
            var line = book.Lines[i];
            said.Add(i);
            Remember();
            parted |= line.Kind == LineKind.Goodbye;
            Say(line.Text, line.Gesture, line.Look);
        }

        public void Say(string text, string gesture = null, Mention look = Mention.You, bool aside = false)
        {
            system.Speak(this);
            Aside = aside; Look = look; this.gesture = gesture;
            slow = aside ? 0f : Reading(text); // a story comes only once, and who reads quickly goes on with the button
            reading = Reading(text) + slow;
            speaking = 0.32f + text.Length * 0.042f;
            mumble = since = 0f;
            word = 3;
            last = Time.time;
            Pointing = gesture == "point" && look != Mention.You;
            gestureAt = Pointing ? 0.55f : 0.12f; // time to turn there first
            Hud.Screen?.Say(v.transform, book.Name, text);
        }

        public void Tick(float dt, float distance)
        {
            if (distance < Leaves)
            {
                // Or they have stood around for so long that another word would be polite.
                if (Time.time - near > Forgets || parted && Time.time - last > 60f) { said.Visit = 0; lines = 0; parted = fresh = false; }
                near = Time.time;
                News = Met && book.HasNews(system.Now(v), said);
            }
            if (!Showing) return;
            if (distance > (Aside ? 11f : 6f) || reading <= dt) { Close(); return; }
            reading -= dt;
            speaking -= dt;
            since += dt;
            if (gesture != null && since >= gestureAt) { v.Act(gesture, Pointing ? Look : Mention.You); gesture = null; }
            v.Rig.Talk(speaking > 0f && gesture == null ? 1f : 0f); // its own small gestures wait for ours
            if (speaking <= 0f) return;
            mumble -= dt;
            if (voiced && mumble <= 0f)
            {
                Sfx.Play(book.Voice, v.Position + Vector3.up, Aside ? 0.42f : 0.66f, 0.95f + 0.013f * (int)v.Who, 12f);
                // A syllable lasts a seventh of a second. They are chained to words of one to four, with a small breath between the words.
                bool ends = --word <= 0;
                mumble = ends ? Random.Range(0.25f, 0.38f) : Random.Range(0.13f, 0.17f);
                if (ends) word = Random.Range(1, 5);
            }
        }

        public void Close()
        {
            if (!Showing) return;
            reading = slow = speaking = 0f;
            gesture = null;
            Aside = Pointing = false;
            v.Rig.Talk(0f);
            Hud.Screen?.Say(v.transform, null, null);
        }
    }
}
