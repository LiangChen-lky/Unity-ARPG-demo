using System;
using Animancer;
using UnityEngine;

public class MechaMovementState : IState
{
    protected readonly MechaMovementStateMachine stateMachine;

    public MechaMovementState(MechaMovementStateMachine stateMachine)
    {
        this.stateMachine = stateMachine;
    }

    protected MechaSO Data => stateMachine.Agent.Data;

    protected MechaRotationData RotationData => Data.RotationData;

    // 本帧刚按下的油门边沿，由允许源状态在 Update 开头消费。
    protected bool ThrottleEdge { get; private set; }

    #region IState Methods

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput()
    {
        // 比较并记录油门电平。
        ThrottleEdge = stateMachine.ReusableData.Intent.ThrottleHeld
            && !stateMachine.ReusableData.WasThrottleHeld;
        stateMachine.ReusableData.WasThrottleHeld = stateMachine.ReusableData.Intent.ThrottleHeld;
    }

    public virtual void Update() { }

    public virtual void PhysicsUpdate()
    {
        // 按“曲线是否激活”分派，而不是本步采样成败。
        if (stateMachine.Agent.CurveSampler.IsActive)
        {
            PhysicsUpdateCurveSegment();
        }
        else
        {
            PhysicsUpdateInputSegment();
        }
    }

    #endregion

    #region Main Methods

    protected void Move()
    {
        Vector3 movementDirection = stateMachine.ReusableData.Intent.Move;
        if (movementDirection == Vector3.zero)
        {
            return;
        }

        float speed = GetMovementSpeed();
        if (speed <= 0f)
        {
            return;
        }

        stateMachine.Agent.Thruster.SetHorizontalVelocity(movementDirection * speed);
    }

    // 有目标朝向才刷新目标角，阻尼推进无条件执行。
    protected void Rotate()
    {
        Vector3 rotationDirection = ResolveRotationDirection();
        if (rotationDirection != Vector3.zero)
        {
            UpdateTargetRotation(rotationDirection);
        }

        RotateTowardTargetRotation();
    }

    // 默认顺向对齐位移方向，派生状态可改为硬锁朝向。
    protected virtual Vector3 ResolveRotationDirection()
    {
        return stateMachine.ReusableData.Intent.Move;
    }

    // 方向变了才重设目标角并清零进度。
    private void UpdateTargetRotation(Vector3 direction)
    {
        float directionAngle = GetDirectionAngle(direction);

        if (Mathf.Approximately(directionAngle, stateMachine.ReusableData.TargetRotationAngle))
        {
            return;
        }

        stateMachine.ReusableData.TargetRotationAngle = directionAngle;
        stateMachine.ReusableData.DampedTargetRotationPassedTime = 0f;
    }

    // 指数阻尼逼近，smoothTime 随已用进度缩短。
    private void RotateTowardTargetRotation()
    {
        float currentYAngle = stateMachine.Agent.Rigidbody.rotation.eulerAngles.y;

        if (Mathf.Approximately(currentYAngle, stateMachine.ReusableData.TargetRotationAngle))
        {
            return;
        }

        float smoothTime = RotationData.TargetRotationReachTime
            - stateMachine.ReusableData.DampedTargetRotationPassedTime;

        float smoothingYAngle = Mathf.SmoothDampAngle(
            currentYAngle,
            stateMachine.ReusableData.TargetRotationAngle,
            ref stateMachine.ReusableData.DampedTargetRotationVelocity,
            smoothTime,
            Mathf.Infinity,
            Time.fixedDeltaTime);
        stateMachine.ReusableData.DampedTargetRotationPassedTime += Time.fixedDeltaTime;

        stateMachine.Agent.Rigidbody.MoveRotation(Quaternion.Euler(0f, smoothingYAngle, 0f));
    }

    private void PhysicsUpdateInputSegment()
    {
        Rotate();
        Move();
    }

    private void PhysicsUpdateCurveSegment()
    {
        Rigidbody body = stateMachine.Agent.Rigidbody;

        if (!stateMachine.Agent.CurveSampler.TrySample(body.rotation, out MechaCurveSample sample))
        {
            return;
        }

        ApplyCurveYaw(body, sample.DeltaYaw);
        stateMachine.Agent.Thruster.SetHorizontalVelocity(sample.VelocityXZ);
    }

    private void ApplyCurveYaw(Rigidbody body, float deltaYaw)
    {
        if (Mathf.Approximately(deltaYaw, 0f))
        {
            return;
        }

        body.MoveRotation(body.rotation * Quaternion.Euler(0f, deltaYaw, 0f));
    }

    #endregion

    #region Reusable Methods

    protected bool HasMovementInput()
    {
        return stateMachine.ReusableData.Intent.Move != Vector3.zero;
    }

    // 贴地且有输入时按请求档进走/跑。
    protected void OnMove()
    {
        if (!stateMachine.Agent.Thruster.IsGrounded)
        {
            throw new InvalidOperationException(
                nameof(MechaMovementState) + " 在空中不该进走/跑状态。");
        }

        switch (stateMachine.ReusableData.Intent.Gear)
        {
            case MoveGear.Walk:
                stateMachine.ChangeState(stateMachine.WalkingState);
                return;

            case MoveGear.Run:
                stateMachine.ChangeState(stateMachine.RunningState);
                return;

            default:
                throw new InvalidOperationException(
                    nameof(MechaMovementState) + " 在没有移动请求时不该进走/跑状态。");
        }
    }

    protected void SetMovementSpeed(float speed)
    {
        stateMachine.ReusableData.HorizontalSpeed = speed;
    }

    protected float GetMovementSpeed()
    {
        return stateMachine.ReusableData.HorizontalSpeed;
    }

    private static float GetDirectionAngle(Vector3 direction)
    {
        float directionAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        if (directionAngle < 0f)
        {
            directionAngle += 360f;
        }

        return directionAngle;
    }

    protected Vector3 GetHorizontalVelocity()
    {
        Vector3 velocity = stateMachine.Agent.Rigidbody.linearVelocity;
        velocity.y = 0f;

        return velocity;
    }

    protected AnimancerState PlayAnimation(ClipTransition transition)
    {
        if (transition == null || transition.Clip == null)
        {
            throw new InvalidOperationException(
                nameof(MechaMovementState) + " 要播的 " + nameof(ClipTransition) + " 未指定 Clip。");
        }

        return stateMachine.Agent.Animancer.Play(transition);
    }

    // 机头前向（水平化）。
    protected Vector3 GetNoseDirection()
    {
        Vector3 forward = stateMachine.Agent.Rigidbody.rotation * Vector3.forward;
        forward.y = 0f;
        return forward.normalized;
    }

    protected void SnapRotationToDirection(Vector3 direction)
    {
        UpdateTargetRotation(direction);
        stateMachine.ReusableData.DampedTargetRotationPassedTime = 0f;
        stateMachine.ReusableData.DampedTargetRotationVelocity = 0f;
        stateMachine.Agent.Rigidbody.MoveRotation(
            Quaternion.Euler(0f, stateMachine.ReusableData.TargetRotationAngle, 0f));
    }

    // 油门边沿才点火冲刺。
    protected bool TryEnterDash()
    {
        if (!ThrottleEdge)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.DashState);
        return true;
    }

    protected AnimancerState PlayAnimationFromStart(ClipTransition transition)
    {
        if (transition == null || transition.Clip == null)
        {
            throw new InvalidOperationException(
                nameof(MechaMovementState) + " 要播的 " + nameof(ClipTransition) + " 未指定 Clip。");
        }

        return stateMachine.Agent.Animancer.Play(transition, transition.FadeDuration, FadeMode.FromStart);
    }

    // 锁定入场方向；几乎静止时退回机头前向（Begin 不接受零方向）。
    protected Vector3 GetEntryDirection()
    {
        Vector3 direction = GetHorizontalVelocity();
        return direction.sqrMagnitude > Mathf.Epsilon ? direction : GetNoseDirection();
    }

    protected virtual bool TrySwitchToFlightFromAscend()
    {
        if (stateMachine.ReusableData.Intent.Vertical != VerticalIntent.Ascend)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.FlightState);
        return true;
    }

    protected bool TrySwitchToFallIfAirborne()
    {
        if (stateMachine.Agent.Thruster.IsGrounded)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.FallingState);
        return true;
    }

    #endregion
}
