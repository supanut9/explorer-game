using UnityEngine;

namespace Stillwind
{
    /// <summary>The fin of a dolphin that waits beside a swimmer. Take it, and the sea goes by at ten metres a second. The rider says
    /// where to and when to leap; the dolphin watches the depth, the rocks and the way home.</summary>
    [DisallowMultipleComponent]
    public sealed class DolphinRide : Mount
    {
        const float Easy = 6.4f, Brisk = 8.6f, Fast = 10.8f, Ashore = 1.6f;
        static readonly Vector3 s_Grip = new Vector3(0f, 0.375f, -0.02f);

        DolphinPod _pod;
        Dolphin _on;
        Transform _fin, _tow, _near, _far;
        ISoundLoop _rush, _water;
        float _course, _pitch, _roll, _yaw, _side = 1f, _leapWish, _shallow, _told, _spray, _wet, _speed;
        bool _placed;

        public override string Prompt => "Hold on to the fin";
        public override float Range => 2.7f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.12f;
        public override bool Available => base.Available && _on != null && Player.Exists && Player.Current.State == MoveState.Swim;
        protected internal override float WakeRadius => 60f;

        internal static DolphinRide Make(Transform home, DolphinPod pod)
        {
            var go = new GameObject("Dolphin fin");
            go.SetActive(false);
            go.transform.SetParent(home, false);
            var ride = go.AddComponent<DolphinRide>();
            ride._pod = pod;
            ride._fin = Point("fin", home);
            ride._tow = Point("tow", home);
            ride._near = Point("near hand", ride._fin);
            ride._far = Point("far hand", ride._fin);
            return ride;
        }

        /// <summary>The fin is there to be held, or not.</summary>
        internal void Show(bool there)
        {
            if (gameObject.activeSelf == there || !there && Ridden && isActiveAndEnabled && _pod.Now == DolphinPod.Mood.Riding) return;
            if (!there) _placed = false;
            gameObject.SetActive(there);
        }

        internal void Follow(bool there, Dolphin who)
        {
            if (_on != who || !there) { if (_on != null) _on.Load = null; _placed = false; }
            _on = there ? who : null;
            if (_on != null) _on.Load = this;
            Show(there && (_placed || Ridden));
        }

        /// <summary>The dolphin has moved: fin, hands and the body behind them go along in the same frame.</summary>
        internal void Place(Dolphin d, float dt)
        {
            Vector3 fin = d.World(s_Grip);
            _fin.SetPositionAndRotation(fin, d.Trunk);
            transform.SetPositionAndRotation(d.World(new Vector3(0f, 0.25f, 0f)), Quaternion.Euler(0f, d.Yaw * Mathf.Rad2Deg, 0f));
            // Somebody who is pulled through the water comes round a little later than what pulls.
            float pitch = -d.Slope * Mathf.Rad2Deg, roll = d.Lean * Mathf.Rad2Deg * 0.7f, yaw = -d.Turn * 5f;
            if (!_placed) { _pitch = pitch; _roll = roll; _yaw = yaw; }
            _pitch = Mathf.Lerp(_pitch, pitch, LifeMath.Share(7.5f, dt));
            _roll = Mathf.Lerp(_roll, roll, LifeMath.Share(6f, dt));
            _yaw = Mathf.Lerp(_yaw, yaw, LifeMath.Share(5f, dt));
            _tow.SetPositionAndRotation(fin, Quaternion.Euler(0f, d.Yaw * Mathf.Rad2Deg + _yaw, 0f) * Quaternion.Euler(_pitch, 0f, _roll));
            _placed = true;
        }

        public override void Interact(IPlayer player)
        {
            if (_on == null || Ridden) return;
            _side = Vector3.Dot(player.Position - _fin.position, _on.Trunk * Vector3.right) < 0f ? -1f : 1f;
            // One hand on the front edge of the fin, the nearer one behind it.
            _far.localPosition = new Vector3(0.012f * _side, 0.035f, 0.075f);
            _near.localPosition = new Vector3(0.022f * _side, -0.015f, -0.125f);
            bool right = _side > 0f;
            TakeHold(player, PlayerPose.Tow, _tow, _tow.TransformPoint(new Vector3(0.20f * _side, 0f, 0f)), _tow.rotation * Quaternion.Euler(0f, -17f * _side, 0f), right ? _near : _far, right ? _far : _near);
            _course = _on.Yaw;
            _leapWish = _shallow = _wet = 0f;
            _speed = 0f;
            _pod.Taken();
            Progress.Discover("dolphins");
            Fx.Ripple(Surface(_fin.position), 0.7f, 0.9f);
            Sfx.Play("splash_small", _fin.position, 0.5f, 0.9f, 25f);
            _rush = Sfx.Loop("wind_glide", _tow, 0f, 30f);
            _water = Sfx.Loop("river_flow", _tow, 0f, 30f);
            if (Settings.Hints) Hint(GameInput.Gamepad ? "[Sprint] faster   [Jump] leap   [Interact] let go" : "[Move] steer   [Sprint] faster   [Jump] leap   [Interact] let go", 7f);
        }

        Vector3 Surface(Vector3 p) => new Vector3(p.x, _on != null ? _on.Level : 0f, p.z);

        protected override void Ride(float dt)
        {
            Dolphin d = _on;
            if (d == null || d.Away) { LetGo(); return; }
            bool air = d.Leaping == Dolphin.Hop.Air;
            if (Hand.Down && Since > 0.35f) { Off(); return; }

            // Where to. Pulling back holds it in; without a hand on the reins it swims straight on.
            Vector3 wish = Rider.MoveInput;
            Vector2 raw = Rider.RawInput;
            float push = Mathf.Clamp01(wish.magnitude), speed = Easy;
            bool back = raw.y < -0.45f && Mathf.Abs(raw.x) < 0.6f;
            if (back) { speed = 3.4f; _course = d.Yaw + d.Turn * 0.25f; }
            else if (push > 0.12f) { _course = SeaRoom.Yaw(wish); speed = Rider.Hurries ? Fast : Mathf.Lerp(Easy, Brisk, push); }
            else { _course = d.Yaw + d.Turn * 0.25f; if (Rider.Hurries) speed = Fast; }
            float outside = SeaRoom.Outside(d.Position), course = _course;
            if (outside > 0f)
            {
                float home = LifeMath.Wrap(SeaRoom.Yaw(-Flat(d.Position)) - course);
                if (Mathf.Abs(home) > 0.8f) course += home * outside;
                if (Time.time > _told && Mathf.Abs(home) > 1.2f && outside > 0.12f) { _told = Time.time + 40f; Hud.Screen?.Caption("The dolphin knows the way home.", 3.5f); }
            }
            d.WantYaw = LifeMath.Wrap(course);
            d.WantSpeed = Mathf.Lerp(0.9f, speed, LifeMath.Soft(0.35f, 1.5f, Since));
            d.WantDepth = Mathf.Lerp(0.09f, 0.17f, d.Speed / 9f);
            d.WantRoll = d.WantRear = d.GazeWeight = 0f;
            d.Slide = Vector3.zero;
            d.Need = 2.5f;
            d.Nimble = 1f;

            _leapWish = Leap.Down && Since > 0.5f ? 0.4f : _leapWish - dt;
            if (_leapWish > 0f && d.Leaping == Dolphin.Hop.None && (d.Jump(Rider.Hurries ? 2.45f : 2f, 0.64f) || d.Jump(1.1f, 0.55f))) { _leapWish = 0f; _pod.Leapt(); }

            _speed = Mathf.Lerp(_speed, d.Speed, LifeMath.Share(2f, dt));
            float go = Mathf.Clamp01(_speed / Fast);
            // From straight behind, the back of the explorer hides what carries them. The eye goes to the side where the dolphin is, and only when it looks along.
            float along = Cam.Rig == null ? 1f : Mathf.Cos(Cam.Rig.Yaw * Mathf.Deg2Rad - d.Yaw);
            Frame(3.2f, 1.35f, 54f + (Comfort.CalmCamera ? 4f : 9f * go), -0.85f * _side * along);
            _rush.Volume = (air ? 0.5f : 0.30f) * go * go;
            _rush.Pitch = 0.85f + 0.35f * go;
            _water.Volume = air ? 0f : 0.55f * go;
            _water.Pitch = 0.9f + 0.5f * go;
            Water(d, dt, go);

            // Nobody is carried up a beach. In knee deep water the ride is over.
            float depth = SeaRoom.Depth(d.Position.x, d.Position.z);
            _shallow = depth < Ashore && !air ? _shallow + dt : 0f;
            if (_shallow > 0.25f) Off();
        }

        void Water(Dolphin d, float dt, float go)
        {
            Vector3 chest = _tow.TransformPoint(new Vector3(0.22f * _side, -0.10f, -0.30f));
            bool under = chest.y < d.Level + 0.12f && chest.y > d.Level - 0.45f;
            if (!under || go < 0.25f) return;
            _spray -= dt * (0.4f + go);
            if (_spray > 0f) return;
            _spray = 0.10f;
            _pod.Water.Cut(Surface(chest), d.Way, d.Flow, 0.08f + 0.50f * go * go);
            _wet += 1f;
            if (_wet % 3f < 1f) _pod.Water.Cut(Surface(d.World(new Vector3(0f, 0.1f, 0.72f))), d.Way, d.Flow, 0.08f + 0.45f * go * go);
            Fx.Ripple(Surface(chest), 0.45f, 0.4f + 0.6f * go);
        }

        void Off()
        {
            Dolphin d = _on;
            bool air = d != null && d.Leaping == Dolphin.Hop.Air;
            Vector3 v = d == null ? Vector3.zero : air ? d.Flow * 0.85f : Flat(d.Flow) * 0.5f;
            if (!air) { Fx.Ripple(Surface(_tow.position), 0.8f, 1.2f); Sfx.Play("splash_small", _tow.position, 0.6f, 0.9f, 30f); }
            LetGo(v);
        }

        protected override void Left()
        {
            _rush?.Dispose();
            _water?.Dispose();
            _rush = _water = null;
        }
    }
}
