using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>Writes down how people and animals hold themselves in the running game, for the model scripts in Blender. In Blender one can then see what a coat or a
    /// flank does in exactly that pose: a point p of the model (in Unity's axes) goes to the sum of weight * matrix * p over its bones.</summary>
    public static class PoseLab
    {
        /// <summary>One json file: who, and for each bone the twelve numbers of its matrix, row by row, from the model at rest to the model in its pose.</summary>
        public static string Save(string file, string who = "")
        {
            var said = new List<string>();
            var text = new StringBuilder("{");
            foreach (var g in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.bones.Length > 5 && r.sharedMesh != null).GroupBy(Root).OrderBy(g => g.Key.name, System.StringComparer.Ordinal))
            {
                if (who.Length > 0 && !g.Key.name.Contains(who) || g.Key.name.Contains("fish") && !g.Key.name.Contains("fisher")) continue;
                string name = g.Key.name;
                for (int k = 2; said.Contains(name); k++) name = $"{g.Key.name} {k}";
                var bones = new Dictionary<string, Matrix4x4>();
                foreach (var r in g)
                    for (int i = 0; i < r.bones.Length; i++)
                        if (r.bones[i] != null) bones[r.bones[i].name] = g.Key.worldToLocalMatrix * r.bones[i].localToWorldMatrix * r.sharedMesh.bindposes[i];
                text.Append(said.Count > 0 ? ",\n" : "\n").Append($"\"{name}\": {{").Append(string.Join(", ", bones.Select(b => $"\"{b.Key}\": [{string.Join(",", Enumerable.Range(0, 12).Select(i => b.Value[i / 4, i % 4].ToString("0.#####", CultureInfo.InvariantCulture)))}]"))).Append("}");
                said.Add(name);
            }
            File.WriteAllText(file, text.Append("\n}\n").ToString());
            return said.Count + " in their poses: " + string.Join(", ", said);
        }

        /// <summary>Where somebody or the nearest animal of a kind stands right now and which way the body looks: "x y z yaw degrees, what they do".</summary>
        public static string Where(string who)
        {
            var v = Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).FirstOrDefault(v => v.name.Contains(who));
            Transform at = v != null ? v.transform : null;
            string does = v != null ? v.Prompt : "";
            if (at == null && WildlifeSystem.Current != null && Player.Exists)
            {
                var a = WildlifeSystem.Current.Animals.Where(a => a.Present && a.Kind.Contains(who, System.StringComparison.OrdinalIgnoreCase))
                    .OrderBy(a => (a.Position - Player.Current.Position).sqrMagnitude).FirstOrDefault();
                if (a != null) (at, does) = (a.Root, a.Kind);
            }
            if (at == null) return "nobody";
            Vector3 p = at.position;
            return string.Format(CultureInfo.InvariantCulture, "{0:F2} {1:F2} {2:F2} yaw {3:F1}, {4}", p.x, p.y, p.z, at.eulerAngles.y, does);
        }

        /// <summary>How far hair and hat of each villager reach out from the middle of the head, at the height of the eyes and above: metres in steps of 6 cm upwards.</summary>
        public static string Heads()
        {
            var text = new StringBuilder();
            foreach (var v in Object.FindObjectsByType<Villager>(FindObjectsInactive.Include).OrderBy(v => v.name, System.StringComparer.Ordinal))
            {
                var wide = new float[9];
                foreach (var r in v.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    int k = System.Array.FindIndex(r.bones, b => b != null && b.name == "head");
                    if (k < 0) continue;
                    var mesh = new Mesh();
                    r.BakeMesh(mesh, true);
                    Vector3 middle = r.bones[k].position;
                    foreach (var p in mesh.vertices)
                    {
                        Vector3 d = r.transform.TransformPoint(p) - middle;
                        int i = Mathf.FloorToInt(d.y / 0.06f);
                        if (i >= 0 && i < wide.Length) wide[i] = Mathf.Max(wide[i], new Vector2(d.x, d.z).magnitude);
                    }
                    Object.DestroyImmediate(mesh);
                }
                text.Append($"{v.name}: {string.Join(" ", wide.Select(w => w.ToString("F2", CultureInfo.InvariantCulture)))}; ");
            }
            return text.ToString();
        }

        // The model itself: the nearest object that holds the skin as well as its bones.
        static Transform Root(SkinnedMeshRenderer r)
        {
            Transform t = r.transform.parent;
            while (t.parent != null && !(r.bones[0].IsChildOf(t) && r.bones[r.bones.Length - 1].IsChildOf(t))) t = t.parent;
            return t;
        }
    }
}
