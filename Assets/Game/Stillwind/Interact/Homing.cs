using UnityEngine;

namespace Stillwind
{
    /// <summary>Remembers where a thing belongs. Things that were pushed about may stay where they are for a while, but one day,
    /// when nobody is looking at either end, somebody has tidied up. In front of a door that day comes soon.</summary>
    struct Homing
    {
        const float Patience = 90f, InTheWay = 12f;
        Vector3 at;
        Quaternion turn;
        float since, look;
        bool away, asked, blocks;

        public void Remember(Transform t) { at = t.position; turn = t.rotation; away = false; }

        /// <summary>It is moving right now, or somebody has just used it.</summary>
        public void Moved() { away = true; asked = false; since = Time.time; }

        /// <summary>True when it is time to go home and nobody would see it happen.</summary>
        public bool Due(Vector3 now)
        {
            if (!away || Time.time < look) return false;
            look = Time.time + 1.3f;
            if ((now - at).sqrMagnitude < 0.6f) return false;
            if (!asked && Time.time - since > 2f) { asked = true; blocks = Blocks(now); }
            return Time.time - since > (blocks ? InTheWay : Patience) && !Seen(now) && !Seen(at);
        }

        public void Return(Transform t) { t.SetPositionAndRotation(at, turn); away = false; }

        static bool Blocks(Vector3 p)
        {
            var all = Interactable.All;
            for (int i = 0; i < all.Count; i++) if (all[i] is Door d && (d.Focus - p).sqrMagnitude < 2.6f * 2.6f) return true;
            return false;
        }

        static bool Seen(Vector3 p)
        {
            if (!Player.Exists || (Player.Current.Position - p).sqrMagnitude < 18f * 18f) return true;
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            if (cam == null) return false;
            Vector3 to = p - cam.transform.position;
            float far = to.magnitude;
            return far < 150f && Vector3.Dot(to, cam.transform.forward) > far * 0.5f;
        }
    }
}
