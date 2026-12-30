using UnityEngine;

namespace Stillwind
{
    /// <summary>A kite one really flies. The stick turns its nose, pulling back shortens the string and wakes it up, letting go hands it to the wind.
    /// It loops, dives, skims the grass and the water, and the island's own gusts carry it. Put this on an empty spot with open ground downwind.</summary>
    [DefaultExecutionOrder(5000)] // the camera rig has to be done before the view is borrowed
    [DisallowMultipleComponent]
    public sealed class SwallowKite : Mount
    {
        enum Way { Resting, Flying, Down, Landing }
        const int Points = 16, Links = 13;
        const float Shortest = 8f, Longest = 34f, Start_ = 17f;

        Way way;
        Transform kite, reel, gripR, gripL;
        LineRenderer rope, ribbon;
        ISoundLoop flutter;
        readonly Vector3[] line = new Vector3[Points], tail = new Vector3[Links], tailWas = new Vector3[Links];
        Vector3 rest, at, v, nose, landFrom, seen;
        Quaternion restTurn, landTurn;
        Breeze wind;
        float length = 2f, want = Start_, rate, steer, haul, down, land, landTime, watch, flap, graze, skim, turned, spread, mow, around;
        int loops;
        bool flown, praised;

        public override string Prompt => "Fly the kite";
        public override float Range => 1.9f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.45f;
        public override bool Available => base.Available && way == Way.Resting;
        protected internal override bool Busy => base.Busy || way != Way.Resting || watch > 0f;
        protected internal override float WakeRadius => 60f;

        void Start()
        {
            kite = ThingShapes.Draw("swallow", PlayMesh.Get("Swallow kite", Swallow), null, transform).transform;
            var r = kite.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("cloth_indigo"), ThingShapes.Paint("cloth_coral"), ThingShapes.Paint("wood") };
            r.enabled = true;
            reel = ThingShapes.Draw("reel", PlayMesh.Get("Kite reel", Reel), null, transform).transform;
            r = reel.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("wood"), ThingShapes.Paint("rope") };
            r.enabled = true;
            reel.localPosition = new Vector3(0f, 0.42f, 0f);
            var peg = ThingShapes.Draw("peg", PlayMesh.Get("Kite peg", m => m.Lathe(8, new Vector2(0.026f, -0.1f), new Vector2(0.024f, 0.36f), new Vector2(0.012f, 0.40f), new Vector2(0f, 0.40f))), ThingShapes.Paint("wood"), transform);
            peg.transform.localRotation = Quaternion.Euler(4f, 0f, -3f);
            gripR = Point("hand_r", transform);
            gripL = Point("hand_l", transform);

            Vector3 lie = transform.position + transform.right * 1.05f + transform.forward * 0.25f;
            Vector3 n = Island.Ready ? Island.Normal(lie.x, lie.z) : Vector3.up;
            rest = Island.Ready ? Island.Ground(lie) + n * 0.1f : lie;
            restTurn = Quaternion.LookRotation(n, Vector3.ProjectOnPlane(transform.forward + transform.right * 0.4f, n)) * Quaternion.Euler(5f, 0f, 0f);
            at = rest;
            nose = restTurn * Vector3.up;
            kite.SetPositionAndRotation(rest, restTurn);
            rope = ThingShapes.Line("swallow string", transform, "rope", 0.015f, Points);
            rope.enabled = false;
            ribbon = ThingShapes.Line("swallow ribbon", transform, "cloth_coral", 0.055f, Links);
            ribbon.widthCurve = new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.3f, 1f), new Keyframe(0.8f, 0.8f), new Keyframe(1f, 0.15f));
            for (int i = 0; i < Links; i++) tail[i] = tailWas[i] = Knot + restTurn * Vector3.down * (0.2f * i);
            Trail(0.02f);
        }

        // The face looks down the string (+Z), the beak points up (+Y), the origin is where the string is tied.
        static void Swallow(PlayMesh m)
        {
            Vector3 beak = new Vector3(0f, 0.44f, -0.10f), notch = new Vector3(0f, -0.36f, -0.10f);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 P(float x, float y, float z) => new Vector3(x * s, y, z - 0.10f);
                void Cloth(Vector3 a, Vector3 b, Vector3 c) { if (s > 0) m.Sheet(a, b, c, 0.86f); else m.Sheet(a, c, b, 0.86f); }
                Vector3 shoulder = P(0.15f, 0.24f, 0.02f), elbow = P(0.46f, 0.25f, 0.01f), tip = P(0.90f, -0.02f, -0.13f), inner = P(0.18f, -0.06f, 0.015f), mid = P(0.50f, 0.04f, -0.01f), root = P(0.07f, -0.24f, 0f), fork = P(0.25f, -0.76f, -0.05f);
                m.Paint = new Color(1f, s > 0 ? 0.55f : 0.45f, 0.1f, 0f);
                Cloth(shoulder, inner, mid);
                Cloth(shoulder, mid, elbow);
                Cloth(elbow, mid, tip);
                Cloth(root, notch, fork);
                Cloth(beak, notch, root);
                Cloth(beak, root, inner);
                Cloth(beak, inner, shoulder);
            }
            m.NextPart();
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 P(float x, float y) => new Vector3(x * s, y, -0.088f);
                void Patch(Vector3 a, Vector3 b, Vector3 c) { if (s > 0) m.Face(a, b, c); else m.Face(a, c, b); }
                m.Paint = new Color(1f, 0.6f, 0.1f, 0f);
                Patch(P(0f, 0.36f), P(0f, 0.10f), P(0.10f, 0.22f)); // the red throat
                Patch(P(0.52f, 0.19f), P(0.55f, 0.09f), P(0.70f, 0.08f));
            }
            m.NextPart();
            m.Paint = new Color(1f, 0.5f, 0.2f, 0f);
            m.Tube(0.008f, 6, false, new Vector3(0f, 0.44f, -0.112f), new Vector3(0f, -0.36f, -0.112f));
            m.Tube(0.007f, 6, false, new Vector3(-0.88f, -0.01f, -0.235f), new Vector3(-0.47f, 0.20f, -0.105f), new Vector3(0f, 0.19f, -0.115f), new Vector3(0.47f, 0.20f, -0.105f), new Vector3(0.88f, -0.01f, -0.235f));
            foreach (var p in new[] { new Vector3(0f, 0.30f, -0.1f), new Vector3(0f, -0.20f, -0.1f), new Vector3(0.3f, 0.14f, -0.09f), new Vector3(-0.3f, 0.14f, -0.09f) }) m.Tube(0.0025f, 4, false, p, Vector3.zero);
        }

        static void Reel(PlayMesh m)
        {
            m.Paint = new Color(1f, 0.55f, 0.2f, 0f);
            m.Tube(0.013f, 8, false, new Vector3(-0.17f, 0f, 0f), new Vector3(0.17f, 0f, 0f));
            foreach (float x in new[] { -0.075f, 0.075f })
            {
                m.Where = Matrix4x4.TRS(new Vector3(x, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
                m.Lathe(16, new Vector2(0f, -0.007f), new Vector2(0.062f, -0.007f), new Vector2(0.066f, 0f), new Vector2(0.062f, 0.007f), new Vector2(0f, 0.007f));
            }
            m.NextPart();
            m.Where = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, 90f), Vector3.one);
            m.Lathe(16, new Vector2(0.040f, -0.068f), new Vector2(0.047f, -0.03f), new Vector2(0.050f, 0.01f), new Vector2(0.044f, 0.068f));
            m.Where = Matrix4x4.identity;
        }

        Vector3 Knot => kite.TransformPoint(new Vector3(0f, -0.40f, -0.1f));
        Vector3 Hands => Rider != null ? (gripR.position + gripL.position) * 0.5f : reel.position;

        // ---------------------------------------------------------------- the person
        public override void Interact(IPlayer player)
        {
            Vector3 go = Flat(Wind.Direction), feet = transform.position - transform.forward * 0.75f;
            if (!Stand(feet + Vector3.up * 0.3f, out feet, transform)) feet = player.Position;
            Grip(feet, go, 0f, 1f);
            TakeHold(player, PlayerPose.Stand, transform, feet, Quaternion.LookRotation(go, Vector3.up), gripR, gripL);
            way = Way.Flying;
            v = Vector3.up * 5f + go * 4f;
            nose = Vector3.up;
            want = Start_;
            length = Mathf.Max(1.5f, (at - Hands).magnitude);
            rate = steer = haul = turned = graze = 0f;
            loops = 0;
            praised = false;
            seen = at;
            rope.enabled = true;
            Sfx.Play("sail_flap", at, 0.6f, 1.2f * Vary(), 40f);
            Fx.Play(FxKind.Grass, at, Vector3.up, 0.7f);
        }

        void Grip(Vector3 feet, Vector3 ahead, float pull, float dt)
        {
            Vector3 flat = Flat(ahead).normalized, side = Vector3.Cross(Vector3.up, flat), mid = feet + Vector3.up * (1.13f - 0.05f * pull) + flat * (0.36f - 0.14f * pull) + ahead.normalized * 0.10f;
            float lean = steer * 0.10f; // the hands steer: one goes forward, the other back
            float k = 1f - Mathf.Exp(-dt * 14f);
            gripR.position = Vector3.Lerp(gripR.position, mid + side * 0.12f - flat * lean, k);
            gripL.position = Vector3.Lerp(gripL.position, mid - side * 0.12f + flat * lean, k);
        }

        protected override void Ride(float dt)
        {
            if (WantsOff)
            {
                Vector3 p = Rider.Position;
                StepOff(Stand(p, out Vector3 feet, transform) ? feet : p, Yaw(Rider.Forward), 0.25f, 0f);
                return;
            }
            Vector2 stick = Rider.RawInput;
            float look = GameInput.LookValue.x * (GameInput.Gamepad ? 1f : 0.6f); // the other hand may steer as well
            steer += (Mathf.Clamp(stick.x + look, -1f, 1f) - steer) * (1f - Mathf.Exp(-dt * 11f));
            haul += (-stick.y - haul) * (1f - Mathf.Exp(-dt * 9f));
            Vector3 to = at - Rider.Position - Vector3.up * 1.2f;
            Grip(Rider.Position, to, Mathf.Max(haul, 0f), dt);
            if (Settled && Flat(to).sqrMagnitude > 1f) Anchor.rotation = Quaternion.Slerp(Anchor.rotation, Quaternion.LookRotation(Flat(to), Vector3.up), 1f - Mathf.Exp(-dt * 2.5f));
            Rider.LookAt(at, 0.4f);
            Frame(5.2f, 1.2f, 60f);
            if (Since > 1.2f && Since < 6.5f && !flown) Tell("[Move] left and right: steer, back: pull", Rider.Position + Vector3.up * 1.9f); else Quiet();
            if (Since > 6.5f) flown = true;
        }

        protected override void Left()
        {
            if (way == Way.Resting) return;
            Tally();
            way = Way.Landing;
            land = 0f;
            landFrom = at;
            landTurn = kite.rotation;
            landTime = Mathf.Clamp((at - rest).magnitude / 9f, 0.8f, 3.2f);
            steer = haul = 0f;
        }

        // ---------------------------------------------------------------- the kite
        protected override void Live(float dt)
        {
            if (way == Way.Resting) { PlayMesh.KeepDown(ref mow, Vector3.Lerp(transform.position, rest, 0.6f), 1.15f); if (watch <= 0f) Breathe(dt); return; }
            wind.Step(at, dt);
            switch (way)
            {
                case Way.Flying: for (int i = 0; i < 2; i++) Soar(dt * 0.5f); break;
                case Way.Down:
                    down += dt;
                    if (down > 0.5f && haul > 0.4f || down > 2.6f) { way = Way.Flying; v = Vector3.up * 6.5f; nose = Vector3.up; Sfx.Play("sail_flap", at, 0.6f, 1.25f, 40f); }
                    break;
                case Way.Landing:
                    land = Mathf.Min(1f, land + dt / landTime);
                    float e = Ease(land);
                    at = Vector3.Lerp(landFrom, rest, e) + Vector3.up * (1.2f * Mathf.Sin(e * Mathf.PI));
                    v = (rest - landFrom) / landTime;
                    if (land >= 1f) { way = Way.Resting; v = Vector3.zero; rope.enabled = false; Fx.Play(FxKind.Grass, at, Vector3.up, 0.4f); flutter?.Dispose(); flutter = null; }
                    break;
            }
            Pose(dt);
            Trail(dt);
            String();
            Listen(dt);
        }

        void Soar(float dt)
        {
            Vector3 hand = Hands, out_ = (at - hand).normalized, go = Flat(Wind.Direction).normalized;
            want = Mathf.Clamp(want - haul * (haul > 0f ? 5f : 4f) * dt, Shortest, Longest);
            length = Mathf.MoveTowards(length, want, dt * 7f);
            // half of the pull comes from the island, the other half from whoever holds the string
            float power = 0.34f + 0.72f * wind.Now + 0.5f * Mathf.Max(haul, 0f) - 0.12f * Mathf.Max(-haul, 0f), face = 0.22f + 0.78f * Mathf.Max(0f, Vector3.Dot(go, out_));
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, out_);
            if (up.sqrMagnitude < 0.0025f) up = Vector3.ProjectOnPlane(-go, out_);
            up.Normalize();
            Vector3 right = Vector3.Cross(up, out_);
            nose = Vector3.ProjectOnPlane(nose, out_).normalized;
            if (nose.sqrMagnitude < 0.5f) nose = up;

            float lean = Vector3.Dot(nose, right), over = Vector3.Dot(nose, up), upset = over < 0f ? Mathf.Sign(lean == 0f ? 1f : lean) : lean;
            float weave = (Mathf.PerlinNoise(Time.time * 0.5f, 3f) - 0.5f) * 1.5f * (0.4f + wind.Now);
            float turn = Mathf.Abs(steer) > 0.12f ? steer * (2.1f + 0.09f * v.magnitude) : -upset * 2.1f + weave;
            rate += (turn - rate) * (1f - Mathf.Exp(-dt * 8f));
            nose = Quaternion.AngleAxis(-rate * dt * Mathf.Rad2Deg, out_) * nose;
            Count(dt);

            // lift, wind, air, weight: it hangs about 50 degrees up. Round and round there is no steady lift, so a held loop gets some, or every one would end in the grass.
            float whirl = Mathf.Min(1f, Mathf.Abs(rate) / 2.6f) * Mathf.Min(1f, Mathf.Abs(steer) / 0.55f);
            v += (nose * (21f * power * face) + go * (14f * power * (1f - 0.8f * whirl)) + up * (4f * power * whirl) - v * 1.45f - Vector3.up * (3.6f * (1f - 0.6f * whirl))) * dt;
            v -= out_ * Vector3.Dot(v, out_);
            Vector3 p = at + v * dt;
            p = hand + (p - hand).normalized * length;

            float floor = Island.Ready ? Island.Height(p.x, p.z) : 0f;
            bool wet = WaterSurface.TryGet(p, out float level, out _) && level > floor;
            if (wet) floor = level;
            if (p.y < floor + 0.42f)
            {
                if (v.y < -6.5f && length > 4f) { Plop(new Vector3(p.x, floor + 0.12f, p.z), wet); return; }
                p.y = floor + 0.42f;
                v.y = Mathf.Max(v.y, 0.4f);
                nose = (nose + up * (dt * 5f)).normalized;
                Skim(p, wet, dt);
            }
            else graze = Mathf.Max(0f, graze - dt);
            at = p;
        }

        // Round and round: only full turns in one direction count.
        void Count(float dt)
        {
            if (Mathf.Abs(steer) < 0.3f)
            {
                spread += dt;
                if (spread > 0.7f) Tally();
                return;
            }
            spread = 0f;
            if (turned * rate < 0f) Tally();
            turned += rate * dt;
            if (Mathf.Abs(turned) < Mathf.PI * 2f) return;
            turned = 0f;
            loops++;
            Sfx.Play("chime_" + ((loops - 1) % 6 + 1), at, 0.24f, loops > 6 ? 2f : 1f, 60f); // one bell higher with every loop
            Fx.Play(FxKind.WindRing, at, (at - Hands).normalized, 0.9f);
            if (loops == 5) Hint("Five loops! The string is one big knot now.", 3f);
        }

        // The end of a row of loops, however it ended. True when it was a record.
        bool Tally()
        {
            int row = loops;
            loops = 0;
            turned = 0f;
            if (row < 2) return false;
            bool best = PersonalBest.Beat("loops", row);
            Hint(best ? $"{row} loops, your best yet" : $"{row} loops", 3f);
            return best;
        }

        void Skim(Vector3 p, bool wet, float dt)
        {
            graze += dt * 2f;
            if (Time.time < skim || v.sqrMagnitude < 9f) return;
            skim = Time.time + 0.09f;
            Vector3 low = p + Vector3.down * 0.4f;
            if (wet) { Fx.Ripple(low, 0.7f, 0.8f); Fx.Play(FxKind.Splash, low, v.normalized + Vector3.up, 0.3f); Sfx.Play("skip_plip", low, 0.2f, 1.5f * Vary(0.15f), 40f); }
            else { Fx.Play(FxKind.Grass, low, v.normalized, 0.6f); Fx.Trample(low, 0.7f, 0.7f); Sfx.Play("leaves_shake", low, 0.2f, 1.7f * Vary(0.1f), 40f); }
            if (graze < 1.1f) return;
            graze = 0f;
            if (praised) return;
            praised = true;
            Hint(wet ? "Wet wings, dry kite. Very good." : "So low that it cuts the grass.", 2.5f);
        }

        void Plop(Vector3 p, bool wet)
        {
            way = Way.Down;
            down = 0f;
            at = p;
            v = Vector3.zero;
            rate = 0f;
            bool best = Tally();
            Fx.Play(wet ? FxKind.SplashBig : FxKind.Dust, p, Vector3.up, wet ? 0.6f : 0.9f);
            Sfx.Play(wet ? "splash_small" : "land_soft", p, 0.7f, 1.1f, 50f);
            Sfx.Play("sail_flap", p, 0.4f, 0.8f, 40f);
            Cam.Rig?.Shake(0.08f, 0.2f);
            if (!best) Hint("It fell down. Pull the string to start again.", 2.6f); // it starts again by itself after a while
        }

        void Pose(float dt)
        {
            Vector3 back = (Hands - at).normalized;
            Quaternion air = Quaternion.LookRotation(back, Vector3.ProjectOnPlane(nose, back).sqrMagnitude > 0.001f ? nose : Vector3.up) * Quaternion.Euler(8f + Mathf.PerlinNoise(Time.time * 3f, 6f) * 9f * (0.4f + wind.Now), rate * -9f, 0f);
            if (way == Way.Down) air = Quaternion.LookRotation(Vector3.up, Flat(nose).sqrMagnitude > 0.01f ? Flat(nose) : Vector3.forward) * Quaternion.Euler(8f, 0f, 14f);
            if (way == Way.Landing) kite.SetPositionAndRotation(at, Quaternion.Slerp(landTurn, restTurn, Ease(land * 1.15f)));
            else kite.SetPositionAndRotation(at, Quaternion.Slerp(kite.rotation, air, 1f - Mathf.Exp(-dt * 13f)));
            if (Rider != null) reel.SetPositionAndRotation(Vector3.Lerp(reel.position, Hands, 1f - Mathf.Exp(-dt * 16f)), Quaternion.Slerp(reel.rotation, Quaternion.LookRotation(-back, Vector3.up) * Quaternion.Euler(0f, 0f, steer * -14f), 1f - Mathf.Exp(-dt * 12f)));
            else
            {
                reel.localPosition = Vector3.Lerp(reel.localPosition, new Vector3(0f, 0.42f, 0f), 1f - Mathf.Exp(-dt * 6f));
                reel.localRotation = Quaternion.Slerp(reel.localRotation, Quaternion.identity, 1f - Mathf.Exp(-dt * 6f));
            }
        }

        // The ribbon follows the tail, falls and streams with the wind.
        void Trail(float dt)
        {
            const float link = 0.21f;
            tail[0] = Knot;
            Vector3 blow = Wind.Direction * (wind.Now * 7f) + Vector3.down * 5f;
            float keep = Mathf.Exp(-dt * 2.4f);
            for (int i = 1; i < Links; i++)
            {
                Vector3 now = tail[i], step = Vector3.ClampMagnitude((now - tailWas[i]) * keep, 0.8f);
                tailWas[i] = now;
                float flick = Mathf.Sin(Time.time * 9f - i * 0.9f) * 2.6f * (0.3f + wind.Now);
                tail[i] = now + step + (blow + kite.right * flick) * (dt * dt);
            }
            for (int k = 0; k < 3; k++)
            for (int i = 1; i < Links; i++)
            {
                Vector3 d = tail[i] - tail[i - 1];
                float far = d.magnitude;
                tail[i] = far > 1e-4f ? tail[i - 1] + d * (link / far) : tail[i - 1] + Vector3.down * link;
            }
            if (Island.Ready) for (int i = 1; i < Links; i++) tail[i].y = Mathf.Max(tail[i].y, Island.Height(tail[i].x, tail[i].z) + 0.04f);
            ribbon.SetPositions(tail);
            // As it comes down beside whoever flew it, the ribbon lay across the whole picture for a blink.
            float near = 9f;
            if (Cam.Rig?.Camera is Camera lens) foreach (Vector3 p in tail) near = Mathf.Min(near, (p - lens.transform.position).sqrMagnitude);
            ribbon.widthMultiplier = 0.055f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 2f, Mathf.Sqrt(near)));
        }

        void Breathe(float dt)
        {
            wind.Step(rest, dt);
            float lift = Mathf.Max(0f, Mathf.Sin(Time.time * 1.7f)) * wind.Now;
            kite.SetPositionAndRotation(rest, restTurn * Quaternion.Euler(-3f * lift, 0f, Mathf.Sin(Time.time * 0.8f) * 2f * wind.Now));
            Trail(dt);
        }

        void String()
        {
            Vector3 a = Hands;
            float far = (at - a).magnitude, slack = way == Way.Flying ? 0.02f + 0.10f * Mathf.Clamp01(1f - v.magnitude / 7f) + 0.05f * Mathf.Max(-haul, 0f) : 0.14f;
            Vector3 side = Vector3.Cross((at - a).normalized, Vector3.up);
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                line[i] = Vector3.Lerp(a, at, t) + Vector3.down * (slack * far * 4f * t * (1f - t) * 0.4f) + side * (Mathf.Sin(Time.time * 19f - t * 12f) * 0.012f * Mathf.Sin(t * Mathf.PI) * v.magnitude * 0.2f);
            }
            rope.SetPositions(line);
        }

        void Listen(float dt)
        {
            flutter ??= Sfx.Loop("kite_flutter", kite, 0f, 60f);
            float speed = v.magnitude;
            flutter.Volume = way == Way.Flying ? Mathf.Clamp01(0.15f + speed * 0.055f) : 0.1f * (1f - land);
            flutter.Pitch = 0.75f + speed * 0.045f + Mathf.Max(haul, 0f) * 0.1f;
            flap -= dt;
            if (way != Way.Flying || flap > 0f || Mathf.Abs(rate) < 2.2f || speed < 5f) return;
            flap = Random.Range(0.35f, 0.7f);
            Sfx.Play("sail_flap", at, 0.35f, 1.35f * Vary(), 50f);
        }

        // ---------------------------------------------------------------- the view: the holder below, the kite above
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            bool on = Rider != null && !SteppingOff && way != Way.Landing;
            bool still = Comfort.CalmCamera;
            watch = still ? on ? 1f : 0f : Mathf.MoveTowards(watch, on ? 1f : 0f, dt / (on ? 1.4f : 0.9f));
            if (watch <= 0f) around = 0f;
            if (watch <= 0f || !Game.Playing || !Player.Exists) return;
            var rig = Cam.Rig;
            var cam = rig != null && !rig.InFilm ? rig.Camera : null;
            if (cam == null) return;
            Vector3 feet = Player.Current.Position, head = feet + Vector3.up * 1.2f;
            if (!still) seen = Vector3.Lerp(seen, at, 1f - Mathf.Exp(-dt * 3.2f));
            else if (Lost(head, dt))
            {
                // It looks to where the kite is going to hang, and only follows it with a cut. Whoever steers it to and fro gets the middle of both ways.
                bool first = Since < 1.5f;
                Vector3 to = first ? Flat(Wind.Direction).normalized * 11f + Vector3.up * 13f : at - head;
                seen = head + (first || Time.time - cutAt > 6f ? to : Vector3.Slerp(seen - head, to, 0.5f));
                cutAt = Time.time;
            }
            Vector3 flat = Flat(seen - feet);
            flat = flat.sqrMagnitude > 4f ? flat.normalized : Flat(Wind.Direction).normalized;
            Vector3 from = feet - flat * 4.4f + Vector3.Cross(Vector3.up, flat) * 1.1f + Vector3.up * 0.8f, way_ = from - head;
            if (Physics.SphereCast(head, 0.2f, way_, out RaycastHit hit, way_.magnitude, 1, QueryTriggerInteraction.Ignore)) from = head + way_.normalized * Mathf.Max(0.8f, hit.distance - 0.1f);
            if (Island.Ready) from.y = Mathf.Max(from.y, Island.Height(from.x, from.z) + 0.4f);
            float e = Ease(watch);
            var t = cam.transform;
            // Often the way there leads to the other side of the player: walk round them, never through them.
            Vector3 was = t.position - head, goal = from - head;
            float turn = Mathf.DeltaAngle(Yaw(was), Yaw(goal));
            around = watch >= 1f ? turn : turn + 360f * Mathf.Round((around - turn) / 360f); // on the way there and back it stays with one side. Meanwhile the mouse steers the kite, and whole turns must not add up
            Vector3 p = head + Quaternion.Euler(0f, Yaw(was) + around * e, 0f) * Vector3.forward * Mathf.Lerp(Flat(was).magnitude, Flat(goal).magnitude, e) + Vector3.up * Mathf.Lerp(was.y, goal.y, e);
            if (Island.Ready) p.y = Mathf.Max(p.y, Island.Height(p.x, p.z) + 0.3f);
            Vector3 a = (head - p).normalized, b = (seen - p).normalized;
            float apart = Vector3.Angle(a, b);
            Quaternion own = Quaternion.Inverse(Quaternion.LookRotation(-was, Vector3.up)) * t.rotation; // how the usual view looks past the head
            Quaternion look = Quaternion.LookRotation(Vector3.Slerp(a, b, (apart > 66f ? 0.62f : 0.54f) * e), Vector3.up) * Quaternion.Slerp(own, Quaternion.identity, e);
            t.SetPositionAndRotation(p, look);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Clamp(apart + 20f, still ? 70f : 50f, 82f), e);
        }

        /// <summary>With less camera movement the view stands still under the kite. Has the kite been out of the picture for a moment?</summary>
        bool Lost(Vector3 head, float dt)
        {
            if (Since < 0.05f) { gone = 0f; return true; }
            if (Since < 2.5f) return false; // it is still climbing into the picture
            float off = Vector3.Angle(seen - head, at - head);
            bool again = Time.time - cutAt < 6f; // it may well come back by itself
            gone = off > (again ? 34f : 26f) ? gone + dt : 0f;
            if (gone < (again ? 1.2f : 0.5f)) return false;
            gone = 0f;
            return true;
        }
        float gone, cutAt = -100f;

        protected override void Greet() { if (way == Way.Resting) Sfx.Play("sail_flap", rest, 0.12f, 1.4f * Vary(), 14f); }

        protected override void OnDisable() { flutter?.Dispose(); flutter = null; base.OnDisable(); }

        protected internal override void FellAsleep() { flutter?.Dispose(); flutter = null; }

        protected internal override void StartOver()
        {
            base.StartOver();
            flutter?.Dispose();
            flutter = null;
            if (kite == null) return;
            way = Way.Resting;
            watch = 0f;
            at = rest;
            v = Vector3.zero;
            rope.enabled = false;
            reel.localPosition = new Vector3(0f, 0.42f, 0f);
            reel.localRotation = Quaternion.identity;
            kite.SetPositionAndRotation(rest, restTurn);
        }
    }
}
