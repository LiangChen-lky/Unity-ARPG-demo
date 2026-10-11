using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Run 起步状态：单时间点交权（BBB Mixed 同构）。
/// T = MotionControlEndTime 前完全曲线控制——复放与转身由 MotionDriver 曲线模式执行
/// （RotationCurve 增量转身 + 速度沿动画当前 forward）；T 后交还输入——代码预测转向接管
/// + 速度 SmoothDamp 收敛 Run。全程只写一次 Rigidbody 水平速度与旋转并保留垂直速度。
/// 曲线执行属驱动域（MotionDriver.Begin(data)）；交权衔接（ResetRotationForInputTransition）
/// 属状态域——它写 PlayerReusableData 的代码转向平滑状态，与基类代码转向同层。
/// </summary>
public class PlayerRunningStartState : PlayerLocomotionState
{
    private readonly PlayerRunStartData runStartData;
    private readonly MotionDriver motionDriver;

    private AnimancerState startAnimationState;
    // Enter 快照的本方向起步数据与交权点：分桶只做一次，T 门控与交权衔接全程读这份快照。
    private PlayerRunStartDirectionData directionData;
    private float motionControlEndTime;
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
        motionDriver = new MotionDriver(stateMachine.Player.Rigidbody);
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        runStartData.Validate();

        // 起步动画按「输入方向相对当前朝向」45° 扇区分桶，各方向独立持有曲线与交权点；
        // 零输入兜底正前（对齐 BBB：DesiredLocalMoveAngle=0 → Fwd）。
        directionData = runStartData.GetDirectionData(GetStartDirectionIndex());
        motionControlEndTime = directionData.MotionControlEndTime;
        // 起步结束脚相按分桶方向快照，交权时 Running 据此选左右足循环。
        stateMachine.ReusableData.StartsOnRightFoot = directionData.EndsOnRightFoot;

        // 基类 Move/Rotate 以 modifier=0 早退，水平速度只由本状态按单时间点交权写入。
        stateMachine.ReusableData.MovementSpeedModifier = 0f;
        stateMachine.ReusableData.CurrentJumpForce = AirborneData.JumpData.MediumForce;

        startAnimationState = stateMachine.Player.Animancer.Play(directionData.MotionData.Animation);
        startAnimationState.Events(this).OnEnd = OnStartAnimationEnded;

        // 曲线段复放（速度+旋转）交 MotionDriver 曲线模式，旋转增量缓存清零随 Begin 进驱动。
        motionDriver.Begin(directionData.MotionData);
        ResetHorizontalMotionCaches();
    }

    public override void Exit()
    {
        motionDriver.Stop();

        // 交权脚相保留给 Running 消费（Running Enter 读即清）；非起步入口读到残留值——左右足循环无感知差异。
        ResetHorizontalMotionCaches();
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
        motionDriver.SetNormalizedTime(normalizedTime);
    }

    public override void PhysicsUpdate()
    {
        base.PhysicsUpdate();

        UpdateHorizontalMotion();

        // 曲线段角色朝向完全由 MotionDriver 曲线旋转驱动，代码预测转向只在交权后接管。
        if (hasAnimationTime && animationTime >= motionControlEndTime)
        {
            UpdateTargetRotation(GetMovementInput());
            RotateTowardTargetRotation();
        }
    }

    #endregion

    #region Main Methods

    /// <summary>
    /// Enter/Exit 共用的状态缓存清零：动画时间与输入平滑候选都以各自起点重新开始；
    /// 曲线转身基线（lastCurveYaw）由 MotionDriver Begin/Stop 清零。不触碰 Rigidbody，
    /// 当前速度留给下一个状态从真实交接结果继续接管。
    /// </summary>
    private void ResetHorizontalMotionCaches()
    {
        animationTime = 0f;
        normalizedTime = 0f;
        inputVelocity = Vector3.zero;
        inputDampVelocity = Vector3.zero;
        hasAnimationTime = false;
        inputBlendStarted = false;
    }

    /// <summary>
    /// 起步方向分桶：输入相对当前前向的夹角量化到 45° 扇区（公式在基类，唯一副本）。
    /// 零输入兜底正前（对齐 BBB：DesiredLocalMoveAngle=0 → Fwd）。
    /// </summary>
    private int GetStartDirectionIndex()
    {
        Vector3 direction = GetMovementDirection();

        if (direction.sqrMagnitude < 0.0001f)
        {
            return 0; // 无输入兜底正前（对齐 BBB：DesiredLocalMoveAngle=0 → Fwd）
        }

        return GetDirectionIndex(stateMachine.Player.transform.forward, direction);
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
    /// 单时间点交权分派（BBB Calculate*Velocity 双方法风格）：交权点前完全曲线控制，
    /// 交权点后代码接管；两相各自独立成方法，每个物理帧只走其一。
    /// </summary>
    private void UpdateHorizontalMotion()
    {
        if (!hasAnimationTime)
        {
            return;
        }

        if (animationTime < motionControlEndTime)
        {
            CurvePhasePhysics();
            return;
        }

        InputPhasePhysics();
    }

    /// <summary>
    /// 曲线相：动画说了算，输入完全退出；复放（速度+旋转）委托 MotionDriver 单写。
    /// </summary>
    private void CurvePhasePhysics()
    {
        motionDriver.PhysicsUpdate();
    }

    /// <summary>
    /// 输入相：首个越过交权点的物理帧以真实速度为起点播种平滑，保证与曲线尾速连续，
    /// 同时把代码转向的起点对齐到曲线结束时的朝向；随后 SmoothDamp 收敛到 Run 目标速度。
    /// 目标速度只在输入相按需计算——曲线相由动画说了算，无需预测。
    /// </summary>
    private void InputPhasePhysics()
    {
        Rigidbody rigidbody = stateMachine.Player.Rigidbody;

        // 首帧播种：以交权时刻真实水平速度为起点，与曲线尾速数学连续。
        if (!inputBlendStarted)
        {
            Vector3 currentVelocity = rigidbody.linearVelocity;
            inputVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            inputDampVelocity = Vector3.zero;
            inputBlendStarted = true;

            ResetRotationForInputTransition();
        }

        Vector3 targetHorizontalVelocity =
            GetMovementDirection() * GetMovementSpeed(GroundedData.RunData.SpeedModifier);
        targetHorizontalVelocity.y = 0f;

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
