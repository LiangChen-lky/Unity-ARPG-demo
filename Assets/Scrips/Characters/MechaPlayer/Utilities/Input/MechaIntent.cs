using UnityEngine;

/// <summary>
/// 一帧的结构化意图：映射层把设备输入翻译成它，运动层只吃它（设计 §3.5）。
/// 它只承载「电平」，不承载「本帧刚按下」这类边沿——输入在动态帧采样、在物理步消费，
/// 一个动态帧可能对应 0 或 N 个物理步；边沿放进这里要么被漏掉、要么被重复处理。
/// 需要边沿的消费者（将来 Dash 读油门）自己比较上一帧的电平。
/// 消费者读到的是这几个字段的**组合**，而不是其中某一个：表现 = f(组合, 历史, 世界状态)。
/// 它是跨层传递的不可变值（一次性、只读、不进 Inspector），
/// 故按项目的「跨层不可变值」那一层命名（先例 HitContext），不带 Data 后缀。
/// </summary>
public readonly struct MechaIntent
{
    /// <summary>水平方向：输入空间的单位方向，无输入时为零向量。</summary>
    /// <remarks>
    /// 幅度已经被 <see cref="Tier"/> 消费过一次，这里再带幅度会让「方向 × 速度」把幅度算第二遍。
    /// 输入空间到世界空间的换算也不在这里——那要知道相机，属运动层的职责。
    /// </remarks>
    public Vector2 Move { get; }

    /// <summary>目标档：由「移动轴幅度 + 走行修饰 + 油门」判定出的、当前**已兑现**的档。</summary>
    public SpeedTier Tier { get; }

    /// <summary>
    /// 油门是否按住。它是独立于移动轴的数字通道，会把档推到 Boost，但要等点火脉冲走完才兑现，
    /// 所以它与 <see cref="Tier"/> 并存不是冗余：前者是「将兑现」，后者是「已兑现」。
    /// </summary>
    public bool ThrottleHeld { get; }

    /// <summary>垂直意图（上升 / 下压 / 无）。</summary>
    public VerticalIntent Vertical { get; }

    public MechaIntent(Vector2 move, SpeedTier tier, bool throttleHeld, VerticalIntent vertical)
    {
        Move = move;
        Tier = tier;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
    }
}
