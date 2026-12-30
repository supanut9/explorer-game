using UnityEngine;

namespace Stillwind
{
    /// <summary>What the dog and the fox carry between their teeth. The real thing is put away while it is carried and comes
    /// back into the world when they let go.</summary>
    public sealed class Mouth
    {
        readonly Transform _at;
        readonly GameObject[] _shown = new GameObject[2];
        Food.Kind _what;

        public bool Full { get; private set; }

        /// <summary>Make it before the first pose, while the head still rests as it was modelled.</summary>
        public Mouth(QuadrupedRig rig)
        {
            var head = rig.Bones[QuadSolver.Head];
            if (head == null) return;
            var g = new GameObject("mouth");
            _at = g.transform;
            _at.SetParent(head, false);
            _at.SetPositionAndRotation(rig.MuzzleAtRest, rig.Bones.Root.rotation);
            _at.localScale = Vector3.one / Mathf.Max(head.lossyScale.x, 1e-4f);
        }

        /// <summary>Apples and bread. A coconut is too big and too round.</summary>
        public static bool Fits(Food.Kind what) => what == Food.Kind.Apple || what == Food.Kind.Bread;

        public void Take(Food.Kind what)
        {
            if (_at == null || !Fits(what)) return;
            Empty();
            _what = what;
            Full = true;
            int i = what == Food.Kind.Apple ? 0 : 1;
            if (_shown[i] == null)
            {
                var g = i == 0 ? ThingShapes.Spawn("apple", _at, "fruit_red", Vector3.one * 0.12f) : ThingShapes.Spawn("bread", _at, "straw", new Vector3(0.24f, 0.13f, 0.14f));
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                var r = g.GetComponentInChildren<Renderer>();
                if (r != null) g.transform.position += _at.position - r.bounds.center;
                _shown[i] = g;
            }
            _shown[i].SetActive(true);
        }

        /// <summary>Lets go of it, with a little push.</summary>
        public void Drop(Vector3 push)
        {
            if (!Full) return;
            Vector3 at = _at.position;
            if (Island.Ready) at.y = Mathf.Max(at.y, Island.Height(at.x, at.z) + 0.1f);
            Empty();
            Food.Make(_what, at, push);
        }

        /// <summary>It is simply not there any more. For when nobody looks.</summary>
        public void Empty()
        {
            Full = false;
            foreach (var g in _shown) if (g != null) g.SetActive(false);
        }
    }
}
