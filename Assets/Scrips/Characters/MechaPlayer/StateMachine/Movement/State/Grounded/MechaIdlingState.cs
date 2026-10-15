public class MechaIdlingState : MechaGroundedState
{
    public MechaIdlingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.MechaPlayer.Thruster.ClearHorizontalVelocity();
        SetMovementSpeed(0f);
        PlayAnimation(GroundedData.IdleData.Animation);
    }

    protected override void OnGroundedUpdate()
    {
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
        }
    }
}
