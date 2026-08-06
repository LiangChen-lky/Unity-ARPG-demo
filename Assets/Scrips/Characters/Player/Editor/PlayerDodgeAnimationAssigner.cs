using System;
using Animancer;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 把 BBB 的 QuickShift 八向 Clip 接到 PlayerDodgeData 的八个方向槽位。
///
/// 之所以做成工具而不是在 Inspector 里手动拖：槽位的语义是「相对锁定目标的扇区」，
/// 与 QuickShift 的文件名口径（相对角色自身前向）只有在锁定时才重合，
/// 手动拖很容易把 R45 和 L45 拖反，而拖反后画面只是「闪避动作看起来别扭」，不会报错。
/// 这里把映射写死成一张表，错了是编译期或运行工具时立刻暴露。
/// </summary>
internal static class PlayerDodgeAnimationAssigner
{
    private const string PlayerAssetPath =
        "Assets/ScriptableObjects/Characters/Player/Player.asset";

    private const string QuickShiftFolderPath =
        "Assets/Animations/BBB/Locomotion/Grounded/Dodge";

    /// <summary>
    /// 方向槽位与 QuickShift 文件的对应表，顺序必须与 PlayerDodgeData 的字段声明顺序一致
    /// （从前向起顺时针每 45° 一个扇区），运行时的分桶索引正是按这个顺序取动画的。
    /// </summary>
    private static readonly (string PropertyName, string ClipFileName)[] DirectionBindings =
    {
        ("ForwardAnimation", "QuickShift_F"),
        ("ForwardRightAnimation", "QuickShift_R45"),
        ("RightAnimation", "QuickShift_R"),
        ("BackwardRightAnimation", "QuickShift_R135"),
        ("BackwardAnimation", "QuickShift_B"),
        ("BackwardLeftAnimation", "QuickShift_L135"),
        ("LeftAnimation", "QuickShift_L"),
        ("ForwardLeftAnimation", "QuickShift_L45"),
    };

    [MenuItem("Tools/Animation/Assign Dodge Animations")]
    private static void AssignDodgeAnimations()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(PlayerAssetPath);

        if (playerData == null)
        {
            throw new InvalidOperationException($"找不到玩家配置资产：{PlayerAssetPath}");
        }

        // 校验表长度而不是信任它：字段增删后这里若不同步，运行时会有槽位永远取不到动画。
        if (DirectionBindings.Length != PlayerDodgeData.DirectionCount)
        {
            throw new InvalidOperationException(
                $"方向映射表有 {DirectionBindings.Length} 项，" +
                $"与 PlayerDodgeData.DirectionCount（{PlayerDodgeData.DirectionCount}）不一致。");
        }

        SerializedObject serializedPlayer = new SerializedObject(playerData);
        Undo.RecordObject(playerData, "装配闪避动画");

        foreach ((string propertyName, string clipFileName) in DirectionBindings)
        {
            AssignDirection(serializedPlayer, propertyName, clipFileName);
        }

        // 八个方向全部写完才提交与落盘，避免中途失败留下配了一半的资产。
        serializedPlayer.ApplyModifiedProperties();
        EditorUtility.SetDirty(playerData);
        AssetDatabase.SaveAssets();

        Debug.Log($"已装配 {DirectionBindings.Length} 个方向的闪避动画。", playerData);
    }

    private static void AssignDirection(
        SerializedObject serializedPlayer,
        string propertyName,
        string clipFileName)
    {
        string propertyPath =
            $"<GroundedData>k__BackingField.<DodgeData>k__BackingField.<{propertyName}>k__BackingField";
        SerializedProperty transition = serializedPlayer.FindProperty(propertyPath);

        // 字段被改名后路径会失效，此处显式报错而不是静默跳过，否则该方向会保持空 Clip 直到运行时才炸。
        if (transition == null)
        {
            throw new InvalidOperationException($"在玩家配置中找不到属性：{propertyPath}");
        }

        transition.FindPropertyRelative(ClipTransition.ClipFieldName).objectReferenceValue =
            LoadClip(clipFileName);
    }

    /// <summary>
    /// 取 FBX 内嵌的动画 Clip。按名字精确匹配而不是「取第一个 AnimationClip」：
    /// 一个 FBX 可能带多条 Take，取第一个会在资源更新后悄悄换成另一条动作。
    /// </summary>
    private static AnimationClip LoadClip(string clipFileName)
    {
        string assetPath = $"{QuickShiftFolderPath}/{clipFileName}.fbx";
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);

        if (subAssets.Length == 0)
        {
            throw new InvalidOperationException($"找不到动画资源：{assetPath}");
        }

        foreach (UnityEngine.Object subAsset in subAssets)
        {
            if (subAsset is AnimationClip clip && clip.name == clipFileName)
            {
                return clip;
            }
        }

        throw new InvalidOperationException(
            $"{assetPath} 内没有名为 {clipFileName} 的动画 Clip，" +
            "请检查该 FBX 的导入设置（Animation Type 需为 Humanoid 且已生成 Avatar）。");
    }
}
