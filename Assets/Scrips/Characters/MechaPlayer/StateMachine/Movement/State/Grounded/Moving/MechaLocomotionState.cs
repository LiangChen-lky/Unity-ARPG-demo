public abstract class MechaLocomotionState : MechaGroundedState
{
    public MechaLocomotionState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected abstract MoveGear Gear { get; }

    protected abstract MechaStoppingState StoppingState { get; }

    protected override void OnGroundedUpdate()
    {
        if (!HasMovementInput())
        {
            stateMachine.ChangeState(StoppingState);
            return;
        }

        if (stateMachine.ReusableData.Intent.Gear != Gear)
        {
            OnMove();
        }
    }
}
