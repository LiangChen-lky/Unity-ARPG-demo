using UnityEngine;

/// <summary>
/// 曲线采样结果：水平速度（世界 xz）与本物理步应施加的偏航增量。
/// 由 MechaMotionCurve 产出，MechaThruster 负责写入刚体。
/// </summary>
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
