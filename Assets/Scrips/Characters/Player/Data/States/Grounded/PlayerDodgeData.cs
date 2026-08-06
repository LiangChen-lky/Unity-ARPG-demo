using System;
using Animancer;
using UnityEngine;

/// <summary>
/// 锁定状态下的战斗闪避配置。与 PlayerDashData 完全独立：
/// Dash 是非锁定的位移工具（单段动画、有连续次数限制与冷却），
/// Dodge 是锁定的战斗动作（八向动画、无次数限制、必须播完才能转状态）。
/// </summary>
[Serializable]
public class PlayerDodgeData
{
    /// <summary>
    /// 八向扇区数量。运行时按闪避方向相对目标的夹角分桶，索引对应下面字段的声明顺序。
    /// </summary>
    public const int DirectionCount = 8;

    [field: Header("动画")]
    // 八个方向各一段 Clip，声明顺序与运行时分桶索引一一对应（从前向起顺时针 45° 扇区）。
    // 方向名表示「相对锁定目标」的语义：Forward 是朝向目标闪、Backward 是背对目标闪。
    [field: SerializeField] public ClipTransition ForwardAnimation { get; private set; }
    [field: SerializeField] public ClipTransition ForwardRightAnimation { get; private set; }
    [field: SerializeField] public ClipTransition RightAnimation { get; private set; }
    [field: SerializeField] public ClipTransition BackwardRightAnimation { get; private set; }
    [field: SerializeField] public ClipTransition BackwardAnimation { get; private set; }
    [field: SerializeField] public ClipTransition BackwardLeftAnimation { get; private set; }
    [field: SerializeField] public ClipTransition LeftAnimation { get; private set; }
    [field: SerializeField] public ClipTransition ForwardLeftAnimation { get; private set; }

    [field: Header("参数")]
    // 注意：闪避位移由下面的 MotionData 曲线决定，这个值不再影响速度。
    // 它保留下来是因为 PlayerMovementState 的 Move 与 Rotate 共用同一道早退门
    // （MovementSpeedModifier == 0 时两者都不执行），置 0 会连朝向一起关掉。
    [field: SerializeField]
    [field: Range(1f, 3f)]
    public float SpeedModifier { get; private set; } = 2f;

    [field: SerializeField] public PlayerRotationData RotationData { get; private set; }

    [field: Header("位移")]
    // 八个方向共用一条位移曲线：八段 Clip 是同一段位移的朝向变体，水平模长一致（约 3 米），
    // 差别只在朝向，而朝向由状态层按扇区算出、交给 MotionDriver 的 direction 参数。
    // 逐方向烘焙反而不可行：烘焙器只保留本地 Z 分量，纯左右的 Right/Left 会烘出全零曲线。
    // 这里的 Clip 只作为烘焙源，不参与播放；播放走上面八个 Transition。
    [field: SerializeField] public AnimationMotionData MotionData { get; private set; } = new AnimationMotionData();

    /// <summary>
    /// 按扇区索引取动画。索引由状态层算出，越界属于调用方缺陷，直接抛而不夹取到合法范围。
    /// 不额外校验 Clip 是否为空：Animancer 播放空 Clip 时本就会抛，重复校验没有意义。
    /// </summary>
    public ClipTransition GetAnimation(int directionIndex)
    {
        return directionIndex switch
        {
            0 => ForwardAnimation,
            1 => ForwardRightAnimation,
            2 => RightAnimation,
            3 => BackwardRightAnimation,
            4 => BackwardAnimation,
            5 => BackwardLeftAnimation,
            6 => LeftAnimation,
            7 => ForwardLeftAnimation,
            _ => throw new ArgumentOutOfRangeException(
                nameof(directionIndex),
                directionIndex,
                $"闪避方向索引必须落在 [0, {DirectionCount - 1}] 内。")
        };
    }
}
