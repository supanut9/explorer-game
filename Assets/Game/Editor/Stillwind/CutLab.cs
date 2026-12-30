using System.IO;
using UnityEngine;

namespace Stillwind.EditorTools
{
    /// <summary>What the very first frames after a cut look like. The lens stands far away for a while, jumps, and every frame after the jump is kept.</summary>
    public static class CutLab
    {
        /// <summary>Places as "x,y,z". Pictures 0.jpg (the first frame after the jump), 1.jpg …</summary>
        public static string Jump(string folder, string from, string fromLook, string to, string toLook, int frames = 6, int before = 40, int trick = 0)
        {
            Directory.CreateDirectory(folder);
            var w = new GameObject("cut watch").AddComponent<CutWatch>();
            w.Begin(folder, V(from), V(fromLook), V(to), V(toLook), frames, before, trick);
            return "jumping";
        }

        public static string State() => CutWatch.Said;

        static Vector3 V(string s)
        {
            string[] p = s.Split(',');
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return new Vector3(float.Parse(p[0], c), float.Parse(p[1], c), float.Parse(p[2], c));
        }
    }

    [DefaultExecutionOrder(20000)]
    sealed class CutWatch : MonoBehaviour
    {
        internal static string Said = "nothing yet";
        string folder;
        Vector3 from, fromLook, to, toLook;
        int frames, wait, shot = -1, trick;
        float usual;
        RenderTexture paper;
        Texture2D copy;

        internal void Begin(string folder, Vector3 from, Vector3 fromLook, Vector3 to, Vector3 toLook, int frames, int wait, int trick)
        {
            this.folder = folder; this.from = from; this.fromLook = fromLook; this.to = to; this.toLook = toLook; this.frames = frames; this.wait = wait; this.trick = trick;
            paper = ScreenLike.Make(960, 600);
            copy = new Texture2D(960, 600, TextureFormat.RGB24, false);
            Said = "busy";
        }

        void LateUpdate()
        {
            Camera c = Camera.main;
            if (shot > 0) // what was drawn in the frame before
            {
                ScreenLike.Read(paper, copy);
                File.WriteAllBytes($"{folder}/{shot - 1}.jpg", copy.EncodeToJPG(90));
                if (shot >= frames) { c.targetTexture = null; Said = "done"; Destroy(gameObject); return; }
            }
            c.targetTexture = paper;
            bool far = wait-- > 0;
            // tricks to find out what the engine does: 1 soft changes off at the jump, 2 every mesh in full, 4 no groups at all
            if (!far && shot < 0)
            {
                if ((trick & 1) != 0) foreach (var g in FindObjectsByType<LODGroup>()) g.animateCrossFading = false;
                if ((trick & 2) != 0) { usual = QualitySettings.meshLodThreshold; QualitySettings.meshLodThreshold = 0f; }
                if ((trick & 4) != 0) foreach (var g in FindObjectsByType<LODGroup>()) g.enabled = false;
                if ((trick & 8) != 0) foreach (var r in FindObjectsByType<MeshRenderer>()) r.forceMeshLod = 0;
            }
            else if (shot == 1)
            {
                if ((trick & 2) != 0) QualitySettings.meshLodThreshold = usual;
                if ((trick & 4) != 0) foreach (var g in FindObjectsByType<LODGroup>()) g.enabled = true;
                if ((trick & 8) != 0) foreach (var r in FindObjectsByType<MeshRenderer>()) r.forceMeshLod = -1;
            }
            c.transform.SetPositionAndRotation(far ? from : to, Quaternion.LookRotation(far ? fromLook - from : toLook - to));
            if (!far) shot = Mathf.Max(shot, 0) + 1;
        }
    }
}
