using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 按 StepHeightPercentage 重算胶囊 height/center/radius。
/// 公式与 ARPG 的 CapsuleColliderUtility.CalculateCapsuleColliderDimensions 同源：
/// 实际高度 = (1 − percent) × 默认身高，中心上移差值的一半，从而把腿留在碰撞体外。
/// </summary>
public static class MechaCapsuleSizing
{
    // 纯计算：供 EditMode 测试钉住，也供 Apply 写入碰撞体。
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

    // 把计算结果写进场景/预制件上的 CapsuleCollider（编辑器 OnValidate 与运行时 Awake 共用）。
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

    // 从贴地参数组取值，避免组合根拆开四个字段。
    public static void Apply(CapsuleCollider capsule, MechaGroundingData data)
    {
        Apply(capsule, data.DefaultHeight, data.DefaultYCenter, data.DefaultRadius, data.StepHeightPercentage);
    }

#if UNITY_EDITOR
    // MechaSO 改尺寸时调用：找到场景里引用该资产的 MechaPlayer，当场写回胶囊并标脏。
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
