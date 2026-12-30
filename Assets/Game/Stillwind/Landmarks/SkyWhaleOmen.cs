using UnityEngine;

namespace Stillwind
{
    /// <summary>What can be felt on the ground shortly before the whale wakes. Its shadow glides over the meadow although nothing flies up there, the
    /// wind runs along with it and birds fly up. It comes from behind the player and goes on toward the sleeping rock, so the eye follows it there.</summary>
    internal sealed class SkyWhaleOmen
    {
        static readonly int Sun_ = Shader.PropertyToID("_SwSunDir");
        const float Behind = 80f, Speed = 14f, Lasts = 13f, High = 60f;

        readonly SkyWhaleShadow shadow;
        readonly Transform dream;
        Vector3 over, way;
        float age = -1f, wait;
        bool came;

        /// <summary>It has begun once already.</summary>
        public bool Told { get; private set; }
        /// <summary>The shadow has not yet gone by.</summary>
        public bool Coming => age >= 0f && Past < 25f;

        float Past => age * Speed - Behind; // metres beyond the player

        public SkyWhaleOmen(Transform parent)
        {
            shadow = new SkyWhaleShadow(parent);
            dream = new GameObject("What it dreams").transform;
            dream.SetParent(parent, false);
            shadow.Tick(dream, 0f);
        }

        public void Begin(Vector3 whale)
        {
            Told = true;
            came = false;
            age = wait = 0f;
            over = Player.Exists ? Player.Current.Position : whale;
            way = whale - over;
            way.y = 0f;
            way = way.sqrMagnitude > 100f ? way.normalized : Vector3.forward;
        }

        /// <summary>A new journey: it can happen again.</summary>
        public void Forget() { Told = false; End(); }

        void End()
        {
            if (age < 0f) return;
            age = -1f;
            WakeZones.Gale = 0f;
            shadow.Tick(dream, 0f);
        }

        public void Tick(bool asleep, float dt)
        {
            if (age < 0f) return;
            age += dt;
            if (!asleep || age > Lasts) { End(); return; }
            Vector3 me = Player.Exists ? Player.Current.Position : over;
            if (Past < 0f) over = Vector3.MoveTowards(over, me, 9f * dt); // it meets whoever walks on, too
            Vector3 foot = over + way * Past, sun = Shader.GetGlobalVector(Sun_);
            foot.y = Mathf.Max(Island.Height(foot.x, foot.z), 0f);
            dream.SetPositionAndRotation(foot + sun * (High / Mathf.Max(sun.y, 0.2f)), Quaternion.LookRotation(way));
            shadow.Tick(dream, 1.25f * LandmarkMath.Span(age, 0f, 2.5f) * (1f - LandmarkMath.Span(age, Lasts - 3.5f, Lasts)));

            float near = LandmarkMath.Smooth(1f - Mathf.Abs(Past) / 60f);
            WakeZones.Gale = 0.6f * near;
            if (!came && Past > -14f)
            {
                came = true;
                WildlifeSystem.Current?.Startle(me + way * 26f, 32f); // ahead of the player, so that friends at their side keep calm
                Cam.Rig?.Shake(0.06f, 2.6f);
                Sfx.Play2D("ice_wind_gust", 0.5f, 0.6f);
            }
            wait -= dt;
            if (near <= 0f || wait > 0f) return;
            wait = 0.09f;
            Vector3 p = foot + Quaternion.LookRotation(way) * new Vector3(Random.Range(-22f, 22f), 0f, Random.Range(-30f, 36f));
            p.y = Island.Height(p.x, p.z);
            float far = LandmarkMath.FlatDistance(p, me);
            if (p.y < 0.4f || far > 60f) return;
            if (far < 24f) Fx.Trample(p, Random.Range(2f, 4f), 0.5f * near);
            float dice = Random.value;
            Fx.Play(dice < 0.4f ? FxKind.Petals : dice < 0.8f ? FxKind.Leaves : FxKind.Grass, p + Vector3.up * 0.5f, (way + Vector3.up * 0.6f).normalized, 1.4f + near);
        }

        public void Dispose() => shadow.Dispose();
    }
}
