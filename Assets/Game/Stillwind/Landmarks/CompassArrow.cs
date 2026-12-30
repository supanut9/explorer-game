using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A flick for the arrow of the wind compass. It spins, and before it finds the wind again it points to something that still sleeps.</summary>
    public sealed class CompassArrow : Interactable
    {
        WindCompass compass;
        LandmarkTouch touch;
        Action arrived, flick;

        public override string Prompt => "Spin the arrow";
        public override float Range => 2.4f;
        public override Vector3 Focus => transform.position;
        public override bool Available => base.Available && compass != null && !touch.Waiting;

        internal void Bind(WindCompass owner) => compass = owner;

        public override void Interact(IPlayer player) => touch.Begin(player, Focus + LandmarkMath.Flat(player.Position - Focus).normalized * 0.45f + Vector3.down * 0.3f, arrived ??= () => touch.Arrive(), flick ??= () => compass.Flick());

        void Update() => touch.Tick();
    }
}
