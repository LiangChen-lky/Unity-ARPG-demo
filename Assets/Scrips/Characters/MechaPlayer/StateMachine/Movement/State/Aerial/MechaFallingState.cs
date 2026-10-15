public class MechaFallingState : MechaMovementState
{
    public MechaFallingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.Ballistic;
        SetMovementSpeed(stateMachine.MechaPlayer.Data.HorizontalData.AirSpeed);
    }

    public override void Update()
    {
        base.Update();

        // 下落中也可点火冲刺。
        if (ThrottleEdge)
        {
            stateMachine.ChangeState(stateMachine.DashState);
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

        // 软着陆：有水平输入按请求档回走跑，否则待机。
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
            return;
        }

        stateMachine.ChangeState(stateMachine.IdlingState);
    }
}
