using UnityEngine;

namespace Stillwind
{
    /// <summary>For robots and tests: is the lens somewhere it should never be, behind the walls of a room or inside of something solid?</summary>
    public static class LensCheck
    {
        static readonly Vector3[] s_Six = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };

        /// <summary>Null when all is well, otherwise what is wrong.</summary>
        public static string Wrong()
        {
            var camera = Camera.main;
            if (camera == null || !Player.Exists) return null;
            Vector3 eye = camera.transform.position;
            Home home = Home.Now;
            if (home != null && (home.Door == null || home.Door.Ajar <= 0f))
            {
                Vector3 low = eye; // under a pointed roof there is room above the walls, too
                low.y = home.transform.TransformPoint(home.Floor).y + 1f;
                if (!home.Holds(low, 0.1f)) return $"outside of {home.Id}";
            }
            if (home != null && home.TryGetComponent(out MeshRenderer walls))
                foreach (Material m in walls.sharedMaterials) if (m != null && m.IsKeywordEnabled("_UNVEIL")) return $"looking through the walls of {home.Id}";
            // The solid shapes of furniture are plain boxes, a little larger than what one sees. To graze the corner of one shows nothing.
            return Buried(eye, out string what, home != null ? 0.05f : 0f) ? "in " + what : null;
        }

        /// <summary>Null when the explorer is in the picture, otherwise why not.</summary>
        public static string Unseen()
        {
            var camera = Camera.main;
            if (camera == null || !(Player.Current is PlayerActor me) || me.Head == null) return null;
            Vector3 head = camera.WorldToViewportPoint(me.Head.position), belt = camera.WorldToViewportPoint(me.Position + Vector3.up * 0.7f);
            bool In(Vector3 p) => p.z > 0f && p.x > 0.02f && p.x < 0.98f && p.y > 0.02f && p.y < 0.98f;
            return !In(head) && !In(belt) ? "the explorer is not in the picture" : me.Drawn < 0.5f ? $"only {me.Drawn * 100f:F0} % of the explorer is drawn" : null;
        }

        /// <summary>Inside of something solid: whichever way one looks, the first surface is one seen from behind. deep: so far below that surface, in metres.</summary>
        public static bool Buried(Vector3 p, out string what, float deep = 0f)
        {
            what = "";
            int behind = 0;
            bool before = Physics.queriesHitBackfaces;
            foreach (Vector3 way in s_Six)
            {
                Physics.queriesHitBackfaces = true;
                bool any = Physics.Raycast(p, way, out RaycastHit first, 4f, 1, QueryTriggerInteraction.Ignore);
                Physics.queriesHitBackfaces = false;
                if (!any || Veil.Yields(first.collider) || Physics.Raycast(p, way, out RaycastHit front, 4f, 1, QueryTriggerInteraction.Ignore) && front.distance < first.distance + 0.002f) continue;
                if (first.distance < deep) { what = ""; Physics.queriesHitBackfaces = before; return false; }
                behind++;
                what = first.collider.name + " of " + first.collider.transform.root.name;
            }
            Physics.queriesHitBackfaces = before;
            return behind >= 4;
        }

        /// <summary>Everything about the moment, for the notes.</summary>
        public static string Moment()
        {
            var rig = Cam.Rig as CameraRig;
            Home home = Home.Now;
            Vector3 eye = Camera.main.transform.position, feet = Player.Current.Position;
            string At(Vector3 p) => home != null ? (home.transform.InverseTransformPoint(p) - home.Floor).ToString("F2") : p.ToString("F2");
            Vector3 way = Camera.main.transform.forward;
            return $"lens {At(eye)}, looks {(home != null ? home.transform.InverseTransformDirection(way) : way).ToString("F2")}, feet {At(feet)}{(home != null && home.Door != null ? $", door {home.Door.Ajar:F2} open" : "")}, {1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f):F0} pictures a second{(rig != null ? ", " + rig.Notes : "")}";
        }
    }
}
