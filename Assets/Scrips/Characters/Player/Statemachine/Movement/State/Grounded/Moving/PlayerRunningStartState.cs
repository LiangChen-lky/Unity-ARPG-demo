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

    public PlayerRunningStartState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
        runStartData = stateMachine.Player.Data.GroundedData.RunStartData;
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        runStartData.Validate();

        // 基类 Move/Rotate 以 modifier=0 早退，水平速度只由本状态的交叉混合结果写入。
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
    /// 初始化曲线方向与独立输入候选速度，后续两者互不反馈，只在最终输出时混合。
    /// </summary>
    private void BeginHorizontalMotion()
    {
        Rigidbody rigidbody = stateMachine.Player.Rigidbody;
        Vector3 currentVelocity = rigidbody.linearVelocity;

        animationTime = 0f;
        normalizedTime = 0f;
        curveDirection = GetMovementDirection().normalized;
        inputVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
        inputDampVelocity = Vector3.zero;
        hasAnimationTime = false;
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
    }

    /// <summary>
    /// 独立计算曲线速度与输入候选速度，再按动画时间平滑交叉混合并只写入一次 Rigidbody。
    /// </summary>
    private void UpdateHorizontalMotion(Vector3 targetHorizontalVelocity)
    {
        if (!hasAnimationTime)
        {
            return;
        }

        targetHorizontalVelocity.y = 0f;
        inputVelocity = Vector3.SmoothDamp(
            inputVelocity,
            targetHorizontalVelocity,
            ref inputDampVelocity,
            runStartData.VelocityBlendDuration,
            Mathf.Infinity,
            Time.fixedDeltaTime);

        float sampleTime = Mathf.Clamp01(normalizedTime) * runStartData.MotionData.BakedDuration;
        float curveSpeed = runStartData.MotionData.SpeedCurve.Evaluate(sampleTime);
        Vector3 curveVelocity = curveDirection * curveSpeed;
        float inputWeight = GetInputBlendWeight(animationTime);
        Vector3 blendedVelocity = Vector3.Lerp(curveVelocity, inputVelocity, inputWeight);

        Rigidbody rigidbody = stateMachine.Player.Rigidbody;
        blendedVelocity.y = rigidbody.linearVelocity.y;
        rigidbody.linearVelocity = blendedVelocity;
    }

    /// <summary>
    /// 按当前动画时间将曲线速度的控制权平滑交给输入速度，前段压低输入影响，完成后保持输入全权控制。
    /// </summary>
    private float GetInputBlendWeight(float currentAnimationTime)
    {
        if (runStartData.MotionControlEndTime == 0f)
        {
            return 1f;
        }

        float progress = Mathf.Clamp01(
            currentAnimationTime / runStartData.MotionControlEndTime);
        float smoothWeight = Mathf.SmoothStep(0f, 1f, progress);

        // 三次偏置保留 SmoothStep 两端斜率为零的特性，同时延后输入速度在起步前段的介入。
        return smoothWeight * smoothWeight * smoothWeight;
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
