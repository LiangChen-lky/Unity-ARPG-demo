// 跑停：回放 RunStopMotion，可被移动输入打断。
public class MechaRunStoppingState : MechaStoppingState
{
    public MechaRunStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => AnimData.RunStopMotion;
}
