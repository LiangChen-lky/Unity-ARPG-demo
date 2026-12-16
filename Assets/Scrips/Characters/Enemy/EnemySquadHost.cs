using UnityEngine;

public class EnemySquadHost : MonoBehaviour
{
    [field: SerializeField, Min(1)] public int MaxConcurrentMissileSalvos { get; private set; } = 1;

    [field: SerializeField, Min(0.1f)] public float TokenHoldDuration { get; private set; } = 1.5f;

    [field: SerializeField, Min(0f)] public float AlertRadius { get; private set; } = 20f;

    private EnemyCombatCoordinator coordinator;

    public EnemyCombatCoordinator Coordinator =>
        coordinator ??= new EnemyCombatCoordinator(MaxConcurrentMissileSalvos, TokenHoldDuration, AlertRadius);
}
