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

        // Space 优先于停步判定，与 GroundedState 同序。
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        if (!HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
        }
    }
}
