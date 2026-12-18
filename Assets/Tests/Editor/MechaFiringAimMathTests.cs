using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public class MechaFiringAimMathTests
{
    private const float Tolerance = 1e-4f;

    [Test]
    public void AimYawProjectsAimDirectionOntoHorizontalPlane()
    {
        float yaw = MechaFiringAim.ComputeAimYaw(Vector3.forward, new Vector3(0f, 0.107f, 0.994f).normalized);
        Assert.That(yaw, Is.EqualTo(0f).Within(0.01f));
    }

    [TestCase(120f, 0.2f, 120f)]
    [TestCase(-75f, -0.3f, -75f)]
    [TestCase(170f, 0.4f, 170f)]
    public void AimYawIgnoresElevationAtObliqueBearings(float expectedYaw, float verticalComponent, float expected)
    {
        Vector3 horizontal = Quaternion.Euler(0f, expectedYaw, 0f) * Vector3.forward;
        Vector3 direction = (horizontal + Vector3.up * verticalComponent).normalized;
        Assert.That(MechaFiringAim.ComputeAimYaw(Vector3.forward, direction), Is.EqualTo(expected).Within(0.01f));
    }

    [Test]
    public void AimYawReturnsZeroForVerticalOrNonFiniteInputBounds()
    {
        Assert.That(MechaFiringAim.ComputeAimYaw(Vector3.forward, Vector3.up), Is.EqualTo(0f).Within(Tolerance));
        Assert.That(MechaFiringAim.ComputeAimYaw(Vector3.forward, Vector3.down), Is.EqualTo(0f).Within(Tolerance));
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeAimYaw(Vector3.up, Vector3.forward));
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeAimYaw(Vector3.forward, new Vector3(float.NaN, 0f, 1f)));
    }

    [Test]
    public void YawReanchorsAfterSweepAcrossBothSides()
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();

        state.Snap(100f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(90f).Within(Tolerance));
        state.Snap(-100f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(90f).Within(Tolerance));
        state.Snap(0f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(0f).Within(Tolerance));
    }

    [Test]
    public void YawReanchorSlewLimitsEveryFrame()
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();
        const float maxStep = 12f;
        state.Snap(-100f, -90f, 90f);
        float previous = state.AppliedTwist;
        foreach (float aimYaw in new[] { -170f, 170f, 100f })
        {
            state.Advance(aimYaw, -90f, 90f, maxStep);
            Assert.That(Mathf.Abs(state.AppliedTwist - previous), Is.LessThanOrEqualTo(maxStep + Tolerance));
            previous = state.AppliedTwist;
        }

        state.Advance(89f, -90f, 90f, maxStep);
        Assert.That(state.TargetTwist, Is.EqualTo(89f).Within(Tolerance));
        Assert.That(state.AppliedTwist, Is.EqualTo(previous + maxStep).Within(Tolerance));
        for (int i = 0; i < 16; i++)
        {
            previous = state.AppliedTwist;
            state.Advance(89f, -90f, 90f, maxStep);
            Assert.That(Mathf.Abs(state.AppliedTwist - previous), Is.LessThanOrEqualTo(maxStep + Tolerance));
        }
        Assert.That(state.AppliedTwist, Is.EqualTo(89f).Within(Tolerance));
    }

    [Test]
    public void YawReturnFromOppositeSideUnwindsGradually()
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();
        const float maxStep = 12f;
        state.Snap(100f, -90f, 90f);
        state.Advance(-100f, -90f, 90f, maxStep);
        Assert.That(state.AppliedTwist, Is.EqualTo(90f).Within(Tolerance));
        state.Advance(0f, -90f, 90f, maxStep);
        Assert.That(state.TargetTwist, Is.EqualTo(0f).Within(Tolerance));
        Assert.That(state.AppliedTwist, Is.EqualTo(78f).Within(Tolerance));
        for (int i = 0; i < 8; i++) state.Advance(0f, -90f, 90f, maxStep);
        Assert.That(state.AppliedTwist, Is.EqualTo(0f).Within(Tolerance));
    }

    [Test]
    public void YawKeepsSideClampAcrossHalfTurnWrap()
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();

        state.Snap(179f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(90f).Within(Tolerance));
        state.Snap(-179f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(90f).Within(Tolerance));
    }

    [Test]
    public void YawReanchorsAfterAsymmetricSweep()
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();

        state.Snap(0f, -90f, 90f);
        state.Snap(170f, -90f, 90f);
        state.Snap(-170f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(90f).Within(Tolerance));
        state.Snap(-50f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(-50f).Within(Tolerance));
    }

    [Test]
    public void YawClampsToAsymmetricLimitsAndReanchors()
    {
        MechaFiringAim.AimYawState negative = new MechaFiringAim.AimYawState();
        negative.Snap(-100f, -60f, 120f);
        Assert.That(negative.AppliedTwist, Is.EqualTo(-60f).Within(Tolerance));
        negative.Snap(-50f, -60f, 120f);
        Assert.That(negative.AppliedTwist, Is.EqualTo(-50f).Within(Tolerance));

        MechaFiringAim.AimYawState positive = new MechaFiringAim.AimYawState();
        positive.Snap(150f, -60f, 120f);
        Assert.That(positive.AppliedTwist, Is.EqualTo(120f).Within(Tolerance));
        positive.Snap(100f, -60f, 120f);
        Assert.That(positive.AppliedTwist, Is.EqualTo(100f).Within(Tolerance));
    }

    [Test]
    public void YawResetClearsAccumulatedState()
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();
        state.Snap(100f, -90f, 90f);
        state.Snap(-100f, -90f, 90f);

        state.Reset();

        Assert.That(state.PreviousAimYaw, Is.EqualTo(0f).Within(Tolerance));
        Assert.That(state.UnwrappedAimYaw, Is.EqualTo(0f).Within(Tolerance));
        Assert.That(state.AppliedTwist, Is.EqualTo(0f).Within(Tolerance));

        state.Snap(0f, -90f, 90f);
        Assert.That(state.AppliedTwist, Is.EqualTo(0f).Within(Tolerance));
    }

    [TestCase(180f)]
    [TestCase(-180f)]
    public void YawAtExactHalfTurnStaysFinite(float aimYaw)
    {
        MechaFiringAim.AimYawState state = new MechaFiringAim.AimYawState();

        state.Snap(aimYaw, -90f, 90f);

        Assert.That(float.IsNaN(state.UnwrappedAimYaw), Is.False);
        Assert.That(float.IsInfinity(state.UnwrappedAimYaw), Is.False);
        Assert.That(state.AppliedTwist, Is.InRange(-90f, 90f));
    }

    [Test]
    public void ComputeTwistStepBoundsLowFrameRateCatchUp()
    {
        Assert.That(MechaFiringAim.ComputeTwistStep(0f), Is.EqualTo(0f).Within(Tolerance));
        Assert.That(MechaFiringAim.ComputeTwistStep(1f / 60f), Is.EqualTo(12f).Within(Tolerance));
        Assert.That(MechaFiringAim.ComputeTwistStep(1f / 30f), Is.EqualTo(24f).Within(Tolerance));
        Assert.That(MechaFiringAim.ComputeTwistStep(0.25f), Is.EqualTo(24f).Within(Tolerance));
        Assert.Throws<ArgumentOutOfRangeException>(() => MechaFiringAim.ComputeTwistStep(-0.01f));
        Assert.Throws<ArgumentOutOfRangeException>(() => MechaFiringAim.ComputeTwistStep(float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => MechaFiringAim.ComputeTwistStep(float.PositiveInfinity));
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
