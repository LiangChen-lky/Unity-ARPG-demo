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

    [TestCase("Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab", MultiAimConstraintData.Axis.Z_NEG)]
    [TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab", MultiAimConstraintData.Axis.Z)]
    [TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab", MultiAimConstraintData.Axis.Z)]
    [TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab", MultiAimConstraintData.Axis.Z)]
    [TestCase("Assets/Prefabs/Characters/Players/Cian.prefab", MultiAimConstraintData.Axis.Z)]
    [TestCase("Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab", MultiAimConstraintData.Axis.Z)]
    public void ResolveAxisMatchesCharacterBindPose(string prefabPath, MultiAimConstraintData.Axis expectedAxis)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            Animator animator = contents.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, prefabPath);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Assert.That(spine, Is.Not.Null, prefabPath);

            Vector3 localDirection = spine.InverseTransformDirection(contents.transform.forward);
            TestContext.WriteLine(prefabPath + " local=" + localDirection.ToString("F6"));
            Assert.That(MechaFiringAim.ResolveAxis(spine, contents.transform.forward), Is.EqualTo(expectedAxis), prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    [Test]
    public void ResolveAxisThrowsForZeroDirection()
    {
        GameObject boneObject = new GameObject("ResolveAxisZeroBone");
        try
        {
            Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ResolveAxis(boneObject.transform, Vector3.zero));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(boneObject);
        }
    }

    [Test]
    public void ResolveAxisThrowsForNonFiniteDirection()
    {
        GameObject boneObject = new GameObject("ResolveAxisNaN_Bone");
        try
        {
            Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ResolveAxis(boneObject.transform, new Vector3(float.NaN, 0f, 1f)));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(boneObject);
        }
    }

    [TestCase(1f, 0f, 1f)]
    [TestCase(1f, 0f, 1.00005f)]
    public void ResolveAxisThrowsForNearEqualComponents(float x, float y, float z)
    {
        GameObject boneObject = new GameObject("ResolveAxisTieBone");
        try
        {
            Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ResolveAxis(boneObject.transform, new Vector3(x, y, z)));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(boneObject);
        }
    }

    [TestCase(0f, 0f, 5f, MultiAimConstraintData.Axis.Z)]
    [TestCase(0f, -3f, 0f, MultiAimConstraintData.Axis.Y_NEG)]
    [TestCase(-0.01f, 0f, 0f, MultiAimConstraintData.Axis.X_NEG)]
    public void ResolveAxisAcceptsNonUnitDirection(float x, float y, float z, MultiAimConstraintData.Axis expectedAxis)
    {
        GameObject boneObject = new GameObject("ResolveAxisUnitBone");
        try
        {
            Assert.That(MechaFiringAim.ResolveAxis(boneObject.transform, new Vector3(x, y, z)), Is.EqualTo(expectedAxis));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(boneObject);
        }
    }

    [Test]
    public void ComputeArmLengthSumsBothSegments()
    {
        float length = MechaFiringAim.ComputeArmLength(Vector3.zero, new Vector3(0.2f, 0f, 0f), new Vector3(0.2f, 0f, 0.3f));

        Assert.That(length, Is.EqualTo(0.5f).Within(Tolerance));
    }

    [Test]
    public void ComputeArmLengthThrowsForZeroLengthChain()
    {
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeArmLength(Vector3.zero, Vector3.zero, Vector3.zero));
    }

    [Test]
    public void ComputeArmLengthThrowsForNonFinitePosition()
    {
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeArmLength(Vector3.zero, new Vector3(float.NaN, 0f, 0f), Vector3.zero));
    }

    [TestCase("Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab", 0.369f)]
    [TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab", 0.550f)]
    [TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab", 0.413f)]
    [TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab", 0.411f)]
    [TestCase("Assets/Prefabs/Characters/Players/Cian.prefab", 0.354f)]
    [TestCase("Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab", 0.550f)]
    public void RightArmLengthMatchesCharacterBaseline(string prefabPath, float expectedLength)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            Animator animator = contents.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, prefabPath);
            Transform upperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform lowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            Assert.That(upperArm, Is.Not.Null, prefabPath);
            Assert.That(lowerArm, Is.Not.Null, prefabPath);
            Assert.That(hand, Is.Not.Null, prefabPath);

            float length = MechaFiringAim.ComputeArmLength(upperArm.position, lowerArm.position, hand.position);
            TestContext.WriteLine(prefabPath + " armLength=" + length.ToString("F6"));
            Assert.That(length, Is.EqualTo(expectedLength).Within(0.02f), prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    [Test]
    public void ElbowHintOffsetsScaleWithArmLength()
    {
        Vector3 shoulder = new Vector3(1f, 2f, 3f);
        Vector3 handDirection = new Vector3(0.6f, 0f, 0.8f);
        Vector3 forward = Vector3.forward;

        Vector3 shortOffset = MechaFiringAim.ComputeElbowHintPosition(shoulder, handDirection, forward, 0.369f) - shoulder;
        Vector3 longOffset = MechaFiringAim.ComputeElbowHintPosition(shoulder, handDirection, forward, 0.55f) - shoulder;
        float ratio = 0.55f / 0.369f;

        Assert.That(longOffset.x, Is.EqualTo(shortOffset.x * ratio).Within(1e-4f));
        Assert.That(longOffset.y, Is.EqualTo(shortOffset.y * ratio).Within(1e-4f));
        Assert.That(longOffset.z, Is.EqualTo(shortOffset.z * ratio).Within(1e-4f));
        Assert.That(Vector3.Dot(shortOffset, handDirection.normalized), Is.EqualTo(0.369f * 0.4f).Within(1e-4f));
    }

    [Test]
    public void ElbowHintStaysFiniteAndNotParallelForVerticalDirections()
    {
        Vector3 shoulder = new Vector3(2f, 1f, -1f);
        float tilt = 0.001f * Mathf.Deg2Rad;
        Vector3[] directions =
        {
            Vector3.up,
            Vector3.down,
            new Vector3(Mathf.Sin(tilt), Mathf.Cos(tilt), 0f),
            new Vector3(Mathf.Sin(tilt), -Mathf.Cos(tilt), 0f),
            new Vector3(0f, Mathf.Cos(tilt), Mathf.Sin(tilt)),
            new Vector3(0f, -Mathf.Cos(tilt), Mathf.Sin(tilt)),
        };

        foreach (Vector3 direction in directions)
        {
            Vector3 hint = MechaFiringAim.ComputeElbowHintPosition(shoulder, direction, Vector3.forward, 0.4f);
            Assert.That(IsFinite(hint), Is.True, direction.ToString("F6"));
            Vector3 offset = (hint - shoulder).normalized;
            Assert.That(Mathf.Abs(Vector3.Dot(offset, direction.normalized)), Is.LessThan(0.999f), direction.ToString("F6"));
        }
    }

    [Test]
    public void ElbowHintDirectionStaysContinuousAcrossVerticalPoles()
    {
        Vector3 shoulder = new Vector3(2f, 1f, -1f);
        Vector3[] poles = { Vector3.up, Vector3.down };
        Vector3[] axes = { Vector3.right, Vector3.forward, new Vector3(1f, 0f, 1f).normalized };
        float[] offsets = { -0.02f, -0.005f, -0.001f, 0f, 0.001f, 0.005f, 0.02f };

        foreach (Vector3 pole in poles)
        {
            foreach (Vector3 axis in axes)
            {
                MechaFiringAim.ElbowHintState state = new MechaFiringAim.ElbowHintState();
                Vector3 previous = Vector3.zero;
                foreach (float offset in offsets)
                {
                    Vector3 direction = Quaternion.AngleAxis(offset, axis) * pole;
                    Vector3 hint = state.Advance(shoulder, direction, Vector3.forward, Vector3.right, 0.4f);
                    Vector3 hintDirection = (hint - shoulder).normalized;
                    if (previous != Vector3.zero)
                    {
                        Assert.That(Vector3.Angle(previous, hintDirection), Is.LessThan(0.5f), pole + " " + axis + " " + offset);
                    }
                    previous = hintDirection;
                }
            }
        }
    }

    [Test]
    public void ElbowHintTransportStaysContinuousAcrossShiftedSingularities()
    {
        Vector3 shoulder = new Vector3(2f, 1f, -1f);
        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;
        Vector3 singular = (Vector3.down + 0.1f * (forward + right)).normalized;
        float[] offsets = { -1f, -0.1f, -0.01f, -0.001f, 0f, 0.001f, 0.01f, 0.1f, 1f };

        foreach (Vector3 pole in new[] { singular, -singular })
        {
            Vector3 tangentA = Vector3.Cross(pole, forward).normalized;
            Vector3 tangentB = Vector3.Cross(pole, tangentA).normalized;
            foreach (Vector3 axis in new[] { tangentA, tangentB })
            {
                MechaFiringAim.ElbowHintState state = new MechaFiringAim.ElbowHintState();
                Vector3 previous = Vector3.zero;
                foreach (float offset in offsets)
                {
                    Vector3 direction = Quaternion.AngleAxis(offset, axis) * pole;
                    Vector3 hint = state.Advance(shoulder, direction, forward, right, 0.4f);
                    Assert.That(IsFinite(hint), Is.True);
                    Vector3 hintDirection = (hint - shoulder).normalized;
                    Assert.That(Mathf.Abs(Vector3.Dot(hintDirection, direction.normalized)), Is.LessThan(0.999f));
                    if (previous != Vector3.zero)
                    {
                        Assert.That(Vector3.Angle(previous, hintDirection), Is.LessThan(3f), pole + " " + offset);
                        Assert.That(Vector3.Distance(previous, hintDirection), Is.LessThan(0.06f), pole + " " + offset);
                    }
                    previous = hintDirection;
                }
            }
        }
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

    [Test]
    public void ElbowHintHandlesZeroHandDirection()
    {
        Vector3 hint = MechaFiringAim.ComputeElbowHintPosition(Vector3.zero, Vector3.zero, Vector3.forward, 0.5f);

        Assert.That(IsFinite(hint), Is.True);
    }

    [Test]
    public void ElbowHintThrowsForInvalidArmLength()
    {
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeElbowHintPosition(Vector3.zero, Vector3.forward, Vector3.forward, 0f));
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeElbowHintPosition(Vector3.zero, Vector3.forward, Vector3.forward, float.NaN));
    }

    [TestCase(0f, 0f, 0f)]
    [TestCase(1f, 0f, 0f)]
    [TestCase(2.5f, 0f, 0.5f)]
    [TestCase(4f, 0f, 1f)]
    [TestCase(0f, 0.02f, 0f)]
    [TestCase(0f, 0.04f, 0.5f)]
    [TestCase(0f, 0.06f, 1f)]
    public void ComputeRightArmWeightFollowsResidualAndVerticalThresholds(float residualDegrees, float verticalOffset, float expectedWeight)
    {
        float weight = MechaFiringAim.ComputeRightArmWeight(residualDegrees, verticalOffset, 0.4f);

        Assert.That(weight, Is.EqualTo(expectedWeight).Within(Tolerance));
    }

    [Test]
    public void ComputeRightArmWeightUsesLargestOfResidualAndVertical()
    {
        float weight = MechaFiringAim.ComputeRightArmWeight(3.25f, 0.04f, 0.4f);

        Assert.That(weight, Is.EqualTo(0.75f).Within(Tolerance));
    }

    [Test]
    public void ComputeRightArmWeightThrowsForInvalidArmLength()
    {
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeRightArmWeight(0f, 0f, 0f));
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeRightArmWeight(0f, 0f, float.NaN));
        Assert.Throws<InvalidOperationException>(() => MechaFiringAim.ComputeRightArmWeight(0f, 0f, float.PositiveInfinity));
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}