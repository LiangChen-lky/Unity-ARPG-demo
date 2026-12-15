public class MechaRunningState : MechaLocomotionState
{
    public MechaRunningState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override MoveGear Gear => MoveGear.Run;

    protected override MechaStoppingState StoppingState => stateMachine.RunStoppingState;

    public override void Enter()
    {
        base.Enter();
        SetMovementSpeed(GroundedData.RunData.Speed);
        PlayAnimation(GroundedData.RunData.Animation);
    }
}
