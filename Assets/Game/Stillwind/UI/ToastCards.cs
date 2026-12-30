using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Good news, one piece at a time: a journal card with a fresh stamp for small discoveries, and wide letters over the
    /// landscape for a landmark.</summary>
    sealed class ToastCards
    {
        sealed class News { public string Id, Title, Body, Extra, Sketch; public bool Big, Again; }

        const float CardTime = 5.2f, BigTime = 7f, Read = 4.5f, Pause = 0.35f;

        readonly VisualElement card, big, letters, shade, halo;
        readonly UiSketchView stamp;
        readonly Label kicker, title, body, line, extra;
        readonly UiFlower flower;
        readonly List<News> queue = new List<News>();
        News now;
        float age, rest, leave; // the last: 0 to 1 while the wide letters make room for somebody who talks
        int petal = -1;
        string lastTitle;
        float lastAt = -100f, dark, need, ask;
        Rect laid;

        public ToastCards(VisualElement layer)
        {
            card = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "toast", layer);
            Ui.Shadow(card, 22f, 7f, 0.42f);
            VisualElement sheet = Ui.Box("fill toast-sheet", card);
            sheet.style.backgroundImage = UiPaper.Card;
            Ui.Box("toast-tape", card);
            stamp = Ui.Dress(Ui.Loose(new UiSketchView(null, 1.15f, true)), "toast-stamp", card);
            VisualElement words = Ui.Box("toast-words", card);
            kicker = Ui.Text("IN THE JOURNAL", "toast-kicker", UiFont.Serif, words);
            title = Ui.Text("", "toast-title", UiFont.Italic, words);
            body = Ui.Dress(new NotePhrase(UiFont.Hand, 27, 19), "toast-note", words);

            big = Ui.Box("big-news", layer);
            // No larger than what stands on it, and blue like the shadow side of a cloud. A wide brown one made smoke of every white cloud.
            halo = Ui.Box("big-halo", big);
            halo.style.backgroundImage = UiPaper.Haze;
            shade = Ui.Box("shadow", big);
            shade.style.backgroundImage = UiPaper.Shadow;
            shade.style.unitySliceScale = 2.4f;
            shade.style.unityBackgroundImageTintColor = halo.style.unityBackgroundImageTintColor = UiColor.Veil(UiColor.Shade, 0.28f);
            flower = new UiFlower("big-flower", true, big);
            letters = Ui.Box("big-letters", big);
            line = Ui.Text("", "strip big-line", UiFont.Line, big);
            extra = Ui.Text("", "strip big-extra", UiFont.Serif, big);
            Ui.Show(card, false);
            Ui.Show(big, false);
        }

        /// <summary>A new page in the journal.</summary>
        public void Found(Discovery d)
        {
            Add(new News { Id = d.Id, Sketch = d.Id, Title = d.Title, Body = d.Note, Big = d.Kind == DiscoveryKind.Landmark });
            if (Progress.Now.found.Count >= Journal.All.Count) Add(new News { Sketch = "ui_book", Title = "The Last Page", Body = "The book is full. Stay as long as you like." });
        }

        /// <summary>A message from the game. When it is about a page that is already waiting or on screen, the two become one.</summary>
        public void Tell(string heading, string text, string sketch = null)
        {
            if (string.IsNullOrEmpty(heading) && string.IsNullOrEmpty(text)) return;
            News same = now != null && now.Title == heading ? now : null;
            for (int i = 0; same == null && i < queue.Count; i++) if (queue[i].Title == heading) same = queue[i];
            if (same != null)
            {
                if (text != same.Body) same.Extra = text;
                if (same == now && same.Big && age < 2f) { extra.text = text ?? ""; Ui.Show(extra, extra.text.Length > 0); }
                return;
            }
            if (heading == lastTitle && Time.unscaledTime - lastAt < 8f) return;
            Discovery page = null;
            foreach (Discovery d in Journal.All) if (d.Title == heading) { page = d; break; }
            Add(new News { Id = page?.Id, Sketch = page?.Id ?? sketch, Title = heading ?? "", Body = text ?? "", Big = page != null && page.Kind == DiscoveryKind.Landmark });
        }

        void Add(News n)
        {
            foreach (News q in queue) if (q.Title == n.Title && q.Body == n.Body) return;
            queue.Add(n);
        }

        public void Clear()
        {
            queue.Clear();
            now = null;
            Ui.Show(card, false);
            Ui.Show(big, false);
        }

        /// <summary>The wide letters of a landmark come next, or are so fresh that nobody has read them yet.</summary>
        public bool Loud
        {
            get
            {
                if (now != null && now.Big && age < 3.5f) return true;
                foreach (News n in queue) if (n.Big) return true;
                return false;
            }
        }

        /// <summary>The wide letters stand over the landscape, or come in a moment. Everything small waits until they have gone. A card that comes before them has its place at the edge.</summary>
        public bool Stands => now != null ? now.Big : Loud;

        /// <summary>quiet: a film is running, so wait with everything new. talking: there is a speech bubble, and the wide letters would lie right over it.</summary>
        public void Tick(float dt, bool quiet, bool talking = false)
        {
            if (now == null)
            {
                if (rest > 0f) { rest -= dt; return; }
                int next = 0;
                while (talking && next < queue.Count && queue[next].Big) next++;
                if (next >= queue.Count || quiet) return;
                now = queue[next];
                queue.RemoveAt(next);
                age = leave = 0f;
                lastTitle = now.Title;
                if (now.Big) OpenBig(); else OpenCard();
                if (!now.Again) Sfx.Play2D("discover", now.Big ? 0.9f : 0.7f);
            }
            if (now.Big && (talking || leave > 0f)) leave += dt / 0.3f;
            if (quiet && !now.Big && age > 0.75f && age < CardTime - 0.55f)
            {
                if (age < 2.6f) queue.Insert(0, now); // nobody has read it yet, so it comes back after the film
                age = CardTime - 0.55f;
            }
            age += dt;
            float length = now.Big ? BigTime : CardTime;
            if (now.Big) { MoveBig(length); Shade(dt); } else MoveCard(length);
            if (age < length && leave < 1f) return;
            if (leave >= 1f && age < Read) { now.Again = true; queue.Insert(0, now); } // nobody has read it yet, so it comes back after the talk
            Ui.Show(now.Big ? big : card, false);
            lastAt = Time.unscaledTime;
            now = null;
            rest = Pause;
        }

        void OpenCard()
        {
            bool page = now.Id != null;
            kicker.text = page ? "IN THE JOURNAL" : "JUST FOUND";
            title.text = now.Title;
            body.text = now.Extra ?? now.Body;
            Ui.Show(body, body.text.Length > 0);
            stamp.Set(UiSketch.Get(now.Sketch) != null ? now.Sketch : "ui_path", UiColor.Ink, 1f);
            stamp.Part = 0f;
            Ui.Show(card, true);
        }

        void MoveCard(float length)
        {
            float enter = UiEase.Settle(age / 0.75f), leave = UiEase.In((age - (length - 0.55f)) / 0.55f);
            Ui.Move(card, (1f - enter) * 520f + leave * 540f, (1f - enter) * 26f - leave * 12f);
            Ui.Turn(card, 1.6f + (1f - enter) * 7f + leave * 5f);
            stamp.Part = UiEase.Span(age, 0.45f, 1.5f);
            // the rubber comes down once, right after the card has landed
            float press = UiEase.Span(age, 0.42f, 0.64f);
            Ui.Size(stamp, 1f + 0.35f * (1f - UiEase.In(press)));
        }

        /// <summary>The player speaks another language now. The wide letters are single pieces, and nobody else knows what they say.</summary>
        public void Again() { if (now != null && now.Big) Spell(); }

        void Spell()
        {
            letters.Clear();
            string t = Lingo.Say(now.Title).ToUpperInvariant();
            for (int i = 0, n; i < t.Length; i += n)
            {
                n = Lingo.Cluster(t, i);
                if (t[i] == Lingo.Gap) continue;
                if (t[i] == ' ') { Ui.Box("big-gap", letters); continue; }
                Label l = Ui.Loose(Ui.Text(t.Substring(i, n), "big-letter", UiFont.Serif));
                l.style.opacity = 0f;
                letters.Add(l);
            }
        }

        void OpenBig()
        {
            Spell();
            line.text = now.Body ?? "";
            Ui.Show(line, line.text.Length > 0); // it has a strip of its own, and an empty one would be a dark blot
            extra.text = now.Extra ?? "";
            Ui.Show(extra, extra.text.Length > 0);
            petal = UiFlower.PetalOf(now.Id);
            flower.Recall(petal);
            Ui.Show(flower, petal >= 0);
            Ui.Show(halo, petal >= 0);
            ask = 0f;
            Ui.Show(big, true);
            big.style.opacity = 1f;
        }

        /// <summary>Lays the soft dark right behind the letters as soon as they know how wide they are, and asks now and then how much of it they need here.</summary>
        void Shade(float dt)
        {
            Rect r = letters.layout, f = flower.layout;
            if (r.width > 1f && r != laid)
            {
                laid = r;
                Ui.Place(shade, r.x - 62f, r.y - 30f, r.width + 110f, r.height + 62f); // the last letter has a gap of 14 behind it
                Ui.Place(halo, f.x - 42f, f.y - 42f, f.width + 84f, f.height + 84f);
            }
            if ((ask -= dt) <= 0f) { ask = 0.3f; need = Need(r); if (age < 0.1f) dark = need; }
            dark = UiEase.Toward(dark, need, 0.2f, dt);
            shade.style.opacity = halo.style.opacity = dark * UiEase.Smooth(age / 1.1f);
        }

        /// <summary>1 before a bright sky, where white clouds may stand. Trees, hills and the night are dark enough by themselves.</summary>
        float Need(Rect r)
        {
            Camera eye = Ui.Eye;
            Rect all = big.parent.layout;
            if (eye == null || !(all.width > 1f) || !(r.width > 1f)) return 1f;
            int sky = 0;
            for (int i = 0; i < 5; i++)
            {
                Ray way = eye.ViewportPointToRay(new Vector3((r.x + r.width * (i + 0.5f) / 5f) / all.width, 1f - (big.layout.y + r.center.y) / all.height));
                if (way.direction.y > 0.02f && !Physics.Raycast(way, 250f, 1, QueryTriggerInteraction.Ignore)) sky++;
            }
            return Mathf.Lerp(0.3f, 1f, sky / 5f * Clock.Daylight);
        }

        void MoveBig(float length)
        {
            float gone = Mathf.Max(UiEase.Smooth((age - (length - 1.1f)) / 1.1f), UiEase.Smooth(leave));
            big.style.opacity = (1f - gone) * Mathf.Clamp01(age * 3f);
            Ui.Move(big, 0f, -10f * gone);
            float bloom = UiEase.Span(age, 0.5f, 1.5f);
            flower.Open(petal, bloom);
            Ui.Turn(flower, -50f * (1f - UiEase.Out(age / 2f)));
            flower.style.opacity = UiEase.Smooth(age / 0.6f);
            int n = letters.childCount;
            for (int i = 0; i < n; i++) // as long as they are there: a change of the language makes new ones
            {
                float t = UiEase.Out((age - 0.25f - i * 0.055f) / 0.8f);
                letters[i].style.opacity = t;
                Ui.Move(letters[i], (1f - t) * -14f, (1f - t) * 10f);
            }
            float second = UiEase.Smooth((age - 1.3f) / 0.8f);
            line.style.opacity = second;
            Ui.Move(line, 0f, (1f - second) * 8f);
            extra.style.opacity = UiEase.Smooth((age - 2f) / 0.8f);
        }
    }
}
