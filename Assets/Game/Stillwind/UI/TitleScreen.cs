using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The first thing anybody sees: the living island, its name on the wind, and a few paper tags on a rope.</summary>
    sealed class TitleScreen
    {
        const float IdleTime = 25f, Written = 3.6f, Tail = 95f * 0.62f;

        readonly VisualElement root, board, under;
        readonly UiLettering name;
        readonly Label line;
        readonly UiDrawing rope;
        readonly HangingTag resume, fresh, options, made, tongue, quit;
        readonly HangingTag[] tags;
        readonly UiFocus focus = new UiFocus();
        readonly TitleFlight flight;
        readonly ExplorerChoice choice;
        readonly SettingsPage settings;
        readonly CreditsPage credits;
        readonly List<Renderer> hidden = new List<Renderer>();
        UiMove board01, line01, rope01;
        float age, idle, nextHide, oldFov, ready;
        bool open, leaving, resting, eyeSaved;

        public bool Open => open;

        public TitleScreen(VisualElement layer, SettingsPage settings, CreditsPage credits)
        {
            this.settings = settings;
            this.credits = credits;
            root = Ui.Box("screen", layer);
            flight = new TitleFlight(root);
            choice = new ExplorerChoice(root, flight);
            board = Ui.Box("screen", root);
            VisualElement shade = Ui.Box("title-shade", board);
            shade.style.backgroundImage = UiPaper.Haze;
            shade.style.unityBackgroundImageTintColor = UiColor.Veil(UiColor.Shade, 0.11f); // the letters bring an edge of their own, and a dark cloud behind them would be a storm
            name = Ui.Dress(new UiLettering(), "title-name", board);
            under = Ui.Box("shadow", board);
            under.style.backgroundImage = UiPaper.Shadow;
            under.style.unitySliceScale = 1.1f;
            under.style.unityBackgroundImageTintColor = UiColor.Veil(UiColor.Shade, 0.30f);
            line = Ui.Text("An Explorer Game", "title-line", UiFont.Serif, board);
            line.RegisterCallback<GeometryChangedEvent>(_ => { Rect r = line.layout; Ui.Place(under, r.x - 30f, r.y - 12f, r.width + 52f, r.height + 26f); });
            rope = Ui.Dress(new UiDrawing(Rope), "title-rope", board);
            resume = new HangingTag("Continue", 196f, 1, board) { Chosen = Continue };
            fresh = new HangingTag("New Game", 206f, 2, board) { Chosen = NewJourney };
            options = new HangingTag("Settings", 186f, 3, board) { Chosen = OpenSettings };
            made = new HangingTag("Credits", 164f, 5, board) { Chosen = OpenCredits };
            tongue = new HangingTag("ไทย", 150f, 6, board) { Chosen = Speak };
            quit = new HangingTag("Quit", 146f, 4, board, 178f) { Chosen = Quit, ChooseSound = "ui_back" };
            tags = new[] { resume, fresh, options, made, tongue, quit };
            foreach (HangingTag t in tags) focus.Add(t);
            board.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            Ui.Show(root, false);
        }

        /// <summary>Shows the title over the live island.</summary>
        public void Enter()
        {
            open = true;
            leaving = resting = false;
            age = idle = 0f;
            Clock.Paused = true;
            Ui.Show(root, true);
            Ui.Show(board, true);
            Camera eye = Ui.Eye;
            eyeSaved = eye != null;
            if (eyeSaved) oldFov = eye.fieldOfView;
            board01.Set(1f);
            board.style.opacity = 1f;
            line01.Set(0f);
            rope01.Set(0f);
            line.style.opacity = under.style.opacity = rope.style.opacity = 0f;
            name.Write();
            bool saved = SaveSystem.Exists || Progress.Now.hasPosition; // also when the disk refuses to write
            resume.Asleep = !saved;
            foreach (HangingTag t in tags) t.Vanish(true);
            Offer();
            HangUp(Written + 0.35f);
            ready = Time.unscaledTime + Written + 0.4f;
            Arrange();
            focus.Active = true;
            focus.Focus(null, true);
            focus.Focus(saved ? resume : fresh, true);
            flight.Begin();
            HidePlayer(true);
        }

        void HangUp(float t)
        {
            foreach (HangingTag tag in tags) if (!tag.Asleep) { tag.Appear(t); t += 0.14f; }
        }

        /// <summary>Hands the camera and the clock back to the game.</summary>
        void Leave()
        {
            open = false;
            choice.Close();
            flight.Release();
            HidePlayer(false);
            Clock.Paused = false;
            Camera eye = Ui.Eye;
            if (eyeSaved && eye != null) eye.fieldOfView = oldFov;
            Ui.Show(root, false);
        }

        // ---- the rope
        float RopeY(float t) => 4f * t * (1f - t) * Tail;

        void Arrange()
        {
            float w = board.layout.width;
            if (!(w > 100f)) return;
            const float space = 28f;
            float all = -space;
            foreach (HangingTag t in tags) if (!t.Asleep) all += t.Width + space;
            float at = (w - all) * 0.5f;
            foreach (HangingTag t in tags)
            {
                if (t.Asleep) continue;
                float px = at + t.Width * 0.5f;
                t.Hang(px, 612f + RopeY(px / w));
                at += t.Width + space;
            }
        }

        void Rope(Painter2D p, Rect r)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                float down = pass == 0 ? 5f : 0f;
                UiInk.Pen(p, pass == 0 ? UiColor.Veil(UiColor.Dusk, 0.28f) : pass == 1 ? UiColor.Hex(0xE6D3AC) : UiColor.Hex(0xA98A60), pass == 2 ? 1.4f : 3.6f);
                if (pass == 2) p.SetDashPattern(3f, 6f);
                p.BeginPath();
                const int n = 48;
                for (int i = 0; i <= n; i++)
                {
                    float t = -0.02f + 1.04f * i / n;
                    var q = new Vector2(t * r.width, 6f + RopeY(t) + down);
                    if (i == 0) p.MoveTo(q); else p.LineTo(q);
                }
                p.Stroke();
            }
        }

        // ---- the tags
        void Continue() => Go(() => Journey.Resume());

        void NewJourney()
        {
            board01.Go(0f, 0.5f);
            focus.Active = false;
            choice.Begin(Chosen, NotYet);
        }

        void NotYet()
        {
            Ui.Show(board, true);
            board01.Go(1f, 0.6f);
            focus.Active = true;
            focus.Focus(fresh, true);
            idle = 0f;
            flight.Begin();
        }

        void Chosen(int character) => Go(() => Journey.Begin(character));

        void OpenSettings()
        {
            focus.Active = false;
            settings.Begin(() => { Offer(); focus.Active = true; focus.Focus(options, true); idle = 0f; }, true); // before the first step nothing else names the keys
        }

        void OpenCredits()
        {
            focus.Active = false;
            credits.Begin(() => { focus.Active = true; focus.Focus(made, true); idle = 0f; });
        }

        /// <summary>The tag always names the other language, in that language.</summary>
        void Offer() => tongue.Write(Lingo.Thai ? "English" : "ไทย");

        void Speak()
        {
            Settings.Language = Lingo.Thai ? Lingo.English : Lingo.ThaiLanguage;
            Settings.Notify();
            SaveSystem.SaveSettings();
            Offer();
            Arrange();
            foreach (HangingTag t in tags) t.Flutter();
            idle = 0f;
        }

        void Quit()
        {
            if (leaving) return;
            leaving = true;
            focus.Active = false;
            name.Release();
            Vanish();
            Hud.Screen?.Fade(1f, 1f, () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            });
        }

        void Go(Action then)
        {
            if (leaving) return;
            leaving = true;
            focus.Active = false;
            name.Release();
            Vanish();
            line01.Go(0f, 0.6f);
            rope01.Go(0f, 0.6f);
            Hud.Screen?.Fade(1f, 1.25f, () => { Leave(); then(); });
        }

        void Vanish() { foreach (HangingTag t in tags) t.Vanish(); }

        // ---- every frame
        public void Tick(float dt)
        {
            if (!open) return;
            age += dt;
            if (Time.unscaledTime > nextHide) { nextHide = Time.unscaledTime + 0.5f; HidePlayer(true); }
            if (choice.Open) { choice.Tick(dt); }
            else if (!settings.Open && !credits.Open && !leaving) Listen(dt);
            if (board01.Step(dt)) { board.style.opacity = board01.Now; Ui.Show(board, board01.Now > 0f); }
            if (board01.Now <= 0f) return;
            name.Tick(dt);
            if (!leaving)
            {
                if (age > Written) line01.Go(1f, 1.4f);
                if (age > Written) rope01.Go(1f, 0.9f);
            }
            if (line01.Step(dt)) { line.style.opacity = under.style.opacity = line01.Now; Ui.Move(line, 0f, (1f - line01.Now) * 8f); }
            if (rope01.Step(dt)) { rope.style.opacity = rope01.Now; Ui.Move(rope, 0f, (1f - UiEase.Settle(rope01.Now)) * -40f); }
            foreach (HangingTag t in tags) t.Tick(dt);
        }

        void Listen(float dt)
        {
            bool touched = Touched();
            if (resting)
            {
                if (!touched) return;
                resting = false; // the first touch only wakes the menu
                idle = 0f;
                UiKeys.Swallow();
                board01.Go(1f, 0.7f);
                focus.Active = true;
                return;
            }
            idle = touched ? 0f : idle + dt;
            if (idle > IdleTime)
            {
                resting = true;
                focus.Active = false;
                board01.Go(0f, 2.2f);
                return;
            }
            if (age < 0.6f) return;
            if (Time.unscaledTime < ready)
            {
                // the tags are not there yet, so a press cannot mean one of them: it means get on with it
                if (!UiKeys.Down(GameInput.Accept) && !UiKeys.Down(GameInput.Pause) && !UiKeys.Down(GameInput.Use)) return;
                UiKeys.Swallow();
                ready = 0f;
                age = Mathf.Max(age, Written);
                name.Hurry();
                HangUp(0.05f);
                return;
            }
            if (focus.Now != null && UiKeys.Down(GameInput.Pause) && UiKeys.ByPad(GameInput.Pause)) { UiKeys.Swallow(); focus.Now.Choose(); return; } // Start starts
            focus.Tick(dt);
        }

        static bool Touched()
        {
            return GameInput.LookValue.sqrMagnitude > 0.0004f || (GameInput.Navigate != null && GameInput.Navigate.IsPressed()) || GameInput.JumpDown || GameInput.InteractDown
                || UiKeys.Down(GameInput.Accept) || UiKeys.Down(GameInput.Back) || UiKeys.Down(GameInput.Pause) || UiKeys.Down(GameInput.Use) || UiKeys.Down(GameInput.Journal);
        }

        /// <summary>True while the menu has stepped aside for the view.</summary>
        public bool Resting => resting;

        /// <summary>After everything has moved.</summary>
        public void Look(float dt)
        {
            if (!open) return;
            if (choice.Staged) choice.Look(Ui.Eye, dt);
            flight.Holds = settings.Open || credits.Open || choice.Open;
            flight.Tick(choice.Staged ? null : Ui.Eye, dt);
        }

        /// <summary>The explorer is not part of the title picture. Only drawing is switched off, nothing else notices.</summary>
        void HidePlayer(bool hide)
        {
            if (!hide)
            {
                foreach (Renderer r in hidden) if (r != null) r.forceRenderingOff = false;
                hidden.Clear();
                return;
            }
            if (!Player.Exists) return;
            hidden.RemoveAll(r => r == null);
            Player.Current.Root.GetComponentsInChildren(true, s_Found);
            foreach (Renderer r in s_Found) if (!r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
            s_Found.Clear();
        }
        static readonly List<Renderer> s_Found = new List<Renderer>();
    }
}
