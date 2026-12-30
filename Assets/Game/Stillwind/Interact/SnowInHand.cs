using UnityEngine;

namespace Stillwind
{
    /// <summary>A handful of snow. Throw it at something, or put it down and start rolling.</summary>
    public sealed class SnowInHand : HandItem
    {
        static SnowInHand s_One;
        Vector3 v;
        bool flying;
        float life;

        public override string Prompt => "Pick up the snowball";
        public override string HeldPrompt => "Roll it bigger";
        public override bool Available => false; // it only exists in the hand and in the air
        protected internal override bool Busy => flying;

        /// <summary>Scoops up a fresh one.</summary>
        internal static void Scoop(IPlayer player, Vector3 from)
        {
            // One that is still in the air finishes its flight, and there is a new one for the hand.
            if (s_One == null || s_One.flying) s_One = ThingShapes.Draw("snowball in hand", ThingShapes.Lump(0.05f, 2, 14), ThingShapes.Paint("snow"), null).AddComponent<SnowInHand>();
            s_One.gameObject.SetActive(true);
            s_One.flying = false;
            s_One.transform.position = from;
            s_One.transform.localScale = Vector3.one * 0.075f;
            s_One.Take(player);
            Fx.Play(FxKind.Snow, from, Vector3.up, 0.5f);
        }

        // A ball that rolls needs ground: not a lake, not a cliff, not the back of a whale. Whoever leans against a fence makes it beside them, not behind the fence.
        static bool Room(IPlayer player, out Vector3 at)
        {
            Vector3 feet = at = player.Position;
            if (player.State != MoveState.Ground || !Island.Ready || feet.y > Island.Height(feet.x, feet.z) + 0.6f) return false;
            for (int i = 0; i < 8; i++)
            {
                Vector3 d = Quaternion.Euler(0f, (i + 1) / 2 * (i % 2 == 0 ? 45f : -45f), 0f) * player.Forward; // straight on, then more and more to the sides
                at = feet + d * 0.75f;
                float ground = Island.Height(at.x, at.z);
                if (at.y <= ground + 1.1f && Still(new Vector3(at.x, ground, at.z)) <= 0.3f && !InTheWay(feet + Vector3.up * 0.55f, d, 0.8f, 0.2f)) return true;
            }
            return false;
        }

        protected override void Act(IPlayer player)
        {
            if (!Room(player, out Vector3 at))
            {
                Hud.Screen?.Hint("A big snowball needs solid ground", 2.6f);
                return;
            }
            Empty();
            gameObject.SetActive(false);
            Snowball.Begin(player, at);
        }

        protected override Vector3 Toss(Vector3 aim, float charge) => aim * Mathf.Lerp(6f, 17f, charge) + Vector3.up * 1.5f;
        protected override void Taken() => flying = false;
        protected override void Dropped(Vector3 at) { Fx.Play(FxKind.Snow, at, Vector3.down, 0.4f); gameObject.SetActive(false); }
        protected override void Thrown(Vector3 from, Vector3 velocity) { v = velocity; flying = true; life = 6f; }

        protected override void Tick(float dt)
        {
            if (!flying) return;
            v.y -= 9.81f * dt;
            Vector3 p = transform.position, q = p + v * dt;
            transform.Rotate(v.magnitude * 40f * dt, 0f, 0f, Space.Self);
            Transform self = Player.Exists ? Player.Current.Root : null;
            if (Physics.SphereCast(p, 0.07f, v, out RaycastHit hit, v.magnitude * dt, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !Mine(hit.transform, self)) { Knock(hit.collider, hit.point, v); Splat(hit.point, hit.normal); return; }
            if (WaterSurface.TryGet(q, out float level, out _) && q.y < level) { Fx.Ripple(new Vector3(q.x, level, q.z), 0.5f, 0.6f); Sfx.Play("splash_small", q, 0.35f, 1.3f, 30f); Splat(q, Vector3.up); return; }
            if (Island.Ready && q.y < Island.Height(q.x, q.z)) { Splat(Island.Ground(q), Vector3.up); return; }
            transform.position = q;
            if ((life -= dt) < 0f) { flying = false; End(); }
        }

        void Splat(Vector3 at, Vector3 normal)
        {
            flying = false;
            Fx.Play(FxKind.Snow, at, normal, 0.9f);
            Fx.Shake(at, 1.5f);
            Sfx.Play(Snowball.Thud, at, 0.5f, 1.4f * Vary(), 30f);
            End();
        }

        // The last one is kept for the next handful.
        void End() { if (s_One == this) gameObject.SetActive(false); else Destroy(gameObject); }

        protected internal override void StartOver() { flying = false; Empty(); End(); }
    }
}
