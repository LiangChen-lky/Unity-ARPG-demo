public class MechaRunStoppingState : MechaStoppingState
{
    public MechaRunStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => StopData.RunMotion;
}
