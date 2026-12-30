using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Stillwind
{
    /// <summary>The player's own photographs: whole ones as PNG in the Photos folder, small prints for the journal beside it.
    /// All the slow work is done on other threads; a print is simply there a moment later.</summary>
    static class PhotoAlbum
    {
        const int PrintWidth = 480, PrintHeight = 360;

        sealed class Entry
        {
            public Texture2D Image;
            public Task<byte[]> Reading;    // a jpg from an earlier visit
            public Task<Color32[]> Making;  // a photograph that was just taken
            public volatile bool Lost;      // the disk would not take it
        }

        static readonly Dictionary<string, Entry> s_Prints = new Dictionary<string, Entry>(); // by file name
        static readonly HashSet<string> s_Given = new HashSet<string>(); // every name of this session, also of pictures that are still on their way to the disk
        static Task s_Writing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clean() { s_Prints.Clear(); s_Given.Clear(); s_Writing = null; }

        public static string Folder => Path.Combine(SaveSystem.Folder, "Photos");
        public static bool Any
        {
            get
            {
                try { return Directory.Exists(Folder) && Directory.GetFiles(Folder, "*.png").Length > 0; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
            }
        }

        /// <summary>Shows the folder. It lies where neither Finder nor the Explorer of Windows shows it by itself, so nobody would find the pictures alone.</summary>
        public static void Open()
        {
            try { Directory.CreateDirectory(Folder); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return; }
            string path = Path.GetFullPath(Folder);
            bool windows = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
            Application.OpenURL(windows ? path : new Uri(path).AbsoluteUri); // Windows takes the path itself, also with Thai letters in it
        }

        static string PrintFolder => Path.Combine(SaveSystem.Folder, "Prints");
        /// <summary>Photographs taken on this journey.</summary>
        public static int Count => SaveSystem.Extra.pictures;

        /// <summary>Another journey has other pictures.</summary>
        public static void Forget()
        {
            foreach (Entry e in s_Prints.Values) if (e.Image != null) UnityEngine.Object.Destroy(e.Image);
            s_Prints.Clear();
        }

        static string FileOf(string id)
        {
            List<SaveSystem.PhotoLink> all = SaveSystem.Extra.photos;
            for (int i = 0; i < all.Count; i++) if (all[i].id == id) return all[i].file;
            return null;
        }

        /// <summary>Is there a photograph for this journal page?</summary>
        public static bool Has(string id) => FileOf(id) != null;

        /// <summary>The small print for a journal page. Null while it is being fetched or when there is none, so ask again.</summary>
        public static Texture2D Get(string id)
        {
            string file = FileOf(id);
            return file == null ? null : Print(file);
        }

        /// <summary>True when a photograph could not be written to the disk.</summary>
        public static bool Lost(string file) => s_Prints.TryGetValue(file, out Entry e) && e.Lost;

        /// <summary>Nobody looks at this print any more. Unless it is on a page of the journal, its memory (almost a megabyte) is given back.</summary>
        public static void LetGo(string file)
        {
            if (file == null || !s_Prints.TryGetValue(file, out Entry e) || e.Making != null || e.Reading != null) return;
            foreach (SaveSystem.PhotoLink l in SaveSystem.Extra.photos) if (l.file == file) return;
            if (PhotoFrame.Shows(file)) return;
            if (e.Image != null) UnityEngine.Object.Destroy(e.Image);
            s_Prints.Remove(file);
        }

        /// <summary>The file has been asked for and is not there: somebody has tidied up the folder.</summary>
        public static bool Gone(string file) => s_Prints.TryGetValue(file, out Entry e) && e.Reading == null && e.Making == null && e.Image == null;

        static int s_Unpacked = -1, s_Waiting;

        /// <summary>Three large pictures wait for the disk. Each of them takes up to 33 MB until it is written, so the shutter waits too.</summary>
        public static bool Crowded => Volatile.Read(ref s_Waiting) > 2;

        /// <summary>The small print of a photograph, or null as long as it is not ready.</summary>
        public static Texture2D Print(string file)
        {
            if (!s_Prints.TryGetValue(file, out Entry e))
            {
                string path = Path.Combine(PrintFolder, file + ".jpg");
                s_Prints[file] = e = new Entry { Reading = Task.Run(() => File.Exists(path) ? File.ReadAllBytes(path) : null) };
            }
            if (e.Reading != null && e.Reading.IsCompleted && s_Unpacked != Time.frameCount) // one in each picture, a full page of them would make it late
            {
                s_Unpacked = Time.frameCount;
                byte[] jpg = e.Reading.Status == TaskStatus.RanToCompletion ? e.Reading.Result : null;
                e.Reading = null;
                if (jpg != null)
                {
                    Texture2D t = Blank(2, 2);
                    if (t.LoadImage(jpg, true)) e.Image = t; else UnityEngine.Object.Destroy(t);
                }
            }
            if (e.Making != null && e.Making.IsCompleted)
            {
                Color32[] px = e.Making.Status == TaskStatus.RanToCompletion ? e.Making.Result : null;
                e.Making = null;
                if (px != null)
                {
                    if (e.Image == null) e.Image = Blank(PrintWidth, PrintHeight);
                    e.Image.SetPixels32(px); // whoever looks at the coarse one already sees it become sharp
                    e.Image.Apply(true, true);
                }
            }
            return e.Image;
        }

        static Texture2D Blank(int width, int height) =>
            new Texture2D(width, height, TextureFormat.RGBA32, true) { name = "Stillwind Print", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };

        /// <summary>Keeps a picture of the screen, rows from the bottom up. Returns its name for Print; path is where the file will be.</summary>
        public static string Keep(Color32[] pixels, int width, int height, string subject, out string path)
        {
            string name = "Stillwind " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture), file = name;
            for (int i = 2; !s_Given.Add(file) || File.Exists(Path.Combine(Folder, file + ".png")); i++) file = name + " " + i;
            path = Path.Combine(Folder, file + ".png");

            Task<Color32[]> making = Task.Run(() => Shrink(pixels, width, height));
            var entry = new Entry { Making = making, Image = Glance(pixels, width, height) };
            s_Prints[file] = entry;
            string to = path, folder = Folder, prints = PrintFolder, printTo = Path.Combine(PrintFolder, file + ".jpg");
            Interlocked.Increment(ref s_Waiting);
            void Store()
            {
                try { entry.Lost = !Write(making, pixels, width, height, folder, to, prints, printTo); }
                finally { Interlocked.Decrement(ref s_Waiting); }
            }
            s_Writing = s_Writing == null ? Task.Run(Store) : s_Writing.ContinueWith(_ => Store(), TaskScheduler.Default); // one after the other

            SaveSystem.Notes notes = SaveSystem.Extra;
            notes.pictures++;
            notes.album.Add(file);
            if (notes.album.Count > 60) notes.album.RemoveAt(Mathf.Max(0, notes.album.FindIndex(f => !PhotoFrame.Chosen(f)))); // what hangs on a wall by choice stays
            if (subject != null)
            {
                string old = FileOf(subject);
                notes.photos.RemoveAll(l => l.id == subject); // the newest picture goes on the page, the old file stays
                notes.photos.Add(new SaveSystem.PhotoLink { id = subject, file = file });
                LetGo(old);
            }
            return file;
        }

        static readonly Color32[] s_Glance = new Color32[PrintWidth * PrintHeight];

        /// <summary>The same print made in a hurry, from one pixel in many: it takes a millisecond, so whoever has pressed the shutter sees their picture at once.</summary>
        static Texture2D Glance(Color32[] from, int width, int height)
        {
            Middle(width, height, out int left, out int low, out int w, out int h);
            for (int y = 0; y < PrintHeight; y++)
            {
                int row = Math.Min(low + (2 * y + 1) * h / (2 * PrintHeight), height - 1) * width;
                for (int x = 0; x < PrintWidth; x++)
                {
                    Color32 c = from[row + Math.Min(left + (2 * x + 1) * w / (2 * PrintWidth), width - 1)];
                    c.a = 255;
                    s_Glance[y * PrintWidth + x] = c;
                }
            }
            Texture2D t = Blank(PrintWidth, PrintHeight);
            t.SetPixels32(s_Glance);
            t.Apply(true, false); // the good one is written over it
            return t;
        }

        /// <summary>The part of a wide picture that has room on a print.</summary>
        static void Middle(int width, int height, out int left, out int low, out int w, out int h)
        {
            float want = (float)PrintWidth / PrintHeight, have = (float)width / height;
            w = have > want ? (int)(height * want) : width;
            h = have > want ? height : (int)(width / want);
            left = (width - w) / 2;
            low = (height - h) / 2;
        }

        /// <summary>Waits for photographs that are still being written. Called when the game closes.</summary>
        public static void Flush()
        {
            Task w = s_Writing;
            if (w == null) return;
            try { w.Wait(8000); }
            catch (AggregateException e) { Debug.LogException(e); }
        }

        // ---- worker thread from here on
        // Never throws: the next photograph waits for this one.
        static bool Write(Task<Color32[]> making, Color32[] large, int width, int height, string folder, string to, string prints, string printTo)
        {
            try
            {
                Directory.CreateDirectory(prints);
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(printTo, ImageConversion.EncodeArrayToJPG(making.Result, GraphicsFormat.R8G8B8A8_SRGB, PrintWidth, PrintHeight, 0, 88));
                for (int i = 0; i < large.Length; i++) large[i].a = 255; // whatever the shaders left there
                File.WriteAllBytes(to + ".tmp", ImageConversion.EncodeArrayToPNG(large, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height));
                File.Move(to + ".tmp", to);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Stillwind could not keep a photograph: " + e.Message);
                try { if (File.Exists(to + ".tmp")) File.Delete(to + ".tmp"); } // half a picture only takes room
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { }
                return false;
            }
        }

        /// <summary>The middle of a picture at the size of a print. Every pixel of the photograph counts, so nothing sparkles.</summary>
        static Color32[] Shrink(Color32[] from, int width, int height)
        {
            Middle(width, height, out int left, out int low, out int w, out int h);
            var px = new Color32[PrintWidth * PrintHeight];
            for (int y = 0; y < PrintHeight; y++)
            {
                int y0 = low + y * h / PrintHeight, y1 = Math.Max(low + (y + 1) * h / PrintHeight, y0 + 1);
                for (int x = 0; x < PrintWidth; x++)
                {
                    int x0 = left + x * w / PrintWidth, x1 = Math.Max(left + (x + 1) * w / PrintWidth, x0 + 1);
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int j = y0; j < y1 && j < height; j++)
                        for (int i = x0; i < x1 && i < width; i++)
                        {
                            Color32 c = from[j * width + i];
                            r += c.r; g += c.g; b += c.b; n++;
                        }
                    if (n == 0) n = 1;
                    px[y * PrintWidth + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                }
            }
            return px;
        }

        /// <summary>A path the way people write it, with ~ for the home folder.</summary>
        public static string Short(string path)
        {
            // Windows names the same folder with both kinds of slashes, depending on who is asked
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/').TrimEnd('/');
            path = path.Replace('\\', '/');
            if (home.Length > 0 && path.StartsWith(home + "/", StringComparison.OrdinalIgnoreCase)) path = "~" + path.Substring(home.Length);
            string[] parts = path.Split('/');
            return path.Length < 40 || parts.Length < 4 ? path : parts[0] + "/…/" + parts[parts.Length - 2] + "/" + parts[parts.Length - 1]; // it has to fit under a picture
        }
    }
}
