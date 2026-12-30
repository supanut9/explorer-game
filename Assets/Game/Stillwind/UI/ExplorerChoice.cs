using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Two explorers stand on the pier, and one of them is going to be you.</summary>
    sealed class ExplorerChoice
    {
        const float Apart = 0.82f, Hour = 8.4f;

        /// <summary>Somebody standing on the planks: breathes, looks about, waves when noticed.</summary>
        sealed class Actor
        {
            readonly HumanRig rig = new HumanRig();
            readonly GameObject body;
            readonly ScarfCloth scarf;
            readonly float deck;
            readonly Vector3 feet;
            float wait;
            public bool Lit;

            public Actor(string model, Vector3 feet, float yaw, float seed)
            {
                this.feet = feet;
                deck = feet.y;
                body = Bank.Spawn(model, feet, Quaternion.Euler(0f, yaw, 0f));
                rig.Seed = seed;
                rig.Ground = Deck;
                if (body == null || !rig.Bind(body.transform)) return;
                bool him = model == "explorer_m";
                scarf = new ScarfCloth(body.transform, rig, ScarfCloth.Colour(him), Bank.Material("cloth_cream"), him);
            }

            bool Deck(Vector3 near, out Vector3 point, out Vector3 normal)
            {
                point = new Vector3(near.x, deck, near.z);
                normal = Vector3.up;
                return true;
            }

            public void Notice(bool on)
            {
                Lit = on;
                wait = on ? 0f : 1.5f;
            }

            public void Act(string gesture) { if (rig.Bound) rig.Gesture(gesture); wait = 100f; }

            public void Tick(float dt, Vector3 viewer, Vector3 other)
            {
                if (body == null || !rig.Bound) return;
                wait -= dt;
                if (Lit && wait <= 0f) { rig.Gesture("wave"); wait = 5.5f; }
                rig.Smile = UiEase.Toward(rig.Smile, Lit ? 0.9f : 0.2f, 0.12f, dt);
                rig.LookAt(Lit ? viewer : other, Lit ? 1f : 0.6f);
                rig.Tick(dt);
                scarf?.Tick(dt, rig, deck + 0.01f);
            }

            public Vector3 Feet => feet;

            public void Remove()
            {
                scarf?.Destroy();
                if (body != null) UnityEngine.Object.Destroy(body);
            }
        }

        /// <summary>The space around one explorer on screen, with a paper tag at the feet.</summary>
        sealed class Spot : UiItem
        {
            readonly UiDrawing paper;
            readonly Label words;
            readonly int seed;
            public Action<bool> Noticed;
            UiMove lit;
            float painted = -1f;

            public Spot(string text, int seed, VisualElement parent)
            {
                this.seed = seed;
                usageHints = UsageHints.DynamicTransform;
                Ui.Dress(this, "spot", parent);
                VisualElement tag = Ui.Box("spot-tag", this);
                paper = Ui.Dress(new UiDrawing(Paint), "fill", tag);
                words = Ui.Text(text, "tag-text", UiFont.Serif, tag);
            }

            protected override void Light(bool on)
            {
                lit.Go(on ? 1f : 0f, 0.2f);
                Noticed?.Invoke(on);
            }

            public void Tick(float dt)
            {
                lit.Step(dt);
                if (Mathf.Abs(lit.Now - painted) < 0.01f) return;
                painted = lit.Now;
                words.style.color = Color.Lerp(UiColor.InkSoft, UiColor.Ink, painted);
                Ui.Size(paper.parent, 1f + 0.06f * painted);
                paper.MarkDirtyRepaint();
            }

            void Paint(Painter2D p, Rect r)
            {
                p.fillColor = UiColor.Veil(UiColor.Dusk, 0.34f);
                UiInk.Tag(p, r, 13f, 3f, new Vector2(3f, 5f));
                p.Fill();
                p.fillColor = Color.Lerp(UiColor.TagDim, UiColor.Card, painted);
                UiInk.Tag(p, r, 13f, 3f, Vector2.zero);
                p.Fill();
                if (painted < 0.02f) return;
                UiInk.Pen(p, UiColor.Coral, 2.7f);
                p.BeginPath();
                UiInk.Line(p, new Vector2(r.xMin + r.width * 0.16f, r.yMax - 12f), new Vector2(r.xMin + r.width * 0.84f, r.yMax - 13f), 1.5f, seed * 17, painted);
                p.Stroke();
            }
        }

        readonly VisualElement root, head;
        readonly Label note;
        readonly KeyLine keys;
        readonly Spot[] spots = new Spot[2];
        readonly Actor[] actors = new Actor[2];
        readonly UiFocus focus = new UiFocus { Wrap = false };
        readonly TitleFlight flight;
        Action<int> chosen;
        Action back;
        UiMove seen;
        float age, stay;
        int pick = -1;
        Vector3 middle;

        /// <summary>From the wish to begin until somebody was picked or not.</summary>
        public bool Open { get; private set; }
        /// <summary>The camera stands on the pier.</summary>
        public bool Staged { get; private set; }

        public ExplorerChoice(VisualElement layer, TitleFlight flight)
        {
            this.flight = flight;
            root = Ui.Box("screen", layer);
            VisualElement shade = Ui.Box("choice-shade", root);
            shade.style.backgroundImage = UiPaper.Dusk;
            shade.style.unityBackgroundImageTintColor = UiColor.Veil(UiColor.Hex(0x1B2430), 0.42f);
            head = Ui.Box("choice-head", root);
            Ui.Text("Choose your explorer", "choice-title", UiFont.Italic, head);
            note = Ui.Text("This starts a new game. Your old one ends.", "strip choice-note", UiFont.Hand, head);
            keys = new KeyLine("choice-keys", "hint-text", UiFont.Serif) { Does = Does };
            keys.Set("[Arrows] choose   [Accept] this one   [Back] back");
            spots[0] = new Spot("The one in red", 5, root) { Chosen = () => Pick(0), Noticed = on => actors[0]?.Notice(on) };
            spots[1] = new Spot("The one in teal", 6, root) { Chosen = () => Pick(1), Noticed = on => actors[1]?.Notice(on) };
            focus.Add(spots[0]);
            focus.Add(spots[1]);
            root.Add(keys); // above the two, whose places reach down to the lower edge
            Ui.Show(root, false);
        }

        public void Begin(Action<int> onChosen, Action onBack)
        {
            chosen = onChosen;
            back = onBack;
            Open = true;
            Staged = false;
            age = 0f;
            pick = -1;
            seen.Set(0f);
            focus.Active = false;
        }

        void Stage()
        {
            flight.Melt(Ui.Eye);
            Vector3 pier = Island.HasPlace("arrival") ? Island.Place("arrival") : Vector3.zero;
            middle = Journey.OnDeck(new Vector3(pier.x, 0f, pier.z + 3.4f));
            actors[0] = new Actor("explorer_f", middle + Vector3.left * Apart, 176f, 3f);
            actors[1] = new Actor("explorer_m", middle + Vector3.right * Apart, 184f, 8f);
            Clock.Hour = Hour;
            Staged = true;
            Ui.Show(note, SaveSystem.Exists || Progress.Now.hasPosition);
            Ui.Show(root, true);
            root.style.opacity = 0f;
        }

        void Pick(int who)
        {
            if (pick >= 0) return;
            pick = who;
            stay = 1.5f;
            focus.Active = false;
            actors[who]?.Act("cheer");
            actors[1 - who]?.Act("clap");
            seen.Go(0f, 1f);
        }

        /// <summary>The keys at the lower edge are buttons too.</summary>
        Action Does(UiKey k)
        {
            if (!focus.Active || pick >= 0) return null;
            return k == UiKey.Back ? GoBack : k == UiKey.Accept ? focus.Choose : k == UiKey.Arrows ? focus.Next : (Action)null;
        }

        void GoBack()
        {
            Sfx.Play2D("ui_back", 0.7f);
            flight.Melt(Ui.Eye);
            Action b = back;
            Close();
            b?.Invoke();
        }

        /// <summary>Takes the stage down.</summary>
        public void Close()
        {
            Open = Staged = false;
            focus.Active = false;
            for (int i = 0; i < 2; i++) { actors[i]?.Remove(); actors[i] = null; }
            focus.Focus(null, true);
            Ui.Show(root, false);
        }

        public void Tick(float dt)
        {
            if (!Open) return;
            age += dt;
            if (!Staged)
            {
                if (age < 0.45f) return;
                Stage();
                age = 0f;
            }
            if (pick < 0 && age > 0.9f && !focus.Active)
            {
                seen.Go(1f, 0.7f);
                focus.Active = true;
                focus.Focus(spots[Progress.Now.character == 1 ? 1 : 0], true);
            }
            if (seen.Step(dt)) { root.style.opacity = seen.Now; Ui.Move(head, 0f, (1f - seen.Now) * -10f); }
            spots[0].Tick(dt);
            spots[1].Tick(dt);
            keys.Refresh();
            if (pick >= 0)
            {
                if (stay <= 0f) return;
                stay -= dt;
                if (stay <= 0f) { Action<int> c = chosen; chosen = null; c?.Invoke(pick); }
                return;
            }
            if (!focus.Active) return;
            if (UiKeys.Down(GameInput.Back)) { UiKeys.Swallow(); GoBack(); return; }
            focus.Tick(dt);
        }

        /// <summary>The stage camera and its two actors, after everything else has moved.</summary>
        public void Look(Camera cam, float dt)
        {
            if (!Staged || cam == null) return;
            // the view drifts a little and comes to rest. For stomachs that take no view that moves by itself it stands still from the beginning
            bool calm = Comfort.CalmCamera;
            float t = calm ? 0f : 2f * (1f - Mathf.Exp(-age / 2f)), near = !calm && pick >= 0 ? UiEase.Smooth((1.5f - stay) / 1.5f) * 0.5f : 0f;
            Vector3 eye = middle + new Vector3(Mathf.Sin(t * 0.21f) * 0.32f, 1.46f + Mathf.Sin(t * 0.33f) * 0.05f, -6.1f + Mathf.Sin(t * 0.17f) * 0.12f + near);
            Vector3 look = middle + new Vector3(0f, 0.98f, 0f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
            cam.fieldOfView = 30f;
            for (int i = 0; i < 2; i++)
            {
                Actor a = actors[i];
                if (a == null) continue;
                a.Tick(dt, eye, middle + new Vector3(i == 0 ? Apart : -Apart, 1.35f, 0f));
                Vector3 v = cam.WorldToViewportPoint(a.Feet + Vector3.up * 0.72f);
                Rect r = root.layout;
                Ui.Move(spots[i], v.x * r.width, (1f - v.y) * r.height);
            }
        }
    }
}
