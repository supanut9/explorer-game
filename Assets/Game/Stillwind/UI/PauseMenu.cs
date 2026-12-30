using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>A page torn from the back of the journal: where you are, and what you could do next. Beside it a slip with all the keys, for whoever has missed or forgotten one.</summary>
    sealed class PauseMenu
    {
        readonly VisualElement root, dim, page;
        readonly KeySlip slip;
        readonly Label moment, place, written;
        readonly InkButton resume, journal, photo, options, rest;
        readonly InkButton[] rows;
        readonly KeyLine keys;
        readonly UiFocus focus = new UiFocus();
        readonly SettingsPage settings;
        UiMove seen;

        public Action Resume, OpenJournal, OpenPhoto, Rest;
        public bool Open { get; private set; }

        public PauseMenu(VisualElement layer, SettingsPage settings)
        {
            this.settings = settings;
            root = Ui.Box("screen aside", layer);
            dim = Ui.Box("screen", root);
            dim.style.backgroundColor = UiColor.Veil(UiColor.Hex(0x261810), 0.30f);
            page = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "pause", root);
            Ui.Shadow(page, 44f, 14f, 0.44f);
            Ui.Box("pause-paper", page).style.backgroundImage = UiPaper.Page;
            Ui.Dress(new UiDrawing(Torn), "pause-torn", page);
            Ui.Text("Paused", "pause-title", UiFont.Italic, page);
            moment = Ui.Text("", "pause-line", UiFont.Hand, page);
            place = Ui.Text("", "pause-line", UiFont.Hand, page);
            Ui.Box("pause-gap", page);
            resume = Row("Continue", "ui_path", () => Resume?.Invoke());
            journal = Row("Journal", "ui_book", () => OpenJournal?.Invoke());
            photo = Row("Take a photo", "ui_camera", () => OpenPhoto?.Invoke());
            options = Row("Settings", "ui_dials", Options);
            rest = Row("Save and go to main menu", "ui_rest", () => Rest?.Invoke());
            written = Ui.Text("", "pause-small", UiFont.Hand, page);
            rows = new[] { resume, journal, photo, options, rest };
            foreach (InkButton r in rows) focus.Add(r);
            slip = new KeySlip(Ui.Box("screen slip-side", root));
            keys = new KeyLine("footer", "hint-text", UiFont.Serif, root) { Does = Does };
            keys.Set("[Arrows] choose   [Accept] select   [Back] continue");
            Ui.Show(root, false);
        }

        InkButton Row(string text, string sketch, Action chosen)
        {
            var b = new InkButton(text, "pause-row", page) { Chosen = chosen };
            b.Insert(1, Ui.Dress(new UiSketchView(sketch, 1.5f), "pause-sketch"));
            return b;
        }

        /// <summary>The right edge of the sheet, where it was torn out.</summary>
        static void Torn(Painter2D p, Rect r)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                // a lighter rim of bare fibres shows behind the edge
                float push = pass == 0 ? 3.5f : 0f;
                p.fillColor = pass == 0 ? UiColor.Hex(0xFFFAEE) : UiColor.Paper;
                p.BeginPath();
                p.MoveTo(new Vector2(r.xMin, r.yMin));
                const int n = 58;
                for (int i = 0; i <= n; i++)
                {
                    float y = r.yMin + r.height * i / n;
                    float x = r.xMin + 9f + 5f * Mathf.Sin(i * 0.41f) + 6f * (UiEase.Rand(i * 3 + 5) - 0.5f) + push + (pass == 0 ? 2f * UiEase.Rand(i * 7) : 0f);
                    p.LineTo(new Vector2(x, y));
                }
                p.LineTo(new Vector2(r.xMin, r.yMax));
                p.ClosePath();
                p.Fill();
            }
        }

        public void Enter()
        {
            Open = true;
            string m = UiWords.Moment();
            moment.text = char.ToUpperInvariant(m[0]) + m.Substring(1) + ".";
            place.text = UiWords.Where(Player.Exists ? Player.Current.Position : Vector3.zero) + ".";
            Ui.Show(root, true);
            seen.Go(1f, 0.42f);
            Apply();
            focus.Active = true;
            focus.Focus(resume, true);
            Sfx.Play2D("page_turn", 0.55f, 1.05f);
        }

        public void Leave()
        {
            if (!Open) return;
            Open = false;
            focus.Active = false;
            seen.Go(0f, 0.26f);
        }

        /// <summary>The keys at the lower edge are buttons too.</summary>
        Action Does(UiKey k)
        {
            if (!Open || settings.Open) return null;
            return k == UiKey.Back ? GoOn : k == UiKey.Accept ? focus.Choose : k == UiKey.Arrows ? focus.Next : (Action)null;
        }

        void GoOn()
        {
            Sfx.Play2D("ui_back", 0.7f);
            Resume?.Invoke();
        }

        void Options()
        {
            focus.Active = false;
            settings.Begin(() => { if (Open) { focus.Active = true; focus.Focus(options, true); } });
        }

        void Apply()
        {
            float t = Open ? UiEase.Settle(seen.Now) : seen.Now;
            dim.style.opacity = keys.style.opacity = seen.Now;
            Ui.Move(page, (1f - t) * -620f, (1f - t) * 30f);
            Ui.Turn(page, -1.6f - (1f - t) * 5f);
            Ui.Move(slip, (1f - t) * 600f, (1f - t) * 30f);
            Ui.Turn(slip, 1.3f + (1f - t) * 5f);
        }

        public void Tick(float dt)
        {
            if (!Open && seen.Now <= 0f) return;
            if (seen.Step(dt))
            {
                Apply();
                if (seen.Now <= 0f && !Open) { Ui.Show(root, false); return; }
            }
            foreach (InkButton r in rows) r.Tick(dt);
            slip.Refresh();
            keys.Refresh();
            Ui.Show(keys, !settings.Open); // that sheet has a line of its own at the same place
            string kept = SaveSystem.Trouble ? "Your game could not be saved. Is the disk full?" : "Your game is saved.";
            if (written.text != kept) written.text = kept;
            if (!Open || settings.Open) return;
            if (UiKeys.Down(GameInput.Back) || UiKeys.Down(GameInput.Pause))
            {
                UiKeys.Swallow();
                GoOn();
                return;
            }
            focus.Tick(dt);
        }
    }
}
