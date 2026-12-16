using System;
using UnityEngine;

public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    [field: Tooltip("命中后禁止行动的秒数。")]
    [field: SerializeField, Min(0f)] public float StaggerDuration { get; private set; } = 0.2f;

    public event Action<Vector3> HitReceived;

    private EnemyStats stats;
    private float staggerRemaining;

    public bool IsStaggered => staggerRemaining > 0f;

    public void Initialize(EnemyStats enemyStats)
    {
        stats = enemyStats;
    }

    public void ReceiveHit(HitContext context)
    {
        if (stats.IsDead)
        {
            return;
        }

        // 结算伤害、刷新硬直并在存活时通知受击来源。
        stats.TakeDamage(context.Damage);
        staggerRemaining = StaggerDuration;
        if (!stats.IsDead)
        {
            HitReceived?.Invoke(context.SourcePosition);
        }
    }

    private void Update()
    {
        // 推进硬直剩余时间。
        if (staggerRemaining > 0f)
        {
            staggerRemaining = Mathf.Max(staggerRemaining - Time.deltaTime, 0f);
        }
    }
}
