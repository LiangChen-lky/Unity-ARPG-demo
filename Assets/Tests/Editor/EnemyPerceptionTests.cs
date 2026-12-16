using NUnit.Framework;
using UnityEngine;

public class EnemyPerceptionTests
{
    private GameObject self;
    private GameObject target;
    private GameObject wall;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (target != null) Object.DestroyImmediate(target);
        if (wall != null) Object.DestroyImmediate(wall);
    }

    [Test]
    public void Unaware_DetectsTargetInsideSightCone()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 15f));

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
        Assert.That(snapshot.KnownPosition, Is.EqualTo(target.transform.position));
    }

    [Test]
    public void Unaware_DetectsTargetBehindWithinProximityRange()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, -5f));

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
    }

    [Test]
    public void Unaware_NotifyDamagedEntersCombatWithSourcePosition()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, -20f));
        Vector3 shooterPosition = new Vector3(0f, 1f, -20f);

        perception.NotifyDamaged(shooterPosition);
        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
    }

    [Test]
    public void Combat_MaintainsAwarenessWhenTargetMovesBehind()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 12f));
        perception.Evaluate(target.transform, target.transform.position, 0.016f);

        // 进入交战态后目标绕到背后视锥外。
        target.transform.position = new Vector3(0f, 1f, -15f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Combat));
        Assert.That(snapshot.HasLineOfSight, Is.True);
    }

    [Test]
    public void Combat_SwitchesToSearchingWhenObstructedAndForgetsAfterMemoryDuration()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 12f));
        perception.Evaluate(target.transform, target.transform.position, 0.016f);
        Vector3 lastSeen = target.transform.position;

        // 在视线中间放入环境遮挡墙。
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.layer = 6;
        wall.transform.position = new Vector3(0f, 1f, 6f);
        wall.transform.localScale = new Vector3(6f, 4f, 1f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot searching = perception.Evaluate(target.transform, target.transform.position, 1f);
        Assert.That(searching.Awareness, Is.EqualTo(EnemyAwarenessState.Searching));
        Assert.That(searching.HasLineOfSight, Is.False);
        Assert.That(searching.KnownPosition, Is.EqualTo(lastSeen));

        // 超过失视记忆时长后退回未察觉状态。
        EnemyPerceptionSnapshot forgotten = perception.Evaluate(target.transform, target.transform.position, 3.5f);
        Assert.That(forgotten.Awareness, Is.EqualTo(EnemyAwarenessState.Unaware));
        Assert.That(forgotten.HasLineOfSight, Is.False);
    }

    [Test]
    public void Combat_DisengagesWhenTargetExceedsDisengageRange()
    {
        EnemyPerception perception = CreatePerception(new Vector3(0f, 1f, 12f));
        perception.Evaluate(target.transform, target.transform.position, 0.016f);

        // 目标拉开到脱战距离之外。
        target.transform.position = new Vector3(0f, 1f, 50f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target.transform, target.transform.position, 0.016f);

        Assert.That(snapshot.Awareness, Is.EqualTo(EnemyAwarenessState.Unaware));
        Assert.That(snapshot.HasLineOfSight, Is.False);
    }

    private EnemyPerception CreatePerception(Vector3 targetPosition)
    {
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = targetPosition;
        Physics.SyncTransforms();

        return new EnemyPerception(self.transform, 1 << 6, 30f, 120f, 9f, 45f, 4f);
    }
}
