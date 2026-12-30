using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    public sealed class CoreTests
    {
        /// <summary>On a screen with 144 beats a second pictures stayed once for one beat and once for two, and that jerks.</summary>
        [TestCase(60, 1), TestCase(59.94, 1), TestCase(50, 1), TestCase(75, 1), TestCase(100, 2), TestCase(120, 2), TestCase(144, 2), TestCase(165, 3), TestCase(240, 4), TestCase(360, 4), TestCase(30, 1), TestCase(24, 1)]
        [TestCase(0, 1), TestCase(-1, 1), TestCase(double.NaN, 1), TestCase(double.PositiveInfinity, 1)]
        public void APictureStaysAsNearToASixtiethAsTheScreenAllows(double rate, int beats)
        {
            Assert.That(Sharpness.Rhythm(rate), Is.EqualTo(beats));
            if (rate > 30 && rate < 300) Assert.That(1000 * beats / rate, Is.InRange(11, 21), "Milliseconds for one picture.");
        }

        /// <summary>The code that chooses the number of pixels, without the game: it only runs in the finished app.</summary>
        static void WithSharpness(int wide, int high, System.Action<Sharpness, ScriptableObject> look)
        {
            var holder = new GameObject("Sharpness") { hideFlags = HideFlags.HideAndDontSave };
            int quality = Settings.Quality, beats = QualitySettings.vSyncCount;
            float simple = QualitySettings.meshLodThreshold;
            ScriptableObject pipe = ScriptableObject.CreateInstance(typeof(Sharpness).GetField("m_Pipe", Hidden).FieldType); // not the one of the project: its scale is written
            try
            {
                Sharpness one = holder.AddComponent<Sharpness>();
                Put(one, "m_Pipe", pipe);
                Put(one, "m_Width", wide);
                Put(one, "m_Height", high);
                ((System.Collections.IDictionary)Of(one, "m_Simple"))[pipe] = 1f;
                look(one, pipe);
            }
            finally
            {
                Settings.Quality = quality;
                QualitySettings.vSyncCount = beats;
                QualitySettings.meshLodThreshold = simple;
                UnityEngine.Object.DestroyImmediate(holder);
                UnityEngine.Object.DestroyImmediate(pipe);
            }
        }

        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        static void Put(object of, string name, object to) => of.GetType().GetField(name, Hidden).SetValue(of, to);
        static object Of(object of, string name) => of.GetType().GetField(name, Hidden)?.GetValue(of) ?? of.GetType().GetProperty(name, Hidden).GetValue(of);

        /// <summary>Whoever rang a bell bent it a little: a light brought home rang beside the song, and the whale woke in C under a finale in D.</summary>
        [Test]
        public void EveryBellRingsInTheKeyOfTheSong()
        {
            Type math = typeof(Progress).Assembly.GetType("Stillwind.AudioMath"), traits = typeof(Progress).Assembly.GetType("Stillwind.SoundTraits");
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (string name in new[] { "chime_3", "bell_small", "great_bell", "buoy_bell", "lantern_light", "bloom", "discover", "wake_small", "wake_whale" })
            {
                object it = traits.GetMethod("Of", any).Invoke(null, new object[] { name });
                Assert.IsTrue((bool)traits.GetField("InKey", any).GetValue(it), $"{name} may ring at any pitch.");
                Assert.That((float)traits.GetField("PitchSpread", any).GetValue(it), Is.EqualTo(0f), $"{name} wanders out of tune by itself.");
            }
            int[] song = { 0, 2, 4, 5, 7, 9, 11 }, bells = { 0, 2, 4, 7, 9 }; // D major counted from D, and what the bells ring: D, E, F sharp, A, B
            for (float pitch = 0.2f; pitch < 4f; pitch *= 1.02f)
            {
                float steps = 12f * Mathf.Log((float)math.GetMethod("InKey", any).Invoke(null, new object[] { pitch }), 2f);
                Assert.That(steps, Is.EqualTo(Mathf.Round(steps)).Within(0.002f), $"Asked for {pitch:0.00} a bell rings between two notes.");
                foreach (int bell in bells) Assert.That(song, Has.Member(((bell + Mathf.RoundToInt(steps)) % 12 + 12) % 12), $"Asked for {pitch:0.00} a bell rings {steps:0} semitones away, outside the song.");
            }
        }

        /// <summary>The lightest picture comes by itself when even the smallest size is too slow. In a window a little larger than that size nobody ever got there:
        /// the pipeline does not enlarge by less than a twentieth, so the size stayed whole and the code went on waiting for the smallest one.</summary>
        [TestCase(760, 480, 0), TestCase(1000, 620, 1), TestCase(1100, 680, 2), TestCase(640, 400, 1), TestCase(2560, 1600, 0), TestCase(2560, 1600, 1), TestCase(3840, 2160, 2)]
        public void AChipThatIsMuchTooSlowEndsAtTheSmallestSize(int wide, int high, int quality) => WithSharpness(wide, high, (one, pipe) =>
        {
            Settings.Quality = quality;
            for (int i = 0; i < 40; i++) typeof(Sharpness).GetMethod("Judge", Hidden).Invoke(one, new object[] { 60f });
            float least = (float)Of(one, "Least");
            Assert.That(one.Scale, Is.LessThanOrEqualTo(least + 0.001f), $"A window of {wide} x {high} never gets to its smallest size, {least:F3}.");
            Assert.That(one.Scale, Is.EqualTo(1f).Or.LessThanOrEqualTo(0.95f), "The pipeline does not enlarge by so little.");
        });

        /// <summary>Between 11.4 and 14.6 milliseconds nothing happened, although a sixtieth of a second has 16.7: a village that takes 11.7 could have been sharper. Now what there is gets used,
        /// and then the size stays as it is: a picture that goes from soft to sharp and back for ever is worse than a soft one.</summary>
        [Test]
        public void ThePictureGetsAsSharpAsTheChipAllowsAndThenStaysSo([Values(3f, 5f, 7f, 9f, 11f)] float always, [Values(1f, 2f, 3.6f, 6f, 10f)] float million) => WithSharpness(2880, 1800, (one, pipe) =>
        {
            Settings.Quality = 1;
            System.Reflection.MethodInfo judge = typeof(Sharpness).GetMethod("Judge", Hidden);
            typeof(Sharpness).GetMethod("Guess", Hidden).Invoke(one, new object[] { pipe });
            Put(one, "m_Width", 2880); // Guess has asked the Editor's window
            Put(one, "m_Height", 1800);
            float Takes() => always + million * one.Scale * one.Scale * 2880f * 1800f / 1e6f; // a part of the time does not depend on the pixels
            for (int i = 0; i < 600; i++)
            {
                float before = Takes();
                judge.Invoke(one, new object[] { before });
                if (before < 14.6f) Assert.That(Takes(), Is.LessThan(14.6f), $"A step up from {before:F1} ms went too far.");
            }
            float scale = one.Scale, least = (float)Of(one, "Least"), end = Takes();
            if (scale > least + 0.001f && scale < 1f) Assert.That(end, Is.InRange(12.4f, 14.6f), $"It rests at {scale:P0} of the width.");
            if (scale <= least + 0.001f) Assert.That(end, Is.GreaterThan(12.4f), "It stays at the smallest size although there is room.");
            for (int i = 0; i < 300; i++) judge.Invoke(one, new object[] { Takes() });
            Assert.That(one.Scale, Is.EqualTo(scale), "It never comes to rest.");
        });

        /// <summary>When the window changed its size in the middle of a look, pictures of the old size counted for the new one.</summary>
        [Test]
        public void ANewSizeBeginsANewLook() => WithSharpness(1600, 1000, (one, pipe) =>
        {
            foreach (string count in new[] { "m_Frames", "m_Count", "m_LateCount", "m_Missed", "m_Seen" }) Put(one, count, 7);
            foreach (string sum in new[] { "m_Sum", "m_LateSum" }) Put(one, sum, 280f);
            typeof(Sharpness).GetMethod("Guess", Hidden).Invoke(one, new object[] { pipe });
            foreach (string count in new[] { "m_Frames", "m_Count", "m_LateCount", "m_Missed", "m_Seen" }) Assert.That(Of(one, count), Is.EqualTo(0), count);
            foreach (string sum in new[] { "m_Sum", "m_LateSum" }) Assert.That(Of(one, sum), Is.EqualTo(0f), sum);
        });

        /// <summary>Ten seconds in a row in which nothing helps any more, and the lightest picture comes by itself. After ten good minutes the game no longer holds it against the computer.</summary>
        [Test]
        public void TheLightestPictureComesByItselfAndIsForgottenAgain() => WithSharpness(1600, 1000, (one, pipe) =>
        {
            bool picked = Settings.QualityChosen;
            int light = Settings.Lightened;
            System.Reflection.MethodInfo weigh = typeof(Sharpness).GetMethod("Weigh", Hidden);
            bool Look(bool slow, bool playing = true, bool ready = true) => (bool)weigh.Invoke(one, new object[] { 2.5f, slow, playing, ready });
            try
            {
                Settings.Quality = 1;
                Settings.QualityChosen = false;
                Settings.Lightened = 0;
                for (int i = 0; i < 3; i++) Assert.IsFalse(Look(true), "Less than ten seconds are enough.");
                Assert.IsFalse(Look(false));
                for (int i = 0; i < 3; i++) Assert.IsFalse(Look(true), "The good look in between does not count.");
                Assert.IsTrue(Look(true), "Ten slow seconds in a row, and nothing happens.");
                Assert.That((Settings.Quality, Settings.Lightened), Is.EqualTo((0, 1)));
                for (int i = 0; i < 300; i++) Assert.IsFalse(Look(false), "That the light picture runs well says nothing about the heavy one.");

                Settings.Quality = 1; // the next start tries again
                for (int i = 0; i < 100; i++) Assert.IsFalse(Look(false, playing: false), "The menus count as playing.");
                int looks = 0;
                while (!Look(false) && looks < 1000) looks++;
                Assert.That(looks * 2.5f, Is.InRange(590f, 610f), "How long all has to be well, in seconds.");
                Assert.That((Settings.Quality, Settings.Lightened), Is.EqualTo((1, 0)));

                Settings.Lightened = 1;
                for (int i = 0; i < 4; i++) Look(true);
                Assert.That((Settings.Quality, Settings.Lightened), Is.EqualTo((0, 2)), "It was too much for the second time.");

                Settings.Quality = 2;
                Settings.QualityChosen = true;
                for (int i = 0; i < 40; i++) Assert.IsFalse(Look(true), "Somebody has picked this quality, and the game takes another one.");
                Settings.QualityChosen = false;
                for (int i = 0; i < 40; i++) Assert.IsFalse(Look(true, ready: false), "While the island is still getting ready it is always slow.");
                Assert.That(Settings.Quality, Is.EqualTo(2));
            }
            finally
            {
                Settings.QualityChosen = picked;
                Settings.Lightened = light;
            }
        });

        /// <summary>At every picture quality the depth picture and the soft shade come after the sky, and the picture with its effects has one sample. Both lean on something that Unity keeps
        /// to itself. If this fails after a new version of Unity, the game still runs, only slower: look at LateShade.</summary>
        [Test]
        public void TheWorkAroundSmoothEdgesIsSaved()
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            Assert.IsNotNull(typeof(LateShade).GetField("s_Shade", hidden).GetValue(null), "Unity calls the pass for the soft shade something else now.");
            Assert.IsNotNull(typeof(LateShade).GetField("s_Into", hidden).GetValue(null), "Unity calls the picture for the effects something else now.");
            int levels = 0;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                if (!QualitySettings.names[i].StartsWith("Stillwind")) continue;
                levels++;
                var pipe = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(i);
                Assert.IsFalse(pipe.supportsCameraDepthTexture, $"{QualitySettings.names[i]} asks for the depth picture before the sky.");
                LateShade late = pipe.rendererDataList[0].rendererFeatures.OfType<LateShade>().SingleOrDefault();
                Assert.IsNotNull(late, $"{QualitySettings.names[i]} has no LateShade, and nobody asks for the depth picture: water and mist would have hard edges.");
                Assert.IsTrue(late.isActive);
                Assert.IsNotNull(late.shade, $"{QualitySettings.names[i]}: which shade?");
            }
            Assert.That(levels, Is.EqualTo(3));
        }

        /// <summary>Some mice count ten times as many points on the same way, and a third of the usual speed was still too fast for them.</summary>
        [Test]
        public void TheCameraSpeedGoesFromATenthToThreeTimes()
        {
            System.Type page = typeof(Progress).Assembly.GetType("Stillwind.SettingsPage");
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            float Speed(float v) => (float)page.GetMethod("Speed", hidden).Invoke(null, new object[] { v });
            float At(float speed) => (float)page.GetMethod("SpeedAt", hidden).Invoke(null, new object[] { speed });
            Assert.That(Speed(0f), Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(Speed(0.5f), Is.EqualTo(1f).Within(0.001f), "The middle of the slider is not the usual speed.");
            Assert.That(Speed(1f), Is.EqualTo(3f).Within(0.001f));
            float before = 0f;
            for (int i = 0; i <= 20; i++)
            {
                float v = i / 20f, speed = Speed(v);
                Assert.That(speed, Is.GreaterThan(before), "The slider does not only go up.");
                Assert.That(At(speed), Is.EqualTo(v).Within(0.001f), $"The speed {speed:F2} is shown at the wrong place.");
                before = speed;
            }
        }

        [Test]
        public void DaylightFadesAtDuskAndNightExcludesItsEndpoints()
        {
            float hour = Clock.Hour;
            try
            {
                Clock.Hour = 0f;
                Assert.AreEqual(0f, Clock.Daylight, "Midnight should be dark.");
                Clock.Hour = 12f;
                Assert.AreEqual(1f, Clock.Daylight, "Noon should have full daylight.");
                Clock.Hour = 19.2f;
                Assert.AreEqual(0.5f, Clock.Daylight, 0.001f, "Check the 18.2 to 20.2 dusk fade.");
                foreach (float h in new[] { 5.39f, 5.4f, 19.8f, 19.81f })
                {
                    Clock.Hour = h;
                    Assert.AreEqual(h < 5.4f || h > 19.8f, Clock.IsNight, $"Check Clock.IsNight at {h}.");
                }
            }
            finally { Clock.Hour = hour; }
        }

        [Test]
        public void GustsStaySmoothAndTravelWithScroll()
        {
            var scroll = Wind.Scroll;
            var direction = Wind.Direction;
            float strength = Wind.Strength;
            try
            {
                Wind.Strength = 1f;
                Wind.Direction = Vector3.forward;
                var gust = new byte[256 * 256];
                for (int i = 0; i < gust.Length; i++)
                    gust[i] = (byte)(128 + 62 * Mathf.Sin((i >> 8) * Mathf.PI / 32) + 62 * Mathf.Cos((i & 255) * Mathf.PI / 32));
                Wind.Bind(gust);
                float change = 0f;
                for (int i = -128; i <= 128; i++)
                {
                    var p = new Vector3(i * 1.31f, 0f, i * 2.7f);
                    Wind.Scroll = Vector2.zero;
                    float g = Wind.GustAt(p);
                    Assert.That(g, Is.InRange(0f, 1.5f), $"Check gust strength at {p}.");
                    Assert.AreEqual(g, Wind.GustAt(p + Vector3.right * 0.5f), 0.07f, $"Gust jumps across the wind at {p}.");
                    Assert.AreEqual(g, Wind.GustAt(p + Vector3.forward * 0.5f), 0.07f, $"Gust jumps downwind at {p}.");
                    Wind.Scroll = Vector2.up * 7f;
                    change = Mathf.Max(change, Mathf.Abs(g - Wind.GustAt(p)));
                    Assert.AreEqual(g, Wind.GustAt(p + Vector3.forward * 7f), 0.001f, "Scroll should carry the pattern seven metres downwind.");
                }
                Assert.Greater(change, 0.05f, "Wind.Scroll never moved the gusts.");
            }
            finally
            {
                Wind.Bind(Island.Data == null ? null : Island.Data.gustBytes);
                Wind.Scroll = scroll;
                Wind.Direction = direction;
                Wind.Strength = strength;
            }
        }

        [Test]
        public void ProgressAwardsOnceAndRestoresSavedStateAfterClear()
        {
            var previous = Progress.Now;
            int wakes = 0, discoveries = 0, whales = 0, resets = 0;
            void Woke(Landmark l) { Assert.AreEqual(Landmark.Stones, l); wakes++; }
            void Found(Discovery d) { Assert.AreEqual("stones", d.Id); discoveries++; }
            void Whale() => whales++;
            void Reset() => resets++;
            Progress.LandmarkWoken += Woke;
            Progress.Discovered += Found;
            Progress.WhaleWoken += Whale;
            Progress.Reset += Reset;
            GameMode mode = Game.Mode;
            try
            {
                Progress.Now = new Progress.State { character = 1, hour = 15f, playSeconds = 80f, yaw = 42f,
                    position = new Vector3(2f, 3f, 4f), hasPosition = true };
                Game.Enter(GameMode.Title);
                Assert.IsFalse(Progress.Discover("stones"), "Nobody discovers anything behind the title.");
                Game.Enter(GameMode.Play);
                for (int i = 0; i < 2; i++)
                {
                    Progress.Wake(Landmark.Stones);
                    Progress.WakeWhale();
                    Progress.Set("visited");
                    Assert.AreEqual(i == 0, Progress.Discover("stones"), "Only the first discovery should succeed.");
                }
                Assert.AreEqual(1, Progress.WokenCount, "Do not count the stones twice.");
                CollectionAssert.AreEqual(new[] { "stones" }, Progress.Now.found);
                CollectionAssert.AreEqual(new[] { "visited" }, Progress.Now.flags);
                string json = JsonUtility.ToJson(Progress.Now);
                Progress.Clear();
                Assert.AreEqual(1, resets, "Clear should fire Reset once.");
                Assert.AreEqual(1, Progress.Now.character, "Clear lost the chosen character.");
                Assert.IsTrue(Progress.WokenCount == 0 && !Progress.Now.whaleAwake && !Progress.Now.hasPosition
                    && Progress.Now.found.Count == 0 && Progress.Now.flags.Count == 0, "Clear left saved progress behind.");
                Progress.Load(JsonUtility.FromJson<Progress.State>(json));
                Assert.AreEqual(2, resets, "Load should fire Reset once.");
                Assert.IsTrue(Progress.IsAwake(Landmark.Stones) && Progress.Now.whaleAwake && Progress.Found("stones")
                    && Progress.Has("visited"), "Load lost an award or flag.");
                var s = Progress.Now;
                Assert.IsTrue(s.character == 1 && s.hasPosition && s.position == new Vector3(2f, 3f, 4f)
                    && s.hour == 15f && s.yaw == 42f && s.playSeconds == 80f, "Check saved character, position and time fields.");
                CollectionAssert.AreEqual(new[] { 1, 1, 1 }, new[] { wakes, discoveries, whales },
                    "LandmarkWoken, Discovered and WhaleWoken must each fire once, including after Load.");
            }
            finally
            {
                Progress.LandmarkWoken -= Woke;
                Progress.Discovered -= Found;
                Progress.WhaleWoken -= Whale;
                Progress.Reset -= Reset;
                Game.Enter(mode);
                Progress.Now = previous;
            }
        }

        [Test]
        public void JournalHasUniqueCompletePagesForEachLandmarkAndWhale()
        {
            var ids = new HashSet<string>();
            foreach (var d in Journal.All)
            {
                Assert.IsFalse(new[] { d.Id, d.Title, d.Hint, d.Note }.Any(string.IsNullOrWhiteSpace), $"Fill in all text for page '{d.Id}'.");
                Assert.IsTrue(ids.Add(d.Id), $"Remove duplicate journal id '{d.Id}'.");
                Assert.IsTrue(Journal.TryGet(d.Id, out var page) && page == d, $"Index '{d.Id}' in Journal.TryGet.");
                Assert.LessOrEqual(d.Note.Length, 90, $"Shorten the note for '{d.Id}'.");
            }
            var expected = Enum.GetNames(typeof(Landmark)).Select(n => n == "GiantTree" ? "giant_tree" :
                n == "SummitBell" ? "summit" : n.ToLowerInvariant()).Append("whale");
            CollectionAssert.AreEquivalent(expected, Journal.All.Where(d => d.Kind == DiscoveryKind.Landmark).Select(d => d.Id),
                "Give every landmark and the whale one Landmark page.");
        }
    
        /// <summary>A door leaf was faded while somebody went in for the first time. The room took that for its usual state, and gave it back: the house had no door any more.</summary>
        [Test]
        public void WhatTwoHaveHiddenComesBackWhoeverLetsGoFirst([Values] bool fadeFirst, [Values] bool fadeLast, [Values(UnityEngine.Rendering.ShadowCastingMode.On, UnityEngine.Rendering.ShadowCastingMode.TwoSided)] UnityEngine.Rendering.ShadowCastingMode usual)
        {
            Type shadows = typeof(Progress).Assembly.GetType("Stillwind.Shadows");
            var leaf = new GameObject("leaf");
            try
            {
                var r = leaf.AddComponent<MeshRenderer>();
                r.shadowCastingMode = usual;
                void Ask(bool fade, bool on) => shadows.GetMethod(fade ? "Hide" : "Silence").Invoke(null, new object[] { r, on });
                Ask(fadeFirst, true);
                Assert.AreEqual(fadeFirst ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                Ask(!fadeFirst, true);
                Assert.IsTrue(r.forceRenderingOff, "Faded, and in a room with the sun in it: neither the leaf nor its shadow should be there.");
                Ask(!fadeLast, false);
                Assert.AreEqual(fadeLast ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                Ask(fadeLast, false);
                Assert.AreEqual(usual, r.shadowCastingMode, "Both have let go, and it is not as it was.");
                Assert.IsFalse(r.forceRenderingOff, "Both have let go, and it is still not drawn.");
            }
            finally { UnityEngine.Object.DestroyImmediate(leaf); }
        }
    }
}
