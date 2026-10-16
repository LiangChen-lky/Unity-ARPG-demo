// 机动停（Dash / Sprint 共用）：DashGate 保持高度，不可被输入打断，曲线与动画来自 ManeuverMotion。
public class MechaManeuverStoppingState : MechaStoppingState
{
    public MechaManeuverStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => StopData.ManeuverMotion;

    protected override MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.DashGate;

    protected override bool CancellableByMovement => false;
}
