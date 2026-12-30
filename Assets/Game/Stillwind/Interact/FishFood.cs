using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A spot at the pier where breadcrumbs go into the water. Fish and ducks listen to Thrown. Bread or apples that
    /// land in water anywhere count too. +Z of the marker points out over the water.</summary>
    [DisallowMultipleComponent]
    public sealed class FishFood : Thing
    {
        /// <summary>Food has just touched the water here.</summary>
        public static event Action<Vector3> Thrown;
        const int Crumbs = 6;

        readonly Transform[] crumb = new Transform[Crumbs];
        readonly Vector3[] speed = new Vector3[Crumbs];
        readonly float[] life = new float[Crumbs];
        Action toss;
        Action<Vector3, Vector3> release;
        float rest, late;
        bool waiting, told;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Thrown = null;
        internal static void Tell(Vector3 at) => Thrown?.Invoke(at);

        public override string Prompt => "Feed the fish";
        public override float Range => 1.7f;
        public override bool Available => base.Available && rest <= 0f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.7f;

        public override void Interact(IPlayer player)
        {
            rest = 1.6f;
            waiting = true;
            told = false;
            late = 0.9f;
            player.LookAt(transform.position + transform.forward * 3f, 1.2f);
            if (HandItem.Current != null) { toss ??= Toss; Touch(player, transform.position + Vector3.up + transform.forward * 0.5f, toss); }
            else player.Throw(release ??= (from, aim) => Toss());
        }

        void Toss()
        {
            if (!waiting) return;
            waiting = false;
            Vector3 from = Player.Exists && Player.Current.HandR != null ? Player.Current.HandR.position : transform.position + Vector3.up * 1.2f;
            Sfx.Play("stone_throw", from, 0.35f, 1.3f, 14f);
            for (int i = 0; i < Crumbs; i++)
            {
                if (crumb[i] == null)
                {
                    crumb[i] = ThingShapes.Draw("Crumb", ThingShapes.Lump(0.12f, 5, 8), ThingShapes.Paint("straw"), transform, false).transform;
                    crumb[i].localScale = Vector3.one * UnityEngine.Random.Range(0.018f, 0.03f);
                }
                crumb[i].gameObject.SetActive(true);
                crumb[i].position = from;
                speed[i] = transform.forward * UnityEngine.Random.Range(2f, 3.4f) + transform.right * UnityEngine.Random.Range(-0.9f, 0.9f) + Vector3.up * UnityEngine.Random.Range(1.4f, 2.6f);
                life[i] = 9f;
            }
        }

        protected override void Tick(float dt)
        {
            rest -= dt;
            if (waiting && (late -= dt) <= 0f) Toss(); // the arm was busy, the crumbs fly anyway
            for (int i = 0; i < Crumbs; i++)
            {
                if (life[i] <= 0f) continue;
                life[i] -= dt;
                var t = crumb[i];
                if (life[i] <= 0f) { t.gameObject.SetActive(false); continue; }
                Vector3 p = t.position;
                if (speed[i].y > -50f)
                {
                    speed[i].y -= 9.81f * dt;
                    p += speed[i] * dt;
                    bool water = WaterSurface.TryGet(p, out float level, out _);
                    if (water && p.y <= level)
                    {
                        p.y = level;
                        speed[i] = new Vector3(speed[i].x * 0.08f, -99f, speed[i].z * 0.08f);
                        Fx.Ripple(p, 0.22f, 0.3f);
                        if (i % 2 == 0) Sfx.Play("splash_small", p, 0.12f, 1.7f, 14f);
                        if (!told) { told = true; Tell(p); }
                    }
                    else if (!water && p.y < Island.Height(p.x, p.z)) life[i] = 0.01f;
                }
                else
                {
                    // It floats a while, then somebody eats it or it goes under.
                    p += new Vector3(speed[i].x, 0f, speed[i].z) * dt;
                    if (WaterSurface.TryGet(p, out float level, out _)) p.y = level - Mathf.Clamp01(1f - life[i]) * 0.1f;
                }
                t.position = p;
            }
        }

        protected internal override void FellAsleep() { for (int i = 0; i < Crumbs; i++) { life[i] = 0f; if (crumb[i] != null) crumb[i].gameObject.SetActive(false); } }
    }
}
