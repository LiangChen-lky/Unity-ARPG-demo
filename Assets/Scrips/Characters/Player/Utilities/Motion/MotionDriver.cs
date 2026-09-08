using UnityEngine;

/// <summary>
/// 根据动画运动曲线驱动 Rigidbody：经典模式（锁定单一水平方向，只消费 SpeedCurve，
/// 测试保护）与曲线模式（方向跟随：速度沿每物理帧当前 forward + RotationCurve 累计 yaw
/// 增量转身，旋转/速度同帧单写）。状态负责动画进度与阶段判定，本类不参与 Animator、
/// 输入和状态切换。
/// </summary>
public sealed class MotionDriver
{
    private enum Mode
    {
        None,
        LockedDirection, // 经典：锁定方向，只消费 SpeedCurve
        CurveDriven      // 曲线：方向跟随 forward + 消费 RotationCurve
    }

    private readonly Rigidbody rigidbody;

    private AnimationMotionData motionData;
    private Vector3 motionDirection; // 仅 LockedDirection 使用
    private float normalizedTime;
    private bool isActive;
    private bool hasNormalizedTime;
    private Mode mode;
    // 曲线模式旋转增量缓存：上一帧累计 yaw，本帧差值即增量；Begin/Stop 清零防瞬回。
    private float lastCurveYaw;

    public MotionDriver(Rigidbody rigidbody)
    {
        this.rigidbody = rigidbody;
    }

    // 经典模式：锁定方向（既有契约，Stop/Dodge/Attack 与旧测试零改动）
    public void Begin(AnimationMotionData data, Vector3 direction)
    {
        motionData = data;
        direction.y = 0f;
        motionDirection = direction.normalized;
        mode = Mode.LockedDirection;
        ResetRuntimeState();
    }

    // 曲线模式：方向跟随 forward + RotationCurve（run-start 曲线段 / 阶段 2 八向复用）
    public void Begin(AnimationMotionData data)
    {
        motionData = data;
        mode = Mode.CurveDriven;
        ResetRuntimeState();
    }

    /// <summary>
    /// 缓存状态从 Animator 读取的归一化进度，实际 Rigidbody 写入留到固定物理帧。
    /// </summary>
    public void SetNormalizedTime(float time)
    {
        normalizedTime = time;
        hasNormalizedTime = true;
    }

    public void Stop()
    {
        motionData = null;
        hasNormalizedTime = false;
        isActive = false;
        mode = Mode.None;
        lastCurveYaw = 0f;
    }

    /// <summary>
    /// 按烘焙时长把归一化进度换算为曲线秒数，再按激活模式分发到对应复放方法。
    /// </summary>
    public void PhysicsUpdate()
    {
        if (!isActive || !hasNormalizedTime)
        {
            return;
        }

        float sampleTime = Mathf.Clamp01(normalizedTime) * motionData.BakedDuration;
        if (mode == Mode.CurveDriven)
        {
            ApplyCurveDrivenVelocity(sampleTime);
        }
        else
        {
            ApplyLockedDirectionVelocity(sampleTime);
        }
    }

    /// <summary>
    /// 经典模式：锁定方向 × SpeedCurve，只替换水平速度并保留竖直速度。
    /// </summary>
    private void ApplyLockedDirectionVelocity(float sampleTime)
    {
        float speed = motionData.SpeedCurve.Evaluate(sampleTime);
        Vector3 velocity = rigidbody.linearVelocity;
        velocity.x = motionDirection.x * speed;
        velocity.z = motionDirection.z * speed;
        rigidbody.linearVelocity = velocity;
    }

    /// <summary>
    /// 曲线模式：先按 RotationCurve 累计 yaw 增量转身，速度沿转身后的 forward。
    /// 与旧内联同序（先旋转后读方向）；L0 平曲线增量恒 0，行为等价锁定前向。
    /// </summary>
    private void ApplyCurveDrivenVelocity(float sampleTime)
    {
        float speed = motionData.SpeedCurve.Evaluate(sampleTime);
        ApplyCurveRotation(motionData.RotationCurve.Evaluate(sampleTime));

        // 方向从刚体姿态读：MoveRotation 只更新 body pose，transform 要等物理同步，
        // 读 rigidbody.rotation 才能与本帧转身同帧一致（否则旋转→方向滞后一帧）。
        Vector3 forward = rigidbody.rotation * Vector3.forward;
        forward.y = 0f;
        Vector3 velocity = forward.normalized * speed;
        velocity.y = rigidbody.linearVelocity.y;
        rigidbody.linearVelocity = velocity;
    }

    /// <summary>
    /// 曲线转身增量执行：上一帧累计 yaw 与本帧值之差即增量，MoveRotation 单写。
    /// </summary>
    private void ApplyCurveRotation(float curveYaw)
    {
        if (Mathf.Approximately(curveYaw, lastCurveYaw))
        {
            return;
        }

        float deltaYaw = curveYaw - lastCurveYaw;
        lastCurveYaw = curveYaw;
        rigidbody.MoveRotation(rigidbody.rotation * Quaternion.Euler(0f, deltaYaw, 0f));
    }

    private void ResetRuntimeState()
    {
        normalizedTime = 0f;
        hasNormalizedTime = false;
        isActive = true;
        lastCurveYaw = 0f;
    }
}
