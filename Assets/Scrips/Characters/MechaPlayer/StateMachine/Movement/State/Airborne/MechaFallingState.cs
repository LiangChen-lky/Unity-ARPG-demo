public class MechaFallingState : MechaMovementState
{
    public MechaFallingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    private MechaLandingData LandingData => Data.GroundedData.LandingData;

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.Ballistic;
        SetMovementSpeed(Data.AirborneData.AirSpeed);
        PlayAnimationFromStart(Data.AirborneData.FallData.Animation);

        // 记落地分级的基准高度。
        stateMachine.ReusableData.FallEnterHeight = stateMachine.MechaPlayer.Rigidbody.position.y;
    }

    public override void Update()
    {
        base.Update();

        // 下落中也可点火冲刺。
        if (TryEnterDash())
        {
            return;
        }

        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        if (!stateMachine.MechaPlayer.Thruster.IsGrounded)
        {
            return;
        }

        // 触地按下落高度分软硬着陆。
        float fallDistance = stateMachine.ReusableData.FallEnterHeight
            - stateMachine.MechaPlayer.Rigidbody.position.y;

        stateMachine.ChangeState(fallDistance < LandingData.HardFallDistance
            ? stateMachine.LightLandingState
            : stateMachine.HardLandingState);
    }
}
