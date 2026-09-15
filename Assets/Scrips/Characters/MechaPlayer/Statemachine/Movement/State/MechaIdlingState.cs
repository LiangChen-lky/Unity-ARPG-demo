/// <summary>
/// 待机：不施加水平力；垂直方向也不归它管（唯一写入者是 Task 5b 的推力器）。
/// 有水平输入即转入移动。
/// </summary>
public class MechaIdlingState : MechaMovementState
{
    public MechaIdlingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Update()
    {
        base.Update();

        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
        }
    }
}
