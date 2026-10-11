using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// MechaMotionCurve 只采样不写刚体：钉住与 MotionDriver 同构的时间/方向/旋转增量语义。
/// </summary>
public class MechaMotionCurveTests
{
    private ComboConfig motionOwner;
    private MechaMotionCurve curve;

    [SetUp]
    public void SetUp()
    {
        motionOwner = ScriptableObject.CreateInstance<ComboConfig>();
        curve = new MechaMotionCurve();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(motionOwner);
    }

    [Test]
    public void TrySampleFailsBeforeNormalizedTime()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Constant(0f, 1f, 5f), 1f);
        curve.Begin(data, Vector3.forward);

        Assert.That(curve.TrySample(Quaternion.identity, out _), Is.False);
    }

    // IsActive 是「曲线驱动期间不让阻尼写朝向」的开关，是旋转权交接的依据，必须钉住。
    [Test]
    public void IsActiveIsTrueOnlyBetweenBeginAndStop()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Constant(0f, 1f, 1f), 1f);

        Assert.That(curve.IsActive, Is.False);
        curve.Begin(data, Vector3.forward);
        Assert.That(curve.IsActive, Is.True);
        curve.Stop();
        Assert.That(curve.IsActive, Is.False);
    }

    [Test]
    public void LockedModeMapsNormalizedTimeToSpeedAlongDirection()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Linear(0f, 1f, 2f, 5f), 2f);
        curve.Begin(data, Vector3.right * 3f);
        curve.SetNormalizedTime(0.5f);

        Assert.That(curve.TrySample(Quaternion.identity, out MechaHorizontalSample sample), Is.True);
        Assert.That(sample.VelocityXZ.x, Is.EqualTo(3f).Within(0.001f));
        Assert.That(sample.VelocityXZ.y, Is.EqualTo(0f).Within(0.001f));
        Assert.That(sample.VelocityXZ.z, Is.EqualTo(0f).Within(0.001f));
        Assert.That(sample.DeltaYaw, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void LockedModeSupportsSignedBackwardSpeed()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Constant(0f, 1f, -2f), 1f);
        curve.Begin(data, Vector3.forward);
        curve.SetNormalizedTime(0.5f);

        Assert.That(curve.TrySample(Quaternion.identity, out MechaHorizontalSample sample), Is.True);
        Assert.That(sample.VelocityXZ.z, Is.EqualTo(-2f).Within(0.001f));
    }

    [Test]
    public void StopMakesTrySampleFail()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Constant(0f, 1f, 5f), 1f);
        curve.Begin(data, Vector3.forward);
        curve.SetNormalizedTime(0.5f);
        curve.Stop();

        Assert.That(curve.TrySample(Quaternion.identity, out _), Is.False);
    }

    [Test]
    public void BeginWithNonPositiveDurationThrows()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Constant(0f, 1f, 1f), 0f);
        Assert.Throws<InvalidOperationException>(() => curve.Begin(data, Vector3.forward));
    }

    [Test]
    public void BeginWithZeroDirectionThrows()
    {
        AnimationMotionData data = ConfigureMotionData(AnimationCurve.Constant(0f, 1f, 1f), 1f);
        Assert.Throws<InvalidOperationException>(() => curve.Begin(data, Vector3.zero));
    }

    [Test]
    public void CurveModeReturnsDeltaYawAndVelocityAlongRotatedForward()
    {
        AnimationMotionData data = ConfigureMotionData(
            AnimationCurve.Constant(0f, 1f, 1f),
            1f,
            AnimationCurve.Linear(0f, 0f, 1f, 90f));
        curve.Begin(data);
        curve.SetNormalizedTime(1f);

        Assert.That(curve.TrySample(Quaternion.identity, out MechaHorizontalSample sample), Is.True);
        Assert.That(sample.DeltaYaw, Is.EqualTo(90f).Within(0.001f));
        Assert.That(sample.VelocityXZ.x, Is.EqualTo(1f).Within(0.001f));
        Assert.That(sample.VelocityXZ.z, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void CurveModeRepeatedBeginResetsYawBaseline()
    {
        AnimationMotionData data = ConfigureMotionData(
            AnimationCurve.Constant(0f, 1f, 1f),
            1f,
            AnimationCurve.Linear(0f, 0f, 1f, 90f));

        curve.Begin(data);
        curve.SetNormalizedTime(0.5f);
        Assert.That(curve.TrySample(Quaternion.identity, out MechaHorizontalSample first), Is.True);
        Assert.That(first.DeltaYaw, Is.EqualTo(45f).Within(0.001f));

        // 重入后基线清零：再采满量应得 +90，而不是续跳 +45。
        curve.Begin(data);
        curve.SetNormalizedTime(1f);
        Assert.That(curve.TrySample(Quaternion.identity, out MechaHorizontalSample second), Is.True);
        Assert.That(second.DeltaYaw, Is.EqualTo(90f).Within(0.001f));
    }

    private AnimationMotionData ConfigureMotionData(
        AnimationCurve speedCurve,
        float bakedDuration,
        AnimationCurve rotationCurve = null)
    {
        SerializedObject serializedOwner = new SerializedObject(motionOwner);
        SerializedProperty motionData = serializedOwner.FindProperty("motionData");
        motionData.FindPropertyRelative("speedCurve").animationCurveValue = speedCurve;
        motionData.FindPropertyRelative("rotationCurve").animationCurveValue =
            rotationCurve ?? AnimationCurve.Constant(0f, Mathf.Max(bakedDuration, 0.001f), 0f);
        motionData.FindPropertyRelative("bakedDuration").floatValue = bakedDuration;
        serializedOwner.ApplyModifiedPropertiesWithoutUndo();
        return motionOwner.MotionData;
    }
}
