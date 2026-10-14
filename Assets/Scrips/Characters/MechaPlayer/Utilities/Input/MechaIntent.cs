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
    public Vector2 Move { get; }

    public MoveGear Gear { get; }

    public bool ThrottleHeld { get; }

    public VerticalIntent Vertical { get; }

    public MechaIntent(Vector2 move, MoveGear gear, bool throttleHeld, VerticalIntent vertical)
    {
        Move = move;
        Gear = gear;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
    }
}
