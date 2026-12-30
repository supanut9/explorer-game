using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    public enum InteractMode { Tap, Hold }

    /// <summary>Anything the player can do something with. The interactor picks the best one in front of the player.</summary>
    public abstract class Interactable : MonoBehaviour
    {
        public static readonly List<Interactable> All = new List<Interactable>();

        /// <summary>The room it stands in, or null under the open sky. From outside nobody can use it through the wall.</summary>
        public Home Room { get; internal set; }

        /// <summary>What the button does, as a short verb phrase: "Ring", "Sit down", "Pet the cat".</summary>
        public abstract string Prompt { get; }
        public virtual InteractMode Mode => InteractMode.Tap;
        public virtual float HoldSeconds => 0.8f;
        public virtual float Range => 2.2f;
        /// <summary>Where the prompt floats and where the hand reaches.</summary>
        public virtual Vector3 Focus => transform.position + Vector3.up;
        /// <summary>Where the prompt floats when that is not where the hand goes: a lamp high on its hook, say.</summary>
        public virtual Vector3 Label => Focus;
        public virtual bool Available => isActiveAndEnabled;
        /// <summary>Whether it can be used by somebody who stands there. The back of a notice board has nothing to read.</summary>
        public virtual bool From(Vector3 feet) => true;
        /// <summary>True when the view may step aside to show it. Not for doors and seats: one wants to go straight on.</summary>
        public virtual bool Regarded => true;
        /// <summary>How many seconds the view leans in, because this is small and does something worth seeing. 0: it stays where it is.</summary>
        public virtual float Closely => 0f;
        /// <summary>Tap: once per press. Hold: once when the hold completes.</summary>
        public abstract void Interact(IPlayer player);
        /// <summary>Called every frame while a hold action is in progress, 0..1.</summary>
        public virtual void Holding(IPlayer player, float progress) { }
        /// <summary>Called when the player starts or stops looking at this.</summary>
        public virtual void Focused(bool on) { }

        protected virtual void OnEnable() => All.Add(this);
        protected virtual void OnDisable() => All.Remove(this);
    }
}
