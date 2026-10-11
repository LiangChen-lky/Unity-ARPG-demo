using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 钉住 Thruster 垂直政策：FlightControl 升力、Ballistic 缓降钳、DashGate 高度门。
/// </summary>
public class MechaThrusterVerticalTests
{
    private GameObject go;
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
        UnityEngine.Object.DestroyImmediate(go);
    }

    [Test]
    public void FlightControlAscendMovesVyTowardAscendSpeed()
    {
        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.FlightControl, VerticalIntent.Ascend);

        // 一步：朝 AscendSpeed 的 MoveTowards，结果应明显大于 0（不叠重力）。
        Assert.That(body.linearVelocity.y, Is.GreaterThan(0f));
        Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(verticalData.AscendSpeed + 0.001f));
    }

    // 飞行升力与 Fall 重力解耦：|Gravity| 再大，Ascend 仍能把 vy 往上推。
    [Test]
    public void FlightControlAscendIgnoresLargeGravity()
    {
        typeof(MechaVerticalData).GetProperty(nameof(MechaVerticalData.Gravity))
            .SetValue(verticalData, -80f);

        body.linearVelocity = Vector3.zero;
        float before = body.linearVelocity.y;
        thruster.PhysicsUpdate(MechaVerticalPolicy.FlightControl, VerticalIntent.Ascend);

        Assert.That(body.linearVelocity.y, Is.GreaterThan(before));
        Assert.That(body.linearVelocity.y, Is.GreaterThan(0f));
    }

    [Test]
    public void BallisticClampsFallSpeedToGlideLimit()
    {
        body.linearVelocity = new Vector3(0f, -100f, 0f);
        thruster.PhysicsUpdate(MechaVerticalPolicy.Ballistic, VerticalIntent.None);

        Assert.That(body.linearVelocity.y, Is.EqualTo(-verticalData.GlideSpeed).Within(0.001f));
    }

    // DashGate + Ascend：复用 VerticalData 的升力斜坡，vy 应上升。
    [Test]
    public void DashGateAscendMovesVyTowardAscendSpeed()
    {
        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.Ascend);

        Assert.That(body.linearVelocity.y, Is.GreaterThan(0f));
        Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(verticalData.AscendSpeed + 0.001f));
    }

    // DashGate + None：高度保持，不积分 Gravity，vy 锁 0。
    [Test]
    public void DashGateNoneHoldsAltitudeWithoutGravity()
    {
        typeof(MechaVerticalData).GetProperty(nameof(MechaVerticalData.Gravity))
            .SetValue(verticalData, -80f);

        body.linearVelocity = Vector3.zero;
        thruster.PhysicsUpdate(MechaVerticalPolicy.DashGate, VerticalIntent.None);

        Assert.That(body.linearVelocity.y, Is.EqualTo(0f).Within(0.001f));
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
}
