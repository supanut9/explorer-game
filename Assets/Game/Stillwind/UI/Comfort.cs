using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>Larger words, and a camera that keeps calm. For eyes that are tired and stomachs that are not made for gliding.</summary>
    public static class Comfort
    {
        public static bool LargeText, CalmCamera;

        static CameraRig s_Rig;
        static float s_Sprint, s_Glide, s_Return;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { LargeText = CalmCamera = false; s_Rig = null; }

        /// <summary>Call when a setting has changed or another camera may have come.</summary>
        internal static void Apply(VisualElement root)
        {
            root.EnableInClassList("large", LargeText);
            if (!(Cam.Rig is CameraRig rig) || rig == null) return;
            if (s_Rig != rig)
            {
                s_Rig = rig;
                s_Sprint = rig.Feel.sprintFov;
                s_Glide = rig.Feel.glideFov;
                s_Return = rig.Feel.returnSpeed;
            }
            rig.Feel.sprintFov = CalmCamera ? 0f : s_Sprint;
            rig.Feel.glideFov = CalmCamera ? 0f : s_Glide;
            rig.Feel.returnSpeed = CalmCamera ? s_Return * 0.4f : s_Return;
        }
    }
}
