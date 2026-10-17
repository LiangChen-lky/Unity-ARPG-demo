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

    protected MechaSO Data => stateMachine.MechaPlayer.Data;

    protected MechaRotationData RotationData => Data.RotationData;

    // 本帧刚按下的油门边沿，由允许源状态在 Update 开头消费。
    protected bool ThrottleEdge { get; private set; }

    #region IState Methods

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput()
    {
        ReadIntent();

        // 边沿由消费者自算：先比较上一帧电平再写回，避免每帧覆盖吃不到边沿。
        ThrottleEdge = stateMachine.ReusableData.Intent.ThrottleHeld
            && !stateMachine.ReusableData.WasThrottleHeld;
        stateMachine.ReusableData.WasThrottleHeld = stateMachine.ReusableData.Intent.ThrottleHeld;
    }

    public virtual void Update() { }

    public virtual void PhysicsUpdate()
    {
        // 按“曲线是否激活”分派，而不是本步采样成败。
        if (stateMachine.MechaPlayer.CurveSampler.IsActive)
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

    private void ReadIntent()
    {
        stateMachine.ReusableData.Intent = stateMachine.IntentReader.Read();
    }

    protected void Move()
    {
        if (!HasMovementInput())
        {
            return;
        }

        float speed = GetMovementSpeed();
        if (speed <= 0f)
        {
            return;
        }

        Vector3 movementDirection = GetMovementDirection();

        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(movementDirection * speed);
    }

    // 有输入才刷新目标角，阻尼推进无条件执行。
    protected void Rotate()
    {
        if (HasMovementInput())
        {
            Vector3 movementDirection = GetMovementDirection();
            if (movementDirection.sqrMagnitude > Mathf.Epsilon)
            {
                UpdateTargetRotation(movementDirection);
            }
        }

        RotateTowardTargetRotation();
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
        float currentYAngle = stateMachine.MechaPlayer.Rigidbody.rotation.eulerAngles.y;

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

        stateMachine.MechaPlayer.Rigidbody.MoveRotation(Quaternion.Euler(0f, smoothingYAngle, 0f));
    }

    private void PhysicsUpdateInputSegment()
    {
        Rotate();
        Move();
    }

    // 采样只在此处发生一次：曲线增量偏航的基线是有状态的。
    private void PhysicsUpdateCurveSegment()
    {
        Rigidbody body = stateMachine.MechaPlayer.Rigidbody;

        if (!stateMachine.MechaPlayer.CurveSampler.TrySample(body.rotation, out MechaCurveSample sample))
        {
            return;
        }

        ApplyCurveYaw(body, sample.DeltaYaw);
        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(sample.VelocityXZ);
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
        return stateMachine.ReusableData.Intent.Move != Vector2.zero;
    }

    // 贴地且有输入时按请求档进走/跑。
    protected void OnMove()
    {
        if (!stateMachine.MechaPlayer.Thruster.IsGrounded)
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

    // 水平速度由状态声明：地面按请求档，空中用统一空速；基类只读，不替状态决定。
    protected void SetMovementSpeed(float speed)
    {
        stateMachine.ReusableData.HorizontalSpeed = speed;
    }

    protected float GetMovementSpeed()
    {
        return stateMachine.ReusableData.HorizontalSpeed;
    }

    protected Vector3 GetMovementDirection()
    {
        Vector2 input = stateMachine.ReusableData.Intent.Move;
        Vector3 forward = stateMachine.MechaPlayer.MainCameraTransform.forward;
        Vector3 right = stateMachine.MechaPlayer.MainCameraTransform.right;

        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return forward * input.y + right * input.x;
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
        Vector3 velocity = stateMachine.MechaPlayer.Rigidbody.linearVelocity;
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

        return stateMachine.MechaPlayer.Animancer.Play(transition);
    }

    // 机头前向（水平化）。
    protected Vector3 GetNoseDirection()
    {
        Vector3 forward = stateMachine.MechaPlayer.Rigidbody.rotation * Vector3.forward;
        forward.y = 0f;
        return forward.normalized;
    }

    // 立即把朝向对齐到给定方向：写目标角、清阻尼进度与速度，再落笔旋转。
    protected void SnapRotationToDirection(Vector3 direction)
    {
        UpdateTargetRotation(direction);
        stateMachine.ReusableData.DampedTargetRotationPassedTime = 0f;
        stateMachine.ReusableData.DampedTargetRotationVelocity = 0f;
        stateMachine.MechaPlayer.Rigidbody.MoveRotation(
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

        return stateMachine.MechaPlayer.Animancer.Play(transition, transition.FadeDuration, FadeMode.FromStart);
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
        if (stateMachine.MechaPlayer.Thruster.IsGrounded)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.FallingState);
        return true;
    }

    #endregion
}
