using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The two dark bars of a film and the line of words at the bottom of it.</summary>
    sealed class FilmBars
    {
        const float BarHeight = 0.105f;

        readonly VisualElement layer, top, bottom, caption;
        readonly Label said;
        UiMove bars, words;
        float left;
        string text, next;
        float nextSeconds;

        public FilmBars(VisualElement layer)
        {
            this.layer = layer;
            top = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "bar", layer);
            bottom = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "bar bar-bottom", layer);
            caption = Ui.Box("caption", layer);
            said = Ui.Text("", "strip caption-text", UiFont.Line, caption);
            Ui.Show(top, false);
            Ui.Show(bottom, false);
            Ui.Show(caption, false);
        }

        /// <summary>How high the lower bar stands right now.</summary>
        public float Lift { get; private set; }

        /// <summary>The bars are still on their way. The caption goes down with them and a tip goes up, so the tip waits until they have passed.</summary>
        public bool Closing => bars.Now > 0f && bars.Now < 0.97f;

        /// <summary>How much of the lower edge the caption takes, 0 without one.</summary>
        public float Room => words.Now > 0f && caption.layout.height > 1f ? layer.layout.height - caption.layout.yMin + (1f - bars.Now) * 58f : 0f;

        /// <summary>A line stands there or is still fading. Tips use the same place, so they wait.</summary>
        public bool Speaks => left > 0f || next != null || words.Now > 0f;

        /// <summary>One line at a time: a new one waits until the old one has faded.</summary>
        public void Caption(string line, float seconds)
        {
            if (string.IsNullOrEmpty(line)) { left = 0f; next = null; return; }
            if (line == text && (left > 0f || words.Now > 0f)) { left = Mathf.Max(left, seconds); next = null; return; }
            next = line;
            nextSeconds = Mathf.Max(seconds, VillagerSpeech.Reading(line)); // nobody reads faster because a shot is short
            left = 0f;
        }

        public void Tick(float dt, bool film)
        {
            bars.Go(film ? 1f : 0f, film ? 1.1f : 0.8f);
            if (bars.Step(dt))
            {
                float h = layer.layout.height * BarHeight + 2f, away = (1f - bars.Now) * h;
                Lift = h - away;
                Ui.Show(top, bars.Now > 0f);
                Ui.Show(bottom, bars.Now > 0f);
                top.style.height = bottom.style.height = h;
                Ui.Move(top, 0f, -away);
                Ui.Move(bottom, 0f, away);
            }

            if (next != null && words.Now <= 0f)
            {
                said.text = text = next;
                left = nextSeconds;
                next = null;
            }
            if (left > 0f) left -= dt;
            bool show = left > 0f;
            if (!show && words.Now <= 0f && !words.Moving) return;
            words.Go(show ? 1f : 0f, show ? 0.7f : 0.45f);
            words.Step(dt);
            Ui.Show(caption, show || words.Now > 0f);
            caption.style.opacity = words.Now;
            // sits on the bar in a film, just above the bottom otherwise
            Ui.Move(caption, 0f, (1f - words.Now) * (show ? 7f : 0f) - (1f - bars.Now) * 58f);
        }
    }
}
