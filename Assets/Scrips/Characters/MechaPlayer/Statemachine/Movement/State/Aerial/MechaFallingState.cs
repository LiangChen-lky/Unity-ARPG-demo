/// <summary>
/// 空中下落：VerticalPolicy=Ballistic；Space → Flight；触地软着陆 → Idle/Locomotion。
/// </summary>
public class MechaFallingState : MechaMovementState
{
    public MechaFallingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.Ballistic;
    }

    public override void Update()
    {
        base.Update();

        if (stateMachine.ReusableData.Intent.Vertical == VerticalIntent.Ascend)
        {
            stateMachine.ChangeState(stateMachine.FlightState);
            return;
        }

        if (!stateMachine.Player.Thruster.IsGrounded)
        {
            return;
        }

        // 软着陆：有水平输入回走跑，否则待机。
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
        }
        else
        {
            stateMachine.ChangeState(stateMachine.IdlingState);
        }
    }
}
