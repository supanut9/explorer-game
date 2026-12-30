using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Benches, stools, logs, picnic tables and blankets, pier edges: anywhere a person can sit down and stop for a
    /// while. Holding the button lets the hours go by. On an empty marker people sit right at its origin, facing +Z.</summary>
    [DisallowMultipleComponent]
    public class Seat : Mount
    {
        /// <summary>Island hours that pass per real second right now, up to 0.5. Raised while it changes, 0 at the end.
        /// The seat moves Clock.Hour itself, so listeners only have to make the sky look good while it hurries.</summary>
        public static event Action<float> TimeWish;
        internal const float Fastest = 6f / 12f;

        [Tooltip("Where people sit: x y z in the axes of the model, w the way they face in degrees. Empty: worked out from the model.")]
        public Vector4[] places;
        public PlayerPose pose = PlayerPose.SitBench;

        static float s_Told;
        static int s_Hour = -1;
        Vector3 cameFrom, sitAt; // in the axes of the seat
        float walking, hurry;
        int chosen;
        Quaternion stands;
        Vector3 axis;
        Sway rock;            // degrees
        float gives;
        bool sat, rocking;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { TimeWish = null; s_Told = 0f; s_Hour = -1; }

        public override string Prompt => "Sit";
        public override float Range => 1.6f;
        public override Vector3 Focus { get { Choose(Player.Exists ? Player.Current.Position : transform.position, out Vector3 at, out _); return at + Vector3.up * 0.35f; } }
        protected virtual string SitSound => "wood_creak";
        /// <summary>False when the legs do something else than getting up, such as rocking the chair.</summary>
        protected virtual bool WalksOff => true;
        public override bool Available => base.Available && Free();

        // A stool with a villager on it is not a place for the player.
        bool Free()
        {
            if (places == null) return true;
            foreach (var p in places) if (!VillagerSystem.Taken(transform.TransformPoint(p))) return true;
            return places.Length == 0;
        }

        /// <summary>The nearest place on wood, for villagers. Benches are dug in where the land slopes, so the ground does not tell how high they are. False without a seat there.</summary>
        internal static bool Wood(Vector3 at, out Vector3 wood)
        {
            wood = at;
            float best = 0.7f * 0.7f;
            var all = All;
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i] is Seat s) || s.pose != PlayerPose.SitBench || (s.transform.position - at).sqrMagnitude > 9f) continue;
                if (s.places == null || s.places.Length == 0) s.places = s.Work();
                foreach (var p in s.places)
                {
                    Vector3 place = s.transform.TransformPoint(p);
                    float d = Flat(place - at).sqrMagnitude;
                    if (d < best && Mathf.Abs(place.y - at.y) < 0.4f) { best = d; wood = place; }
                }
            }
            return best < 0.7f * 0.7f;
        }

        protected virtual void Start()
        {
            if (places == null || places.Length == 0) places = Work();
            stands = transform.localRotation;
            // Three thin legs give more than a bench does, and a log rolls a little.
            gives = carried ? 0f : Called("stool") ? 2.6f : Called("log") ? 2.2f : Called("bench") ? 0.7f : 0f;
        }

        // Wood takes the weight, gives a little and comes back. facing: the way somebody leans, in the axes of the seat.
        void Rock(Vector3 facing, float hard)
        {
            if (gives <= 0f || facing.sqrMagnitude < 0.01f) return;
            Vector3 over = gives > 2.5f ? Vector3.Cross(Vector3.up, Flat(facing).normalized) : facing.z >= 0f ? Vector3.right : Vector3.left;
            if (!rocking) axis = over; // it keeps its axis until it is still again, or it would jump
            rock.V += gives * 14f * hard * (Vector3.Dot(axis, over) < 0f ? -1f : 1f);
            rocking = true;
        }

        protected override void Live(float dt)
        {
            if (gives <= 0f) return;
            if (Ridden && Settled && !sat)
            {
                sat = true;
                Rock(transform.InverseTransformDirection(-Rider.Forward), 1f);
                Sfx.Play(SitSound, transform.TransformPoint(sitAt), 0.22f, 1.25f * Vary(), 14f);
            }
            if (!rocking) return;
            rock.Step(dt, 170f, 7f);
            if (Mathf.Abs(rock.X) < 0.01f && Mathf.Abs(rock.V) < 0.15f) { rock = default; rocking = false; }
            transform.localRotation = stands * Quaternion.AngleAxis(rock.X, axis);
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (gives <= 0f) return;
            Rock(transform.InverseTransformDirection(velocity), Mathf.Clamp(velocity.magnitude * 0.15f, 0.2f, 1.5f));
            Sfx.Play(SitSound, point, Mathf.Clamp01(velocity.magnitude * 0.07f), 1.1f * Vary(), 20f);
        }

        // Finds out where a model can be sat on. Good for anything that looks like a seat; the builder can always say it better.
        Vector4[] Work()
        {
            if (!Measure(transform, transform, out Bounds box)) return new[] { Vector4.zero };
            Vector3 c = box.center, e = box.extents;
            float ground = box.min.y;
            if (Called("pier")) return new[] { new Vector4(-0.95f, 0.1f, 1.88f, 0f), new Vector4(-0.15f, 0.1f, 1.88f, 0f) }; // on the kerb at the far end, feet over the sea
            if (Called("gazebo"))
            {
                // The round bench inside, facing the middle, between the cushions.
                var round = new Vector4[s_Round.Length];
                for (int i = 0; i < round.Length; i++)
                {
                    float a = s_Round[i] * Mathf.Deg2Rad;
                    round[i] = new Vector4(-Mathf.Cos(a) * 1.56f, 0.82f, -Mathf.Sin(a) * 1.56f, Mathf.Atan2(Mathf.Cos(a), Mathf.Sin(a)) * Mathf.Rad2Deg);
                }
                return round;
            }
            if (Called("picnic"))
            {
                if (box.size.y < 0.55f)
                {
                    pose = PlayerPose.SitGround; // a blanket
                    Vector4 On(float x) => new Vector4(x, 0.03f + Draped.Rise(transform, transform.TransformPoint(new Vector3(x, 0f, c.z + e.z * 0.76f))), c.z + e.z * 0.76f, 0f);
                    return new[] { On(c.x - e.x * 0.3f), On(c.x + e.x * 0.36f) }; // on the front edge, clear of the cups
                }
                float x = e.x * 0.42f, z = e.z - 0.17f, y = ground + 0.45f;
                return new[] { new Vector4(c.x - x, y, c.z + z, 180f), new Vector4(c.x + x, y, c.z + z, 180f), new Vector4(c.x - x, y, c.z - z, 0f), new Vector4(c.x + x, y, c.z - z, 0f) };
            }
            int n = Mathf.Clamp(Mathf.RoundToInt((box.size.x - 0.3f) / 0.55f), 1, 5);
            var found = new Vector4[n];
            float depth = box.size.z > 0.5f && box.size.y > 0.6f ? c.z + e.z * 0.25f : c.z; // with a back rest the seat is the front part
            for (int i = 0; i < n; i++)
            {
                float x = n == 1 ? c.x : Mathf.Lerp(box.min.x + 0.42f, box.max.x - 0.42f, i / (n - 1f));
                found[i] = new Vector4(x, Top(new Vector3(x, 0f, depth), box), depth, 0f);
            }
            return found;
        }

        static readonly float[] s_Round = { -25f, 10f, 95f, 122f, 178f };

        float Top(Vector3 local, Bounds box)
        {
            float guess = Mathf.Min(box.max.y, box.min.y + 0.46f), best = -1f, scale = transform.lossyScale.y;
            Vector3 from = transform.TransformPoint(new Vector3(local.x, box.max.y + 0.2f, local.z));
            foreach (var h in Physics.RaycastAll(from, -transform.up, (box.size.y + 0.4f) * scale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!Mine(h.transform, transform)) continue;
                float y = transform.InverseTransformPoint(h.point).y, up = y - box.min.y;
                if (up > 0.2f && up < 0.68f && y > best) best = y;
            }
            return best > 0f ? best : guess;
        }

        /// <summary>The place nearest to where the player stands.</summary>
        protected virtual void Choose(Vector3 from, out Vector3 at, out float yaw)
        {
            if (places == null || places.Length == 0) { at = transform.position; yaw = transform.eulerAngles.y; return; }
            float best = float.MaxValue;
            for (int i = 0; i < places.Length; i++)
            {
                Vector3 p = transform.TransformPoint(places[i]);
                float d = (p - from).sqrMagnitude;
                if (d >= best || VillagerSystem.Taken(p)) continue;
                best = d;
                chosen = i;
            }
            at = transform.TransformPoint(places[chosen]);
            yaw = transform.eulerAngles.y + places[chosen].w;
        }

        public override void Interact(IPlayer player)
        {
            cameFrom = transform.InverseTransformPoint(player.Position);
            Choose(player.Position, out Vector3 at, out float yaw);
            sitAt = transform.InverseTransformPoint(at);
            TakeHold(player, pose, transform, at, Quaternion.Euler(0f, yaw, 0f));
            walking = hurry = 0f;
            Sfx.Play(SitSound, at, 0.35f, Vary(), 18f);
            if (Room != null) Frame(3.1f, 1.35f, 62f); else Frame(5.6f, 1.5f, 52f);
            if (pose != PlayerPose.SitGround) ShareView(yaw, 48f); // benches stand where there is something to look at
            SatDown(player);
        }

        /// <summary>Somebody has just sat down.</summary>
        protected virtual void SatDown(IPlayer player) { }
        /// <summary>Every frame while somebody sits.</summary>
        protected virtual void Sitting(float dt) { }

        protected override void Ride(float dt)
        {
            walking = WalksOff && Rider.RawInput.sqrMagnitude > 0.35f ? walking + dt : 0f;
            bool tapped = Hand.Up && Hand.Seconds < 0.35f;
            if (Leap.Down || tapped || walking > 0.35f && Since > 0.6f) { GetUp(); return; }
            Hurry(Hand.Held && Hand.Seconds > 0.35f && Since > 1.5f, dt);
            Sitting(dt);
            if (!Ridden) return;
            // Say once in a while what the button can do, then leave the view alone.
            if (hurry > 0f || Hand.Held && Since > 1.5f) Tell("Let time pass", transform.TransformPoint(sitAt) + Vector3.up * 1.1f, Mathf.Clamp01(hurry / Fastest));
            else if (Since > 3f && Since < 10f) Tell("Hold: let time pass", transform.TransformPoint(sitAt) + Vector3.up * 1.1f, 0f);
            else Quiet();
        }

        void Hurry(bool wish, float dt)
        {
            wish &= !Clock.Paused;
            Hasten(ref hurry, wish, dt);
        }

        /// <summary>Lets the hours run while somebody wishes it, slowly at first. speed: island hours per second, up to Fastest.</summary>
        internal static void Hasten(ref float speed, bool wish, float dt)
        {
            speed = Mathf.MoveTowards(speed, wish ? Fastest : 0f, dt * (wish ? 0.28f : 0.7f));
            Announce(speed);
            if (speed <= 0f) return;
            Clock.Hour += speed * dt;
            if (Clock.Hour >= 24f) { Clock.Hour -= 24f; Clock.Day++; }
            int part = Part24(Clock.Hour);
            if (part == s_Hour) return;
            bool first = s_Hour < 0;
            s_Hour = part;
            var hud = Hud.Screen;
            if (!first && hud != null) hud.Caption(s_Times[part], 2.5f);
        }

        static readonly string[] s_Times = { "Deep night", "Early morning", "Morning", "Around noon", "Afternoon", "Late afternoon", "Evening", "Night" };
        static int Part24(float h) => h < 4.8f ? 0 : h < 7f ? 1 : h < 11f ? 2 : h < 13.5f ? 3 : h < 17.2f ? 4 : h < 19.3f ? 5 : h < 21.3f ? 6 : h < 23.6f ? 7 : 0;

        static void Announce(float speed)
        {
            if (Mathf.Approximately(speed, s_Told)) return;
            s_Told = speed;
            if (speed <= 0f) s_Hour = -1;
            TimeWish?.Invoke(speed);
        }

        void GetUp()
        {
            float yaw = Yaw(Rider.Forward);
            Vector3 side = Flat(Rider.MoveInput);
            if (side.sqrMagnitude > 0.1f && WayOut(Rider.Position, Yaw(side), 0.6f, out Vector3 feet, Highest)) { StepOff(feet, Yaw(side)); return; }
            if (Dry(Rider.Position + Rider.Forward * 0.55f, out feet)) StepOff(feet, yaw);
            else if (Dry(transform.TransformPoint(cameFrom), out feet)) StepOff(feet, yaw, 0.5f, 0.12f);
            else if (WayOut(Rider.Position, yaw, 0.8f, out feet, Highest) || WayOut(Rider.Position, yaw, 0.8f, out feet)) StepOff(feet, yaw, 0.5f, 0.12f);
            else LetGo(Vector3.up * 2.2f + Rider.Forward * 1.2f); // nowhere to stand: a small hop, into the water if need be
        }

        // Up from the stool and onto the table with the teapot: nobody gets up like that. From the edge of a pier the planks are as high as the seat.
        float Highest => Mathf.Max(transform.TransformPoint(sitAt).y + 0.03f, Rider.Position.y + 0.45f);
        bool Dry(Vector3 p, out Vector3 feet) => Stand(p, out feet, transform, 0.9f, 1.2f) && feet.y < Highest && !Wet(feet) && Fits(feet, null);

        protected override void Left()
        {
            hurry = 0f;
            Announce(0f);
            if (!sat) return;
            sat = false;
            Rock(Vector3.forward, 0.6f); // lighter again
        }

        protected override void Greet() { }
    }
}
