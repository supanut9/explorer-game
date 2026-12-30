using UnityEngine;

namespace Stillwind
{
    public sealed class Villager : Interactable
    {
        internal Neighbour Who { get; private set; }
        internal VillagerBook Book { get; private set; }
        internal Walker Walk { get; private set; }
        public bool Sits => house != null ? coming == null || coming.Seated : Walk.Seated;
        internal readonly HumanRig Rig = new HumanRig();
        internal VillagerSpeech Speech { get; private set; }
        internal Vector3 Position => coming != null ? coming.Position : house != null ? chair.position : Walk.Position;
        internal float Distance { get; private set; }
        internal float Lift;
        internal bool Busy => Speech.Showing || reaction > 0f || activity.Busy;
        internal bool Inside => inside;
        /// <summary>The room in which the player can see them at home, or null.</summary>
        internal Home Receives => house;
        /// <summary>Behind a closed door.</summary>
        internal bool Gone => inside && house == null;
        internal bool At(Activity act) => Walk != null && Walk.Arrived && Walk.Stop.Act == act;

        VillagerSystem system;
        Pastime activity;
        HumanStyle style;
        Stop home;
        Vector3 interest;
        float reaction, bump, rain, doorstep, shrug, room, hail, gaze, again, hello, waited;
        bool sky, inside, hailed, welcomed;
        Villager friend;
        Home house;
        Transform chair;
        Homecoming coming;
        float noWay;
        float welcomedAt = -1000f;
        int welcomes;
        int greeted = -1;

        bool Talks => Speech != null && Speech.Showing && !Speech.Aside;
        /// <summary>Has something to say that the player has not heard.</summary>
        internal bool Eager => Speech != null && (Talks || !Speech.Met || Speech.News);
        public override string Prompt => Gift >= 0 ? Book.Share : Talks ? Offer ?? "Go on" : Offer ?? Book?.Prompt;
        // They talk first and play afterwards. A bite on the line cannot wait, and a dare is taken up on the spot.
        string Offer => activity != null && house == null && Speech.Met && reaction <= 0f && (Talks && Speech.Telling ? activity.Invites : activity.Urgent || !Speech.News && Speech.Warm) ? activity.Offer : null;
        /// <summary>The line that thanks for the food in the player's hand, or -1.</summary>
        int Gift => Speech != null && Food.InHand && !(Offer != null && activity.Urgent) ? Speech.Thanks(Food.Offered == Food.Kind.Bread ? Fact.Bread : Fact.Apple) : -1;
        public override InteractMode Mode => Offer != null && activity.Hold && Gift < 0 ? InteractMode.Hold : InteractMode.Tap;
        public override bool Available => base.Available && activity != null && !Gone && !activity.Occupied && reaction <= 0f && (!Speech.Done || Offer != null || Gift >= 0);
        // The bench is shared, and next to the mill step is the brake.
        public override float Range => Who == Neighbour.Wren && At(Activity.Bench) || Who == Neighbour.Bram && At(Activity.Step) ? 1.65f : 2.2f;
        public override Vector3 Focus => transform.position + Vector3.up * ((Who == Neighbour.Pip ? 0.82f : 1.12f) - (Talks ? 0.52f : 0f)); // out of the way of a talking face

        /// <summary>In their own chair, with the back of it between them and the guest, nobody is spoken to.</summary>
        public override bool From(Vector3 feet)
        {
            Vector3 to = feet - transform.position;
            to.y = 0f;
            return house == null || coming != null || Vector3.Dot(to.normalized, transform.forward) > -0.3f;
        }

        internal void Init(VillagerSystem owner, Neighbour who, VillageGrid grid)
        {
            system = owner; Who = who; Book = VillagerBook.For(who);
            home = Doorstep(Book.At(0f));
            var start = Plan();
            Walk = new Walker(grid, start) { Self = transform };
            inside = start.Act == Activity.Home;
            transform.SetPositionAndRotation(Position, Quaternion.Euler(0f, start.Yaw, 0f));
            style = who switch {
                Neighbour.Wren => HumanStyle.Old, Neighbour.Pip => HumanStyle.Child,
                Neighbour.Bram or Neighbour.Tam => HumanStyle.Sturdy,
                Neighbour.Ines or Neighbour.Juno => HumanStyle.Light, _ => HumanStyle.Normal
            };
            Rig.Style = style; Rig.Seed = (int)who * 2.73f + 1f;
            Rig.Ground = Underfoot;
            if (who == Neighbour.Bram) Rig.Lap = new Vector3(0.045f, 0.075f, 0.08f); // or the hands are lost between belly and thighs
            Rig.Bind(transform);
            Speech = new VillagerSpeech(this, system);
            activity = who switch {
                Neighbour.Wren => new Story(this), Neighbour.Tam => new Fishing(this),
                Neighbour.Ines => new Portrait(this), Neighbour.Bram => new Flour(this),
                Neighbour.Sol => new Stars(this), Neighbour.Juno => new Duet(this), _ => new Tag(this)
            };
            if (inside) gameObject.SetActive(false);
        }

        // The map for walking knows only the land, and that lies a foot below their floor. Coming in, the feet feel for the step and the boards themselves.
        bool Underfoot(Vector3 near, out Vector3 point, out Vector3 normal)
        {
            if (coming == null) return VillageGrid.Sample(near, out point, out normal);
            float y = Homecoming.Tread(new Vector3(near.x, coming.Position.y, near.z));
            if (Mathf.Abs(y - coming.Position.y) > 0.27f) y = coming.Position.y; // the seat of a stool is no step
            point = new Vector3(near.x, y, near.z);
            normal = Vector3.up;
            return true;
        }

        Stop Doorstep(Stop fallback)
        {
            string path = Who switch {
                Neighbour.Wren => "Village/House 2", Neighbour.Pip => "Village/House 3",
                Neighbour.Juno => "Village/House 1", Neighbour.Bram => "Village/House 5",
                Neighbour.Tam => "Harbour/Boathouse", _ => null
            };
            if (path == null) return fallback;
            var house = GameObject.Find(path);
            var door = house != null ? Bank.Child(house.transform, "door") : null;
            if (door == null) return fallback;
            var face = door.GetComponentInChildren<Renderer>();
            Vector3 middle = face != null ? face.bounds.center : door.position, front = house.transform.forward, at = middle + front * 1.05f;
            // The map they walk on knows only the land. In front of Pip's door is a porch: there the way ends at the foot of the step, and Homecoming does the rest.
            if (!VillageGrid.Standable(VillageGrid.Ground(at.x, at.z)))
            {
                float best = float.MaxValue;
                for (float d = 1.2f; d < 4.2f; d += 0.15f)
                for (float s = -1.95f; s < 2f; s += 0.15f)
                {
                    Vector3 p = middle + front * d + house.transform.right * s;
                    float far = d + Mathf.Abs(s);
                    if (far >= best || !VillageGrid.Standable(VillageGrid.Ground(p.x, p.z)) || !Homecoming.Open(VillageGrid.Ground(p.x, p.z), middle + front * 0.5f)) continue;
                    best = far;
                    at = p;
                }
            }
            return new Stop(0f, at.x, at.z, fallback.Yaw, Activity.Home);
        }

        /// <summary>At their own door, and not somewhere on the way where they gave up.</summary>
        bool AtDoor { get { float x = Position.x - home.X, z = Position.z - home.Z; return x * x + z * z < 2.5f; } }

        Stop Plan()
        {
            var plan = Book.At(Clock.Hour, Progress.IsAwake(Landmark.Windmill), Progress.IsAwake(Landmark.Lighthouse));
            return plan.Act == Activity.Home ? home : plan;
        }

        public override void Holding(IPlayer player, float progress) => activity.Pull(player, progress);

        public override void Interact(IPlayer player)
        {
            if (!Available || player == null) return;
            player.LookAt(Focus, 2.2f);
            int gift = Gift;
            if (gift >= 0)
            {
                player.Reach(Rig.Bound ? Rig.Palm(HumanRig.Right) : Position + Vector3.up, () => Food.Consume());
                Speech.Tell(gift);
            }
            else if (Offer != null) { Speech.Close(); activity.Accept(player); Speech.Cool(); }
            else Speech.Next();
        }

        /// <summary>A gesture to go with the words. Nobody points at what is behind their chair.</summary>
        internal void Act(string gesture, Mention at)
        {
            if (gesture == "point" && system.Find(at, this, out Vector3 p) &&
                Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, Mathf.Atan2(p.x - Position.x, p.z - Position.z) * Mathf.Rad2Deg)) > 50f) gesture = "nod";
            if (Sits && gesture is "bow" or "stretch" or "throw") gesture = "nod";
            if (Rig.Holding > 0f) gesture = gesture is "clap" or "cheer" ? "laugh" : gesture is "laugh" or "shake" or "yawn" ? gesture : "nod"; // a sack in the hand
            Rig.Gesture(gesture);
        }

        internal bool Notion(Mention of, out Vector3 at) => system.Find(of, this, out at);

        /// <summary>A neighbour comes past.</summary>
        internal void Hail(Villager other, float delay) { friend = other; hail = 1.9f + delay; hailed = false; }

        /// <summary>Where the day wants them now.</summary>
        internal Vector3 Goal { get { Stop s = Plan(); return VillageGrid.Ground(s.X, s.Z); } }

        /// <summary>Puts them there at once: a new or loaded journey, a jump of the clock, or a place far away that nobody sees.</summary>
        internal void Settle(IPlayer player)
        {
            Stop plan = Plan();
            bool home = plan.Act == Activity.Home;
            if (house != null && home) return; // in their own chair, whatever the clock does
            Farewell();
            activity.Pack();
            Vector3 there = VillageGrid.Ground(plan.X, plan.Z);
            Walk.Put(plan, player == null || (player.Position - there).sqrMagnitude > 0.8f);
            reaction = hail = room = Lift = doorstep = 0f;
            inside = home;
            transform.SetPositionAndRotation(Position, Quaternion.Euler(0f, Walk.Yaw, 0f));
            if (gameObject.activeSelf == home) gameObject.SetActive(!home);
            Rig.Snap();
        }

        internal void Wake(Vector3 at)
        {
            if (inside || (at - Position).sqrMagnitude > 14400f) return;
            sky = false; interest = at + Vector3.up * 5f; reaction = 3.6f;
            Rig.Gesture(((int)Who & 1) == 0 && !Walk.Seated ? "point" : "cheer");
        }

        internal void Celebrate()
        {
            sky = true; reaction = 12f;
            EnterStreet();
            Rig.Gesture("cheer");
        }

        void EnterStreet()
        {
            if (!inside) return;
            Farewell();
            inside = false; doorstep = 0f;
            gameObject.SetActive(true);
            Rig.Snap();
        }

        /// <summary>Somebody opens the door in the evening, and there they are, in their own chair.</summary>
        internal void Receive(Home home, Transform seat)
        {
            if (!inside || house != null || Plan().Act != Activity.Home) return;
            house = home;
            chair = seat;
            Room = home;
            welcomed = false;
            transform.SetPositionAndRotation(chair.position, chair.rotation);
            gameObject.SetActive(true);
            Rig.Snap();
        }

        /// <summary>The door is closed again.</summary>
        internal void Farewell()
        {
            if (house == null) return;
            Speech.Close();
            coming = null;
            house = null;
            chair = null;
            Room = null;
            if (inside) gameObject.SetActive(false);
        }

        /// <summary>The way home ends in one's own chair. Nobody has to look away for that. False when there is no room behind this door, or not yet.</summary>
        bool GoIn()
        {
            Home h = Home.Of(Who);
            if (h == null || h.Door == null || !h.IsAwake || Time.time < noWay || !AtDoor) return false;
            h.Door.Open(3f);
            if (!h.Shown) return false; // the furniture comes with the first gap
            coming = Homecoming.Begin(h, transform.position, transform.eulerAngles.y, out Transform seat);
            if (coming == null) { noWay = Time.time + 60f; return false; }
            inside = true;
            house = h;
            chair = seat;
            Room = h;
            welcomed = false;
            return true;
        }

        void ComeIn(float dt, IPlayer player)
        {
            coming.Tick(dt, Mathf.Min(Book.Pace, 1.25f), player, Talks);
            Distance = player != null ? (player.Position - Position).magnitude : 10000f;
            Speech.Tick(dt, Distance);
            Rig.Detail = 2;
            Rig.LookAhead();
            Rig.Reach(HumanRig.Right, default, 0f);
            Rig.Reach(HumanRig.Left, default, 0f);
            Rig.Holding = 0f;
            if (player != null && Home.Now == house && Game.Playing && coming.Within)
            {
                if (Distance < 4.5f) Rig.LookAt(player.Head != null ? player.Head.position : player.Position + Vector3.up * 1.2f);
                if (!welcomed && !VillagerSystem.Loud && !VillagerSystem.Talking)
                {
                    welcomed = true;
                    welcomedAt = Time.time;
                    if (!Rig.Gesturing) Rig.Gesture("wave");
                    string words = Speech.Met ? VillagerBook.Surprised(Who, house.Occupied) : null;
                    if (words != null) Speech.Say(words, null, Mention.You, true);
                }
                if (Talks) player.LookAt(Rig.HeadPosition, 0.3f);
            }
            transform.SetPositionAndRotation(coming.Position, Quaternion.Euler(0f, coming.Yaw, 0f));
            Rig.Style = style;
            Rig.Smile = 0.24f + Progress.WokenCount * 0.09f;
            Rig.State = coming.Seated ? HumanMotion.SitBench : Talks ? HumanMotion.Talk : HumanMotion.Stand;
            Rig.Grounded = true;
            Rig.Tick(dt);
            if (coming.Done) coming = null;
        }

        void SitAtHome(float dt, IPlayer player)
        {
            transform.SetPositionAndRotation(chair.position, chair.rotation);
            Vector3 to = player != null ? player.Position - Position : Vector3.up * 10000f;
            Distance = to.magnitude;
            Speech.Tick(dt, Distance);
            Rig.Detail = 2;
            Rig.LookAhead();
            Rig.Reach(HumanRig.Right, default, 0f);
            Rig.Reach(HumanRig.Left, default, 0f);
            Rig.Holding = 0f;
            if (player != null && Home.Now == house && Game.Playing)
            {
                if (Speech.Glancing && system.Find(Speech.Look, this, out Vector3 sight)) Rig.LookAt(sight);
                else Rig.LookAt(player.Head != null ? player.Head.position : player.Position + Vector3.up * 1.2f);
                if (!welcomed && !VillagerSystem.Loud && !VillagerSystem.Talking)
                {
                    welcomed = true;
                    if (!Rig.Gesturing) Rig.Gesture("wave");
                    if (Speech.Met && Time.time - welcomedAt > 45f)
                    {
                        welcomedAt = Time.time;
                        string[] words = VillagerBook.AtHome(Who);
                        if (words != null) Speech.Say(words[welcomes++ % words.Length], null, Mention.You, true);
                    }
                }
                if (Talks) player.LookAt(Rig.HeadPosition, 0.3f);
                if (GameInput.EmoteDown) Rig.Gesture("wave");
            }
            Rig.Style = style;
            Rig.Smile = 0.24f + Progress.WokenCount * 0.09f;
            Rig.State = HumanMotion.SitBench;
            Rig.Grounded = true;
            Rig.Tick(dt);
        }

        internal void Dawn()
        {
            if (inside && Plan().Act != Activity.Home) EnterStreet();
        }

        internal void Note(int note) => (activity as Duet)?.Note(note);
        internal void Release() { Farewell(); Speech.Close(); activity.Release(); }
        internal void ResetDay()
        {
            Speech.Reset(); activity.Reset();
            greeted = -1; reaction = bump = room = hail = again = hello = Lift = 0f;
        }

        internal void Tick(float dt, IPlayer player, bool wave, float distanceSquared)
        {
            Stop plan = Plan();
            if (inside)
            {
                if (house != null) { if (coming != null) ComeIn(dt, player); else SitAtHome(dt, player); return; }
                if (plan.Act == Activity.Home || (doorstep -= dt) > 0f) return;
                doorstep = 0.35f;
                if (!system.Hidden(Position)) return;
                EnterStreet();
            }
            Vector3 to = player != null ? player.Position - Position : Vector3.up * 10000f;
            Distance = to.magnitude;
            Speech.Tick(dt, Distance);
            Rig.Detail = distanceSquared > 1600f ? 0 : distanceSquared > 400f ? 1 : 2;
            Rig.LookAhead();
            Rig.Reach(HumanRig.Right, default, 0f);
            Rig.Reach(HumanRig.Left, default, 0f);
            Rig.Holding = 0f;
            Lift = 0f;
            float pace = Book.Pace;
            if (reaction <= 0f)
            {
                activity.Tick(dt, player, ref plan, ref pace);
                if (!Talks && !activity.Pause)
                {
                    Walk.Go(plan);
                    if (Greeting) Walk.Wait(); // two cannot turn the same body: who greets somebody does not walk on, or it would be sideways
                    else Walk.Tick(dt, pace * (1f + 0.035f * Progress.WokenCount + 0.35f * rain), player, activity.Chasing);
                }
                // Who works under a whale looks up from time to time.
                if ((gaze -= dt) <= 0f) gaze = 21f + 3.1f * (int)Who;
                if (gaze < 3.2f && Progress.Now.whaleAwake && !Busy && (system.SkyPoint - Position).sqrMagnitude < 48000f) Rig.LookAt(system.SkyPoint);
                if (player != null) Notice(dt, player, wave, to);
                if (hail > 0f) Greet(dt);
            }
            else
            {
                reaction -= dt;
                Vector3 look = sky ? system.SkyPoint : interest;
                Walk.Attend(look - Position, dt);
                Rig.LookAt(look);
            }

            if (At(Activity.Home) && plan.Act == Activity.Home && !Busy)
            {
                doorstep += dt;
                if (doorstep > 0.65f)
                {
                    doorstep = 0.25f;
                    // With the player in the room or on the way past they open the door like anybody else.
                    bool guest = AtDoor && Home.Now != null && Home.Now == Home.Of(Who);
                    if (!guest && system.Hidden(Position))
                    {
                        inside = true;
                        gameObject.SetActive(false);
                        return;
                    }
                    if ((guest || Home.Now == null) && GoIn()) return;
                }
            }
            else doorstep = 0f;

            rain = Mathf.MoveTowards(rain, Weather.Rain, dt);
            shrug -= dt;
            if (rain > 0.3f && shrug <= 0f && !Busy && !Rig.Gesturing)
            {
                Rig.Gesture("shrug");
                shrug = 24f + (int)Who * 3.7f;
            }
            Rig.Style = style;
            Rig.Style.stoop += 8f * rain;
            Rig.Style.arms *= 1f - 0.4f * rain;
            if (Who == Neighbour.Sol && Progress.IsAwake(Landmark.Lighthouse)) Rig.Style.stoop -= 4f;
            Rig.Smile = 0.16f + Progress.WokenCount * 0.09f + (reaction > 0f || activity.Chasing ? 0.3f : 0f);
            Rig.State = Lift > 0f ? HumanMotion.Jump :
                Walk.Seated && Walk.Stop.Act != Activity.Hop ? HumanMotion.SitBench :
                Talks ? HumanMotion.Talk : HumanMotion.Stand;
            Rig.Grounded = Lift <= 0f;
            // Leave the other end free if the player chose this end of the bench.
            bool shared = At(Activity.Bench) && player != null && player.State == MoveState.Attached && Distance < 1.5f;
            float slide = shared && (room > 0f || new Vector2(player.Position.x - Position.x, player.Position.z - Position.z).sqrMagnitude < 0.12f) ? (Who == Neighbour.Wren ? 0.9f : 0.47f) : 0f;
            room = Mathf.MoveTowards(room, slide, dt * 1.8f);
            Vector3 offset = room > 0f ? Quaternion.Euler(0f, Walk.Stop.Yaw, 0f) * Vector3.left * room : Vector3.zero;
            transform.SetPositionAndRotation(Position + offset + Vector3.up * Lift, Quaternion.Euler(0f, Walk.Yaw, 0f));
            Rig.Tick(dt);
            activity.AfterPose();
        }

        /// <summary>Playing tag with the player.</summary>
        internal bool Chases => activity.Chasing;
        bool Greeting => hello > 0f && !activity.Chasing && !Walk.Shifting;

        void Notice(float dt, IPlayer player, bool wave, Vector3 to)
        {
            bump -= dt;
            again -= dt;
            // People, not decoration: they wave at somebody who comes their way, and once more a little later as long as nobody has said a word to them.
            if (Distance < 11f && again <= 0f && (greeted != Clock.Day || !Speech.Met) && !Busy && !Rig.Gesturing && Game.Playing && Vector3.Dot(player.Forward, -to.normalized) > 0.3f)
            {
                greeted = Clock.Day;
                again = 24f + (int)Who;
                hello = 2.4f;
                Rig.Gesture("wave");
                if (!Speech.Met) Sfx.Play(Book.Voice, Position + Vector3.up, 0.5f, 1.05f + 0.013f * (int)Who, 15f);
            }
            hello -= dt;
            // Nor turns the back on a stranger who has come to talk. But not for ever: somebody who only stands there is left to it.
            if (Distance > 8f) waited = 0f;
            else if (Distance < 4f && !Speech.Met && !Busy && waited < 9f && Vector3.Dot(player.Forward, -to.normalized) > 0.3f) { hello = Mathf.Max(hello, 0.5f); waited += dt; }
            if (Greeting && !Talks) Walk.Attend(to, dt); // nobody waves over the shoulder
            if (Distance < 7f || hello > 0f || Speech.Showing)
            {
                Vector3 turn = to;
                if (Speech.Glancing && system.Find(Speech.Look, this, out Vector3 sight))
                {
                    Rig.LookAt(sight);
                    if (Speech.Pointing) turn = sight - Position;
                }
                else Rig.LookAt(player.Head != null ? player.Head.position : player.Position + Vector3.up * 1.2f);
                if (Talks) Walk.Attend(turn, dt);
                if (Talks && Distance < 5f) player.LookAt(Rig.HeadPosition, 0.3f); // and is looked at while the talk lasts
            }
            if (wave && Distance <= 12f) Rig.Gesture("wave");
            if (Distance > 0.66f || bump > 0f || activity.Chasing || player.State != MoveState.Ground || !Game.Playing) return;
            if (Vector3.Dot(player.Velocity, -to.normalized) < 1.2f) return;
            bump = 4f;
            Rig.Nudge(Vector3.ClampMagnitude(player.Velocity, 2f));
            if (!Busy && !VillagerSystem.Loud) Speech.Say(Book.Bumps[Random.Range(0, Book.Bumps.Length)], null, Mention.You, true);
        }

        void Greet(float dt)
        {
            hail -= dt;
            if (friend == null || friend.inside) { hail = 0f; return; }
            if (hail > 1.9f || Talks) return;
            Rig.LookAt(friend.Position + Vector3.up * (friend.Who == Neighbour.Pip ? 0.95f : 1.4f));
            if (hailed) return;
            hailed = true;
            if (!Rig.Gesturing) Rig.Gesture(Who == Neighbour.Pip || Who == Neighbour.Bram ? "wave" : "nod");
            Sfx.Play(Book.Voice, Position + Vector3.up, 0.28f, 1f + 0.013f * (int)Who, 9f);
        }
    }

    abstract class Pastime
    {
        protected readonly Villager v;
        protected Pastime(Villager owner) => v = owner;
        public virtual bool Busy => false;
        public virtual bool Pause => false;
        public virtual bool Chasing => false;
        public virtual bool Occupied => false;
        public virtual bool Hold => false;
        public virtual string Offer => null;
        /// <summary>The offer is over in a moment, so it comes before any talk.</summary>
        public virtual bool Urgent => false;
        /// <summary>The offer can be taken up while they still say hello.</summary>
        public virtual bool Invites => false;
        public virtual void Accept(IPlayer player) { }
        public virtual void Pull(IPlayer player, float progress) { }
        public abstract void Tick(float dt, IPlayer player, ref Stop plan, ref float pace);
        public virtual void AfterPose() { }
        public virtual void Reset() { }
        public virtual void Release() { }
        /// <summary>They are somewhere else from one moment to the next: nothing of theirs may stay behind.</summary>
        public virtual void Pack() { }
    }
}
