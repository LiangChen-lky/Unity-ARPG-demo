using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class MissileTests
{
    // 导弹一律放在高空隔离面，避免撞到 MechaSandbox 场景里的地形和道具。
    private const float IsolationHeight = 1000f;

    private readonly List<GameObject> spawned = new List<GameObject>();
    private readonly List<string> telemetryFiles = new List<string>();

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
        foreach (string path in telemetryFiles)
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        telemetryFiles.Clear();
    }

    #region Guidance

    [Test]
    public void MissileDoesNotExposeAttackForce()
    {
        Assert.That(typeof(Missile).GetProperty("Force"), Is.Null);
    }

    [Test]
    public void EjectionSteersTowardSideTargetFromFirstFrame()
    {
        Targetable target = CreateTarget(new Vector3(5f, IsolationHeight, 0f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        Advance(missile, 0.02f);

        Assert.That(missile.Velocity.x, Is.GreaterThan(0f));
    }

    [Test]
    public void MovingTargetAimsAtInterceptInsteadOfCurrentPosition()
    {
        Vector3 relativePosition = new Vector3(0f, 0f, 20f);
        Vector3 targetVelocity = Vector3.right * 5f;

        float time = Missile.CalculateInterceptTime(
            relativePosition, targetVelocity, 35f);

        Assert.That(time, Is.EqualTo(0.577350f).Within(0.00001f));
        Assert.That(relativePosition.x + targetVelocity.x * time, Is.GreaterThan(relativePosition.x));
        Assert.That(
            (relativePosition + targetVelocity * time).magnitude,
            Is.EqualTo(35f * time).Within(0.001f));
    }

    [Test]
    public void TurnRateBuildsUpWithinAccelerationLimit()
    {
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);
        typeof(Missile).GetProperty(nameof(Missile.TurnAcceleration)).SetValue(missile, 90f);

        float currentTurnRate = 0f;
        Vector3 result = Missile.CalculateGuidedVelocity(
            Vector3.forward * missile.LaunchSpeed, Vector3.right,
            missile.CruiseSpeed, missile.Acceleration, missile.TurnRate,
            missile.TurnAcceleration, missile.TurnResponseTime, 0.02f, ref currentTurnRate);

        float degrees = Vector3.Angle(Vector3.forward, result.normalized);
        Assert.That(degrees, Is.LessThan(missile.TurnRate * 0.02f));
        Assert.That(degrees, Is.LessThanOrEqualTo(missile.TurnAcceleration * 0.02f * 0.02f + 0.001f));
    }

    [Test]
    public void TrajectoryRecordingIsOptInAndBounded()
    {
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);
        Advance(missile, 0.02f);
        Assert.That(missile.TrajectorySampleCount, Is.Zero);

        missile.ShowTrajectory = true;
        for (int i = 0; i < 600; i++)
        {
            Advance(missile, 0.001f);
        }

        Assert.That(missile.TrajectorySampleCount, Is.EqualTo(512));
        Assert.That(missile.GetTrajectoryPoint(0).Position, Is.Not.EqualTo(missile.GetTrajectoryPoint(511).Position));
    }

    [Test]
    public void RearTargetUsesTheSameContinuousControlLaw()
    {
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);
        float currentTurnRate = 0f;

        Vector3 result = Missile.CalculateGuidedVelocity(
            Vector3.forward * missile.LaunchSpeed, Vector3.back,
            missile.CruiseSpeed, missile.Acceleration, missile.TurnRate,
            missile.TurnAcceleration, missile.TurnResponseTime, 0.02f, ref currentTurnRate);

        Assert.That(currentTurnRate, Is.LessThanOrEqualTo(missile.TurnAcceleration * 0.02f + 0.001f));
        Assert.That(result.magnitude, Is.EqualTo(missile.LaunchSpeed + missile.Acceleration * 0.02f).Within(0.001f));
        Assert.That(result.y, Is.GreaterThan(0f));
    }

    [Test]
    public void TrajectoryUsesRuntimeLineRenderer()
    {
        Missile missile = CreateMissile();
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);
        missile.ShowTrajectory = true;
        Advance(missile, 0.02f);

        LineRenderer line = missile.GetComponentInChildren<LineRenderer>(true);
        Assert.That(line, Is.Not.Null);
        Assert.That(line.positionCount, Is.GreaterThan(0));
        Assert.That(line.GetPosition(line.positionCount - 1), Is.EqualTo(missile.transform.position));
    }

    [Test]
    public void TelemetryIdentifiesMissileGuidanceAndHitCollider()
    {
        string path = "Temp/MissileTelemetry_" + System.Guid.NewGuid().ToString("N") + ".csv";
        telemetryFiles.Add(path);
        Targetable target = CreateHitTarget(
            new Vector3(0f, IsolationHeight, 20f), out HitCounter counter);
        Missile missile = CreateMissile();
        missile.WriteTelemetry = true;
        missile.TelemetryPath = path;
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        Assert.That(AdvanceUntilHit(missile, target, counter, Vector3.zero, 0.02f), Is.True);
        string[] lines = System.IO.File.ReadAllLines(path);
        StringAssert.Contains("missileId", lines[0]);
        StringAssert.Contains("targetX", lines[0]);
        StringAssert.Contains("aimX", lines[0]);
        StringAssert.Contains("targetVelocityX", lines[0]);
        StringAssert.Contains("distance", lines[0]);
        StringAssert.Contains("hitCollider", lines[0]);
        StringAssert.Contains("Target", lines[lines.Length - 1]);
        string[] ids = lines.Skip(1).Select(line => line.Split(',')[0]).Distinct().ToArray();
        Assert.That(ids, Has.Length.EqualTo(1));
        Assert.That(ids[0], Is.Not.Empty);
    }

    [Test]
    public void TelemetryReplacesAnOldSchemaFile()
    {
        string path = "Temp/MissileTelemetry_" + System.Guid.NewGuid().ToString("N") + ".csv";
        telemetryFiles.Add(path);
        System.IO.File.WriteAllText(path, "time,phase,x,y,z,speed,targetAngle,turnRate\n");
        Missile missile = CreateMissile();
        missile.WriteTelemetry = true;
        missile.TelemetryPath = path;
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);

        Advance(missile, 0.02f);

        string[] lines = System.IO.File.ReadAllLines(path);
        StringAssert.Contains("missileId", lines[0]);
        Assert.That(lines, Has.Length.EqualTo(2));
    }

    [Test]
    public void TelemetryIdsAreUniquePerMissileAndStableAcrossSamples()
    {
        string path = "Temp/MissileTelemetry_" + System.Guid.NewGuid().ToString("N") + ".csv";
        telemetryFiles.Add(path);
        Missile first = CreateMissile();
        Missile second = CreateMissile();
        first.WriteTelemetry = true;
        second.WriteTelemetry = true;
        first.TelemetryPath = path;
        second.TelemetryPath = path;
        first.Initialize(null, null, Vector3.zero, Vector3.forward);
        second.Initialize(null, null, Vector3.zero, Vector3.forward);

        Advance(first, 0.02f);
        Advance(second, 0.02f);
        Advance(first, 0.1f);
        Advance(second, 0.1f);

        string[] rows = System.IO.File.ReadAllLines(path).Skip(1).ToArray();
        string firstId = rows[0].Split(',')[0];
        string secondId = rows[1].Split(',')[0];
        Assert.That(firstId, Is.Not.Empty);
        Assert.That(secondId, Is.Not.Empty);
        Assert.That(firstId, Is.Not.EqualTo(secondId));
        Assert.That(rows[2].Split(',')[0], Is.EqualTo(firstId));
        Assert.That(rows[3].Split(',')[0], Is.EqualTo(secondId));
    }

    [Test]
    public void TargetVelocityDoesNotAliasFixedStepMotionToZero()
    {
        string path = "Temp/MissileTelemetry_" + System.Guid.NewGuid().ToString("N") + ".csv";
        telemetryFiles.Add(path);
        Targetable target = CreateHitTarget(
            new Vector3(0f, IsolationHeight, 20f), out HitCounter counter);
        Missile missile = CreateMissile();
        missile.WriteTelemetry = true;
        missile.TelemetryPath = path;
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        int frame = 0;
        while (counter.HitCount == 0 && missile != null)
        {
            frame++;
            target.transform.position += frame % 2 == 0 ? Vector3.right * 0.1f : Vector3.zero;
            Physics.SyncTransforms();
            Advance(missile, 0.02f);
        }

        string[] rows = System.IO.File.ReadAllLines(path);
        Assert.That(rows.Skip(1).Where(row => row.Split(',')[19] == "").Any(row =>
            float.Parse(row.Split(',')[16], System.Globalization.CultureInfo.InvariantCulture) > 0.1f),
            Is.True, "隔帧移动不能在固定遥测相位上被持续采样为零速度。");
    }

    [Test]
    public void GuidedVelocityRespectsTurnRateAndAcceleration()
    {
        // 90°/s 转 0.1 秒最多转 9°，速率同期从 10 增至 11。
        float currentTurnRate = 0f;
        Vector3 result = Missile.CalculateGuidedVelocity(
            Vector3.forward * 10f, Vector3.right, 30f, 10f, 90f, 10000f, 0.25f, 0.1f, ref currentTurnRate);

        Assert.That(
            Vector3.Angle(Vector3.forward, result.normalized),
            Is.LessThanOrEqualTo(9.001f));
        Assert.That(result.magnitude, Is.EqualTo(11f).Within(0.001f));
    }

    [Test]
    public void EjectionVelocityIncludesOwnerVelocityOnce()
    {
        // 角色速度只在初始化时叠加一次，后续推进按该初速积分且不再重复继承。
        Missile missile = CreateMissile();
        Vector3 startPosition = missile.transform.position;
        Vector3 expectedVelocity = Vector3.right * 20f + Vector3.forward * missile.LaunchSpeed;
        missile.Initialize(null, null, Vector3.right * 20f, Vector3.forward);
        const float DeltaTime = 0.25f;
        Advance(missile, DeltaTime);

        Assert.That(missile.Velocity, Is.EqualTo(expectedVelocity));
        Assert.That(
            Vector3.Distance(missile.transform.position, startPosition + expectedVelocity * DeltaTime),
            Is.LessThan(0.001f));
    }

    [TestCase(8f)]
    [TestCase(-10f)]
    [TestCase(-30f)]
    public void OwnerVerticalVelocityIsNotInherited(float verticalSpeed)
    {
        Missile missile = CreateMissile();
        Vector3 inherited = Vector3.right * 12f + Vector3.up * verticalSpeed;

        missile.Initialize(null, null, inherited, Vector3.forward);

        Assert.That(missile.Velocity.y, Is.EqualTo(0f));
        Assert.That(missile.Velocity.x, Is.EqualTo(12f));
        Assert.That(missile.Velocity.z, Is.EqualTo(missile.LaunchSpeed));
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
    public void TargetLossContinuesToLastKnownPositionWithoutReacquiring()
    {
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 50f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);
        AdvancePastEjection(missile);
        Vector3 lastKnownPosition = target.LockPoint.position;

        target.SetAvailable(false);
        target.transform.position += Vector3.right * 10f;
        Advance(missile, 0.02f);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));

        target.SetAvailable(true);
        Advance(missile, 0.02f);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));
        Assert.That(Mathf.Abs(missile.Velocity.x), Is.LessThan(0.001f));
        Assert.That(Vector3.Dot(missile.Velocity, lastKnownPosition - missile.transform.position), Is.GreaterThan(0f));
    }

    [Test]
    public void DestroyedTargetContinuesToLastKnownPosition()
    {
        // 目标销毁后继续最后有效位置，而不是读取已销毁对象。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 50f));

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);
        AdvancePastEjection(missile);
        Vector3 lastKnownPosition = target.LockPoint.position;

        UnityEngine.Object.DestroyImmediate(target.gameObject);
        Advance(missile, 0.02f);

        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));
        Assert.That(Vector3.Dot(missile.Velocity, lastKnownPosition - missile.transform.position), Is.GreaterThan(0f));
    }

    [Test]
    public void PassingLastKnownPositionSwitchesToBallistic()
    {
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 50f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);
        AdvancePastEjection(missile);
        Vector3 lastKnownPosition = missile.transform.position + missile.Velocity.normalized * 2f;
        target.transform.position = lastKnownPosition;
        Advance(missile, 0.02f);

        target.SetAvailable(false);
        for (int i = 0; i < 20 && Vector3.Dot(missile.transform.position - lastKnownPosition, missile.Velocity) < 0f; i++)
        {
            Advance(missile, 0.02f);
            if (Vector3.Dot(missile.transform.position - lastKnownPosition, missile.Velocity) >= 0f) break;
            Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));
        }

        Assert.That(Vector3.Dot(missile.transform.position - lastKnownPosition, missile.Velocity), Is.GreaterThanOrEqualTo(0f));
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Ballistic));
    }

    [Test]
    public void FirstHitDisablesTargetAndFollowingMissileContinuesToLastKnownPosition()
    {
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 20f));
        BoxCollider collider = target.gameObject.AddComponent<BoxCollider>();
        collider.size = Vector3.one * 0.2f;
        var receiver = target.gameObject.AddComponent<DisableTargetOnHit>();
        receiver.Target = target;
        receiver.Collider = collider;
        Missile first = CreateMissile();
        Missile second = CreateMissile();
        second.transform.position += Vector3.back * 2f;
        first.Initialize(target, null, Vector3.zero, Vector3.forward);
        second.Initialize(target, null, Vector3.zero, Vector3.forward);
        Physics.SyncTransforms();

        for (int i = 0; i < 200 && receiver.HitCount == 0; i++)
        {
            Advance(first, 0.02f);
            if (second != null) Advance(second, 0.02f);
        }

        Assert.That(receiver.HitCount, Is.EqualTo(1));
        Assert.That(target.IsAvailable, Is.False);
        Assert.That(second, Is.Not.Null);
        Assert.That(second.Phase, Is.EqualTo(MissileFlightPhase.Homing));
        Assert.That(Vector3.Dot(second.Velocity, receiver.LastKnownPosition - second.transform.position), Is.GreaterThan(0f));
    }

    [UnityTest]
    public IEnumerator ZeroCombinedVelocityStaysInPlaceUntilLifetimeExpires()
    {
        // 反向等速继承得到零速度时不旋转、不位移，仍由寿命正常销毁。
        Missile missile = CreateMissile();
        missile.Initialize(
            null, null, Vector3.back * missile.LaunchSpeed, Vector3.forward);
        Vector3 startPosition = missile.transform.position;

        Assert.That(missile.Velocity, Is.EqualTo(Vector3.zero));
        Assert.DoesNotThrow(() => Advance(missile, 0.02f));
        Assert.That(missile.transform.position, Is.EqualTo(startPosition));
        Assert.That(AdvanceUntilDestroyed(missile, missile.Lifetime + 1f), Is.True);
        Assert.That(missile == null, Is.True);
        yield return null;
    }

    [Test]
    public void ZeroCombinedVelocityWithTargetAcceleratesTowardTarget()
    {
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 20f));
        Missile missile = CreateMissile();
        missile.Initialize(
            target, null, Vector3.back * missile.LaunchSpeed, Vector3.forward);

        Advance(missile, 0.02f);

        Assert.That(missile.Velocity.z, Is.GreaterThan(0f));
        Assert.That(missile.Velocity.magnitude, Is.GreaterThan(0f));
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

    [Test]
    public void EjectionTowardLowerTargetStillClimbs()
    {
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight - 2f, 20f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        Advance(missile, 0.02f);

        Assert.That(missile.Velocity.y, Is.GreaterThan(0f));
    }

    [TestCase("Front", 0.02f)]
    [TestCase("Rear", 0.02f)]
    [TestCase("Moving", 0.02f)]
    [TestCase("Front", 0.05f)]
    [TestCase("Rear", 0.05f)]
    [TestCase("Moving", 0.05f)]
    public void GuidedMissileHitsRealTargetCollider(string scenario, float deltaTime)
    {
        Vector3 position = new Vector3(
            0f, IsolationHeight, scenario == "Rear" ? -20f : 20f);
        Targetable target = CreateHitTarget(position, out HitCounter counter);
        Vector3 targetMotion = scenario == "Moving" ? Vector3.right * 5f : Vector3.zero;
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        bool hit = AdvanceUntilHit(missile, target, counter, targetMotion, deltaTime);

        Assert.That(hit, Is.True, scenario + " 目标必须在寿命内发生真实碰撞命中。");
        Assert.That(counter.HitCount, Is.EqualTo(1));
    }

    [Test]
    public void SideTargetMissesWithoutOrbiting()
    {
        // 侧向掠过属于有限转弯半径下的正常脱靶：不许绕圈，超时后必须转直飞。
        Targetable target = CreateHitTarget(
            new Vector3(5f, IsolationHeight, 0f), out HitCounter counter);
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        float orbit = AccumulatedHorizontalOrbit(
            missile, target.LockPoint.position, 0.02f, 200);

        Assert.That(orbit, Is.LessThan(360f), "三维制导段不得绕目标飞满一圈。");
        Assert.That(counter.HitCount, Is.LessThanOrEqualTo(1));
        Assert.That(missile == null || missile.Phase == MissileFlightPhase.Ballistic, Is.True,
            "脱靶后必须结束制导。");
    }

    [Test]
    public void ObstacleStopsGuidedMissileWithoutHittingTarget()
    {
        Targetable target = CreateHitTarget(
            new Vector3(0f, IsolationHeight, 20f), out HitCounter counter);
        GameObject obstacle = CreateWall(10f);
        obstacle.name = "GuidanceObstacle";
        BoxCollider collider = obstacle.GetComponent<BoxCollider>();
        collider.size = new Vector3(12f, 12f, 0.2f);
        Physics.SyncTransforms();
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        Assert.That(AdvanceUntilDestroyed(missile, missile.Lifetime + 0.1f), Is.True);
        Assert.That(counter.HitCount, Is.Zero);
    }

    [Test]
    public void RearArcLimitsSpeedAndNeverLoopsVertically()
    {
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 17f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.back);

        float maxSpeed = 0f;
        float maxY = missile.transform.position.y;
        bool arcSeen = false;
        for (int i = 0; i < 40; i++)
        {
            Advance(missile, 0.02f);
            if (missile == null) break;
            if (missile.Phase != MissileFlightPhase.RearArc) continue;
            arcSeen = true;
            maxSpeed = Mathf.Max(maxSpeed, missile.Velocity.magnitude);
            maxY = Mathf.Max(maxY, missile.transform.position.y);
            Assert.That(Mathf.Abs(missile.Velocity.y), Is.LessThan(0.5f),
                "恢复弧只允许水平偏航，不允许翻越天顶。");
        }

        Assert.That(arcSeen, Is.True, "背向发射必须进入恢复弧段。");
        Assert.That(maxSpeed, Is.LessThanOrEqualTo(missile.RearArcSpeed + 0.001f));
        Assert.That(maxY - IsolationHeight, Is.LessThan(1f), "恢复弧不得产生垂直环爬升。");
    }

    [Test]
    public void RearLowTargetAboveGroundHitsTargetInsteadOfGround()
    {
        Targetable target = CreateHitTarget(
            new Vector3(0f, IsolationHeight + 1.07f, 17f), out HitCounter counter);
        GameObject ground = new GameObject("Ground");
        ground.transform.position = new Vector3(0f, IsolationHeight - 1.1f, 8f);
        ground.AddComponent<BoxCollider>().size = new Vector3(80f, 0.2f, 80f);
        spawned.Add(ground);
        Physics.SyncTransforms();
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.back);

        bool hit = AdvanceUntilHit(missile, target, counter, Vector3.zero, 0.02f);

        Assert.That(hit, Is.True, "背向低目标必须命中目标，不能先撞地面。");
        Assert.That(counter.HitCount, Is.EqualTo(1));
    }

    [Test]
    public void RearArcLatchesAndNeverReenters()
    {
        // 恢复弧是单向段：离开后不得因偏航误差重新变大而回流。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 17f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.back);

        bool entered = false;
        bool leftArc = false;
        for (int i = 0; i < 400; i++)
        {
            Advance(missile, 0.02f);
            if (missile == null) break;
            if (missile.Phase == MissileFlightPhase.RearArc)
            {
                Assert.That(leftArc, Is.False, "离开恢复弧后不得再次进入。");
                entered = true;
            }
            else if (entered)
            {
                leftArc = true;
            }
        }

        Assert.That(entered, Is.True, "背向发射必须进入恢复弧。");
        Assert.That(leftArc, Is.True, "恢复弧必须单向结束。");
    }

    [Test]
    public void RearArcTimeoutSwitchesToBallistic()
    {
        // 收敛失败时不允许无限绕飞：超时直接放弃制导。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 17f));
        Missile missile = CreateMissile();
        typeof(Missile).GetProperty(nameof(Missile.RearArcMaxTime)).SetValue(missile, 0.2f);
        missile.Initialize(target, null, Vector3.zero, Vector3.back);
        AdvancePastEjection(missile);

        for (int i = 0; i < 40 && missile != null && missile.Phase == MissileFlightPhase.RearArc; i++)
        {
            Advance(missile, 0.02f);
        }

        Assert.That(missile, Is.Not.Null);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Ballistic),
            "恢复弧超时必须转直飞，不能继续绕圈。");
    }

    [Test]
    public void TraceLimitAbandonsGuidance()
    {
        // 目标跑到追踪域之外就该放弃，而不是继续掉头追。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 20f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);
        AdvanceToHoming(missile);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));

        target.transform.position = missile.transform.position - missile.Velocity.normalized * 30f;
        Physics.SyncTransforms();
        Advance(missile, 0.02f);

        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Ballistic),
            "超出追踪限界必须结束制导。");
    }

    [Test]
    public void FrozenTargetDoesNotTriggerTraceLimit()
    {
        // 冻结位置制导不读实时目标，不能被追踪限界打断。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 30f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);
        AdvanceToHoming(missile);
        target.SetAvailable(false);
        Advance(missile, 0.02f);
        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing));

        target.transform.position = missile.transform.position - missile.Velocity.normalized * 40f;
        Physics.SyncTransforms();
        Advance(missile, 0.02f);

        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing),
            "冻结位置继续制导时不受追踪限界约束。");
    }

    [Test]
    public void RealTelemetryOrbitStateStopsOrbiting()
    {
        // 实机遥测里的稳定绕圈状态：固定高度、12m/s 切向、360°/s，必须被打断。
        Targetable target = CreateTarget(new Vector3(3.130f, IsolationHeight + 1.154f, 0f));
        Missile missile = CreateMissile();
        missile.transform.position = new Vector3(3.024f, IsolationHeight + 4.345f, 1.919f);
        Vector3 radial = missile.transform.position - target.LockPoint.position;
        radial.y = 0f;
        Vector3 tangent = Vector3.Cross(Vector3.up, radial).normalized;
        missile.Initialize(target, null, Vector3.zero, tangent);

        SetHomingState(missile, tangent * 12f, 360f);
        float orbit = AccumulatedHorizontalOrbit(missile, target.LockPoint.position, 0.02f, 120);

        Assert.That(missile == null || missile.Phase == MissileFlightPhase.Ballistic, Is.True,
            "实机绕圈状态必须收敛到命中或放弃制导。");
        Assert.That(orbit, Is.LessThan(360f), "不得绕目标飞满一圈。");
    }

    [TestCase(-8f)]
    [TestCase(-4f)]
    [TestCase(-2f)]
    [TestCase(0f)]
    [TestCase(2f)]
    [TestCase(4f)]
    [TestCase(8f)]
    public void AltitudeGapStopsOrbiting(float gap)
    {
        // 高度差矩阵：任何垂直偏移都不允许演变成同高度绕圈。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight + gap, 17f));
        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.back);

        float orbit = AccumulatedHorizontalOrbit(missile, target.LockPoint.position, 0.02f, 400);

        Assert.That(orbit, Is.LessThan(360f), "高度差 " + gap + " 时不得绕目标飞满一圈。");
    }

    [Test]
    public void RigidbodyTargetVelocityPreventsZeroDeltaAliasing()
    {
        // 非运动学刚体目标即使渲染帧位置未变，导弹也直接读取其真实线速度计算提前量。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 20f));
        Rigidbody body = target.gameObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.linearVelocity = Vector3.right * 6f;

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);
        AdvanceToHoming(missile);

        Assert.That(missile.Velocity.x, Is.GreaterThan(0.1f),
            "目标刚体向右运动时，导弹应基于刚体速度产生向右提前量。");
    }

    [Test]
    public void HighAltitudeRearArcHitsMovingGroundTargetWithoutOrbiting()
    {
        // 复现高空背身发射打地面横移目标场景：应快速掉头并转入三维俯冲命中，不得画圆超时。
        Targetable target = CreateHitTarget(new Vector3(0f, IsolationHeight, 15f), out HitCounter counter);
        Rigidbody body = target.gameObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        Vector3 targetVelocity = Vector3.right * 5f;
        body.linearVelocity = targetVelocity;

        Missile missile = CreateMissile();
        missile.transform.position = new Vector3(0f, IsolationHeight + 20f, 0f);
        missile.Initialize(target, null, Vector3.zero, Vector3.back);

        bool enteredRearArc = false;
        bool enteredHoming = false;
        for (int i = 0; i < 200 && counter.HitCount == 0 && missile != null; i++)
        {
            target.transform.position += targetVelocity * 0.02f;
            Physics.SyncTransforms();
            Advance(missile, 0.02f);
            if (missile != null)
            {
                if (missile.Phase == MissileFlightPhase.RearArc) enteredRearArc = true;
                if (missile.Phase == MissileFlightPhase.Homing) enteredHoming = true;
            }
        }

        Assert.That(enteredRearArc, Is.True, "背身发射应先进入恢复弧。");
        Assert.That(enteredHoming, Is.True, "高空恢复弧应顺利交接三维制导而不是画圆超时。");
        Assert.That(counter.HitCount, Is.EqualTo(1), "应俯冲命中地面横移目标。");
    }

    [Test]
    public void FastLateralTargetDoesNotTriggerTraceLimitFromLeadPoint()
    {
        // 真实目标在 40° 内、但高速横移使提前预测点偏角超过 80° 时，不应误判脱锁。
        Targetable target = CreateTarget(new Vector3(0f, IsolationHeight, 10f));
        Rigidbody body = target.gameObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.linearVelocity = Vector3.right * 30f;

        Missile missile = CreateMissile();
        Vector3 initialDirection = Quaternion.Euler(0f, -40f, 0f) * Vector3.forward;
        missile.Initialize(target, null, Vector3.zero, initialDirection);
        SetHomingState(missile, initialDirection * 20f, 0f);

        Advance(missile, 0.02f);

        Assert.That(missile.Phase, Is.EqualTo(MissileFlightPhase.Homing),
            "追踪限界应按真实目标视线判定，不应被大提前量误触发。");
    }

    #endregion

    #region Impact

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

    [Test]
    public void ImpactEffectSpawnsOnceAtHitPoseAndCleansUpInEditor()
    {
        // 命中特效只生成一次并贴合命中点法线，EditMode 下用简单 stub 验证清理。
        GameObject wall = CreateWall(3f);
        GameObject effectPrefab = new GameObject("ImpactEffectPrefab");
        effectPrefab.AddComponent<ImpactMarker>();
        spawned.Add(effectPrefab);
        ImpactMarker.SpawnCount = 0;

        Missile missile = CreateMissile();
        typeof(Missile).GetProperty(nameof(Missile.ImpactEffect)).SetValue(missile, effectPrefab);
        missile.Initialize(null, null, Vector3.zero, Vector3.forward);
        Advance(missile, 1f);

        // Editor 中命中特效记录一次生成姿态，随后同步销毁，不残留到 TearDown。
        Vector3 expectedPoint = wall.transform.position + Vector3.back * 0.1f;
        Assert.That(ImpactMarker.SpawnCount, Is.EqualTo(1));
        Assert.That(Vector3.Distance(ImpactMarker.SpawnPosition, expectedPoint), Is.LessThan(0.001f));
        Assert.That(
            Quaternion.Angle(ImpactMarker.SpawnRotation, Quaternion.LookRotation(Vector3.back)),
            Is.LessThan(0.001f));
        ImpactMarker[] markers = UnityEngine.Object.FindObjectsByType<ImpactMarker>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.That(markers.Count(marker => marker.gameObject != effectPrefab), Is.Zero);
        Assert.That(missile == null, Is.True);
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

    #endregion

    #region Lifetime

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

    [Test]
    public void SameFactionMissilePassesThroughFriendlyUnit()
    {
        // 创建同阵营发射者与目标。
        GameObject owner = new GameObject("Owner");
        owner.transform.position = new Vector3(0f, IsolationHeight, -1f);
        owner.AddComponent<Targetable>();
        spawned.Add(owner);

        CreateHitTarget(new Vector3(0f, IsolationHeight, 2f), out HitCounter friendHits);

        Missile missile = CreateMissile();
        missile.Initialize(null, owner.transform, Vector3.zero, Vector3.forward);

        // 推进导弹穿过同阵营目标。
        for (float elapsed = 0f; elapsed < 0.3f && missile != null; elapsed += 0.01f)
        {
            Advance(missile, 0.01f);
        }

        Assert.That(friendHits.HitCount, Is.EqualTo(0), "同阵营不该被结算伤害。");
        Assert.That(missile == null, Is.False, "友军也不该把导弹拦下来。");
    }

    [Test]
    public void FrontalLaunchHitsRunningLateralTarget()
    {
        // 正面 16m 发射追踪 5m/s 横移目标，应稳定命中。
        Targetable target = CreateHitTarget(new Vector3(0f, IsolationHeight, 16f), out HitCounter hits);
        Rigidbody targetBody = target.gameObject.AddComponent<Rigidbody>();
        targetBody.isKinematic = false;
        targetBody.useGravity = false;
        targetBody.linearVelocity = new Vector3(5f, 0f, 0f);

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        for (float elapsed = 0f; elapsed < 2.5f && missile != null; elapsed += 0.016f)
        {
            target.transform.position += targetBody.linearVelocity * 0.016f;
            Physics.SyncTransforms();
            Advance(missile, 0.016f);
        }

        Assert.That(hits.HitCount, Is.EqualTo(1), "正面发射应对 5m/s 横移目标稳定命中。");
    }

    [Test]
    public void SprintLateralTargetEvadesGuidedMissile()
    {
        // 16m 距离 13m/s Sprint 横移目标应能甩掉正面发射导弹。
        Targetable target = CreateHitTarget(new Vector3(0f, IsolationHeight, 16f), out HitCounter hits);
        Rigidbody targetBody = target.gameObject.AddComponent<Rigidbody>();
        targetBody.isKinematic = false;
        targetBody.useGravity = false;
        targetBody.linearVelocity = new Vector3(13f, 0f, 0f);

        Missile missile = CreateMissile();
        missile.Initialize(target, null, Vector3.zero, Vector3.forward);

        for (float elapsed = 0f; elapsed < 2.5f && missile != null; elapsed += 0.016f)
        {
            target.transform.position += targetBody.linearVelocity * 0.016f;
            Physics.SyncTransforms();
            Advance(missile, 0.016f);
        }

        Assert.That(hits.HitCount, Is.EqualTo(0), "13m/s Sprint 横移应在典型交战距离甩掉导弹。");
    }

    #endregion

    #region Helpers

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

    private Targetable CreateHitTarget(Vector3 position, out HitCounter counter)
    {
        Targetable target = CreateTarget(position);
        BoxCollider collider = target.gameObject.AddComponent<BoxCollider>();
        collider.size = Vector3.one * 0.2f;
        counter = target.gameObject.AddComponent<HitCounter>();
        Physics.SyncTransforms();
        return target;
    }

    private static bool AdvanceUntilHit(
        Missile missile,
        Targetable target,
        HitCounter counter,
        Vector3 targetMotion,
        float deltaTime)
    {
        for (float elapsed = 0f; elapsed < missile.Lifetime; elapsed += deltaTime)
        {
            target.transform.position += targetMotion * deltaTime;
            Physics.SyncTransforms();
            Advance(missile, deltaTime);
            if (counter.HitCount > 0) return true;
            if (missile == null) return false;
        }

        return false;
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
        Advance(missile, missile.EjectionBlendDuration + 0.01f);
        Advance(missile, 0.01f);
    }

    // 跳过恢复弧，用于只需要三维制导段行为的用例。
    private static void AdvanceToHoming(Missile missile)
    {
        AdvancePastEjection(missile);
        for (int i = 0; i < 400 && missile != null && missile.Phase == MissileFlightPhase.RearArc; i++)
        {
            Advance(missile, 0.02f);
        }
    }

    // 直接构造追踪段状态，绕开出膛与恢复弧。
    private static void SetHomingState(Missile missile, Vector3 velocity, float turnRate)
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Missile).GetProperty(nameof(Missile.Phase)).SetValue(missile, MissileFlightPhase.Homing);
        typeof(Missile).GetProperty(nameof(Missile.Velocity)).SetValue(missile, velocity);
        typeof(Missile).GetField("currentTurnRate", Flags).SetValue(missile, turnRate);
    }

    // 只统计三维制导段的环绕角度：恢复弧本身就是要看见的弧线，不算绕圈。
    private static float AccumulatedHorizontalOrbit(
        Missile missile, Vector3 targetPosition, float deltaTime, int steps)
    {
        float total = 0f;
        float previous = float.NaN;
        for (int i = 0; i < steps; i++)
        {
            Advance(missile, deltaTime);
            if (missile == null || missile.Phase == MissileFlightPhase.Ballistic) break;
            if (missile.Phase != MissileFlightPhase.Homing)
            {
                previous = float.NaN;
                continue;
            }

            Vector3 offset = missile.transform.position - targetPosition;
            float angle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
            if (!float.IsNaN(previous))
            {
                total += Mathf.Abs(Mathf.DeltaAngle(previous, angle));
            }

            previous = angle;
        }

        return total;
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

    #endregion

    #region Test Doubles

    [ExecuteAlways]
    private class ImpactMarker : MonoBehaviour
    {
        public static int SpawnCount;
        public static Vector3 SpawnPosition;
        public static Quaternion SpawnRotation;

        private void Awake()
        {
            // 在实例被同步销毁前记录这次生成的位置与朝向。
            SpawnCount++;
            SpawnPosition = transform.position;
            SpawnRotation = transform.rotation;
        }
    }

    private class DisableTargetOnHit : MonoBehaviour, IHitReceiver
    {
        public Targetable Target;
        public Collider Collider;
        public int HitCount { get; private set; }
        public Vector3 LastKnownPosition => Target.LockPoint.position;

        public void ReceiveHit(HitContext context)
        {
            HitCount++;
            Target.SetAvailable(false);
            Collider.enabled = false;
            Physics.SyncTransforms();
        }
    }

    private class HitCounter : MonoBehaviour, IHitReceiver
    {
        public int HitCount { get; private set; }

        public void ReceiveHit(HitContext context)
        {
            HitCount++;
        }
    }

    #endregion
}