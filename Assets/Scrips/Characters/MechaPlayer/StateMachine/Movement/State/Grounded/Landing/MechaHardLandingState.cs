using Animancer;

public class MechaHardLandingState : MechaLandingState
{
    public MechaHardLandingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override ClipTransition LandAnimation => GroundedData.LandingData.HardAnimation;

    // 硬直：吞掉 Space 起飞；移动由零速 + 不接 OnGroundedUpdate 一并锁住。
    protected override bool CanTakeOff => false;

    public override void PhysicsUpdate()
    {
        // 硬直期间不提交 Move、也不刷新朝向；每步清掉残余水平速度，避免带着入场惯性滑出去。
        stateMachine.MechaPlayer.Thruster.ClearHorizontalVelocity();
    }
}
