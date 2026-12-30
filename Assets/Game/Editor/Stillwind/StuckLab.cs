using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind.EditorTools
{
    /// <summary>Runs at things from all sides, jumps onto them and then tries to get away again: that finds the places where somebody can be wedged in,
    /// has to be rescued, or sees nothing of the explorer any more.</summary>
    public static class StuckLab
    {
        static IEnumerator s_Play;
        static string s_Doing = "nothing";
        static readonly StringBuilder s_Log = new StringBuilder();
        static int s_Frame, s_Jumped;
        static Vector3 s_Was;
        static bool s_Placed, s_Saved;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            s_Play = null; s_Doing = "nothing"; s_Log.Clear(); s_Frame = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || Time.frameCount == s_Frame) return;
            s_Frame = Time.frameCount;
            if (s_Play == null) return;
            if (Player.Exists)
            {
                Vector3 p = Player.Current.Position;
                if (!s_Placed && (p - s_Was).sqrMagnitude > 2.2f) s_Saved = true; // nobody walks this far in one picture: the game has rescued somebody
                s_Was = p;
                s_Placed = false;
            }
            GameInput.FakeJump = Time.frameCount - s_Jumped < 2;
            try { if (!s_Play.MoveNext()) Stop(); }
            catch (System.Exception e) { s_Log.AppendLine("FAILED " + e); Stop(); }
        }

        static void Stop()
        {
            s_Play = null; s_Doing = "DONE";
            GameInput.FakeMove = null; GameInput.FakeJump = false;
            OnDemandRendering.renderFrameInterval = 1;
        }

        public static string State() => s_Doing == "DONE" ? "DONE\n" + s_Log : s_Doing;

        [System.Serializable] sealed class Item { public string n; public float x, z; }
        [System.Serializable] sealed class Dressing { public Item[] props, plants; }
        [System.Serializable] sealed class Land { public Item[] items; }

        /// <summary>kinds: beginnings of model names, or * for every placed kind. each: how many of a kind. sides: from how many directions. near: "x z radius" or nothing.</summary>
        public static string Run(string folder, string kinds = "*", int each = 1, int sides = 6, string near = "0 0 999", int skip = 0, int most = 999)
        {
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            s_Log.Clear();
            s_Play = Trying(folder, kinds, each, sides, near, skip, most);
            s_Doing = "begins";
            return "it tries to get stuck";
        }

        static IEnumerator Trying(string folder, string kinds, int each, int sides, string near, int skip, int most)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            var w = near.Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            var all = new List<Item>();
            var placed = JsonUtility.FromJson<Dressing>(File.ReadAllText("Assets/Art/World/dressing.json"));
            all.AddRange(placed.props); all.AddRange(placed.plants);
            string[] names = kinds.Split(',');
            if (kinds != "*") all.AddRange(JsonUtility.FromJson<Land>(File.ReadAllText("Assets/Art/World/island.json")).items);
            var chosen = all.Where(t => !string.IsNullOrEmpty(t.n) && (kinds == "*" || names.Any(k => t.n.StartsWith(k))) && new Vector2(t.x - w[0], t.z - w[1]).magnitude < w[2])
                .GroupBy(t => t.n).SelectMany(g => g.Take(each)).Skip(skip).Take(most).ToArray();
            Physics.SyncTransforms();
            int stuck = 0, saved = 0, blind = 0, tries = 0;
            for (int i = 0; i < chosen.Length; i++)
            {
                var t = chosen[i];
                for (int k = 0; k < sides; k++)
                {
                    s_Doing = $"{t.n} ({i + 1} of {chosen.Length}), side {k + 1}: {stuck} stuck, {saved} rescued, {blind} unseen of {tries}";
                    Vector3 outward = Quaternion.Euler(0f, (k + 0.5f * (i % 2)) * 360f / sides, 0f) * Vector3.forward, centre = new Vector3(t.x, 0f, t.z);
                    if (!Start(centre, outward, out Vector3 from, out float edge)) continue;
                    tries++;
                    Place(from, Quaternion.LookRotation(-outward).eulerAngles.y);
                    for (int n = 0; n < 6; n++) yield return null;
                    // up onto it: a run, a jump at the edge, another one later
                    bool leapt = false, again = false;
                    for (float s = 0f; s < 2.7f; s += Time.deltaTime)
                    {
                        Push(-outward);
                        float d = Flat(Player.Current.Position - centre).magnitude;
                        if (!leapt && (d < edge + 0.75f || s > 0.9f)) { Jump(); leapt = true; }
                        else if (leapt && !again && s > 1.5f && Player.Current.State == MoveState.Ground) { Jump(); again = true; }
                        yield return null;
                    }
                    GameInput.FakeMove = null;
                    for (float s = 0f; s < 0.9f; s += Time.deltaTime) yield return null;
                    Vector3 at = Player.Current.Position;
                    if (Player.Current.State == MoveState.Swim) continue;
                    bool unseen = CamLab.Hidden(out string how);
                    if (unseen)
                    {
                        blind++;
                        s_Log.AppendLine($"UNSEEN {t.n} ({t.x:F1}, {t.z:F1}) side {k}: at ({at.x:F1}, {at.y:F1}, {at.z:F1}) {how}");
                        yield return Picture($"{folder}/unseen_{t.n}_{k}.jpg");
                    }
                    // and away again, first back the way it came
                    bool free = false;
                    s_Saved = false;
                    for (int turn = 0; turn < 5 && !free; turn++)
                    {
                        Vector3 way = Quaternion.Euler(0f, turn == 0 ? 0f : turn * 90f - 45f, 0f) * outward;
                        for (float s = 0f; s < 1.25f && !free; s += Time.deltaTime)
                        {
                            Push(way);
                            if (s > 0.35f && s < 0.4f) Jump();
                            yield return null;
                            free = Flat(Player.Current.Position - at).magnitude > 1.7f;
                        }
                    }
                    if (s_Saved) { saved++; s_Log.AppendLine($"RESCUED {t.n} ({t.x:F1}, {t.z:F1}) side {k}: from ({at.x:F1}, {at.y:F1}, {at.z:F1})"); }
                    if (free) continue;
                    stuck++;
                    Vector3 p = Player.Current.Position;
                    s_Log.AppendLine($"STUCK {t.n} ({t.x:F1}, {t.z:F1}) side {k}: at ({p.x:F2}, {p.y:F2}, {p.z:F2}), {p.y - Island.Height(p.x, p.z):F2} m up, {Player.Current.State}");
                    yield return Picture($"{folder}/stuck_{t.n}_{k}.jpg");
                }
            }
            s_Log.Insert(0, $"{chosen.Length} things, {tries} tries: {stuck} times stuck, {saved} times rescued, {blind} times not to be seen\n");
        }

        static object Picture(string file) { Shots.Game(file, 640, 400); return null; }

        /// <summary>A free piece of ground two metres before the thing. edge: how far its side is from the middle.</summary>
        static bool Start(Vector3 centre, Vector3 outward, out Vector3 from, out float edge)
        {
            Vector3 far = centre + outward * 12f;
            far.y = Mathf.Max(Island.Height(centre.x, centre.z), Island.Height(far.x, far.z)) + 0.7f;
            edge = 0.4f;
            var hits = Physics.RaycastAll(far, -outward, 11.6f, 1, QueryTriggerInteraction.Ignore);
            foreach (var h in hits.OrderBy(x => x.distance)) // the first side of something that stands here and not of a neighbour
                if ((h.collider.bounds.center - centre).sqrMagnitude < 9f || h.collider.bounds.Contains(new Vector3(centre.x, h.point.y, centre.z))) { edge = 12f - h.distance; break; }
            for (float more = 2f; more > 0.9f; more -= 0.5f)
            {
                from = centre + outward * (edge + more);
                from.y = Physics.Raycast(from + Vector3.up * (Island.Height(from.x, from.z) + 2f), Vector3.down, out var g, 4f, 1, QueryTriggerInteraction.Ignore) ? g.point.y : Island.Height(from.x, from.z);
                if (Island.WaterLevel(from.x, from.z, out _) > from.y + 0.6f) continue;
                if (!Physics.CheckCapsule(from + Vector3.up * 0.65f, from + Vector3.up * 1.2f, 0.24f, 1, QueryTriggerInteraction.Ignore)) return true;
            }
            from = default;
            return false;
        }

        static void Place(Vector3 at, float yaw)
        {
            s_Placed = true;
            Player.Current.Teleport(at + Vector3.up * 0.03f, yaw);
            Cam.Rig?.Snap();
        }

        static void Jump() => s_Jumped = Time.frameCount;
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        static void Push(Vector3 way)
        {
            Vector3 d = Quaternion.Euler(0f, -(Cam.Rig != null ? Cam.Rig.Yaw : 0f), 0f) * way;
            GameInput.FakeMove = new Vector2(d.x, d.z);
        }
    }
}
