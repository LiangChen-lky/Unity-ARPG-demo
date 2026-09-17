using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 钉住 Thruster 水平写入：连续候选写入 xz 并保留 y；无候选不改 xz。
/// </summary>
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
        // 无地面层时 Probe 打空，跳过浮空力，便于只测水平写入。
        thruster = new MechaThruster(body, new MechaGrounding(capsule, body, groundingData), verticalData);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(go);
    }

    [Test]
    public void ContinuousCandidateWritesXZAndPreservesY()
    {
        body.linearVelocity = new Vector3(9f, 4f, 8f);
        thruster.SetContinuousHorizontalVelocity(new Vector3(2f, 99f, 3f));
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
    public void ClearHorizontalVelocityZerosXZAndPreservesY()
    {
        body.linearVelocity = new Vector3(1.5f, 3f, -0.8f);
        thruster.ClearHorizontalVelocity();

        Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
        Assert.That(body.linearVelocity.z, Is.EqualTo(0f).Within(0.001f));
        Assert.That(body.linearVelocity.y, Is.EqualTo(3f).Within(0.001f));
    }

    [Test]
    public void BoundCurveOverridesContinuousCandidate()
    {
        var owner = ScriptableObject.CreateInstance<ComboConfig>();
        try
        {
            var so = new UnityEditor.SerializedObject(owner);
            var motion = so.FindProperty("motionData");
            motion.FindPropertyRelative("speedCurve").animationCurveValue =
                AnimationCurve.Constant(0f, 1f, 5f);
            motion.FindPropertyRelative("rotationCurve").animationCurveValue =
                AnimationCurve.Constant(0f, 1f, 0f);
            motion.FindPropertyRelative("bakedDuration").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();

            var curve = new MechaMotionCurve();
            curve.Begin(owner.MotionData, Vector3.forward);
            curve.SetNormalizedTime(1f);
            thruster.BindCurve(curve);
            thruster.SetContinuousHorizontalVelocity(new Vector3(9f, 0f, 9f));
            body.linearVelocity = new Vector3(0f, 2f, 0f);
            thruster.PhysicsUpdate(MechaVerticalPolicy.GroundFloat, VerticalIntent.None);

            Assert.That(body.linearVelocity.z, Is.EqualTo(5f).Within(0.001f));
            Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(2f).Within(0.001f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }
}
