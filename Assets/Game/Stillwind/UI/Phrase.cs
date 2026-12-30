using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>A note of a few lines in a narrow column. They end between two phrases, and none is left with one single word.</summary>
    sealed class NotePhrase : Phrase
    {
        readonly int latin, thai;
        /// <summary>latin, thai: how many letters have room in one line.</summary>
        public NotePhrase(UiFont font, int latin, int thai) : base("", font) { this.latin = latin; this.thai = thai; }
        protected override string Speak(string words)
        {
            string now = Lingo.Say(words);
            return latin == 0 ? now : Lingo.Wrap(now, Lingo.HasThai(now) ? thai : latin);
        }
    }

    /// <summary>A label that is told its words in English and shows them in the player's language, in a face that has the letters for it.</summary>
    class Phrase : Label
    {
        readonly UiFont font;
        string english = "";
        bool thai;

        public Phrase(string words, UiFont font)
        {
            this.font = font;
            pickingMode = PickingMode.Ignore;
            enableRichText = false;
            parseEscapeSequences = false;
            UiFonts.Apply(this, font, false);
            text = words;
            RegisterCallback<AttachToPanelEvent>(_ => Again()); // a page that was away when the language changed
        }

        /// <summary>Takes English, gives what is shown.</summary>
        public override string text
        {
            get => base.text;
            set { english = value ?? ""; Again(); }
        }

        /// <summary>Says it once more, because the player speaks another language now.</summary>
        public virtual void Again()
        {
            string now = Speak(english);
            if (now.Length > 0) Wear(Lingo.HasThai(now));
            if (now != base.text) base.text = now;
        }

        protected virtual string Speak(string words) => Lingo.Say(words);

        /// <summary>Puts on the face for Thai or for English letters. Only needed where text is set without 'text'.</summary>
        public void Wear(bool forThai)
        {
            if (forThai == thai) return;
            thai = forThai;
            UiFonts.Apply(this, font, thai);
            EnableInClassList("in-thai", thai);
        }
    }
}
