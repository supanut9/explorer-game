using UnityEngine;

namespace Stillwind
{
    /// <summary>An old chest with a heavy lid and one small thing somebody wanted to keep. What was taken is remembered as
    /// the flag "chest_" plus the object's name, so give each chest its own name (or id).</summary>
    [DisallowMultipleComponent]
    public sealed class Chest : Thing
    {
        [Tooltip("Name in the save file. Empty: the object's name, plus its position when several chests share a name.")] public string id;
        [Tooltip("What lies inside: ribbon, button, pebble, shell, feather, marble, key, coin. Empty: chosen by the name.")] public string keepsake;

        static readonly (string id, string title, string note)[] s_Finds =
        {
            ("ribbon", "A kite ribbon", "Still smells of sky."), ("button", "A brass button", "From a very grand coat."), ("pebble", "A very nice pebble", "The nicest, in fact."),
            ("shell", "A pink shell", "The sea is still in there."), ("feather", "A blue feather", "No bird here is this blue."), ("marble", "A glass marble", "There is a storm inside."),
            ("key", "A small key", "It opens something. Somewhere."), ("coin", "A worn coin", "The face on it is a whale."),
        };

        Part lid;
        Vector3 axis = Vector3.right;
        const float Lies = 0.7f; // seconds: the lid needs the first 0.3
        float sign = -1f, angle, speed, effort = -1f, rise = -1f, glint, mow;
        bool open, taken, built;
        Flame light;
        Transform glow, find;
        Vector3 inside, findFrom;
        int what;
        System.Action lift;

        string Flag => "chest_" + id;
        public override string Prompt => !open ? "Open the chest" : "Close the chest";
        public override bool Available => base.Available && effort < 0f && rise < 0f;
        public override float Range => 1.8f;
        public override Vector3 Focus => transform.TransformPoint(inside) + Vector3.up * 0.35f;
        protected internal override bool Busy => effort >= 0f || rise >= 0f;

        void Start()
        {
            lid = new Part(this, "lid");
            Vector3 p = transform.position;
            if (string.IsNullOrEmpty(id)) id = name.Length > 6 ? name : $"{name}_{Mathf.RoundToInt(p.x)}_{Mathf.RoundToInt(p.z)}";
            inside = Measure(transform, transform, out Bounds box) ? new Vector3(box.center.x, Mathf.Lerp(box.min.y, box.max.y, 0.45f), box.center.z) : Vector3.up * 0.3f;
            if (lid.Exists && Measure(lid.T, transform, out Bounds l))
            {
                // The lid turns up and away from its hinge, wherever the hinge is.
                Vector3 c = l.center - transform.InverseTransformPoint(lid.T.position);
                if (Mathf.Abs(c.x) > Mathf.Abs(c.z)) { axis = Vector3.forward; sign = c.x > 0f ? 1f : -1f; }
                else { axis = Vector3.right; sign = c.z > 0f ? -1f : 1f; }
            }
            // The chests share the finds out from west to east: no two hold the same, and the journal's list comes true.
            int before = 0;
            foreach (var it in All) if (it is Chest other && other != this && other.transform.position.x < p.x) before++;
            what = before % s_Finds.Length;
            for (int i = 0; i < s_Finds.Length; i++) if (s_Finds[i].id == keepsake) what = i;
            light = new Flame { Bright = 1.3f, Range = 4f, Colour = new Color(1f, 0.82f, 0.5f), At = transform.TransformPoint(inside) + Vector3.up * 0.15f };
            glow = ThingShapes.Draw("glow", ThingShapes.Cards(1, 0f), ThingShapes.Card(ThingShapes.CardKind.Glow), transform, false).transform;
            glow.localPosition = inside;
            glow.gameObject.SetActive(false);
            built = true;
            Settle();
        }

        void Settle()
        {
            taken = open = Progress.Has(Flag);
            angle = open ? 104f : 0f;
            speed = 0f;
            effort = rise = -1f;
            lid.Turn(Quaternion.AngleAxis(sign * angle, axis));
            if (find != null) Destroy(find.gameObject);
            Shine(0f);
        }

        protected internal override void StartOver() { if (built) Settle(); }
        protected override void OnDisable() { if (light != null) FireLights.Remove(light); base.OnDisable(); }

        public override void Interact(IPlayer player) => Touch(player, transform.TransformPoint(inside) + Vector3.up * 0.2f + Flat(player.Position - transform.position).normalized * 0.25f, lift ??= Lift);

        void Lift()
        {
            if (Busy) return;
            if (open) { open = false; speed = 0f; Sfx.Play("wood_creak", transform.position, 0.6f, 0.9f, 22f); return; }
            open = true;
            effort = 0f;
            Sfx.Play("chest_open", transform.position, 0.9f, Vary(0.03f), 30f);
        }

        protected override void Tick(float dt)
        {
            if (!built) return;
            PlayMesh.KeepDown(ref mow, transform.position, 0.6f); // or blades stand in the open chest
            if (effort >= 0f)
            {
                // It is heavy: it gives a little, sinks back, and then it goes.
                effort += dt;
                float t = effort;
                angle = t < 0.32f ? 8f * Ease(t / 0.32f) : t < 0.55f ? Mathf.Lerp(8f, 4f, Ease((t - 0.32f) / 0.23f)) : angle;
                if (t < 0.55f) Shine(0.25f * angle / 8f);
                else { effort = -1f; speed = 90f; if (!taken) { rise = 0f; Give(); } }
            }
            else if (open && (angle < 103.9f || Mathf.Abs(speed) > 0.5f))
            {
                speed += ((104f - angle) * 34f - speed * 6.2f) * dt;
                angle += speed * dt;
                if (angle > 112f) { angle = 112f; if (speed > 60f) Sfx.Play("wood_creak", transform.position, 0.4f, 1.2f, 18f); speed *= -0.25f; }
                if (rise < 0f) Shine(0.4f * Mathf.Clamp01(angle / 104f));
            }
            else if (!open && angle > 0f)
            {
                speed -= 420f * dt;
                angle += speed * dt;
                if (angle <= 0f)
                {
                    angle = 0f;
                    if (speed < -90f)
                    {
                        Sfx.Play("wood_creak", transform.position, 0.8f, 0.75f, 26f);
                        Fx.Play(FxKind.Dust, transform.TransformPoint(inside), transform.forward, 0.6f);
                        speed *= -0.12f; // the lid claps once
                        angle = 0.1f;
                    }
                    else speed = 0f;
                }
                Shine(0.4f * angle / 104f);
            }
            else if (open && rise < 0f && light != null && light.Power > 0f) Shine(light.Power - dt * 0.16f); // empty now, so the glow dies down
            lid.Turn(Quaternion.AngleAxis(sign * angle, axis));
            if (rise >= 0f) Rise(dt);
        }

        void Give()
        {
            if (find != null) Destroy(find.gameObject);
            find = Shape(s_Finds[what].id);
            find.SetParent(transform, true);
            findFrom = transform.TransformPoint(inside) - Vector3.up * 0.06f;
            find.position = findFrom;
            Progress.Set(Flag);
            taken = true;
            Fx.Play(FxKind.GlowBurst, findFrom + Vector3.up * 0.1f, Vector3.up, 0.9f);
        }

        // For a moment it lies there in the straw, leaning back. Then it comes up into the light, turns once so you can have a look, and goes into the bag.
        void Rise(float dt)
        {
            rise += dt;
            if (find == null) { rise = -1f; return; }
            float t = Mathf.Max(0f, rise - Lies), up = Ease(t / 1.1f), leave = Ease((t - 2.1f) / 0.55f);
            Vector3 p = findFrom + Vector3.up * (0.72f * up + 0.03f * Mathf.Sin(t * 3f));
            if (Player.Exists) p = Vector3.Lerp(p, Player.Current.Position + Vector3.up * 1f, leave * leave);
            find.position = p;
            find.rotation = Quaternion.Slerp(transform.rotation * Quaternion.Euler(-60f, 0f, 0f), Quaternion.Euler(12f, transform.eulerAngles.y + t * 150f, 0f), Ease(t / 0.5f));
            find.localScale = Vector3.one * (1.5f * (1f - 0.85f * leave) / Mathf.Max(0.01f, transform.lossyScale.y));
            Shine(Mathf.Lerp(1f, 0.4f, leave));
            if ((glint -= dt) <= 0f) { glint = 0.3f; Fx.Play(FxKind.Sparkle, p, Vector3.up, 0.45f); }
            if (Player.Exists && t < 2f) Player.Current.LookAt(p, 0.3f);
            if (t < 2.65f) return;
            rise = -1f;
            Destroy(find.gameObject);
            find = null;
            Sfx.Play("pick_up", p, 0.9f, 1.05f, 20f);
            Hud.Screen?.Toast(s_Finds[what].title, s_Finds[what].note, "find_" + s_Finds[what].id);
            Progress.Discover("chest");
        }

        void Shine(float level)
        {
            if (light == null) return;
            light.Power = level;
            bool on = level > 0.02f;
            if (on) FireLights.Add(light); else FireLights.Remove(light);
            if (glow.gameObject.activeSelf != on) glow.gameObject.SetActive(on);
            glow.localScale = Vector3.one * (0.5f + 1.1f * level) / Mathf.Max(0.01f, transform.lossyScale.y);
        }

        static Transform Shape(string id)
        {
            var root = new GameObject("keepsake").transform;
            void Bit(string paint, Vector3 at, Vector3 size, Vector3 turn)
            {
                var t = ThingShapes.Draw(paint, ThingShapes.Lump(0.02f, 6, 16), ThingShapes.Paint(paint), root, false).transform;
                t.localPosition = at;
                t.localScale = size * 0.5f;
                t.localEulerAngles = turn;
            }
            switch (id)
            {
                case "ribbon":
                    for (int i = 0; i < 7; i++) Bit("cloth_coral", new Vector3((i - 3) * 0.045f, Mathf.Sin(i * 1.1f) * 0.035f, 0f), new Vector3(0.07f, 0.035f, 0.012f), new Vector3(0f, 0f, Mathf.Cos(i * 1.1f) * 40f));
                    break;
                case "button":
                    Bit("metal_brass", Vector3.zero, new Vector3(0.13f, 0.13f, 0.03f), Vector3.zero);
                    for (int i = 0; i < 4; i++) Bit("stone_dark", new Vector3(i % 2 == 0 ? -0.017f : 0.017f, i < 2 ? -0.017f : 0.017f, 0f), new Vector3(0.018f, 0.018f, 0.036f), Vector3.zero);
                    break;
                case "shell":
                    for (int i = 0; i < 5; i++) Bit("shell", new Vector3(Mathf.Sin((i - 2) * 0.45f) * 0.05f, Mathf.Cos((i - 2) * 0.45f) * 0.05f, 0f), new Vector3(0.05f, 0.13f, 0.04f), new Vector3(0f, 0f, -(i - 2) * 26f));
                    break;
                case "feather":
                    Bit("crystal", Vector3.zero, new Vector3(0.05f, 0.2f, 0.012f), new Vector3(0f, 0f, 12f));
                    Bit("snow", new Vector3(0.025f, -0.12f, 0f), new Vector3(0.008f, 0.09f, 0.008f), new Vector3(0f, 0f, 12f));
                    break;
                case "marble": Bit("crystal", Vector3.zero, Vector3.one * 0.1f, Vector3.zero); break;
                case "key":
                    Bit("metal_brass", new Vector3(0f, 0.06f, 0f), new Vector3(0.075f, 0.075f, 0.018f), Vector3.zero);
                    Bit("metal_brass", new Vector3(0f, -0.03f, 0f), new Vector3(0.02f, 0.16f, 0.018f), Vector3.zero);
                    Bit("metal_brass", new Vector3(0.022f, -0.09f, 0f), new Vector3(0.045f, 0.02f, 0.016f), Vector3.zero);
                    break;
                case "coin": Bit("metal_brass", Vector3.zero, new Vector3(0.12f, 0.12f, 0.016f), Vector3.zero); break;
                default: Bit("stone", Vector3.zero, new Vector3(0.13f, 0.09f, 0.1f), Vector3.zero); break;
            }
            return root;
        }

        protected override void Greet() { if (!open && angle <= 0f) { speed = 60f; angle = 0.05f; } }
        public override void Bump(Vector3 point, Vector3 velocity) => Sfx.Play("wood_creak", point, 0.5f, 1.2f, 22f);
    }
}
