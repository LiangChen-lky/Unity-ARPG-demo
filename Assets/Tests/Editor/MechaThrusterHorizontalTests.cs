using NUnit.Framework;
using UnityEngine;

public class MechaThrusterHorizontalTests
{
    private GameObject go;
    private Rigidbody body;
    private CapsuleCollider capsule;
    private MechaGroundingData groundingData;
    private MechaVerticalData verticalData;
    private MechaThruster thruster;

    [SetUp]
    public void SetUp()
    {
        go = new GameObject("MechaThrusterHorizontalTests");
        body = go.AddComponent<Rigidbody>();
        capsule = go.AddComponent<CapsuleCollider>();
        capsule.height = 1.21f;
        capsule.center = new Vector3(0f, 1.009f, 0f);
        capsule.radius = 0.2f;

        groundingData = new MechaGroundingData();
        verticalData = new MechaVerticalData();
        thruster = new MechaThruster(body, new MechaGrounding(capsule, body, groundingData), verticalData);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(go);
    }

    [Test]
    public void SubmittedCandidateWritesXZAndPreservesY()
    {
        body.linearVelocity = new Vector3(9f, 4f, 8f);
        thruster.SetHorizontalVelocity(new Vector3(2f, 99f, 3f));
        thruster.PhysicsUpdate(MechaVerticalPolicy.GroundFloat, VerticalIntent.None);

        Assert.That(body.linearVelocity.x, Is.EqualTo(2f).Within(0.001f));
        Assert.That(body.linearVelocity.z, Is.EqualTo(3f).Within(0.001f));
        Assert.That(body.linearVelocity.y, Is.EqualTo(4f).Within(0.001f));
    }

    [Test]
    public void WithoutCandidateLeavesHorizontalUntouched()
    {
        body.linearVelocity = new Vector3(1f, 2f, 3f);
        thruster.PhysicsUpdate(MechaVerticalPolicy.GroundFloat, VerticalIntent.None);
        Assert.That(body.linearVelocity, Is.EqualTo(new Vector3(1f, 2f, 3f)));
    }

    [Test]
    public void ClearHorizontalVelocityZerosXZOnTheNextPhysicsStep()
    {
        body.linearVelocity = new Vector3(1.5f, 3f, -0.8f);
        thruster.ClearHorizontalVelocity();
        thruster.PhysicsUpdate(MechaVerticalPolicy.GroundFloat, VerticalIntent.None);

        Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
        Assert.That(body.linearVelocity.z, Is.EqualTo(0f).Within(0.001f));
        Assert.That(body.linearVelocity.y, Is.EqualTo(3f).Within(0.001f));
    }

    [Test]
    public void LastSubmissionWithinAStepWins()
    {
        body.linearVelocity = new Vector3(0f, 2f, 0f);
        thruster.ClearHorizontalVelocity();
        thruster.SetHorizontalVelocity(new Vector3(0f, 0f, 5f));
        thruster.PhysicsUpdate(MechaVerticalPolicy.GroundFloat, VerticalIntent.None);

        Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
        Assert.That(body.linearVelocity.z, Is.EqualTo(5f).Within(0.001f));
        Assert.That(body.linearVelocity.y, Is.EqualTo(2f).Within(0.001f));
    }
}
