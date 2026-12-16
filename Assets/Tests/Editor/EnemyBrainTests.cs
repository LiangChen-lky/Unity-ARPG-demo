using NUnit.Framework;
using UnityEngine;

public class EnemyBrainTests
{
    private GameObject self;
    private GameObject target;

    [TearDown]
    public void TearDown()
    {
        if (self != null) Object.DestroyImmediate(self);
        if (target != null) Object.DestroyImmediate(target);
    }

    [Test]
    public void Brain_RequestsAllReadySidesSimultaneouslyAndReleasesWhenNotReady()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();
        MissileRequest both = MissileRequest.Left | MissileRequest.Right;

        // 双侧都就绪时允许同时请求双侧齐射。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));

        // 进入发射或冷却后就绪掩码清空，意图自动回落以复位上升沿。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.016f, true, MissileRequest.None);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));

        // 恢复就绪后立即允许再次请求。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.032f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));
    }

    [Test]
    public void Brain_RequestsEachSideIndependentlyWithoutCrossSideLockout()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();

        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left));

        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.016f, true, MissileRequest.Right);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Right));
    }

    [Test]
    public void Brain_DoesNotConsumeGunCooldownWhileCannotFire()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();

        // 门控期间不开枪且保留首发冷却。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0f, canFire: false, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.False);

        // 解除门控后立即打出首枪。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.016f, canFire: true, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.True);
    }

    [Test]
    public void Brain_DoesNotRequestWeaponsWhenUnaware()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, -15f));
        MechaRuntimeData data = new MechaRuntimeData();

        brain.Tick(
            target.transform,
            target.transform.position,
            data,
            0.016f,
            0f,
            true,
            MissileRequest.Left | MissileRequest.Right);

        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
        Assert.That(data.Intent.FireHeld, Is.False);
        Assert.That(data.Intent.Facing, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void Brain_FiresWhileStrafingAndOutputsTargetFacingInCombat()
    {
        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f));
        MechaRuntimeData data = new MechaRuntimeData();

        brain.Tick(target.transform, target.transform.position, data, 0.1f, 0f, true, MissileRequest.None);

        Assert.That(data.Intent.Gear, Is.EqualTo(MoveGear.Run));
        Assert.That(data.Intent.FireHeld, Is.True);
        Assert.That(Vector3.Dot(data.Intent.Facing, Vector3.forward), Is.GreaterThan(0.99f));
    }

    [Test]
    public void Brain_HoldsFireAndClearsFacingWhileSearching()
    {
        GameObject wall = null;
        try
        {
            EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f), 1 << 6);
            MechaRuntimeData data = new MechaRuntimeData();

            // 先进入交战态，再放墙遮挡切入搜索态。
            brain.Tick(target.transform, target.transform.position, data, 0.1f, 0f, true, MissileRequest.None);

            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 6;
            wall.transform.position = new Vector3(0f, 1f, 7f);
            wall.transform.localScale = new Vector3(6f, 4f, 1f);
            Physics.SyncTransforms();

            brain.Tick(target.transform, target.transform.position, data, 0.5f, 0.5f, true, MissileRequest.Left);

            Assert.That(data.Intent.Gear, Is.EqualTo(MoveGear.Run));
            Assert.That(data.Intent.FireHeld, Is.False);
            Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
            Assert.That(data.Intent.Facing, Is.EqualTo(Vector3.zero));
        }
        finally
        {
            if (wall != null) Object.DestroyImmediate(wall);
        }
    }

    [Test]
    public void Brain_RespectsCoordinatorMissileTokenLimit()
    {
        EnemyCombatCoordinator coordinator = new EnemyCombatCoordinator(1, 1.5f, 20f);
        object otherOwner = new object();
        Assert.That(coordinator.TryAcquireMissileToken(otherOwner, 0f), Is.True);

        EnemyBrain brain = CreateBrain(new Vector3(0f, 1f, 14f), 0, coordinator);
        MechaRuntimeData data = new MechaRuntimeData();

        // 配额被占用时禁止发射导弹。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.1f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));

        // 配额释放后立即放行就绪导弹。
        coordinator.ReleaseMissileToken(otherOwner);
        brain.Tick(target.transform, target.transform.position, data, 0.016f, 0.2f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left));
    }

    private EnemyBrain CreateBrain(
        Vector3 targetPosition,
        LayerMask obstructionMask = default,
        EnemyCombatCoordinator coordinator = null)
    {
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = targetPosition;
        Physics.SyncTransforms();

        EnemyPerception perception = new EnemyPerception(self.transform, obstructionMask, 30f, 120f, 9f, 45f, 4f);
        EnemySteering steering = new EnemySteering(self.transform, obstructionMask, 8f, 14f, 22f, 3f, 3.5f, 4f);

        return new EnemyBrain(self.transform, perception, steering, 22f, 1.5f, coordinator);
    }
}
