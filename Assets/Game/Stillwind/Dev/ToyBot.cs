using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Plays with the toys for longer than one touch: three breaths for the dandelions, a whole sand castle, lanterns and star pictures at night.</summary>
    public sealed class ToyBot : Robot
    {
        /// <summary>what: parts of class names with commas between, or * for all of them.</summary>
        public static ToyBot Begin(string what = "*")
        {
            var b = Make<ToyBot>();
            b.StartCoroutine(b.Play(what));
            return b;
        }

        IEnumerator Play(string what)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            began = Time.time;
            string[] want = what.Split(',');
            bool Wanted(Type t) => what == "*" || want.Any(w => t.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            if (Wanted(typeof(Dandelions))) yield return Blow();
            if (Wanted(typeof(SoapBowl))) yield return Soap();
            if (Wanted(typeof(SandCastle))) yield return Build();
            if (Wanted(typeof(PaintingEasel))) yield return Paint();
            if (Wanted(typeof(SwallowKite))) yield return Fly();
            if (Wanted(typeof(BoatBox))) yield return Sail();
            if (Wanted(typeof(SkyLanterns))) yield return Light();
            if (Wanted(typeof(StarPictures))) yield return Stars();
            yield return null; // the last pictures are taken at the end of the frame
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Doing = "done";
            Done = true;
        }

        // ---- getting there
        IEnumerator Visit(Interactable it, float hour, float away = 1.1f)
        {
            yield return null; // the pictures of the last toy are taken at the end of the frame
            Doing = it.GetType().Name;
            Clock.Hour = hour;
            Clock.Paused = true;
            Vector3 f = it.Focus, back = it.transform.position - it.transform.forward * away;
            back.y = Island.Height(back.x, back.z) + 0.03f;
            Me.Teleport(back, it.transform.eulerAngles.y);
            Cam.Rig?.Snap();
            yield return Rest(1.2f);
            if (Interactor.Target != it) yield return Face(it);
            else Note($"prompt \"{it.Prompt}\"");
        }

        // ---- one after the other
        IEnumerator Blow()
        {
            var it = Find<Dandelions>();
            yield return Visit(it, 9.2f, 0f);
            Vector3 p = Me.Position;
            Picture("dandelion_0", Side(p, 200f, 6f, 1.6f), p + Vector3.up * 0.9f);
            yield return Tap();
            yield return Rest(0.35f);
            Picture("dandelion_1", Side(p, 200f, 6f, 1.6f), p + Vector3.up * 0.9f);
            for (int i = 0; i < 2; i++) { yield return Tap(); yield return Rest(0.5f); }
            Picture("dandelion_2", Side(p, 200f, 7f, 1.6f), p + Vector3.up * 1.3f);
            yield return Rest(1.4f);
            Picture("dandelion_3", Side(p, 200f, 8f, 1.6f), p + Vector3.up * 1.9f);
            GameInput.FakeMove = Vector2.up;
            GameInput.FakeSprint = true;
            yield return new WaitForSeconds(1f);
            Picture("dandelion_4");
            yield return Rest(0.2f);
        }

        IEnumerator Soap()
        {
            var it = Find<SoapBowl>();
            yield return Visit(it, 16.6f, 0.95f);
            yield return Tap();
            yield return Rest(0.8f);
            if (HandItem.Current == null) { Complain("no hoop in the hand"); yield break; }
            yield return Press(0.1f);
            yield return Rest(0.9f);
            Picture("soap_1", Side(Me.Position, Me.Yaw() + 70f, 3.2f, 1.3f), Me.Position + Vector3.up * 1.1f + Me.Forward);
            yield return Press(2.6f);
            Picture("soap_2", Side(Me.Position, Me.Yaw() + 60f, 2.6f, 1.3f), Me.Position + Vector3.up * 1.1f + Me.Forward * 0.6f);
            yield return Rest(1.4f);
            Picture("soap_3", Side(Me.Position, Me.Yaw() + 60f, 3.4f, 1.3f), Me.Position + Vector3.up * 1.4f + Me.Forward);
            GameInput.FakeMove = new Vector2(0.35f, 1f).normalized;
            GameInput.FakeSprint = true;
            yield return new WaitForSeconds(2f);
            Picture("soap_4");
            Vector3 way = Me.Velocity.normalized;
            Picture("soap_5", Me.Position + way * 3.2f + Vector3.up * 1.5f + Vector3.Cross(way, Vector3.up) * 1.6f, Me.Position + Vector3.up * 0.9f - way);
            yield return Rest(0.5f);
            HandItem.PutAway();
        }

        IEnumerator Build()
        {
            var it = Find<SandCastle>();
            yield return Visit(it, 10.5f, 1.6f);
            Vector3 p = it.transform.position;
            int buckets = 0;
            for (int i = 1; i <= 11 && it.Available | i == 1; i++)
            {
                if (Interactor.Target != it) yield return Face(it);
                GameInput.FakeInteract = true;
                yield return new WaitForSeconds(it.HoldSeconds + 0.25f);
                GameInput.FakeInteract = false;
                yield return Rest(0.6f);
                for (float t = 0f; t < 3f && !it.Available; t += Time.deltaTime) yield return null;
                yield return Rest(0.1f);
                buckets++;
                if (i == 4) Picture("sand_1", Side(p, it.transform.eulerAngles.y + 150f, 3f, 1.7f), p + Vector3.up * 0.3f);
                if (i == 6) Picture("sand_2");
            }
            yield return Rest(1f);
            Picture("sand_3", Side(p, it.transform.eulerAngles.y + 150f, 3f, 1.7f), p + Vector3.up * 0.3f);
            Picture("sand_4", Side(p, it.transform.eulerAngles.y - 120f, 2.4f, 0.7f), p + Vector3.up * 0.4f);
            Picture("sand_5");
            Note($"{buckets} buckets, now \"{it.Prompt}\", available {it.Available}; {((CameraRig)Cam.Rig).Notes}");
        }

        IEnumerator Paint()
        {
            var it = Find<PaintingEasel>();
            yield return Visit(it, 17.2f, 1f);
            Transform e = it.transform;
            Vector3 canvas = e.position + Vector3.up * 1.15f;
            Picture("easel_0");
            yield return Tap();
            yield return Rest(2f);
            Picture("easel_1", canvas - e.forward * 1.25f + e.right * 0.75f + Vector3.up * 0.25f, canvas);
            yield return Rest(6f);
            Picture("easel_2", canvas - e.forward * 1.25f + e.right * 0.75f + Vector3.up * 0.25f, canvas);
            yield return Rest(14f);
            Picture("easel_3", canvas - e.forward * 0.95f + e.right * 0.3f + Vector3.up * 0.12f, canvas);
            Picture("easel_4");
            Note($"the easel says \"{it.Prompt}\"");
        }

        IEnumerator Fly()
        {
            var it = Find<SwallowKite>();
            yield return Visit(it, 15.5f, 1.2f);
            yield return Tap();
            yield return Rest(3f);
            Picture("kite_1");
            foreach (var m in new[] { new Vector2(0.9f, 0f), new Vector2(-0.9f, 0f), new Vector2(1f, 0f), new Vector2(0f, -1f) })
            {
                GameInput.FakeMove = m;
                for (float t = 0f; t < 1.7f; t += Time.deltaTime) yield return null;
                Picture($"kite_{m.x * 10:0}_{m.y * 10:0}");
            }
            yield return Rest(1f);
            Picture("kite_2");
            Vector3 p = Me.Position;
            Picture("kite_3", p + Me.Forward * 3.2f + Vector3.up * 1.5f, p + Vector3.up * 1.2f);
            Check(Me.State == MoveState.Attached, "holding the line");
            yield return Tap();
            yield return Rest(2f);
            Check(Me.State != MoveState.Attached, "letting go of the line");
        }

        IEnumerator Sail()
        {
            var it = Find<BoatBox>(b => b.name.Contains("dam")) ?? Find<BoatBox>();
            yield return Visit(it, 18.7f);
            yield return Tap();
            yield return Rest(1.6f);
            var boat = HandItem.Current;
            if (boat == null) { Complain("no boat in the hand"); yield break; }
            Picture("boat_1", Side(Me.Position, Me.Yaw() + 35f, 2f, 1.3f), Me.Position + Vector3.up * 0.9f);
            // to the nearest water
            Vector3 from = Me.Position, to = from;
            float best = 1e9f;
            for (int k = 0; k < 720; k++)
            {
                Vector3 q = from + Quaternion.Euler(0f, k * 17f, 0f) * Vector3.forward * (2f + k * 0.03f);
                float deep = Island.WaterLevel(q.x, q.z, out _) - Island.Height(q.x, q.z), far = (q - from).sqrMagnitude;
                if (deep > 0.25f && deep < 50f && far < best) { best = far; to = q; }
            }
            Note($"water {Mathf.Sqrt(best):F1} m away");
            for (float t = 0f; t < 12f && !boat.HeldPrompt.StartsWith("Set"); t += Time.deltaTime) { Steer(to, false, true); yield return null; }
            yield return Rest(0.3f);
            Note($"in the hand: \"{boat.HeldPrompt}\"");
            yield return Press(0.1f);
            yield return Rest(2.2f);
            Vector3 p = boat != null ? boat.transform.position : to;
            Picture("boat_2", Vector3.Lerp(p, Me.Position, 0.9f) + Vector3.up * 1.2f, p, 40f);
            yield return Rest(5f);
            if (boat == null) { Complain("the boat is gone"); yield break; }
            Vector3 now = boat.transform.position;
            Note($"it sailed {Vector3.Distance(p, now):F1} m in 5 s");
            Picture("boat_3", now + (Me.Position - now).normalized * 1.8f + Vector3.up * 0.8f, now, 40f);
            Clock.Hour = 21.5f;
            yield return Rest(2.5f);
            now = boat != null ? boat.transform.position : now;
            Picture("boat_4", now + (Me.Position - now).normalized * 1.8f + Vector3.up * 0.8f, now, 40f);
        }

        IEnumerator Light()
        {
            var it = Find<SkyLanterns>(b => !b.name.Contains("lake")) ?? Find<SkyLanterns>();
            yield return Visit(it, 13f);
            Vector3 p = it.transform.position;
            yield return Tap();
            yield return Rest(1.6f);
            Picture("lantern_day", Side(p, it.transform.eulerAngles.y + 120f, 3f, 1.5f), p + Vector3.up * 1.2f);
            yield return Rest(4f);
            Clock.Hour = 21f;
            yield return Rest(2f);
            for (int i = 0; i < 3; i++)
            {
                if (Interactor.Target != it) yield return Face(it);
                yield return Tap();
                yield return Rest(1.5f);
                if (i == 0) Picture("lantern_1", Side(p, it.transform.eulerAngles.y + 120f, 3f, 1.5f), p + Vector3.up * 1.2f);
                yield return Rest(1.6f);
            }
            Picture("lantern_2", Side(p, 180f, 7f, 1.4f), p + Vector3.up * 4f, 60f);
            yield return Rest(8f);
            Picture("lantern_3", Side(p, 180f, 9f, 1.4f), p + Vector3.up * 9f, 70f);
            yield return Rest(10f);
            Picture("lantern_4", Side(p, 180f, 26f, 3f), p + Vector3.up * 14f, 70f);
            Vector3 plaza = Island.Place("plaza");
            Picture("lantern_5", plaza + new Vector3(3f, 1.7f, -14f), plaza + new Vector3(0f, 9f, 10f), 70f);
        }

        IEnumerator Stars()
        {
            var it = Find<StarPictures>(b => !b.name.Contains("camp")) ?? Find<StarPictures>();
            yield return Visit(it, 23f, 0.6f);
            Picture("stars_0", Side(it.transform.position, it.transform.eulerAngles.y + 140f, 3f, 1.8f), it.transform.position + Vector3.up * 0.2f);
            yield return Tap();
            yield return Rest(4f);
            Picture("stars_1");
            Picture("stars_2", Side(it.transform.position, it.transform.eulerAngles.y + 140f, 2.6f, 1.5f), it.transform.position + Vector3.up * 0.3f);
            // like a hand: a nudge to the side, then rest until the view has settled on a star
            GameInput.FakeUse = true;
            foreach (var way in new[] { Vector2.zero, new Vector2(1f, 0.1f), new Vector2(0.3f, 1f), new Vector2(-1f, 0.5f), new Vector2(-0.4f, -1f), new Vector2(0.6f, -0.8f) })
            {
                GameInput.FakeLook = way * 0.28f;
                yield return new WaitForSeconds(way == Vector2.zero ? 0.1f : 0.6f);
                GameInput.FakeLook = Vector2.zero;
                yield return new WaitForSeconds(1.3f);
                Note($"stars joined: {it.Joined}; {it.Notes}");
            }
            Picture("stars_3");
            GameInput.FakeUse = false;
            GameInput.FakeLook = null;
            yield return Rest(1.6f);
            Note($"star pictures: {it.Count}");
            Picture("stars_4");
            GameInput.FakeInteract = true;
            yield return null;
            yield return null;
            GameInput.FakeInteract = false;
            yield return Rest(2f);
            if (Me.State == MoveState.Attached) { GameInput.FakeJump = true; yield return null; yield return null; GameInput.FakeJump = false; yield return Rest(2f); }
            Check(Me.State != MoveState.Attached, "getting up from the quilt");
        }

        void Check(bool good, string what) { if (good) Note("ok  " + what); else Complain(what); }
    }

    static class RobotWords
    {
        public static float Yaw(this IPlayer p) => Quaternion.LookRotation(new Vector3(p.Forward.x, 0f, p.Forward.z)).eulerAngles.y;
    }
}
