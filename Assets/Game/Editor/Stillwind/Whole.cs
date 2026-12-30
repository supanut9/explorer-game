using System;
using System.IO;
using System.Linq;

namespace Stillwind.EditorTools
{
    /// <summary>A full disk does not stop Unity. It goes on and leaves files of the right length with nothing in them, and says that all went well. Once that took
    /// the grass off the whole island. So what has just been saved is read again.</summary>
    public static class Whole
    {
        static readonly string[] s_Text = { ".asset", ".unity", ".mat", ".meta", ".cs", ".shader", ".hlsl", ".compute", ".uss", ".json", ".txt", ".asmdef" };

        /// <summary>The files in which something is missing, in this folder or this one file.</summary>
        public static string[] Broken(string where) =>
            (File.Exists(where) ? new[] { where } : Directory.GetFiles(where, "*", SearchOption.AllDirectories)).Where(Hole).ToArray();

        public static void Check(params string[] places)
        {
            string[] broken = places.SelectMany(Broken).ToArray();
            if (broken.Length > 0) throw new IOException("There are holes in these files. Is the disk full? " + string.Join(", ", broken));
        }

        static bool Hole(string path)
        {
            string kind = Path.GetExtension(path).ToLowerInvariant();
            if (!s_Text.Contains(kind)) return false;
            byte[] b = File.ReadAllBytes(path);
            if (kind == ".asset" && (b.Length < 5 || b[0] != '%' || b[1] != 'Y')) return b.Length == 0; // a few are not written as text
            return b.Length == 0 || Array.IndexOf(b, (byte)0) >= 0;
        }
    }
}
