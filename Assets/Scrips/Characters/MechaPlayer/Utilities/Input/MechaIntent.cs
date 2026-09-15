using UnityEngine;

// SpeedTier 与 VerticalIntent 只作为 MechaIntent 的组成部分被消费，没有独立消费路径，
// 故与 MechaIntent 同文件声明、不各自建脚本（与 PlayerRunStartData 及其方向数据同款）。

/// <summary>
/// 水平速度轴的档位（设计 §3.2 的 0-3 档）。
/// 档位是「玩家意图」的量化，不是速度值——每一档跑多快属于 MechaHorizontalData 的参数。
/// 3 档（Boost）由油门键这条独立通道决定，属 M2 的推力器，本轮映射层不会产出它。
/// </summary>
public enum SpeedTier
{
    Idle = 0,
    Walk = 1,
    Run = 2,
    Boost = 3,
}

/// <summary>
/// 垂直高度轴的意图（设计 §3.1 的第二条轴）。
/// 做成三值枚举而不是两个 bool，「同时上升与下压」就无法被表达，冲突优先级只需要在映射层存在一处。
/// 上升在地面是短按跳 / 长按起飞，空中给上升推力（设计 §3.3、§3.4）。
/// </summary>
public enum VerticalIntent
{
    None = 0,
    Ascend = 1,
    Descend = 2,
}

/// <summary>
/// 一帧的结构化意图：映射层把设备输入翻译成它，运动层只吃它（设计 §3.5）。
/// 它只承载「电平」，不承载「本帧刚按下」这类边沿——输入在动态帧采样、在物理步消费，
/// 一个动态帧可能对应 0 或 N 个物理步；边沿放进这里要么被漏掉、要么被重复处理。
/// 需要边沿的消费者（将来 Dash 读油门）自己比较上一帧的电平。
/// 消费者读到的是这几个字段的「组合」，而不是其中某一个：表现 = f(组合, 历史, 世界状态)。
/// 它是跨层传递的不可变值（一次性、只读、不进 Inspector），
/// 故按项目的「跨层不可变值」那一层命名（先例 HitContext），不带 Data 后缀。
/// </summary>
public readonly struct MechaIntent
{
    // 已归一化（幅度已交给 Tier 判定），输入空间（x=右 / y=前）；无输入时为零向量。
    public Vector2 Move { get; }

    // 由「移动轴幅度 + 走行修饰 + 油门」判定出的、当前「已兑现」的档。
    public SpeedTier Tier { get; }

    // 油门是否按住。它是独立于移动轴的数字通道，会把档推到 Boost，但要等点火脉冲走完才兑现，
    // 所以与 Tier 并存不是冗余：前者是「将兑现」，后者是「已兑现」。
    public bool ThrottleHeld { get; }

    public VerticalIntent Vertical { get; }

    public MechaIntent(Vector2 move, SpeedTier tier, bool throttleHeld, VerticalIntent vertical)
    {
        Move = move;
        Tier = tier;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
    }
}
