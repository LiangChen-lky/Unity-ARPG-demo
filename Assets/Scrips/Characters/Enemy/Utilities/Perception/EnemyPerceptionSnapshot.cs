using UnityEngine;

public enum EnemyAwarenessState
{
    Unaware = 0,
    Combat = 1,
    Searching = 2,
}

public readonly struct EnemyPerceptionSnapshot
{
    public EnemyAwarenessState Awareness { get; }

    public bool HasLineOfSight { get; }

    public Vector3 KnownPosition { get; }

    public float TimeSinceLastSeen { get; }

    public EnemyPerceptionSnapshot(
        EnemyAwarenessState awareness,
        bool hasLineOfSight,
        Vector3 knownPosition,
        float timeSinceLastSeen)
    {
        Awareness = awareness;
        HasLineOfSight = hasLineOfSight;
        KnownPosition = knownPosition;
        TimeSinceLastSeen = timeSinceLastSeen;
    }
}
