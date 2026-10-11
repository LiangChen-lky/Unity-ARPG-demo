using UnityEngine;

public readonly struct MechaHorizontalSample
{
    public readonly Vector3 VelocityXZ;
    public readonly float DeltaYaw;

    public MechaHorizontalSample(Vector3 velocityXZ, float deltaYaw)
    {
        velocityXZ.y = 0f;
        VelocityXZ = velocityXZ;
        DeltaYaw = deltaYaw;
    }
}
