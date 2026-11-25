using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class MissileTests
{
    // 导弹一律放在高空隔离面，避免撞到 MechaSandbox 场景里的地形和道具。
    private const float IsolationHeight = 1000f;

    private readonly List<GameObject> spawned = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        // EditMode 下用 DestroyImmediate，否则测试之间会互相污染。
        foreach (GameObject go in spawned)
        {
            if (go != null)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        spawned.Clear();
    }

    [Test]
    public void GuidedVelocityRespectsTurnRateAndAcceleration()
    {
        // 90°/s 转 0.1 秒最多转 9°，速率同期从 10 增至 11。
        Vector3 result = Missile.CalculateGuidedVelocity(
            Vector3.forward * 10f, Vector3.right, 30f, 10f, 90f, 0.1f);

        Assert.That(
            Vector3.Angle(Vector3.forward, result.normalized),
            Is.LessThanOrEqualTo(9.001f));
        Assert.That(result.magnitude, Is.EqualTo(11f).Within(0.001f));
    }

    [Test]
    public void EjectionVelocityIncludesOwnerVelocityOnce()
    {
        // 角色速度只在初始化时叠加一次，出膛方向仍由炮管决定。
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.right * 20f, Vector3.forward);

        Assert.That(
            missile.Velocity,
            Is.EqualTo(Vector3.right * 20f + Vector3.forward * missile.LaunchSpeed));
    }

    [Test]
    public void ZeroDirectionThrows()
    {
        Missile missile = CreateMissile();

        Assert.That(
            () => missile.Initialize(null, null, Vector3.zero, Vector3.zero),
            Throws.ArgumentException);
    }

    [Test]
    public void NoTargetStartsDirectFlight()
    {
        // 没有目标时越过出膛距离就直接进入直飞，不再有追踪段。
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);

        AdvancePastEjection(missile);

        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Ballistic));
    }

    [Test]
    public void TargetLossSwitchesToBallisticForGood()
    {
        // 目标失效只退化一次：之后即便重新可用也不恢复追踪。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 50f));

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        AdvancePastEjection(missile);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));

        target.SetAvailable(false);
        Advance(missile, 0.02f);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Ballistic));

        target.SetAvailable(true);
        Advance(missile, 0.02f);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Ballistic));
    }

    [Test]
    public void HomingTurnsNoFasterThanTurnRate()
    {
        // 目标贴在侧前方：单帧转向必须被 TurnRate 卡住，而不是立刻对准。
        Targetable target = CreateTarget(new Vector3(10f, IsolationHeight, 5f));

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        AdvancePastEjection(missile);
        Vector3 before = missile.Velocity;
        const float DeltaTime = 0.1f;
        Advance(missile, DeltaTime);

        float turned = Vector3.Angle(before, missile.Velocity);
        Assert.That(turned, Is.LessThanOrEqualTo(missile.TurnRate * DeltaTime + 0.001f));
        Assert.That(turned, Is.GreaterThan(0f), "目标在侧方时必须实际转向。");
    }

    [Test]
    public void SpeedConvergesToCruiseSpeedUnderAcceleration()
    {
        // 加速同样受参数限制：单帧速率变化不超过 Acceleration×dt。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 40f));

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        AdvancePastEjection(missile);
        float before = missile.Velocity.magnitude;
        const float DeltaTime = 0.05f;
        Advance(missile, DeltaTime);

        float gained = missile.Velocity.magnitude - before;
        Assert.That(gained, Is.LessThanOrEqualTo(missile.Acceleration * DeltaTime + 0.001f));
        Assert.That(gained, Is.GreaterThan(0f), "初速低于巡航速度时必须加速。");
    }

    [UnityTest]
    public IEnumerator HitReceiverReceivesExactlyOneHit()
    {
        // 命中结算只发生一次：受击一次、导弹随即销毁。
        HitCounter counter = CreateWall(3f).AddComponent<HitCounter>();

        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);

        Advance(missile, 1f);

        Assert.That(counter.HitCount, Is.EqualTo(1));
        Assert.That(missile == null, Is.True, "命中后导弹必须进入销毁流程。");
        yield return null;
    }

    [UnityTest]
    public IEnumerator OwnerHierarchyIsIgnored()
    {
        // owner 子级的碰撞体先挡在弹道上，仍必须穿透它去打后面的墙。
        GameObject owner = new GameObject("Owner");
        owner.transform.position = new Vector3(0f, IsolationHeight, 0f);
        spawned.Add(owner);

        GameObject ownerBody = new GameObject("OwnerBody");
        ownerBody.transform.SetParent(owner.transform, false);
        ownerBody.transform.position = new Vector3(0f, IsolationHeight, 0.5f);
        BoxCollider ownerCollider = ownerBody.AddComponent<BoxCollider>();
        ownerCollider.size = new Vector3(4f, 4f, 1f);

        HitCounter counter = CreateWall(3f).AddComponent<HitCounter>();
        Physics.SyncTransforms();

        Missile missile = CreateMissile();
        missile.Initialize(null, owner.transform, Vector3.zero, Vector3.forward);

        Advance(missile, 1f);

        Assert.That(counter.HitCount, Is.EqualTo(1), "命中必须落在 owner 之后的墙上。");
        yield return null;
    }

    [Test]
    public void UninitializedAdvanceThrows()
    {
        Missile missile = CreateMissile();

        InvalidOperationException inner = null;
        try
        {
            Advance(missile, 0.02f);
        }
        catch (TargetInvocationException exception)
        {
            inner = exception.InnerException as InvalidOperationException;
        }

        Assert.That(inner, Is.Not.Null, "未 Initialize 就推进必须抛 InvalidOperationException。");
    }

    [UnityTest]
    public IEnumerator LifetimeDestroysMissile()
    {
        // 没有任何目标时速度恒为出膛速度，寿命是唯一的兜底出口。
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);

        Assert.That(AdvanceUntilDestroyed(missile, missile.Lifetime + 1f), Is.True);
        Assert.That(missile == null, Is.True);
        yield return null;
    }

    [UnityTest]
    public IEnumerator MaxDistanceDestroysMissile()
    {
        // 有目标时才会加速到巡航速度，超距销毁才有机会先于寿命发生。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 2000f));

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        Assert.That(
            AdvanceUntilDestroyed(missile, missile.MaxDistance / missile.Lifetime),
            Is.True,
            "导弹必须在超距阈值处销毁。");
        Assert.That(missile == null, Is.True);
        yield return null;
    }

    private Missile CreateMissile()
    {
        GameObject go = new GameObject("Missile");
        go.transform.position = new Vector3(0f, IsolationHeight, 0f);
        spawned.Add(go);
        return go.AddComponent<Missile>();
    }

    private Targetable CreateTarget(Vector3 position)
    {
        GameObject go = new GameObject("Target");
        go.transform.position = position;
        spawned.Add(go);
        return go.AddComponent<Targetable>();
    }

    private GameObject CreateWall(float distance)
    {
        GameObject wall = new GameObject("Wall");
        wall.transform.position = new Vector3(0f, IsolationHeight, distance);
        spawned.Add(wall);

        BoxCollider collider = wall.AddComponent<BoxCollider>();
        collider.size = new Vector3(4f, 4f, 0.2f);

        // EditMode 里新建的 collider 要显式同步才会进物理查询。
        Physics.SyncTransforms();
        return wall;
    }

    // 阶段判定发生在位移写入之前，所以要两步：先飞过出膛距离，再让判定读到新位置。
    private static void AdvancePastEjection(Missile missile)
    {
        Advance(missile, missile.EjectionDistance / missile.LaunchSpeed + 0.05f);
        Advance(missile, 0.01f);
    }

    // 按固定步长推进到导弹消失，超过预算时间视为没销毁。
    private static bool AdvanceUntilDestroyed(Missile missile, float budget)
    {
        const float Step = 0.02f;
        for (float elapsed = 0f; elapsed < budget; elapsed += Step)
        {
            if (!Advance(missile, Step))
            {
                return true;
            }
        }

        return false;
    }

    // 推进一帧；已销毁返回 false。
    private static bool Advance(Missile missile, float deltaTime)
    {
        if (missile == null)
        {
            return false;
        }

        // 测试显式推进时间，避免 EditMode 等待真实帧。
        typeof(Missile).GetMethod(
            "Advance",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(missile, new object[] { deltaTime });
        return missile != null;
    }

    private class HitCounter : MonoBehaviour, IHitReceiver
    {
        public int HitCount { get; private set; }

        public void ReceiveHit(HitContext context)
        {
            HitCount++;
        }
    }
}