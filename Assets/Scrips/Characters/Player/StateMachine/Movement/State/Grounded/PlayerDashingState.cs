using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 非锁定状态下的位移冲刺：沿输入方向冲刺并转向该方向，只用一段动画。
/// 锁定状态下的战斗闪避是另一套语义，由独立状态承担。
/// </summary>
public class PlayerDashingState : PlayerGroundedState
{
    private float startTime;
    private int consecutiveDashes;
    private bool shouldKeepRotate;
    private AnimancerState dashingAnimationState;
    
    public PlayerDashingState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
        consecutiveDashes = 0;
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        stateMachine.ReusableData.MovementSpeedModifier = GroundedData.DashData.SpeedModifier;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.StrongForce;

        Vector3 dashDirection = GetDashDirection();

        PlayDashingAnimation();

        SetRotationData(GroundedData.DashData.RotationData);
        
        Dash(dashDirection);

        shouldKeepRotate = stateMachine.ReusableData.MovementInput != Vector2.zero;

        UpdateConsecutiveDashes();
        startTime = Time.time;
    }

    public override void PhysicsUpdate()
    {
        base.PhysicsUpdate();

        // base 的 Rotate 已负责有输入时的转向，这里只补「中途松开输入」后的收尾。
        // 两者互补而不叠加：同帧转两次会让阻尼计时双倍累加，转向快于配置的到位时间。
        if (!shouldKeepRotate || stateMachine.ReusableData.MovementInput != Vector2.zero)
        {
            return;
        }

        RotateTowardTargetRotation();
    }

    public override void Exit()
    {
        // Dash 被其他状态提前打断时，旧动画不得在淡出结束后再次切换 HFSM。
        dashingAnimationState.Events(this).OnEnd = null;
        dashingAnimationState = null;

        base.Exit();
        
        SetBaseRotationData();
    }

    #endregion

    #region Main Methods

    private Vector3 GetDashDirection()
    {
        Vector2 movementInput = stateMachine.ReusableData.MovementInput;

        if (movementInput == Vector2.zero)
        {
            Vector3 forwardDirection = stateMachine.Player.transform.forward;
            forwardDirection.y = 0f;

            return forwardDirection;
        }

        // 与 base 的 Move 使用同一个方向表达式（输入叠加相机偏航），
        // 否则冲刺方向会和 base 在后续物理帧写入的移动方向差一个相机偏航角。
        return GetMovementDirection();
    }

    // 保证这次冲刺一定发生，而不是与 base 的 Move/Rotate 重复：
    // 有输入时 base 会在下一个物理帧写入同样的值，这里写入的会被覆盖；
    // 但站立冲刺（无输入）时 base 两道门都关闭，只有这里能给出速度和朝向。
    // 线性阻尼为 0，因此写入的水平速度不会自衰减，冲刺中途松开方向键也能保持。
    private void Dash(Vector3 dashDirection)
    {
        UpdateTargetRotation(dashDirection, false);

        stateMachine.Player.Rigidbody.linearVelocity = dashDirection * GetMovementSpeed();
    }

    private void PlayDashingAnimation()
    {
        ClipTransition transition = GroundedData.DashData.Animation;

        // Dash 是可重复触发的一次性动作，每次进入状态都必须从头播放。
        dashingAnimationState = stateMachine.Player.Animancer.Play(
            transition,
            transition.FadeDuration,
            FadeMode.FromStart);
        dashingAnimationState.Events(this).OnEnd = OnDashingAnimationEnded;
    }

    private void OnDashingAnimationEnded()
    {
        if (stateMachine.ReusableData.MovementInput == Vector2.zero)
        {
            stateMachine.ChangeState(stateMachine.HardStoppingState);
            return;
        }

        stateMachine.ChangeState(stateMachine.SprintingState);
    }

    private void UpdateConsecutiveDashes()
    {
        if (!IsConsecutive())
        {
            consecutiveDashes = 0;
        }

        consecutiveDashes++;

        if (consecutiveDashes >= GroundedData.DashData.ConsecutiveDashesLimitAmount)
        {
            consecutiveDashes = 0;

            stateMachine.Player.Input.DisableActionFor(stateMachine.Player.Input.PlayerActions.Dash,
                GroundedData.DashData.DashLimitReachedCooldown);
        }
    }

    private bool IsConsecutive()
    {
        return Time.time - startTime < GroundedData.DashData.TimeToBeConsideredConsecutive;
    }

    #endregion

    #region Reusable Methods

    protected override void AddInputActionCallbacks()
    {
        base.AddInputActionCallbacks();

        stateMachine.Player.Input.PlayerActions.Movement.performed += OnMovementPerformed;
    }

    protected override void RemoveInputActionCallbacks()
    {
        base.RemoveInputActionCallbacks();
        
        stateMachine.Player.Input.PlayerActions.Movement.performed -= OnMovementPerformed;
    }

    #endregion
    
    #region Input Methods

    protected override void OnDashStarted(InputAction.CallbackContext context)
    {
        
    }
    
    private void OnMovementPerformed(InputAction.CallbackContext context)
    {
        shouldKeepRotate = true;
    }

    #endregion
    
}
