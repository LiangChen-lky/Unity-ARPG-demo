// 冲刺后的持续加速：只要还有移动输入就维持 SprintData.Speed，输入清零进机动停步。
public class MechaSprintState : MechaMovementState
{
    public MechaSprintState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();
        SetMovementSpeed(Data.ManeuverData.SprintData.Speed);

        // 冲刺循环：从 Dash 的动画接过来继续播。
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
