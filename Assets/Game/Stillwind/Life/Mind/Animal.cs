using Unity.Mathematics;
using UnityEngine;

namespace Stillwind
{
    /// <summary>How much care an animal gets this frame. Set from its distance to the camera.</summary>
    public enum Detail : byte { Full, Near, Far, Hidden }

    /// <summary>One living animal: a body, a memory of how long it has been doing what, and a temper of its own.
    /// Think decides what to do a few times a second, Act does it every frame.</summary>
    public abstract class Animal
    {
        public readonly string Kind;
        public readonly GameObject Object;
        public readonly Transform Root;
        public readonly Rig Rig;
        public readonly Mover Feet = new Mover();
        public float Scale = 1f;

        public Detail Detail = Detail.Hidden;
        /// <summary>Metres to the camera.</summary>
        public float Distance = 999f;
        /// <summary>How awake the island must be before this one comes out, 0..1.</summary>
        public float Shows;
        /// <summary>Lives on the island right now.</summary>
        public bool Present;

        protected Unity.Mathematics.Random Rng;
        /// <summary>0.75 for the bold, 1.25 for the shy. Everyone reacts at a slightly different moment.</summary>
        protected readonly float Nerve;
        /// <summary>Seconds in the current state.</summary>
        protected float Since;
        /// <summary>0 calm, 1 off it goes. Builds up while danger is near and fades slowly.</summary>
        protected float Fear;
        protected int HeardFrights;

        float _think, _owed, _seen, _flick, _idle;
        int _skip;
        bool _placed;

        /// <summary>False when the model is missing. The animal is then left out.</summary>
        public bool Exists => Object != null;
        public virtual Vector3 Position => Feet.Position;
        public virtual float Yaw => Feet.Yaw;
        protected virtual Vector3 Velocity => Feet.Velocity;
        protected virtual float TurnRate => Feet.TurnRate;
        /// <summary>Rare and dear animals keep full detail longer.</summary>
        public virtual float Importance => 1f;
        /// <summary>True while it has hidden itself somewhere and must not be drawn at all.</summary>
        public virtual bool Concealed => false;
        /// <summary>Beyond this many metres from the camera it is not drawn.</summary>
        public virtual float Range => 130f;

        protected Animal(string kind, string model, uint seed, float scale)
        {
            Kind = kind;
            Scale = scale;
            Rng = Unity.Mathematics.Random.CreateFromIndex(seed);
            Nerve = Rng.NextFloat(0.75f, 1.25f);
            _think = Rng.NextFloat(0f, 0.3f);
            _flick = Rng.NextFloat(1f, 5f);
            Object = Bank.Spawn(model, Vector3.zero, Quaternion.identity, WildlifeSystem.Home);
            if (Object == null) return;
            Root = Object.transform;
            foreach (var a in Object.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            Rig = MakeRig(Rng.NextFloat());
            Root.localScale = Vector3.one * scale;
            if (Rig.Bones.Skin != null)
            {
                var skin = Rig.Bones.Skin;
                skin.updateWhenOffscreen = false;
                skin.skinnedMotionVectors = false;
                // Tails, necks and wings reach far out of the resting box.
                var b = skin.localBounds;
                float grow = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 0.8f;
                b.Expand(grow);
                skin.localBounds = b;
            }
            Object.SetActive(false);
        }

        protected abstract Rig MakeRig(float seed);

        /// <summary>Chooses what to do. dt is the time since the last thought.</summary>
        protected abstract void Think(float dt);
        /// <summary>Does it: moves the body and tells the rig how to look.</summary>
        protected abstract void Act(float dt);
        /// <summary>Puts the animal at its place in life. Called when it appears, never in view.</summary>
        public abstract void Arrive();
        /// <summary>A slow tick while nobody can see it.</summary>
        protected virtual void Elsewhere(float dt) { }
        /// <summary>Called when it leaves the island for now.</summary>
        public virtual void Depart() { }
        /// <summary>Another journey begins: forget everybody.</summary>
        public virtual void StartOver() => Fear = 0f;

        public void Tick(float dt)
        {
            Since += dt;
            if (Detail == Detail.Hidden)
            {
                if (Game.Mode == GameMode.Film) { _idle = 0f; return; } // the film is far away, not the animal: whoever walks beside the player is still there afterwards
                _idle += dt;
                if (_idle < 0.8f) return;
                Elsewhere(_idle);
                _idle = 0f;
                return;
            }
            _think -= dt;
            if (_think <= 0f)
            {
                float every = Detail == Detail.Full ? 0.1f : Detail == Detail.Near ? 0.2f : 0.45f;
                Think(every - _think);
                _think = every;
            }
            Act(dt);
            Root.SetPositionAndRotation(Position, Quaternion.Euler(0f, Yaw * Mathf.Rad2Deg, 0f));
            _owed += dt;
        }

        /// <summary>True when the body should be posed this frame. Distant ones take turns.</summary>
        public bool Pose()
        {
            if (Detail == Detail.Hidden || _owed <= 0f) return false;
            int every = Detail == Detail.Full ? 1 : Detail == Detail.Near ? 2 : 4;
            if (_placed && ++_skip < every) return false;
            _skip = 0;
            Rig.Place(Position, Yaw, Scale, Velocity, TurnRate, Mathf.Min(_owed, 0.12f));
            Dress(_owed);
            _owed = 0f;
            _placed = true;
            return true;
        }

        /// <summary>Last touches before the body is posed: blinking, a flick of an ear.</summary>
        protected virtual void Dress(float dt)
        {
            if (Detail == Detail.Far) return;
            Rig.Eyes.Step(dt);
            _flick -= dt;
            if (_flick > 0f) return;
            _flick = Rng.NextFloat(1.2f, 7f);
            Twitch();
        }

        protected virtual void Twitch() { }

        public void SetDetail(Detail to)
        {
            if (to == Detail) return;
            bool wasHidden = Detail == Detail.Hidden;
            Detail = to;
            if (to == Detail.Hidden) { Object.SetActive(false); return; }
            if (wasHidden)
            {
                Root.SetPositionAndRotation(Position, Quaternion.Euler(0f, Yaw * Mathf.Rad2Deg, 0f));
                Rig.Settle();
                _placed = false;
                HeardFrights = Senses.FrightCount;
                Object.SetActive(true);
            }
            var skin = Rig.Bones.Skin;
            if (skin == null) return;
            skin.quality = to == Detail.Full ? SkinQuality.Bone4 : SkinQuality.Bone2;
            skin.shadowCastingMode = to == Detail.Far ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // ---------------------------------------------------------------- shared habits

        /// <summary>True about this many times a second, whatever the thinking rate.</summary>
        protected bool Chance(float perSecond, float dt) => Rng.NextFloat() < perSecond * dt;

        /// <summary>When something last ran away from the player, before their eyes.</summary>
        public static float ScaredAt { get; private set; } = -100f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void NobodyScared() => ScaredAt = -100f;

        /// <summary>Lets fear rise while dread is above 1 and sink otherwise. Returns true in the moment it becomes too much.</summary>
        protected bool Frightened(float dread, float dt)
        {
            float heard = Senses.Heard(Position, ref HeardFrights, out _);
            if (heard > 0f) Fear += 0.5f + heard * Nerve;
            float before = Fear;
            // A sudden rush is answered at once, slow creeping gives time to hesitate.
            if (dread > 1f) Fear += dt * (0.9f + 3.5f * (dread - 1f)) * Nerve;
            else Fear -= dt * 0.22f;
            Fear = Mathf.Clamp(Fear, 0f, 1.4f);
            bool run = Fear >= 1f && (before < 1f || dread > 1f || heard > 0f);
            if (run && dread > 1f && Senses.InView(Position, 14f)) ScaredAt = Time.time;
            return run;
        }

        /// <summary>Writes an animal into the journal after it was in view, near enough, for two seconds.</summary>
        protected void Notice(string id, float within, float dt, float seconds = 2f)
        {
            if (Progress.Found(id)) return;
            _seen = Senses.InSight(Rig.ChestAt, within) ? _seen + dt : Mathf.Max(0f, _seen - dt * 0.5f);
            if (_seen >= seconds) Progress.Discover(id);
        }

        /// <summary>Pushes away from others of a group so nobody stands inside a friend.</summary>
        protected static Vector3 Spread(Animal me, System.Collections.Generic.IReadOnlyList<Animal> group, float room)
        {
            Vector3 push = Vector3.zero;
            for (int i = 0; i < group.Count; i++)
            {
                var o = group[i];
                if (o == me || !o.Present) continue;
                Vector3 d = me.Position - o.Position; d.y = 0f;
                float m = d.magnitude;
                if (m >= room) continue;
                push += m > 0.01f ? d * ((room - m) / (room * m)) : new Vector3(me.Nerve - 1f, 0f, 1f) * 0.1f;
            }
            return push;
        }

        /// <summary>Any direction along the ground.</summary>
        protected Vector3 Somewhere() { var v = Rng.NextFloat2Direction(); return new Vector3(v.x, 0f, v.y); }

        /// <summary>Makes room: nobody stands inside the player or in the way of one who is walking.</summary>
        protected Vector3 MakeWay(float room)
        {
            if (!Senses.There) return Vector3.zero;
            Vector3 off = Position - Senses.At;
            if (Mathf.Abs(off.y) > 1.6f) return Vector3.zero;
            off.y = 0f;
            float d = off.magnitude;
            Vector3 push = d < room && d > 0.01f ? off * ((room - d) / (room * d)) * 1.8f : Vector3.zero;
            if (Senses.Speed > 0.5f && d < 1.2f + Senses.Speed * 0.7f)
            {
                Vector3 way = new Vector3(Senses.Velocity.x, 0f, Senses.Velocity.z) / Senses.Speed, right = new Vector3(way.z, 0f, -way.x);
                float ahead = Vector3.Dot(off, way), side = Vector3.Dot(off, right), wide = room + 0.35f;
                if (ahead > 0f && Mathf.Abs(side) < wide) push += right * ((side < 0f ? -1f : 1f) * (1.3f - Mathf.Abs(side) / wide));
            }
            return push;
        }

        protected Vector3 AwayFromPlayer(float jitter = 0f)
        {
            Vector3 d = Position - Senses.At; d.y = 0f;
            d = d.sqrMagnitude > 1e-4f ? d.normalized : Feet.Forward;
            if (Senses.Speed > 1.5f) d = (d + 0.6f * new Vector3(Senses.Velocity.x, 0f, Senses.Velocity.z).normalized).normalized;
            float a = Rng.NextFloat(-jitter, jitter), s = Mathf.Sin(a), c = Mathf.Cos(a);
            return new Vector3(d.x * c + d.z * s, 0f, d.z * c - d.x * s);
        }

        /// <summary>Away from something that is not the player.</summary>
        protected Vector3 AwayFrom(Vector3 from, float jitter = 0f)
        {
            Vector3 d = Position - from; d.y = 0f;
            d = d.sqrMagnitude > 1e-4f ? d.normalized : Feet.Forward;
            float a = Rng.NextFloat(-jitter, jitter), s = Mathf.Sin(a), c = Mathf.Cos(a);
            return new Vector3(d.x * c + d.z * s, 0f, d.z * c - d.x * s);
        }

        /// <summary>A free place right beside the player, on the nearer side and not behind a wall.</summary>
        protected bool Beside(float gap, out Vector3 seat)
        {
            Vector3 way = new Vector3(Senses.Forward.x, 0f, Senses.Forward.z).normalized, right = new Vector3(way.z, 0f, -way.x);
            float near = Vector3.Dot(Position - Senses.At, right) < 0f ? -1f : 1f;
            for (int i = 0; i < 4; i++)
            {
                seat = Senses.At + right * (((i & 1) == 0 ? near : -near) * gap) + way * (i < 2 ? 0.2f : 0.9f);
                if (!Habitat.Free(seat.x, seat.z, Feet.Radius, Domain.Land)) continue;
                seat.y = Island.Height(seat.x, seat.z);
                Vector3 to = seat - Senses.At;
                if (Mathf.Abs(to.y) > 1f) continue;
                to.y = 0f;
                if (!Habitat.Wall(Senses.At + Vector3.up * 0.35f, to.normalized, to.magnitude + 0.2f, out _)) return true;
            }
            seat = default;
            return false;
        }

        protected float Pitch(float spread = 0.08f) => (1f + Rng.NextFloat(-spread, spread)) / Mathf.Sqrt(Scale);

        public virtual void Dispose()
        {
            Rig?.Dispose();
            if (Object != null) UnityEngine.Object.Destroy(Object);
        }
    }

    /// <summary>An animal on four legs.</summary>
    public abstract class Quadruped : Animal
    {
        protected readonly QuadrupedRig Body;
        protected Quadruped(string kind, string model, uint seed, float scale) : base(kind, model, seed, scale) => Body = (QuadrupedRig)Rig;
        protected override Rig MakeRig(float seed) => new QuadrupedRig(Root, Object.name, seed);
        protected override void Twitch() => Body.FlickEar(Rng.NextBool(), Rng.NextFloat(0.6f, 1.2f));

        /// <summary>Puts every wish back to "just standing there", so a state only names what is special about it.</summary>
        protected ref QuadPose Neutral()
        {
            ref QuadPose p = ref Body.Pose;
            p.Sit = p.Lie = p.Curl = p.Bow = p.Rear = p.Crouch = p.Graze = p.Paw = p.Scratch = p.Swim = 0f;
            p.LookWeight = p.HeadLift = p.HeadTilt = p.Ears = p.Tail = p.Wag = p.Lean = 0f;
            p.WagRate = 2f;
            p.Leap = Feet.Leap;
            p.Rise = Feet.Rise;
            p.Flat = Feet.Flat ? 1f : 0f;
            return ref p;
        }

        protected void LookAt(Vector3 point, float weight = 1f) { Body.Pose.Look = point; Body.Pose.LookWeight = weight; }
        protected void LookAtPlayer(float weight = 1f) => LookAt(Senses.At + Vector3.up * (Senses.Low ? 0.8f : 1.35f), weight);
    }

    /// <summary>A bird: on its feet it uses Feet, in the air it uses Wings.</summary>
    public abstract class Bird : Animal
    {
        protected readonly BirdRig Body;
        protected readonly Flight Wings = new Flight();
        protected bool Flying => Wings.Aloft;

        /// <summary>Busy on the ground, where a cat could creep up on it.</summary>
        public virtual bool Pecking => false;
        /// <summary>Something with claws is in the air. Up!</summary>
        public virtual void Alarm(Vector3 from) { }

        protected Bird(string kind, string model, uint seed, float scale) : base(kind, model, seed, scale) => Body = (BirdRig)Rig;
        protected override Rig MakeRig(float seed) => new BirdRig(Root, Object.name, seed);
        public override Vector3 Position => Wings.Aloft ? Wings.Position : Feet.Position;
        public override float Yaw => Wings.Aloft ? Wings.Yaw : Feet.Yaw;
        protected override Vector3 Velocity => Wings.Aloft ? Wings.Velocity : Feet.Velocity;
        protected override float TurnRate => Wings.Aloft ? Wings.TurnRate : Feet.TurnRate;
        protected override void Twitch() { if (!Flying) Body.FlickTail(Rng.NextFloat(0.4f, 1f)); }

        protected ref BirdPose Neutral()
        {
            ref BirdPose p = ref Body.Pose;
            p.Sit = p.Sleep = p.Peck = p.Preen = p.Swim = p.Dabble = p.Spread = p.Call = p.LookWeight = p.HeadTilt = p.HeadLift = 0f;
            p.Fly = Wings.Aloft ? 1f : 0f;
            p.Flap = Wings.Work; p.Flare = Wings.Flare; p.Pitch = Wings.Pitch; p.Bank = Wings.Bank;
            p.Leap = Wings.Aloft ? -1f : Feet.Leap;
            p.Rise = Feet.Rise;
            p.Flat = Feet.Flat ? 1f : 0f;
            return ref p;
        }

        protected void LookAt(Vector3 point, float weight = 1f) { Body.Pose.Look = point; Body.Pose.LookWeight = weight; }

        /// <summary>Up and away from where it stands.</summary>
        protected void TakeOff(Vector3 way, float up)
        {
            Wings.TakeOff(Feet.Position, Feet.Yaw, way * (Wings.Cruise * 0.35f) + Vector3.up * up);
        }

        /// <summary>Puts it on its feet somewhere, also out of the middle of a flight.</summary>
        protected void Set(Vector3 at, float yaw, bool onObject)
        {
            Wings.Stop();
            Feet.Put(at, yaw);
            if (onObject) Feet.StandOn(at);
        }

        /// <summary>Call in the step in which Wings.Touched is true: from now on the feet carry it.</summary>
        protected void Alight(bool onObject) => Set(Wings.Position, Wings.Yaw, onObject);
    }

    /// <summary>Frogs, crabs and turtles.</summary>
    public abstract class Small : Animal
    {
        protected readonly SmallRig Body;

        protected Small(string kind, uint seed, float scale) : base(kind, kind, seed, scale) => Body = (SmallRig)Rig;
        protected override Rig MakeRig(float seed) => new SmallRig(Root, Kind == "frog" ? RigKind.Frog : Kind == "crab" ? RigKind.Crab : RigKind.Turtle, seed);

        protected ref SmallPose Neutral()
        {
            ref SmallPose p = ref Body.Pose;
            p.Act = p.Busy = p.Hide = p.Swim = p.Pitch = p.Bank = p.LookWeight = 0f;
            p.Leap = Feet.Leap; p.Rise = Feet.Rise; p.Flat = 0f;
            return ref p;
        }

        protected void LookAt(Vector3 point, float weight = 1f) { Body.Pose.Look = point; Body.Pose.LookWeight = weight; }
    }
}
