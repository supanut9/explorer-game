using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>A slip of paper with all the keys, for whoever has missed or forgotten one. It hangs beside the pause page, and beside the settings of the title page,
    /// where nobody has walked a step yet. The last lines are for people who play with one hand.</summary>
    sealed class KeySlip : VisualElement
    {
        static readonly UiKey[] s_Keys = { UiKey.Move, UiKey.Look, UiKey.Distance, UiKey.Interact, UiKey.Jump, UiKey.Sprint, UiKey.Walk, UiKey.Use, UiKey.Emote, UiKey.Journal, UiKey.Map, UiKey.Photo, UiKey.WalkOn, UiKey.RightShift, UiKey.Arrows };
        static readonly string[] s_Does = { "walk and swim", "look around", "see nearer or farther", "use things, talk, get up", "jump, and again in the air: glide", "hold it to run", "hold it to walk softly", "throw or use what you hold", "wave", "journal", "map", "take a photo", "walk on by itself", "tap it once to run", "walk as well" };
        const int OneHand = 12; // from here on
        const int Twice = 13; // from here on other keys do what a line above has said already

        readonly KeyCap[] caps = new KeyCap[s_Keys.Length];
        readonly VisualElement[] rows = new VisualElement[s_Keys.Length];
        readonly Label hand;

        public KeySlip(VisualElement parent)
        {
            pickingMode = PickingMode.Ignore;
            Ui.Dress(Ui.Loose(this), "slip", parent);
            Ui.Shadow(this, 38f, 12f, 0.4f);
            Ui.Box("fill sheet", this).style.backgroundImage = UiPaper.Page;
            Ui.Box("tape slip-tape", this);
            Ui.Text("Controls", "slip-title", UiFont.Italic, this);
            for (int i = 0; i < s_Keys.Length; i++)
            {
                if (i == OneHand) hand = Ui.Text("With one hand", "slip-group", UiFont.Hand, this);
                rows[i] = Ui.Box(i < Twice ? "slip-line slip-row" : "slip-line", this);
                caps[i] = new KeyCap(s_Keys[i], Ui.Box("slip-key", rows[i]));
                Ui.Text(s_Does[i], "slip-text", UiFont.Serif, rows[i]);
            }
        }

        /// <summary>Follows the player from the keyboard to a gamepad and back.</summary>
        public void Refresh()
        {
            bool pad = GameInput.Gamepad; // a stick is only pushed less, and tires nobody
            for (int i = 0; i < caps.Length; i++)
            {
                caps[i].Refresh();
                if (i >= OneHand || s_Keys[i] == UiKey.Walk) Ui.Show(rows[i], !pad);
            }
            Ui.Show(hand, !pad);
        }
    }
}
