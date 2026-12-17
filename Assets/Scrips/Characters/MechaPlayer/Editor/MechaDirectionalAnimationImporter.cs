using System;
using System.Collections.Generic;
using Animancer;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class MechaDirectionalAnimationImporter
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
    private const string SamplePrefabPath = "Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab";
    private const string TPoseAvatarPath = "Assets/Animations/Characters/Mecha/Mecha_TPose_Avatar.fbx";
    private const string DashFolder = "Assets/Animations/Characters/Mecha/Dash";
    private const string SprintFolder = "Assets/Animations/Characters/Mecha/Sprint";
    private const string BrakeFolder = "Assets/Animations/Characters/Mecha/Brake";
    private const string RunFolder = "Assets/Animations/Characters/Mecha/Run";

    private static readonly (string FileName, string PropertyName)[] DashMappings =
    {
        ("Mecha_Dash_F.fbx", "<Animation>k__BackingField"),
        ("Mecha_Dash_FR.fbx", "<ForwardRightAnimation>k__BackingField"),
        ("Mecha_Dash_R.fbx", "<RightAnimation>k__BackingField"),
        ("Mecha_Dash_BR.fbx", "<BackRightAnimation>k__BackingField"),
        ("Mecha_Dash_B.fbx", "<BackAnimation>k__BackingField"),
        ("Mecha_Dash_BL.fbx", "<BackLeftAnimation>k__BackingField"),
        ("Mecha_Dash_L.fbx", "<LeftAnimation>k__BackingField"),
        ("Mecha_Dash_FL.fbx", "<ForwardLeftAnimation>k__BackingField"),
    };

    private static readonly (string FileName, Vector2 Threshold)[] SprintMappings =
    {
        ("Mecha_Sprint_F.fbx", new Vector2(0f, 1f)),
        ("Mecha_Sprint_B.fbx", new Vector2(0f, -1f)),
        ("Mecha_Sprint_L.fbx", new Vector2(-1f, 0f)),
        ("Mecha_Sprint_R.fbx", new Vector2(1f, 0f)),
    };

    private static readonly Dictionary<string, float> SprintHeightOffsets = new Dictionary<string, float>
    {
        { "Mecha_Sprint_F.fbx", 0.32f },
        { "Mecha_Sprint_L.fbx", 0.24f },
        { "Mecha_Sprint_R.fbx", 0.24f },
    };

    private static readonly (string FileName, string PropertyName)[] BrakeMappings =
    {
        ("Mecha_Brake_F.fbx", "<ManeuverMotion>k__BackingField"),
        ("Mecha_Brake_B.fbx", "<ManeuverMotionBack>k__BackingField"),
        ("Mecha_Brake_L.fbx", "<ManeuverMotionLeft>k__BackingField"),
        ("Mecha_Brake_R.fbx", "<ManeuverMotionRight>k__BackingField"),
    };

    private static readonly (string FileName, Vector2 Threshold)[] RunMappings =
    {
        ("Mecha_Run_F.fbx", new Vector2(0f, 1f)),
        ("Mecha_Run_B.fbx", new Vector2(0f, -1f)),
        ("Mecha_Run_L.fbx", new Vector2(-1f, 0f)),
        ("Mecha_Run_R.fbx", new Vector2(1f, 0f)),
    };

    [MenuItem("Tools/Mecha/Import Directional Maneuver Animations")]
    public static void ImportAndWire()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        if (mecha == null)
        {
            throw new InvalidOperationException("找不到 Mecha.asset，路径为 " + MechaAssetPath);
        }

        GameObject samplePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SamplePrefabPath);
        if (samplePrefab == null)
        {
            throw new InvalidOperationException("找不到采样角色预制体，路径为 " + SamplePrefabPath);
        }

        // 先统一配置 20 个 FBX 的 Humanoid 与循环设置。
        Avatar runSourceAvatar = EnsureTPoseSourceAvatar();
        Dictionary<string, AnimationClip> dashClips = ImportGroup(DashFolder, GetFileNames(DashMappings), false, null, false);
        Dictionary<string, AnimationClip> sprintClips = ImportGroup(
            SprintFolder, GetFileNames(SprintMappings), true, null, false, SprintHeightOffsets);
        Dictionary<string, AnimationClip> brakeClips = ImportGroup(BrakeFolder, GetFileNames(BrakeMappings), false, null, false);
        Dictionary<string, AnimationClip> runClips = ImportGroup(RunFolder, GetFileNames(RunMappings), true, runSourceAvatar, true);

        // 写回 Mecha.asset 的冲刺、疾跑混合树、四向奔跑与四向刹停曲线。
        SerializedObject serializedMecha = new SerializedObject(mecha);
        WriteDashClips(serializedMecha, dashClips);
        WriteSprintMixer(serializedMecha, sprintClips);
        WriteRunMixer(serializedMecha, runClips);
        WriteBrakeMotions(serializedMecha, brakeClips, samplePrefab);

        serializedMecha.ApplyModifiedProperties();
        EditorUtility.SetDirty(mecha);
        AssetDatabase.SaveAssets();
        Debug.Log("[MechaDirectionalAnimationImporter] 20 条方向机动动画导入与接线完成。");
    }

    private static Avatar EnsureTPoseSourceAvatar()
    {
        ModelImporter importer = AssetImporter.GetAtPath(TPoseAvatarPath) as ModelImporter;
        if (importer == null)
        {
            throw new InvalidOperationException("找不到纯 T-pose 基准骨架 FBX，路径为 " + TPoseAvatarPath);
        }

        // 确保同比例 T-pose 骨架已导入为 Humanoid Avatar，供循环动作 FBX 复用。
        if (importer.animationType != ModelImporterAnimationType.Human
            || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel
            || importer.importAnimation)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.SaveAndReimport();
        }

        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(TPoseAvatarPath))
        {
            Avatar avatar = asset as Avatar;
            if (avatar != null && avatar.isValid && avatar.isHuman)
            {
                return avatar;
            }
        }

        throw new InvalidOperationException("未能从 T-pose 基准 FBX 加载有效 Humanoid Avatar，路径为 " + TPoseAvatarPath);
    }

    private static Dictionary<string, AnimationClip> ImportGroup(
        string folder,
        IReadOnlyList<string> fileNames,
        bool loopTime,
        Avatar sourceAvatar,
        bool bakeOriginalOrientation,
        IReadOnlyDictionary<string, float> heightOffsets = null)
    {
        Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(fileNames.Count);

        foreach (string fileName in fileNames)
        {
            string assetPath = folder + "/" + fileName;
            float heightOffset = heightOffsets != null && heightOffsets.TryGetValue(fileName, out float offset)
                ? offset
                : 0f;
            ConfigureModelImporter(assetPath, loopTime, sourceAvatar, bakeOriginalOrientation, heightOffset);
            AnimationClip clip = LoadMainClip(assetPath);
            clips[fileName] = clip;
            Debug.Log("[MechaDirectionalAnimationImporter] " + fileName + " length=" + clip.length.ToString("F4") + " loop=" + clip.isLooping);
        }

        return clips;
    }

    private static void ConfigureModelImporter(
        string assetPath,
        bool loopTime,
        Avatar sourceAvatar,
        bool bakeOriginalOrientation,
        float heightOffset = 0f)
    {
        ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer == null)
        {
            throw new InvalidOperationException("找不到 FBX 导入器，路径为 " + assetPath);
        }

        // 设为 Humanoid，按需复用角色 T-pose Avatar 并覆写循环、朝向与高度偏移设置。
        importer.animationType = ModelImporterAnimationType.Human;
        if (sourceAvatar != null)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = sourceAvatar;
        }
        else
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;
        }

        importer.importAnimation = true;

        ModelImporterClipAnimation[] clipAnimations = importer.clipAnimations;
        if (clipAnimations == null || clipAnimations.Length == 0)
        {
            clipAnimations = importer.defaultClipAnimations;
        }

        if (clipAnimations == null || clipAnimations.Length == 0)
        {
            throw new InvalidOperationException("FBX 内没有默认动画剪辑，路径为 " + assetPath);
        }

        for (int index = 0; index < clipAnimations.Length; index++)
        {
            clipAnimations[index].loopTime = loopTime;
            if (bakeOriginalOrientation)
            {
                clipAnimations[index].lockRootRotation = true;
                clipAnimations[index].keepOriginalOrientation = true;
            }

            if (heightOffset != 0f)
            {
                clipAnimations[index].lockRootHeightY = true;
                clipAnimations[index].keepOriginalPositionY = true;
                clipAnimations[index].heightFromFeet = false;
                clipAnimations[index].heightOffset = heightOffset;
            }
        }

        importer.clipAnimations = clipAnimations;
        importer.SaveAndReimport();
    }

    private static AnimationClip LoadMainClip(string assetPath)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        foreach (Object asset in assets)
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip != null && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
            {
                return clip;
            }
        }

        throw new InvalidOperationException("FBX 中未加载到有效 AnimationClip，路径为 " + assetPath);
    }

    private static void WriteDashClips(
        SerializedObject serializedMecha,
        IReadOnlyDictionary<string, AnimationClip> dashClips)
    {
        SerializedProperty dashData = serializedMecha.FindProperty(
            "<ManeuverData>k__BackingField.<DashData>k__BackingField");
        if (dashData == null)
        {
            throw new InvalidOperationException("找不到 DashData 序列化属性。");
        }

        // 八向冲刺全部原速播放。
        foreach ((string fileName, string propertyName) in DashMappings)
        {
            SerializedProperty transition = dashData.FindPropertyRelative(propertyName);
            if (transition == null)
            {
                throw new InvalidOperationException("找不到冲刺过渡属性 " + propertyName);
            }

            transition.FindPropertyRelative("_Clip").objectReferenceValue = dashClips[fileName];
            transition.FindPropertyRelative("_Speed").floatValue = 1f;
            transition.FindPropertyRelative("_FadeDuration").floatValue = 0.08f;
        }
    }

    private static void WriteSprintMixer(
        SerializedObject serializedMecha,
        IReadOnlyDictionary<string, AnimationClip> sprintClips)
    {
        SerializedProperty sprintData = serializedMecha.FindProperty(
            "<ManeuverData>k__BackingField.<SprintData>k__BackingField");
        if (sprintData == null)
        {
            throw new InvalidOperationException("找不到 SprintData 序列化属性。");
        }

        // 保留前向 Animation 兼容并写入四向 Directional 混合树。
        SerializedProperty fallbackAnimation = sprintData.FindPropertyRelative("<Animation>k__BackingField");
        fallbackAnimation.FindPropertyRelative("_Clip").objectReferenceValue = sprintClips["Mecha_Sprint_F.fbx"];
        fallbackAnimation.FindPropertyRelative("_Speed").floatValue = 1f;
        fallbackAnimation.FindPropertyRelative("_FadeDuration").floatValue = 0.15f;

        SerializedProperty mixer = sprintData.FindPropertyRelative("<DirectionalMixer>k__BackingField");
        if (mixer == null)
        {
            throw new InvalidOperationException("找不到 DirectionalMixer 序列化属性。");
        }

        mixer.FindPropertyRelative("_Type").enumValueIndex = (int)MixerTransition2D.MixerType.Directional;
        mixer.FindPropertyRelative("_FadeDuration").floatValue = 0.15f;
        mixer.FindPropertyRelative("_DefaultParameter").vector2Value = Vector2.up;

        SerializedProperty animations = mixer.FindPropertyRelative("_Animations");
        SerializedProperty thresholds = mixer.FindPropertyRelative("_Thresholds");
        animations.arraySize = SprintMappings.Length;
        thresholds.arraySize = SprintMappings.Length;

        for (int index = 0; index < SprintMappings.Length; index++)
        {
            (string fileName, Vector2 threshold) = SprintMappings[index];
            animations.GetArrayElementAtIndex(index).objectReferenceValue = sprintClips[fileName];
            thresholds.GetArrayElementAtIndex(index).vector2Value = threshold;
        }
    }

    private static void WriteRunMixer(
        SerializedObject serializedMecha,
        IReadOnlyDictionary<string, AnimationClip> runClips)
    {
        SerializedProperty runData = serializedMecha.FindProperty(
            "<GroundedData>k__BackingField.<RunData>k__BackingField");
        if (runData == null)
        {
            throw new InvalidOperationException("找不到 RunData 序列化属性。");
        }

        // 保留前向 Animation 兼容并写入四向 Directional 混合树。
        SerializedProperty fallbackAnimation = runData.FindPropertyRelative("<Animation>k__BackingField");
        fallbackAnimation.FindPropertyRelative("_Clip").objectReferenceValue = runClips["Mecha_Run_F.fbx"];
        fallbackAnimation.FindPropertyRelative("_Speed").floatValue = 1f;
        fallbackAnimation.FindPropertyRelative("_FadeDuration").floatValue = 0.15f;

        SerializedProperty mixer = runData.FindPropertyRelative("<DirectionalMixer>k__BackingField");
        if (mixer == null)
        {
            throw new InvalidOperationException("找不到 Run DirectionalMixer 序列化属性。");
        }

        mixer.FindPropertyRelative("_Type").enumValueIndex = (int)MixerTransition2D.MixerType.Directional;
        mixer.FindPropertyRelative("_FadeDuration").floatValue = 0.15f;
        mixer.FindPropertyRelative("_DefaultParameter").vector2Value = Vector2.up;

        SerializedProperty animations = mixer.FindPropertyRelative("_Animations");
        SerializedProperty thresholds = mixer.FindPropertyRelative("_Thresholds");
        animations.arraySize = RunMappings.Length;
        thresholds.arraySize = RunMappings.Length;

        for (int index = 0; index < RunMappings.Length; index++)
        {
            (string fileName, Vector2 threshold) = RunMappings[index];
            animations.GetArrayElementAtIndex(index).objectReferenceValue = runClips[fileName];
            thresholds.GetArrayElementAtIndex(index).vector2Value = threshold;
        }
    }

    private static void WriteBrakeMotions(
        SerializedObject serializedMecha,
        IReadOnlyDictionary<string, AnimationClip> brakeClips,
        GameObject samplePrefab)
    {
        SerializedProperty stopData = serializedMecha.FindProperty("<StopData>k__BackingField");
        if (stopData == null)
        {
            throw new InvalidOperationException("找不到 StopData 序列化属性。");
        }

        GameObject sampleInstance = Object.Instantiate(samplePrefab);
        sampleInstance.hideFlags = HideFlags.HideAndDontSave;

        try
        {
            Animator animator = sampleInstance.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                throw new InvalidOperationException("采样预制体缺少 Animator。");
            }

            animator.applyRootMotion = true;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            sampleInstance.SetActive(true);

            // 按水平位移模长逐条烘焙四向刹停曲线。
            foreach ((string fileName, string propertyName) in BrakeMappings)
            {
                AnimationClip clip = brakeClips[fileName];
                SamplePlanarSpeedCurve(animator, clip, out AnimationCurve speedCurve, out AnimationCurve rotationCurve, out float distance);

                SerializedProperty motionData = stopData.FindPropertyRelative(propertyName);
                if (motionData == null)
                {
                    throw new InvalidOperationException("找不到刹停运动属性 " + propertyName);
                }

                SerializedProperty anim = motionData.FindPropertyRelative("animation");
                anim.FindPropertyRelative("_Clip").objectReferenceValue = clip;
                anim.FindPropertyRelative("_Speed").floatValue = 1f;
                anim.FindPropertyRelative("_FadeDuration").floatValue = 0.1f;

                motionData.FindPropertyRelative("speedCurve").animationCurveValue = speedCurve;
                motionData.FindPropertyRelative("rotationCurve").animationCurveValue = rotationCurve;
                motionData.FindPropertyRelative("bakedDuration").floatValue = clip.length;

                float startSpeed = speedCurve.Evaluate(0f);
                float endSpeed = speedCurve.Evaluate(clip.length);
                Debug.Log(
                    "[MechaDirectionalAnimationImporter] Brake " + fileName
                    + " duration=" + clip.length.ToString("F4")
                    + " startSpeed=" + startSpeed.ToString("F2")
                    + " endSpeed=" + endSpeed.ToString("F2")
                    + " distance=" + distance.ToString("F3"));
            }
        }
        finally
        {
            Object.DestroyImmediate(sampleInstance);
        }
    }

    private static void SamplePlanarSpeedCurve(
        Animator animator,
        AnimationClip clip,
        out AnimationCurve speedCurve,
        out AnimationCurve rotationCurve,
        out float totalDistance)
    {
        float sampleRate = clip.frameRate > 0f ? clip.frameRate : 30f;
        float interval = 1f / sampleRate;
        int fullIntervals = Mathf.FloorToInt(clip.length * sampleRate);
        float endTolerance = interval * 0.001f;

        Transform root = animator.transform;
        root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        List<(float Time, Vector3 Position, Quaternion Rotation)> samples =
            new List<(float, Vector3, Quaternion)>(fullIntervals + 2);

        for (int index = 0; index <= fullIntervals; index++)
        {
            float time = index * interval;
            if (clip.length - time <= endTolerance)
            {
                break;
            }

            clip.SampleAnimation(animator.gameObject, time);
            samples.Add((time, root.position, root.rotation));
        }

        clip.SampleAnimation(animator.gameObject, clip.length);
        samples.Add((clip.length, root.position, root.rotation));

        speedCurve = new AnimationCurve();
        rotationCurve = new AnimationCurve();
        rotationCurve.AddKey(0f, 0f);
        rotationCurve.AddKey(clip.length, 0f);

        List<Keyframe> speedKeys = new List<Keyframe>(samples.Count);
        totalDistance = 0f;

        for (int index = 1; index < samples.Count; index++)
        {
            var previous = samples[index - 1];
            var current = samples[index];
            float deltaTime = current.Time - previous.Time;
            Vector3 worldDelta = current.Position - previous.Position;
            Vector3 localDelta = Quaternion.Inverse(previous.Rotation) * worldDelta;
            float planarDelta = new Vector2(localDelta.x, localDelta.z).magnitude;
            float speed = planarDelta / deltaTime;
            float midpoint = previous.Time + deltaTime * 0.5f;

            totalDistance += planarDelta;
            speedKeys.Add(new Keyframe(midpoint, speed));
        }

        speedCurve.AddKey(0f, speedKeys[0].value);
        foreach (Keyframe key in speedKeys)
        {
            speedCurve.AddKey(key);
        }

        speedCurve.AddKey(clip.length, speedKeys[speedKeys.Count - 1].value);
        SetLinearTangents(speedCurve);
        SetLinearTangents(rotationCurve);
    }

    private static void SetLinearTangents(AnimationCurve curve)
    {
        for (int index = 0; index < curve.length; index++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, index, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyRightTangentMode(curve, index, AnimationUtility.TangentMode.Linear);
        }
    }

    private static List<string> GetFileNames<T>((string FileName, T Value)[] mappings)
    {
        List<string> names = new List<string>(mappings.Length);
        foreach (var mapping in mappings)
        {
            names.Add(mapping.FileName);
        }

        return names;
    }
}
