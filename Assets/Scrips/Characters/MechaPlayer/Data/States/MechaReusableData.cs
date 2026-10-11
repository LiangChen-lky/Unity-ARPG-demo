public class MechaReusableData
{
    public MechaIntent Intent { get; set; }

    public MechaVerticalPolicy VerticalPolicy { get; set; } = MechaVerticalPolicy.GroundFloat;

    public float TargetRotationAngle { get; set; }

    public float DampedTargetRotationPassedTime { get; set; }

    private float dampedTargetRotationVelocity;

    public ref float DampedTargetRotationVelocity => ref dampedTargetRotationVelocity;

    public bool WasThrottleHeld { get; set; }

    public float FallEnterHeight { get; set; }
}
