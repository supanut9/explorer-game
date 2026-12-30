using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Animals that live together: their members and the places they call home. While nobody can see them they move
    /// to the home nearest to the player, so a handful of animals is enough to fill a whole island.</summary>
    public class Haunts
    {
        public readonly List<Animal> All = new List<Animal>();
        readonly List<Vector3> _homes = new List<Vector3>();
        public Vector3 Here;
        /// <summary>Metres around the home that belong to it.</summary>
        public readonly float Reach;
        protected Unity.Mathematics.Random Rng;

        public Haunts(uint seed, float reach) { Rng = Unity.Mathematics.Random.CreateFromIndex(seed); Reach = reach; }

        public void AddHome(Vector3 at) { if (_homes.Count == 0) Here = at; _homes.Add(at); }
        public void AddHome(string place) { if (Island.HasPlace(place)) AddHome(Island.Place(place)); }
        public bool Homeless => _homes.Count == 0;

        /// <summary>True when any member is close enough to be drawn.</summary>
        public bool Visible
        {
            get { foreach (var a in All) if (a.Present && a.Detail != Detail.Hidden) return true; return false; }
        }

        /// <summary>Another journey begins: forget kind hands and food.</summary>
        public virtual void StartOver() { }

        public virtual void Step(float dt)
        {
            if (!Senses.There || _homes.Count < 2 || Visible) return;
            int best = -1;
            float bestScore = Senses.Distance(Here) * 0.8f;
            for (int i = 0; i < _homes.Count; i++)
            {
                float d = Senses.Distance(_homes[i]);
                if (d < Reach + 28f || (d < 135f && Senses.OnScreen(_homes[i], Reach))) continue;
                if (d < bestScore) { bestScore = d; best = i; }
            }
            if (best < 0 || (_homes[best] - Here).sqrMagnitude < 1f) return;
            Here = _homes[best];
            foreach (var a in All) if (a.Present) a.Arrive();
        }
    }
}
