using NUnit.Framework;
using UnityEngine;

public class MechaThrusterVerticalTests
{
    private GameObject go;
    private GameObject ground;
    private Rigidbody body;
    private CapsuleCollider capsule;
    private MechaThruster thruster;
    private MechaVerticalData verticalData;

    [SetUp]
    public void SetUp()
    {
        go = new GameObject("MechaThrusterVerticalTests");
        body = go.AddComponent<Rigidbody>();
        capsule = go.AddComponent<CapsuleCollider>();
        capsule.height = 1.21f;
        capsule.center = new Vector3(0f, 1.009f, 0f);
        capsule.radius = 0.2f;

        verticalData = new MechaVerticalData();
        thruster = new MechaThruster(
            body,
            new MechaGrounding(capsule, body, new MechaGroundingData()),
            verticalData);
        Time.fixedDeltaTime = 0.02f;
    }

    [TearDown]
    public void TearDown()
    {
        if (ground != null)
        {
            UnityEngine.Object.DestroyImmediate(ground);
        }

        UnityEngine.Object.DestroyImmediate(go);
    }

    [Test]
    public void FlightControlAscendMovesVyTowardAscendSpeed()
    {
        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.FlightControl, VerticalIntent.Ascend);

        Assert.That(body.linearVelocity.y, Is.GreaterThan(0f));
        Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(verticalData.AscendSpeed + 0.001f));
    }

    [Test]
    public void FlightControlAscendFollowsAccelerationWithoutGravity()
    {
        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.FlightControl, VerticalIntent.Ascend);

        // 单步结果必须正好是加速度增量；Ascend 分支若错误地叠加重力，这里会差出 Gravity * dt。
        Assert.That(
            body.linearVelocity.y,
            Is.EqualTo(verticalData.VerticalAcceleration * Time.fixedDeltaTime).Within(0.001f));
    }

    [Test]
    public void BallisticClampsFallSpeedToGlideLimit()
    {
        body.linearVelocity = new Vector3(0f, -100f, 0f);
        thruster.PhysicsUpdate(MechaVerticalPolicy.Ballistic, VerticalIntent.None);

        Assert.That(body.linearVelocity.y, Is.EqualTo(-verticalData.GlideSpeed).Within(0.001f));
    }

    [Test]
    public void DashGateAscendMovesVyTowardAscendSpeed()
    {
        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.Ascend);

        Assert.That(body.linearVelocity.y, Is.GreaterThan(0f));
        Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(verticalData.AscendSpeed + 0.001f));
    }

    [Test]
    public void DashGateAppliesGravityWhenAirborne()
    {
        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.None);

        Assert.That(
            body.linearVelocity.y,
            Is.EqualTo(verticalData.Gravity * Time.fixedDeltaTime).Within(0.001f));
    }

    [Test]
    public void DashGateClampsFallSpeedToGlideLimitWhenAirborne()
    {
        body.linearVelocity = new Vector3(0f, -100f, 0f);
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.None);

        Assert.That(body.linearVelocity.y, Is.EqualTo(-verticalData.GlideSpeed).Within(0.001f));
    }

    [Test]
    public void DashGateHoldsAltitudeWhenGrounded()
    {
        CreateGroundAndRebuildThruster();
        body.linearVelocity = new Vector3(0f, -5f, 0f);
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.None);

        Assert.That(body.linearVelocity.y, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void DashGatePullsDownToFloatHeightWhenGroundedAboveTarget()
    {
        CreateGroundAndRebuildThruster();
        // 落在探针射程内（1.009 + 0.25 = 1.259 < 1.3）但高于贴地平衡点 0.25 m。
        go.transform.position = new Vector3(0f, 0.25f, 0f);
        Physics.SyncTransforms();

        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.None);

        float expectedVy = new MechaGroundingData().GroundReachForce * -0.25f;
        Assert.That(thruster.IsGrounded, Is.True);
        Assert.That(body.linearVelocity.y, Is.EqualTo(expectedVy).Within(0.01f));
    }

    [Test]
    public void SetVerticalVelocityWritesYOnly()
    {
        body.linearVelocity = new Vector3(1f, 0f, 2f);
        thruster.SetVerticalVelocity(5f);

        Assert.That(body.linearVelocity.x, Is.EqualTo(1f).Within(0.001f));
        Assert.That(body.linearVelocity.z, Is.EqualTo(2f).Within(0.001f));
        Assert.That(body.linearVelocity.y, Is.EqualTo(5f).Within(0.001f));
    }

    // 铺一块地面（与 MechaGroundingData 默认 GroundLayer 同层）再重建 Thruster，使其探针能命中。
    private void CreateGroundAndRebuildThruster()
    {
        ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.layer = 6;
        ground.transform.position = Vector3.zero;
        Physics.SyncTransforms();

        thruster = new MechaThruster(
            body,
            new MechaGrounding(capsule, body, new MechaGroundingData()),
            verticalData);
    }
}
