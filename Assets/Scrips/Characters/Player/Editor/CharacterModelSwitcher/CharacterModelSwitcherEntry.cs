using System;
using UnityEngine;

/// <summary>
/// 工具列表里的一条角色条目：角色预制件引用 + 切换到该角色时要写进玩家侧的身体尺寸数值。
/// 数值只存在这里，角色预制件上不挂任何组件，所以本条目是每角色数值的唯一权威来源。
/// 用扁平的公开字段而不是属性：字段可以直接赋值，也省得写 SerializedProperty 的尖括号路径
/// （`&lt;X&gt;k__BackingField`）——那是本项目已经踩过的坑。
/// </summary>
[Serializable]
internal sealed class CharacterModelSwitcherEntry
{
    // 现状基线（取自 SampleScene 的 Player 组件与 Player 根子物体）。
    // 它同时是两个用途：新建条目的默认值，以及按身高等比推导其它数值时的参照。
    public const float ReferenceHeight = 1.6f;
    public const float ReferenceCameraLookAtHeight = 1.2f;
    public const float ReferenceCapsuleRadius = 0.2f;

    public static readonly Vector3 ReferenceGroundCheckSize = new Vector3(0.25f, 0.2f, 0.25f);
    public static readonly Vector3 ReferenceGroundCheckCenter = new Vector3(0f, 0.1f, 0f);

    // 切换时实例化到 Player 根下的角色预制件。
    public GameObject CharacterPrefab;

    // 该角色使用的 PlayerSO（角色配置 SO）。**必填**：多个条目填同一份即表示共用同一套动画配置；
    // 留空会让"从有 SO 的角色切过来"时无法确定 Player.Data 该回落到哪，所以按硬失败处理。
    // 曲线按各自模型的身高烘焙（humanoid root motion 按 humanScale 等比缩放），
    // 因此换到身高不同的角色时，这一份 SO 就是消除脚步打滑的落点。
    public PlayerSO Data;

    // 列表显示名；留空时回退到预制件名。
    public string DisplayName;

    // 写进 Player 组件上 ColliderUtility.DefaultColliderData 的三个数。
    public float CapsuleHeight = ReferenceHeight;
    public float CapsuleYCenter = ReferenceHeight * 0.5f;

    // 胶囊半径有意不按身高缩放：体宽与身高没有稳定比例（儿童/成人/体型差异），
    // 按高矮缩放会做出过胖或过瘦的碰撞体，保持基线值更安全。
    public float CapsuleRadius = ReferenceCapsuleRadius;

    // 写进 Player 根下 GroundCheck 的 BoxCollider。
    public Vector3 GroundCheckSize = ReferenceGroundCheckSize;
    public Vector3 GroundCheckCenter = ReferenceGroundCheckCenter;

    // 写进 Player 根下 CameraLookAt 的 localPosition.y。
    public float CameraLookAtHeight = ReferenceCameraLookAtHeight;

    /// <summary>列表显示用的名字；未填时用预制件名，预制件也没指定时给出提示文本。</summary>
    public string ResolvedDisplayName =>
        !string.IsNullOrEmpty(DisplayName) ? DisplayName
        : CharacterPrefab != null ? CharacterPrefab.name
        : "<未指定角色预制件>";

    /// <summary>
    /// 按角色模型的实际身高把身体尺寸推导成初值（新建条目时用一次，之后允许人工覆盖）。
    /// 推导口径与现状基线一致：相机注视高度 = 基线高度 × 比例，地面检测盒整体按比例缩放。
    /// 在基线身高 1.6 上调用必须逐值还原现状，这是本方法的锚点。
    /// </summary>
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
        GroundCheckSize = ReferenceGroundCheckSize * ratio;
        GroundCheckCenter = ReferenceGroundCheckCenter * ratio;
    }

    /// <summary>
    /// 量出角色模型的身高：合并所有 Renderer 的包围盒取 Y 方向尺寸。
    /// 实测预制件资产态与实例态结果一致（差 2.4e-7），所以直接读资产、不必先实例化。
    /// 蒙皮网格用的是绑定姿势包围盒，对"身高"这个量级足够；结果只用来填默认值，不做运行时自适应。
    /// </summary>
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
