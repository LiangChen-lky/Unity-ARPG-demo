public class MechaFallingState : MechaMovementState
{
    public MechaFallingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    private MechaLandingData LandingData => Data.GroundedData.LandingData;

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.Ballistic;
        SetMovementSpeed(Data.AirborneData.AirSpeed);

        // 落地分级的基准高度：每次进 Fall 都重新记（照 ARPG）。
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

        if (stateMachine.ReusableData.Intent.Vertical == VerticalIntent.Ascend)
        {
            stateMachine.ChangeState(stateMachine.FlightState);
            return;
        }

        if (!stateMachine.MechaPlayer.Thruster.IsGrounded)
        {
            return;
        }

        // 触地按下落高度分软硬着陆（照 ARPG 的判据；机娘不做 Rolling）。
        float fallDistance = stateMachine.ReusableData.FallEnterHeight
            - stateMachine.MechaPlayer.Rigidbody.position.y;

        stateMachine.ChangeState(fallDistance < LandingData.HardFallDistance
            ? stateMachine.LightLandingState
            : stateMachine.HardLandingState);
    }
}
