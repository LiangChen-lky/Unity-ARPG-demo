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
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();
        MissileRequest both = MissileRequest.Left | MissileRequest.Right;

        // 双侧都就绪时允许同时请求双侧齐射。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));

        // 进入发射或冷却后就绪掩码清空，意图自动回落以复位上升沿。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, MissileRequest.None);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));

        // 任一侧恢复就绪后立即允许再次请求。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, both);
        Assert.That(data.Intent.Missile, Is.EqualTo(both));
    }

    [Test]
    public void Brain_RequestsEachSideIndependentlyWithoutCrossSideLockout()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();

        // 先请求左侧，下一帧右侧就绪时可直接请求右侧，不被左侧锁死。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, MissileRequest.Left);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Left));

        brain.Tick(target.transform, target.transform.position, data, 0.016f, true, MissileRequest.Right);
        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.Right));
    }

    [Test]
    public void Brain_DoesNotConsumeGunCooldownWhileCannotFire()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();

        // 停步门控期间不开枪且保留首发冷却。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, canFire: false, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.False);

        // 停稳解除门控后立即打出首枪。
        brain.Tick(target.transform, target.transform.position, data, 0.016f, canFire: true, MissileRequest.None);
        Assert.That(data.Intent.FireHeld, Is.True);
    }

    [Test]
    public void Brain_DoesNotRequestWeaponsWithoutSight()
    {
        EnemyBrain brain = CreateBrain();
        MechaRuntimeData data = new MechaRuntimeData();

        // 将目标移到背后视锥外。
        target.transform.position = new Vector3(0f, 1f, -5f);

        brain.Tick(
            target.transform,
            target.transform.position,
            data,
            0.016f,
            true,
            MissileRequest.Left | MissileRequest.Right);

        Assert.That(data.Intent.Missile, Is.EqualTo(MissileRequest.None));
        Assert.That(data.Intent.FireHeld, Is.False);
    }

    private EnemyBrain CreateBrain()
    {
        // 创建朝向目标的观察者与追击目标。
        self = new GameObject("Self");
        self.transform.position = Vector3.zero;

        target = new GameObject("Target");
        target.transform.position = new Vector3(0f, 1f, 3f);

        Physics.SyncTransforms();

        EnemyPerception perception = new EnemyPerception(self.transform, 0, 30f, 120f);
        EnemyIntentSource intentSource = new EnemyIntentSource(self.transform, 6f);

        return new EnemyBrain(perception, intentSource, 1.5f);
    }
}
