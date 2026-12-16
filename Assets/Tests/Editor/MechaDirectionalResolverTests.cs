using NUnit.Framework;
using UnityEngine;

public class MechaDirectionalResolverTests
{
    [TestCase(0f, MechaOctant.F)]
    [TestCase(45f, MechaOctant.FR)]
    [TestCase(90f, MechaOctant.R)]
    [TestCase(135f, MechaOctant.BR)]
    [TestCase(180f, MechaOctant.B)]
    [TestCase(-180f, MechaOctant.B)]
    [TestCase(-135f, MechaOctant.BL)]
    [TestCase(-90f, MechaOctant.L)]
    [TestCase(-45f, MechaOctant.FL)]
    public void ResolveOctant_SectorCenters_MapToExpectedOctant(float angleDeg, MechaOctant expected)
    {
        Vector3 facing = Vector3.forward;
        Vector3 move = Quaternion.Euler(0f, angleDeg, 0f) * facing;

        Assert.That(MechaDirectionalResolver.ResolveOctant(facing, move), Is.EqualTo(expected));
    }

    [TestCase(-22.5f, MechaOctant.F)]
    [TestCase(22.49f, MechaOctant.F)]
    [TestCase(22.5f, MechaOctant.FR)]
    [TestCase(67.49f, MechaOctant.FR)]
    [TestCase(67.5f, MechaOctant.R)]
    [TestCase(112.5f, MechaOctant.BR)]
    [TestCase(157.5f, MechaOctant.B)]
    [TestCase(-157.51f, MechaOctant.B)]
    [TestCase(-157.5f, MechaOctant.BL)]
    [TestCase(-112.5f, MechaOctant.L)]
    [TestCase(-67.5f, MechaOctant.FL)]
    public void ResolveOctant_SectorBoundaries_AreDeterministic(float angleDeg, MechaOctant expected)
    {
        Vector3 facing = Vector3.forward;
        Vector3 move = Quaternion.Euler(0f, angleDeg, 0f) * facing;

        Assert.That(MechaDirectionalResolver.ResolveOctant(facing, move), Is.EqualTo(expected));
    }

    [Test]
    public void ResolveOctant_ZeroVectors_FallbackToForward()
    {
        Assert.That(MechaDirectionalResolver.ResolveOctant(Vector3.zero, Vector3.right), Is.EqualTo(MechaOctant.F));
        Assert.That(MechaDirectionalResolver.ResolveOctant(Vector3.forward, Vector3.zero), Is.EqualTo(MechaOctant.F));
    }

    [TestCase(0f, MechaQuadrant.F)]
    [TestCase(90f, MechaQuadrant.R)]
    [TestCase(180f, MechaQuadrant.B)]
    [TestCase(-90f, MechaQuadrant.L)]
    [TestCase(-45f, MechaQuadrant.F)]
    [TestCase(44.99f, MechaQuadrant.F)]
    [TestCase(45f, MechaQuadrant.R)]
    [TestCase(134.99f, MechaQuadrant.R)]
    [TestCase(135f, MechaQuadrant.B)]
    [TestCase(-135.01f, MechaQuadrant.B)]
    [TestCase(-135f, MechaQuadrant.L)]
    [TestCase(-45.01f, MechaQuadrant.L)]
    public void ResolveQuadrant_CentersAndBoundaries_MapCorrectly(float angleDeg, MechaQuadrant expected)
    {
        Vector3 facing = Vector3.forward;
        Vector3 move = Quaternion.Euler(0f, angleDeg, 0f) * facing;

        Assert.That(MechaDirectionalResolver.ResolveQuadrant(facing, move), Is.EqualTo(expected));
    }

    [Test]
    public void ResolveQuadrant_ZeroVectors_FallbackToForward()
    {
        Assert.That(MechaDirectionalResolver.ResolveQuadrant(Vector3.zero, Vector3.left), Is.EqualTo(MechaQuadrant.F));
        Assert.That(MechaDirectionalResolver.ResolveQuadrant(Vector3.forward, Vector3.zero), Is.EqualTo(MechaQuadrant.F));
    }

    [Test]
    public void ResolveLocalPlanarDirection_ProjectsOntoFacingBasis()
    {
        Vector3 facing = Vector3.right;

        Vector2 forward = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.right);
        Vector2 right = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.back);
        Vector2 left = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.forward);
        Vector2 back = MechaDirectionalResolver.ResolveLocalPlanarDirection(facing, Vector3.left);

        Assert.That(Vector2.Distance(forward, Vector2.up), Is.LessThan(1e-4f));
        Assert.That(Vector2.Distance(right, Vector2.right), Is.LessThan(1e-4f));
        Assert.That(Vector2.Distance(left, Vector2.left), Is.LessThan(1e-4f));
        Assert.That(Vector2.Distance(back, Vector2.down), Is.LessThan(1e-4f));
    }

    [Test]
    public void ResolveLocalPlanarDirection_ZeroVectors_FallbackToForward()
    {
        Assert.That(MechaDirectionalResolver.ResolveLocalPlanarDirection(Vector3.zero, Vector3.right), Is.EqualTo(Vector2.up));
        Assert.That(MechaDirectionalResolver.ResolveLocalPlanarDirection(Vector3.forward, Vector3.zero), Is.EqualTo(Vector2.up));
    }
}
