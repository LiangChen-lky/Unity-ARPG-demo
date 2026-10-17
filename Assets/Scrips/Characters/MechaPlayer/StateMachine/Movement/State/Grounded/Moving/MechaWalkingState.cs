// 走档：走速 + 走循环，松手进走停。
public class MechaWalkingState : MechaLocomotionState
{
    public MechaWalkingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override MoveGear Gear => MoveGear.Walk;

    protected override MechaStoppingState StoppingState => stateMachine.WalkStoppingState;

    public override void Enter()
    {
        base.Enter();
        SetMovementSpeed(GroundedData.WalkData.Speed);
        PlayAnimation(GroundedData.WalkData.Animation);
    }
}
