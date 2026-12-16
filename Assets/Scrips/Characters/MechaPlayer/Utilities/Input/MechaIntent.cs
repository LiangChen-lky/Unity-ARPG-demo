using System;
using UnityEngine;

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

[Flags]
public enum MissileRequest
{
    None = 0,
    Left = 1,
    Right = 2,
}

public readonly struct MechaIntent
{
    public Vector3 Move { get; }

    public MoveGear Gear { get; }

    public bool ThrottleHeld { get; }

    public VerticalIntent Vertical { get; }

    public bool FireHeld { get; }

    public MissileRequest Missile { get; }

    // 硬锁时的世界水平期望朝向，零向量表示自由顺向。
    public Vector3 Facing { get; }

    public MechaIntent(
        Vector3 move,
        MoveGear gear,
        bool throttleHeld,
        VerticalIntent vertical,
        bool fireHeld,
        MissileRequest missile,
        Vector3 facing = default)
    {
        Move = move;
        Gear = gear;
        ThrottleHeld = throttleHeld;
        Vertical = vertical;
        FireHeld = fireHeld;
        Missile = missile;
        Facing = facing;
    }
}
