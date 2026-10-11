using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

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

#if UNITY_EDITOR
    public static void ApplyToPlayersUsing(MechaSO data)
    {
        if (data == null || data.GroundingData == null)
        {
            return;
        }

        MechaPlayer[] players = Object.FindObjectsByType<MechaPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            MechaPlayer player = players[i];
            if (player.Data != data)
            {
                continue;
            }

            CapsuleCollider capsule = player.GetComponent<CapsuleCollider>();
            if (capsule == null)
            {
                continue;
            }

            Apply(capsule, data.GroundingData);
            EditorUtility.SetDirty(capsule);
            EditorUtility.SetDirty(player);
        }
    }
#endif
}
