using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A small lost light with a mind of its own. One circles a hollow and is curious, one hides in a log and peeks, one runs
    /// away until somebody bothers to follow. Touched, it comes along on an invisible spring, and near the old tree it curls up the trunk
    /// to the heart. GiantTree creates all three.</summary>
    public sealed class Wisp : Interactable
    {
        enum Mood { Waiting, Following, Returning, Home, Strolling, Leaving }

        /// <summary>Close enough to the tree to fly home.</summary>
        const float NearTree = 15f;
        internal const float HomeSeconds = 6.2f; // round the trunk and in at the front
        static readonly Color[] s_Lights = { new Color(0.50f, 0.96f, 0.90f), new Color(1f, 0.82f, 0.42f), new Color(1f, 0.60f, 0.74f) };
        static readonly string[] s_Voices = { "chime_2", "chime_4", "chime_6" };

        GiantTree tree;
        LandmarkShine shine;
        TrailRenderer trail;
        Material trailLook;
        LandmarkTouch touch;
        Action arrived, caught;
        Mood mood;
        Vector3[] places;
        Vector3 at, velocity, facing;
        int kind, place;
        Vector3 leftAt;
        float strolls, wayHome;
        float turn, flare, hop = -1f, leap = 5.5f, callAt = -1f, chirpAt, since, calm, idle, startYaw, startFar, startHigh, spin, hide, nextPeek;
        bool tired, dashing;

        public override string Prompt => kind == 1 && hide > 0.5f ? "Reach into the log" : "Touch the light";
        public override float Range => 2.5f;
        public override Vector3 Focus => at;
        public override bool Available => base.Available && tree != null && mood == Mood.Waiting && !touch.Waiting && (kind != 2 || tired);
        /// <summary>It has found its way back to the tree.</summary>
        public bool IsHome => mood == Mood.Home || mood == Mood.Strolling || mood == Mood.Leaving;
        public bool IsFollowing => mood == Mood.Following;
        internal bool IsReturning => mood == Mood.Returning;
        internal Color Light => s_Lights[kind];
        internal Vector3 At => at;
        /// <summary>Waits inside a log and only peeks out.</summary>
        internal bool Hides => kind == 1;

        /// <param name="spots">Where it lives. The runner gets several, the last one is where it gives in.</param>
        /// <param name="look">Which way the hiding place opens.</param>
        internal void Bind(GiantTree owner, int which, Vector3[] spots, Vector3 look)
        {
            tree = owner;
            kind = which;
            places = spots;
            facing = look;
            shine = new LandmarkShine("Light", transform, spots[0], 7f, 0.17f, 0.30f, 0.1f, 0.55f);
            trailLook = LandmarkFx.Make("Glow");
            trail = gameObject.AddComponent<TrailRenderer>();
            LandmarkFx.Quiet(trail);
            trail.sharedMaterial = trailLook;
            trail.time = 0.9f;
            trail.minVertexDistance = 0.07f;
            trail.widthMultiplier = 0.17f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = fade;
            trail.enabled = trailLook != null;
            if (trailLook == null) return;
            trailLook.SetFloat("_Billboard", 0f);
            trailLook.SetFloat("_Core", 0.35f);
            trailLook.SetColor("_Color", new Color(Light.r, Light.g, Light.b, 0.75f));
        }

        internal void Settle(bool home)
        {
            touch.Forget();
            mood = home ? Mood.Home : Mood.Waiting;
            place = 0;
            tired = dashing = false;
            flare = since = 0f;
            hop = callAt = -1f;
            hide = kind == 1 ? 1f : 0f;
            turn = 120f * kind;
            chirpAt = Time.time + 2f + kind;
            Jump(home ? Orbit() : places[0] + Vector3.up);
        }

        void Jump(Vector3 to)
        {
            at = to;
            velocity = Vector3.zero;
            transform.position = at;
            trail.Clear();
        }

        /// <summary>Goes along with somebody who leaves the tree, and flies home again after a while.</summary>
        internal void Stroll(float seconds)
        {
            if (mood != Mood.Home) return;
            mood = Mood.Strolling;
            since = calm = idle = 0f;
            strolls = seconds;
            flare = 0.9f;
            Chirp(0.45f, 5);
        }

        /// <summary>The tree has stirred in its sleep, and its lights answer from wherever they are.</summary>
        internal void Answer(float delay, float high = 5.5f)
        {
            if (mood != Mood.Waiting) return;
            if (high <= leap && (callAt >= 0f || hop >= 0f)) return; // the tree stirs just now, but somebody has a hand on the seed and waits for the high leap
            callAt = Time.time + delay;
            leap = high;
        }

        public override void Interact(IPlayer player) => touch.Begin(player, at, arrived ??= () => touch.Arrive(), caught ??= Caught);

        void Caught()
        {
            if (mood != Mood.Waiting) return;
            mood = Mood.Following;
            since = idle = calm = 0f;
            flare = 1f;
            hop = callAt = -1f;
            velocity = Vector3.up * 5f + (kind == 1 ? facing * 4f : Vector3.zero);
            Chirp(0.7f);
            Sfx.Play("discover", at, 0.5f, 1f, 40f);
            Fx.Play(FxKind.GlowBurst, at, Vector3.up, 0.7f, Light);
            Fx.Play(FxKind.Sparkle, at, Vector3.up, 1.2f);
            tree.Found(this);
        }

        // A fifth above the wind chimes. "up" lifts it by so many semitones more: -7, -2, 5 and 10 stay in the key of the song.
        void Chirp(float volume, int up = 0) => Sfx.Play(s_Voices[kind], at, volume, AudioMath.Up(7 + up), 34f);

        internal void Tick(float dt)
        {
            touch.Tick();
            since += dt;
            var player = Player.Exists ? Player.Current : null;
            Vector3 me = player != null ? player.Position + Vector3.up * 1.2f : at + Vector3.one * 1000f;
            float near = Vector3.Distance(me, at);
            Vector3 goal;
            float stiff = 26f, drag = 7f, power = 1f;
            switch (mood)
            {
                case Mood.Following: goal = Follow(player, me, dt); stiff = 17f; drag = 4.4f; break;
                case Mood.Returning: goal = Return(); stiff = 60f; drag = 13f; break;
                case Mood.Home: goal = Orbit(); stiff = 40f; drag = 10f; break;
                case Mood.Strolling: goal = Along(player, me, dt); stiff = 17f; drag = 4.4f; break;
                case Mood.Leaving: goal = FlyHome(); stiff = 40f; drag = 10f; break;
                default:
                    goal = kind == 0 ? Circle(me, near, dt) : kind == 1 ? Peek(player, near, dt, out power) : Tease(near, dt);
                    if (kind != 1 && Available && near < 0.95f && Game.Playing) { Caught(); break; } // walking into it will do
                    if (Time.time < chirpAt || near > 34f) break;
                    chirpAt = Time.time + UnityEngine.Random.Range(4.5f, 9f);
                    Chirp(0.28f, UnityEngine.Random.value < 0.5f ? 0 : -2);
                    flare = Mathf.Max(flare, 0.35f);
                    break;
            }
            if (callAt >= 0f && Time.time > callAt)
            {
                callAt = -1f;
                if (mood == Mood.Waiting && !dashing) { hop = 0f; flare = 1f; Chirp(0.5f); }
            }
            if (hop >= 0f) // a leap high enough to be seen over the ferns, or from the hollow, over the crowns
            {
                float was = hop;
                hop += dt / (0.8f + leap * 0.127f);
                if (leap > 8f && was < 0.5f && hop >= 0.5f) Fx.Play(FxKind.GlowBurst, at, Vector3.up, 3f, Light);
                float up = Mathf.Sin(Mathf.Clamp01(hop) * Mathf.PI);
                goal += Vector3.up * (leap * up) + facing * (kind == 1 ? 1.2f * Mathf.Min(1f, up * 3f) : 0f);
                flare = Mathf.Max(flare, up);
                power = 1f;
                stiff = 46f;
                drag = 11f;
                if (hop >= 1f) hop = -1f;
            }

            velocity += ((goal - at) * stiff - velocity * drag) * dt;
            velocity = Vector3.ClampMagnitude(velocity, 30f);
            at += velocity * dt;
            if (mood != Mood.Home && Island.Ready) at.y = Mathf.Max(at.y, Island.Height(at) + (kind == 1 && mood == Mood.Waiting ? 0.1f : 0.3f));
            transform.position = at;
            // Its tail stays short beside somebody who runs. Drawn out past the eye it would look like a beam.
            float tail = mood == Mood.Following || mood == Mood.Strolling ? 1.5f / Mathf.Max(velocity.magnitude, 1.7f) : 0.9f;
            trail.time = LandmarkMath.Damp(trail.time, tail, 5f, dt);

            flare = LandmarkMath.Damp(flare, 0f, 1.7f, dt);
            float beat = 0.92f + 0.08f * Mathf.Sin(Time.time * (3.1f + kind)) + 0.05f * LandmarkMath.Wander(Time.time * 5f, kind), night = 1f - Clock.Daylight;
            float call = mood == Mood.Waiting ? (1f - night) * LandmarkMath.Span(near, 4f, 18f) : 0f; // in the sun nobody would notice it from afar
            shine.Transform.position = at;
            shine.Set(Light, (0.55f + 0.45f * call + 0.65f * night + 0.45f * flare) * beat * power, (0.85f + 0.9f * call + 0.55f * night + 0.8f * flare) * beat, (0.45f + 1.75f * night + 1.6f * flare) * power); // by day three of them side by side would be a white hole in the picture
            if (shine.Light != null) shine.Light.color = Color.Lerp(Light, Color.white, 0.55f); // what it shines on is paler than itself, or every leaf it passes would be poison green
        }

        // ---------------------------------------------------------------- waiting, each in its own way
        // Round and round over the hollow, dipping now and then. It slows down to look at whoever comes.
        Vector3 Circle(Vector3 me, float near, float dt)
        {
            float seen = 1f - LandmarkMath.Span(near, 3.5f, 9f);
            turn += dt * Mathf.Lerp(70f, 12f, seen);
            float t = Time.time, dip = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 0.8f), 6f);
            var ring = places[0] + LandmarkMath.FromYaw(turn) * (2.3f + 0.3f * Mathf.Sin(t * 0.6f)) + Vector3.up * (1.15f - 0.75f * dip + 0.18f * Mathf.Sin(t * 1.9f));
            if (dip > 0.6f && near < 30f) Fx.Trample(at, 0.45f, 0.5f);
            if (seen <= 0f) return ring;
            var way = LandmarkMath.Flat(places[0] - me);
            way = way.sqrMagnitude > 0.04f ? way.normalized : Vector3.forward;
            var greet = me + way * 1.3f + Vector3.Cross(Vector3.up, way) * (0.45f * Mathf.Sin(t * 1.6f)) + Vector3.up * (0.15f + 0.16f * Mathf.Sin(t * 2.7f));
            if (LandmarkMath.FlatDistance(greet, places[0]) > 5.5f) return ring;
            return Vector3.Lerp(ring, greet, seen * 0.9f);
        }

        // Out for a look, back in when somebody stomps about. It cannot help looking again.
        Vector3 Peek(IPlayer player, float near, float dt, out float power)
        {
            float noise = player != null ? player.Noise : 0f, now = Time.time;
            if (near < 7f && noise > 0.45f && hide < 0.5f) { nextPeek = now + UnityEngine.Random.Range(0.8f, 1.5f); Chirp(0.4f, 5); flare = 0.5f; }
            bool peeks = now > nextPeek;
            if (peeks && now > nextPeek + (near < 7f ? 4.5f : 2.6f)) nextPeek = now + UnityEngine.Random.Range(1f, 2.4f);
            hide = Mathf.MoveTowards(hide, peeks ? 0f : 1f, dt * (peeks ? 1.1f : 5f));
            float e = LandmarkMath.Smooth(hide);
            power = 1f - 0.45f * e;
            return places[0] + facing * Mathf.Lerp(0.34f, -0.85f, e) + Vector3.up * (0.10f * (1f - e) + 0.05f * Mathf.Sin(now * 6f) * (1f - e));
        }

        // It waits until you are almost there, and off it goes. After three times it is out of breath.
        Vector3 Tease(float near, float dt)
        {
            float t = Time.time;
            if (dashing)
            {
                Vector3 a = places[place - 1], b = places[place];
                float far = LandmarkMath.FlatDistance(a, b), k = Mathf.Clamp01(since * 10.5f / Mathf.Max(far, 1f));
                var p = Vector3.Lerp(a, b, Mathf.Lerp(k, LandmarkMath.Smooth(k), 0.6f));
                if (Island.Ready) p.y = Island.Height(p);
                p.y += 1.1f + (1.6f + far * 0.05f) * Mathf.Sin(k * Mathf.PI) + 0.35f * Mathf.Sin(since * 7f);
                p += Vector3.Cross(Vector3.up, (b - a).normalized) * (0.9f * Mathf.Sin(since * 4f) * Mathf.Sin(k * Mathf.PI));
                if (k < 1f) return p;
                dashing = false;
                since = 0f;
                if (place == places.Length - 1) { tired = true; Chirp(0.5f, -7); }
                return p;
            }
            if (!tired && near < 6.5f && since > 1.8f && Game.Playing) // it lets itself be seen before it flies on
            {
                place++;
                dashing = true;
                since = 0f;
                flare = 0.8f;
                hop = -1f;
                Chirp(0.65f, place == 0 ? -2 : place == 1 ? 0 : place == 2 ? 5 : 10); // higher with every clearing
                Cam.Rig?.Toward(places[place] + Vector3.up * 1.5f, 2.4f); // or nobody would see where it went
                if (place == 1 && Settings.Hints) Hud.Screen?.Hint("It flies ahead and waits for you. Follow it until it is tired.", 7f);
                Fx.Play(FxKind.Leaves, at, Vector3.up, 1f);
                Fx.Shake(at, 3f);
                return at;
            }
            float bounce = Mathf.Abs(Mathf.Sin(t * (tired ? 1.7f : 3.6f))), high = tired ? 0.75f + 0.12f * bounce : 0.8f + 0.55f * bounce;
            turn += dt * 40f;
            return places[place] + Vector3.up * high + LandmarkMath.FromYaw(turn) * (tired ? 0.15f : 0.45f);
        }

        // ---------------------------------------------------------------- coming along
        Vector3 Follow(IPlayer player, Vector3 me, float dt)
        {
            if (player == null) return at;
            if ((me - at).sqrMagnitude > 42f * 42f) { Jump(me + Vector3.up * 4f - player.Forward * 3f); flare = 0.6f; }
            float t = Time.time, slot = tree.Slot(this) * 120f;
            var run = LandmarkMath.Flat(player.Velocity);
            float speed = run.magnitude;
            calm = LandmarkMath.Damp(calm, speed < 0.7f ? 1f : 0f, 2.2f, dt);
            idle = speed < 0.7f ? idle + dt : 0f;
            turn += dt * (62f + 30f * Mathf.Sin(t * 0.7f + kind));
            var ahead = speed > 0.3f ? run / speed : player.Forward;
            var round = me + LandmarkMath.FromYaw(turn + slot) * 1.15f + Vector3.up * (0.25f + 0.28f * Mathf.Sin(t * 2.1f + slot));
            var behind = me - ahead * (1.1f + 0.05f * speed) + Vector3.Cross(Vector3.up, ahead) * ((kind - 1) * 0.7f + 0.5f * Mathf.Sin(t * 1.8f + slot)) + Vector3.up * (0.45f + 0.35f * Mathf.Sin(t * 2.6f + slot));
            var goal = Vector3.Lerp(behind, round, calm);

            var home = LandmarkMath.Flat(tree.Foot - me);
            float far = home.magnitude;
            if (mood == Mood.Following && idle > 4f && far > NearTree) // this way!
            {
                float k = Mathf.Repeat(idle - 4f, 5f);
                goal += home / far * (3.2f * Mathf.Sin(Mathf.Clamp01(k / 1.8f) * Mathf.PI));
                if (k < dt) { Chirp(0.4f); flare = Mathf.Max(flare, 0.5f); }
            }
            if (mood == Mood.Following && since > 1.2f && LandmarkMath.FlatDistance(at, tree.Foot) < NearTree && Mathf.Abs(at.y - tree.Foot.y) < 32f) GoHome();
            return goal;
        }

        // Out for a walk with a friend. It turns back when it is late, when they fly off, or when they come back to the tree anyway.
        Vector3 Along(IPlayer player, Vector3 me, float dt)
        {
            float far = LandmarkMath.FlatDistance(me, tree.Foot);
            bool back = since > 8f && far < 14f;
            if (player != null && since < strolls && !back && far < 190f && player.State != MoveState.Glide) return Follow(player, me, dt);
            mood = Mood.Leaving;
            leftAt = at;
            since = 0f;
            wayHome = Mathf.Clamp(Vector3.Distance(at, tree.Heart) / 13f, 3f, 14f);
            flare = 1f;
            Chirp(0.5f, -2);
            Fx.Play(FxKind.Sparkle, at, Vector3.up, 0.9f);
            return at;
        }

        // High over the trees, back to the heart.
        Vector3 FlyHome()
        {
            float u = Mathf.Clamp01(since / wayHome), k = LandmarkMath.Smooth(u);
            var to = Vector3.Lerp(leftAt, Orbit(), k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * (5f + 0.9f * wayHome));
            if (u < 1f) return to;
            mood = Mood.Home;
            since = 0f;
            flare = 0.6f;
            return to;
        }

        void GoHome()
        {
            mood = Mood.Returning;
            since = 0f;
            flare = 1f;
            var from = at - tree.Foot;
            startYaw = LandmarkMath.Yaw(from);
            startFar = LandmarkMath.Flat(from).magnitude;
            startHigh = from.y;
            // Round the trunk and in through the front of the hollow, always between one and two times.
            spin = 360f + Mathf.Repeat(LandmarkMath.Yaw(tree.Front) - startYaw, 360f);
            Chirp(0.7f, 5);
            tree.Sees(this);
        }

        Vector3 Return()
        {
            float u = Mathf.Clamp01(since / HomeSeconds);
            var heart = tree.Heart;
            float ease = Mathf.Lerp(u, LandmarkMath.Smooth(u), 0.5f), yaw = startYaw + spin * Mathf.Min(1f, ease * 1.12f);
            float far = u < 0.74f ? Mathf.Lerp(startFar, 6.8f, LandmarkMath.Span(u, 0f, 0.32f)) : Mathf.Lerp(6.8f, 1.9f, LandmarkMath.Span(u, 0.74f, 1f));
            float high = Mathf.Lerp(startHigh, heart.y - tree.Foot.y + 0.3f, LandmarkMath.Span(u, 0.02f, 0.70f));
            if (u >= 1f)
            {
                mood = Mood.Home;
                since = 0f;
                flare = 1f;
                turn = 0f;
                Chirp(0.8f);
                tree.CameHome(this);
            }
            return tree.Foot + LandmarkMath.FromYaw(yaw) * far + Vector3.up * high;
        }

        // Three lights dance around the heart, each with its own step.
        Vector3 Orbit()
        {
            float t = Time.time, a = t * 48f + 120f * kind;
            return tree.Heart + LandmarkMath.FromYaw(a) * (0.86f + 0.10f * Mathf.Sin(t * 0.7f + kind * 2f)) + Vector3.up * (0.34f * Mathf.Sin(t * 1.1f + kind * 2.1f));
        }

        void OnDestroy()
        {
            shine?.Dispose();
            if (trailLook != null) Destroy(trailLook);
        }
    }
}
