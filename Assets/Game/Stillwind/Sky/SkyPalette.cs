using UnityEngine;

namespace Stillwind
{
    /// <summary>The colours of the sky through the day, hand mixed at a few hours and blended smoothly in between.
    /// All colours are linear light, ready for shaders. Weather then bends them.</summary>
    public sealed class SkyPalette
    {
        public Vector3 Top, Mid, Low, Glow, Light, AmbTop, AmbMid, AmbLow, CloudSun, CloudSoft, CloudSky, Dusk, Belt;
        public float GlowStrength, Intensity;

        /// <summary>The hours at which the light passes from moon to sun and back. Both are dark at that moment, so nobody sees the swap.</summary>
        public const float SunTakesOver = 5.235f, MoonTakesOver = 19.765f;

        const int Columns = 41;
        // hour | sky top, middle, low | halo rgb + strength | sun or moon rgb + intensity | ambient sky, horizon, ground
        //      | clouds: bright side, inner light, shaded side | glow after the sun has gone | pink band opposite the sun
        static readonly float[] s_Keys =
        {
            // night, the moon at its highest
            0f,      .007f, .017f, .054f,  .017f, .039f, .098f,  .042f, .078f, .145f,   .42f, .58f, .88f, .30f,   .58f, .75f, 1.0f, .32f,
                     .112f, .150f, .262f,  .090f, .118f, .192f,  .050f, .062f, .100f,   .118f, .168f, .270f,  .029f, .042f, .078f,  .012f, .021f, .051f,   0f, 0f, 0f,   0f, 0f, 0f,
            // the last dark hour, a first hint of violet in the east
            4.4f,    .008f, .019f, .062f,  .022f, .044f, .114f,  .058f, .082f, .155f,   .42f, .58f, .88f, .22f,   .58f, .75f, 1.0f, .26f,
                     .114f, .150f, .264f,  .094f, .118f, .195f,  .052f, .062f, .100f,   .108f, .150f, .245f,  .030f, .041f, .077f,  .014f, .023f, .056f,   .070f, .040f, .070f,   0f, 0f, 0f,
            // blue hour
            5.235f,  .026f, .052f, .165f,  .082f, .120f, .275f,  .270f, .235f, .330f,   1.0f, .50f, .30f, 0f,   1.0f, .42f, .30f, 0f,
                     .175f, .215f, .345f,  .160f, .170f, .240f,  .083f, .084f, .115f,   .340f, .180f, .200f,  .115f, .105f, .170f,  .070f, .080f, .150f,   .520f, .200f, .110f,   .050f, .020f, .045f,
            // dawn, the sun touches the sea
            5.95f,   .050f, .118f, .330f,  .280f, .290f, .490f,  .900f, .500f, .390f,   1.0f, .46f, .16f, 1.40f,   1.0f, .48f, .27f, .52f,
                     .275f, .320f, .470f,  .285f, .262f, .315f,  .140f, .118f, .125f,   1.08f, .430f, .240f,  .300f, .175f, .195f,  .145f, .148f, .270f,   .340f, .110f, .040f,   .160f, .050f, .085f,
            // golden morning
            6.8f,    .044f, .165f, .470f,  .260f, .430f, .680f,  1.00f, .750f, .510f,   1.0f, .64f, .32f, .95f,   1.0f, .69f, .43f, 1.08f,
                     .345f, .420f, .575f,  .335f, .335f, .365f,  .185f, .163f, .140f,   1.28f, .820f, .530f,  .370f, .320f, .330f,  .235f, .275f, .410f,   0f, 0f, 0f,   .050f, .015f, .020f,
            // morning
            8.6f,    .030f, .172f, .550f,  .172f, .452f, .820f,  .680f, .830f, .880f,   1.0f, .88f, .66f, .55f,   1.0f, .885f, .725f, 1.43f,
                     .388f, .485f, .645f,  .352f, .380f, .412f,  .225f, .208f, .168f,   1.22f, 1.08f, .905f,  .340f, .375f, .425f,  .300f, .390f, .540f,   0f, 0f, 0f,   0f, 0f, 0f,
            // noon
            12.5f,   .028f, .174f, .578f,  .153f, .451f, .855f,  .600f, .825f, .940f,   1.0f, .94f, .82f, .45f,   1.0f, .955f, .870f, 1.55f,
                     .400f, .500f, .665f,  .355f, .388f, .425f,  .240f, .224f, .180f,   1.20f, 1.13f, 1.03f,  .325f, .375f, .440f,  .315f, .415f, .575f,   0f, 0f, 0f,   0f, 0f, 0f,
            // afternoon
            16.2f,   .031f, .168f, .545f,  .180f, .448f, .800f,  .720f, .820f, .830f,   1.0f, .86f, .60f, .60f,   1.0f, .875f, .690f, 1.46f,
                     .388f, .480f, .635f,  .355f, .378f, .405f,  .230f, .208f, .165f,   1.24f, 1.07f, .860f,  .345f, .370f, .410f,  .300f, .380f, .525f,   0f, 0f, 0f,   0f, 0f, 0f,
            // golden hour
            17.8f,   .038f, .145f, .460f,  .310f, .390f, .600f,  1.02f, .680f, .360f,   1.0f, .57f, .20f, 1.20f,   1.0f, .655f, .340f, 1.34f,
                     .345f, .392f, .540f,  .350f, .325f, .335f,  .195f, .160f, .125f,   1.32f, .700f, .290f,  .350f, .245f, .225f,  .195f, .210f, .355f,   0f, 0f, 0f,   .060f, .015f, .020f,
            // sunset: coral, gold and violet
            18.8f,   .038f, .084f, .330f,  .400f, .215f, .420f,  .920f, .360f, .220f,   1.0f, .37f, .075f, 2.00f,   1.0f, .420f, .165f, 1.02f,
                     .285f, .285f, .455f,  .330f, .248f, .305f,  .165f, .120f, .125f,   1.22f, .375f, .100f,  .290f, .105f, .110f,  .112f, .084f, .225f,   .120f, .030f, .000f,   .210f, .055f, .110f,
            // dusk
            19.3f,   .029f, .056f, .230f,  .280f, .140f, .355f,  .780f, .245f, .245f,   1.0f, .30f, .10f, 1.45f,   1.0f, .340f, .220f, .42f,
                     .222f, .228f, .385f,  .250f, .190f, .280f,  .122f, .095f, .118f,   1.08f, .255f, .165f,  .290f, .105f, .160f,  .098f, .078f, .215f,   .440f, .120f, .040f,   .200f, .052f, .130f,
            // violet hour, the sun hands over to the moon
            19.765f, .019f, .038f, .145f,  .115f, .095f, .260f,  .400f, .180f, .260f,   1.0f, .50f, .40f, 0f,   1.0f, .42f, .34f, 0f,
                     .168f, .188f, .325f,  .160f, .146f, .235f,  .081f, .075f, .104f,   .440f, .150f, .190f,  .130f, .082f, .160f,  .050f, .052f, .138f,   .500f, .140f, .085f,   .070f, .022f, .062f,
            // first stars
            20.7f,   .010f, .022f, .073f,  .030f, .049f, .132f,  .085f, .098f, .180f,   .42f, .58f, .88f, .22f,   .58f, .75f, 1.0f, .27f,
                     .124f, .158f, .272f,  .102f, .124f, .202f,  .056f, .066f, .102f,   .110f, .148f, .245f,  .033f, .044f, .084f,  .015f, .024f, .060f,   .120f, .050f, .070f,   0f, 0f, 0f,
            24f,     .007f, .017f, .054f,  .017f, .039f, .098f,  .042f, .078f, .145f,   .42f, .58f, .88f, .30f,   .58f, .75f, 1.0f, .32f,
                     .112f, .150f, .262f,  .090f, .118f, .192f,  .050f, .062f, .100f,   .118f, .168f, .270f,  .029f, .042f, .078f,  .012f, .021f, .051f,   0f, 0f, 0f,   0f, 0f, 0f,
        };

        static readonly float[] s_Slope = Slopes();
        readonly float[] m_Now = new float[Columns];

        // Slopes that never overshoot (Fritsch-Carlson), so a colour that is 0 at a key stays 0 there.
        static float[] Slopes()
        {
            const int w = Columns + 1;
            int n = s_Keys.Length / w;
            var m = new float[s_Keys.Length];
            for (int k = 1; k < n - 1; k++)
            {
                float a = s_Keys[k * w] - s_Keys[(k - 1) * w], b = s_Keys[(k + 1) * w] - s_Keys[k * w];
                for (int c = 1; c < w; c++)
                {
                    float p = (s_Keys[k * w + c] - s_Keys[(k - 1) * w + c]) / a, q = (s_Keys[(k + 1) * w + c] - s_Keys[k * w + c]) / b;
                    m[k * w + c] = p * q <= 0f ? 0f : 3f * (a + b) / ((2f * b + a) / p + (b + 2f * a) / q);
                }
            }
            return m;
        }

        public void Read(float hour)
        {
            const int w = Columns + 1;
            int n = s_Keys.Length / w, k = 0;
            hour = Mathf.Clamp(hour, 0f, 24f);
            while (k < n - 2 && hour >= s_Keys[(k + 1) * w]) k++;
            float h = s_Keys[(k + 1) * w] - s_Keys[k * w], t = (hour - s_Keys[k * w]) / h, t2 = t * t, t3 = t2 * t;
            float a = 2f * t3 - 3f * t2 + 1f, b = (t3 - 2f * t2 + t) * h, c = 3f * t2 - 2f * t3, d = (t3 - t2) * h;
            for (int i = 0; i < Columns; i++)
            {
                int j = k * w + i + 1;
                m_Now[i] = Mathf.Max(0f, s_Keys[j] * a + s_Slope[j] * b + s_Keys[j + w] * c + s_Slope[j + w] * d);
            }
            Top = At(0); Mid = At(3); Low = At(6); Glow = At(9); GlowStrength = m_Now[12]; Light = At(13); Intensity = m_Now[16];
            AmbTop = At(17); AmbMid = At(20); AmbLow = At(23); CloudSun = At(26); CloudSoft = At(29); CloudSky = At(32); Dusk = At(35); Belt = At(38);
        }

        Vector3 At(int i) => new Vector3(m_Now[i], m_Now[i + 1], m_Now[i + 2]);

        /// <summary>Clouds and rain take colour and strength away. cover and rain run from 0 to 1.</summary>
        public void Bend(float cover, float rain)
        {
            Top = Grey(Top, 0.80f * cover, 1f - 0.18f * cover - 0.22f * rain);
            Mid = Grey(Mid, 0.75f * cover, 1f - 0.18f * cover - 0.22f * rain);
            Low = Grey(Low, 0.65f * cover, 1f - 0.18f * cover - 0.22f * rain);
            Top = Vector3.Lerp(Top, s_Slate * (Light01(Mid) * 0.80f), 0.75f * cover);
            GlowStrength *= (1f - 0.72f * cover) * (1f - 0.5f * rain);
            Intensity *= (1f - 0.30f * cover) * (1f - 0.35f * rain);
            Light = Grey(Light, 0.5f * cover, 1f);
            float dim = 1f - 0.04f * cover - 0.14f * rain;
            AmbTop = Grey(AmbTop, 0.55f * cover, dim); AmbMid = Grey(AmbMid, 0.55f * cover, dim); AmbLow = Grey(AmbLow, 0.55f * cover, dim);
            CloudSun = Grey(CloudSun, 0.45f * cover, 1f - 0.36f * cover - 0.22f * rain);
            CloudSoft = Grey(CloudSoft, 0.5f * cover, 1f - 0.06f * cover - 0.24f * rain);
            CloudSky = Grey(CloudSky, 0.5f * cover, 1f - 0.08f * cover - 0.24f * rain);
            Dusk *= 1f - 0.8f * cover; Belt *= 1f - cover;
        }

        static readonly Vector3 s_Slate = new Vector3(0.93f, 1f, 1.09f);
        static float Light01(Vector3 c) => c.x * 0.2126f + c.y * 0.7152f + c.z * 0.0722f;
        static Vector3 Grey(Vector3 c, float amount, float dim) => Vector3.Lerp(c, s_Slate * Light01(c), amount) * dim;

        /// <summary>The same sum as SwSkyColor in SwGlobals.hlsl.</summary>
        public Vector3 Sky(Vector3 d, Vector3 lamp)
        {
            Vector3 c = Vector3.Lerp(Low, Mid, SkyMath.Smooth(-0.02f, 0.24f, d.y));
            c = Vector3.Lerp(c, Top, SkyMath.Smooth(0.10f, 0.85f, d.y));
            float s = Mathf.Clamp01(Vector3.Dot(d, lamp)), s8 = s * s;
            s8 *= s8; s8 *= s8;
            return c + Glow * (GlowStrength * (s8 * 0.32f + Mathf.Pow(s, 60f) * 0.45f) * (1f - 0.55f * Mathf.Clamp01(d.y)));
        }
    }
}
