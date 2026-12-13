using NUnit.Framework;
using UnityEngine;

public class MechaCombatTests
{
    private GameObject root;

    [TearDown]
    public void TearDown()
    {
        if (root != null)
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void Stats_DeathBroadcastsExactlyOnce()
    {
        MechaStats stats = CreateStats(10f);
        int deaths = 0;
        stats.Died += () => deaths++;

        // 连续结算致死与后续伤害。
        stats.TakeDamage(10f);
        stats.TakeDamage(5f);

        Assert.That(stats.IsDead, Is.True);
        Assert.That(stats.CurrentHealth, Is.EqualTo(0f));
        Assert.That(deaths, Is.EqualTo(1));
    }

    [Test]
    public void HitReceiver_ForwardsDamageToStats()
    {
        MechaStats stats = CreateStats(100f);
        MechaHitReceiver receiver = root.AddComponent<MechaHitReceiver>();
        receiver.Initialize(stats);

        // 转发命中中的伤害。
        receiver.ReceiveHit(new HitContext(Vector3.zero, Vector3.forward, AttackForce.Medium, 35f));

        Assert.That(stats.CurrentHealth, Is.EqualTo(65f));
    }

    private MechaStats CreateStats(float maxHealth)
    {
        // 创建带属性的机娘对象。
        root = new GameObject("Mecha");
        MechaStats stats = root.AddComponent<MechaStats>();
        stats.Initialize(maxHealth);
        return stats;
    }
}
