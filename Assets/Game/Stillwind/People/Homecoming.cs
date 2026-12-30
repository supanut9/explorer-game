using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>The last steps of somebody's day: they open their door, go round their furniture and sit down in their own chair. Outdoors there is a grid for
    /// walking, but it ends at the doorstep. Before, they stood there until nobody looked.</summary>
    sealed class Homecoming
    {
        const float Patience = 2.5f; // seconds they wait for somebody who stands in the way

        readonly Home home;
        readonly Transform chair;
        readonly List<Vector3> way;
        int step;
        float speed, sit, waited;
        Vector3 front;

        public Vector3 Position { get; private set; }
        public float Yaw { get; private set; }
        public bool Seated => sit > 0.5f;
        public bool Done => sit >= 1f;
        /// <summary>Over the threshold.</summary>
        public bool Within => step > 1;
        /// <summary>The player sits in their chair, and they stand there and wait.</summary>
        public bool Stands { get; private set; }

        /// <summary>Null when there is no way in.</summary>
        public static Homecoming Begin(Home home, Vector3 from, float yaw, out Transform chair)
        {
            var way = home.WayIn(out chair);
            return way == null ? null : new Homecoming(home, chair, way, from, yaw);
        }

        Homecoming(Home home, Transform chair, List<Vector3> way, Vector3 from, float yaw)
        {
            this.home = home; this.chair = chair; this.way = way;
            Position = front = from;
            Yaw = yaw;
        }

        public void Tick(float dt, float pace, IPlayer player, bool talks)
        {
            Vector3 behind = home.Door.Focus - Position;
            behind.y = 0f;
            if (step < 2) home.Door.Open(1.6f);
            else if (step < way.Count && behind.sqrMagnitude < 1.15f * 1.15f) home.Door.Open(0.5f); // they may be stopped right on the threshold
            Vector3 toPlayer = player != null ? player.Position - Position : Vector3.up * 1000f;
            if (step >= way.Count) { SitDown(dt); return; }

            Vector3 to = way[step] - Position;
            to.y = 0f;
            float far = to.magnitude;
            if (far < 0.05f)
            {
                front = Position;
                step++;
                if (step == way.Count) home.KeepChair();
                return;
            }
            Vector3 dir = to / far, door = home.Door.Focus - Position;
            door.y = 0f;
            Stands = home.Occupied && step > 1 && door.magnitude > 1.15f; // clear of the door, and no further
            bool stop = talks || Stands || step == 1 && home.Door.Ajar < 0.75f;
            if (!stop && player != null && waited < Patience && Walker.Ahead(toPlayer, dir, 0.9f, 0.16f)) { stop = true; waited += dt; }
            speed = Mathf.MoveTowards(speed, stop ? 0f : step == way.Count - 1 ? Mathf.Min(pace, Mathf.Sqrt(5f * far)) : pace, dt * (stop ? 9f : 4f));
            Turn((talks || Stands) && toPlayer.sqrMagnitude < 40f ? toPlayer : dir, dt);
            Vector3 p = Position + dir * Mathf.Min(speed * dt, far);
            p.y = Position.y;
            p.y = Mathf.MoveTowards(p.y, Tread(p), dt * 1.8f);
            Position = p;
        }

        void SitDown(float dt)
        {
            sit = Mathf.MoveTowards(sit, 1f, dt * (sit > 0f || Mathf.Abs(Mathf.DeltaAngle(Yaw, chair.eulerAngles.y)) < 40f ? 1.9f : 0f)); // turn round first
            Turn(chair.forward, dt);
            Position = Vector3.Lerp(front, chair.position, Mathf.SmoothStep(0f, 1f, sit));
        }

        void Turn(Vector3 to, float dt)
        {
            if (to.x * to.x + to.z * to.z > 0.0001f) Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-dt * 8f));
        }

        /// <summary>The land, a step or the floor of the room.</summary>
        internal static float Tread(Vector3 at)
        {
            float y = Island.Height(at.x, at.z);
            if (Physics.Raycast(at + Vector3.up * 0.55f, Vector3.down, out RaycastHit h, 1.4f, 1, QueryTriggerInteraction.Ignore) && h.normal.y > 0.6f) y = Mathf.Max(y, h.point.y);
            return y;
        }

        /// <summary>Can one walk straight from here to there, up the steps and between the posts?</summary>
        public static bool Open(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from, p = from;
            way.y = 0f;
            int n = Mathf.CeilToInt(way.magnitude / 0.08f);
            for (int i = 1; i <= n; i++)
            {
                Vector3 q = from + way * ((float)i / n);
                q.y = p.y;
                q.y = Tread(q);
                if (Mathf.Abs(q.y - p.y) > 0.26f || Physics.CheckCapsule(q + Vector3.up * 0.49f, q + Vector3.up * 1.2f, 0.2f, 1, QueryTriggerInteraction.Ignore)) return false;
                p = q;
            }
            return true;
        }
    }
}
