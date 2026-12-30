using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Keeps the journey on disk. A save is written next to the old one and then takes its place in one step, so there is
    /// always a whole file, and the one before stays as well in case the disk spoils the newest. Files that cannot be read are put
    /// aside, never thrown away.</summary>
    public static class SaveSystem
    {
        const int Version = 1;
        const string SaveName = "stillwind-save", OptionsName = "stillwind-settings";
        const float Every = 60f;

        [Serializable]
        internal sealed class PhotoLink { public string id, file; }

        /// <summary>Things only the interface remembers about a journey.</summary>
        [Serializable]
        internal sealed class Notes
        {
            public List<PhotoLink> photos = new List<PhotoLink>();
            public List<string> album = new List<string>(); // all pictures of this journey, the newest last, for the frames at home
            public List<string> read = new List<string>(); // journal entries that have been looked at
            public int pictures, page;
            public List<int> trail = new List<int>(); // the way so far on the map: a new line begins here (1 bit), left to right (10), top to bottom (10)
        }

        [Serializable]
        sealed class SaveFile
        {
            public int version;
            public int day = 1;
            public Progress.State progress;
            public Notes notes;
        }

        [Serializable]
        sealed class OptionsFile
        {
            public int version;
            public float master = 0.9f, music = 0.8f, effects = 0.9f, ambience = 0.85f, lookSpeed = 1f;
            public bool invertY, hints = true, largeText, calmCamera, qualityChosen;
            public int quality = 1, language = -1, lightened; // -1: nobody has chosen one yet
            public int mouse; // 1: since a Mac's mouse turns the view as far as any other
        }

        [Serializable] sealed class Head { public int version; }

        internal static Notes Extra { get; private set; } = new Notes();
        /// <summary>No writing without being asked. Tests turn this on so they never touch a real journey.</summary>
        public static bool Quiet;
        /// <summary>Set while a photograph is being taken at another time of day.</summary>
        internal static float? RealHour;

        static readonly object s_Lock = new object();
        static string s_Folder;
        static Task s_Writing;
        static int s_Order;
        static float s_Next, s_Look;
        static Vector3 s_Safe;
        static float s_SafeYaw;
        static bool s_HasSafe;
        static bool s_Locked;            // the journey is there, but the disk would not hand it over
        static volatile bool s_Lost;     // the last page did not get onto the disk

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            Extra = new Notes();
            Quiet = false;
            RealHour = null;
            s_Folder = null;
            s_HasSafe = s_Locked = s_Lost = false;
            s_Next = s_Look = 0f;
        }

        /// <summary>True while the newest page is not on the disk because it is full or will not be written to.</summary>
        internal static bool Trouble => s_Lost;

        /// <summary>Where everything is kept. Tests may point it somewhere else.</summary>
        public static string Folder
        {
            get => s_Folder ??= Application.persistentDataPath;
            set { s_Folder = value; s_Locked = false; }
        }

        static string SavePath => Path.Combine(Folder, SaveName + ".json");
        static string OlderPath => Path.Combine(Folder, SaveName + ".old.json");
        static string OptionsPath => Path.Combine(Folder, OptionsName + ".json");

        /// <summary>True when there is a journey to go on with.</summary>
        public static bool Exists
        {
            get { Flush(); return File.Exists(SavePath) || File.Exists(SavePath + ".tmp") || File.Exists(OlderPath); }
        }

        // ---- the journey
        /// <summary>Reads the last journey into Progress. False when there is none, or none that can be read.</summary>
        public static bool Load()
        {
            Flush();
            s_HasSafe = false;
            SaveFile f = Open(SavePath, out s_Locked);
            if (f == null && !s_Locked && File.Exists(OlderPath))
            {
                f = Open(OlderPath, out _);
                if (f != null) Debug.LogWarning("Stillwind goes on with the journey as it was one page earlier.");
            }
            if (f == null) return false;

            Progress.State s = f.progress;
            s.woken ??= new List<int>();
            s.found ??= new List<string>();
            s.flags ??= new List<string>();
            var once = new HashSet<string>(); // an entry that is gone from the book, or in it twice, would count toward the total
            s.found.RemoveAll(id => id == null || !Journal.TryGet(id, out _) || !once.Add(id));
            for (int i = s.woken.Count - 1; i >= 0; i--) if (s.woken[i] < 0 || s.woken[i] > 5 || s.woken.IndexOf(s.woken[i]) < i) s.woken.RemoveAt(i);
            // the game was closed in the middle of the ending, before its page was written: it sleeps once more, so that the ending can come again
            if (s.whaleAwake && !s.found.Contains("whale")) s.whaleAwake = false;
            s.hour = Mathf.Repeat(s.hour, 24f);
            // a place far outside the map, or no number at all: begin on the pier instead of a quarter of an hour of swimming
            if (!(Mathf.Abs(s.position.x) < 450f && Mathf.Abs(s.position.z) < 450f && Mathf.Abs(s.position.y) < 400f && Mathf.Abs(s.yaw) < 1e6f))
            {
                s.hasPosition = false;
                s.position = Vector3.zero;
                s.yaw = 0f;
            }
            Extra = f.notes ?? new Notes();
            Extra.photos ??= new List<PhotoLink>();
            Extra.album ??= new List<string>();
            Extra.read ??= new List<string>();
            Extra.trail ??= new List<int>();
            Clock.Day = Mathf.Max(f.day, 1);
            Clock.Hour = s.hour;
            Progress.Load(s);
            PhotoAlbum.Forget();
            return true;
        }

        /// <summary>A whole journey from a file, or null. What is no use is put aside; locked says that the file is there and could not be opened.</summary>
        static SaveFile Open(string path, out bool locked)
        {
            string text = Read(path, out string trouble);
            locked = text == null && trouble == null && File.Exists(path);
            SaveFile f = null;
            if (text != null && trouble == null)
            {
                try { f = JsonUtility.FromJson<SaveFile>(text); }
                catch (ArgumentException) { }
                if (f == null || f.progress == null) trouble = "damaged";
            }
            if (trouble == null) return f;
            PutAside(path, trouble);
            return null;
        }

        /// <summary>Before going on with a journey that could not be read at the start: another program may have let go of the file by now.</summary>
        internal static void TryAgain() { if (s_Locked) Load(); }

        static bool Sane(Vector3 p) => p.sqrMagnitude < 1e8f; // false for something that is not a number, too

        /// <summary>Writes the journey as it is now. The file work happens on another thread.</summary>
        public static void Save()
        {
            s_Next = Time.unscaledTime + Every;
            // a journey nobody could read is never written over
            if (s_Locked) { if (!PutAside(SavePath, "unread")) { s_Lost = true; return; } s_Locked = false; }
            Progress.State s = Progress.Now;
            GameMode mode = Game.Mode;
            if (mode != GameMode.Title)
            {
                s.hour = RealHour ?? Clock.Hour;
                Notice(true);
                if (s_HasSafe) { s.position = s_Safe; s.yaw = s_SafeYaw; s.hasPosition = true; }
            }
            var f = new SaveFile { version = Version, day = Clock.Day, progress = s, notes = Extra };
            Write(SavePath, JsonUtility.ToJson(f), OlderPath);
        }

        /// <summary>Puts the last journey away under another name and starts with a clean book.</summary>
        public static void DeleteToBackup()
        {
            Flush();
            if (!PutAside(SavePath, "before")) PutAside(OlderPath, "before");
            else Drop(OlderPath); // the same journey one page earlier
            s_Locked = false;
            Extra = new Notes();
            s_HasSafe = false;
            PhotoAlbum.Forget();
        }

        /// <summary>Saves when something worth keeping has happened.</summary>
        internal static void Autosave() { if (!Quiet && Game.Mode != GameMode.Title) Save(); }

        /// <summary>Counts the time and remembers the last spot with solid ground. Called every frame of play.</summary>
        internal static void Tick(float dt)
        {
            Progress.Now.playSeconds += dt;
            float now = Time.unscaledTime;
            if (now >= s_Look) { s_Look = now + 0.4f; Notice(false); Trace(); }
            if (s_Next <= 0f) s_Next = now + Every;
            if (now < s_Next) return;
            s_Next = now + Every;
            Autosave();
        }

        internal const int NewLine = 1 << 20;
        const int MostSteps = 1200;

        /// <summary>A pencil dot on the map every seven metres or so. When there are too many, the older half of the way is drawn more roughly.</summary>
        static void Trace()
        {
            if (!Player.Exists || !Island.Ready || !Sane(Player.Current.Position)) return;
            Vector2 at = IslandMap.At(Player.Current.Position);
            int x = Mathf.RoundToInt(at.x * 1023f), y = Mathf.RoundToInt(at.y * 1023f), start = 0;
            List<int> t = Extra.trail;
            if (t.Count > 0)
            {
                int last = t[t.Count - 1], dx = (last >> 10 & 1023) - x, dy = (last & 1023) - y, far = dx * dx + dy * dy;
                if (far < 81) return;
                if (far > 3600) start = NewLine; // nobody walks that far in a moment: carried there, or back from the title
            }
            t.Add(start | x << 10 | y);
            if (t.Count <= MostSteps) return;
            for (int i = MostSteps / 4; i > 0; i--)
            {
                int k = i * 2 - 1;
                t[k + 1] |= t[k] & NewLine;
                t.RemoveAt(k);
            }
        }

        /// <summary>Is the player standing somewhere that will still be there next time? Boats and whales will not.</summary>
        static void Notice(bool hurry)
        {
            if (!Player.Exists) return;
            IPlayer p = Player.Current;
            if (p.State != MoveState.Ground || (!hurry && Mathf.Abs(p.Velocity.y) > 1.5f)) return;
            if (SkyWhale.Current != null && SkyWhale.Current.PlayerOnBack) return; // low over a slope its back counts as solid ground
            Vector3 at = p.Position;
            if (!Sane(at)) return;
            float above = Island.Ready ? at.y - Island.Height(at) : 0f;
            if (above > 26f || above < -1.5f || (Island.Ready && WaterSurface.Depth(at) > 0.6f) || Adrift(at)) return;
            s_Safe = at;
            Vector3 f = p.Forward;
            s_SafeYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            s_HasSafe = true;
        }

        /// <summary>A rowboat lies at its mooring again the next time, and whoever stood in it far out would wake up in the sea.</summary>
        static bool Adrift(Vector3 feet) => Physics.Raycast(feet + Vector3.up * 0.4f, Vector3.down, out RaycastHit on, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && on.collider.GetComponentInParent<Rowboat>() != null;

        // ---- the options
        internal static void LoadSettings()
        {
            string text = Read(OptionsPath, out string trouble);
            OptionsFile o = null;
            Settings.Language = Application.systemLanguage == SystemLanguage.Thai ? Lingo.ThaiLanguage : Lingo.English; // until somebody chooses
            if (text != null && trouble == null)
            {
                try { o = JsonUtility.FromJson<OptionsFile>(text); }
                catch (ArgumentException) { }
                if (o == null) trouble = "damaged";
            }
            if (trouble != null) PutAside(OptionsPath, trouble);
            if (o == null || trouble != null) { Settings.Notify(); return; }
            if (o.language >= 0) Settings.Language = Mathf.Min(o.language, Lingo.ThaiLanguage);
            Settings.Master = Mathf.Clamp01(o.master);
            Settings.Music = Mathf.Clamp01(o.music);
            Settings.Effects = Mathf.Clamp01(o.effects);
            Settings.Ambience = Mathf.Clamp01(o.ambience);
            Settings.LookSpeed = Mathf.Clamp(o.lookSpeed, 0.1f, GameInput.OnMac && o.mouse < 1 ? 1f : 3f); // whoever had made it faster only made up for that
            Settings.InvertY = o.invertY;
            Settings.Hints = o.hints;
            Comfort.LargeText = o.largeText;
            Comfort.CalmCamera = o.calmCamera;
            Settings.Lightened = Mathf.Clamp(o.lightened, 0, 2);
            bool older = !text.Contains("\"qualityChosen\""); // those files do not say who chose it, but in those days the game never did
            Settings.QualityChosen = o.qualityChosen || older && o.quality != 1;
            if (!older && !o.qualityChosen && o.quality == 0 && Settings.Lightened == 0) Settings.Lightened = 1; // for two days it did, and did not count it
            // Once it was a hot computer, or another program that was busy. The second time in a row it is this computer, and it begins with the light picture.
            Settings.Quality = Settings.QualityChosen || Settings.Lightened > 1 ? Mathf.Clamp(o.quality, 0, 2) : 1;
            Settings.Notify();
        }

        internal static void SaveSettings()
        {
            if (Quiet) return;
            var o = new OptionsFile
            {
                version = Version, master = Settings.Master, music = Settings.Music, effects = Settings.Effects, ambience = Settings.Ambience,
                lookSpeed = Settings.LookSpeed, invertY = Settings.InvertY, hints = Settings.Hints, quality = Settings.Quality,
                largeText = Comfort.LargeText, calmCamera = Comfort.CalmCamera, language = Settings.Language, qualityChosen = Settings.QualityChosen, lightened = Settings.Lightened, mouse = 1
            };
            Write(OptionsPath, JsonUtility.ToJson(o, true));
        }

        // ---- files
        /// <summary>The text of a file, or null when it is not there. trouble says why it cannot be used.</summary>
        static string Read(string path, out string trouble)
        {
            trouble = null;
            try
            {
                // the game was stopped between writing and swapping: the new file is complete, only its name is not
                if (!File.Exists(path) && File.Exists(path + ".tmp")) File.Move(path + ".tmp", path);
                if (!File.Exists(path)) return null;
                string text = File.ReadAllText(path, Encoding.UTF8);
                Head h = null;
                try { h = JsonUtility.FromJson<Head>(text); }
                catch (ArgumentException) { }
                if (h == null || h.version < 1) trouble = "damaged";
                else if (h.version > Version) trouble = "newer";
                return text;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Stillwind could not read " + Path.GetFileName(path) + ": " + e.Message);
                return null;
            }
        }

        /// <summary>Gives a file another name. False when there was none or it would not move.</summary>
        static bool PutAside(string path, string why)
        {
            try
            {
                if (!File.Exists(path)) return false;
                string stem = path.Substring(0, path.Length - ".json".Length) + "." + why + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string to = stem + ".json";
                for (int i = 2; File.Exists(to); i++) to = stem + "-" + i + ".json";
                File.Move(path, to);
                if (File.Exists(path + ".tmp")) File.Move(path + ".tmp", to + ".tmp");
                if (why != "before") Debug.LogWarning("Stillwind put a " + why + " file aside as " + Path.GetFileName(to) + ".");
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Stillwind could not move " + Path.GetFileName(path) + ": " + e.Message);
                return false;
            }
        }

        static void Drop(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        static void Write(string path, string text, string older = null)
        {
            int mine = ++s_Order;
            Task before = s_Writing;
            s_Writing = Task.Run(() =>
            {
                before?.Wait(); // one after the other, so an old state never lands on a new one
                bool done;
                lock (s_Lock) done = Swap(path, text, mine, older);
                if (older != null) s_Lost = !done;
            });
        }

        /// <summary>Never throws: one bad write must not stop the ones that wait behind it.</summary>
        static bool Swap(string path, string text, int order, string older)
        {
            string fresh = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                using (var f = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    f.Write(bytes, 0, bytes.Length);
                    f.Flush(true);
                }
                if (!File.Exists(path)) { File.Move(fresh, path); return true; }
                try { File.Replace(fresh, path, older); }
                catch (Exception e) when (e is IOException || e is PlatformNotSupportedException)
                {
                    // some disks cannot swap in one step; the finished .tmp file is still found if this is interrupted
                    if (!File.Exists(fresh)) throw;
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(fresh, path);
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Stillwind could not write " + Path.GetFileName(path) + " (" + order + "): " + e.Message);
                if (File.Exists(path)) Drop(fresh); // half a page only takes room; without the old file it may be the one whole copy
                return false;
            }
        }

        /// <summary>Waits until everything is on the disk.</summary>
        internal static void Flush()
        {
            Task w = s_Writing;
            if (w == null) return;
            try { w.Wait(3000); }
            catch (AggregateException e) { Debug.LogException(e); }
            if (w.IsCompleted && s_Writing == w) s_Writing = null;
        }
    }
}
