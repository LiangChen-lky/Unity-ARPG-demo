public class MechaIdlingState : MechaGroundedState
{
    public MechaIdlingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.MechaPlayer.Thruster.ClearHorizontalVelocity();
        PlayAnimation(LocomotionAnimData.IdleAnimation);
    }

    protected override void OnGroundedUpdate()
    {
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
        }
    }
}
