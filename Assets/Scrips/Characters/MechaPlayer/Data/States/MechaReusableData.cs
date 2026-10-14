public class MechaReusableData
{
    public MechaIntent Intent { get; set; }

    // 本步水平速度：地面＝请求档速度，空中＝统一空速，0＝不动。状态声明，基类只读。
    public float HorizontalSpeed { get; set; }

    public MechaVerticalPolicy VerticalPolicy { get; set; } = MechaVerticalPolicy.GroundFloat;

    public float TargetRotationAngle { get; set; }

    public float DampedTargetRotationPassedTime { get; set; }

    private float dampedTargetRotationVelocity;

    public ref float DampedTargetRotationVelocity => ref dampedTargetRotationVelocity;

    public bool WasThrottleHeld { get; set; }

    public float FallEnterHeight { get; set; }
}
