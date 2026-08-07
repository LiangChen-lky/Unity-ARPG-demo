using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 锁定移动状态（对应 BBB Aiming 模块）：播放八向 Strafe 混合树，绕目标连续走位。
/// 与未锁定移动（PlayerLocomotionState 系，播放前向动画）互斥，由 FacingTarget 驱动切换。
/// </summary>
public class PlayerAimMoveState : PlayerMovingState
{
    public PlayerAimMoveState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        // 锁定移动固定取 Walk 档：速度与动画均来自 WalkData（八向 StrafeWalk）。
        stateMachine.ReusableData.MovementSpeedModifier = GroundedData.WalkData.SpeedModifier;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.WeakForce;

        PlayStrafeAnimation(GroundedData.WalkData.StrafeAnimation);
    }

    public override void Update()
    {
        // 锁定解除后立即退回未锁定档位，避免角色停在锁定步态。
        if (stateMachine.ReusableData.FacingTarget == null)
        {
            if (stateMachine.ReusableData.MovementInput == Vector2.zero)
            {
                stateMachine.ChangeState(stateMachine.IdlingState);
                return;
            }

            stateMachine.ChangeState(stateMachine.ReusableData.ShouldWalk
                ? stateMachine.WalkingState
                : stateMachine.RunningState);
            return;
        }

        base.Update();
    }

    #endregion

    #region Input Methods

    protected override void OnMovementCanceled(InputAction.CallbackContext context)
    {
        base.OnMovementCanceled(context);

        // 锁定站定向目标即可，不走未锁定那套减速停止动画。
        stateMachine.ChangeState(stateMachine.IdlingState);
    }

    #endregion
}
