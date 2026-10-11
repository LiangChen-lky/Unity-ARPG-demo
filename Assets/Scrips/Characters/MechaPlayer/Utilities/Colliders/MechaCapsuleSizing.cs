using UnityEngine;

public static class MechaCapsuleSizing
{
    public static void Compute(
        float defaultHeight,
        float defaultYCenter,
        float defaultRadius,
        float stepHeightPercentage,
        out float height,
        out Vector3 center,
        out float radius)
    {
        height = (1f - stepHeightPercentage) * defaultHeight;
        float differenceHeight = defaultHeight - height;
        center = new Vector3(0f, defaultYCenter + differenceHeight * 0.5f, 0f);

        radius = defaultRadius;
        float halfHeight = height * 0.5f;
        if (radius > halfHeight)
        {
            radius = halfHeight;
        }
    }

    public static void Apply(
        CapsuleCollider capsule,
        float defaultHeight,
        float defaultYCenter,
        float defaultRadius,
        float stepHeightPercentage)
    {
        if (capsule == null)
        {
            throw new MissingComponentException(nameof(MechaCapsuleSizing) + " 需要 CapsuleCollider。");
        }

        Compute(defaultHeight, defaultYCenter, defaultRadius, stepHeightPercentage,
            out float height, out Vector3 center, out float radius);

        capsule.height = height;
        capsule.center = center;
        capsule.radius = radius;
    }

    public static void Apply(CapsuleCollider capsule, MechaGroundingData data)
    {
        Apply(capsule, data.DefaultHeight, data.DefaultYCenter, data.DefaultRadius, data.StepHeightPercentage);
    }
}
