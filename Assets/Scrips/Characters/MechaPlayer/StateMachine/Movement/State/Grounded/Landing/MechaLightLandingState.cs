using Animancer;

public class MechaLightLandingState : MechaLandingState
{
    public MechaLightLandingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override ClipTransition LandAnimation => GroundedData.LandingData.LightAnimation;

    // 软着陆随时可被移动取消（照 ARPG 的 LightLand）。
    protected override void OnGroundedUpdate()
    {
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
        }
    }
}
