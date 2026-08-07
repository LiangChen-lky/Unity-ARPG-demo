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

        // 未锁定 Run 档播放前向动画（BBB Jog_Lfoot），转向由代码旋转驱动。
        stateMachine.Player.Animancer.Play(GroundedData.RunData.Animation);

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
