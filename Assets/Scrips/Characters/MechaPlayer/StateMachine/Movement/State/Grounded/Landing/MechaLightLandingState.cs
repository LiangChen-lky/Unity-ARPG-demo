using Animancer;

public class MechaLightLandingState : MechaLandingState
{
    public MechaLightLandingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override ClipTransition LandAnimation => GroundedData.LandingData.LightAnimation;

    // 软着陆可被移动取消。
    protected override void OnGroundedUpdate()
    {
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
        }
    }
}
