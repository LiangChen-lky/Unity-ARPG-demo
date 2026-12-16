using UnityEngine;

[CreateAssetMenu(fileName = "Enemy", menuName = "Custom/Character/Enemy")]
public class EnemySO : ScriptableObject
{
    // EnemySO 只保存静态初始值，运行时生命由 EnemyStats 单独维护。
    [field: SerializeField, Min(0.01f)] public float MaxHealth { get; private set; } = 3f;

    [field: Tooltip("进入该距离内停止追击。")]
    [field: SerializeField, Min(0f)] public float StopDistance { get; private set; } = 6f;

    [field: Header("Perception")]
    [field: SerializeField] public LayerMask ObstructionMask { get; private set; } = 1 << 6;
    [field: SerializeField, Min(0f)] public float SightRange { get; private set; } = 30f;
    [field: SerializeField, Range(0f, 360f)] public float FieldOfView { get; private set; } = 120f;
    [field: SerializeField, Min(0f)] public float ProximitySenseRange { get; private set; } = 9f;
    [field: SerializeField, Min(0f)] public float DisengageRange { get; private set; } = 45f;
    [field: SerializeField, Min(0f)] public float MemoryDuration { get; private set; } = 4f;

    [field: Header("Engagement")]
    [field: SerializeField, Min(0f)] public float MinEngageDistance { get; private set; } = 8f;
    [field: SerializeField, Min(0f)] public float IdealEngageDistance { get; private set; } = 14f;
    [field: SerializeField, Min(0f)] public float MaxEngageDistance { get; private set; } = 22f;
    [field: SerializeField, Min(0.1f)] public float StrafeSwitchInterval { get; private set; } = 3f;

    [field: Header("Steering")]
    [field: SerializeField, Min(0.5f)] public float ObstacleProbeDistance { get; private set; } = 3.5f;
    [field: SerializeField, Min(0f)] public float AllySeparationDistance { get; private set; } = 4f;

    [field: Header("Attack")]
    [field: SerializeField, Min(0.01f)] public float FireInterval { get; private set; } = 1.5f;
}
