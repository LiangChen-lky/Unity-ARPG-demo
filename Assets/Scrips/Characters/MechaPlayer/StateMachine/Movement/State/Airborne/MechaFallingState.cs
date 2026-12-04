public class MechaFallingState : MechaAirborneState
{
    private float fallEnterHeight;

    public MechaFallingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    private MechaLandingData LandingData => Data.GroundedData.LandingData;

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.Ballistic;
        SetMovementSpeed(Data.AirborneData.AirSpeed);
        PlayAnimationFromStart(Data.AirborneData.FallData.Animation);

        // 记落地分级的基准高度。
        fallEnterHeight = stateMachine.Agent.Rigidbody.position.y;
    }

    protected override void OnAirborneUpdate()
    {
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        if (!stateMachine.Agent.Thruster.IsGrounded)
        {
            return;
        }

        if (TrySwitchToSprintOnLanding())
        {
            return;
        }

        // 失控下落速度随高度累积，距离分级即撞击速度分级。
        float fallDistance = fallEnterHeight - stateMachine.Agent.Rigidbody.position.y;

        stateMachine.ChangeState(fallDistance < LandingData.HardFallDistance
            ? stateMachine.LightLandingState
            : stateMachine.HardLandingState);
    }
}
