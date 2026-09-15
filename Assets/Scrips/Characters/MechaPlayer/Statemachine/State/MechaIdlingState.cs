/// <summary>
/// 待机：不施加水平力，机娘只受重力。有移动输入即转入移动。
/// </summary>
public class MechaIdlingState : MechaMovementState
{
    public MechaIdlingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Update()
    {
        base.Update();

        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.MovingState);
        }
    }
}
