using UnityEngine;

namespace Stillwind
{
    /// <summary>A giant toadstool that throws up whoever lands on it. Every bounce in a row goes higher, and each one carries the player
    /// a little toward the next mushroom, so a careless hop turns into a climb. Nothing to press: standing on it is enough.
    /// Goes on the mushroom_bounce model (child: cap).</summary>
    public sealed class BounceMushroom : MonoBehaviour
    {
        const float Contact = 0.17f, InARow = 3.4f, Slows = 1.5f; // a body nobody steers loses this much speed each second
        static readonly float[] s_High = { 3.1f, 6.2f, 9.9f };

        [Tooltip("Where a bounce leads. Empty: straight up.")] public BounceMushroom next;

        static float s_Rise = 20f, s_Fall = 27f, s_LastAt = -10f; // how strongly the player's body falls, learned by watching it
        static int s_Row;

        LandmarkPart cap;
        LandmarkSpring squash;
        LandmarkStand stand;
        IPlayer player;
        Vector3 top, size = Vector3.one, spot, landing;
        float radius = 1.5f, dome = 0.75f, held = -1f, blocked, launchedAt, airAt, airSpeed, camUntil, apex;
        int fixes, row;
        bool flying, hasLanding, still = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_Rise = 20f; s_Fall = 27f; s_LastAt = -10f; s_Row = 0; }

        /// <summary>Middle of the cap's upper side.</summary>
        public Vector3 Top => top;

        /// <summary>The third bounce in a row from here ends at this place, for example a balcony.</summary>
        public void LeadsTo(Vector3 place) { landing = place; hasLanding = true; }

        void Awake()
        {
            LandmarkPart.MakeSolid(gameObject);
            cap = new LandmarkPart(transform, "cap", this);
            if (cap.Exists)
            {
                var box = cap.Box;
                radius = Mathf.Max(box.extents.x, 0.4f);
                dome = Mathf.Max(box.max.y, 0.2f);
                size = cap.Self.localScale;
                // The visible cap squashes. The one you stand on keeps its shape, so physics has nothing to rebuild.
                foreach (var c in cap.Self.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var f in cap.Self.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.sharedMesh == null || !f.sharedMesh.isReadable || f.name.StartsWith("col_")) continue;
                    var solid = new GameObject("Cap to stand on");
                    solid.transform.SetParent(f.transform, false);
                    solid.transform.SetParent(transform, true);
                    solid.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                }
            }
            top = cap.Pivot + Vector3.up * dome;
            stand = new LandmarkStand(transform);
        }

        void OnDisable() { if (held >= 0f) { held = -1f; if (player != null && player.State == MoveState.Attached) player.Detach(); } }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || !Player.Exists) return;
            var p = Player.Current;
            var off = p.Position - top;
            bool near = off.sqrMagnitude < 26f * 26f;
            if (near) Learn(p);
            if (held >= 0f) Sink(p, dt);
            else if (flying) Steer(p);
            else if (near && Game.Playing && Time.time > blocked && Touches(p, off)) Catch(p);
            Shape(dt);
        }

        bool Touches(IPlayer p, Vector3 off)
        {
            if (p.State != MoveState.Ground && p.State != MoveState.Air && p.State != MoveState.Glide || p.Velocity.y > 1.5f) return false;
            float far = Mathf.Sqrt(off.x * off.x + off.z * off.z) / radius;
            if (far > 1.2f || far > 0.96f && Vector3.Dot(p.MoveInput, LandmarkMath.Flat(off)) > -0.5f * radius * far) return false; // leaning on the rim counts too
            float above = off.y - Dome(far);
            return above < 0.2f && above > -0.5f;
        }

        // Height of the cap's skin below its top, some way out from the middle.
        float Dome(float far) => -dome * (1f - Mathf.Sqrt(Mathf.Max(0f, 1f - far * far)));

        // The feet sink in, the knees bend ...
        void Catch(IPlayer p)
        {
            player = p;
            held = 0f;
            spot = LandmarkMath.Flat(p.Position - top);
            float far = spot.magnitude / radius;
            if (far > 0.72f) { spot *= 0.72f / far; far = 0.72f; } // scooped up from the rim
            spot.y = Dome(far);
            row = Time.time - s_LastAt < InARow ? Mathf.Min(s_Row + 1, 2) : 0;
            squash.Speed -= 3.5f + 1.2f * row;
            still = false;
            stand.Take(p, PlayerPose.Crouch, false, 0.08f);
            Fx.Play(FxKind.Dust, p.Position, Vector3.up, 0.8f + 0.3f * row);
            Fx.Shake(transform.position, 3f);
        }

        void Sink(IPlayer p, float dt)
        {
            held += dt;
            if (p != player || held > 0.12f && p.State != MoveState.Attached) { held = -1f; blocked = Time.time + 0.4f; return; }
            var facing = LandmarkMath.Flat(Goal(out _) - p.Position);
            var look = facing.sqrMagnitude > 0.5f ? Quaternion.LookRotation(facing) : Quaternion.LookRotation(LandmarkMath.Flat(p.Forward) + Vector3.forward * 1e-4f);
            float deep = (0.26f + 0.10f * row) * Mathf.Sin(Mathf.Clamp01(held / Contact) * Mathf.PI * 0.62f);
            stand.Move(top + spot + Vector3.down * deep, Quaternion.Slerp(stand.Anchor.rotation, look, 1f - Mathf.Exp(-14f * dt)), dt);
            if (p.JumpPressed && row < 2 && held > 0.03f && Time.time - s_LastAt > 0.3f) { row++; s_LastAt = Time.time; } // jumping along helps
            if (held >= Contact) Fire(p);
        }

        Vector3 Goal(out bool far)
        {
            far = false;
            if (hasLanding && row >= 2) { far = true; return landing; }
            return next != null ? next.top : top;
        }

        // ... and up it goes.
        void Fire(IPlayer p)
        {
            held = -1f;
            s_Row = row;
            s_LastAt = launchedAt = Time.time;
            blocked = Time.time + 0.45f;
            fixes = 0;
            flying = true;
            squash.Speed += 7f + 2f * row;
            var goal = Goal(out bool high);
            apex = top.y + s_High[row];
            if (high) apex = Mathf.Max(apex, goal.y + 1.7f);
            p.Detach(Aim(p.Position, apex, s_Rise));
            p.Launch(Aim(p.Position, apex, s_Rise));
            Sfx.Play("mushroom_boing", top, 0.75f + 0.12f * row, 1.12f - 0.13f * row, 55f);
            Fx.Play(FxKind.Sparkle, top, Vector3.up, 1f + 0.6f * row);
            Fx.Play(FxKind.Dust, top + Vector3.down * 0.4f, Vector3.up, 1f + 0.4f * row);
            if (row > 0) Fx.Play(FxKind.WindRing, top, Vector3.up, 0.8f + 0.5f * row);
            Progress.Discover("mushroom");
            if (row < 1) return;
            Cam.Rig?.Frame(6.2f + 1.3f * row, 1.8f, Comfort.CalmCamera ? 60f : 62f + 4f * row);
            camUntil = Time.time + 4f;
        }

        Vector3 Aim(Vector3 from, float peak, float rise)
        {
            float up = Mathf.Sqrt(2f * rise * Mathf.Max(peak - from.y, 0.1f));
            var goal = Goal(out _);
            float time = up / rise + Mathf.Sqrt(2f * Mathf.Max(peak - goal.y, 0.05f) / s_Fall);
            return Across(from, goal, time) + Vector3.up * up;
        }

        static Vector3 Across(Vector3 from, Vector3 goal, float time)
        {
            var way = LandmarkMath.Flat(goal - from);
            float far = way.magnitude;
            return far < 0.05f ? Vector3.zero : way * (Mathf.Min(far / Mathf.Max(time, 0.2f) + 0.5f * Slows * time, 8.5f) / far);
        }

        // Twice on the way the throw is put right, because how a body flies is not ours to know. Whoever steers away is left alone.
        void Steer(IPlayer p)
        {
            float t = Time.time - launchedAt;
            bool down = p.State != MoveState.Air || t > 5f;
            if (t > 0.25f && down || t > 0.7f && p.State == MoveState.Ground)
            {
                flying = false;
                if (camUntil > 0f) Cam.Rig?.Relax(); // however long the flight took
                camUntil = 0f;
                return;
            }
            var v = p.Velocity;
            if (fixes == 0 && t > 0.26f && v.y > 1f) { fixes = 1; Correct(p, v, Aim(p.Position, apex, s_Rise)); }
            else if (fixes == 1 && v.y < 0.5f && t > 0.3f)
            {
                fixes = 2;
                var goal = Goal(out _);
                float fall = Mathf.Sqrt(2f * Mathf.Max(p.Position.y - goal.y, 0.05f) / s_Fall);
                Correct(p, v, Across(p.Position, goal, fall) + Vector3.up * v.y);
            }
        }

        static void Correct(IPlayer p, Vector3 now, Vector3 wish)
        {
            var side = LandmarkMath.Flat(wish);
            if (p.MoveInput.magnitude > 0.3f && Vector3.Dot(p.MoveInput, side) < 0f) return;
            if ((wish - now).sqrMagnitude > 0.35f) p.Launch(wish);
        }

        // Watches every jump nearby to learn how fast this body rises and falls.
        void Learn(IPlayer p)
        {
            float v = p.Velocity.y, now = Time.time;
            bool falls = v < 0f;
            if (p.State != MoveState.Air || Mathf.Abs(v) < 1.5f || airAt <= 0f || v > airSpeed || falls != (airSpeed < 0f))
            {
                airAt = p.State == MoveState.Air ? now : 0f;
                airSpeed = v;
                return;
            }
            if (now - airAt < 0.2f) return;
            float g = (airSpeed - v) / (now - airAt);
            if (g > 6f && g < 70f && v > -20f) { if (falls) s_Fall = Mathf.Lerp(s_Fall, g, 0.6f); else s_Rise = Mathf.Lerp(s_Rise, g, 0.6f); }
            airAt = now;
            airSpeed = v;
        }

        // Squash and stretch: what it loses in height it gains in width.
        void Shape(float dt)
        {
            if (still || !cap.Exists) return;
            squash.Step(0f, 260f, 9.5f, dt);
            float s = Mathf.Clamp(squash.Value, -0.5f, 0.55f);
            still = held < 0f && Mathf.Abs(squash.Value) < 0.002f && Mathf.Abs(squash.Speed) < 0.02f;
            if (still) s = 0f;
            float high = 1f + s, wide = 1f / Mathf.Sqrt(high);
            var up = cap.Self.InverseTransformDirection(Vector3.up); // whichever of its axes points up gets the height
            var way = new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z));
            cap.Self.localScale = Vector3.Scale(size, new Vector3(Mathf.Lerp(wide, high, way.x), Mathf.Lerp(wide, high, way.y), Mathf.Lerp(wide, high, way.z)));
        }
    }
}
