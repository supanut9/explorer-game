using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Stillwind
{
    /// <summary>One dolphin: how it swims, breathes and leaps. Where it goes is the business of the pod, or of whoever holds its fin.
    /// The path comes first and the body follows it: nose, trunk and tail lie on the arc that was flown.</summary>
    public sealed class Dolphin : Animal
    {
        public enum Hop : byte { None, Dip, Climb, Air, Splash }

        const float Gravity = 9.4f;
        static readonly Vector3 s_Blowhole = new Vector3(0f, 0.185f, 0.60f), s_Brow = new Vector3(0f, 0.14f, 0.78f), s_FinFoot = new Vector3(0f, 0.27f, 0.03f);

        // ---------------------------------------------------------------- wishes, set every frame
        internal float WantYaw, WantSpeed = 3f, WantDepth = 1f, WantRoll, WantRear;
        /// <summary>Metres a second sideways or back, for keeping its place beside a swimmer.</summary>
        internal Vector3 Slide;
        /// <summary>1 turns like a free dolphin, more in a hurry.</summary>
        internal float Nimble = 1f;
        /// <summary>Shallower than this it does not go of its own will.</summary>
        internal float Need = 2f;
        internal Vector3 Gaze;
        internal float GazeWeight;
        /// <summary>Somebody holds on to the fin.</summary>
        internal bool Carries;
        /// <summary>Not in these waters at all.</summary>
        public bool Away = true;
        /// <summary>What goes along with the fin.</summary>
        internal DolphinRide Load;

        // ---------------------------------------------------------------- what it does right now
        public Hop Leaping { get; private set; }
        public float Speed => _go;
        public float Climb => _vy;
        public float Turn => _turn;
        public float Level => _level;
        /// <summary>Metres the middle of the body is under the surface, below 0 in the air.</summary>
        public float Depth => _level - _at.y;
        public Vector3 Way => SeaRoom.Way(_yaw);
        public Vector3 Flow => Way * _go + Slide + Vector3.up * _vy;
        public float Slope => _pitch;
        public float Lean => _roll;
        internal float SinceBreath => _breath;

        readonly DolphinSpray _spray;
        readonly DolphinRig _body;
        Vector3 _at;
        float _yaw, _turn, _go = 3f, _vy, _pitch, _roll, _rear, _beat = 0.4f, _phase, _level, _bend, _bendTo, _side, _look, _hop, _rise, _dip, _spin, _spun, _breath = 9f, _wake, _swell, _drip, _heave, _air, _tight, _leapYaw;
        bool _wantsAir, _dry;
        Quaternion _trunk = Quaternion.identity;

        internal Dolphin(DolphinSpray spray, uint seed, float scale) : base("dolphin", "dolphin", seed, scale)
        {
            _spray = spray;
            _body = (DolphinRig)Rig;
            _phase = Rng.NextFloat(0f, 6f);
        }

        protected override Rig MakeRig(float seed) => new DolphinRig(Root, seed);
        public override Vector3 Position => _at;
        public override float Yaw => _yaw;
        protected override Vector3 Velocity => Flow;
        protected override float TurnRate => _turn;
        public override float Importance => 3f;
        public override bool Concealed => Away;
        public override float Range => 150f;

        public override void Arrive() { }
        public override void StartOver() { base.StartOver(); Away = true; Carries = false; Leaping = Hop.None; }

        /// <summary>Puts it into the water somewhere out of sight.</summary>
        internal void Enter(Vector3 at, float yaw, float speed)
        {
            _at = at;
            _level = 0f;
            _yaw = WantYaw = yaw;
            _go = WantSpeed = speed;
            _vy = _turn = _pitch = _roll = _rear = _bend = _bendTo = _side = _tight = 0f;
            WantRoll = WantRear = GazeWeight = 0f;
            Slide = Vector3.zero;
            Leaping = Hop.None;
            _breath = 9f;
            _wantsAir = _dry = false;
            Away = false;
        }

        // ---------------------------------------------------------------- the way it goes

        /// <summary>Comes up for air as soon as it can.</summary>
        internal void Breathe() => _wantsAir = true;
        internal bool Airing => _wantsAir;

        /// <summary>Metres of open, deep water ahead in this direction.</summary>
        internal float Free(float yaw, float reach, float need, float top) => SeaRoom.Free(_at, yaw, reach, need, top, Boat);
        internal static Transform Boat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Boat = null;

        /// <summary>A leap, if there is room for one: a short dip, up through the surface, and down again nose first.</summary>
        /// <param name="height">How high the middle of the body rises above the water.</param>
        public bool Jump(float height, float dip = 1.1f, float spin = 0f)
        {
            if (Leaping != Hop.None) return false;
            _leapYaw = _yaw + _turn * 0.2f; // the arc is decided here, because nobody can turn in the air
            float up = Mathf.Sqrt(2f * Gravity * height), far = Mathf.Max(_go, 5f) * (0.75f + 2f * up / Gravity) + (Carries ? 11f : 4f); // and there is room for a curve after it
            if (Free(_leapYaw, far, 2.4f, height + 0.6f) < far * 0.98f) return false;
            _rise = up;
            _dip = Mathf.Min(dip, SeaRoom.Depth(_at.x, _at.z) - 0.8f);
            _spin = spin;
            _spun = 0f;
            Leaping = Hop.Dip;
            _hop = 0f;
            return true;
        }

        protected override void Think(float dt)
        {
            Notice("dolphins", 11f, dt, 0.7f);
        }

        protected override void Act(float dt)
        {
            if (dt <= 0f || Away || Carries && Leaping != Hop.None && Game.Mode == GameMode.Photo) return; // a leap waits for its picture
            if (WaterSurface.TryGet(new Vector3(_at.x, 0f, _at.z), out float level, out _)) _level = level;
            _breath += dt;
            Steer(dt);
            UpAndDown(dt);
            Hold(dt);
            Load?.Place(this, dt);
            Splash(dt);
        }

        void Steer(float dt)
        {
            bool air = Leaping == Hop.Air, leaps = air || Leaping == Hop.Dip || Leaping == Hop.Climb;
            _look -= dt;
            if (_look <= 0f)
            {
                _look = Carries ? 0.1f : 0.2f;
                float reach = 7f + _go * 1.45f, top = Carries ? 1.6f : 0.6f;
                _bendTo = SeaRoom.Bend(_at, WantYaw, reach, Need, top, ref _side, Boat);
                _tight = _bendTo == 0f && _side == 0f ? 0f : LifeMath.Soft(6f + _go * 0.9f, 3f, Free(_yaw, reach, Need, top));
            }
            _bend = Mathf.Lerp(_bend, _bendTo, LifeMath.Share(5f, dt));
            // Little water left ahead: it brakes and turns harder.
            float off = LifeMath.Wrap((leaps ? _leapYaw : WantYaw + _bend) - _yaw), most = 1.35f * Nimble * (1f + 0.9f * _tight);
            float turn = Mathf.Clamp(off * 2.5f, -most, most) * (air ? 0.25f : 1f);
            _turn = Mathf.Lerp(_turn, turn, LifeMath.Share(air ? 1.2f : 3.6f, dt));
            _yaw = LifeMath.Wrap(_yaw + _turn * dt);

            if (!air)
            {
                float want = WantSpeed * (1f - 0.22f * Mathf.Clamp01(Mathf.Abs(off) - 0.5f)) * (1f - 0.42f * _tight);
                if (Leaping == Hop.Climb || Leaping == Hop.Dip) want = Mathf.Max(want, 6.2f);
                _go = Mathf.Lerp(_go, want, LifeMath.Share(want > _go ? 1.9f : 1.1f + 1.6f * _tight, dt));
            }
            Vector3 step = (Way * _go + Slide) * dt;
            _at.x += step.x;
            _at.z += step.z;
            // Land pushes back, whatever happened before. With somebody on the fin it begins well before the ride would have to end.
            float deep = SeaRoom.Depth(_at.x, _at.z), firm = Carries ? 2.3f : 1.4f;
            if (deep < firm && !air) _at += SeaRoom.Down(_at) * (Mathf.Min(firm - deep, 1.5f) * 4f * dt);
        }

        void UpAndDown(float dt)
        {
            float depth = _level - _at.y, push, floor = Island.Height(_at.x, _at.z);
            float want = _wantsAir && Leaping == Hop.None ? Mathf.Min(WantDepth, 0.02f) : WantDepth;
            want = Mathf.Min(want, Mathf.Max(_level - floor - 0.65f, 0.1f));
            _hop += dt;
            switch (Leaping)
            {
                case Hop.Dip:
                    push = Mathf.Clamp((depth - _dip) * 30f - _vy * 7.5f, -24f, 24f);
                    if (depth > _dip * 0.82f || _hop > 0.55f) { Leaping = Hop.Climb; _hop = 0f; }
                    break;
                case Hop.Climb:
                    // Just the push that gives the wished speed at the surface.
                    push = Mathf.Clamp((_rise * _rise - _vy * _vy) / (2f * Mathf.Max(depth, 0.06f)), 0f, 42f);
                    if (depth < 0.04f && _vy > 0f || _hop > 1f) { Leaping = Hop.Air; _hop = 0f; Off(); }
                    break;
                case Hop.Air:
                    push = -Gravity;
                    if (_vy < 0f && depth > 0.02f) { Leaping = Hop.Splash; _hop = 0f; Down(); }
                    break;
                case Hop.Splash:
                    // With somebody on the fin it does not go deep, and it comes up at once.
                    push = Carries ? Mathf.Clamp((depth - want) * 9f - _vy * 5.5f, -9f, 30f) : Mathf.Clamp((depth - want) * 6f - _vy * 4.2f, -7f, 17f);
                    if (_hop > 0.6f) Leaping = Hop.None;
                    break;
                default:
                    push = Mathf.Clamp((depth - want) * 6f - _vy * 4.4f, -7f, 7f);
                    break;
            }
            float before = _vy;
            _vy += push * dt;
            if (Leaping == Hop.None)
            {
                float most = 0.3f + 0.55f * _go;
                _vy = Mathf.Clamp(_vy, -most, most);
            }
            _at.y += (before + _vy) * 0.5f * dt;
            float low = floor + 0.42f;
            if (_at.y < low) { _at.y = Mathf.Lerp(_at.y, low, LifeMath.Share(14f, dt)); _vy = Mathf.Max(_vy, 0f); }
        }

        // ---------------------------------------------------------------- the body on it

        void Hold(float dt)
        {
            bool air = Leaping == Hop.Air;
            // It looks a tenth of a second ahead, so that easing does not leave it behind the arc.
            float ahead = air ? _vy - Gravity * 0.1f : _vy, still = LifeMath.Soft(0.3f, 1.6f, _go);
            float slope = Mathf.Atan2(ahead, Mathf.Max(_go, 1.4f)) * still;
            _rear = Mathf.Lerp(_rear, WantRear, LifeMath.Share(2.6f, dt));
            _pitch = Mathf.Lerp(_pitch, slope + _rear, LifeMath.Share(10f, dt));
            float bank = Mathf.Clamp(-_turn * (0.08f + 0.048f * _go), -0.56f, 0.56f) * (air ? 0.4f : 1f) + (air ? 0f : WantRoll);
            _roll = Mathf.Lerp(_roll, bank, LifeMath.Share(3.4f, dt));
            if (_spin != 0f && air) _spun += dt * _spin * Mathf.PI * Gravity / Mathf.Max(_rise, 1f);
            else if (_spin != 0f && Leaping != Hop.Dip && Leaping != Hop.Climb) { _body.Unwind(_spin * Mathf.PI * 2f); _spin = _spun = 0f; }
            float round = _spin == 0f ? 0f : _spin * Mathf.PI * 2f * LifeMath.Soft(0.12f, 0.92f, Mathf.Clamp01(Mathf.Abs(_spun) / (2f * Mathf.PI)));

            float hard = Leaping == Hop.Climb ? 1.35f : air ? 0.32f : Mathf.Clamp(0.30f + 0.075f * _go + 0.10f * Mathf.Max(WantSpeed - _go, 0f), 0.28f, 1.05f);
            _beat = Mathf.Lerp(_beat, hard, LifeMath.Share(4.5f, dt));
            _phase = Mathf.Repeat(_phase + dt * Mathf.PI * 2f * (air ? 1.1f : 0.5f + 0.185f * _go + (Leaping == Hop.Climb ? 0.8f : 0f)), Mathf.PI * 200f);
            float soft = Carries ? 0.55f : 1f, bob = -0.05f * _beat * soft * Mathf.Sin(_phase - 1.4f);
            _heave = 0.035f * _beat * soft * Mathf.Cos(_phase - 1.2f);
            _trunk = Quaternion.AngleAxis((bob - _pitch) * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis((_roll + round) * Mathf.Rad2Deg, Vector3.forward);

            ref DolphinPose p = ref _body.Pose;
            p.Trunk = _trunk;
            p.Shift = new float3(0f, _heave, 0f);
            p.Slope = -_pitch;
            p.Roll = _roll + round;
            p.Speed = Mathf.Sqrt(_go * _go + _vy * _vy);
            p.Phase = _phase;
            p.Beat = _beat;
            p.Tuck = air ? 0.35f : LifeMath.Soft(2.5f, 7f, _go);
            p.LookYaw = p.LookPitch = 0f;
            if (GazeWeight > 0.01f)
            {
                Vector3 to = Quaternion.Inverse(Trunk) * (Gaze - World(new Vector3(0f, 0f, 0.6f)));
                p.LookYaw = Mathf.Clamp(Mathf.Atan2(to.x, Mathf.Max(to.z, 0.2f)), -0.5f, 0.5f) * GazeWeight;
                p.LookPitch = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude), -0.4f, 0.4f) * GazeWeight;
            }
        }

        /// <summary>How the trunk is turned in the world.</summary>
        public Quaternion Trunk => Quaternion.AngleAxis(_yaw * Mathf.Rad2Deg, Vector3.up) * _trunk;

        /// <summary>Where a point of the trunk is in the world, from its place in the resting model.</summary>
        public Vector3 World(Vector3 model)
        {
            Vector3 pivot = _body.Pivot;
            return _at + Quaternion.AngleAxis(_yaw * Mathf.Rad2Deg, Vector3.up) * ((pivot + Vector3.up * _heave + _trunk * (model - pivot)) * Scale);
        }

        // ---------------------------------------------------------------- what the water makes of it

        void Off()
        {
            Vector3 p = new Vector3(_at.x, _level, _at.z) + Way * 0.4f;
            Fx.Ripple(p, 0.7f, 0.8f);
            _spray.Burst(p, Flow, 0.6f);
            Sfx.Play("splash_small", p, 0.9f, Pitch() * 0.85f, 55f);
            _drip = 0f;
        }

        void Down()
        {
            Vector3 p = new Vector3(_at.x, _level, _at.z) + Way * 0.45f;
            Fx.Ripple(p, 1.0f, 1.2f);
            _spray.Burst(p, Flow, 1f);
            Sfx.Play("splash_big", p, 0.85f, Pitch() * 1.05f, 75f);
        }

        void Splash(float dt)
        {
            Vector3 brow = World(s_Brow);
            float over = brow.y - _level;
            bool air = Leaping == Hop.Air;
            // The head breaks the surface, and it breathes out.
            if (over > 0.02f && !_dry)
            {
                _dry = true;
                if (!air && _go > 1.6f)
                {
                    Vector3 p = new Vector3(brow.x, _level, brow.z);
                    Fx.Ripple(p, 0.5f, 0.9f);
                    _spray.Cut(p, Way, Flow, Mathf.Clamp01(_go / 9f));
                }
            }
            else if (over < -0.08f) _dry = false;
            Vector3 hole = World(s_Blowhole);
            if (hole.y - _level > 0.015f && (_wantsAir && _breath > 1.5f || Carries && _breath > 5.5f))
            {
                _breath = 0f;
                _wantsAir = false;
                Vector3 up = Trunk * new Vector3(0f, 1f, 0.12f);
                _spray.Blow(hole, up, Flow, Carries ? 0.75f : 1f + 0.8f * LifeMath.Soft(12f, 40f, Distance));
                Sfx.Play("dolphin_blow", hole, 0.75f, Pitch(), 85f);
            }

            if (air)
            {
                _drip -= dt;
                while (_drip <= 0f)
                {
                    _drip += _hop < 0.7f ? 0.012f : 0.03f;
                    Vector3 on = new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(-0.22f, 0.02f), Random.Range(-0.95f, 0.75f));
                    _spray.Drop(World(on), Flow * 0.72f + Random.insideUnitSphere * 0.5f, Random.Range(0.02f, 0.055f));
                }
                return;
            }

            // What it takes along from above comes up again behind it.
            _air -= dt;
            float deep = Depth;
            if (_air <= 0f && deep > 0.22f && Distance < 45f && (_go > 3.2f || Leaping != Hop.None))
            {
                bool fresh = Leaping == Hop.Splash;
                _air = fresh ? 0.03f : 0.07f;
                _spray.Bubbles(World(new Vector3(0f, 0f, fresh ? -0.2f : -1.05f)), Flow, fresh ? 5 : 1, fresh ? 0.42f : 0.12f);
            }

            // A back that is out of the water leaves a line on it.
            Vector3 fin = World(s_FinFoot);
            if (fin.y < _level - 0.03f || _go < 0.8f) return;
            float strong = Mathf.Clamp01(_go / 8f);
            Vector3 q = new Vector3(fin.x, _level, fin.z);
            _swell -= _go * dt;
            if (_swell <= 0f) { _swell = Distance < 12f ? 0.32f : 1.7f; if (Distance < 34f) Fx.Ripple(q, 0.42f + 0.2f * strong, 0.30f + 0.50f * strong); }
            // Evenly along the way, however many pictures a second there are.
            _wake = Mathf.Max(_wake - _go * dt, -1f);
            for (; _wake <= 0f; _wake += Carries ? 0.10f : 0.22f)
                if (_go > 3.5f) _spray.Foam(q + Way * (_wake - 0.9f * Scale), Flow, strong);
        }
    }
}
