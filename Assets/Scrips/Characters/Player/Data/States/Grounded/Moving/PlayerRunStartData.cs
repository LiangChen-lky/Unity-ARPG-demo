using System;
using UnityEngine;

[Serializable]
public class PlayerRunStartData
{
    // 第一阶段只验证正前 L0：动画、烘焙曲线和播放参数继续由同一份 MotionData 持有。
    [field: SerializeField] public AnimationMotionData MotionData { get; private set; } = new AnimationMotionData();
    // 曲线运动交还输入控制的秒数：此前位移完全由烘焙 SpeedCurve 接管，到达后改为输入平滑接管。
    // 0 表示首个有效动画快照直接由输入控制（等价官方 RunStartFwd 的 RotationFinishedTime=0）。
    [field: SerializeField, Min(0f)] public float MotionControlEndTime { get; private set; } = 0.75f;
    // 输入候选速度从进入状态时的真实 Rigidbody 速度收敛到 Run 目标速度所需时间。
    [field: SerializeField, Min(0f)] public float VelocityBlendDuration { get; private set; } = 0.15f;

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
            throw new InvalidOperationException("Run 起步运动混合完成时间必须位于 [0, 动画烘焙时长) 范围内。");
        }

        if (VelocityBlendDuration <= 0f)
        {
            throw new InvalidOperationException("Run 起步速度平滑时间必须大于 0。");
        }
    }
}
