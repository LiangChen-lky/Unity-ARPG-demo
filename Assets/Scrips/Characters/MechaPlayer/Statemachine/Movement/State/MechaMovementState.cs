using System;
using Animancer;
using UnityEngine;

/// <summary>
/// 机娘移动状态基类：读输入、解算方向、转向与水平速度。
/// 与 ARPG 的 PlayerMovementState 的关键差别是没有「无输入就整体早退」的公共门：
/// 水平推动由输入决定；垂直由各状态设置 VerticalPolicy，基类不写 Y。
/// 每物理步只走两套互斥模型之一：曲线段（MechaMotionCurve 在驱动）或输入段（日常走跑）。
/// 状态只提交候选，不直接写速度；速度的合成与编排点是推力器（垂直按政策；水平由本基类提交候选）。
/// 朝向的 MoveRotation 也只在本基类：曲线段用曲线增量，输入段走阻尼。
/// </summary>
public class MechaMovementState : IState
{
    protected readonly MechaMovementStateMachine stateMachine;

    public MechaMovementState(MechaMovementStateMachine stateMachine)
    {
        this.stateMachine = stateMachine;
    }

    // 动画资产捷径，避免子状态反复钻 Player.Data。
    protected MechaLocomotionAnimData LocomotionAnimData => stateMachine.Player.Data.LocomotionAnimData;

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
        // 本步水平运动走两套互斥模型之一。判断依据是「模式」而不是「本步采样成败」：
        // 曲线激活期间即使还没拿到播放进度，阻尼也不得插手朝向，否则一个动作里会冒出两个转向来源。
        if (stateMachine.Player.MotionCurve.IsActive)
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

    // 状态侧唯一的输入入口：交给映射层翻译，状态只拿结果，不碰 MechaActions。
    // 意图落在 ReusableData 上，同一帧的 Update 与 PhysicsUpdate 读到的是同一份快照。
    private void ReadIntent()
    {
        stateMachine.ReusableData.Intent = stateMachine.IntentReader.Read();
    }

    // 只提交水平目标速度：真正写入归推力器，避免与贴地浮空力抢写 linearVelocity。
    private void Move()
    {
        if (!HasMovementInput())
        {
            return;
        }

        Vector3 movementDirection = GetMovementDirection();
        float speed = GetMovementSpeed();

        stateMachine.Player.Thruster.SetHorizontalVelocity(movementDirection * speed);
    }

    // 朝向分两步：有输入时刷新目标角，之后无条件推进阻尼。
    // 推进不能跟在输入判断后面——阻尼让「还没转到位」变成可以跨状态的状态，
    // 松开摇杆后若不再推进，机头会僵在半路（旧的恒速转向一帧就到，看不出这个问题）。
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

    // 输入方向变了才重设目标角并把进度清零；方向不变时保留旧目标与进度，
    // 阻尼才能持续收敛到同一个目标，而不是每帧重启。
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

    // 指数阻尼逼近目标角：smoothTime 取「到位时长 - 已用进度」并逐帧缩短，
    // 保证在 TargetRotationReachTime 内转到位，而不是无限逼近下去。
    private void RotateTowardTargetRotation()
    {
        // 读刚体朝向而不是 transform.forward：MoveRotation 只保证刚体位姿当帧更新，Transform 会滞后。
        float currentYAngle = stateMachine.Player.Rigidbody.rotation.eulerAngles.y;

        if (Mathf.Approximately(currentYAngle, stateMachine.ReusableData.TargetRotationAngle))
        {
            return;
        }

        float smoothTime = stateMachine.Player.Data.HorizontalData.TargetRotationReachTime
            - stateMachine.ReusableData.DampedTargetRotationPassedTime;

        float smoothingYAngle = Mathf.SmoothDampAngle(
            currentYAngle,
            stateMachine.ReusableData.TargetRotationAngle,
            ref stateMachine.ReusableData.DampedTargetRotationVelocity,
            smoothTime,
            Mathf.Infinity,
            Time.fixedDeltaTime);
        stateMachine.ReusableData.DampedTargetRotationPassedTime += Time.fixedDeltaTime;

        stateMachine.Player.Rigidbody.MoveRotation(Quaternion.Euler(0f, smoothingYAngle, 0f));
    }

    // 输入段（日常走跑）：朝向阻尼到输入方向，水平提交档位速度。
    private void PhysicsUpdateInputSegment()
    {
        Rotate();
        Move();
    }

    // 曲线段（Stop / 未来 Dash·Land）：朝向与水平位移都来自同一次采样。
    // 采样只在这里发生一次——MechaMotionCurve 的增量偏航基线是有状态的：同一时刻采第二遍恒得 0，偏航会全落到先采的那一方。
    private void PhysicsUpdateCurveSegment()
    {
        Rigidbody body = stateMachine.Player.Rigidbody;

        if (!stateMachine.Player.MotionCurve.TrySample(body.rotation, out MechaHorizontalSample sample))
        {
            return;
        }

        ApplyCurveYaw(body, sample.DeltaYaw);
        stateMachine.Player.Thruster.SetHorizontalVelocity(sample.VelocityXZ);
    }

    // 曲线段的朝向：增量偏航直接叠加。0 就不写，省一次无意义的 MoveRotation。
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

    // 输入是相机相对的：按相机偏航把二维输入转成世界方向，镜头转动后操控意图不变。
    protected Vector3 GetMovementDirection()
    {
        Vector2 input = stateMachine.ReusableData.Intent.Move;
        Vector3 forward = stateMachine.Player.MainCameraTransform.forward;
        Vector3 right = stateMachine.Player.MainCameraTransform.right;

        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        return forward * input.y + right * input.x;
    }

    // 世界方向取偏航角（度，0..360）。必须与 Rigidbody.rotation.eulerAngles.y 同口径，
    // 否则到位判断里的 Approximately 永远不成立，每帧都会重设目标、阻尼被反复重启。
    private static float GetDirectionAngle(Vector3 direction)
    {
        float directionAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        if (directionAngle < 0f)
        {
            directionAngle += 360f;
        }

        return directionAngle;
    }

    // 档位 → 速度的映射只此一处：档位是意图，速度是参数（设计 §3.2）。
    // 走 / 跑的判定已经由映射层做完，这里不再比阈值，否则定义会散成两处。
    protected float GetMovementSpeed()
    {
        switch (stateMachine.ReusableData.Intent.Tier)
        {
            case SpeedTier.Walk:
                return stateMachine.Player.Data.HorizontalData.WalkSpeed;

            case SpeedTier.Run:
                return stateMachine.Player.Data.HorizontalData.RunSpeed;

            default:
                // Idle 档走不到这里（Move() 已按无水平输入早退）；Boost 属 P1 Sprint，不经本映射。
                throw new InvalidOperationException(
                    nameof(MechaMovementState) + " 没有 " + stateMachine.ReusableData.Intent.Tier + " 档的速度映射。");
        }
    }

    // 单独取水平速度，避免把垂直速度算进加减速而被抵消掉。
    protected Vector3 GetHorizontalVelocity()
    {
        Vector3 velocity = stateMachine.Player.Rigidbody.linearVelocity;
        velocity.y = 0f;

        return velocity;
    }

    // 位移归刚体；状态各自 Play 循环或停步片，不再走 LinearMixer。
    protected AnimancerState PlayAnimation(ClipTransition transition)
    {
        if (transition == null || transition.Clip == null)
        {
            throw new InvalidOperationException(
                nameof(MechaMovementState) + " 要播的 " + nameof(ClipTransition) + " 未指定 Clip。");
        }

        return stateMachine.Player.Animancer.Play(transition);
    }

    // 停步等带烘焙位移的动作：Clip 与曲线同属一份 AnimationMotionData。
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
