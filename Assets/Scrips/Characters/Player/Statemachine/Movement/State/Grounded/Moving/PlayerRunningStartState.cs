using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 第一阶段 Run 起步实验状态：只处理 L0 前向动画，验证曲线运动提前交还输入后的衔接质量。
/// </summary>
public class PlayerRunningStartState : PlayerLocomotionState
{
    private readonly MotionDriver motionDriver;
    private readonly PlayerRunStartData runStartData;

    private AnimancerState startAnimationState;
    private Vector3 dampedVelocity;
    private float animationTime;
    private float normalizedTime;
    private bool hasAnimationTime;
    private bool isInputBlend;

    public PlayerRunningStartState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
        motionDriver = new MotionDriver(stateMachine.Player.Rigidbody);
        runStartData = stateMachine.Player.Data.GroundedData.RunStartData;
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        runStartData.Validate();

        // 基类 Move/Rotate 以 modifier=0 早退，水平速度只允许本状态的两个互斥阶段写入。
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
    /// 初始化一次起步运动，曲线方向在进入时锁定，输入段再按物理帧读取最新目标方向。
    /// </summary>
    private void BeginHorizontalMotion()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        dampedVelocity = Vector3.zero;
        hasAnimationTime = false;
        isInputBlend = false;
        motionDriver.Begin(runStartData.MotionData, GetMovementDirection());
    }

    /// <summary>
    /// 停止后续运动写入但保留 Rigidbody 当前速度，让下一个状态从真实交接结果继续接管。
    /// </summary>
    private void StopHorizontalMotion()
    {
        motionDriver.Stop();
        animationTime = 0f;
        normalizedTime = 0f;
        dampedVelocity = Vector3.zero;
        hasAnimationTime = false;
        isInputBlend = false;
    }

    /// <summary>
    /// 曲线段与输入段在交接帧二选一，保证每个物理帧最多只有一个水平速度写入者。
    /// </summary>
    private void UpdateHorizontalMotion(Vector3 targetHorizontalVelocity)
    {
        if (!hasAnimationTime)
        {
            return;
        }

        if (!isInputBlend && animationTime < runStartData.MotionControlEndTime)
        {
            motionDriver.SetNormalizedTime(normalizedTime);
            motionDriver.PhysicsUpdate();
            return;
        }

        if (!isInputBlend)
        {
            BeginInputBlend();
        }

        UpdateInputBlend(targetHorizontalVelocity);
    }

    /// <summary>
    /// 先终止曲线写入再进入输入段，交接帧不会出现两个水平速度来源先后覆盖。
    /// </summary>
    private void BeginInputBlend()
    {
        motionDriver.Stop();
        dampedVelocity = Vector3.zero;
        isInputBlend = true;
    }

    /// <summary>
    /// 从 Rigidbody 的真实水平速度平滑到最新 Run 目标，并完整保留当前竖直速度。
    /// </summary>
    private void UpdateInputBlend(Vector3 targetHorizontalVelocity)
    {
        targetHorizontalVelocity.y = 0f;
        Rigidbody rigidbody = stateMachine.Player.Rigidbody;
        Vector3 currentVelocity = rigidbody.linearVelocity;
        Vector3 currentHorizontalVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
        Vector3 blendedVelocity = Vector3.SmoothDamp(
            currentHorizontalVelocity,
            targetHorizontalVelocity,
            ref dampedVelocity,
            runStartData.VelocityBlendDuration,
            Mathf.Infinity,
            Time.fixedDeltaTime);

        blendedVelocity.y = currentVelocity.y;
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
