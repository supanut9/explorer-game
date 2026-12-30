using UnityEngine;

namespace Stillwind
{
    /// <summary>Where to walk to next on the way to each of the six places, and to Wren's door: round the cliffs, over the bridges, along the roads. Dev/WayBaker has worked it out
    /// for every four metres of the island, from what a person can really walk on, so that the red arrow never points at a rock wall. There are two sets, one for
    /// the dry river bed and one for the full river. After the ground, the houses or the props have changed: play,  tools/dev/unity.sh Bot.Ways,  wake the lake
    /// gate, wait until the river is full, and Bot.Ways again.</summary>
    public static class Ways
    {
        /// <summary>The places of the island that the arrow knows: first the six in the order of Landmark.</summary>
        public static readonly string[] Names = { "windmill", "stones", "sluice", "giant_tree", "lighthouse", "summit", "wren_door" };
        public const int Places = 7, Cells = 192;
        public const float Cell = 4f, Half = Cells * Cell * 0.5f;
        public const sbyte Unknown = sbyte.MinValue;
        public const string File = "Stillwind/Ways";
        public const int Set = Places * Cells * Cells * 2; // bytes: first the ways of the dry river, then those of the full one

        static byte[] s_To; // for each place and each cell, how far east and north of its middle the next point lies, in half metres
        static bool s_Looked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Forget() { s_To = null; s_Looked = false; }

        /// <summary>The middle of the four metres that this point lies in.</summary>
        public static Vector3 Middle(Vector3 p) => new Vector3((Mathf.Floor((p.x + Half) / Cell) + 0.5f) * Cell - Half, p.y, (Mathf.Floor((p.z + Half) / Cell) + 0.5f) * Cell - Half);

        /// <summary>place: in the order of Names. False where nothing is known. Then the straight line is the best guess.</summary>
        public static bool Next(int place, Vector3 from, out Vector3 to)
        {
            to = default;
            if (!s_Looked)
            {
                s_Looked = true;
                var file = Resources.Load<TextAsset>(File);
                s_To = file != null && file.bytes.Length == Set * 2 ? file.bytes : null;
            }
            int i = Mathf.FloorToInt((from.x + Half) / Cell), j = Mathf.FloorToInt((from.z + Half) / Cell);
            if (s_To == null || place < 0 || place >= Places || i < 0 || j < 0 || i >= Cells || j >= Cells) return false;
            int k = ((place * Cells + j) * Cells + i) * 2 + (Island.RiverFill < 0.5f ? 0 : Set);
            sbyte x = (sbyte)s_To[k], z = (sbyte)s_To[k + 1];
            if (x == Unknown && z == Unknown) return false;
            to = new Vector3((i + 0.5f) * Cell - Half + x * 0.5f, 0f, (j + 0.5f) * Cell - Half + z * 0.5f);
            return true;
        }

        /// <summary>How many metres of way are left from here, round everything that stands in between. Infinity where the arrows lead nowhere.</summary>
        public static float Left(int place, Vector3 from, Vector3 goal)
        {
            float sum = 0f;
            for (int n = 0; n < 150; n++) // from the village to the summit it is almost a hundred
            {
                if (!Next(place, from, out Vector3 to)) return sum + LandmarkMath.FlatDistance(from, goal);
                float step = LandmarkMath.FlatDistance(from, to), last = LandmarkMath.FlatDistance(to, goal);
                if (last < 1f) return sum + step;
                if (step < 0.5f) return float.PositiveInfinity;
                sum += step;
                from = to;
            }
            return float.PositiveInfinity;
        }
    }
}
