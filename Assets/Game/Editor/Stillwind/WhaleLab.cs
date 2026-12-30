using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Looks at the whale and at its scarf without playing up to the ending first. Places are given in the whale's own axes:
    /// to its right, above the middle of its back, towards its head.</summary>
    public static class WhaleLab
    {
        static string s_Folder, s_From, s_At;
        static float s_Until, s_Every, s_Next, s_Fov;
        static int s_N, s_W, s_H;

        /// <summary>Where its breath rises, whether anything hangs over it, and how far the player has to go.</summary>
        public static string Foot()
        {
            var w = SkyWhale.Current;
            if (w == null || w.Column == null || !Player.Exists) return "no whale";
            Vector3 foot = w.Column.transform.position, me = Player.Current.Position;
            return $"{w.Now}, foot ({foot.x:0.0}, {foot.y:0.0}, {foot.z:0.0}) {(w.Column.active ? "blows" : "still")}, {(OpenSky.Above(foot) ? "open sky" : "SOMETHING ABOVE")}, "
                + $"player ({me.x:0.0}, {me.y:0.0}, {me.z:0.0}) {Player.Current.State}, {Vector2.Distance(new Vector2(me.x, me.z), new Vector2(foot.x, foot.z)):0.0} m away{(SkyWhale.Ridden ? ", on its back" : "")}";
        }


        /// <summary>Awake, with or without its scarf, as if a journey had been loaded that got this far.</summary>
        public static string Dress(bool on = true)
        {
            foreach (Landmark l in System.Enum.GetValues(typeof(Landmark))) if (!Progress.IsAwake(l)) Progress.Now.woken.Add((int)l);
            Progress.Now.whaleAwake = true;
            if (on) Progress.Set("scarf_worn"); else Progress.Now.flags.Remove("scarf_worn");
            Progress.Load(Progress.Now);
            var knitted = typeof(SkyWhale).Assembly.GetType("Stillwind.SkyWhaleScarf").GetProperty("Longest").GetValue(null);
            return $"slowest step of the knitting {knitted:F3} s. {Bot.Whale()}";
        }

        /// <summary>One picture with the whale held at a certain place, for comparing its shadow before and after a change. Places are those of the island,
        /// or, with a space before them, counted from the middle of the shadow.</summary>
        public static string Shade(string file, string whale, float yaw, string from, string at, float fov = 50f, float strength = 0.9f, int w = 1100, int h = 688)
        {
            var it = SkyWhale.Current;
            if (it == null) return "no whale";
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Transform b = it.Body;
            Vector3 was = b.position; Quaternion turned = b.rotation;
            b.SetPositionAndRotation(V(whale), Quaternion.Euler(0f, yaw, 0f));
            object shadow = typeof(SkyWhale).GetField("shadow", any).GetValue(it);
            var tick = shadow.GetType().GetMethod("Tick", any);
            tick.Invoke(shadow, new object[] { b, strength });
            Vector3 sun = Shader.GetGlobalVector("_SwSunDir"), foot = b.position;
            for (int i = 0; i < 40; i++) foot = b.position - sun * ((b.position.y - Mathf.Max(Island.Height(foot.x, foot.z), 0f)) / Mathf.Max(sun.y, 0.2f));
            string s = $"sun {sun:F2}, the middle of the shadow at {foot:F0}, " + Shots.One(file, V(from) + (from.StartsWith(" ") ? foot : Vector3.zero), V(at) + (at.StartsWith(" ") ? foot : Vector3.zero), fov, w, h);
            b.SetPositionAndRotation(was, turned);
            tick.Invoke(shadow, new object[] { b, 0.9f });
            return s;
        }

        /// <summary>The sleeping whale without its rock, seen as by the film's second camera, with other folds of the fins (four numbers each for arm and hand of the left
        /// one, as tools/art/blender/whale.py works them out). Nothing changes when both are "-".</summary>
        public static string Fins(string file, string arm, string hand, float at = 0.5f, bool rock = false, float fold = 1f)
        {
            var it = SkyWhale.Current;
            if (it == null) return "no whale";
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object body = typeof(SkyWhale).GetField("body", any).GetValue(it), crust = typeof(SkyWhale).GetField("crust", any).GetValue(it);
            var folds = (Quaternion[])body.GetType().GetField("s_Fold", any).GetValue(null);
            var was = (Quaternion[])folds.Clone();
            if (arm != "-")
            {
                Quaternion Q(string t) { string[] n = t.Split(','); return new Quaternion(F(n[0]), F(n[1]), F(n[2]), F(n[3])).normalized; }
                folds[0] = Q(arm); folds[1] = Q(hand);
                for (int i = 0; i < 2; i++) folds[i + 2] = new Quaternion(folds[i].x, -folds[i].y, -folds[i].z, folds[i].w);
            }
            var how = body.GetType().GetField("Fold", any);
            object before = how.GetValue(body);
            how.SetValue(body, fold);
            foreach (string name in new[] { "Pose", "Step", "Tick" })
            {
                var m = body.GetType().GetMethod(name, any);
                if (m == null || m.GetParameters().Length != 1 || m.GetParameters()[0].ParameterType != typeof(float)) continue;
                m.Invoke(body, new object[] { 0f });
                break;
            }
            if (!rock) crust.GetType().GetMethod("Set", any).Invoke(crust, new object[] { false });
            Vector3 from = Vector3.Lerp(new Vector3(-60f, -5f, 36f), new Vector3(-51f, -11f, 0f), at), to = Vector3.Lerp(new Vector3(-8f, -8f, 20f), new Vector3(-8f, -9f, -6f), at);
            Shots.One(file, it.Body.TransformPoint(from), it.Body.TransformPoint(to), Mathf.Lerp(50f, 54f, at), 1000, 420);
            if (!rock) crust.GetType().GetMethod("Set", any).Invoke(crust, new object[] { true });
            System.Array.Copy(was, folds, 4);
            how.SetValue(body, before);
            return file;
        }

        static float F(string t) => float.Parse(t, CultureInfo.InvariantCulture);

        /// <summary>The player, standing on its back.</summary>
        public static string Stand(float x, float z, float yaw = 0f)
        {
            Transform b = SkyWhale.Current.Body;
            Vector3 from = b.TransformPoint(new Vector3(x, 9f, z));
            if (!Physics.Raycast(from, Vector3.down, out var hit, 40f)) return "nothing below";
            Player.Current.Teleport(hit.point + Vector3.up * 0.05f, b.eulerAngles.y + yaw);
            Cam.Rig?.Snap();
            return $"on {hit.collider.name}, {b.InverseTransformPoint(hit.point)}";
        }

        /// <summary>What a ray from above meets on the way from side to side at this distance from the middle.</summary>
        public static string Across(float z, float step = 1f)
        {
            Transform b = SkyWhale.Current.Body;
            var s = new System.Text.StringBuilder();
            for (float x = -20f; x <= 20f; x += step)
            {
                Vector3 from = b.TransformPoint(new Vector3(x, 12f, z));
                if (Physics.Raycast(from, -b.up, out var hit, 40f)) s.Append($"{x:F0}: {b.InverseTransformPoint(hit.point).y:F2} {hit.collider.name}{(hit.collider.sharedMaterial != null ? "" : "")}, ");
            }
            return s.ToString();
        }

        public static string Shot(string file, string from, string at, float fov = 45f, int w = 1100, int h = 688)
        {
            Transform b = SkyWhale.Current.Body;
            return Shots.One(file, b.TransformPoint(V(from)), b.TransformPoint(V(at)), fov, w, h);
        }

        /// <summary>The same view again and again, to see how things move.</summary>
        public static string Row(string folder, float seconds, float every, string from, string at, float fov = 45f, int w = 800, int h = 500)
        {
            s_Folder = folder; s_From = from; s_At = at; s_Fov = fov; s_Every = every; s_W = w; s_H = h; s_N = 0;
            s_Until = Time.time + seconds; s_Next = Time.time;
            Time.captureDeltaTime = 1f / 60f;
            EditorApplication.update -= Roll;
            EditorApplication.update += Roll;
            return "rolling";
        }

        public static string Rolling() => s_Folder == null ? "done" : $"{s_N} so far";

        static void Roll()
        {
            if (!Application.isPlaying || Time.time > s_Until)
            {
                Time.captureDeltaTime = 0f;
                s_Folder = null;
                EditorApplication.update -= Roll;
                return;
            }
            if (Time.time < s_Next) return;
            s_Next += s_Every;
            Shot($"{s_Folder}/{s_N++:000}.jpg", s_From, s_At, s_Fov, s_W, s_H);
        }

        /// <summary>Where a player has to look to see the knot: direction, pitch, distance, and whether the journal has the page.</summary>
        public static string From()
        {
            Vector3 to = (SkyWhale.Current.Scarf ?? SkyWhale.Current.Body.position) - Cam.Rig.Camera.transform.position;
            Vector3 e = Quaternion.LookRotation(to).eulerAngles;
            return string.Format(CultureInfo.InvariantCulture, "{0:F1} {1:F1} {2:F1} {3}", e.y, Mathf.DeltaAngle(0f, e.x), to.magnitude, Progress.Found("scarf"));
        }

        /// <summary>The player's own hand turns the view to the knot and follows it, as somebody would who has seen something up there.</summary>
        public static string Gaze(bool on = true)
        {
            EditorApplication.update -= Follow;
            if (on) EditorApplication.update += Follow; else GameInput.FakeLook = null;
            return From();
        }

        static void Follow()
        {
            if (!Application.isPlaying || SkyWhale.Current == null) { EditorApplication.update -= Follow; return; }
            Vector3 to = (SkyWhale.Current.Scarf ?? SkyWhale.Current.Body.position) - Cam.Rig.Camera.transform.position, e = Quaternion.LookRotation(to).eulerAngles;
            float yaw = Mathf.DeltaAngle(Cam.Rig.Yaw, e.y), pitch = ((CameraRig)Cam.Rig).HandPitch - Mathf.DeltaAngle(0f, e.x);
            GameInput.FakeLook = new Vector2(Mathf.Clamp(yaw * 0.03f, -0.45f, 0.45f), Mathf.Clamp(pitch * 0.03f, -0.4f, 0.4f));
        }

        static Vector3 V(string s)
        {
            var p = s.Split(',');
            float N(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
            return new Vector3(N(0), N(1), N(2));
        }
    }
}
