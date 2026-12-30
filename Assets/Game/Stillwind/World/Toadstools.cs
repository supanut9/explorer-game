using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The small red mushrooms of the forest. They give under a leg that brushes past, and whoever comes down on one hops off it again.
    /// The big ones that throw people high into the air are BounceMushroom. Scatter plants them and tells this list where.</summary>
    [DefaultExecutionOrder(10)] // after the player has moved
    public sealed class Toadstools : MonoBehaviour
    {
        struct One { public Transform Body; public Vector3 At; public float Scale, Squash, Speed; public bool Moves, Touched; }

        // of the model: how high the cap stands, and how far from the middle a foot still finds it
        const float High = 0.46f, Wide = 0.30f, Foot = 0.17f, Up = 7.3f, Along = 8.6f;

        readonly List<One> all = new List<One>();
        float fell, quiet, stood;
        int last = -1, hops;

        /// <summary>Those of the scene that is open. A search by type leaves out things that are never saved, and these are.</summary>
        public static Toadstools Now { get; private set; }
        public int Count => all.Count;
        public Vector3 Place(int i) => all[i].At;

        public void Plant(Transform body, float scale) => all.Add(new One { Body = body, At = body.position, Scale = scale });

        void OnEnable() => Now = this;
        void OnDisable() { if (Now == this) Now = null; }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            quiet -= dt;
            IPlayer p = Game.Playing && Player.Exists ? Player.Current : null;
            Vector3 feet = Vector3.zero, v = Vector3.zero;
            bool comes = false;
            if (p != null)
            {
                feet = p.Position;
                v = p.Velocity;
                bool flies = p.State == MoveState.Air || p.State == MoveState.Glide, lands = p.State == MoveState.Ground && fell < -2f; // the ground may have been quicker
                comes = quiet <= 0f && (flies && v.y < -1f || lands);
                fell = flies ? v.y : 0f;
                stood = flies ? 0f : stood + dt;
                if (stood > 0.4f) last = -1;
            }
            for (int i = 0; i < all.Count; i++)
            {
                One m = all[i];
                bool touched = false;
                if (p != null)
                {
                    float x = feet.x - m.At.x, z = feet.z - m.At.z, reach = Wide * m.Scale + Foot;
                    if (x < reach && x > -reach && z < reach && z > -reach && x * x + z * z < reach * reach)
                    {
                        float above = feet.y - m.At.y;
                        if (comes && above < High * m.Scale + 0.06f && above > -0.5f) { Hop(p, v, i, ref m); comes = false; }
                        touched = above < High * m.Scale && above > -0.5f && p.State != MoveState.Attached;
                        if (touched && !m.Touched && !m.Moves && v.sqrMagnitude > 1f) { m.Speed -= 3.2f; m.Moves = true; }
                    }
                }
                if (m.Moves) Shape(ref m, dt);
                if (m.Moves || touched != m.Touched) { m.Touched = touched; all[i] = m; }
            }
        }

        void Hop(IPlayer p, Vector3 v, int which, ref One m)
        {
            quiet = 0.25f;
            hops = which == last ? hops + 1 : 0;
            last = which;
            m.Speed = -9f;
            m.Moves = true;
            // Straight on, but not so fast that the next one is out of reach. On the same one again and again it dies away, unless jump is held.
            float up = GameInput.JumpHeld ? Along : Up * Mathf.Pow(0.68f, hops);
            if (up > 2f) p.Launch(new Vector3(v.x * 0.7f, up, v.z * 0.7f));
            Vector3 top = m.At + Vector3.up * (High * m.Scale);
            Sfx.Play("mushroom_boing", top, 0.5f * Mathf.Pow(0.75f, hops), 1.7f - 0.25f * m.Scale + Random.Range(-0.05f, 0.05f), 30f);
            Fx.Play(FxKind.Dust, top, Vector3.up, 0.5f);
            Fx.Shake(m.At, 1.2f);
            if (Progress.Found("mushroom") || Progress.Has("small_hop")) return;
            Progress.Set("small_hop");
            Hud.Screen?.Caption("Boing. And that was only a small one.", 3f);
        }

        // What it loses in height it gains in width.
        static void Shape(ref One m, float dt)
        {
            m.Speed += (-m.Squash * 320f - m.Speed * 9f) * dt;
            m.Squash = Mathf.Clamp(m.Squash + m.Speed * dt, -0.5f, 0.45f);
            if (Mathf.Abs(m.Squash) < 0.003f && Mathf.Abs(m.Speed) < 0.05f) { m.Squash = m.Speed = 0f; m.Moves = false; }
            if (m.Body == null) return;
            float high = 1f + m.Squash, wide = 1f / Mathf.Sqrt(high);
            m.Body.localScale = new Vector3(wide, high, wide) * m.Scale;
        }
    }
}
