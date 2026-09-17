/// <summary>
/// 待机：水平速度清零；垂直仍归推力器。
/// 有水平输入即转入移动。
/// </summary>
public class MechaIdlingState : MechaMovementState
{
    public MechaIdlingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        // 对齐 ARPG Idle 的 ResetVelocity：停步结束或阈值误离场后不留下微速滑行。
        stateMachine.Player.Thruster.ClearHorizontalVelocity();
        PlayAnimation(LocomotionAnimData.IdleAnimation);
    }

    public override void Update()
    {
        base.Update();

        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
        }
    }
}
