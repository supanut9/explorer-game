using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>At dusk the village lamps catch one after another, from the plaza outward, and at dawn they go out again.
    /// Lamps the player has touched are left as they are until the next round. Light three by hand, one after another, and the
    /// others nearby take the hint.</summary>
    public sealed class LampLighter : MonoBehaviour
    {
        const float DuskHour = 18.1f, DawnHour = 6.4f; // while the sky is still golden
        static readonly Comparison<Lantern> s_Outward = (a, b) => a.FromPlaza.CompareTo(b.FromPlaza);

        readonly List<Lantern> round = new List<Lantern>(48);
        readonly Transform[] moths = new Transform[3];
        bool dark;
        int next;
        float wait, look;

        public static bool Dark => Clock.Hour > DuskHour || Clock.Hour < DawnHour;

        const float Patience = 25f; // between two lamps lit by hand
        static Lantern s_From;
        static int s_Row, s_Left;
        static float s_RowAt, s_Wait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_From = null; s_Row = s_Left = 0; s_RowAt = -100f; }

        void Start() => dark = Dark;
        void OnEnable() => Progress.Reset += Forget;
        void OnDisable() => Progress.Reset -= Forget;

        /// <summary>The player has lit this one. The next dark one along the way answers with a glimmer.</summary>
        internal static void ByHand(Lantern lamp)
        {
            s_Row = Time.time - s_RowAt < Patience ? s_Row + 1 : 1;
            s_RowAt = Time.time;
            if (s_Row < 3) { Unlit(lamp.transform.position)?.Glimmer(); return; }
            s_Row = 0;
            s_From = lamp;
            s_Left = 24;
            s_Wait = 0.7f;
        }

        // From lamp to lamp, always the nearest dark one.
        static void Pass(float dt)
        {
            if (s_Left <= 0 || (s_Wait -= dt) > 0f) return;
            var next = s_From != null ? Unlit(s_From.transform.position) : null;
            if (next == null) { s_Left = 0; return; }
            s_From = next;
            s_Left--;
            s_Wait = UnityEngine.Random.Range(0.25f, 0.5f);
            next.Set(true);
        }

        static Lantern Unlit(Vector3 p)
        {
            Lantern best = null;
            float bestAt = 18f * 18f;
            foreach (var l in Lantern.Lamps)
            {
                if (l.Burning) continue;
                float d = (l.transform.position - p).sqrMagnitude;
                if (d < bestAt) { bestAt = d; best = l; }
            }
            return best;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            wait -= dt;
            if (wait <= 0f) Light();
            Pass(dt);
            look -= dt;
            if (look <= 0f) { look = 0.7f; Moths(); }
        }

        void Light()
        {
            wait = 0.2f;
            if (Dark != dark)
            {
                dark = Dark;
                next = 0;
                round.Clear();
                foreach (var l in Lantern.Lamps) if (l.Village && l.Burning != dark) round.Add(l);
                round.Sort(s_Outward);
            }
            if (next >= round.Count) return;
            var lamp = round[next++];
            if (lamp != null) lamp.Set(dark);
            // About fifteen seconds for the whole village, quicker when there are many.
            wait = Mathf.Clamp((dark ? 15f : 9f) / round.Count, 0.12f, 0.9f) * UnityEngine.Random.Range(0.6f, 1.4f);
        }

        // Three clouds of moths move between the nearest burning lamps. They live in the shader and cost nothing here.
        void Moths()
        {
            if (!Clock.IsNight || !Player.Exists) { foreach (var m in moths) if (m != null) m.gameObject.SetActive(false); return; }
            Vector3 p = Player.Current.Position;
            for (int i = 0; i < moths.Length; i++)
            {
                Lantern best = null;
                float bestAt = 24f * 24f;
                foreach (var l in Lantern.Lamps)
                {
                    if (!l.Burning) continue;
                    float d = (l.transform.position - p).sqrMagnitude;
                    if (d >= bestAt || Taken(l, i)) continue;
                    bestAt = d;
                    best = l;
                }
                var m = moths[i];
                if (best == null) { if (m != null) m.gameObject.SetActive(false); continue; }
                if (m == null)
                {
                    m = moths[i] = ThingShapes.Draw("Moths", ThingShapes.Cards(5, 0f), ThingShapes.Card(ThingShapes.CardKind.Moths), transform, false).transform;
                    m.localScale = Vector3.one * 0.5f;
                }
                m.gameObject.SetActive(true);
                m.position = best.FlameAt;
            }
        }

        bool Taken(Lantern l, int before)
        {
            for (int k = 0; k < before; k++) if (moths[k] != null && moths[k].gameObject.activeSelf && (moths[k].position - l.FlameAt).sqrMagnitude < 0.5f) return true;
            return false;
        }
    }
}
