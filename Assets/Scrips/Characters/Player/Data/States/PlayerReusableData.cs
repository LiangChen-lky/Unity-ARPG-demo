using UnityEngine;

public class PlayerReusableData
{
    public Vector2 MovementInput { get; set; }
    public float MovementSpeedModifier { get; set; }
    public float MovementOnSlopeSpeedModifier { get; set; }
    public PlayerRotationData RotationData { get; set; }

    // 角色朝向目标；null 表示朝向跟随移动方向。
    // 由 Player 写入、移动状态只读，HFSM 因此不必认识 Targetable 或锁定控制器。
    public Transform FacingTarget { get; set; }

    public Vector3 CurrentJumpForce { get; set; }
    
    public bool ShouldWalk { get; set; }
    public bool ShouldSprint { get; set; }

    // 起步交权脚相（BBB ExpectedFootPhase 同构）：RunningStart Enter 按分桶方向写入，
    // Running Enter 读取后立即清空（消费即失效）；非起步入口（Walk/Sprint/Dodge 等）读到残留值，
    // 左右足循环无脚相配对诉求，无感知差异。
    public bool StartsOnRightFoot { get; set; }
    
    private Vector3 currentTargetRotation;
    private Vector3 timeToReachTargetRotation;
    private Vector3 dampedTargetRotationVelocity;
    private Vector3 dampedTargetRotationPassedTime;

    public ref Vector3 CurrentTargetRotation
    {
        get
        {
            return ref currentTargetRotation;
        }
    }
    public ref Vector3 TimeToReachTargetRotation
    {
        get
        {
            return ref timeToReachTargetRotation;
        }
    }
    public ref Vector3 DampedTargetRotationVelocity
    {
        get
        {
            return ref dampedTargetRotationVelocity;
        }
    }
    public ref Vector3 DampedTargetRotationPassedTime
    {
        get
        {
            return ref dampedTargetRotationPassedTime;
        }
    }
    
}
