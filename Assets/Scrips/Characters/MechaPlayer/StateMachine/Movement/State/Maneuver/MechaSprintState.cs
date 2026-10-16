public class MechaSprintState : MechaMovementState
{
    public MechaSprintState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();
        SetMovementSpeed(Data.ManeuverData.SprintData.Speed);

        // 冲刺循环动画。
        PlayAnimation(Data.ManeuverData.SprintData.Animation);
    }

    public override void Update()
    {
        base.Update();

        if (TryEnterDash())
        {
            return;
        }

        if (!HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
        }
    }
}
