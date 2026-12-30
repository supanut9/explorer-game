using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Everything that is on screen while exploring: prompt, speech, good news, captions, hints and the fade. Most of the
    /// time that is nothing at all.</summary>
    sealed class HudScreen : IHud
    {
        const string SkipLine = "Hold [Interact] to skip"; // from CameraFilm, and wrong as soon as the film is over

        readonly VisualElement root;
        readonly PromptTag prompt;
        readonly SpeechBubble bubble;
        readonly ToastCards toasts;
        readonly FilmBars film;
        readonly HintLine hint;
        readonly ControlHints hints;
        readonly LostNeedle needle;
        readonly FadeVeil veil;
        UiMove seen;
        bool filming;

        public HudScreen(VisualElement layer, VisualElement top)
        {
            root = Ui.Box("screen", layer);
            film = new FilmBars(root);
            bubble = new SpeechBubble(root);
            prompt = new PromptTag(root);
            hint = new HintLine(root);
            toasts = new ToastCards(root);
            hints = new ControlHints(hint);
            needle = new LostNeedle(root, hint);
            veil = new FadeVeil(top);
            Ui.Show(root, false);
            Progress.Discovered += toasts.Found;
            Progress.Discovered += News;
            Progress.LandmarkWoken += News;
            Progress.Reset += StartOver;
            Hud.Screen = this;
        }

        public void Close()
        {
            Progress.Discovered -= toasts.Found;
            Progress.Discovered -= News;
            Progress.LandmarkWoken -= News;
            Progress.Reset -= StartOver;
            if (Hud.Screen == this) Hud.Screen = null;
        }

        /// <summary>The player speaks another language now.</summary>
        public void Again() { bubble.Again(); prompt.Again(); toasts.Again(); }

        void StartOver()
        {
            toasts.Clear();
            bubble.Hide();
            prompt.Hide();
            hints.Restart();
            needle.Next();
        }

        void News(Discovery d) { hints.Found(d); needle.News(); }
        void News(Landmark l) => needle.Next();

        // ---- what the rest of the game may say
        public void Prompt(string text, Vector3 worldPoint, float progress)
        {
            if (string.IsNullOrEmpty(text)) prompt.Hide(); else prompt.Set(text, worldPoint, progress);
        }
        public void ClearPrompt() => prompt.Hide();
        public void Toast(string title, string body, string sketch = null) => toasts.Tell(title, body, sketch);
        public void Say(Transform speaker, string name, string text)
        {
            bubble.Say(speaker, name, text);
            prompt.Speaks(string.IsNullOrEmpty(text) ? null : speaker);
            if (!string.IsNullOrEmpty(text)) Progress.Set(IslandMap.HeardFlag); // people talk about what sleeps
        }
        public void Caption(string text, float seconds) => film.Caption(text, seconds);
        public void Hint(string text, float seconds) => hint.Say(text, seconds);
        public void Fade(float to, float seconds, Action done = null) => veil.Go(to, seconds, done);
        public bool Loud => toasts.Loud;
        /// <summary>Somebody closes their eyes, or opens them.</summary>
        public bool Dark => veil.Now > 0.02f;
        /// <summary>Their eyes are shut, or will be in a moment.</summary>
        public bool Shut => veil.Now > 0.5f || veil.Goal > 0.5f;

        public void ModeChanged(GameMode mode)
        {
            hints.Opened(mode);
            if (mode == GameMode.Title) { toasts.Clear(); bubble.Hide(); prompt.Hide(); film.Caption(null, 0f); hint.Say(null, 0f); needle.Next(); }
        }

        /// <summary>After the camera has moved, so that nothing on screen lags behind the world.</summary>
        public void Tick(float dt)
        {
            veil.Tick(dt);
            GameMode mode = Game.Mode;
            bool running = mode == GameMode.Film || (Cam.Rig != null && Cam.Rig.InFilm && mode != GameMode.Title);
            bool on = mode == GameMode.Play || mode == GameMode.Film;
            seen.Go(on ? 1f : 0f, on ? 0.3f : 0.15f);
            if (seen.Step(dt)) { root.style.opacity = seen.Now; Ui.Show(root, seen.Now > 0f); }
            if (seen.Now <= 0f) return;
            if (running != filming) { filming = running; if (running) hint.Only(SkipLine); } // "walk to the windmill" is old news after the film
            if (running || !on) prompt.Hide();
            film.Tick(dt, running);
            bubble.Tick(dt);
            prompt.Low = Mathf.Max(needle.Shown ? 169f : 73f, Mathf.Max(hint.Room, film.Room) + 10f);
            bool title = toasts.Stands, words = running || film.Speaks; // one thing at a time: a title, then a caption, then the small lines
            prompt.Waits = title && !bubble.Up;
            prompt.Beside(bubble.Sheet, bubble.TailAt);
            prompt.Tick(dt);
            if (!on) return;
            if (!running) hint.Forget(SkipLine);
            if (words || title) hints.Hush(); else hints.Tick(dt);
            needle.Talks = bubble.Up;
            needle.Tick(dt, words, title); // a caption stands where the needle hangs
            hint.Tick(dt, film.Lift, film.Closing || !running && (words || title || VillagerSystem.Talking)); // in a film it only ever says how to skip it, and only when asked
            toasts.Tick(dt, running, bubble.Up);
        }
    }

    /// <summary>A sheet of warm darkness over everything.</summary>
    sealed class FadeVeil
    {
        readonly VisualElement sheet;
        UiMove amount;
        Action done;

        public FadeVeil(VisualElement layer)
        {
            sheet = Ui.Box("screen veil", layer);
            sheet.style.opacity = 0f;
            Ui.Show(sheet, false);
        }

        public float Now => amount.Now;
        public float Goal => amount.Goal;

        /// <summary>A fade that is replaced on its way still calls its done, so nobody waits for ever.</summary>
        public void Go(float to, float seconds, Action whenDone)
        {
            for (int i = 0; i < 4 && done != null; i++)
            {
                Action old = done;
                done = null;
                old();
            }
            done = whenDone;
            if (seconds <= 0f) amount.Set(to); else amount.Go(to, seconds);
            Apply();
        }

        public void Tick(float dt)
        {
            if (amount.Step(dt)) Apply();
            if (amount.Moving || done == null) return;
            Action d = done;
            done = null;
            d();
        }

        void Apply()
        {
            sheet.style.opacity = amount.Now;
            Ui.Show(sheet, amount.Now > 0f);
        }
    }
}
