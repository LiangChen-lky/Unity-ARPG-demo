public class MechaManeuverStoppingState : MechaStoppingState
{
    public MechaManeuverStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override AnimationMotionData StopMotion => StopData.ManeuverMotion;

    protected override MechaVerticalPolicy StopPolicy => MechaVerticalPolicy.DashGate;
}
