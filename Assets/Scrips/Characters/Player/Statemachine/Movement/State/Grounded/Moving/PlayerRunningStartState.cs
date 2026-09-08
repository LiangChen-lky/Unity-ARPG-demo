using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Run 起步状态：单时间点交权（BBB Mixed 同构）。
/// T = MotionControlEndTime 前完全曲线控制——转身由 RotationCurve 增量驱动（L0 恒 0）、
/// 速度沿动画当前 forward；T 后交还输入——代码预测转向接管 + 速度 SmoothDamp 收敛 Run。
/// 全程只写一次 Rigidbody 水平速度与旋转并保留垂直速度。
/// 曲线段不复用 MotionDriver：其 Begin 锁定单一水平方向，无法表达速度方向随 RotationCurve 转身实时变化
/// （八向阶段方向非常量），故曲线执行留在状态内，交权后仍由本状态单次写速度。
/// </summary>
public class PlayerRunningStartState : PlayerLocomotionState
{
    private readonly PlayerRunStartData runStartData;

    private AnimancerState startAnimationState;
    private Vector3 inputVelocity;
    private Vector3 inputDampVelocity;
    private float animationTime;
    private float normalizedTime;
    private bool hasAnimationTime;
    // 是否已越过交权点进入输入段；输入平滑以交权时刻的真实速度为起点，保证与曲线尾速连续。
    private bool inputBlendStarted;
    // 曲线转身增量缓存：上一帧的累计 yaw，本帧差值即为增量；Exit 清零防下次进入瞬回。
    private float lastCurveYaw;

    public PlayerRunningStartState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
        runStartData = stateMachine.Player.Data.GroundedData.RunStartData;
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        runStartData.Validate();

        // 基类 Move/Rotate 以 modifier=0 早退，水平速度只由本状态按单时间点交权写入。
        stateMachine.ReusableData.MovementSpeedModifier = 0f;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.MediumForce;

        startAnimationState = stateMachine.Player.Animancer.Play(runStartData.MotionData.Animation);
        startAnimationState.Events(this).OnEnd = OnStartAnimationEnded;

        BeginHorizontalMotion();
    }

    public override void Exit()
    {
        StopHorizontalMotion();
        startAnimationState = null;
        base.Exit();
    }

    public override void Update()
    {
        if (stateMachine.ReusableData.FacingTarget != null)
        {
            stateMachine.ChangeState(stateMachine.AimMoveState);
            return;
        }

        base.Update();

        // Update 只缓存 Animancer 时间，FixedUpdate 消费同一份明确快照，避免两个时钟各自求值。
        animationTime = startAnimationState.Time;
        normalizedTime = startAnimationState.NormalizedTime;
        hasAnimationTime = true;
    }

    public override void PhysicsUpdate()
    {
        base.PhysicsUpdate();

        Vector3 targetHorizontalVelocity =
            GetMovementDirection() * GetMovementSpeed(GroundedData.RunData.SpeedModifier);
        UpdateHorizontalMotion(targetHorizontalVelocity);

        // 曲线段角色朝向完全由动画曲线驱动（ApplyCurveRotation），代码预测转向只在交权后接管。
        if (hasAnimationTime && animationTime >= runStartData.MotionControlEndTime)
        {
            UpdateTargetRotation(GetMovementInput());
            RotateTowardTargetRotation();
        }
    }

    #endregion

    #region Main Methods

    /// <summary>
    /// 初始化输入平滑缓存与曲线转身基线；输入候选以交权时刻的真实速度为起点，因此这里只清零状态。
    /// </summary>
    private void BeginHorizontalMotion()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
        lastCurveYaw = 0f;
        hasAnimationTime = false;
        inputBlendStarted = false;
    }

    /// <summary>
    /// 停止后续运动写入但保留 Rigidbody 当前速度，让下一个状态从真实交接结果继续接管。
    /// </summary>
    private void StopHorizontalMotion()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
        lastCurveYaw = 0f;
        hasAnimationTime = false;
        inputBlendStarted = false;
    }

    /// <summary>
    /// 按曲线累计 yaw 增量推进角色朝向：上一帧值与当前值的差即本帧增量，只写一次 Rigidbody 旋转。
    /// L0 的 RotationCurve 恒 0（无转身），此机制就位供八向阶段直接复用。
    /// </summary>
    private void ApplyCurveRotation(float curveYaw)
    {
        if (Mathf.Approximately(curveYaw, lastCurveYaw))
        {
            return;
        }

        float deltaYaw = curveYaw - lastCurveYaw;
        lastCurveYaw = curveYaw;

        Quaternion targetRotation =
            stateMachine.Player.Rigidbody.rotation * Quaternion.Euler(0f, deltaYaw, 0f);
        stateMachine.Player.Rigidbody.MoveRotation(targetRotation);
    }

    /// <summary>
    /// 交权衔接（BBB AlignAndResetForInputTransition 同构）：代码转向以当前曲线朝向为起点，
    /// 清空平滑速度与计时，避免 SmoothDampAngle 残留导致交权瞬间突兀转动。
    /// </summary>
    private void ResetRotationForInputTransition()
    {
        stateMachine.ReusableData.CurrentTargetRotation.y =
            stateMachine.Player.Rigidbody.rotation.eulerAngles.y;
        stateMachine.ReusableData.DampedTargetRotationVelocity.y = 0f;
        stateMachine.ReusableData.DampedTargetRotationPassedTime.y = 0f;
    }

    /// <summary>
    /// 单时间点交权：交权点之前完全曲线控制（RotationCurve 转身 + SpeedCurve 沿动画当前 forward）；
    /// 到达交权点后以当时真实速度为起点，SmoothDamp 收敛到 Run 目标速度，与曲线尾速数学连续。
    /// 全程只写一次 Rigidbody 水平速度并保留垂直速度。
    /// </summary>
    private void UpdateHorizontalMotion(Vector3 targetHorizontalVelocity)
    {
        if (!hasAnimationTime)
        {
            return;
        }

        targetHorizontalVelocity.y = 0f;
        Rigidbody rigidbody = stateMachine.Player.Rigidbody;

        if (animationTime < runStartData.MotionControlEndTime)
        {
            // 曲线段：动画说了算，输入完全退出；交权点前不更新输入平滑缓存。
            float sampleTime =
                Mathf.Clamp01(normalizedTime) * runStartData.MotionData.BakedDuration;
            ApplyCurveRotation(runStartData.MotionData.RotationCurve.Evaluate(sampleTime));

            // 速度沿动画当前 forward：跟随曲线转身后的朝向（L0 无转身时等价于锁定输入方向）。
            Vector3 forward = stateMachine.Player.transform.forward;
            forward.y = 0f;
            float curveSpeed = runStartData.MotionData.SpeedCurve.Evaluate(sampleTime);
            Vector3 curveVelocity = forward.normalized * curveSpeed;

            curveVelocity.y = rigidbody.linearVelocity.y;
            rigidbody.linearVelocity = curveVelocity;
            inputBlendStarted = false;
            return;
        }

        // 输入段：首个越过交权点的物理帧以真实速度为起点初始化平滑，保证与曲线尾速连续；
        // 同时把代码转向的起点对齐到曲线结束时的朝向。
        if (!inputBlendStarted)
        {
            Vector3 currentVelocity = rigidbody.linearVelocity;
            inputVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            inputDampVelocity = Vector3.zero;
            inputBlendStarted = true;

            ResetRotationForInputTransition();
        }

        inputVelocity = Vector3.SmoothDamp(
            inputVelocity,
            targetHorizontalVelocity,
            ref inputDampVelocity,
            runStartData.VelocityBlendDuration,
            Mathf.Infinity,
            Time.fixedDeltaTime);

        Vector3 blendedVelocity = inputVelocity;
        blendedVelocity.y = rigidbody.linearVelocity.y;
        rigidbody.linearVelocity = blendedVelocity;
    }

    private void OnStartAnimationEnded()
    {
        stateMachine.ChangeState(stateMachine.RunningState);
    }

    #endregion

    #region Input Methods

    protected override void OnMovementCanceled(InputAction.CallbackContext context)
    {
        base.OnMovementCanceled(context);

        stateMachine.ChangeState(stateMachine.IdlingState);
    }

    #endregion
}
