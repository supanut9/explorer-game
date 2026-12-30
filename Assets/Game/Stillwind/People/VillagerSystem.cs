using UnityEngine;

namespace Stillwind
{
    public sealed class VillagerSystem : MonoBehaviour
    {
        readonly Villager[] people = new Villager[7];
        static Villager[] s_Around;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Around = null; s_Speaker = null; s_Pressed = 0f; }

        /// <summary>True when one of the villagers is at this spot, so nobody else can sit there.</summary>
        internal static bool Taken(Vector3 at, float radius = 0.55f) => Taken(at, radius, null);

        internal static bool Taken(Vector3 at, float radius, Transform except)
        {
            if (s_Around == null) return false;
            foreach (var v in s_Around)
            {
                if (v == null || v.Gone || v.transform == except) continue;
                Vector3 d = v.transform.position - at;
                if (d.x * d.x + d.z * d.z < radius * radius && Mathf.Abs(d.y) < 1.2f) return true;
            }
            return false;
        }

        /// <summary>Somebody with news stands here and waits to be asked.</summary>
        internal static bool Waiting(Vector3 at, float radius = 3f)
        {
            if (s_Around == null) return false;
            foreach (var v in s_Around) if (v != null && !v.Gone && v.Eager && (v.Position - at).sqrMagnitude < radius * radius) return true;
            return false;
        }

        /// <summary>How much one of them would stand in the way of a lens that looks at this from there: 0 not at all, 1 fully.</summary>
        internal static float Hiding(Vector3 eye, Vector3 at, bool speakerToo = true)
        {
            float most = 0f;
            if (s_Around == null) return most;
            foreach (var v in s_Around)
            {
                if (v == null || v.Gone || !speakerToo && s_Speaker != null && s_Speaker.Who == v) continue;
                Vector3 feet = v.Position, d = eye - feet;
                if (d.sqrMagnitude > 64f) continue;
                d.y -= Mathf.Clamp(d.y, 0.35f, 1.35f);
                most = Mathf.Max(most, Mathf.Max(RigMath.Smooth(1.2f, 0.7f, d.magnitude), RigMath.Smooth(0.5f, 0.25f, RigMath.Beside(eye, at, feet, 1.45f))));
            }
            return most;
        }

        /// <summary>Another villager right in front of somebody who walks. They have no colliders, so they have to look out themselves.</summary>
        internal static bool InTheWay(Vector3 from, Vector3 dir, Transform self, out Vector3 at)
        {
            at = default;
            if (s_Around == null) return false;
            foreach (var v in s_Around)
            {
                if (v == null || v.Inside || v.transform == self || !Walker.Ahead(v.Position - from, dir, 1.5f, 0.2f)) continue;
                at = v.Position;
                return true;
            }
            return false;
        }

        static float s_Pressed, s_Side = 1f;

        /// <summary>People have no colliders. Whoever runs into one is led around them, and gets through after all when there is no other way.</summary>
        internal static Vector3 Around(Vector3 feet, Vector3 velocity, float dt)
        {
            bool touched = false;
            if (s_Around != null && velocity.sqrMagnitude > 0.01f)
                foreach (var v in s_Around)
                {
                    if (v == null || v.Gone || v.Chases) continue;
                    Vector3 off = feet - v.transform.position;
                    if (Mathf.Abs(off.y) > 1.2f) continue;
                    off.y = 0f;
                    float far = off.magnitude, into = far > 0.05f ? -Vector3.Dot(velocity, off) / far : 0f;
                    if (far > Arm || into <= 0f) continue;
                    touched = true;
                    if (s_Pressed > 0.8f) continue;
                    off /= far;
                    var side = new Vector3(off.z, 0f, -off.x);
                    float along = Vector3.Dot(velocity, side);
                    if (Mathf.Abs(along) > 0.3f) s_Side = Mathf.Sign(along);
                    into *= Mathf.InverseLerp(Arm, Arm - 0.14f, far);
                    velocity += off * into + side * (s_Side * into * 0.7f);
                }
            s_Pressed = touched ? s_Pressed + dt : Mathf.Max(s_Pressed - dt * 2f, 0f);
            return velocity;
        }
        internal const float Arm = 0.54f; // two half shoulders

        /// <summary>Whoever has got through and stops half way does not stay inside somebody else's coat.</summary>
        static void Apart(IPlayer player)
        {
            if (s_Around == null || player == null || !Game.Playing || player.State != MoveState.Ground || player.MoveInput.sqrMagnitude > 0.01f) return;
            foreach (var v in s_Around)
            {
                if (v == null || v.Gone || v.Chases || v.Walk.Seated) continue;
                Vector3 off = player.Position - v.transform.position;
                if (Mathf.Abs(off.y) > 1.2f || off.x * off.x + off.z * off.z > 0.25f) continue;
                player.KeepAway(v.transform.position, Arm);
                return;
            }
        }

        readonly float[] elapsed = new float[7];
        readonly Plane[] planes = new Plane[6];
        VillageGrid[] grids;
        VillagerSpeech speaker;
        readonly float[] passed = new float[49]; // when a pair greeted last, for each pair
        readonly int[] heard = new int[49];
        int baking, cursor, hourSlot = -1, pettedDay = -1;
        float lastHour = -1f, meeting, swam = -1000f, snowed = -1000f, played = -1000f;
        bool hasView, settle;
        string answer;
        Villager answers;
        float answerAt;
        Vector3 eye;

        void OnEnable()
        {
            s_Around = people;
            Progress.LandmarkWoken += Wake;
            Progress.WhaleWoken += Sky;
            Progress.Reset += ResetPeople;
            Instrument.Played += Note;
            ResetPeople();
        }

        void OnDisable()
        {
            Progress.LandmarkWoken -= Wake;
            Progress.WhaleWoken -= Sky;
            Progress.Reset -= ResetPeople;
            Instrument.Played -= Note;
            speaker?.Close();
            for (int i = 0; i < people.Length; i++)
            {
                if (people[i] == null) continue;
                people[i].Release();
                people[i].gameObject.SetActive(false);
                Destroy(people[i].gameObject);
                people[i] = null;
                elapsed[i] = 0f;
            }
            grids = null;
            baking = 0;
        }

        internal static GameObject Spawn(string model, Vector3 position, Transform parent)
        {
            if (Bank.Asset != null)
                foreach (var prefab in Bank.Asset.models)
                    if (prefab != null && prefab.name == model)
                        return Bank.Spawn(model, position, Quaternion.identity, parent);
            return null;
        }

        void Populate()
        {
            grids = new[] {
                new VillageGrid(-8, 71, 29, 28), new VillageGrid(235, -230, 28, 29),
                new VillageGrid(-104, -271, 146, 122)
            };
            for (int i = 0; i < people.Length; i++)
            {
                var who = (Neighbour)i;
                var book = VillagerBook.For(who);
                var model = Spawn(book.Model, Vector3.zero, transform);
                if (model == null) continue;
                var grid = grids[who == Neighbour.Ines ? 0 : who == Neighbour.Sol ? 1 : 2];
                grid.InUse = true;
                var person = model.AddComponent<Villager>();
                person.Init(this, who, grid);
                model.AddComponent<PersonFade>().Be(who == Neighbour.Pip ? 1.0f : 1.35f);
                people[i] = person;
            }
        }

        static VillagerSpeech s_Speaker;
        /// <summary>Somebody's words are on the screen.</summary>
        public static bool Talking => s_Speaker != null && s_Speaker.Showing && !s_Speaker.Aside;

        /// <summary>The name of a place stands over the landscape. What people say in passing would lie right below it, so they say it another time.</summary>
        internal static bool Loud => Hud.Screen != null && Hud.Screen.Loud;

        internal void Speak(VillagerSpeech next)
        {
            if (speaker != next) speaker?.Close();
            speaker = s_Speaker = next;
        }

        /// <summary>While somebody talks to the player, the view comes nearer and shows both of them.</summary>
        static void Watch(IPlayer player)
        {
            if (!(Cam.Rig is CameraRig rig) || !Talking || !Game.Playing || player == null || player.State != MoveState.Ground || (s_Speaker.Face - player.Position).sqrMagnitude >= 14f) return;
            var v = s_Speaker.Who;
            // Whoever sits has their knees in front of them.
            player.KeepAway(v.transform.position + (v.Sits ? v.transform.forward * 0.25f : Vector3.zero), v.Sits ? 0.74f : 0.70f);
            Vector3 to = player.Position - v.Position, at = to;
            if (s_Speaker.Look != Mention.You && v.Notion(s_Speaker.Look, out Vector3 sight)) at = sight - v.Position;
            Vector3 face = v.Rig.Bound ? v.Rig.HeadPosition + Vector3.up * 0.04f : s_Speaker.Face + Vector3.up * 0.2f;
            rig.Converse(v.transform, face, Eyes(v, to, to), Eyes(v, s_Speaker.Pointing ? at : to, at), v.Walk.Stop.Act == Activity.Wheat ? 1f : 0.3f, Brim(v.Who));
        }

        // A straw hat hides whoever stands behind it: how much wider than a head it is.
        static float Brim(Neighbour who) => who switch { Neighbour.Tam => 0.22f, Neighbour.Ines => 0.17f, Neighbour.Juno => 0.08f, _ => 0f };

        // Where the face turns when the body turns to one thing, as far as the seat allows, and the head to another.
        static float Eyes(Villager v, Vector3 body, Vector3 head)
        {
            float yaw = v.Receives != null ? v.transform.eulerAngles.y : v.Walk.Towards(body), more = Mathf.DeltaAngle(yaw, Mathf.Atan2(head.x, head.z) * Mathf.Rad2Deg);
            return yaw + Mathf.Clamp(more, -62f, 62f) * RigMath.Smooth(140f, 100f, Mathf.Abs(more)); // as HumanRig does it
        }

        void Note(int note)
        {
            played = Time.time;
            people[(int)Neighbour.Juno]?.Note(note);
        }

        void ResetPeople()
        {
            speaker?.Close();
            swam = snowed = played = -1000f;
            pettedDay = -1;
            answers = null;
            for (int i = 0; i < heard.Length; i++) { heard[i] = -1; passed[i] = -1000f; }
            foreach (var v in people) if (v != null) v.ResetDay();
            settle = true;
        }

        /// <summary>One of the seven, or null while nobody lives here yet.</summary>
        internal static Villager Of(Neighbour who) => s_Around != null ? s_Around[(int)who] : null;

        /// <summary>The landmark that woke last.</summary>
        internal Fact Latest => Progress.Now.woken.Count > 0 ? (Fact)(1 << Progress.Now.woken[Progress.Now.woken.Count - 1]) : Fact.None;

        /// <summary>All that is true right now, seen by this villager.</summary>
        internal Fact Now(Villager v)
        {
            Fact now = Fact.None;
            var woken = Progress.Now.woken;
            for (int i = 0; i < woken.Count; i++) now |= (Fact)(1 << woken[i]);
            if (Progress.Now.whaleAwake) now |= Fact.Whale;
            if (Progress.Has("whale_called")) now |= Fact.Called;
            if (Progress.Has("whale_came") || Progress.Found("sky_back")) now |= Fact.Ridden;
            float hour = Clock.Hour, time = Time.time;
            if (hour > 19.2f || hour < 5.4f) now |= Fact.Night; // a little before the sky says so, the first ones go home then
            else if (hour < 8.5f) now |= Fact.Morning;
            else if (hour > 17f) now |= Fact.Evening;
            if (Weather.Rain > 0.2f) now |= Weather.Rain > 0.6f && WeatherDirector.Storm > 0.17f ? Fact.Rain | Fact.Storm : Fact.Rain;
            if (time - snowed < 400f) now |= Fact.Snow;
            if (time - swam < 80f) now |= Fact.Wet;
            if (time - played < 150f) now |= Fact.Music;
            if (pettedDay == Clock.Day) now |= Fact.Dog;
            if (Home.CalledOn(v.Who)) now |= Fact.Visited;
            if (BareCorner.Finished) now |= Fact.Painted;
            if (Progress.Has(SkyWhaleScarf.Worn)) now |= Fact.Scarf;
            if (v.Receives != null) now |= Fact.AtHome;
            if (v.Speech != null && v.Speech.Again) now |= Fact.Again;
            now |= HandItem.Current switch
            {
                Food f => f.What == Food.Kind.Apple ? Fact.Apple : f.What == Food.Kind.Bread ? Fact.Bread : Fact.Coconut,
                SkipStone _ => Fact.Stone, SnowInHand _ => Fact.Snowball, _ => Fact.None
            };
            return now;
        }

        /// <summary>Things the player did that people talk about afterwards.</summary>
        void Remember(IPlayer player)
        {
            if (player == null) return;
            if (player.State == MoveState.Swim) { swam = Time.time; snowed = -1000f; } // no snow stays on a boot under water
            if (player.Position.y > 88f && player.Position.y - Island.Height(player.Position) < 3f && player.State != MoveState.Swim) snowed = Time.time; // above the snow line
            if (GameInput.InteractDown && Interactor.Target is PetSpot pet && pet.Prompt.Contains("dog")) pettedDay = Clock.Day;
            var sky = SkyWhale.Current;
            if (sky != null && sky.Waved) Progress.Set("whale_called"); // they all talk about the wave
        }

        /// <summary>Where that is, for eyes and pointing arms. False when it cannot be looked at.</summary>
        internal bool Find(Mention what, Villager by, out Vector3 at)
        {
            at = by.Position + by.transform.forward * 1.3f;
            if (what >= Mention.Wren)
            {
                var other = people[what - Mention.Wren];
                if (other == null || other == by || other.Inside) return false;
                at = other.Position + Vector3.up * 1.1f;
                return true;
            }
            switch (what)
            {
                case Mention.You: return false;
                case Mention.Ground: return true;
                case Mention.Sky: at += by.transform.forward * 5f + Vector3.up * 7f; return true;
                case Mention.Whale: at = SkyPoint; return true;
                case Mention.Sea: at = by.Who == Neighbour.Sol ? new Vector3(320f, 0f, -330f) : new Vector3(by.Position.x * 0.5f, 0f, -350f); return true;
            }
            var (place, up) = what switch
            {
                Mention.Mill => ("windmill", 14f), Mention.Stones => ("stones", 2f), Mention.Gate => ("sluice", 3f), Mention.Tree => ("giant_tree", 16f),
                Mention.Lamp => ("lighthouse", 24f), Mention.Bell => ("summit", 8f), Mention.Square => ("plaza", 1f), Mention.Camp => ("camp", 1f),
                Mention.Islet => ("islet", 4f), Mention.Cliffs => ("viewpoint", 3f), _ => ("cherry", 5f)
            };
            if (!Island.HasPlace(place)) return false;
            at = Island.Place(place) + Vector3.up * up;
            return true;
        }

        // Two of them on the same path look up, nod or wave, and now and then the player hears a word of it.
        void Meet(IPlayer player)
        {
            if (answers != null && Time.time > answerAt)
            {
                if (player != null && Game.Playing && !answers.Busy && !answers.Inside && !Loud && (speaker == null || !speaker.Showing) && (answers.Position - player.Position).sqrMagnitude < 100f)
                    answers.Speech.Say(answer, null, Mention.You, true);
                answers = null;
            }
            if ((meeting -= Time.deltaTime) > 0f) return;
            meeting = 0.25f;
            for (int i = 0; i < people.Length; i++)
            for (int j = i + 1; j < people.Length; j++)
            {
                Villager a = people[i], b = people[j];
                if (a == null || b == null || a.Inside || b.Inside || a.Busy || b.Busy || a.Walk.Arrived && b.Walk.Arrived) continue;
                int pair = i * people.Length + j;
                if (Time.time - passed[pair] < 75f || (a.Position - b.Position).sqrMagnitude > 10f || (a.Position - eye).sqrMagnitude > 2500f) continue;
                passed[pair] = Time.time;
                a.Hail(b, 0f);
                b.Hail(a, 0.55f);
                if (player == null || !Game.Playing || Loud || answers != null || heard[pair] == Clock.Day || speaker != null && speaker.Showing || (a.Position - player.Position).sqrMagnitude > 64f) continue;
                string words = VillagerBook.Passing((Neighbour)i, (Neighbour)j, out Neighbour who, out answer);
                if (words == null) continue;
                heard[pair] = Clock.Day;
                people[(int)who].Speech.Say(words, null, Mention.You, true);
                answers = (int)who == i ? b : a;
                answerAt = Time.time + VillagerSpeech.Reading(words) + 0.3f;
            }
        }

        void Wake(Landmark mark)
        {
            string name = mark switch {
                Landmark.Windmill => "windmill", Landmark.Stones => "stones", Landmark.Sluice => "sluice",
                Landmark.GiantTree => "giant_tree", Landmark.Lighthouse => "lighthouse", _ => "summit"
            };
            if (!Island.HasPlace(name)) return;
            Vector3 at = Island.Place(name);
            foreach (var v in people) if (v != null) v.Wake(at);
        }

        void Sky()
        {
            foreach (var v in people) if (v != null) v.Celebrate();
        }

        internal Vector3 SkyPoint => SkyWhale.Current != null && SkyWhale.Current.Body != null ? SkyWhale.Current.Body.position : new Vector3(100f, 118f, 62f);

        internal bool InView(Vector3 p) => hasView &&
            GeometryUtility.TestPlanesAABB(planes, new Bounds(p + Vector3.up, new Vector3(2f, 3f, 2f)));

        internal bool Hidden(Vector3 p)
        {
            if (!InView(p)) return true;
            return Physics.Linecast(eye, p + Vector3.up * 1.75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && Physics.Linecast(eye, p + Vector3.up * 0.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        void Update()
        {
            if (!Island.Ready || Bank.Asset == null) return;
            if (grids == null) Populate();
            if (baking < grids.Length)
            {
                var grid = grids[baking];
                if (grid.InUse) grid.Bake(48);
                if (!grid.InUse || grid.Ready) baking++;
            }
            bool title = Game.Mode == GameMode.Title; // the camera flies past them there, and they are at work
            if (!Game.Playing && Game.Mode != GameMode.Film && !title) return;
            if (Game.Mode == GameMode.Film) speaker?.Close();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            IPlayer player = Player.Exists && !title ? Player.Current : null;
            var camera = Cam.Rig?.Camera;
            hasView = camera != null;
            if (hasView) GeometryUtility.CalculateFrustumPlanes(camera, planes);
            eye = hasView ? camera.transform.position : player?.Position ?? Vector3.zero;
            bool wave = Game.Playing && GameInput.EmoteDown;
            int slot = Mathf.FloorToInt(Clock.Hour * 10f);
            // Another journey, or the clock was set. A time-lapse is slower than this, so they walk through it.
            if (settle || lastHour >= 0f && 12f - Mathf.Abs(12f - Mathf.Abs(Clock.Hour - lastHour)) > 0.7f)
            {
                foreach (var v in people) if (v != null) { v.Speech.Close(); v.Settle(player); }
                Home.Settled();
            }
            settle = false;
            lastHour = Clock.Hour;
            Remember(player);
            for (int i = 0; i < people.Length; i++)
            {
                var v = people[i];
                if (v == null) continue;
                float d = (v.Position - eye).sqrMagnitude;
                if (player != null) d = Mathf.Min(d, (player.Position - v.Position).sqrMagnitude);
                if (d > 8100f && !v.Busy && !InView(v.Position))
                {
                    // Nobody sees them, so the day simply goes on, unless it would put them down in plain sight.
                    if (slot == hourSlot) continue;
                    Vector3 goal = v.Goal;
                    if (!InView(goal) && (player == null || (player.Position - goal).sqrMagnitude > 3600f)) v.Settle(player);
                    else v.Dawn();
                    continue;
                }
                elapsed[i] += dt;
                int skip = d > 6400f ? 3 : d > 1600f ? 1 : 0;
                if (((Time.frameCount + i) & skip) != 0) continue;
                v.Tick(Mathf.Min(elapsed[i], 0.15f), player, wave, d);
                elapsed[i] = 0f;
            }
            hourSlot = slot;
            Meet(player);
            Watch(player);
            Apart(player);
            for (int i = 0; i < people.Length; i++)
            {
                cursor = (cursor + 1) % people.Length;
                var v = people[cursor];
                if (v == null || !v.Walk.Searching) continue;
                v.Walk.Search(48);
                break;
            }
        }
    }
}
