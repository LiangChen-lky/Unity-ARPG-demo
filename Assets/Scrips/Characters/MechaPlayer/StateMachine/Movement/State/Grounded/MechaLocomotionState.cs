// 移动档骨架：档位切换与松手进停步由本类做，速度与循环动画由各档声明。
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
            stateMachine.ChangeState(stateMachine.GetLocomotionState(stateMachine.ReusableData.Intent.Gear));
        }
    }
}
