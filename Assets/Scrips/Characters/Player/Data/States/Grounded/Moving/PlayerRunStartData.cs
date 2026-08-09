using System;
using UnityEngine;

[Serializable]
public class PlayerRunStartData
{
    private const float ForwardSectorHalfAngle = 22.5f;
    private const float DirectionAngleTolerance = 0.001f;

    // 第一阶段只验证正前 L0：动画、烘焙曲线和播放参数继续由同一份 MotionData 持有。
    [field: SerializeField] public AnimationMotionData MotionData { get; private set; } = new AnimationMotionData();
    // 曲线驱动在动画内的结束秒数；0 表示首个有效动画快照到来后直接交给输入平滑段。
    [field: SerializeField, Min(0f)] public float MotionControlEndTime { get; private set; }
    // 输入平滑段从交接瞬间的真实 Rigidbody 速度收敛到 Run 目标速度所需时间。
    [field: SerializeField, Min(0f)] public float VelocityBlendDuration { get; private set; } = 0.15f;

    /// <summary>
    /// 第一阶段只让角色本地正前方的 45 度扇区进入起步状态，其余方向继续沿用原 RunningState。
    /// </summary>
    public static bool IsForwardDirection(in Vector2 localDirection)
    {
        if (localDirection == Vector2.zero)
        {
            return false;
        }

        // Angle 的反三角计算在理论边界可能产生数个末位误差，容差只用于稳定包含 22.5 度边界。
        return Vector2.Angle(Vector2.up, localDirection) <=
               ForwardSectorHalfAngle + DirectionAngleTolerance;
    }

    /// <summary>
    /// 配置错误直接中止进入状态，避免用不完整曲线或无效交接时间掩盖资产问题。
    /// </summary>
    public void Validate()
    {
        if (MotionData == null)
        {
            throw new InvalidOperationException("Run 起步运动数据不能为空。");
        }

        if (MotionData.Clip == null)
        {
            throw new InvalidOperationException("Run 起步动画不能为空。");
        }

        if (MotionData.BakedDuration <= 0f)
        {
            throw new InvalidOperationException("Run 起步动画必须先完成运动曲线烘焙。");
        }

        if (MotionControlEndTime < 0f || MotionControlEndTime >= MotionData.BakedDuration)
        {
            throw new InvalidOperationException("Run 起步运动交接时间必须位于 [0, 动画烘焙时长) 范围内。");
        }

        if (VelocityBlendDuration <= 0f)
        {
            throw new InvalidOperationException("Run 起步速度平滑时间必须大于 0。");
        }
    }
}
