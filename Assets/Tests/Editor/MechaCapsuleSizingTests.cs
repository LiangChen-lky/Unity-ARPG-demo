using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 钉住机娘 StepHeightPercentage 与 ARPG CapsuleColliderUtility 同构的尺寸公式。
/// </summary>
public class MechaCapsuleSizingTests
{
    // 一位小数默认全身尺寸（percent=0.25 → h=1.2 / center.y=1.0）。
    private const float DefaultHeight = 1.6f;
    private const float DefaultYCenter = 0.8f;
    private const float DefaultRadius = 0.2f;

    [Test]
    public void Compute_WithQuarterStepHeight_MatchesRoundedDefaults()
    {
        MechaCapsuleSizing.Compute(
            DefaultHeight,
            DefaultYCenter,
            DefaultRadius,
            stepHeightPercentage: 0.25f,
            out float height,
            out Vector3 center,
            out float radius);

        Assert.That(height, Is.EqualTo(1.2f).Within(0.0001f));
        Assert.That(center.x, Is.EqualTo(0f));
        Assert.That(center.z, Is.EqualTo(0f));
        Assert.That(center.y, Is.EqualTo(1.0f).Within(0.0001f));
        Assert.That(radius, Is.EqualTo(DefaultRadius).Within(0.0001f));
    }

    [Test]
    public void Compute_WithZeroStepHeight_UsesFullDefaultCapsule()
    {
        MechaCapsuleSizing.Compute(
            DefaultHeight,
            DefaultYCenter,
            DefaultRadius,
            stepHeightPercentage: 0f,
            out float height,
            out Vector3 center,
            out float radius);

        Assert.That(height, Is.EqualTo(DefaultHeight).Within(0.0001f));
        Assert.That(center.y, Is.EqualTo(DefaultYCenter).Within(0.0001f));
        Assert.That(radius, Is.EqualTo(DefaultRadius).Within(0.0001f));
    }

    [Test]
    public void Compute_ClampsRadiusWhenTallerThanHalfHeight()
    {
        MechaCapsuleSizing.Compute(
            defaultHeight: 0.3f,
            defaultYCenter: 0.15f,
            defaultRadius: 0.2f,
            stepHeightPercentage: 0f,
            out float height,
            out _,
            out float radius);

        Assert.That(height, Is.EqualTo(0.3f).Within(0.0001f));
        Assert.That(radius, Is.EqualTo(0.15f).Within(0.0001f));
    }

    [Test]
    public void Apply_WritesComputedDimensionsOntoCapsule()
    {
        GameObject go = new GameObject("MechaCapsuleSizing Test");
        try
        {
            CapsuleCollider capsule = go.AddComponent<CapsuleCollider>();
            MechaCapsuleSizing.Apply(capsule, DefaultHeight, DefaultYCenter, DefaultRadius, 0.25f);

            Assert.That(capsule.height, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(capsule.center.y, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(capsule.radius, Is.EqualTo(DefaultRadius).Within(0.0001f));
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
