/// <summary>
/// 待机：水平速度清零；有水平输入 → Locomotion。
/// </summary>
public class MechaIdlingState : MechaGroundedState
{
    public MechaIdlingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        // 对齐 ARPG Idle 的 ResetVelocity：停步结束或阈值误离场后不留下微速滑行。
        stateMachine.Player.Thruster.ClearHorizontalVelocity();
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
