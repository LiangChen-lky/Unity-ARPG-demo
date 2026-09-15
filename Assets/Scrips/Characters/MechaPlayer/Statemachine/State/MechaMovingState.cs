/// <summary>
/// 移动：推进与转向由基类 PhysicsUpdate 完成；输入归零即转入收油门。
/// </summary>
public class MechaMovingState : MechaMovementState
{
    public MechaMovingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Update()
    {
        base.Update();

        if (!HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.StoppingState);
        }
    }
}
