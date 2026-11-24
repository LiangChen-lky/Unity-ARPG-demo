using UnityEngine;

// 敌人被命中的唯一入口：把命中事实转换成属性变化。
// 将来的受击动画、硬直、击退都落在这里，不进 EnemyStats。
public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    private EnemyStats stats;

    public void Initialize(EnemyStats enemyStats)
    {
        // 依赖由 Enemy 组合根注入，受击组件不依赖 EnemySO 或攻击执行器。
        stats = enemyStats;
    }

    public void ReceiveHit(HitContext context)
    {
        if (stats.IsDead)
        {
            return;
        }

        stats.TakeDamage(context.Damage);
    }
}
