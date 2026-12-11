using UnityEngine;

public class MechaRuntimeData
{
    public MechaIntent Intent { get; set; }

    public float HorizontalSpeed { get; set; }

    public MechaVerticalPolicy VerticalPolicy { get; set; } = MechaVerticalPolicy.GroundFloat;

    public float TargetRotationAngle { get; set; }

    public float DampedTargetRotationPassedTime { get; set; }

    private float dampedTargetRotationVelocity;

    public ref float DampedTargetRotationVelocity => ref dampedTargetRotationVelocity;

    public bool WasThrottleHeld { get; set; }

    public bool WasFireHeld { get; set; }

    public MissileRequest WasMissile { get; set; }

    public Vector3 AttackTargetPosition { get; set; }
}
