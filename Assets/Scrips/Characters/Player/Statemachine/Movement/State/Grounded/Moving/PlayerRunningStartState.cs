using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 第一阶段 Run 起步实验状态：只处理 L0 前向动画，验证曲线运动提前交还输入后的衔接质量。
/// </summary>
public class PlayerRunningStartState : PlayerLocomotionState
{
    private readonly PlayerRunStartData runStartData;

    private AnimancerState startAnimationState;
    private Vector3 curveDirection;
    private Vector3 inputVelocity;
    private Vector3 inputDampVelocity;
    private float animationTime;
    private float normalizedTime;
    private bool hasAnimationTime;
    // 是否已越过交权点进入输入段；输入平滑以交权时刻的真实速度为起点，保证与曲线尾速连续。
    private bool inputBlendStarted;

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

        // modifier 为 0 后基类不再更新目标角，起步状态显式维持普通未锁定移动的代码转向。
        UpdateTargetRotation(GetMovementInput());
        RotateTowardTargetRotation();

        Vector3 targetHorizontalVelocity =
            GetMovementDirection() * GetMovementSpeed(GroundedData.RunData.SpeedModifier);
        UpdateHorizontalMotion(targetHorizontalVelocity);
    }

    #endregion

    #region Main Methods

    /// <summary>
    /// 初始化曲线方向与输入平滑缓存；输入候选以交权时刻的真实速度为起点，因此这里只清零状态。
    /// </summary>
    private void BeginHorizontalMotion()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        curveDirection = GetMovementDirection().normalized;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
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
        curveDirection = Vector3.zero;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
        hasAnimationTime = false;
        inputBlendStarted = false;
    }

    /// <summary>
    /// 单时间点交权：交权点之前位移完全由烘焙 SpeedCurve 接管（方向锁定进入瞬间输入方向）；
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
            float curveSpeed = runStartData.MotionData.SpeedCurve.Evaluate(sampleTime);
            Vector3 curveVelocity = curveDirection * curveSpeed;

            curveVelocity.y = rigidbody.linearVelocity.y;
            rigidbody.linearVelocity = curveVelocity;
            inputBlendStarted = false;
            return;
        }

        // 输入段：首个越过交权点的物理帧以真实速度为起点初始化平滑，保证与曲线尾速连续。
        if (!inputBlendStarted)
        {
            Vector3 currentVelocity = rigidbody.linearVelocity;
            inputVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            inputDampVelocity = Vector3.zero;
            inputBlendStarted = true;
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
