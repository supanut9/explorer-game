using UnityEngine;

namespace Stillwind
{
    /// <summary>Three dolphins of the open sea. Whoever swims or rows out over deep water is found after a little while: backs and
    /// breath far off, then they are there, dive under, look, talk. One of them shows its fin to a swimmer. They stay a while and
    /// leave with a last leap. Close to the shore, on the lake and on land nobody ever pays for them.</summary>
    public sealed class DolphinPod : Haunts
    {
        public enum Mood { Gone, Coming, Playing, Riding, Leaving }
        enum Task { Pass, Round, Under, Peek, Offer, Carry, Escort, Bow, Cross, Go }
        enum Guest { None, Swimmer, Boat }

        struct Mind
        {
            public Task Task;
            public float Time, Air, Hop, Lane, Radius, Way, Deep, Next, Late;
            public Vector3 To;
            public bool Leapt;
        }

        const float Deep = 3.4f;

        readonly DolphinSpray _spray;
        readonly DolphinRide _ride;
        readonly Dolphin[] _pod = new Dolphin[3];
        readonly Mind[] _mind = new Mind[3];

        Guest _guest;
        Transform _under;
        bool _boat, _open;
        float _look, _wait, _patience, _rest, _stay, _shallow, _time, _offerIn, _offerFor, _offerYaw, _offerSide, _voice;
        int _friend, _step;
        Vector3 _from;

        public Mood Now { get; private set; }
        public DolphinRide Ride => _ride;
        internal DolphinSpray Water => _spray;
        public Dolphin Friend => _pod[_friend];
        public int Count => _pod[0] != null ? _pod.Length : 0;
        public Dolphin Member(int i) => _pod[i];
        public bool Offering => _mind[_friend].Task == Task.Offer && _step > 0;

        public DolphinPod(Transform home, uint seed) : base(seed, 60f)
        {
            _spray = new DolphinSpray(home);
            for (int i = 0; i < _pod.Length; i++)
            {
                var d = new Dolphin(_spray, seed + 1u + (uint)i, i == 0 ? 1.04f : i == 1 ? 0.96f : 0.88f);
                if (!d.Exists) { _pod[0] = null; return; }
                _pod[i] = d;
                All.Add(d);
            }
            _ride = DolphinRide.Make(home, this);
            Forget();
        }

        public void Dispose() => _spray.Dispose();

        public override void StartOver() => Forget();

        void Forget()
        {
            Now = Mood.Gone;
            foreach (var d in _pod) if (d != null) d.StartOver();
            _wait = _rest = _shallow = _time = 0f;
            _patience = Rng.NextFloat(8f, 12.5f);
            _ride.Show(false);
            _spray.Clear();
        }

        // ---------------------------------------------------------------- the day of a dolphin

        public override void Step(float dt)
        {
            if (_pod[0] == null || dt <= 0f || !Island.Ready) return;
            _look -= dt;
            if (_look <= 0f) { _look = 0.25f; LookOut(); }
            _time += dt;
            _voice -= dt;
            Dolphin.Boat = _under;
            switch (Now)
            {
                case Mood.Gone:
                    _rest -= dt;
                    _wait = _open ? _wait + dt * (1f + 1.2f * SeaRoom.Outside(Senses.At)) : Mathf.Max(0f, _wait - dt * 0.6f);
                    if (_wait > _patience && _rest <= 0f) Come();
                    return;
                case Mood.Coming:
                    if (Nearest() < 12f || _time > 14f) { Now = Mood.Playing; _time = 0f; _stay = Rng.NextFloat(130f, 170f); _offerIn = Rng.NextFloat(3.5f, 5f); }
                    break;
                case Mood.Playing:
                    _stay -= dt;
                    Offer(dt);
                    if (_stay <= 0f && _mind[_friend].Task != Task.Offer) Part(); // not while a fin is held out
                    break;
                case Mood.Riding:
                    if (!_ride.Ridden) Released();
                    break;
                case Mood.Leaving:
                    if (AllAway()) { Now = Mood.Gone; _wait = 0f; _rest = 75f; _patience = Rng.NextFloat(4f, 7f); return; }
                    break;
            }
            _shallow = _open || Now == Mood.Riding ? 0f : _shallow + dt;
            if (_shallow > 8f && Now != Mood.Leaving) Part();
            for (int i = 0; i < _pod.Length; i++) if (!_pod[i].Away) Guide(i, dt);
            _ride.Follow(Now == Mood.Riding || Ready, Friend);
        }

        // Who is out here, and is it deep enough for us?
        void LookOut()
        {
            Transform under = Mount.Under;
            if (under != _under) { _under = under; _boat = under != null && under.TryGetComponent<Rowboat>(out _); }
            _guest = !Senses.There ? Guest.None : _under == null ? Senses.Swimming ? Guest.Swimmer : _guest == Guest.Swimmer && Senses.Airborne ? Guest.Swimmer : Guest.None : _boat ? Guest.Boat : Guest.None;
            _open = false;
            if (_guest == Guest.None || !SeaRoom.Open(Senses.At, 14f, Deep)) return;
            Island.WaterLevel(Senses.At.x, Senses.At.z, out var kind);
            _open = kind == WaterKind.Sea;
        }

        float Nearest()
        {
            float best = 999f;
            foreach (var d in _pod) if (!d.Away) best = Mathf.Min(best, Senses.Distance(d.Position));
            return best;
        }

        bool AllAway() { foreach (var d in _pod) if (!d.Away) return false; return true; }

        Vector3 Host { get { Vector3 p = Senses.At; p.y = 0f; return p; } }
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        static Vector3 Right(Vector3 way) => new Vector3(way.z, 0f, -way.x);
        float Eager => Progress.AllAwake ? 0.6f : 1f;

        // Out of the haze, in front of whoever is waiting, a little to one side so that their own head does not hide it.
        void Come()
        {
            float view = SeaRoom.Yaw(Senses.EyeForward) + (Rng.NextBool() ? 0.25f : -0.25f), far = Mathf.Lerp(48f, 27f, Weather.Fog), best = 0f, yaw = view;
            for (int i = 0; i < 13; i++)
            {
                float a = view + (i + 1) / 2 * 0.24f * ((i & 1) == 0 ? 1f : -1f), free = SeaRoom.Free(Host, a, far, 3f, 0.6f, _under);
                if (free <= best + 2f) continue;
                best = free; yaw = a;
                if (free >= far * 0.98f) break;
            }
            if (best < 20f) { _wait = _patience - 2f; return; }
            Vector3 way = SeaRoom.Way(yaw), right = Right(way);
            _from = -way;
            for (int i = 0; i < _pod.Length; i++)
            {
                float lane = i == 0 ? 0f : i == 1 ? 3.6f : -3.2f;
                _pod[i].Enter(Host + way * (best + (i == 0 ? 0f : i == 1 ? 2.5f : 6f)) + right * (lane * 1.3f) + Vector3.down * 1.9f, SeaRoom.Yaw(-way), 6f);
                Set(i, Task.Pass);
                ref Mind m = ref _mind[i];
                m.Lane = lane * 1.5f;
                m.Air = 0.2f + 0.75f * i;
                m.Hop = Rng.NextFloat(4f, 9f);
            }
            _friend = 0;
            Now = Mood.Coming;
            _time = 0f;
            _voice = 2.2f;
        }

        /// <summary>Time to go. One last leap, farther out.</summary>
        void Part()
        {
            Now = Mood.Leaving;
            _ride.Show(false);
            _time = 0f;
            Vector3 at = Host;
            float best = 0f, yaw = SeaRoom.Yaw(at);
            float view = _guest == Guest.None ? SeaRoom.Yaw(at) : SeaRoom.Yaw(Senses.EyeForward);
            for (int i = 0; i < 12; i++)
            {
                float a = view + (i + 1) / 2 * 0.52f * ((i & 1) == 0 ? 1f : -1f), free = SeaRoom.Free(Friend.Position, a, 60f, 3f, 0.6f, _under);
                if (free <= best + 4f) continue;
                best = free; yaw = a;
                if (free >= 59f) break;
            }
            for (int i = 0; i < _pod.Length; i++)
            {
                Set(i, Task.Go);
                _mind[i].Lane = yaw + (i - 1) * 0.10f;
                _mind[i].Late = 0.35f * i;
            }
            Say("dolphin_whistle", Friend, 0.6f, 60f);
        }

        void Set(int i, Task task)
        {
            ref Mind m = ref _mind[i];
            m.Task = task;
            m.Time = 0f;
            m.Leapt = false;
            m.Next = Rng.NextFloat(5f, 9f);
            m.Way = Rng.NextBool() ? 1f : -1f;
            m.Radius = Rng.NextFloat(4.5f, 8f);
            m.Deep = Rng.NextFloat(0.6f, 1.5f);
            Dolphin d = _pod[i];
            d.WantRoll = d.WantRear = d.GazeWeight = 0f;
            d.Slide = Vector3.zero;
            d.Nimble = 1f;
            d.Need = 2f;
            d.Carries = task == Task.Carry;
        }

        // ---------------------------------------------------------------- the fin

        bool Ready => Offering && _step > 1;

        void Offer(float dt)
        {
            if (_guest != Guest.Swimmer) { if (_mind[_friend].Task == Task.Offer) Set(_friend, Task.Round); return; }
            if (_mind[_friend].Task == Task.Offer)
            {
                _offerFor -= dt;
                if (_offerFor > 0f || Senses.Distance(Friend.Position) < 2.6f && _offerFor > -12f && _step > 1) return; // nobody swims off when a hand comes near
                Set(_friend, Task.Under);
                _offerIn = Rng.NextFloat(6f, 8f);
                return;
            }
            _offerIn -= dt;
            if (_offerIn > 0f || !_open) return;
            // The one that is nearest comes alongside, on its own side, looking the way the player looks.
            float best = 999f;
            for (int i = 0; i < _pod.Length; i++)
            {
                float far = Senses.Distance(_pod[i].Position) + (_pod[i].Leaping != Dolphin.Hop.None ? 20f : 0f) + (i == 0 ? 0f : 3f);
                if (far < best) { best = far; _friend = i; }
            }
            Vector3 look = Flat(Senses.EyeForward).normalized;
            _offerSide = Vector3.Dot(Friend.Position - Host, Right(look)) < 0f ? -1f : 1f;
            _offerYaw = SeaRoom.Yaw(look) - _offerSide * 0.18f;
            Set(_friend, Task.Offer);
            _step = 0;
            _offerFor = 27f;
        }

        void Alongside(Dolphin d, ref Mind m, float dt)
        {
            Vector3 way = SeaRoom.Way(_offerYaw), right = Right(way), spot = Host + right * (_offerSide * 1.15f) + way * 0.45f;
            Vector3 off = Flat(spot - d.Position);
            float along = Vector3.Dot(off, way), across = Vector3.Dot(off, right);
            d.Need = 1.8f;
            if (_step == 0)
            {
                // First a place behind, under water.
                Vector3 start = spot - way * 5.5f + right * (_offerSide * 0.8f);
                Toward(d, start, Mathf.Clamp(Flat(start - d.Position).magnitude * 1.2f, 2.5f, 5.5f), 1.7f);
                d.Nimble = 1.7f;
                if (Flat(start - d.Position).magnitude < 2.4f && along > 1.5f || m.Time > 6f) { _step = 1; m.Time = 0f; }
                return;
            }
            Vector3 host = Flat(Senses.Velocity);
            float still = Mathf.Clamp01(1f - Mathf.Abs(along) / 3f), swims = Mathf.Clamp(Vector3.Dot(host, d.Way), 0f, 3f);
            if (_step == 1)
            {
                d.WantYaw = _offerYaw + Mathf.Clamp(across * 0.32f, -0.7f, 0.7f) * Mathf.Clamp01(along * 0.5f);
                d.WantSpeed = swims + Mathf.Clamp(along * 0.85f, 0.35f, 4.2f); // it comes from behind, and the swimmer may be on their way
                d.Nimble = 1.6f;
                d.WantDepth = Mathf.Lerp(0.9f, 0.10f, LifeMath.Soft(4.5f, 1.5f, Mathf.Abs(along)));
                d.Slide = Vector3.Lerp(d.Slide, right * Mathf.Clamp(across * 0.7f, -0.7f, 0.7f) * still, LifeMath.Share(3f, dt));
                if (along < 0.6f && Mathf.Abs(across) < 0.8f) { _step = 2; m.Time = 0f; d.Breathe(); Say("dolphin_whistle", d, 0.5f, 40f); }
                else if (along < -2.5f || m.Time > 9f) { _step = 0; m.Time = 0f; }
            }
            else
            {
                // Here is the fin. It keeps its place beside the swimmer and turns with them, slowly.
                float far = Flat(Host - d.Position).magnitude;
                if (host.magnitude > 1f && far > 1.4f) _offerYaw = LifeMath.Wrap(_offerYaw + Mathf.Clamp(LifeMath.Wrap(SeaRoom.Yaw(host) - _offerYaw), -0.5f, 0.5f) * dt);
                d.WantYaw = _offerYaw;
                d.WantSpeed = swims + Mathf.Clamp(along * 0.6f, -0.2f, 1.6f);
                d.WantDepth = 0.09f;
                Vector3 pull = far < 2.1f ? right * (Mathf.Abs(across) > 0.35f && Vector3.Dot(d.Position - Host, right) * _offerSide < 0.75f ? across * 0.8f : 0f) : right * (across * 0.6f) + way * Mathf.Min(along * 0.5f, 0f);
                d.Slide = Vector3.Lerp(d.Slide, Vector3.ClampMagnitude(pull, 0.75f), LifeMath.Share(2.5f, dt));
                if (far > 6f) { _step = m.Time > 1f ? 0 : 1; m.Time = 0f; }
            }
            // It leans over a little, so that the fin points to the hand, and has an eye on them.
            d.WantRoll = Mathf.MoveTowards(d.WantRoll, _step == 2 ? _offerSide * 0.16f : 0f, dt * 0.4f);
            d.GazeWeight = Mathf.MoveTowards(d.GazeWeight, 0.9f, dt * 2f);
            d.Gaze = Senses.At + Vector3.up * 1.2f;
            if (_step == 2 && _voice <= 0f) Say(Rng.NextFloat() < 0.7f ? "dolphin_click" : "dolphin_whistle", d, 0.5f, 30f);
        }

        /// <summary>A hand is on the fin.</summary>
        internal void Taken()
        {
            Now = Mood.Riding;
            for (int i = 0, lane = 0; i < _pod.Length; i++)
            {
                Set(i, i == _friend ? Task.Carry : Task.Escort);
                if (i == _friend) continue;
                _mind[i].Lane = lane++ == 0 ? 1f : -1f;
                _mind[i].Hop = Rng.NextFloat(3f, 5f) + 2.5f * lane;
                _mind[i].Air = Rng.NextFloat(1f, 3f);
            }
            Say("dolphin_whistle", Friend, 0.7f, 60f);
        }

        void Released()
        {
            Now = Mood.Playing;
            _stay = Mathf.Max(_stay, Rng.NextFloat(28f, 42f));
            _offerIn = Rng.NextFloat(9f, 13f);
            for (int i = 0; i < _pod.Length; i++) Set(i, Task.Round);
            _mind[_friend].Hop = 2.5f;
            Say("dolphin_whistle", Friend, 0.6f, 50f);
        }

        /// <summary>The one with the rider has leapt: the others cannot let that stand.</summary>
        internal void Leapt()
        {
            for (int i = 0; i < _pod.Length; i++)
                if (i != _friend && _mind[i].Task == Task.Escort && Rng.NextFloat() < 0.75f) _mind[i].Hop = Mathf.Min(_mind[i].Hop, Rng.NextFloat(0.18f, 0.6f));
        }

        // ---------------------------------------------------------------- where everybody goes

        static void Toward(Dolphin d, Vector3 to, float speed, float depth)
        {
            Vector3 way = Flat(to - d.Position);
            if (way.sqrMagnitude > 0.2f) d.WantYaw = SeaRoom.Yaw(way);
            d.WantSpeed = speed;
            d.WantDepth = depth;
        }

        void Guide(int i, float dt)
        {
            Dolphin d = _pod[i];
            ref Mind m = ref _mind[i];
            m.Time += dt;
            m.Air -= dt;
            m.Hop -= dt;
            Vector3 host = Host, off = Flat(d.Position - host);
            float far = off.magnitude;
            switch (m.Task)
            {
                case Task.Pass:
                {
                    // Straight here, a lane for each, backs and breath one after the other.
                    Vector3 to = host + Right(_from) * m.Lane + _from * 9f;
                    Toward(d, to, 6.6f, 0.75f);
                    if (m.Air <= 0f) { d.Breathe(); m.Air = Rng.NextFloat(2.4f, 3.4f); }
                    if (i == 1 && !m.Leapt && m.Time > 1.7f && far > 17f) m.Leapt = d.Jump(2f, 1f); // here we are!
                    if (far < 11f || m.Time > 13f) { Set(i, i == _friend && far < 15f && _guest == Guest.Swimmer ? Task.Under : Task.Round); m.Air = 2f + i; }
                    if (_voice <= 0f && far < 40f) Say("dolphin_whistle", d, 0.55f, 75f);
                    break;
                }
                case Task.Under:
                {
                    // Below the feet and out on the other side.
                    if (m.Time <= dt) { m.To = host - off.normalized * 9f; m.Deep = 2.9f; }
                    Toward(d, m.To, 4.6f, far < 9f && Vector3.Dot(off, m.To - host) < 6f ? 3.1f : 1.4f);
                    d.Nimble = 1.3f;
                    if (far < 5f) Look(d, 0.55f, dt);
                    if (Flat(m.To - d.Position).magnitude < 2.5f || m.Time > 6f) { Set(i, Task.Round); m.Air = 0.3f; }
                    break;
                }
                case Task.Round:
                    Circle(i, d, ref m, host, off, far, dt);
                    break;
                case Task.Peek:
                {
                    // Upright in the water, head out: who are you?
                    Vector3 front = host + Flat(Senses.EyeForward).normalized * 3.4f + Right(Flat(Senses.EyeForward).normalized) * m.Lane;
                    float gap = Flat(front - d.Position).magnitude;
                    bool there = gap < 1.7f || m.Next < 0f;
                    if (there && m.Next > 0f) { m.Next = -1f; m.Time = 0f; Say("dolphin_click", d, 0.7f, 30f); }
                    if (!there) Toward(d, front, Mathf.Clamp(gap * 0.9f, 0.8f, 4f), 0.9f);
                    else { d.WantYaw = SeaRoom.Yaw(-off); d.WantSpeed = 0.15f; d.WantDepth = 0.17f + 0.05f * Mathf.Sin(m.Time * 2.6f); d.WantRear = 1.12f; d.Slide = Vector3.zero; }
                    d.Nimble = 1.5f;
                    Look(d, 0f, dt);
                    if (m.Time > (there ? 4.2f : 7f)) { Set(i, Task.Round); m.Air = 1.5f; }
                    break;
                }
                case Task.Offer:
                    Alongside(d, ref m, dt);
                    break;
                case Task.Carry:
                    break; // whoever holds the fin decides
                case Task.Escort:
                {
                    Dolphin f = Friend;
                    Vector3 right = Right(f.Way), at = f.Position + right * (m.Lane * (3.7f + 0.8f * Mathf.Sin(_time * 0.43f + i * 2f))) + f.Way * (1.4f + 1.7f * Mathf.Sin(_time * 0.31f + i * 2.6f));
                    Vector3 to = Flat(at - d.Position);
                    float along = Vector3.Dot(to, f.Way), across = Vector3.Dot(to, right);
                    d.WantYaw = f.Yaw + f.Turn * 0.35f + Mathf.Clamp(across * 0.16f, -0.75f, 0.75f);
                    d.WantSpeed = Mathf.Clamp(f.Speed + along * 0.7f, 2f, 13.5f);
                    d.WantDepth = 0.45f + 0.30f * Mathf.Sin(_time * 0.9f + i * 1.7f);
                    d.Nimble = 1.7f;
                    if (m.Air <= 0f) { d.Breathe(); m.Air = Rng.NextFloat(3.5f, 6.5f); }
                    if (m.Hop <= 0f && d.Leaping == Dolphin.Hop.None)
                    {
                        bool up = Mathf.Abs(across) < 3.5f && d.Jump(Rng.NextFloat(1.4f, 2.3f), 1.0f, Rng.NextFloat() < 0.2f ? m.Lane : 0f);
                        m.Hop = up ? Rng.NextFloat(4.5f, 8.5f) * Eager : 0.6f;
                    }
                    if (_voice <= 0f) Say(Rng.NextFloat() < 0.6f ? "dolphin_whistle" : "dolphin_click", d, 0.5f, 45f);
                    break;
                }
                case Task.Bow:
                case Task.Cross:
                    Boat(i, d, ref m, dt);
                    break;
                case Task.Go:
                {
                    if (m.Time < m.Late) break;
                    d.WantYaw = m.Lane;
                    d.WantSpeed = 7.2f;
                    d.WantDepth = m.Leapt ? 3.6f : 0.8f;
                    if (!m.Leapt && m.Air <= 0f) { d.Breathe(); m.Air = Rng.NextFloat(3f, 4f); }
                    if (!m.Leapt && far > 30f && d.Leaping == Dolphin.Hop.None && (d.Jump(2.1f) || far > 55f)) { m.Leapt = true; m.Time = 10f; }
                    if (m.Leapt && d.Leaping == Dolphin.Hop.None && m.Time > 13.5f || far > 110f || m.Time > 24f) d.Away = true;
                    break;
                }
            }
            if (_guest == Guest.Boat && _under != null) Hull(d, dt);
            else if (m.Task != Task.Offer && m.Task != Task.Peek && m.Task != Task.Carry) d.Slide = Vector3.Lerp(d.Slide, Vector3.zero, LifeMath.Share(3f, dt));
            if (_guest == Guest.Boat && (m.Task == Task.Round || m.Task == Task.Peek) && Now == Mood.Playing && Senses.Speed > 0.7f) Set(i, i == 2 ? Task.Cross : Task.Bow);
        }

        // Around the boat or below it, never through it.
        void Hull(Dolphin d, float dt)
        {
            Vector3 way = Flat(_under.forward).normalized, right = Right(way), off = Flat(d.Position - _under.position);
            float across = Vector3.Dot(off, right), beside = Mathf.Abs(across);
            bool near = beside < 1.6f && Mathf.Abs(Vector3.Dot(off, way)) < 3f;
            d.Slide = Vector3.Lerp(d.Slide, near ? right * ((across < 0f ? -2.6f : 2.6f) * (1.6f - beside)) : Vector3.zero, LifeMath.Share(6f, dt));
            if (near && beside < 1.2f) { d.WantDepth = Mathf.Max(d.WantDepth, 1.7f); d.WantRoll = 0f; }
        }

        void Look(Dolphin d, float lean, float dt)
        {
            Vector3 to = Senses.At - d.Position;
            float side = Vector3.Dot(to, Right(d.Way)) < 0f ? 1f : -1f;
            // On its side, one eye up: that is how a dolphin looks at somebody above.
            d.WantRoll = Mathf.MoveTowards(d.WantRoll, side * lean, dt * 1.4f);
            d.Gaze = Senses.At + Vector3.up * 1.1f;
            d.GazeWeight = Mathf.MoveTowards(d.GazeWeight, 1f, dt * 2f);
        }

        void Circle(int i, Dolphin d, ref Mind m, Vector3 host, Vector3 off, float far, float dt)
        {
            float around = SeaRoom.Yaw(off) + m.Way * Mathf.Lerp(1.25f, 0.55f, Mathf.Clamp01((far - m.Radius) / 6f));
            Toward(d, host + SeaRoom.Way(around) * m.Radius, 3.4f + 0.9f * Mathf.Sin(m.Time * 0.4f + i) + Mathf.Clamp(far - 14f, 0f, 3f), m.Deep + 0.35f * Mathf.Sin(m.Time * 0.7f));
            if (far < 5.5f) Look(d, 0.75f, dt);
            else { d.WantRoll = Mathf.MoveTowards(d.WantRoll, 0f, dt); d.GazeWeight = Mathf.MoveTowards(d.GazeWeight, 0f, dt); }
            if (m.Air <= 0f) { d.Breathe(); m.Air = Rng.NextFloat(4.5f, 8f); }
            if (_voice <= 0f) Say(Rng.NextFloat() < 0.5f ? "dolphin_whistle" : "dolphin_click", d, 0.5f, 40f);
            if (Now != Mood.Playing) return;
            // Not on top of anybody, and not away from them so that nobody sees it.
            if (m.Hop <= 0f && far > 5f && Vector3.Dot(d.Way, -off) < 2f)
            {
                m.Hop = d.Jump(Rng.NextFloat(1.5f, 2.4f), 1.2f, Rng.NextFloat() < 0.25f ? m.Way : 0f) ? Rng.NextFloat(9f, 16f) * Eager : 0.7f;
                return;
            }
            m.Next -= dt;
            if (m.Next > 0f) return;
            float roll = Rng.NextFloat();
            bool peeking = false;
            for (int k = 0; k < _mind.Length; k++) peeking |= _mind[k].Task == Task.Peek;
            if (roll < 0.42f && _guest == Guest.Swimmer) Set(i, Task.Under);
            else if (roll < 0.75f && !peeking) { float lane = m.Way * 0.8f; Set(i, Task.Peek); m.Lane = lane; }
            else { m.Way = -m.Way; m.Next = Rng.NextFloat(5f, 9f); m.Radius = Rng.NextFloat(4.5f, 8f); m.Deep = Rng.NextFloat(0.5f, 1.7f); }
        }

        // At the bow of the rowing boat, and now and then right across in front of it.
        void Boat(int i, Dolphin d, ref Mind m, float dt)
        {
            if (_guest != Guest.Boat || _under == null) { Set(i, Task.Round); return; }
            Vector3 way = Flat(_under.forward).normalized, right = Right(way), boat = Flat(_under.position), off = Flat(d.Position - boat);
            float speed = Mathf.Max(Vector3.Dot(Flat(Senses.Velocity), way), 0f), along = Vector3.Dot(off, way), across = Vector3.Dot(off, right);
            if (speed < 0.35f && m.Time > 4f) { Set(i, Task.Round); return; }
            d.Nimble = 1.5f;
            if (m.Task == Task.Bow)
            {
                float lane = i == 0 ? 1f : -1f, want = lane * (1.75f + 0.5f * Mathf.Sin(_time * 0.6f + i)), ahead = 3.3f + 0.9f * Mathf.Sin(_time * 0.45f + i * 2f);
                float fore = ahead - along;
                if (along < 1.5f && Mathf.Abs(across) < 2.6f) want = lane * 3.2f; // around the hull, not through it
                d.WantYaw = SeaRoom.Yaw(way) + Mathf.Clamp((want - across) * 0.38f, -1f, 1f) * (fore > -1.5f ? 1f : 0.4f);
                d.WantSpeed = Mathf.Clamp(speed + fore * 0.75f, 0.7f, 7.5f);
                d.WantDepth = 0.34f + 0.26f * Mathf.Sin(_time * 0.8f + i * 2.3f);
                if (fore < 1.5f && m.Air <= 0f) { d.Breathe(); m.Air = Rng.NextFloat(3.2f, 5.5f); }
                if (fore > -1.5f && fore < 2f) Look(d, 0.35f, dt);
                if (_voice <= 0f) Say(Rng.NextFloat() < 0.6f ? "dolphin_whistle" : "dolphin_click", d, 0.5f, 40f);
                return;
            }
            // Out to one side, turn, across the bow in a leap, and the same from the other side.
            float front = 6.5f + speed * 1.6f;
            if (!m.Leapt)
            {
                Vector3 start = boat + way * (front + 0.5f) + right * (m.Way * 13.5f);
                Toward(d, start, 6.4f, 1.3f);
                if (Mathf.Abs(across - m.Way * 13.5f) < 3f && Mathf.Abs(along - front) < 4f || m.Time > 9f) { m.Leapt = true; m.Time = 0f; }
                return;
            }
            Toward(d, boat + way * (front + speed * 0.8f) - right * (m.Way * 14f), 7.2f, 0.9f);
            d.Nimble = 2f;
            if (d.Leaping == Dolphin.Hop.None && across * m.Way < 9.2f && across * m.Way > 6f && Vector3.Dot(d.Way, right) * m.Way < -0.8f) d.Jump(Rng.NextFloat(1.5f, 2.1f), 1.0f);
            if (across * m.Way < -9f || m.Time > 8f) { m.Leapt = false; m.Way = -m.Way; m.Time = Rng.NextFloat(-5f, -1f) * Eager; }
        }

        void Say(string what, Dolphin who, float volume, float range)
        {
            _voice = Rng.NextFloat(3f, 7f);
            Sfx.Play(what, who.Position, volume, Rng.NextFloat(0.94f, 1.08f) / Mathf.Sqrt(who.Scale), range);
        }
    }
}
