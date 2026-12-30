using UnityEngine;

namespace Stillwind
{
    /// <summary>One of the five singing stones. A hand on it opens a tone inside; the light swells with the sound and the stone trembles.</summary>
    public sealed class SingingStone : Interactable
    {
        static readonly string[] s_Tones = { "stone_tone_1", "stone_tone_2", "stone_tone_3", "stone_tone_4", "stone_tone_5" };
        // Every voice has its own light, so the song can be remembered by ear or by eye.
        static readonly Color[] s_Lights =
        {
            new Color(0.36f, 0.66f, 1f), new Color(0.38f, 0.98f, 0.92f), new Color(0.62f, 1f, 0.50f), new Color(1f, 0.82f, 0.38f), new Color(1f, 0.52f, 0.46f),
        };

        SingingStones circle;
        LandmarkInlay inlay;
        LandmarkShine shine, back;
        LandmarkSpring lean;
        Quaternion rest;
        Vector3 rune, middle, half;
        float sang = -100f, loud, glow;

        /// <summary>0 the lowest note .. 4 the highest.</summary>
        public int Tone { get; private set; }
        public override string Prompt => circle != null && circle.IsAwake ? "Play the stone" : "Touch the stone";
        public override float Range => 2.3f;
        public override bool Available => base.Available && circle != null && circle.Listening;

        internal Color Light => s_Lights[Tone];
        internal Vector3 Foot => transform.position;
        internal Vector3 Rune => transform.position + rest * rune;
        /// <summary>The light it keeps between notes.</summary>
        internal float Keep;

        /// <summary>The spot on the stone nearest to the player, at the height of a hand.</summary>
        public override Vector3 Focus
        {
            get
            {
                var from = transform.position + rest * middle;
                var way = Player.Exists ? LandmarkMath.Flat(Player.Current.Position - from) : Vector3.zero;
                way = way.sqrMagnitude > 0.01f ? Quaternion.Inverse(rest) * way.normalized : Vector3.forward;
                float reach = Mathf.Min(half.x / Mathf.Max(Mathf.Abs(way.x), 0.01f), half.z / Mathf.Max(Mathf.Abs(way.z), 0.01f)) * 0.86f;
                var p = from + rest * way * reach;
                p.y = transform.position.y + Mathf.Min(1.4f, half.y * 1.4f);
                return p;
            }
        }

        internal void Bind(SingingStones owner, int tone)
        {
            circle = owner;
            Tone = tone;
            rest = transform.rotation;
            var box = LandmarkPart.Measure(transform, rest, transform.position);
            if (box.size.y < 0.5f) box = new Bounds(new Vector3(0f, 1.4f, 0f), new Vector3(1f, 2.8f, 0.7f));
            middle = new Vector3(box.center.x, 0f, box.center.z);
            half = box.extents;
            var part = new LandmarkPart(transform, "rune", owner);
            rune = part.Exists ? Quaternion.Inverse(rest) * (part.Pivot - transform.position) + part.Box.center : new Vector3(0f, 1.5f, half.z);
            inlay = new LandmarkInlay(part.Self);
            shine = new LandmarkShine("Rune light", transform, Rune + rest * Vector3.forward * 0.12f, 7.5f, 0f, 0f, 0.25f);
            back = new LandmarkShine("Rune light behind", transform, transform.position + rest * new Vector3(middle.x, Mathf.Min(1.0f, half.y), middle.z - half.z - 0.22f), 6f, 0f, 0f, 0.3f); // many come to it from outside the circle
        }

        public override void Interact(IPlayer player) => circle.Touch(this, player);

        /// <summary>Lets the stone sing. touched: a hand did it, so it also sways a little.</summary>
        internal void Ring(float volume, bool touched)
        {
            sang = Time.time;
            loud = volume;
            Sfx.Play(s_Tones[Tone], Rune, volume, 1f, 62f);
            if (!touched) return;
            lean.Speed -= 7f;
            Fx.Play(FxKind.Notes, Rune + rest * Vector3.forward * 0.3f, Vector3.up, 1f);
            Fx.Play(FxKind.Dust, transform.position + rest * new Vector3(0f, 0.15f, half.z), Vector3.up, 0.5f);
        }

        /// <summary>Sings at a moment of the audio clock, so the light opens when the tone does and not when it was asked for. Returns the wait in seconds.</summary>
        internal float Sing(float volume, double at)
        {
            float wait = Mathf.Clamp((float)(at - AudioSettings.dspTime), 0f, 1.5f);
            sang = Time.time + wait;
            loud = volume;
            AudioDirector.PlayAt(s_Tones[Tone], Rune, at, volume, 1f, 62f);
            return wait;
        }

        /// <summary>A silent glance of light.</summary>
        internal void Blink(float strength, float delay)
        {
            sang = Time.time + delay;
            loud = strength;
        }

        internal void Quiet()
        {
            sang = -100f;
            Keep = glow = 0f;
            lean.Set(0f);
            transform.rotation = rest;
            inlay.Set(Light, 0.05f);
            shine.Set(Light, 0f, 2f);
            back.Set(Light, 0f, 2f);
        }

        internal void Tick(float dt)
        {
            float t = Time.time - sang; // the light opens exactly as fast as the tone does
            float note = t < 0f || t > 9f ? 0f : LandmarkMath.Span(t, 0f, 0.55f) * Mathf.Exp(-Mathf.Max(0f, t - 0.85f) / 1.15f) * loud;
            float goal = Mathf.Max(note, Keep);
            glow = LandmarkMath.Damp(glow, goal, goal > glow ? 11f : 2.8f, dt);
            inlay.Set(Light, 0.05f + 2.6f * glow);
            shine.Set(Light, 0.5f * glow, 2.0f + 1.8f * glow, 2.4f * glow);
            back.Set(Light, 0.42f * glow, 1.8f + 1.4f * glow, 1.8f * glow);

            lean.Step(0f, 70f, 5f, dt);
            float hum = Mathf.Sin(Time.time * 63f) * 0.32f * note;
            if (note > 0.01f || Mathf.Abs(lean.Value) > 0.004f || Mathf.Abs(lean.Speed) > 0.05f) transform.rotation = rest * Quaternion.Euler(lean.Value + hum, 0f, hum * 0.6f);
        }

        void OnDestroy() { shine?.Dispose(); back?.Dispose(); }
    }
}
