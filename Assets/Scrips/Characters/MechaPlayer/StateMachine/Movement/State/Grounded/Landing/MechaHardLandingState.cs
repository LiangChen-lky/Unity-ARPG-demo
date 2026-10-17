using Animancer;

public class MechaHardLandingState : MechaLandingState
{
    public MechaHardLandingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override ClipTransition LandAnimation => GroundedData.LandingData.HardAnimation;

    // 硬直期间吞掉 Space 起飞。
    protected override bool TrySwitchToFlightFromAscend() => false;

    public override void PhysicsUpdate()
    {
        // 硬直期间不跑输入段，每步清掉残余水平速度。
        stateMachine.MechaPlayer.Thruster.ClearHorizontalVelocity();
    }
}
