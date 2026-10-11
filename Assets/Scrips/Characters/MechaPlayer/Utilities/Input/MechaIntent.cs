using UnityEngine;

public enum SpeedTier
{
    Idle = 0,
    Walk = 1,
    Run = 2,
    Boost = 3,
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

    public SpeedTier Tier { get; }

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
