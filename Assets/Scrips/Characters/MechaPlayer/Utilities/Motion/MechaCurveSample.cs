using UnityEngine;

public readonly struct MechaCurveSample
{
    public readonly Vector3 VelocityXZ;
    public readonly float DeltaYaw;

    public MechaCurveSample(Vector3 velocityXZ, float deltaYaw)
    {
        velocityXZ.y = 0f;
        VelocityXZ = velocityXZ;
        DeltaYaw = deltaYaw;
    }
}
