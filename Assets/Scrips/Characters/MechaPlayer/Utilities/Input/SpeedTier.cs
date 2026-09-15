/// <summary>
/// 水平速度轴的档位（设计 §3.2 的 0-3 档）。
/// 档位是"玩家意图"的量化，不是速度值——每一档跑多快属于 MechaMovementData 的参数。
/// </summary>
public enum SpeedTier
{
    /// <summary>0 档：双足站地，速度 0。</summary>
    Idle = 0,

    /// <summary>1 档：脚沾地慢走。</summary>
    Walk = 1,

    /// <summary>2 档：脚沾地快跑。</summary>
    Run = 2,

    /// <summary>3 档：推进器启动、脚离地的高速巡航，属 M2 的推力器；本轮映射层不会产出它。</summary>
    Boost = 3,
}
