using UnityEngine;

namespace Stillwind
{
    /// <summary>The ladder at the end of a pier. Whoever swims at it a little askew would slip past the rungs and end up under the planks,
    /// so there is a pane behind them that nobody sees. Swimming on against it leads up, see PlayerMotor.Paddle.</summary>
    [DisallowMultipleComponent]
    public sealed class Ladder : MonoBehaviour
    {
        void Awake()
        {
            var hidden = new GameObject("col_rail_pane"); // the camera looks through everything of this name
            hidden.transform.SetParent(transform, false);
            var pane = hidden.AddComponent<BoxCollider>();
            pane.center = new Vector3(-3.08f, -1.2f, -0.15f); // in the axes of pier_end
            pane.size = new Vector3(0.06f, 2.2f, 1.7f);
        }
    }
}
