using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>A single sheet of choices. Every change can be heard or seen at once and is kept when the sheet is put away.</summary>
    sealed class SettingsPage
    {
        static readonly string[] s_Qualities = { "Low", "Medium", "High" };
        static readonly string[] s_Remarks = { "Low is best for small computers.", "Medium is good for most computers.", "High looks best. It needs a strong computer." };
        static readonly string[] s_Windows = { "Full screen", "Window" }, s_Languages = { "English", "ไทย" }; // each in its own words, or the one who needs it cannot read it

        readonly VisualElement root, dim, sheet;
        readonly InkSlider all, music, sounds, nature, speed;
        readonly InkTick invert, hints, calm, large;
        readonly InkChoice language, quality, window;
        readonly InkButton done;
        readonly InkRow[] rows;
        readonly Label remark;
        readonly KeyLine keys;
        readonly KeySlip slip;
        readonly UiFocus focus = new UiFocus();
        UiMove seen;
        Action closed;

        public bool Open { get; private set; }

        public SettingsPage(VisualElement layer)
        {
            root = Ui.Box("screen middle", layer);
            dim = Ui.Box("screen", root);
            dim.style.backgroundColor = UiColor.Veil(UiColor.Hex(0x261810), 0.42f);
            VisualElement table = Ui.Box("settings-side", root);
            sheet = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "settings", table);
            Ui.Shadow(sheet, 46f, 16f, 0.46f);
            Ui.Box("fill sheet", sheet).style.backgroundImage = UiPaper.Page;
            Ui.Box("tape settings-tape", sheet);
            Ui.Text("Settings", "settings-title", UiFont.Italic, sheet);

            Ui.Text("Sound", "settings-group", UiFont.Hand, sheet);
            all = Volume("All sound", v => Settings.Master = v);
            music = Volume("Music", v => Settings.Music = v);
            sounds = Volume("Sound effects", v => Settings.Effects = v);
            nature = Volume("Wind, water and birds", v => Settings.Ambience = v);

            Ui.Text("Camera and text", "settings-group", UiFont.Hand, sheet);
            language = new InkChoice("Language · ภาษา", "", s_Languages, sheet) { Picked = i => { Settings.Language = i; Settings.Notify(); } };
            speed = new InkSlider("Camera speed", "", 0.05f, v => Speed(v).ToString(Speed(v) < 0.45f ? "0.00" : "0.0", System.Globalization.CultureInfo.InvariantCulture), sheet) { Moved = v => { Settings.LookSpeed = Speed(v); Settings.Notify(); } };
            invert = new InkTick("Reverse up and down", "", sheet) { Ticked = on => { Settings.InvertY = on; Settings.Notify(); } };
            calm = new InkTick("Less camera movement", "", sheet) { Ticked = on => { Comfort.CalmCamera = on; Settings.Notify(); } };
            hints = new InkTick("Show tips", "", sheet) { Ticked = on => { Settings.Hints = on; Settings.Notify(); } };
            large = new InkTick("Bigger text", "", sheet) { Ticked = on => { Comfort.LargeText = on; Settings.Notify(); } };

            Ui.Text("Picture", "settings-group", UiFont.Hand, sheet);
            quality = new InkChoice("Picture quality", "", s_Qualities, sheet) { Picked = i => { Settings.Quality = i; Settings.QualityChosen = true; remark.text = s_Remarks[i]; Settings.Notify(); } };
            remark = Ui.Text("", "settings-remark", UiFont.Hand, sheet); // belongs to the quality, so it stands right below it
            window = new InkChoice("Screen", "", s_Windows, sheet) { Picked = SetWindow };
            done = new InkButton("Done", "settings-done", sheet) { Chosen = Close, ChooseSound = "ui_back" };

            rows = new InkRow[] { all, music, sounds, nature, language, speed, invert, calm, hints, large, quality, window, done };
            foreach (InkRow r in rows) focus.Add(r);
            slip = new KeySlip(table);
            keys = new KeyLine("footer", "hint-text", UiFont.Serif, root) { Does = k => !Open ? null : k == UiKey.Back ? PutAway : k == UiKey.Arrows ? focus.Next : (Action)null };
            keys.Set("[Arrows] choose and change   [Back] done");
            Ui.Show(root, false);
        }

        InkSlider Volume(string text, Action<float> set) =>
            new InkSlider(text, "", 0.05f, v => Mathf.RoundToInt(v * 100f).ToString(), sheet) { Moved = v => { set(v); Settings.Notify(); } };

        // the middle of the line is the usual speed, the ends are a tenth and three times as fast: some mice count ten times as many points on the same way
        static float Speed(float v) => Mathf.Pow(v < 0.5f ? 10f : 3f, 2f * v - 1f);
        static float SpeedAt(float speed) => Mathf.Clamp01(0.5f + 0.5f * Mathf.Log(Mathf.Max(speed, 0.01f)) / Mathf.Log(speed < 1f ? 10f : 3f));

        static void SetWindow(int i)
        {
            int w = Display.main.systemWidth, h = Display.main.systemHeight;
#if UNITY_STANDALONE_WIN
            // the screen the game is on now, which need not be the first one. (A Mac counts in points here and not in pixels.)
            DisplayInfo here = Screen.mainWindowDisplayInfo;
            if (here.width > 0 && here.height > 0) { w = here.width; h = here.height; }
#endif
            if (i == 0) Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            else
            {
                h = Mathf.RoundToInt(h * 0.8f);
                Screen.SetResolution(Mathf.Min(h * 16 / 10, Mathf.RoundToInt(w * 0.95f)), h, FullScreenMode.Windowed);
            }
        }

        /// <summary>slipToo: with all the keys beside it. The pause page has them already.</summary>
        public void Begin(Action whenClosed, bool slipToo = false)
        {
            closed = whenClosed;
            Ui.Show(slip, slipToo);
            Open = true;
            all.Show(Settings.Master);
            music.Show(Settings.Music);
            sounds.Show(Settings.Effects);
            nature.Show(Settings.Ambience);
            language.Show(Settings.Language);
            speed.Show(SpeedAt(Settings.LookSpeed));
            invert.Show(Settings.InvertY);
            calm.Show(Comfort.CalmCamera);
            hints.Show(Settings.Hints);
            large.Show(Comfort.LargeText);
            quality.Show(Settings.Quality);
            remark.text = s_Remarks[quality.Index];
            window.Show(Screen.fullScreenMode == FullScreenMode.Windowed ? 1 : 0);
            Ui.Show(root, true);
            seen.Go(1f, 0.42f);
            Apply();
            focus.Active = true;
            focus.Focus(all, true);
            Sfx.Play2D("page_turn", 0.5f, 1.12f);
        }

        void PutAway()
        {
            Sfx.Play2D("ui_back", 0.7f);
            Close();
        }

        void Close()
        {
            if (!Open) return;
            Open = false;
            focus.Active = false;
            seen.Go(0f, 0.28f);
            SaveSystem.SaveSettings();
            Action c = closed;
            closed = null;
            c?.Invoke();
        }

        void Apply()
        {
            float t = Open ? UiEase.Settle(seen.Now) : seen.Now;
            dim.style.opacity = keys.style.opacity = seen.Now;
            Ui.Move(sheet, 0f, (1f - t) * 900f);
            Ui.Turn(sheet, 0.6f + (1f - t) * 6f);
            Ui.Move(slip, (1f - t) * 700f, (1f - t) * 30f);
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
            foreach (InkRow r in rows) r.Tick(dt);
            slip.Refresh();
            keys.Refresh();
            if (!Open) return;
            if (UiKeys.Down(GameInput.Back) || UiKeys.Down(GameInput.Pause))
            {
                UiKeys.Swallow();
                PutAway();
                return;
            }
            focus.Tick(dt);
        }
    }
}
