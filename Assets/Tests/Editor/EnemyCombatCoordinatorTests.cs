using NUnit.Framework;
using UnityEngine;

public class EnemyCombatCoordinatorTests
{
    private GameObject enemyA;
    private GameObject enemyB;
    private GameObject enemyFar;

    [TearDown]
    public void TearDown()
    {
        if (enemyA != null) Object.DestroyImmediate(enemyA);
        if (enemyB != null) Object.DestroyImmediate(enemyB);
        if (enemyFar != null) Object.DestroyImmediate(enemyFar);
    }

    [Test]
    public void MissileToken_EnforcesMaxConcurrentLimit()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object a = new object();
        object b = new object();

        Assert.That(coordinator.TryAcquireMissileToken(a, 0f), Is.True);
        Assert.That(coordinator.TryAcquireMissileToken(b, 0.1f), Is.False);
    }

    [Test]
    public void MissileToken_ReleaseAllowsWaitingMemberToAcquire()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object a = new object();
        object b = new object();

        Assert.That(coordinator.TryAcquireMissileToken(a, 0f), Is.True);
        coordinator.ReleaseMissileToken(a);
        Assert.That(coordinator.TryAcquireMissileToken(b, 0.1f), Is.True);
    }

    [Test]
    public void MissileToken_UnregisterImmediatelyReleasesHeldToken()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        enemyA = new GameObject("EnemyA");
        enemyB = new GameObject("EnemyB");

        coordinator.Register(enemyA.transform, null);
        coordinator.Register(enemyB.transform, null);

        Assert.That(coordinator.TryAcquireMissileToken(enemyA.transform, 0f), Is.True);
        coordinator.Unregister(enemyA.transform);
        Assert.That(coordinator.TryAcquireMissileToken(enemyB.transform, 0.1f), Is.True);
    }

    [Test]
    public void MissileToken_ExpiredLeaseAutoReleasesForOtherMember()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object a = new object();
        object b = new object();

        Assert.That(coordinator.TryAcquireMissileToken(a, 0f), Is.True);
        Assert.That(coordinator.TryAcquireMissileToken(b, 1.6f), Is.True);
    }

    [Test]
    public void BroadcastAlert_NotifiesOnlyAlliesWithinAlertRadius()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        enemyA = new GameObject("EnemyA");
        enemyB = new GameObject("EnemyB");
        enemyFar = new GameObject("EnemyFar");

        enemyA.transform.position = Vector3.zero;
        enemyB.transform.position = new Vector3(12f, 0f, 0f);
        enemyFar.transform.position = new Vector3(30f, 0f, 0f);

        bool nearAlerted = false;
        bool farAlerted = false;

        coordinator.Register(enemyA.transform, _ => { });
        coordinator.Register(enemyB.transform, _ => nearAlerted = true);
        coordinator.Register(enemyFar.transform, _ => farAlerted = true);

        coordinator.BroadcastAlert(enemyA.transform, new Vector3(0f, 1f, 10f));

        Assert.That(nearAlerted, Is.True);
        Assert.That(farAlerted, Is.False);
    }
}
