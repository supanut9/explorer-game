using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Flies the whale without a scene: ninety metres of animal must never touch the island.</summary>
    public sealed class WhaleTests
    {
        const float Dt = 1f / 30f;

        static readonly List<string> s_Trouble = new List<string>();
        static float s_Slowest;
        IslandData previous;

        [SetUp]
        public void BindIsland()
        {
            s_Trouble.Clear();
            previous = Island.Data;
            Assert.IsNotNull(Bank.Asset, "Build Resources/Stillwind/Bank before testing the whale.");
            Island.Bind(Bank.Asset.island);
        }

        [TearDown]
        public void RestoreIsland()
        {
            Island.Bind(previous);
            if (previous == null) Wind.Bind(null);
            Assert.That(s_Trouble, Is.Empty, string.Join("\n", s_Trouble));
        }

        sealed class Log
        {
            public float Room = float.MaxValue, Jump, Turn, Bank, Seconds;
            public Vector3 Tight;
        }

        static void Fly(SkyWhaleFlight whale, Log log, SkyWhaleFlight.Way until, float most)
        {
            Vector3 was = whale.Position;
            int n = 0;
            for (float t = 0f; t < most && whale.Mode != until; t += Dt)
            {
                Vector3 speed = whale.Velocity;
                whale.Step(Dt);
                log.Seconds += Dt;
                log.Jump = Mathf.Max(log.Jump, (whale.Position - was - (speed + whale.Velocity) * 0.5f * Dt).magnitude);
                was = whale.Position;
                log.Turn = Mathf.Max(log.Turn, Mathf.Abs(whale.Turning));
                log.Bank = Mathf.Max(log.Bank, Mathf.Abs(whale.Bank));
                if (n++ % 6 != 0) continue;
                float room = SkyWhaleRoute.Clearance(whale.Position, whale.Rotation);
                if (room < log.Room) { log.Room = room; log.Tight = whale.Position; }
            }
            if (whale.Mode != until) s_Trouble.Add($"still busy after {most} s at {whale.Position}, speed {whale.Velocity.magnitude:0.0}");
        }

        static void Calm(Log log, string what, float room)
        {
            Debug.Log($"WHALE {what}: {log.Seconds:0} s, least room {log.Room:0.0} m at {log.Tight}, turn {log.Turn:0} degrees/s, bank {log.Bank:0}, jump {log.Jump:0.00} m");
            if (log.Room < room) s_Trouble.Add($"{what}: {log.Room:0.0} m from the island at {log.Tight}");
            if (log.Jump > 0.4f) s_Trouble.Add($"{what}: it jumped {log.Jump:0.0} m");
            if (log.Turn > 32f) s_Trouble.Add($"{what}: it turned like a bird, {log.Turn:0} degrees a second");
        }

        [Test]
        public void TheRoundIsFreeAndCalm()
        {
            var whale = new SkyWhaleFlight();
            whale.PutOnRound(0f);
            var log = new Log();
            Vector3 was = whale.Position;
            float around = 0f, u = whale.U;
            for (int i = 0; i < 30 * 200 && around < SkyWhaleRoute.Count; i++)
            {
                whale.Step(Dt);
                log.Seconds += Dt;
                around += Mathf.Repeat(whale.U - u, SkyWhaleRoute.Count);
                u = whale.U;
                log.Jump = Mathf.Max(log.Jump, Mathf.Abs((whale.Position - was).magnitude - whale.Cruise * Dt));
                was = whale.Position;
                log.Turn = Mathf.Max(log.Turn, Mathf.Abs(whale.Turning));
                log.Bank = Mathf.Max(log.Bank, Mathf.Abs(whale.Bank));
                float room = SkyWhaleRoute.Clearance(whale.Position, whale.Rotation);
                if (room < log.Room) { log.Room = room; log.Tight = whale.Position; }
            }
            Assert.That(around, Is.GreaterThanOrEqualTo(SkyWhaleRoute.Count), "never came around");
            Calm(log, "round", 8f);
        }

        [Test]
        public void TheAwakeningStaysClear()
        {
            var whale = new SkyWhaleFlight();
            var bed = new Vector3(100f, 118f, 62f);
            whale.PutAt(bed, 285f);
            Assert.That(SkyWhaleRoute.Clearance(bed, whale.Rotation), Is.GreaterThan(20f), "its bed");
            whale.Follow(SkyWhaleFilm.Dance(bed, 285f), SkyWhaleFilm.HomeAt);
            var log = new Log();
            Fly(whale, log, SkyWhaleFlight.Way.Round, 40f);
            Calm(log, "dance", 6f);
            Assert.That(log.Seconds, Is.EqualTo(SkyWhaleFilm.Home - SkyWhaleFilm.Leaves).Within(0.2f));
            // and nothing jerks when the round takes over
            Vector3 was = whale.Position;
            whale.Step(Dt);
            Assert.That((whale.Position - was).magnitude, Is.LessThan(1f));
        }

        [Test]
        public void ItComesWhereItIsCalledAndGoesHomeAgain()
        {
            string[] places = { "plaza", "stones", "camp", "pasture", "summit", "viewpoint", "ruins", "beach", "lake_dock", "hot_spring", "cherry", "arrival", "picnic", "lighthouse", "islet", "giant_tree" };
            var refused = new List<string>();
            foreach (string place in places)
            for (int start = 0; start < 3; start++)
            {
                Vector3 spot = Island.Place(place) + new Vector3(3f, 0f, -14f);
                spot.y = Mathf.Max(Island.Height(spot.x, spot.z), 1.3f);
                var whale = new SkyWhaleFlight();
                whale.PutOnRound(start * 3f + 0.4f);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                bool comes = whale.Come(spot, 23f);
                s_Slowest = Mathf.Max(s_Slowest, (float)watch.Elapsed.TotalMilliseconds);
                if (!comes) { refused.Add($"{place} from {start * 3}"); continue; }
                var log = new Log();
                Fly(whale, log, SkyWhaleFlight.Way.Rest, 90f);
                for (int i = 0; i < 120; i++) whale.Step(Dt); // settles and looks where it should
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(whale.Yaw, whale.Trip.Yaw)), Is.LessThan(2f), place);
                Vector3 there = whale.Position + whale.Rotation * SkyWhaleTrip.Beside(whale.Trip.Side);
                Assert.That(Vector2.Distance(new Vector2(there.x, there.z), new Vector2(spot.x, spot.z)), Is.LessThan(2f), $"{place}: it stands somewhere else");
                Assert.That(whale.Position.y - spot.y, Is.LessThan(95f), $"{place}: too high to be lifted");
                Calm(log, $"to {place}, back {whale.Position.y - spot.y:0} m up", 5f);
                log = new Log();
                whale.Leave(12f);
                Fly(whale, log, SkyWhaleFlight.Way.Round, 120f);
                Calm(log, $"home from {place}", 5f);
            }
            // and the way the game asks: it thinks while it swims, and leaves its round without a jump
            var free = new SkyWhaleFlight();
            free.PutOnRound(2f);
            free.Ask(Island.Place("stones") + new Vector3(0f, 0f, 20f), 23f);
            var calm = new Log();
            var patience = System.Diagnostics.Stopwatch.StartNew(); // on a busy computer the other thread gets its turn late
            while (free.Answer == null && patience.Elapsed.TotalSeconds < 15) { System.Threading.Thread.Sleep(4); free.Step(Dt); }
            Assert.That(free.Answer, Is.EqualTo(true), "no answer");
            Fly(free, calm, SkyWhaleFlight.Way.Rest, 90f);
            Calm(calm, "asked to the stones", 7f);
            Debug.Log($"WHALE slowest plan: {s_Slowest:0} ms");
            Debug.Log("WHALE refused: " + string.Join(", ", refused));
            Assert.That(refused.Count, Is.LessThanOrEqualTo(6), string.Join(", ", refused));
        }
    }
}
