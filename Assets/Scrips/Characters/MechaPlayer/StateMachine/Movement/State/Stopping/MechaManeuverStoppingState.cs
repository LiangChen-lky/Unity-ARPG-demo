// 机动停（Dash / Sprint 共用）：DashGate 保持高度，不可被输入打断，占位曲线用 timer 推进。
public class MechaManeuverStoppingState : MechaStoppingState
{
    public MechaManeuverStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => AnimData.ManeuverStopMotion;

    protected override MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.DashGate;

    protected override bool CancellableByMovement => false;

    protected override bool IsAnimationDriven => false;
}
