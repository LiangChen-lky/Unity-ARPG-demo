using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class EnemySteeringTests
{
    private GameObject self;
    private GameObject ally;
    private GameObject wall;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (ally != null) Object.DestroyImmediate(ally);
        if (wall != null) Object.DestroyImmediate(wall);
    }

    [Test]
    public void Combat_RetreatsWhenCloserThanMinEngageDistance()
    {
        EnemySteering steering = CreateSteering();
        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 4f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.z, Is.LessThan(-0.5f));
    }

    [Test]
    public void Combat_StrafesTangentiallyWithinIdealBandAndFlipsDirection()
    {
        EnemySteering steering = CreateSteering();
        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 14f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 firstMove, out MoveGear firstGear);
        Assert.That(firstGear, Is.EqualTo(MoveGear.Run));
        Assert.That(Mathf.Abs(firstMove.x), Is.GreaterThan(0.5f));

        // 推进超过环绕换向间隔后应翻转横向方向。
        steering.Resolve(snapshot, null, 3.1f, out Vector3 secondMove, out _);
        Assert.That(firstMove.x * secondMove.x, Is.LessThan(0f));
    }

    [Test]
    public void Combat_AdvancesWhenBeyondMaxEngageDistance()
    {
        EnemySteering steering = CreateSteering();
        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 28f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.z, Is.GreaterThan(0.5f));
    }

    [Test]
    public void Steering_AvoidsObstacleBlockingDesiredDirection()
    {
        EnemySteering steering = CreateSteering();

        // 在正前方放置环境墙阻挡直行槽。
        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.layer = 6;
        wall.transform.position = new Vector3(0f, 1f, 2f);
        wall.transform.localScale = new Vector3(1.5f, 3f, 0.5f);
        Physics.SyncTransforms();

        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 28f), 0f);

        steering.Resolve(snapshot, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(Mathf.Abs(move.x), Is.GreaterThan(0.3f));
    }

    [Test]
    public void Steering_SeparatesFromNearbyAlly()
    {
        EnemySteering steering = CreateSteering();

        // 在右侧近距离放置同伴，压制向右环绕槽。
        ally = new GameObject("Ally");
        ally.transform.position = new Vector3(1.5f, 0f, 0f);
        List<Transform> allies = new List<Transform> { self.transform, ally.transform };

        EnemyPerceptionSnapshot snapshot = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Combat, true, new Vector3(0f, 1f, 14f), 0f);

        steering.Resolve(snapshot, allies, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.x, Is.LessThan(0.5f));
    }

    [Test]
    public void Searching_MovesToKnownPositionAndStopsOnArrival()
    {
        EnemySteering steering = CreateSteering();

        EnemyPerceptionSnapshot farSearch = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Searching, false, new Vector3(0f, 1f, 10f), 1f);
        steering.Resolve(farSearch, null, 0.1f, out Vector3 move, out MoveGear gear);

        Assert.That(gear, Is.EqualTo(MoveGear.Run));
        Assert.That(move.z, Is.GreaterThan(0.7f));

        EnemyPerceptionSnapshot arrivedSearch = new EnemyPerceptionSnapshot(
            EnemyAwarenessState.Searching, false, new Vector3(0f, 1f, 1f), 1.5f);
        steering.Resolve(arrivedSearch, null, 0.1f, out Vector3 stopMove, out MoveGear stopGear);

        Assert.That(stopGear, Is.EqualTo(MoveGear.Idle));
        Assert.That(stopMove, Is.EqualTo(Vector3.zero));
    }

    private EnemySteering CreateSteering()
    {
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;
        Physics.SyncTransforms();

        return new EnemySteering(self.transform, 1 << 6, 8f, 14f, 22f, 3f, 3.5f, 4f);
    }
}
