using UnityEngine;

// 输入层请求的档位：Idle 表示无移动请求；已兑现的速度由 MechaReusableData.HorizontalSpeed 承载。
public enum MoveGear
{
    Idle = 0,
    Walk = 1,
    Run = 2,
}

public enum VerticalIntent
{
    None = 0,
    Ascend = 1,
    Descend = 2,
}

public readonly struct MechaIntent
{
    // 世界水平方向（y 恒为 0，已归一化）；无输入时为零向量。
    public Vector3 Move { get; }

    public MoveGear Gear { get; }

    public bool ThrottleHeld { get; }

    public VerticalIntent Vertical { get; }

    public MechaIntent(Vector3 move, MoveGear gear, bool throttleHeld, VerticalIntent vertical)
    {
        Move = move;
        Gear = gear;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
    }
}
