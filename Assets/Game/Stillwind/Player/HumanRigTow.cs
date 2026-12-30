using UnityEngine;

namespace Stillwind
{
    // Pulled through the water by something both hands hold on to. The model stands in the middle between the hands and looks where it goes;
    // everything behind the shoulders arrives a little later than the hands.
    public sealed partial class HumanRig
    {
        float m_TowPitch, m_TowYaw, m_TowKick;

        void PoseTow(float dt)
        {
            float k = m_K, fast = RigMath.Smooth(1.5f, 8f, m_PoseSpeed);
            Vector3 ahead = m_Rot * Vector3.forward;
            float pitch = Mathf.Asin(Mathf.Clamp(ahead.y, -1f, 1f)) * Mathf.Rad2Deg, yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            if (m_Fresh || m_StateTime <= 0f) { m_TowPitch = pitch; m_TowYaw = yaw; }
            m_TowPitch = RigMath.To(m_TowPitch, pitch, 0.13f, dt);
            m_TowYaw = yaw - RigMath.To(Mathf.DeltaAngle(m_TowYaw, yaw), 0f, 0.13f, dt);
            float late = Mathf.Clamp(pitch - m_TowPitch, -45f, 45f), wide = Mathf.Clamp(Mathf.DeltaAngle(m_TowYaw, yaw), -30f, 30f);
            m_TowKick += dt * RigMath.Tau * Mathf.Lerp(0.9f, 1.7f, fast);
            float rock = Mathf.Sin(m_Time * 7.1f + Seed), slow = Mathf.Sin(m_Time * 1.7f + Seed);

            float torso = Mathf.Lerp(52f, 79f, fast) + 0.45f * late + 1.2f * rock * fast;
            m_HipPitch = torso;
            m_HipYaw = -0.4f * wide;
            m_HipRoll = 0f;
            m_HipTwist = 5f * slow;
            SetChest(0f, torso - Mathf.Lerp(8f, 15f, fast), 0f);
            Vector3 shoulders = new Vector3(0f, Mathf.Lerp(-0.13f, -0.075f, fast) + 0.006f * rock * fast, -0.315f) * k, spine = m_P0[ArmL] - m_P0[Hips];
            spine.x = 0f;
            Quaternion body = RigMath.Ypr(m_HipYaw, torso - 7f, 0f);
            PutHips(shoulders - body * spine);
            Vector3 hips = m_P0[Hips] + m_HipShift;

            float trail = Mathf.Lerp(34f, 86f, fast) + 0.9f * late;
            Quaternion side = RigMath.Y(-0.9f * wide);
            for (int s = 0; s < 2; s++)
            {
                float d = Side(s), kick = Mathf.Sin(m_TowKick + s * Mathf.PI) * Mathf.Lerp(13f, 7f, fast);
                Quaternion leg = side * RigMath.Z(d * 4f) * RigMath.X(Mathf.Clamp(trail + kick, 0f, 140f));
                m_AnkleGoal[s] = hips + leg * new Vector3(d * 0.065f, -0.472f + 0.012f * Mathf.Cos(m_TowKick + s * Mathf.PI), 0f) * k;
                m_FootGoal[s] = side * RigMath.About(m_RollAxis[s], trail + 40f + 0.6f * kick);
                m_Knee[s] = body * new Vector3(d * 0.25f, 0f, 1f);
                m_Arm[s] = new Arm(150f, 12f, 0f, 18f);
                m_Elbow[s] = new Vector3(d * 0.9f, -0.25f, 0.30f);
                m_ShoulderUp[s] = 14f;
                m_ShoulderFwd[s] = 9f;
            }
            m_HeadPitch = Mathf.Lerp(2f, 9f, fast);
            m_NeckLimit = 70f;
            m_LookFree = 0.6f;
        }
    }
}
