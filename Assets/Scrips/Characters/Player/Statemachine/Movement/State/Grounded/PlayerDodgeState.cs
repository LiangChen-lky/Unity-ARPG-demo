using System;
using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 锁定状态下的战斗闪避：按输入相对锁定目标的方向挑选八向动画。
/// 位移由烘焙曲线经 MotionDriver 驱动，本批不设后摇窗口，
/// 动画必须播完才能转状态，期间拦截闪避与跳跃输入。
/// </summary>
public class PlayerDodgeState : PlayerGroundedState
{
    private readonly PlayerDodgeData dodgeData;
    private readonly MotionDriver motionDriver;

    private AnimancerState dodgeAnimationState;

    public PlayerDodgeState(PlayerMovementStateMachine stateMachine) : base(stateMachine)
    {
        dodgeData = stateMachine.Player.Data.GroundedData.DodgeData;
        motionDriver = new MotionDriver(stateMachine.Player.Rigidbody);
    }

    #region IState Methods

    public override void Enter()
    {
        base.Enter();

        // 这个值不再决定位移速度（位移交给 MotionDriver），只用来打开 base 的 Rotate 早退门。
        stateMachine.ReusableData.MovementSpeedModifier = dodgeData.SpeedModifier;

        // 闪避方向与八向动画共用同一个「相对目标」的角度，避免视觉方向与位移方向不一致。
        Vector3 directionToTarget = GetDirectionToTarget();
        Vector3 dodgeDirection = GetDodgeDirection(directionToTarget);

        PlayDodgeAnimation(directionToTarget, dodgeDirection);

        SetRotationData(dodgeData.RotationData);

        // 八个方向共用同一条曲线，方向由这里锁定；曲线只提供速度大小。
        // 朝向仍交给 base 的 Rotate：UpdateFacingRotation 见 FacingTarget 非空即朝目标。
        motionDriver.Begin(dodgeData.MotionData, dodgeDirection);
    }

    public override void Exit()
    {
        motionDriver.Stop();

        // Dodge 被其他状态提前打断时，旧动画不得在淡出结束后再次切换 HFSM。
        dodgeAnimationState.Events(this).OnEnd = null;
        dodgeAnimationState = null;

        base.Exit();

        SetBaseRotationData();
    }

    public override void Update()
    {
        base.Update();

        motionDriver.SetNormalizedTime(dodgeAnimationState.NormalizedTime);
    }

    public override void PhysicsUpdate()
    {
        base.PhysicsUpdate();

        // 放在 base 之后：base 的 Move 会按输入写一次水平速度，这里用曲线覆盖它。
        motionDriver.PhysicsUpdate();
    }

    #endregion

    #region Main Methods

    /// <summary>
    /// Dodge 只在锁定时被分发，FacingTarget 为空说明分发条件被破坏，直接抛而不静默兜底为前向。
    /// 与目标水平重合同样没有可用方向，一并视为契约破坏。
    /// </summary>
    private Vector3 GetDirectionToTarget()
    {
        Transform facingTarget = stateMachine.ReusableData.FacingTarget;

        if (facingTarget == null)
        {
            throw new InvalidOperationException(
                "PlayerDodgeState 只能在锁定目标存在时进入，当前 FacingTarget 为空。");
        }

        Vector3 directionToTarget = facingTarget.position - stateMachine.Player.transform.position;
        directionToTarget.y = 0f;

        if (directionToTarget.sqrMagnitude <= Mathf.Epsilon)
        {
            throw new InvalidOperationException(
                "PlayerDodgeState 无法在与锁定目标水平重合时决定闪避方向。");
        }

        return directionToTarget.normalized;
    }

    private Vector3 GetDodgeDirection(Vector3 directionToTarget)
    {
        Vector2 movementInput = stateMachine.ReusableData.MovementInput;

        // 无输入时向后闪，对应锁定对战里「后跳拉开距离」的语义。
        if (movementInput == Vector2.zero)
        {
            return -directionToTarget;
        }

        // 有输入时与 Dash、base 的 Move 同口径：输入叠加相机偏航。
        return GetMovementDirection();
    }

    private void PlayDodgeAnimation(Vector3 directionToTarget, Vector3 dodgeDirection)
    {
        int directionIndex = GetDodgeDirectionIndex(directionToTarget, dodgeDirection);
        ClipTransition transition = dodgeData.GetAnimation(directionIndex);

        // Dodge 是可重复触发的一次性动作，每次进入状态都必须从头播放。
        dodgeAnimationState = stateMachine.Player.Animancer.Play(
            transition,
            transition.FadeDuration,
            FadeMode.FromStart);
        dodgeAnimationState.Events(this).OnEnd = OnDodgeAnimationEnded;
    }

    /// <summary>
    /// 参考轴取指向目标的方向而非角色当前前向：从 Idling 起手时角色可能尚未转向目标，
    /// 用当前前向当参考会挑到错误方向的动画。
    /// </summary>
    private int GetDodgeDirectionIndex(Vector3 directionToTarget, Vector3 dodgeDirection)
    {
        float angle = Vector3.SignedAngle(directionToTarget, dodgeDirection, Vector3.up);

        if (angle < 0f)
        {
            angle += 360f;
        }

        // 45° 一个扇区；360° 会被四舍五入到 8，取模折回 Forward。
        return Mathf.RoundToInt(angle / 45f) % PlayerDodgeData.DirectionCount;
    }

    private void OnDodgeAnimationEnded()
    {
        // 本批不设后摇：动画播完才转状态。
        // 不走 OnMove()，那条路径会因 ShouldSprint 分流到 Sprinting，与「闪避不进冲刺」冲突。
        if (stateMachine.ReusableData.MovementInput == Vector2.zero)
        {
            stateMachine.ChangeState(stateMachine.IdlingState);
            return;
        }

        stateMachine.ChangeState(stateMachine.RunningState);
    }

    #endregion

    #region Input Methods

    protected override void OnDashStarted(InputAction.CallbackContext context)
    {
        // 本批闪避不可被闪避打断，也不做预输入缓冲，直接忽略。
    }

    protected override void OnJumpStarted(InputAction.CallbackContext context)
    {
        // 闪避期间显式拦截跳跃输入。
    }

    #endregion
}
