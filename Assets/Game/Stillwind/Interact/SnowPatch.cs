using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>All the snow there is, as one thing to use: stop for a moment where it lies and a snowball can be made of it.</summary>
    [DisallowMultipleComponent]
    public sealed class SnowPatch : Thing
    {
        Action scoop;
        float look, still, offered;
        bool snow;
        Vector3 refused;

        protected internal override bool Roams => true;
        public override string Prompt => "Make a snowball";
        // Snow lies everywhere up there. Whoever does not want it is not asked at every stop, and never while the island has something to say.
        public override bool Available => base.Available && snow && still > (Progress.Found("snowball") ? 2.2f : 0.6f) && offered < Patience && HandItem.Current == null && !(Hud.Screen?.Loud ?? false);
        const float Patience = 5f, Away = 14f;
        public override float Range => 1.6f;
        public override bool Regarded => false; // whoever makes a snowball wants to throw it where they are looking
        public override Vector3 Focus => transform.position + Vector3.up * 0.25f;

        /// <summary>True where snow lies deep enough to stick.</summary>
        public static bool Snowy(Vector3 p)
        {
            if (!Island.Ready || p.y > Island.Height(p.x, p.z) + 0.6f) return false; // on a pier, a roof or in a house
            Island.WaterLevel(p.x, p.z, out var water);
            if (water != WaterKind.None) return false;
            return Weather.SnowCover > 0.55f || Island.BiomeAt(p) == Biome.Snow || Island.Surface(p.x, p.z) == GroundKind.Snow;
        }

        /// <summary>Flagstones, a rock or a bench between the feet and the snow. Not a question for a snowball: it would find itself.</summary>
        static bool Paved(Vector3 p) => Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit on, 0.9f, 1, QueryTriggerInteraction.Ignore) && !(on.collider is TerrainCollider);

        public override void Interact(IPlayer player)
        {
            offered = 0f;
            player.LookAt(Focus, 0.6f);
            Touch(player, transform.position + Vector3.up * 0.1f, scoop ??= Scoop);
        }

        void Scoop()
        {
            if (!Player.Exists || HandItem.Current != null) return;
            Sfx.Play("foot_snow", transform.position, 0.6f, 1.1f, 18f);
            Fx.Trample(transform.position, 0.3f, 1f, 0.8f);
            SnowInHand.Scoop(Player.Current, transform.position + Vector3.up * 0.15f);
        }

        protected override void Tick(float dt)
        {
            if (!Player.Exists) return;
            var p = Player.Current;
            still = p.Velocity.sqrMagnitude < 0.04f && p.State == MoveState.Ground ? still + dt : 0f;
            if (Available && Game.Playing && (offered += dt) >= Patience) refused = p.Position;
            else if (offered >= Patience && Flat(p.Position - refused).magnitude > Away) offered = 0f;
            if ((look -= dt) > 0f) return;
            look = 0.25f;
            Vector3 at = p.Position + p.Forward * 0.55f;
            snow = Snowy(at) && Snowy(p.Position) && !Paved(at) && !Paved(p.Position);
            if (snow) transform.position = Island.Ground(at);
        }
    }
}
