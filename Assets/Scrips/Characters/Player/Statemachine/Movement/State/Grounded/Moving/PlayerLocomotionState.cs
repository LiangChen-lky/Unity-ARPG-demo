/// <summary>
/// 未锁定移动基类（对应 BBB Locomotion 模块）：播放前向动画，转向由代码旋转驱动。
/// 锁定开启时切到 PlayerAimMoveState，由八向 Strafe 混合树接管。
/// </summary>
public class PlayerLocomotionState : PlayerMovingState
{
    public PlayerLocomotionState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
    }

    #region IState Methods

    public override void Update()
    {
        // 锁定开启：切到锁定移动状态（八向 Strafe 混合树）。
        if (stateMachine.ReusableData.FacingTarget != null)
        {
            stateMachine.ChangeState(stateMachine.AimMoveState);
            return;
        }

        base.Update();
    }

    #endregion
}
