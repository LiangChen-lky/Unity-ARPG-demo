using UnityEngine;

public class MechaHitReceiver : MonoBehaviour, IHitReceiver
{
    private MechaStats stats;

    public void Initialize(MechaStats mechaStats)
    {
        stats = mechaStats;
    }

    public void ReceiveHit(HitContext context)
    {
        // 将命中转为属性伤害。
        if (stats.IsDead)
        {
            return;
        }

        stats.TakeDamage(context.Damage);
    }
}
