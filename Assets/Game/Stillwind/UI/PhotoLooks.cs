using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stillwind
{
    /// <summary>The five looks of the camera, its light and its focus: one volume that lies over the game's own colours. Every look
    /// is an addition to what the island already looks like, so Natural is exactly the picture before the eyes.</summary>
    sealed class PhotoLooks
    {
        public static readonly string[] Names = { "Natural", "Golden", "Watercolour", "Moonlight", "Old Film" };

        struct Look
        {
            public float Light, Contrast, Colour, Warmth, Tint, Edge, Grain, Glow, GlowFrom, Tone;
            public Color Filter, Shade, Shine, EdgeColour;

            public static Look Between(Look a, Look b, float t) => new Look
            {
                Light = Mathf.Lerp(a.Light, b.Light, t), Contrast = Mathf.Lerp(a.Contrast, b.Contrast, t), Colour = Mathf.Lerp(a.Colour, b.Colour, t),
                Warmth = Mathf.Lerp(a.Warmth, b.Warmth, t), Tint = Mathf.Lerp(a.Tint, b.Tint, t), Edge = Mathf.Lerp(a.Edge, b.Edge, t),
                Grain = Mathf.Lerp(a.Grain, b.Grain, t), Glow = Mathf.Lerp(a.Glow, b.Glow, t), GlowFrom = Mathf.Lerp(a.GlowFrom, b.GlowFrom, t),
                Tone = Mathf.Lerp(a.Tone, b.Tone, t), Filter = Color.Lerp(a.Filter, b.Filter, t), Shade = Color.Lerp(a.Shade, b.Shade, t),
                Shine = Color.Lerp(a.Shine, b.Shine, t), EdgeColour = Color.Lerp(a.EdgeColour, b.EdgeColour, t)
            };
        }

        // Light, contrast, colour and edge are added to the game's grading. Glow multiplies it. Tone says how far the shadow and
        // highlight colours of the look replace those of the game.
        static readonly Look[] s_Looks =
        {
            new Look { Glow = 1f, Filter = Color.white, Shade = Color.grey, Shine = Color.grey, EdgeColour = Color.black },
            new Look { Light = 0.10f, Contrast = 3f, Colour = 8f, Warmth = 30f, Tint = 4f, Edge = 0.08f, Glow = 1.7f, GlowFrom = -0.12f, Tone = 1f, Filter = new Color(1f, 0.97f, 0.91f),
                Shade = new Color(0.52f, 0.45f, 0.47f), Shine = new Color(0.66f, 0.55f, 0.38f), EdgeColour = new Color(0.16f, 0.07f, 0.02f) },
            new Look { Light = 0.34f, Contrast = -30f, Colour = 6f, Warmth = 5f, Edge = -0.20f, Glow = 2.6f, GlowFrom = -0.35f, Tone = 1f, Filter = new Color(1f, 0.985f, 0.95f),
                Shade = new Color(0.50f, 0.50f, 0.60f), Shine = new Color(0.60f, 0.56f, 0.48f), EdgeColour = Color.black },
            new Look { Light = -0.55f, Contrast = 10f, Colour = -38f, Warmth = -34f, Tint = -3f, Edge = 0.20f, Glow = 1.9f, GlowFrom = -0.25f, Tone = 1f, Filter = new Color(0.74f, 0.85f, 1f),
                Shade = new Color(0.36f, 0.45f, 0.62f), Shine = new Color(0.52f, 0.56f, 0.60f), EdgeColour = new Color(0.01f, 0.02f, 0.06f) },
            new Look { Light = -0.02f, Contrast = 14f, Colour = -76f, Warmth = 20f, Tint = 3f, Edge = 0.26f, Grain = 0.62f, Glow = 1.4f, GlowFrom = -0.08f, Tone = 1f, Filter = new Color(1f, 0.95f, 0.84f),
                Shade = new Color(0.50f, 0.43f, 0.36f), Shine = new Color(0.60f, 0.54f, 0.41f), EdgeColour = new Color(0.10f, 0.05f, 0.02f) }
        };

        readonly GameObject home;
        readonly Volume volume;
        readonly ColorAdjustments colours;
        readonly WhiteBalance balance;
        readonly SplitToning toning;
        readonly Vignette edge;
        readonly FilmGrain grain;
        readonly Bloom glow;
        readonly DepthOfField depth;

        // what the game shows without us
        float ownLight, ownContrast, ownColour, ownEdge, ownSoft, ownGlow, ownGlowFrom, ownBalance;
        Color ownShade, ownShine, ownEdgeColour, ownFilter;
        Look now, from;
        UiMove change;
        int choice;

        /// <summary>Stops of light added by hand.</summary>
        public float Light;
        /// <summary>0 sharp everywhere, 1 only the subject is sharp.</summary>
        public float Blur;
        /// <summary>Metres to what is sharp.</summary>
        public float Focus = 10f;

        // Builds leave out effects that no volume profile in the project has switched on, and this one is made while playing. The profile
        // Assets/UI/PhotoEffects.asset only exists to keep depth of field and film grain in the game: nothing refers to it, do not tidy it away.
        public PhotoLooks(Transform parent)
        {
            home = new GameObject("Photo looks") { hideFlags = HideFlags.DontSave };
            home.transform.SetParent(parent, false);
            home.SetActive(false);
            volume = home.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1000f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Stillwind Photo Looks";
            profile.hideFlags = HideFlags.DontSave;
            colours = profile.Add<ColorAdjustments>();
            balance = profile.Add<WhiteBalance>();
            toning = profile.Add<SplitToning>();
            edge = profile.Add<Vignette>();
            grain = profile.Add<FilmGrain>();
            glow = profile.Add<Bloom>();
            depth = profile.Add<DepthOfField>();
            volume.sharedProfile = profile;
            grain.type.Override(FilmGrainLookup.Medium3);
            grain.response.Override(0.75f);
            depth.mode.Override(DepthOfFieldMode.Off);
            depth.aperture.Override(1f);
            depth.bladeCount.Override(6);
            depth.bladeCurvature.Override(0.8f);
        }

        /// <summary>Starts from the picture as it is.</summary>
        public void Begin(Camera cam)
        {
            Learn();
            Light = Blur = 0f;
            choice = 0;
            now = from = s_Looks[0];
            change.Set(1f);
            // the camera only sees volumes on its own layers
            int mask = cam.GetUniversalAdditionalCameraData().volumeLayerMask, layer = 0;
            while (layer < 31 && (mask & (1 << layer)) == 0) layer++;
            home.layer = (mask & (1 << layer)) != 0 ? layer : 0;
            Apply();
            home.SetActive(true);
        }

        public void End() => home.SetActive(false);

        public void Remove()
        {
            if (volume != null && volume.sharedProfile != null) Object.Destroy(volume.sharedProfile);
            if (home != null) Object.Destroy(home);
        }

        public void Choose(int look)
        {
            from = now;
            choice = Mathf.Clamp(look, 0, s_Looks.Length - 1);
            change.Set(0f);
            change.Go(1f, 0.7f);
        }

        /// <summary>Call every frame while the camera is out.</summary>
        public void Tick(float dt)
        {
            if (change.Step(dt)) now = Look.Between(from, s_Looks[choice], change.Now);
            Apply();
        }

        /// <summary>Reads the strongest value that the scene's own volumes give for everything we are going to change.</summary>
        void Learn()
        {
            ownLight = ownContrast = ownColour = ownEdge = ownGlow = ownBalance = 0f;
            ownSoft = 0.2f;
            ownGlowFrom = 0.9f;
            ownShade = ownShine = Color.grey;
            ownEdgeColour = Color.black;
            ownFilter = Color.white;
            Volume[] all = Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude);
            System.Array.Sort(all, (a, b) => a.priority.CompareTo(b.priority));
            foreach (Volume v in all)
            {
                if (v == volume || !v.isGlobal || !v.enabled || v.weight < 0.5f) continue;
                VolumeProfile p = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                if (p == null) continue;
                if (p.TryGet(out ColorAdjustments c) && c.active)
                {
                    if (c.postExposure.overrideState) ownLight = c.postExposure.value;
                    if (c.contrast.overrideState) ownContrast = c.contrast.value;
                    if (c.saturation.overrideState) ownColour = c.saturation.value;
                    if (c.colorFilter.overrideState) ownFilter = c.colorFilter.value;
                }
                if (p.TryGet(out SplitToning s) && s.active)
                {
                    if (s.shadows.overrideState) ownShade = s.shadows.value;
                    if (s.highlights.overrideState) ownShine = s.highlights.value;
                    if (s.balance.overrideState) ownBalance = s.balance.value;
                }
                if (p.TryGet(out Vignette e) && e.active)
                {
                    if (e.intensity.overrideState) ownEdge = e.intensity.value;
                    if (e.smoothness.overrideState) ownSoft = e.smoothness.value;
                    if (e.color.overrideState) ownEdgeColour = e.color.value;
                }
                if (p.TryGet(out Bloom b) && b.active)
                {
                    if (b.intensity.overrideState) ownGlow = b.intensity.value;
                    if (b.threshold.overrideState) ownGlowFrom = b.threshold.value;
                }
            }
        }

        void Apply()
        {
            colours.postExposure.Override(ownLight + now.Light + Light);
            colours.contrast.Override(ownContrast + now.Contrast);
            colours.saturation.Override(ownColour + now.Colour);
            colours.colorFilter.Override(ownFilter * now.Filter);
            balance.temperature.Override(now.Warmth);
            balance.tint.Override(now.Tint);
            toning.shadows.Override(Color.Lerp(ownShade, now.Shade, now.Tone));
            toning.highlights.Override(Color.Lerp(ownShine, now.Shine, now.Tone));
            toning.balance.Override(ownBalance);
            edge.intensity.Override(Mathf.Clamp01(ownEdge + now.Edge));
            edge.smoothness.Override(ownSoft);
            edge.color.Override(Color.Lerp(ownEdgeColour, now.EdgeColour, now.Tone));
            grain.intensity.Override(now.Grain);
            glow.intensity.Override(ownGlow * now.Glow);
            glow.threshold.Override(Mathf.Max(ownGlowFrom + now.GlowFrom, 0f));

            bool soft = Blur > 0.01f;
            depth.mode.Override(soft ? DepthOfFieldMode.Bokeh : DepthOfFieldMode.Off);
            if (!soft) return;
            // The blur of far things in Bokeh mode is f * f / (1000 * N * (P - f / 1000)) with focal length f in mm, aperture N and focus
            // distance P in metres. Solved for f with N = 1, the dial gives the same softness at every distance.
            float far = Blur * Blur * 1.6f, p = Mathf.Max(Focus, 0.3f);
            depth.focusDistance.Override(p);
            depth.focalLength.Override(Mathf.Clamp(0.5f * (Mathf.Sqrt(far * far + 4000f * far * p) - far), 1f, 300f));
        }
    }
}
