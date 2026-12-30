using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.TestTools;

namespace Stillwind
{
    /// <summary>The island comes up whole, and then costs nothing extra while one just stands there.</summary>
    public sealed class SceneTests : PlayTest
    {
        [UnityTest]
        public IEnumerator TheIslandStartsWithEverythingInPlaceAndNoComplaints()
        {
            yield return Seconds(5f); // an error or an exception in this time fails the test by itself
            Assert.IsNotNull(Hud.Screen, "The interface did not start: is UiRoot in the scene?");
            Assert.IsNotNull(Sfx.Backend, "Nobody plays sounds: is AudioDirector in the scene?");
            Assert.IsNotNull(Fx.Backend, "Nobody draws effects: is FxSystem in the scene?");
            Assert.IsNotNull(Cam.Rig?.Camera, "The camera rig has no camera.");
            Assert.IsNotNull(SkySystem.Current, "There is no SkySystem.");
            Assert.IsNotNull(WeatherDirector.Current, "There is no WeatherDirector.");
            Assert.IsNotNull(WildlifeSystem.Current, "There is no WildlifeSystem.");
            Assert.IsNotNull(SkyWhale.Current, "There is no whale.");
            foreach (Landmark l in Enum.GetValues(typeof(Landmark)))
            {
                Assert.IsNotNull(LandmarkSite.Of(l), $"The landmark {l} is not in the scene.");
                Assert.IsFalse(LandmarkSite.Of(l).IsAwake, $"{l} is awake before anybody has touched it.");
            }
            Assert.That(Interactable.All.Count, Is.GreaterThan(100), "Most of the things to touch are missing.");
            Assert.That(WildlifeSystem.Current.Animals.Count, Is.GreaterThan(20), "Most of the animals are missing.");

            // the game says so when a model, a sound, a part or a place is not there
            string[] missing = { "No model called", "No sound called", "no place called", "has no part called", "has no bone", "Unknown discovery", "is missing", "is not in the Bank", "cannot be read" };
            string[] said = Warnings.Where(w => missing.Any(w.Contains)).Distinct().ToArray();
            Assert.That(said, Is.Empty, "Something is missing:\n" + string.Join("\n", said));
            yield return Safe(3f, "the start");
        }

        [UnityTest]
        public IEnumerator TheIslandCanBeLeftAndEnteredAgain()
        {
            int animals = WildlifeSystem.Current.Animals.Count;
            for (int i = 0; i < 2; i++)
            {
                yield return Load();
                yield return Seconds(1f);
            }
            Assert.That(Interactable.All, Is.Unique, "Something is in the list of things to touch twice: its OnEnable signs it up again.");
            Assert.That(Interactable.All.Count, Is.EqualTo(All<Interactable>().Count(i => i.isActiveAndEnabled)), "The list of things to touch is not what is there: somebody of the last visit did not sign off in OnDisable.");
            Assert.That(WildlifeSystem.Current.Animals.Count, Is.EqualTo(animals), "The number of animals changes when the scene is loaded again.");
            Assert.That(Updraft.All.Count(u => u == null), Is.Zero, "Rising air of the last visit is still in the list.");
            Assert.That(All<AudioListener>().Length, Is.EqualTo(1), "There has to be exactly one pair of ears.");
            Inside.NewJourney(0);
            yield return Seconds(1f);
            Assert.That(Me.State, Is.EqualTo(MoveState.Ground), $"A new journey after two returns to the title does not begin on the pier. {Where()}");
        }

        // ---- garbage
        /// <summary>Counts what the scripts throw away between the start and the end of one part of the frame. The Editor and the test itself are not in there.</summary>
        sealed class Counter
        {
            ProfilerRecorder recorder = new ProfilerRecorder("GC.Alloc", 1, ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            public long Count, Bytes;

            // the usual loop comes back only with the next frame, so both are still called once after Free
            public void Begin() { if (recorder.Valid) recorder.Start(); }
            public void End()
            {
                if (!recorder.Valid) return;
                recorder.Stop();
                if (recorder.Count > 0) { ProfilerRecorderSample s = recorder.GetSample(0); Count += s.Count; Bytes += s.Value; }
                recorder.Reset();
            }
            public void Free() => recorder.Dispose();
        }

        static PlayerLoopSystem Between(PlayerLoopSystem loop, Type phase, Counter c)
        {
            if (loop.subSystemList == null) return loop;
            var parts = new List<PlayerLoopSystem>();
            foreach (PlayerLoopSystem part in loop.subSystemList)
            {
                if (part.type != phase) { parts.Add(Between(part, phase, c)); continue; }
                parts.Add(new PlayerLoopSystem { type = typeof(Counter), updateDelegate = c.Begin });
                parts.Add(part);
                parts.Add(new PlayerLoopSystem { type = typeof(SceneTests), updateDelegate = c.End });
            }
            loop.subSystemList = parts.ToArray();
            return loop;
        }

        [UnityTest]
        public IEnumerator StandingStillLeavesNoGarbage([Values("in a meadow", "in a house")] string where)
        {
            yield return Put(Land(75f, 9f), 0f, 10f);
            if (where == "in a house")
            {
                Home home = Home.Named("home_wren");
                yield return Put(home.transform.TransformPoint(home.Floor) + Vector3.up * 0.1f, 0f, 6f);
                Assert.That(Home.Now, Is.EqualTo(home), $"This is not the inside of Wren's house. {Where()}");
            }
            const int frames = 90;
            var counters = new[] { new Counter(), new Counter() };
            var names = new[] { "Update", "LateUpdate" };
            var each = new[] { new long[frames], new long[frames] };
            counters[0].Begin();
            GC.KeepAlive(new byte[100]);
            counters[0].End();
            Assert.That(counters[0].Count, Is.GreaterThan(0), "The counter does not see garbage that was made on purpose, so this test proves nothing. Is the marker still called 'GC.Alloc'?");
            PlayerLoopSystem usual = PlayerLoop.GetCurrentPlayerLoop();
            ProfilerRecorder whole = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", frames);
            try
            {
                PlayerLoop.SetPlayerLoop(Between(Between(usual, typeof(Update.ScriptRunBehaviourUpdate), counters[0]), typeof(PreLateUpdate.ScriptRunBehaviourLateUpdate), counters[1]));
                yield return Frames(3);
                foreach (Counter c in counters) c.Count = c.Bytes = 0;
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    for (int k = 0; k < 2; k++) { each[k][i] = counters[k].Count; counters[k].Count = 0; }
                }
            }
            finally
            {
                PlayerLoop.SetPlayerLoop(usual);
                foreach (Counter c in counters) c.Free();
            }
            long all = 0;
            for (int i = 0; i < whole.Count; i++) all += whole.GetSample(i).Value;
            long perFrame = whole.Count > 0 ? all / whole.Count : 0;
            whole.Dispose();
            Debug.Log($"Standing still: {perFrame} bytes of garbage a frame, with the Editor and the test; scripts alone {counters[0].Bytes + counters[1].Bytes} bytes in {frames} frames.");
            for (int k = 0; k < 2; k++)
            {
                int dirty = each[k].Count(n => n > 0);
                // something that happens now and then may allocate, something that happens every frame may not
                Assert.That(dirty, Is.LessThanOrEqualTo(frames / 10), $"After ten seconds of standing still {where}, {names[k]} of some script leaves garbage in {dirty} of {frames} frames, {each[k].Max()} pieces at most. Look for it in the Profiler, column GC Alloc.");
            }
        }

        /// <summary>While the title is showing, the finished game translates the whole program, so that nothing stops when something is done for the first time.
        /// Here all of it is done at once: no part of it may complain, and everything goes on as before.</summary>
        [UnityTest]
        public IEnumerator TheWholeProgramCanBeTranslatedAheadOfTime()
        {
            string words = EarlyCode.Everything();
            Debug.Log(words);
            Assert.That(int.Parse(words.Split(' ')[0]), Is.GreaterThan(3000), "Most of the program was left out: " + words);
            Assert.That(words, Does.Contain(" 0 refused"), "Some of it cannot be translated, and nobody would have heard of it.");
            yield return Safe(3f, "translating the program");
        }

        [UnityTest]
        public IEnumerator EveryEffectHasItsPictureAndShowsSomething()
        {
            Assert.IsNotNull(Fx.Backend, "Nobody plays effects in this scene.");
            var kinds = (System.Array)Inside.Get(Fx.Backend, "m_Kinds");
            foreach (FxKind kind in System.Enum.GetValues(typeof(FxKind)))
            {
                object part = kinds.GetValue((int)kind);
                Assert.IsNotNull(part, $"FxSystem.Build knows nothing about {kind}: whoever plays it sees nothing.");
                Fx.Play(kind, Me.Position + Vector3.up * 1.5f, Vector3.up, 1f);
                yield return null;
                for (; part != null; part = Inside.Get(part, "also"))
                {
                    var ps = (ParticleSystem)Inside.Get(part, "ps");
                    Material paint = ps.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                    Assert.That(ps.particleCount, Is.GreaterThan(0), $"{kind} was played next to the player, and '{ps.name}' shows nothing.");
                    Assert.IsTrue(paint != null && paint.shader.isSupported, $"The shader of '{ps.name}' does not run on this computer.");
                    Assert.IsTrue(paint.GetTexture("_BaseMap") != null, $"{kind} is made of white squares: the picture of '{ps.name}' is not in the Bank.");
                }
            }
        }

        [UnityTest]
        public IEnumerator EveryButtonHasItsThai()
        {
            yield return Seconds(1f);
            int before = Settings.Language;
            try
            {
                Settings.Language = Lingo.ThaiLanguage;
                Lingo.Missing.Clear();
                foreach (Interactable it in Interactable.All) if (it != null) Lingo.Say(it.Prompt);
                Assert.That(Lingo.Missing, Is.Empty, "These would be shown in English. Write their Thai into tools/words/thai_1_game.txt and run tools/words/thai.py: " + string.Join(" | ", Lingo.Missing));
            }
            finally { Settings.Language = before; Lingo.Missing.Clear(); }
        }

        [UnityTest]
        public IEnumerator EveryLetterIsStillReadableAfterComingBack()
        {
            System.Reflection.MethodInfo check = Inside.Class("UiFonts").GetMethod("Check", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (check == null) Assert.Ignore("This game has no UiFonts.Check to ask.");
            string first = (string)check.Invoke(null, null);
            Assert.That(first, Does.Not.Contain("WRONG"), "Letters are missing or empty right after the start: " + first);
            yield return Load(); // the fonts live longer than the scene
            yield return Seconds(1f);
            string later = (string)check.Invoke(null, null);
            Assert.That(later, Does.Not.Contain("WRONG"), "Letters are missing or empty after the island was left and entered again: " + later);
        }
    }
}
