using UnityEngine;

namespace Stillwind
{
    /// <summary>A crate of folded paper lanterns with a candle beside it. Light one after dark and somebody answers: first a villager, then all of
    /// them who can see it, and in the end the whole village lets its lanterns go.</summary>
    [DisallowMultipleComponent]
    public sealed class SkyLanterns : Thing
    {
        const int Yours = 4; // whoever answers leaves room for so many more from the player's own hands
        static float s_Sent, s_LastAt;
        static bool s_Told;

        Fire candle;
        Sway lid;
        Transform top;
        float busy, mow;
        System.Action light;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Sent = 0f; s_LastAt = -1000f; s_Told = false; }

        public override string Prompt => "Light a paper lantern";
        public override float Range => 1.8f;
        public override bool Available => base.Available && busy <= 0f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.55f;
        protected internal override bool Busy => busy > 0f;

        void Start()
        {
            var box = ThingShapes.Draw("lantern crate", PlayMesh.Get("Lantern crate", Crate), null, transform);
            var r = box.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("wood"), ThingShapes.Paint("wood_dark") };
            r.enabled = true;
            var solid = gameObject.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, 0.17f, 0f);
            solid.size = new Vector3(0.66f, 0.34f, 0.46f);
            top = ThingShapes.Draw("folded lanterns", PlayMesh.Get("Folded lanterns", Folded), ThingShapes.Paint("paper"), transform).transform;
            var wax = ThingShapes.Draw("candle", PlayMesh.Get("Crate candle", m => m.Lathe(10, new Vector2(0.024f, 0f), new Vector2(0.024f, 0.085f), new Vector2(0.018f, 0.092f), new Vector2(0f, 0.088f))), ThingShapes.Paint("snow"), transform);
            wax.transform.localPosition = new Vector3(0.24f, 0.345f, 0.13f);
            candle = new Fire(transform, new Vector3(0.24f, 0.445f, 0.13f), 0.075f, 1, 2.2f, 4.5f, 0.5f);
        }

        static void Crate(PlayMesh m)
        {
            const float w = 0.33f, d = 0.23f, h = 0.34f;
            for (int i = 0; i < 3; i++)
            {
                float y = 0.01f + i * 0.112f;
                m.Paint = new Color(1f, 0.38f + 0.13f * i, 0.15f, 0f);
                Board(m, new Vector3(-w, y, -d), new Vector3(w, y + 0.102f, -d + 0.02f));
                Board(m, new Vector3(-w, y, d - 0.02f), new Vector3(w, y + 0.102f, d));
                Board(m, new Vector3(-w, y, -d + 0.021f), new Vector3(-w + 0.02f, y + 0.102f, d - 0.021f));
                Board(m, new Vector3(w - 0.02f, y, -d + 0.021f), new Vector3(w, y + 0.102f, d - 0.021f));
            }
            Board(m, new Vector3(-w + 0.02f, 0.02f, -d + 0.02f), new Vector3(w - 0.02f, 0.24f, d - 0.02f));
            m.NextPart();
            m.Paint = new Color(1f, 0.5f, 0.2f, 0f);
            foreach (float x in new[] { -w - 0.008f, w - 0.034f })
            foreach (float z in new[] { -d - 0.008f, d - 0.034f }) Board(m, new Vector3(x, 0f, z), new Vector3(x + 0.042f, h + 0.012f, z + 0.042f));
            Board(m, new Vector3(0.13f, h - 0.012f, 0.02f), new Vector3(w, h + 0.004f, d)); // a shelf for the candle
        }

        internal static void Board(PlayMesh m, Vector3 a, Vector3 b)
        {
            Vector3 P(int i) => new Vector3((i & 1) == 0 ? a.x : b.x, (i & 2) == 0 ? a.y : b.y, (i & 4) == 0 ? a.z : b.z);
            m.Face(P(0), P(2), P(3), P(1));
            m.Face(P(5), P(7), P(6), P(4));
            m.Face(P(4), P(6), P(2), P(0));
            m.Face(P(1), P(3), P(7), P(5));
            m.Face(P(2), P(6), P(7), P(3));
            m.Face(P(4), P(0), P(1), P(5), 0.7f);
        }

        // Three lanterns pressed flat, one on the other, each turned a little.
        static void Folded(PlayMesh m)
        {
            for (int i = 0; i < 4; i++)
            {
                m.Where = Matrix4x4.TRS(new Vector3(-0.08f + 0.012f * (i % 2), 0.24f + i * 0.038f, -0.015f * i + 0.02f), Quaternion.Euler(0f, 31f * i, 0f), Vector3.one);
                m.Paint = new Color(1f, 0.35f + 0.15f * i, 0.1f, 0f);
                m.Lathe(12, new Vector2(0f, 0f), new Vector2(0.165f, 0.002f), new Vector2(0.182f, 0.012f), new Vector2(0.172f, 0.018f), new Vector2(0.182f, 0.025f), new Vector2(0.165f, 0.034f), new Vector2(0.05f, 0.038f), new Vector2(0f, 0.036f));
            }
            m.Where = Matrix4x4.identity;
        }

        public override void Interact(IPlayer player) => Touch(player, transform.position + Vector3.up * 0.4f, light ??= Light);

        void Light()
        {
            var sky = LanternSky.Here();
            Vector3 at = transform.position + transform.rotation * new Vector3(-0.08f, 0.62f, 0f);
            if (sky == null) return;
            busy = 1.4f;
            if (!sky.Send(at)) { Hud.Screen?.Hint("The sky is full. Wait until a few have burnt down.", 3.5f); return; }
            lid.V += 1.6f;
            Sfx.Play("lantern_light", at, 0.8f, AudioMath.Note((int)s_Sent), 26f);
            Sfx.Play("jump_cloth", at, 0.3f, 0.8f, 20f);
            Fx.Play(FxKind.Embers, at, Vector3.up, 0.35f);
            if (Player.Exists) Player.Current.LookAt(at + Vector3.up * 1.4f, 3f);
            if (Clock.Daylight > 0.45f)
            {
                if (!s_Told) { s_Told = true; Hud.Screen?.Hint("Paper lanterns look best at night.", 3.5f); }
                return;
            }
            s_Sent = Time.time - s_LastAt > 150f ? 1f : s_Sent + 1f;
            s_LastAt = Time.time;
            Answer(sky, (int)s_Sent, at);
        }

        // One lantern asks, the others answer.
        void Answer(LanternSky sky, int sent, Vector3 at)
        {
            int friends = 0, wanted = sent * 2 - 1;
            var all = Interactable.All;
            for (int i = 0; i < all.Count && friends < wanted; i++)
            {
                if (!(all[i] is Villager v) || !v.Available || (v.transform.position - at).sqrMagnitude > 4900f) continue;
                Vector3 hands = v.transform.position + v.transform.forward * 0.55f + Vector3.up * 1.05f;
                if (!sky.Send(hands, 1.6f + friends * 0.9f + Random.value, Yours)) break;
                if (v.Rig.Bound && !v.Busy) v.Rig.Gesture("cheer");
                friends++;
            }
            // whoever is too far away to see still sees the lights over the roofs
            int far = sent == 1 ? 2 : sent == 2 ? 3 : sent == 3 ? 9 : sent == 5 ? 16 : 1;
            Vector3 plaza = Island.HasPlace("plaza") ? Island.Place("plaza") : at;
            if (Island.HasPlace("plaza"))
                for (int i = 0; i < far; i++)
                {
                    Vector2 c = Random.insideUnitCircle * 34f;
                    Vector3 roof = plaza + new Vector3(c.x, 0f, c.y);
                    roof.y = Island.Height(roof.x, roof.z) + Random.Range(4f, 7f);
                    if (!sky.Send(roof, 3f + i * 0.7f + Random.value * 1.5f, Yours)) break;
                }
            if (sent == 3) Hud.Screen?.Caption("The village has seen it.", 4f);
            if (sent != 3 && sent != 5) return;
            Sfx.Play2D(sent == 3 ? "chime_4" : "chime_6", 0.3f);
            if (Player.Exists) Player.Current.Emote("cheer");
        }

        protected override void Tick(float dt)
        {
            PlayMesh.KeepDown(ref mow, transform.position, 0.75f);
            busy -= dt;
            float dark = 1f - Clock.Daylight * 0.85f;
            candle.Level = dark * (0.9f + 0.1f * Mathf.PerlinNoise(Time.time * 4f, 3f));
            if (Mathf.Abs(lid.X) + Mathf.Abs(lid.V) < 0.002f) return;
            lid.Step(dt, 160f, 8f);
            top.localRotation = Quaternion.Euler(lid.X * 9f, lid.X * 14f, 0f);
        }

        protected internal override void FellAsleep() { if (candle != null) candle.Level = 0f; }
        protected override void OnDisable() { candle?.Forget(); base.OnDisable(); }
        protected override void Greet() => lid.V += 0.5f;
        public override void Bump(Vector3 point, Vector3 velocity) { lid.V += 1f; Sfx.Play("foot_wood", point, 0.35f, 1.2f, 16f); }
        protected internal override void StartOver() { busy = 0f; s_Sent = 0f; s_Told = false; }
    }
}
