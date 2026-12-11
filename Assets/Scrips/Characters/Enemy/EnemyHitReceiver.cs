using UnityEngine;

public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    [field: Tooltip("命中后禁止行动的秒数。")]
    [field: SerializeField, Min(0f)] public float StaggerDuration { get; private set; } = 0.2f;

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

        // 结算伤害并刷新硬直计时。
        stats.TakeDamage(context.Damage);
        staggerRemaining = StaggerDuration;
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
