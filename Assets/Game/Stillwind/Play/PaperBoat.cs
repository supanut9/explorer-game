using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>A folded paper boat. Set it on the river and it really goes: with the current, over the fall, under the bridges and down to the sea,
    /// where it gets soggy in the end. On the lake the wind takes it to the dam. In a dry bed it waits for water.</summary>
    [DefaultExecutionOrder(60)] // the hand has to be where it belongs
    public sealed class PaperBoat : HandItem
    {
        enum Way { Hand, Setting, Flying, Afloat, Ashore, Soggy, Gone }
        const int Most = 7;
        static readonly List<PaperBoat> s_All = new List<PaperBoat>(Most + 1);
        static readonly string[] s_Sails = { "cloth_coral", "cloth_mustard", "cloth_teal", "cloth_sky", "cloth_plum" };
        static int s_Made;

        Way way;
        Vector3 v, from, to, spot;
        Vector3 spin;
        Sway bob, roll, pitch;
        Fire candle;
        float age, afloat, sea, fold, set, yaw, yawV, lane, slope, look, gust, lonely, gone, trickle, surface;
        int segment = -1, hops;
        bool arrived, salty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { s_All.Clear(); s_Made = 0; }

        public override string Prompt => "Pick up the boat";
        public override string HeldPrompt => Shore(Player.Current, out spot) ? "Set it on the water" : "Carry the boat to the water";
        public override bool Available => base.Available && (way == Way.Afloat || way == Way.Ashore);
        public override float Range => 1.9f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.2f;
        protected internal override bool Busy => way != Way.Ashore && way != Way.Gone;
        /// <summary>Once it is on its way it goes on, whether somebody is near or not.</summary>
        protected internal override bool Roams => Busy;

        internal static PaperBoat Fold(Vector3 at, Quaternion turn)
        {
            // the oldest one afloat has seen enough
            for (int i = 0, n = 0; i < s_All.Count; i++) if (s_All[i].way != Way.Gone && ++n >= Most) { s_All[0].Sink(); break; }
            var g = ThingShapes.Draw("paper boat", Shape(), null, null);
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("paper"), ThingShapes.Paint(s_Sails[s_Made++ % s_Sails.Length]) };
            r.enabled = true;
            g.transform.SetPositionAndRotation(at, turn);
            var b = g.AddComponent<PaperBoat>();
            b.lane = Random.Range(-0.22f, 0.22f);
            b.way = Way.Hand;
            g.transform.localScale = new Vector3(1f, 0.04f, 1f);
            s_All.Add(b);
            return b;
        }

        internal static Mesh Shape() => PlayMesh.Get("Paper boat", m =>
        {
            Vector3 bow = new Vector3(0f, 0.105f, 0.205f), stern = new Vector3(0f, 0.105f, -0.205f), fore = new Vector3(0f, 0f, 0.115f), aft = new Vector3(0f, 0f, -0.115f);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 rim = new Vector3(0.078f * s, 0.072f, 0f), floor = new Vector3(0.034f * s, 0.004f, 0f);
                m.Paint = new Color(1f, s > 0 ? 0.62f : 0.42f, 0.1f, 0f);
                void Fold(Vector3 a, Vector3 b, Vector3 c) { if (s > 0) m.Sheet(a, c, b, 0.78f); else m.Sheet(a, b, c, 0.78f); }
                Fold(rim, stern, aft);
                Fold(rim, aft, floor);
                Fold(rim, floor, fore);
                Fold(rim, fore, bow);
                m.Paint = new Color(0.9f, 0.5f, 0.1f, 0f);
                Fold(floor, aft, new Vector3(0f, 0.003f, 0f));
                Fold(floor, new Vector3(0f, 0.003f, 0f), fore);
            }
            m.NextPart();
            for (int s = -1; s <= 1; s += 2)
            {
                m.Paint = new Color(1f, s > 0 ? 0.6f : 0.45f, 0.1f, 0f);
                Vector3 top = new Vector3(0f, 0.205f, 0f), front = new Vector3(0f, 0.03f, 0.11f), back = new Vector3(0f, 0.03f, -0.11f), belly = new Vector3(0.026f * s, 0.03f, 0f);
                if (s > 0) { m.Sheet(top, front, belly); m.Sheet(top, belly, back); } else { m.Sheet(top, belly, front); m.Sheet(top, back, belly); }
            }
        });

        void Start() => candle = new Fire(transform, new Vector3(0f, 0.085f, 0.115f), 0.045f, 1, 0.75f, 4f, 0.42f);

        // ---------------------------------------------------------------- in the hand
        protected override Vector3 Toss(Vector3 aim, float charge) => aim * Mathf.Lerp(2.5f, 6.5f, charge) + Vector3.up * 1.2f;
        protected override void Taken() { way = Way.Hand; segment = -1; hops = 0; afloat = sea = lonely = 0f; arrived = salty = false; bob = roll = pitch = default; }
        protected override void Thrown(Vector3 at, Vector3 velocity) => Launch(velocity, Random.insideUnitSphere * 160f);
        protected override void Dropped(Vector3 at) { transform.position = at; Launch(Vector3.zero, Vector3.zero); }

        void Launch(Vector3 velocity, Vector3 tumble)
        {
            way = Way.Flying;
            v = velocity;
            spin = tumble;
            yaw = transform.eulerAngles.y;
            fold = 1f;
            transform.localScale = Vector3.one;
        }

        protected override void Act(IPlayer player)
        {
            if (!Shore(player, out spot))
            {
                Hud.Screen?.Hint(Island.RiverFill < 0.3f ? "No water here. The river is still asleep." : "It needs water.", 2.8f);
                return;
            }
            player.LookAt(spot, 1.2f);
            Empty();
            way = Way.Setting;
            from = transform.position;
            to = spot;
            set = 0f;
            yaw = Yaw(player.Forward);
            Sfx.Play("page_turn", from, 0.3f, 1.4f, 12f);
        }

        /// <summary>The first water ahead that a person could reach down to, and that is deep enough to carry a boat and not only to wet the stones.</summary>
        static bool Shore(IPlayer player, out Vector3 at)
        {
            at = default;
            if (player == null || !Island.Ready) return false;
            Vector3 feet = player.Position, f = player.Forward;
            float best = 0.05f;
            for (float d = 0.55f; d < 3f && best < 0.25f; d += 0.35f)
            {
                Vector3 p = feet + f * d;
                if (!WaterSurface.TryGet(p, out float level, out _) || level < feet.y - 3.6f || level > feet.y + 1.3f) continue;
                float deep = level - Island.Height(p.x, p.z);
                if (deep < best) continue;
                best = deep;
                at = new Vector3(p.x, level, p.z);
            }
            return best > 0.05f;
        }

        void LateUpdate()
        {
            if (!Carried || !Player.Exists) return;
            transform.rotation = Quaternion.LookRotation(Player.Current.Forward, Vector3.up) * Quaternion.Euler(-6f, 0f, 4f);
        }

        // ---------------------------------------------------------------- on its way
        protected override void Tick(float dt)
        {
            age += dt;
            if (fold < 1f)
            {
                fold = Mathf.Min(1f, fold + dt * 2.2f);
                float e = Ease(fold);
                transform.localScale = new Vector3(Mathf.Lerp(1.25f, 1f, e), Mathf.Lerp(0.04f, 1f, e * (1f + 0.25f * Mathf.Sin(e * Mathf.PI))), Mathf.Lerp(1.15f, 1f, e));
            }
            switch (way)
            {
                case Way.Setting:
                    set = Mathf.Min(1f, set + dt / 0.5f);
                    transform.SetPositionAndRotation(Vector3.Lerp(from, to, Ease(set)) + Vector3.up * (0.35f * Mathf.Sin(set * Mathf.PI)), Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, yaw, 0f), dt * 10f));
                    if (set >= 1f) { Meet(Vector3.zero); v = Flat(to - from).normalized * 0.8f; } // and a little push
                    break;
                case Way.Flying: Fly(dt); break;
                case Way.Afloat: Float(dt); break;
                case Way.Ashore: Wait(dt); break;
                case Way.Soggy:
                    gone += dt;
                    pitch.Step(dt, 6f, 2f, 2.4f);
                    transform.position += (Vector3.down * (0.05f + gone * 0.05f) + v * 0.4f) * dt;
                    transform.rotation = Quaternion.Euler(pitch.X * 50f, yaw, roll.X * 40f);
                    if (gone > 3.4f) Go();
                    break;
            }
            if (candle == null) return;
            candle.Level = way == Way.Soggy || way == Way.Gone || fold < 1f ? 0f : Mathf.Clamp01(1.25f - Clock.Daylight * 2f) * (0.88f + 0.14f * Mathf.PerlinNoise(age * 5f, lane * 90f));
            candle.Follow();
        }

        void Meet(Vector3 speed)
        {
            way = Way.Afloat;
            hops = 0;
            segment = -1;
            surface = transform.position.y;
            float hit = Mathf.Max(0f, -speed.y);
            v = Flat(speed) * 0.5f;
            bob.X = hit > 0f ? 0.02f : 0f;
            bob.V = -0.25f - hit * 0.16f;
            roll.V += Random.Range(-1f, 1f) * (0.8f + hit * 0.2f);
            pitch.V += 0.8f + hit * 0.15f;
            Fx.Ripple(transform.position, 0.45f, 0.7f);
            Sfx.Play(hit > 3f ? "splash_small" : "skip_plip", transform.position, 0.35f, hit > 3f ? 1.5f : 1.1f, 24f);
            if (hit > 3f) Fx.Play(FxKind.Splash, transform.position, Vector3.up, 0.5f);
        }

        void Fly(float dt)
        {
            v.y -= 9.81f * dt;
            v *= Mathf.Exp(-dt * 0.9f); // it is only paper
            transform.position += v * dt;
            transform.Rotate(spin * dt, Space.World);
            spin *= Mathf.Exp(-dt * 0.6f);
            Vector3 p = transform.position;
            float floor = Island.Ready ? Island.Height(p.x, p.z) : 0f;
            if (WaterSurface.TryGet(p, out float level, out _) && level > floor)
            {
                if (p.y > level) return;
                yaw = transform.eulerAngles.y;
                transform.position = new Vector3(p.x, level, p.z);
                Meet(v);
                return;
            }
            if (Stand(p + Vector3.up * 0.3f, out Vector3 feet, transform, 0.3f, 0.6f)) floor = Mathf.Max(floor, feet.y);
            if (p.y > floor + 0.01f) return;
            if (hops < 9 && Swept(ref p, floor)) return;
            way = Way.Ashore;
            look = 0.4f;
            lonely = 0f;
            transform.position = new Vector3(p.x, floor + 0.005f, p.z);
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Quaternion.Euler(4f, 0f, 17f);
            yaw = transform.eulerAngles.y;
            Sfx.Play("page_turn", transform.position, 0.18f, 1.8f, 10f);
        }

        // On a rock in the middle of the running river or beside the fall: the water picks it up again.
        bool Swept(ref Vector3 p, float floor)
        {
            var river = RiverCourse.Current;
            if (river == null || !Island.Ready || Island.RiverFill < 0.5f) return false;
            Island.RiverAt(p.x, p.z, out _, out Vector3 flow, out _);
            if (flow == Vector3.zero || river.FillAt(river.Near(p)) < 0.5f) return false;
            hops++;
            transform.position = new Vector3(p.x, floor + 0.03f, p.z);
            v = flow * 2.6f + Flat(river.PointAt(river.Near(p)) - p).normalized * 0.7f + Vector3.up * 1.5f;
            return true;
        }

        void Wait(float dt)
        {
            if ((look -= dt) > 0f) return;
            look = 0.5f;
            if (Lifted() || Waiting) return;
            lonely += 0.5f;
            if (lonely > 25f && Player.Exists && (Player.Current.Position - transform.position).sqrMagnitude > 1600f) Go();
        }

        // Water has come to where it lies.
        bool Lifted()
        {
            Vector3 p = transform.position;
            if (!WaterSurface.TryGet(p, out float level, out _) || level <= p.y + 0.02f) return false;
            transform.position = new Vector3(p.x, level, p.z);
            Meet(Vector3.zero);
            return true;
        }

        /// <summary>It lies in the dry river bed. Somebody has set it there for the day the water comes back, so it stays.</summary>
        bool Waiting
        {
            get
            {
                if (!Island.Ready || Island.RiverFill >= 0.3f) return false;
                Vector3 p = transform.position;
                Island.RiverAt(p.x, p.z, out _, out Vector3 flow, out _);
                return flow != Vector3.zero;
            }
        }

        protected internal override void FellAsleep() { if (way == Way.Ashore && !Waiting) Go(); }

        // Nobody is near, but the river may come any time. What lies too high for it is gone for good.
        protected internal override void Dream()
        {
            if (way != Way.Ashore || Lifted()) return;
            if (Island.RiverFill > 0.99f && (RiverCourse.Current == null || RiverCourse.Current.Front > RiverCourse.Current.Length)) Go();
        }

        void Float(float dt)
        {
            Vector3 p = transform.position;
            p.y = surface;
            if (!WaterSurface.TryGet(p, out float level, out WaterKind kind) || level < Island.Height(p.x, p.z) - 0.02f)
            {
                Launch(v, Vector3.zero);
                return;
            }
            if (p.y > level + 0.5f) { Launch(v.normalized * Mathf.Max(v.magnitude * 1.1f, 5.4f), transform.right * 140f + Random.insideUnitSphere * 60f); return; } // over the edge, and clear of the rocks below
            if ((look -= dt) <= 0f) { look = 0.25f; gust = Wind.GustAt(p); }
            Vector3 stream = kind == WaterKind.River ? River(p, level, dt) : Open(p, kind, dt);
            if (Player.Exists)
            {
                Vector3 d = Flat(p - Player.Current.Position);
                float near = d.magnitude;
                if (near < 0.75f && Mathf.Abs(Player.Current.Position.y - p.y) < 1.6f) stream += (d / Mathf.Max(near, 0.05f) + Flat(Player.Current.Velocity) * 0.5f) * (1.2f - near);
            }
            for (int i = 0; i < s_All.Count; i++)
            {
                var o = s_All[i];
                if (o == this || o.way != Way.Afloat) continue;
                Vector3 d = Flat(p - o.transform.position);
                float far2 = d.sqrMagnitude;
                if (far2 < 0.16f && far2 > 1e-5f) { stream += d.normalized * 0.5f; roll.V += dt * 3f; }
            }
            v += (stream - v) * (1f - Mathf.Exp(-dt * 1.7f));
            v.y = 0f;
            Vector3 q = p + v * dt;
            float speed = v.magnitude;

            // the bow swings round to where it goes, and a paper keel is no keel at all
            if (speed > 0.08f)
            {
                float off = Mathf.DeltaAngle(yaw, Yaw(v) + 26f * (Mathf.PerlinNoise(age * 0.33f, lane * 70f) - 0.5f) * 2f);
                yawV += (off * 3.2f * Mathf.Min(speed, 1.5f) - yawV * 2.2f) * dt;
            }
            else yawV += (Mathf.PerlinNoise(age * 0.2f, lane * 40f) - 0.5f) * 14f * dt - yawV * dt;
            yaw += yawV * dt;
            float chop = 0.25f + 0.5f * speed + (kind == WaterKind.Sea ? 0.5f : 0f);
            bob.Step(dt, 70f, 6f, Mathf.Sin(age * 5.1f + lane * 50f) * 0.9f * chop);
            roll.Step(dt, 34f, 2.4f, (Mathf.PerlinNoise(age * 1.7f, lane * 30f) - 0.5f) * 9f * chop - yawV * 0.03f);
            pitch.Step(dt, 34f, 3f, (Mathf.PerlinNoise(lane * 60f, age * 1.5f) - 0.5f) * 7f * chop + slope * 26f);
            surface = Mathf.MoveTowards(surface, level, 2.5f * dt);
            transform.SetPositionAndRotation(new Vector3(q.x, surface + Mathf.Clamp(bob.X, -0.14f, 0.05f), q.z), Quaternion.Euler(pitch.X * 57f, yaw, roll.X * 57f));

            if (speed > 0.7f && (trickle -= dt * speed) <= 0f)
            {
                trickle = Random.Range(1.6f, 3f);
                Fx.Ripple(q, 0.25f, 0.35f);
                if (slope > 0.12f) Fx.Play(FxKind.Splash, q, v.normalized + Vector3.up, 0.22f);
            }
            afloat += dt; // paper only gets soggy in the water, never in the hand
            if (afloat > 620f) Sink(); // from the lake to the sea takes about seven minutes
        }

        // Down the river: its own lane, quicker where the bed falls.
        Vector3 River(Vector3 p, float level, float dt)
        {
            salty = false;
            var r = Island.Data.river;
            int first = segment < 0 ? 0 : Mathf.Max(0, segment - 3), last = segment < 0 ? r.Length - 2 : Mathf.Min(r.Length - 2, segment + 6);
            float best = float.MaxValue, side = 0f, wide = 4f;
            Vector3 along = Vector3.forward;
            for (int i = first; i <= last; i++)
            {
                float dx = r[i + 1].x - r[i].x, dz = r[i + 1].z - r[i].z, len = Mathf.Max(Mathf.Sqrt(dx * dx + dz * dz), 0.01f);
                float t = Mathf.Clamp01(((p.x - r[i].x) * dx + (p.z - r[i].z) * dz) / (len * len)), ex = p.x - r[i].x - dx * t, ez = p.z - r[i].z - dz * t, d = ex * ex + ez * ez;
                if (d >= best) continue;
                best = d;
                segment = i;
                along = new Vector3(dx / len, 0f, dz / len);
                side = ex * along.z - ez * along.x; // metres to the right of the middle
                wide = Mathf.Lerp(r[i].w, r[i + 1].w, t);
            }
            Vector3 ahead = p + along * 1.4f;
            float drop = WaterSurface.TryGet(ahead, out float next, out _) ? Mathf.Max(0f, level - next) / 1.4f : 0f;
            slope += (Mathf.Min(drop, 0.8f) - slope) * Mathf.Min(1f, dt * 6f);
            var course = RiverCourse.Current;
            float s = course != null ? course.Near(p) : 0f, run = Mathf.Clamp01((course != null ? course.RunAt(s) : Island.RiverFill) * 1.2f), fast = Mathf.Clamp(0.65f + drop * 7f, 0.65f, 3.4f) * run;
            if (run < 0.05f) return Deeper(p, level, 0.12f) * 0.4f; // a puddle in the dry bed: there it lies and turns, and waits for the river
            float want = lane * wide + Mathf.Sin(age * 0.23f + lane * 40f) * wide * 0.08f;
            Vector3 right = new Vector3(along.z, 0f, -along.x);
            float dodge = course != null ? RiverBed.Dodge(s, side, 0.22f) : 0f; // round the rocks and past the mill wheel
            return along * fast + right * Mathf.Clamp(Mathf.Clamp((want - side) * 0.55f, -1.1f, 1.1f) * (dodge != 0f ? 0.25f : 1f) + dodge, -2f, 2f);
        }

        // On the lake and the sea the wind decides. The lake leaks a little toward the dam once that is open.
        Vector3 Open(Vector3 p, WaterKind kind, float dt)
        {
            slope = 0f;
            Vector3 go = Wind.Direction * (0.12f + gust * 0.38f), off = Deeper(p, p.y, 0.4f);
            if (kind == WaterKind.Lake && Island.RiverFill > 0.5f && Island.HasPlace("sluice"))
            {
                // first to the narrow arm of the lake, then down it to the gate
                Vector3 dam = Island.Place("sluice"), gate = Flat((p.z > dam.z + 24f ? dam + new Vector3(2f, 0f, 23f) : dam + new Vector3(0f, 0f, -0.6f)) - p);
                float far = Flat(dam - p).magnitude;
                go = go * (0.5f * Mathf.Min(1f, 0.35f + far / 160f)) + gate.normalized * (0.6f + 0.9f * Mathf.Clamp01(1f - far / 45f));
                // Where the pull south meets the bank head on, slide along it toward the gate.
                if (off.z > 0f && Vector3.Dot(go, off) < 0f) go += new Vector3(off.z, 0f, -off.x) * (gate.x > 0f ? 1.8f : -1.8f);
            }
            // Between the stones at the edge a boat lay as if somebody had thrown it away, a step from the water it had been set on.
            go += off * (1.3f + Mathf.Max(0f, -Vector3.Dot(go, off)));
            if (kind != WaterKind.Sea) return go;
            if (!salty) { salty = true; sea = 0f; }
            sea += dt;
            if (segment > 5)
            {
                // out through the mouth first, then wherever it likes
                var r = Island.Data.river;
                Vector3 way = new Vector3(r[r.Length - 1].x - r[r.Length - 4].x, 0f, r[r.Length - 1].z - r[r.Length - 4].z).normalized;
                go = Vector3.Lerp(way * 0.9f, go, sea / 45f);
                if (!arrived && sea > 1.5f)
                {
                    arrived = true;
                    bool here = Player.Exists && (Player.Current.Position - p).sqrMagnitude < 3600f;
                    if (Game.Playing) Hud.Screen?.Hint(here ? "It made it to the sea." : "Somewhere, a paper boat has reached the sea.", 4.5f);
                    if (here) { Sfx.Play("chime", p, 0.4f, 1f, 60f); Player.Current.Emote("cheer"); }
                }
            }
            if (sea > 80f) Sink();
            return go;
        }

        /// <summary>Out toward deeper water, 1 long where it is only a hand deep, nothing where it is deeper than that.</summary>
        static Vector3 Deeper(Vector3 p, float level, float enough)
        {
            float deep = level - Island.Height(p.x, p.z);
            if (deep >= enough) return Vector3.zero;
            const float step = 0.8f;
            var down = new Vector3(Island.Height(p.x - step, p.z) - Island.Height(p.x + step, p.z), 0f, Island.Height(p.x, p.z - step) - Island.Height(p.x, p.z + step));
            return down.normalized * Mathf.InverseLerp(enough, 0.1f, deep);
        }

        // ---------------------------------------------------------------- the end
        void Sink()
        {
            if (way == Way.Soggy || way == Way.Gone) return;
            if (way != Way.Afloat) { Go(); return; }
            way = Way.Soggy;
            gone = 0f;
            Fx.Ripple(transform.position, 0.4f, 0.5f);
        }

        void Go()
        {
            if (way == Way.Gone) return;
            Empty();
            way = Way.Gone;
            candle?.Forget();
            s_All.Remove(this);
            Destroy(gameObject);
        }

        protected override void OnDisable() { candle?.Forget(); base.OnDisable(); }
        void OnDestroy() => s_All.Remove(this);
        protected internal override void StartOver() => Go();

#if UNITY_EDITOR
        /// <summary>For robots: lays a boat down there. Report tells how all of them are doing.</summary>
        internal static string Lay(Vector3 at) { Fold(at, Quaternion.identity).Launch(Vector3.zero, Vector3.zero); return Report(); }
        internal static string Report() => $"{s_All.Count} boats. " + string.Join(". ", s_All.ConvertAll(b => $"{b.way} at {b.transform.position:F1}, {b.afloat:F0} s afloat"));
#endif
    }
}
