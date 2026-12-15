using System;
using UnityEngine;

[Serializable]
internal sealed class CharacterModelSwitcherEntry
{
    // 现状基线（取自 MechaSandbox 的 MechaPlayer 组件与 Player 根子物体）。
        public const float ReferenceHeight = 1.6f;
    public const float ReferenceCameraLookAtHeight = 1.2f;
    public const float ReferenceCapsuleRadius = 0.2f;

    // 切换时实例化到 Player 根下的角色预制件。
    public GameObject CharacterPrefab;

        public MechaSO Data;

    // 列表显示名；留空时回退到预制件名。
    public string DisplayName;

        public float CapsuleHeight = ReferenceHeight;
    public float CapsuleYCenter = ReferenceHeight * 0.5f;

        public float CapsuleRadius = ReferenceCapsuleRadius;

    // 写进 Player 根下 CameraLookAt 的 localPosition.y（场景里两台 Cinemachine 都跟着它）。
    public float CameraLookAtHeight = ReferenceCameraLookAtHeight;

    public string ResolvedDisplayName =>
        !string.IsNullOrEmpty(DisplayName) ? DisplayName
        : CharacterPrefab != null ? CharacterPrefab.name
        : "<未指定角色预制件>";

    public void ApplyDerivedProportions(float characterHeight)
    {
        if (characterHeight <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(characterHeight), characterHeight, "角色身高必须为正数。");
        }

        float ratio = characterHeight / ReferenceHeight;

        CapsuleHeight = characterHeight;
        CapsuleYCenter = characterHeight * 0.5f;
        CameraLookAtHeight = ReferenceCameraLookAtHeight * ratio;
    }

    public static float MeasureHeight(GameObject characterPrefab)
    {
        if (characterPrefab == null)
        {
            throw new ArgumentNullException(nameof(characterPrefab));
        }

        Renderer[] renderers = characterPrefab.GetComponentsInChildren<Renderer>(true);

        if (renderers.Length == 0)
        {
            throw new InvalidOperationException(
                $"{characterPrefab.name} 内没有任何 Renderer，无法推导身高。");
        }

        Bounds bounds = renderers[0].bounds;

        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds.size.y;
    }
}
