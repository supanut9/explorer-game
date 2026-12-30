using UnityEngine;

namespace Stillwind
{
    /// <summary>Three little boats that saw the light. They sail round the island for ever, far out, leaning with the wind and riding
    /// every wave; at night each one shows a lantern. The lighthouse brings them.</summary>
    public sealed class Sailboats : MonoBehaviour
    {
        // The island's sea ends at 384 m, so this far out there is always water under the keel.
        static readonly float[] s_Behind = { 0f, 9f, 17f }, s_Out = { 432f, 456f, 486f }, s_Size = { 1.5f, 1.3f, 1.42f };
        const float Pace = 4.6f;

        sealed class Boat
        {
            public Transform Model;
            public LandmarkShine Lantern;
            public Vector3 At, Up = Vector3.up;
            public float Height, Mast = 6f, Long = 2.4f, Greets = -100f;
        }

        readonly Boat[] boats = new Boat[3];
        float along = 146f, shown, goal;
        bool started;

        /// <summary>Where the first of them is, for cameras.</summary>
        public Vector3 Lead => boats[0] != null ? boats[0].At : Place(0);

        Vector3 Place(int i)
        {
            float a = along - s_Behind[i], r = s_Out[i] + 16f * Mathf.Sin(a * Mathf.Deg2Rad * 3f + i);
            return LandmarkMath.FromYaw(a) * r;
        }

        /// <summary>out: they sail. fresh: they set out near the lighthouse this moment.</summary>
        internal void Set(bool out_, bool fresh)
        {
            if (out_ && !started) Launch();
            goal = out_ ? 1f : 0f;
            if (!fresh) shown = goal;
            if (fresh) along = 146f; else if (out_) along = Random.Range(0f, 360f);
            Move(0f);
        }

        void Launch()
        {
            started = true;
            for (int i = 0; i < 3; i++)
            {
                var b = boats[i] = new Boat { At = Place(i) };
                var go = Bank.Spawn("sailboat", b.At, Quaternion.identity, transform);
                if (go == null) { boats[i] = null; continue; }
                b.Model = go.transform;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var box = LandmarkPart.Measure(b.Model, Quaternion.identity, b.At);
                if (box.size.y > 1f) { b.Mast = box.max.y; b.Long = box.extents.z; }
                b.Lantern = new LandmarkShine("Lantern", transform, b.At, 0f, 0.12f, 0.35f, 0.6f, 0.7f);
            }
        }

        /// <summary>The beam points this way, seen from the lamp. Whoever it touches in the dark winks back twice and rings a bell.</summary>
        internal void Swept(Vector3 lamp, float yaw)
        {
            if (!started || shown < 0.9f) return;
            float now = Time.time;
            for (int i = 0; i < 3; i++)
            {
                var b = boats[i];
                if (b == null || now < b.Greets + 38f || Mathf.Abs(Mathf.DeltaAngle(yaw, LandmarkMath.Yaw(b.At - lamp))) > 2.5f) continue;
                b.Greets = now + 0.5f + 0.4f * i; // it takes a moment to find the string
                Sfx.Play("buoy_bell", b.At, 0.55f, AudioMath.Note(i), 800f); // clear at the shore, faint in the village: they answer all night. Each has its own
            }
        }

        void Update() => Move(Mathf.Min(Time.deltaTime, 0.1f));

        void Move(float dt)
        {
            if (!started) return;
            shown = Mathf.MoveTowards(shown, goal, dt * 0.4f);
            along = Mathf.Repeat(along + Pace * (0.85f + 0.3f * Wind.Strength) / s_Out[0] * Mathf.Rad2Deg * dt, 360f);
            var cam = Cam.Rig != null ? Cam.Rig.Camera : null;
            float night = 1f - Clock.Daylight;
            for (int i = 0; i < 3; i++)
            {
                var b = boats[i];
                if (b == null || b.Model == null) continue;
                bool on = shown > 0.01f;
                if (b.Model.gameObject.activeSelf != on) b.Model.gameObject.SetActive(on);
                if (!on) { b.Lantern.Set(Color.black, 0f, 1f); continue; }

                b.At = Place(i);
                Vector3 ahead = LandmarkMath.FromYaw(along - s_Behind[i] + 90f), side = Vector3.Cross(Vector3.up, ahead);
                bool near = cam == null || (cam.transform.position - b.At).sqrMagnitude < 520f * 520f;
                float bow = Sea(b.At + ahead * b.Long), middle = near ? Sea(b.At) : bow, right = near ? Sea(b.At + side * 1.5f) : middle;
                b.Height = dt > 0f ? LandmarkMath.Damp(b.Height, (bow + middle) * 0.5f, 5f, dt) : middle;
                // The hull follows the slope of the water and leans away from the wind.
                float heel = -Vector3.Dot(Wind.Direction, side) * (7f + 9f * Wind.Strength) + 2f * Mathf.Sin(Time.time * 0.7f + i * 2f);
                var up = new Vector3(0f, 1f, 0f) - ahead * Mathf.Clamp((bow - middle) / b.Long, -0.3f, 0.3f) - side * Mathf.Clamp((right - middle) / 1.5f, -0.3f, 0.3f);
                b.Up = dt > 0f ? LandmarkMath.Damp(b.Up, up.normalized, 2.5f, dt) : up.normalized;
                var turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(ahead, b.Up), b.Up) * Quaternion.Euler(0f, 0f, heel);
                b.At.y = b.Height;
                b.Model.SetPositionAndRotation(b.At, turn);
                b.Model.localScale = Vector3.one * (s_Size[i] * LandmarkMath.Smooth(shown));
                b.Lantern.Transform.position = b.At + turn * Vector3.up * (b.Mast * s_Size[i] * 0.98f);
                float t = Time.time - b.Greets, wink = Mathf.Max(LandmarkMath.Span(t, 0f, 0.15f) * (1f - LandmarkMath.Span(t, 0.3f, 0.6f)), LandmarkMath.Span(t, 0.75f, 0.9f) * (1f - LandmarkMath.Span(t, 1.1f, 1.7f)));
                b.Lantern.Set(LandmarkFx.Warm, (1.1f * night + 2.2f * wink) * shown, 3.4f + 3.6f * wink);
            }
        }

        static float Sea(Vector3 p) => WaterSurface.TryGet(p, out float h, out _) ? h : 0f;

        void OnDestroy() { foreach (var b in boats) b?.Lantern?.Dispose(); }
    }
}
