/// <summary>
/// 移动（设计 §4 的 Locomotion）：推进与转向由基类 PhysicsUpdate 完成；水平输入归零即转入收油门。
/// 名字对齐设计表——它承载的是「有输入时的持续运动」，与方向、档位、介质都无关。
/// </summary>
public class MechaLocomotionState : MechaMovementState
{
    public MechaLocomotionState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Update()
    {
        base.Update();

        if (!HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.StoppingState);
        }
    }
}
