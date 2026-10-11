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

    protected MechaLocomotionAnimData LocomotionAnimData => stateMachine.MechaPlayer.Data.LocomotionAnimData;

    #region IState Methods

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput()
    {
        ReadIntent();
    }

    public virtual void Update() { }

    public virtual void PhysicsUpdate()
    {
        // 按“曲线是否激活”分派，而不是本步采样成败。
        if (stateMachine.MechaPlayer.MotionCurve.IsActive)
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

    private void Move()
    {
        if (!HasMovementInput())
        {
            return;
        }

        Vector3 movementDirection = GetMovementDirection();
        float speed = GetMovementSpeed();

        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(movementDirection * speed);
    }

    // 有输入才刷新目标角，阻尼推进无条件执行。
    private void Rotate()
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

        float smoothTime = stateMachine.MechaPlayer.Data.HorizontalData.TargetRotationReachTime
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

        if (!stateMachine.MechaPlayer.MotionCurve.TrySample(body.rotation, out MechaHorizontalSample sample))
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

    protected float GetMovementSpeed()
    {
        switch (stateMachine.ReusableData.Intent.Tier)
        {
            case SpeedTier.Walk:
                return stateMachine.MechaPlayer.Data.HorizontalData.WalkSpeed;

            case SpeedTier.Run:
                return stateMachine.MechaPlayer.Data.HorizontalData.RunSpeed;

            default:
                throw new InvalidOperationException(
                    nameof(MechaMovementState) + " 没有 " + stateMachine.ReusableData.Intent.Tier + " 档的速度映射。");
        }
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

    protected AnimancerState PlayAnimation(AnimationMotionData motionData)
    {
        if (motionData == null)
        {
            throw new InvalidOperationException(
                nameof(MechaMovementState) + " 要播的 " + nameof(AnimationMotionData) + " 为空。");
        }

        return PlayAnimation(motionData.Animation);
    }

    #endregion
}
