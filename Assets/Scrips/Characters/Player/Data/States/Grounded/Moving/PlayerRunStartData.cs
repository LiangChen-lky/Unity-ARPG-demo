using System;
using UnityEngine;

/// <summary>
/// 单个方向的 Run 起步配置：独立烘焙的位移/转身曲线与该方向专属的交权点。
/// 与 PlayerRunStartData 同文件声明，仅为数据容器不另建脚本。
/// </summary>
[Serializable]
public class PlayerRunStartDirectionData
{
    [field: SerializeField] public AnimationMotionData MotionData { get; private set; } = new AnimationMotionData();

    // 曲线运动交还输入控制的秒数：此前位移完全由烘焙 SpeedCurve 接管，到达后改为输入平滑接管。
    // 0 表示首个有效动画快照直接由输入控制（等价官方 RunStartFwd 的 RotationFinishedTime=0）。
    [field: SerializeField, Min(0f)] public float MotionControlEndTime { get; private set; } = 0.75f;

    // 起步动画结束时着地脚是否为右足（对应 BBB MotionClipData.EndPhase，0=左足 1=右足）：
    // RunningStart Enter 按分桶方向快照，Running Enter 据此选左右足循环，保证起步到循环腿相连续。
    [field: SerializeField] public bool EndsOnRightFoot { get; private set; }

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
    }
}

[Serializable]
public class PlayerRunStartData
{
    /// <summary>
    /// 八向扇区数量。运行时按输入方向相对当前朝向的夹角分桶，索引对应 DirectionData 的声明顺序
    /// （0=L0、1=R45、2=R90、3=R135、4=L180、5=L135、6=L90、7=L45）。
    /// </summary>
    public const int DirectionCount = 8;

    // 八个方向各一份起步数据，声明顺序与运行时分桶索引一一对应（从前向起顺时针 45° 扇区）。
    // 数组本身不对外暴露：外部必须经 GetDirectionData(index) 取数，把"未按 8 向配置/越界"收敛为带上下文的异常。
    [field: SerializeField]
    private PlayerRunStartDirectionData[] DirectionData { get; set; } = CreateEmptyDirectionData();

    // 输入候选速度从进入状态时的真实 Rigidbody 速度收敛到 Run 目标速度所需时间（各方向共享）。
    [field: SerializeField, Min(0f)] public float VelocityBlendDuration { get; private set; } = 0.15f;

    /// <summary>
    /// 按扇区索引取起步数据。索引由状态层算出，越界或未配置属于调用方缺陷，直接抛而不夹取到合法范围。
    /// </summary>
    public PlayerRunStartDirectionData GetDirectionData(int directionIndex)
    {
        if (DirectionData == null || directionIndex < 0 || directionIndex >= DirectionData.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(directionIndex),
                directionIndex,
                $"Run 起步方向索引必须落在 [0, {DirectionCount - 1}] 内，且 DirectionData 已按 8 向完成配置。");
        }

        return DirectionData[directionIndex];
    }

    /// <summary>
    /// 配置错误直接中止进入状态，避免用不完整曲线或无效交接时间掩盖资产问题。
    /// </summary>
    public void Validate()
    {
        if (DirectionData == null || DirectionData.Length != DirectionCount)
        {
            throw new InvalidOperationException(
                $"Run 起步方向数据必须恰好包含 {DirectionCount} 个方向，当前为 "
                + (DirectionData == null ? "null" : DirectionData.Length.ToString()) + "。");
        }

        for (int i = 0; i < DirectionData.Length; i++)
        {
            if (DirectionData[i] == null)
            {
                throw new InvalidOperationException($"Run 起步方向 {i} 未配置（null）。");
            }

            DirectionData[i].Validate();
        }

        if (VelocityBlendDuration <= 0f)
        {
            throw new InvalidOperationException("Run 起步速度平滑时间必须大于 0。");
        }
    }

    /// <summary>
    /// 构造时给出一份 8 元素非空的方向数组，保证代码新建实例（测试等）不直接拿到 null；
    /// 资产里的实际内容仍由作者在 Inspector 逐向录入并烘焙，Validate 通过前不会被真正使用。
    /// </summary>
    private static PlayerRunStartDirectionData[] CreateEmptyDirectionData()
    {
        PlayerRunStartDirectionData[] directionData = new PlayerRunStartDirectionData[DirectionCount];

        for (int i = 0; i < directionData.Length; i++)
        {
            directionData[i] = new PlayerRunStartDirectionData();
        }

        return directionData;
    }
}
