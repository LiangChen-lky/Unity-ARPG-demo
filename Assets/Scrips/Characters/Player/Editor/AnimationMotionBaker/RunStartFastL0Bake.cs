using System.Collections.Generic;
using System.Linq;
using Animancer;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 一次性工具（验证后删除）：把 RunStart 的 L0 动画替换为加速版 Jog_Start_L0_fast，
/// 并按既有 Baker 管线重新烘焙 MotionData。只改动 Player.asset 的 RunStartData 段，
/// 不动任何 FBX/.meta 导入配置。
/// 用法：Unity 编译完成后点击菜单 Tools → Animation → Bake RunStart Fast L0，再读 Console 摘要。
/// </summary>
public static class RunStartFastL0Bake
{
    private const string PlayerAssetPath =
        "Assets/ScriptableObjects/Characters/Player/Player.asset";
    private const string FastClipAssetPath =
        "Assets/Animations/BBB/Locomotion/Grounded/MoveStart/RunStart_fast/Jog_Start_L0_fast.fbx";
    private const string MotionDataPath =
        "<RunStartData>k__BackingField.<MotionData>k__BackingField";

    [MenuItem("Tools/Animation/Bake RunStart Fast L0")]
    public static void Bake()
    {
        PlayerSO player =
            AssetDatabase.LoadAssetAtPath<PlayerSO>(PlayerAssetPath);
        if (player == null)
        {
            Debug.LogError("找不到 PlayerSO：" + PlayerAssetPath);
            return;
        }

        AnimationClip clip = LoadFastClip();
        if (clip == null)
        {
            Debug.LogError("找不到加速版 L0 clip，请确认已导入 " + FastClipAssetPath);
            return;
        }

        AnimationMotionBakeTarget target =
            new AnimationMotionBakeTarget(player, MotionDataPath, clip);

        // 1. 替换 ClipTransition 引用（烘焙器只写回曲线，动画来源在此显式切换）。
        SerializedObject serializedPlayer = new SerializedObject(player);
        SerializedProperty motionData =
            serializedPlayer.FindProperty(MotionDataPath);
        if (motionData == null)
        {
            Debug.LogError("Player.asset 中找不到 MotionData 序列化路径：" + MotionDataPath);
            return;
        }

        SerializedProperty animation = motionData.FindPropertyRelative("animation");
        animation.FindPropertyRelative(ClipTransition.ClipFieldName)
            .objectReferenceValue = clip;
        serializedPlayer.ApplyModifiedPropertiesWithoutUndo();

        // 2. 目标校验（非循环、长度/帧率为正）。
        List<string> targetErrors = AnimationMotionBakeValidator.ValidateTarget(target);
        if (targetErrors.Count > 0)
        {
            Debug.LogError("RunStart Fast L0 目标校验失败：\n" +
                string.Join("\n", targetErrors));
            return;
        }

        // 3. 采样（临时 Humanoid 实例，不触碰场景玩家）。
        AnimationMotionBakerSettings settings = AnimationMotionBakerSettings.instance;
        if (settings.SamplePrefab == null)
        {
            Debug.LogError("烘焙器未配置采样模型（AnimationMotionBakerSettings）。");
            return;
        }

        AnimationMotionBakeResult result;
        using (AnimationMotionSampler sampler =
            new AnimationMotionSampler(settings.SamplePrefab))
        {
            result = sampler.Sample(clip, settings.SampleRateMode);
        }

        // 4. 结果校验（曲线覆盖 [0, BakedDuration]、无 NaN/Inf、累计偏航首值 0）。
        List<string> resultErrors =
            AnimationMotionBakeValidator.ValidateResult(target, result);
        if (resultErrors.Count > 0)
        {
            Debug.LogError("RunStart Fast L0 烘焙结果校验失败：\n" +
                string.Join("\n", resultErrors));
            return;
        }

        // 5. 写回并打印摘要，供确认交权点 MotionControlEndTime 取值。
        AnimationMotionBakeWriter.Write(
            new List<AnimationMotionBakeEntry>
            {
                new AnimationMotionBakeEntry(target, result)
            });

        LogSummary(player, result);
    }

    /// <summary>
    /// 从加速版 FBX 中取唯一动画 Clip；取 Assets 而非 SubAssets 时会混入 __preview__ 实例，须排除。
    /// </summary>
    private static AnimationClip LoadFastClip()
    {
        return AssetDatabase.LoadAllAssetsAtPath(FastClipAssetPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c =>
                !c.name.StartsWith("__preview__") && c.name.Contains("Jog_Start_L0"));
    }

    /// <summary>
    /// 输出新烘焙曲线的关键数值：总时长、前段包络与尾速，帮助判断交权点设置。
    /// </summary>
    private static void LogSummary(PlayerSO player, AnimationMotionBakeResult result)
    {
        AnimationCurve speed = result.SpeedCurve;
        Keyframe[] keys = speed.keys;
        float tailSpeed = speed.Evaluate(result.BakedDuration);

        Debug.Log(
            "[RunStart Fast L0] 烘焙完成。\n" +
            $"clip={player.GroundedData.RunStartData.MotionData.Clip.name}\n" +
            $"bakedDuration={result.BakedDuration:F3}s  keys={keys.Length}\n" +
            $"包络: 0.1s={speed.Evaluate(0.1f):F2}  0.2s={speed.Evaluate(0.2f):F2}  " +
            $"0.3s={speed.Evaluate(0.3f):F2}  0.5s={speed.Evaluate(0.5f):F2}\n" +
            $"尾速(t={result.BakedDuration:F3})={tailSpeed:F2} m/s\n" +
            $"建议交权点取「曲线达到 ~{tailSpeed * 0.8f:F2} m/s」的时刻附近，" +
            "再对照 PlayMode 手感微调 MotionControlEndTime。");
    }
}
