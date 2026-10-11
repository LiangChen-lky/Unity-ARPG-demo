using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerIdlingState : PlayerGroundedState
{
    public PlayerIdlingState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        ResetVelocity();
        
        stateMachine.ReusableData.MovementSpeedModifier = 0f;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.StationaryForce;

        stateMachine.Player.Animancer.Play(GroundedData.IdleData.Animation);
    }

    public override void Update()
    {
        base.Update();

        if (stateMachine.ReusableData.MovementInput == Vector2.zero)
        {
            return;
        }
        
        OnMove();
    }

    #endregion

    #region Reusable Methods

    /// <summary>
    /// Run 起步只允许从 Idle 进入；攻击、停止和落地等复用公共 OnMove 的状态仍沿用原有直接移动路径。
    /// </summary>
    protected override void OnMove()
    {
        if (stateMachine.ReusableData.FacingTarget != null)
        {
            stateMachine.ChangeState(stateMachine.AimMoveState);
            return;
        }

        if (!stateMachine.ReusableData.ShouldSprint &&
            !stateMachine.ReusableData.ShouldWalk)
        {
            stateMachine.ChangeState(stateMachine.RunningStartState);
            return;
        }

        base.OnMove();
    }

    #endregion
}
