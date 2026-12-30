using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stillwind
{
    /// <summary>A handpan, a marimba or a very small piano to play on. Eight notes, all from the scale of the island's music, so nothing sounds wrong.
    /// Keys 1 to 8, or push a direction, or look along the notes and use the use button. Interact or jump gets up again.</summary>
    [DisallowMultipleComponent]
    public sealed class Instrument : Mount
    {
        /// <summary>Somebody plays: note 1 to 8, low to high. Musicians nearby may join in.</summary>
        public static event Action<int> Played;
        /// <summary>The instrument in the player's hands, or null.</summary>
        public static Instrument Current { get; private set; }

        const int Notes = 8;
        static readonly InputAction[] s_Keys = new InputAction[Notes];
        static InputActionMap s_Map;
        const float Stick = 0.27f; // length of a mallet

        readonly Part[] bar = new Part[Notes];
        readonly Sway[] dip = new Sway[Notes];
        readonly Vector3[] spot = new Vector3[Notes];   // where each note is struck, model space
        readonly string[] sound = new string[Notes];
        readonly int[] ring = new int[Notes];           // the notes as the player sees them: clockwise from the nearest one
        readonly float[] angle = new float[Notes];
        Transform handR, handL, malletR, malletL;
        Vector3 atR, atL, middle;
        float hitR, hitL, looked, choose, idle, wobble, depth = 0.3f;
        Sway shake;
        Quaternion rest;
        int aim = 3, sector = -1, played;
        bool pan, piano, left;
        Press use, up, down;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { Played = null; Current = null; s_Map = null; }

        public override string Prompt => piano ? "Play the little piano" : pan ? "Play the steel drum" : "Play the marimba";
        public override float Range => 1.9f;
        public override Vector3 Focus => transform.TransformPoint((spot[3] + spot[4]) * 0.5f) + Vector3.up * 0.3f;

        // The number keys belong to GameInput's own map, so pausing and typing treat them like every other control.
        static void Keys()
        {
            var map = GameInput.Interact != null ? GameInput.Interact.actionMap : null;
            if (map == null || map == s_Map) return;
            s_Map = map;
            bool on = map.enabled;
            map.Disable();
            for (int i = 0; i < Notes; i++)
            {
                string name = "Note" + (i + 1);
                s_Keys[i] = map.FindAction(name) ?? map.AddAction(name, InputActionType.Button, "<Keyboard>/" + (i + 1));
            }
            if (on) map.Enable();
        }

        void Start()
        {
            Keys();
            rest = transform.localRotation;
            piano = Room != null && Called("piano");
            pan = !piano && !Called("marimba");
            bool any = Measure(transform, transform, out Bounds box);
            if (!any) box = new Bounds(new Vector3(0f, 0.4f, 0f), new Vector3(0.6f, 0.3f, 0.6f));
            for (int i = 0; i < Notes; i++)
            {
                sound[i] = (piano ? "piano_" : pan ? "handpan_" : "marimba_") + (i + 1);
                bar[i] = piano ? Room.Piece("key_" + (i + 1), true) : new Part(transform, pan ? null : Named(this, "bar_" + (i + 1)));
                var t = bar[i].T;
                if (t != null && Measure(t, transform, out Bounds b)) spot[i] = new Vector3(b.center.x, b.max.y, piano ? b.max.z - 0.05f : b.center.z);
                else if (pan)
                {
                    // The lowest note is in front, the others go up from side to side, as on a real one.
                    float a = (i + 1) / 2 * (i % 2 == 0 ? 45f : -45f) * Mathf.Deg2Rad;
                    spot[i] = new Vector3(Mathf.Sin(a) * 0.194f, box.max.y - 0.03f, Mathf.Cos(a) * 0.194f);
                }
                else spot[i] = new Vector3(Mathf.Lerp(box.min.x, box.max.x, (i + 0.5f) / Notes), box.max.y, box.center.z);
            }
            middle = (spot[0] + spot[Notes - 1]) * 0.5f;
            depth = pan ? 0.31f : box.extents.z;
            handR = Point("hand_r", transform);
            handL = Point("hand_l", transform);
        }

        public override void Interact(IPlayer player)
        {
            Keys();
            // Play from the side the player came from. Round a handpan every side is right; a marimba has two.
            Vector3 c = transform.TransformPoint(middle), to = Flat(player.Position - c);
            if (to.sqrMagnitude < 0.0025f) to = transform.forward;
            if (!pan) to = transform.forward * (Vector3.Dot(to, transform.forward) >= 0f ? 1f : -1f);
            to = Flat(to).normalized;
            float scale = transform.lossyScale.z, far = (depth + (pan ? 0.11f : 0.27f)) * scale;
            Vector3 way = to, feet = default;
            bool found = false;
            int sides = pan ? Notes : 2;
            for (int n = 0; n < sides * 2 && !found; n++) // the second time round without room for the rucksack
            {
                int i = n % sides;
                way = Quaternion.Euler(0f, pan ? (i + 1) / 2 * (i % 2 == 0 ? 45f : -45f) : i * 180f, 0f) * to;
                Vector3 p = c + way * far;
                p.y = transform.position.y + 0.5f;
                found = Stand(p, out feet, transform) && Fits(feet, transform) && (n >= sides || Fits(feet + way * 0.22f, transform)) && !VillagerSystem.Taken(feet, 0.8f);
            }
            if (!found) { way = to; feet = c + way * far; feet.y = player.Position.y; }
            bool sit = c.y - feet.y < 0.72f, stool = false;
            Vector3 bench = default;
            Quaternion keys = Quaternion.identity;
            if (piano) { way = transform.forward; stool = Room.Spot("piano_stool", out bench, out keys); }
            Order(way);
            if (!pan && !piano) { malletR = malletR != null ? malletR : Mallet(handR, "cloth_coral"); malletL = malletL != null ? malletL : Mallet(handL, "cloth_teal"); }
            Current = this;
            sector = -1;
            played = 0;
            idle = 0f;
            choose = 0f;
            use.Swallow(); up.Swallow(); down.Swallow();
            Vector3 right = Vector3.Cross(Vector3.up, -way);
            atR = Nearest(c + right * 0.2f * scale);
            atL = Nearest(c - right * 0.2f * scale);
            handR.position = atR + Vector3.up * 0.12f;
            handL.position = atL + Vector3.up * 0.12f;
            looked = Cam.Rig != null ? Cam.Rig.Yaw : 0f;
            if (stool) TakeHold(player, PlayerPose.SitBench, transform, bench, keys, handR, handL);
            else TakeHold(player, sit ? PlayerPose.SitGround : PlayerPose.Stand, transform, sit ? feet + Vector3.up * 0.02f : feet, Quaternion.LookRotation(-way, Vector3.up), handR, handL);
            if (Room != null) Frame(2.5f, 1.35f, 60f); else Frame(3.6f, 1.5f, 50f);
            Hint(GameInput.Gamepad ? "[Move] play   [Down] [Up] lower, higher   [Use] the note you look at" : "Play with the keys 1 to 8, or look at a note and click", 6f);
        }

        Vector3 Place(int note) => transform.TransformPoint(spot[note]);

        // Sorts the notes the way they lie before somebody who stands on this side. Pushing the stick or looking along
        // them then always finds the note that is really there.
        void Order(Vector3 side)
        {
            Vector3 c = transform.TransformPoint(middle), right = Vector3.Cross(Vector3.up, -side);
            for (int i = 0; i < Notes; i++)
            {
                Vector3 d = Flat(Place(i) - c);
                float key = pan ? Mathf.Repeat(Vector3.SignedAngle(side, d, Vector3.up) + 22.5f, 360f) : Vector3.Dot(d, right);
                int k = i;
                for (; k > 0 && angle[k - 1] > key; k--) { angle[k] = angle[k - 1]; ring[k] = ring[k - 1]; }
                angle[k] = key;
                ring[k] = i;
            }
        }

        Vector3 Nearest(Vector3 p)
        {
            int best = 0;
            for (int i = 1; i < Notes; i++) if ((Place(i) - p).sqrMagnitude < (Place(best) - p).sqrMagnitude) best = i;
            return Place(best);
        }

        static Transform Mallet(Transform hand, string wool)
        {
            var m = Point("mallet", hand);
            var stick = ThingShapes.Draw("stick", ThingShapes.Lump(0f, 3, 8), ThingShapes.Paint("wood"), m).transform;
            stick.localPosition = Vector3.forward * (Stick * 0.5f - 0.02f);
            stick.localScale = new Vector3(0.0075f, 0.0075f, Stick * 0.5f + 0.02f);
            var head = ThingShapes.Draw("head", ThingShapes.Lump(0.03f, 4, 10), ThingShapes.Paint(wool), m).transform;
            head.localPosition = Vector3.forward * Stick;
            head.localScale = Vector3.one * 0.022f;
            m.localScale = Vector3.zero;
            return m;
        }

        protected override void Ride(float dt)
        {
            if (WantsOff) { GetUp(); return; }
            use.Read(GameInput.Use != null && (GameInput.Use.WasPressedThisFrame() || GameInput.Use.IsPressed()), dt);
            up.Read(GameInput.Up != null && GameInput.Up.IsPressed() && GameInput.Gamepad, dt);
            down.Read(GameInput.Down != null && GameInput.Down.IsPressed(), dt);

            for (int i = 0; i < Notes; i++) if (s_Keys[i] != null && s_Keys[i].WasPressedThisFrame()) Hit(i);

            // Pushing the stick somewhere is a note, and so is moving on to the next direction.
            Vector2 d = Rider.RawInput;
            if (d.sqrMagnitude < 0.2f) sector = -1;
            else if (d.sqrMagnitude > 0.42f)
            {
                float a = Mathf.Repeat(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 22.5f, 360f);
                int s = Mathf.Min(7, (int)(a / 45f));
                if (s != sector) { choose = sector < 0 ? 0.045f : 0.02f; sector = s; } // two keys at once never land in the same frame
            }
            if (choose > 0f && (choose -= dt) <= 0f && sector >= 0) Hit(ring[(sector + Notes / 2) % Notes]); // sector 0 is away from the player

            Look(dt);
            if (use.Down) Hit(aim);
            if (up.Down) Hit(aim = Mathf.Min(aim + 1, Notes - 1));
            if (down.Down) Hit(aim = Mathf.Max(aim - 1, 0));

            idle += dt;
            Hands(dt);
        }

        // Turning the view walks the hands along the notes.
        void Look(float dt)
        {
            var rig = Cam.Rig;
            if (rig == null) return;
            float turn = Mathf.DeltaAngle(looked, rig.Yaw);
            looked = rig.Yaw;
            if (Mathf.Abs(turn) < 0.05f || Since < 0.3f) return;
            float side = Mathf.DeltaAngle(Anchor.eulerAngles.y, rig.Yaw);
            aim = ring[Mathf.Clamp(Mathf.RoundToInt((Mathf.Clamp(side, -42f, 42f) / 84f + 0.5f) * (Notes - 1)), 0, Notes - 1)];
        }

        /// <summary>Plays a note, 1 to 8, on the instrument in the player's hands.</summary>
        public static bool PlayNote(int note)
        {
            if (Current == null || !Current.Ridden || note < 1 || note > Notes) return false;
            Current.Hit(note - 1);
            return true;
        }

        void Hit(int i)
        {
            Vector3 p = Place(i), side = Anchor.right;
            // The hand on that side plays it; in the middle they take turns.
            float x = Vector3.Dot(p - Anchor.position, side);
            left = Mathf.Abs(x) < 0.09f ? !left : x < 0f;
            if (left) { atL = p; hitL = 1f; } else { atR = p; hitR = 1f; }
            aim = i;
            idle = 0f;
            Strike(i, p, 0.9f);
            played++;
            if (played == 3) Progress.Discover("music");
            Played?.Invoke(i + 1);
        }

        void Strike(int i, Vector3 p, float loud)
        {
            Sfx.Play(sound[i], p, loud, 1f, 45f);
            Fx.Play(FxKind.Notes, p + Vector3.up * 0.15f, Vector3.up, 0.55f, Color.HSVToRGB(0.04f + i * 0.085f, 0.45f, 1f));
            dip[i].V -= 0.5f;
            shake.V += pan ? 0.35f : 0.12f;
        }

        void Hands(float dt)
        {
            wobble += dt;
            hitR = Mathf.MoveTowards(hitR, 0f, dt * 4.5f);
            hitL = Mathf.MoveTowards(hitL, 0f, dt * 4.5f);
            // While looking for a note the nearer hand hovers over it.
            if (idle > 0.45f)
            {
                Vector3 p = Place(aim);
                if (Vector3.Dot(p - Anchor.position, Anchor.right) >= 0f) atR = p; else atL = p;
            }
            Move(handR, malletR, atR, hitR, 1f, dt);
            Move(handL, malletL, atL, hitL, -1f, dt);
        }

        void Move(Transform h, Transform mallet, Vector3 at, float hit, float side, float dt)
        {
            // Down fast, up slowly: the shape of a tap.
            float high = 0.11f * (1f - Mathf.Sin(Mathf.Clamp01(hit * 1.25f) * Mathf.PI * 0.5f)) + 0.006f * Mathf.Sin(wobble * 2.3f + side) + 0.015f;
            float quick = 1f - Mathf.Exp(-dt * (hit > 0.55f ? 45f : 13f));
            Vector3 tip = at + Vector3.up * high;
            if (mallet == null) { h.position = Vector3.Lerp(h.position, tip, quick); return; }
            // The hand stays back by the length of the stick, toward its own shoulder, and the wool head does the hitting.
            Vector3 back = Flat(Anchor.position + Anchor.right * (side * 0.18f) - at);
            back = back.sqrMagnitude > 0.01f ? back.normalized : -Anchor.forward;
            h.position = Vector3.Lerp(h.position, at + back * (Stick * 0.96f) + Vector3.up * (0.07f + high * 0.4f), quick);
            Vector3 along = tip - h.position;
            if (along.sqrMagnitude > 0.0004f) h.rotation = Quaternion.Slerp(h.rotation, Quaternion.LookRotation(along, Vector3.up), quick);
            mallet.localScale = Vector3.one * Mathf.MoveTowards(mallet.localScale.x, SteppingOff ? 0f : 1f, dt * 4f);
        }

        void GetUp()
        {
            Vector3 back = Anchor.position - Anchor.forward * 0.25f;
            float yaw = Yaw(Anchor.forward);
            if (Stand(back + Vector3.up * 0.3f, out Vector3 feet, transform) && Fits(feet)) StepOff(feet, yaw, 0.4f, 0.03f);
            else if (WayOut(Anchor.position, yaw + 180f, 0.6f, out feet)) StepOff(feet, yaw, 0.4f, 0.05f);
            else LetGo();
        }

        protected override void Left()
        {
            if (Current == this) Current = null;
            if (malletR != null) malletR.localScale = Vector3.zero;
            if (malletL != null) malletL.localScale = Vector3.zero;
        }

        protected override void Live(float dt)
        {
            for (int i = 0; i < Notes; i++)
            {
                if (!bar[i].Exists || Mathf.Abs(dip[i].X) + Mathf.Abs(dip[i].V) < 0.0005f) continue;
                dip[i].Step(dt, 900f, 22f);
                bar[i].Shift(Vector3.up * Mathf.Clamp(dip[i].X, -0.02f, 0.012f));
            }
            if (Mathf.Abs(shake.X) + Mathf.Abs(shake.V) < 0.0008f) return;
            shake.Step(dt, 240f, 10f);
            if (pan) transform.localRotation = rest * Quaternion.Euler(shake.X * 40f, 0f, shake.X * 24f);
        }

        /// <summary>A stone, an apple or a passing hand can play it too.</summary>
        public override void Bump(Vector3 point, Vector3 velocity)
        {
            int best = 0;
            float d = float.MaxValue;
            for (int i = 0; i < Notes; i++) { float e = (transform.TransformPoint(spot[i]) - point).sqrMagnitude; if (e < d) { d = e; best = i; } }
            Strike(best, transform.TransformPoint(spot[best]), Mathf.Clamp01(velocity.magnitude * 0.1f));
            Played?.Invoke(best + 1);
        }

        protected override void Greet() { if (!Ridden) Strike(Mathf.Abs(Time.frameCount) % 5, transform.TransformPoint(spot[2]), 0.12f); }
    }
}
