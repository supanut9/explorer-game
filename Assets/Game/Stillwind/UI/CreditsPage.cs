using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Who made this, said plainly: AI did.</summary>
    sealed class CreditsPage
    {
        static readonly string[] s_Parts =
        {
            "Made with AI", "Nearly everything here was made by Claude, an AI by Anthropic: the code, the island, the pictures, the music and most of the words. Codex, an AI by OpenAI, wrote the villagers and many of the tests.",
            "Made by hand", "A person had the idea, chose the direction and had the last word. The AI had to look at many pictures of its own mistakes.",
            "Made from", "Nothing was bought ready-made. Small programs built every model, painted every surface and played every note, with Unity, Blender and Python.",
            "Fonts", "Crimson Text, Sorts Mill Goudy, Kalam, Taviraj, Charm and Mali, all under the SIL Open Font License."
        };

        readonly VisualElement root, dim, sheet;
        readonly InkButton done;
        readonly KeyLine keys;
        readonly UiFocus focus = new UiFocus();
        UiMove seen;
        Action closed;

        public bool Open { get; private set; }

        public CreditsPage(VisualElement layer)
        {
            root = Ui.Box("screen middle", layer);
            dim = Ui.Box("screen", root);
            dim.style.backgroundColor = UiColor.Veil(UiColor.Hex(0x261810), 0.42f);
            sheet = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "settings", root);
            Ui.Shadow(sheet, 46f, 16f, 0.46f);
            Ui.Box("fill sheet", sheet).style.backgroundImage = UiPaper.Page;
            Ui.Box("tape settings-tape", sheet);
            Ui.Text("How this was made", "settings-title", UiFont.Italic, sheet);
            for (int i = 0; i < s_Parts.Length; i += 2)
            {
                Ui.Text(s_Parts[i], "settings-group", UiFont.Hand, sheet);
                Ui.Text(s_Parts[i + 1], "credits-text", UiFont.Serif, sheet);
            }
            done = new InkButton("Close", "settings-done", sheet) { Chosen = Close, ChooseSound = "ui_back" };
            focus.Add(done);
            keys = new KeyLine("footer", "hint-text", UiFont.Serif, root) { Does = k => Open && k == UiKey.Back ? PutAway : (Action)null };
            keys.Set("[Back] close");
            Ui.Show(root, false);
        }

        public void Begin(Action whenClosed)
        {
            closed = whenClosed;
            Open = true;
            Ui.Show(root, true);
            seen.Go(1f, 0.42f);
            Apply();
            focus.Active = true;
            focus.Focus(done, true);
            Sfx.Play2D("page_turn", 0.5f, 1.05f);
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
            Action c = closed;
            closed = null;
            c?.Invoke();
        }

        void Apply()
        {
            float t = Open ? UiEase.Settle(seen.Now) : seen.Now;
            dim.style.opacity = keys.style.opacity = seen.Now;
            Ui.Move(sheet, 0f, (1f - t) * 900f);
            Ui.Turn(sheet, -0.7f - (1f - t) * 6f);
        }

        public void Tick(float dt)
        {
            if (!Open && seen.Now <= 0f) return;
            if (seen.Step(dt))
            {
                Apply();
                if (seen.Now <= 0f && !Open) { Ui.Show(root, false); return; }
            }
            done.Tick(dt);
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
