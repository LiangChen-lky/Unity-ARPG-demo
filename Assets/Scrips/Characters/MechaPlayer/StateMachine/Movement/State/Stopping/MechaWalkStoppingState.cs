// 走停：回放 WalkStopMotion，可被移动输入打断。
public class MechaWalkStoppingState : MechaStoppingState
{
    public MechaWalkStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => AnimData.WalkStopMotion;
}
