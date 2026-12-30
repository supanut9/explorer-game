using UnityEngine;

namespace Stillwind
{
    /// <summary>Writes a place into the journal when the player really gets there.</summary>
    public sealed class PlaceWatcher : MonoBehaviour
    {
        // journal entry, place on the map, how near on the map, how much height difference still counts
        static readonly (string id, string place, float near, float high)[] s_Spots =
        {
            ("village", "plaza", 36f, 30f), ("forest", "giant_tree", 88f, 40f), ("cherry", "cherry", 42f, 25f), ("waterfall", "waterfall", 22f, 22f),
            ("ruins", "ruins", 24f, 20f), ("viewpoint", "viewpoint", 20f, 14f), ("islet", "islet", 20f, 12f),
        };
        float wait = 2f;

        void Update()
        {
            if ((wait -= Time.deltaTime) > 0f) return;
            wait = 0.5f;
            if (!Game.Playing || !Player.Exists || !Island.Ready) return;
            var player = Player.Current;
            if (player.State != MoveState.Ground && player.State != MoveState.Attached) return; // from the water or from the air it is only a coast
            Vector3 p = player.Position;
            var eye = Cam.Rig != null ? Cam.Rig.Camera : null;
            Vector3 look = eye != null ? eye.transform.forward : player.Forward;
            look.y = 0f;
            look.Normalize();
            foreach (var s in s_Spots)
            {
                if (Progress.Found(s.id) || !Island.HasPlace(s.place)) continue;
                Vector3 c = Island.Place(s.place);
                if (s.id == "waterfall" && !Progress.IsAwake(Landmark.Sluice)) continue; // there is no water in it yet
                Vector3 to = c - p;
                to.y = 0f;
                if (to.sqrMagnitude > s.near * s.near * 0.2f && Vector3.Dot(to.normalized, look) < 0.6f) continue; // it lies behind the player
                // Flying over at a great height is not a visit.
                if (Island.FlatDistance(s.place, p) < s.near && Mathf.Abs(p.y - c.y) < s.high) Progress.Discover(s.id);
            }
        }
    }
}
