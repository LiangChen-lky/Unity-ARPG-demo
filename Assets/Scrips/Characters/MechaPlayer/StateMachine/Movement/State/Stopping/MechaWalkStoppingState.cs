public class MechaWalkStoppingState : MechaStoppingState
{
    public MechaWalkStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => StopData.WalkMotion;
}
