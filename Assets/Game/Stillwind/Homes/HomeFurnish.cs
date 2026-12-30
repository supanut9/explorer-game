using UnityEngine;

namespace Stillwind
{
    // What stands in which room, who lives there, and what one thinks on coming in for the first time.
    public sealed partial class Home
    {
        static readonly int[] s_Called = new int[7]; // the day on which the player was in somebody's room while they were out

        RockingChair rocker;
        Transform chair;

        /// <summary>Who lives here. Nobody lives in the last house but one, and Ines only paints in hers.</summary>
        internal static bool Owner(string id, out Neighbour who)
        {
            who = id switch { "home_pip" => Neighbour.Pip, "home_bram" => Neighbour.Bram, "home_juno" => Neighbour.Juno, "home_ines" => Neighbour.Ines, _ => Neighbour.Wren };
            return id != "home_yours";
        }

        /// <summary>Somebody has been in this villager's room today, and it was the player.</summary>
        internal static bool CalledOn(Neighbour who) => s_Called[(int)who] == Clock.Day;

        T PutOn<T>(string piece, string called = null) where T : Interactable
        {
            var p = Piece(piece, true);
            return p.Exists ? Put<T>(p.T.position, Inward(p.T.position), called ?? piece) : null;
        }

        // From the nearest wall into the room, along the axes of the house.
        Quaternion Inward(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world) - Floor;
            if (round) return transform.rotation * Quaternion.LookRotation(Flat(-p).sqrMagnitude > 0.001f ? Flat(-p) : Vector3.forward);
            float x = Half.x - Mathf.Abs(p.x), z = Half.z - Mathf.Abs(p.z);
            return transform.rotation * Quaternion.LookRotation(x < z ? new Vector3(-Mathf.Sign(p.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(p.z)));
        }

        void Furnish()
        {
            switch (Id)
            {
                case "home_wren":
                    rocker = RockingChair.Make(this);
                    if (rocker != null) chair = rocker.Lap;
                    Put<TallClock>("clock");
                    var hearth = Put<Hearth>("hearth");
                    if (hearth != null) hearth.Cup = TeaCup.Make(this);
                    Put<WhaleBook>("books");
                    PutOn<WoolBall>("wool");
                    Put<GiantScarf>("scarf");
                    break;
                case "home_pip":
                    PutOn<PaperMobile>("mobile");
                    PutOn<MarbleRun>("marble", "Marble run");
                    if (Measure(Piece("bed_mattress", true).T, transform, out Bounds bed)) Put<HopBed>(transform.TransformPoint(new Vector3(bed.center.x, bed.max.y, bed.center.z)), transform.rotation, "Bed");
                    Put<SpinningTop>("top");
                    Put<TagSlate>("slate");
                    break;
                case "home_bram":
                    var oven = Put<BreadOven>("oven");
                    var dough = Put<DoughLump>("dough");
                    if (dough != null) dough.Oven = oven;
                    PutOn<Ladles>("ladle_3", "Ladles");
                    PutOn<FlourSack>("flour_sack");
                    break;
                case "home_yours":
                    Put<OwnBed>("bed_lie", "Bed");
                    Put<IslandRelief>("relief");
                    foreach (string which in Keepsake.Kinds)
                    {
                        var k = Put<Keepsake>("keep_" + which);
                        if (k != null) k.Which = which;
                    }
                    for (int i = 1; i <= 6; i++)
                    {
                        var f = Put<PhotoFrame>("frame_" + i);
                        if (f != null) f.Number = i;
                    }
                    Put<Barometer>("barometer");
                    break;
                case "home_juno":
                    Put<Gramophone>("gramophone");
                    Put<Instrument>("piano");
                    Put<Metronome>("metronome");
                    Put<WallLute>("lute");
                    break;
                case "home_ines":
                    PutOn<Suncatcher>("suncatcher");
                    Put<CanvasStack>("canvases");
                    Put<PaintPuddles>(transform.TransformPoint(Floor), transform.rotation, "Puddles");
                    Put<BareCorner>("easel");
                    break;
            }
            if (chair != null || !Spot("rest", out Vector3 at, out Quaternion facing)) return;
            chair = new GameObject("Chair").transform;
            chair.SetParent(Things, false);
            chair.SetPositionAndRotation(at, facing);
        }

        // The first time in a journey, and only when nobody is there to say something themselves.
        void Welcome()
        {
            bool lived = Owner(Id, out Neighbour who);
            if (lived && !Attended) s_Called[(int)who] = Clock.Day;
            if (Id == "home_yours") Progress.Discover("home");
            string flag = "in_" + Id;
            if (Progress.Has(flag)) return;
            Progress.Set(flag);
            if (Attended) return;
            Hud.Screen?.Caption(Id switch
            {
                "home_wren" => "It smells of wood smoke, wool and a very long story.",
                "home_pip" => "Careful where you step. Everything in here is a race track.",
                "home_bram" => "Warm bread. The whole room is an oven with a bed in it.",
                "home_juno" => "Even the silence is in tune in here.",
                "home_ines" => "Turpentine, rain and nine different blues.",
                _ => "Nobody lives here. Somebody has put a flower in the window anyway.",
            }, 5f);
        }

        /// <summary>Whoever lives here is sitting in the room.</summary>
        internal bool Attended => Owner(Id, out Neighbour who) && VillagerSystem.Of(who) is Villager v && v.Receives == this;

        // In the evening somebody is at home.
        void Stay(bool on)
        {
            if (!Owner(Id, out Neighbour who)) return;
            var v = VillagerSystem.Of(who);
            if (v == null) return;
            if (on && chair != null) v.Receive(this, chair); else v.Farewell();
            if (rocker != null) rocker.Taken = v.Receives == this;
        }

        /// <summary>The clock was set, and everybody was put where the day wants them: whoever is at home now takes their chair again.</summary>
        internal static void Settled()
        {
            foreach (var h in s_All)
            {
                if (!h.Shown) continue;
                h.Stay(true);
                if (h == Now && h.Attended && Owner(h.Id, out Neighbour who)) s_Called[(int)who] = 0; // they were not out at all
            }
        }

        // Another journey: everything back to its place.
        void Restore()
        {
            Uncalled(); // also when no room is open just now
            if (Things == null) return;
            foreach (var t in Things.GetComponentsInChildren<Thing>(true)) t.StartOver();
        }

        static void Uncalled() { for (int i = 0; i < s_Called.Length; i++) s_Called[i] = 0; }
    }
}
