using UnityEngine;

namespace Stillwind
{
    /// <summary>A bowl of soapsuds on a stool, with a hoop in it. Now and then a bubble climbs out by itself, so that people notice.</summary>
    [DisallowMultipleComponent]
    public sealed class SoapBowl : Thing
    {
        const float Rim = 0.17f, High = 0.12f;
        BubbleHoop hoop;
        float next = 2f, stir, mow;
        System.Action stirs;
        /// <summary>Where the bowl stands.</summary>
        internal Transform Top { get; private set; }

        public override string Prompt => Leaning ? "Take the bubble hoop" : "Make soap bubbles";
        public override float Range => 1.5f;
        public override bool Regarded => false;
        public override Vector3 Focus => transform.position + Vector3.up * 0.66f;
        protected internal override float WakeRadius => 45f;
        /// <summary>The hoop is at home: the bowl hands it out.</summary>
        internal bool Leaning => hoop != null && !hoop.Carried && (hoop.transform.position - Top.position).sqrMagnitude < 0.3f;

        void Start()
        {
            Top = PlayMesh.Stool(transform);
            var bowl = ThingShapes.Draw("bowl", PlayMesh.Get("Soap bowl", m => m.Lathe(22, new Vector2(0f, 0.004f), new Vector2(0.095f, 0.004f), new Vector2(0.105f, 0.02f), new Vector2(0.15f, 0.07f), new Vector2(Rim, High),
                new Vector2(Rim - 0.005f, High + 0.006f), new Vector2(Rim - 0.016f, High), new Vector2(0.135f, 0.072f), new Vector2(0.09f, 0.03f), new Vector2(0f, 0.024f))), ThingShapes.Paint("clay"), Top);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.4f, r = i == 0 ? 0f : 0.045f + 0.07f * (i % 3) / 2f, s = 0.030f + 0.012f * ((i * 5) % 4);
                var suds = ThingShapes.Draw("suds", ThingShapes.Lump(0.04f, 21 + i % 3, 12), ThingShapes.Paint("snow"), bowl.transform, false);
                suds.transform.localPosition = new Vector3(Mathf.Cos(a) * r, 0.088f, Mathf.Sin(a) * r);
                suds.transform.localScale = new Vector3(s, s * 0.7f, s);
            }
            hoop = BubbleHoop.Make(this);
            hoop.Rest();
        }

        void OnDestroy() { if (hoop != null) Destroy(hoop.gameObject); }

        public override void Interact(IPlayer player)
        {
            if (Leaning) hoop.Interact(player); else Touch(player, Top.position + Vector3.up * High, stirs ??= Stir);
        }

        void Stir()
        {
            stir = 1.2f;
            next = 0f;
            Sfx.Play("splash_small", Top.position, 0.22f, 1.9f * Vary(), 14f);
        }

        protected override void Tick(float dt)
        {
            PlayMesh.KeepDown(ref mow, transform.position, 0.6f);
            stir -= dt;
            next -= dt;
            if (next > 0f || !Player.Exists) return;
            next = stir > 0f ? 0.07f : Random.Range(2.5f, 6f);
            if (stir <= 0f && (Player.Current.Position - transform.position).sqrMagnitude > 900f) return;
            Vector2 c = Random.insideUnitCircle * 0.1f;
            SoapBubbles.Here()?.Blow(Top.position + new Vector3(c.x, High + 0.03f, c.y), new Vector3(c.x * 3f, stir > 0f ? 1.6f : 0.6f, c.y * 3f), Random.Range(0.03f, stir > 0f ? 0.11f : 0.07f));
        }

        public override void Bump(Vector3 point, Vector3 velocity) => Stir();
        protected override void Greet() => next = Mathf.Min(next, 0.2f);
    }
}
