using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerRunningState : PlayerLocomotionState
{
    private float startTime;

    // Start is called before the first frame update
    public PlayerRunningState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        stateMachine.ReusableData.MovementSpeedModifier = GroundedData.RunData.SpeedModifier;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.MediumForce;

        // 未锁定 Run 档播放前向循环动画：起步交权按结束脚相选左右足（BBB 同构，RightFootAnimation 为右足、
        // LeftFootAnimation 为左足）；非起步入口（Walk/Sprint/Dodge 等）读到残留脚相，左右足循环无感知差异。
        bool startsOnRightFoot = stateMachine.ReusableData.StartsOnRightFoot;
        stateMachine.ReusableData.StartsOnRightFoot = false;
        stateMachine.Player.Animancer.Play(
            startsOnRightFoot ? GroundedData.RunData.RightFootAnimation : GroundedData.RunData.LeftFootAnimation);

        startTime = Time.time;
    }

    public override void Update()
    {
        base.Update();

        if (!stateMachine.ReusableData.ShouldWalk)
        {
            return;
        }

        if (Time.time < startTime + GroundedData.SprintData.RunToWalkTime)
        {
            return;
        }

        StopRunning();
    }

    #endregion

    #region Main Methods

    private void StopRunning()
    {
        if (stateMachine.ReusableData.MovementInput == Vector2.zero)
        {
            stateMachine.ChangeState(stateMachine.IdlingState);
            return;
        }

        stateMachine.ChangeState(stateMachine.WalkingState);
    }

    #endregion

    #region Input Methods

    protected override void OnMovementCanceled(InputAction.CallbackContext context)
    {
        base.OnMovementCanceled(context);
        
        stateMachine.ChangeState(stateMachine.MediumStoppingState);
    }

    protected override void OnWalkToggleStarted(InputAction.CallbackContext context)
    {
        base.OnWalkToggleStarted(context);

        stateMachine.ChangeState(stateMachine.WalkingState);
    }

    #endregion
    
}
