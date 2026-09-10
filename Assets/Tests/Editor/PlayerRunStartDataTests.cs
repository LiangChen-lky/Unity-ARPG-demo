using System;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

internal sealed class RunStartDataTestOwner : ScriptableObject
{
    [SerializeField] private PlayerRunStartData data = new PlayerRunStartData();

    public PlayerRunStartData Data => data;
}

/// <summary>
/// 验证 Run 起步八向数据配置关系：Validate 全量校验、GetDirectionData 越界保护，
/// 以及 Player.asset 中 8 向动画与分桶索引的对应关系。
/// </summary>
public class PlayerRunStartDataTests
{
    // 分桶索引 → 期望动画名的成对映射，钉死 DirectionData 声明顺序（与 Task 2 映射表一致）。
    private static readonly string[] ExpectedClipNames =
    {
        "Mvm_Jog_Start_L0",
        "Mvm_Jog_Start_R45",
        "Mvm_Jog_Start_R90",
        "Mvm_Jog_Start_R135",
        "Mvm_Jog_Start_L180",
        "Mvm_Jog_Start_L135",
        "Mvm_Jog_Start_L90",
        "Mvm_Jog_Start_L45",
    };

    // 各方向起步动画结束时的着地脚（BBB MotionClipData.EndPhase 同构，true=右足）：
    // 资产序 Fwd/Back/Left/Right/FwdLeft/FwdRight/BackLeft/BackRight = 1,1,1,0,1,0,1,0，
    // 映射到本数组序（L0,R45,R90,R135,L180,L135,L90,L45）= 1,0,0,0,1,1,1,1。
    private static readonly bool[] ExpectedEndsOnRightFoot =
    {
        true,   // L0
        false,  // R45
        false,  // R90
        false,  // R135
        true,   // L180
        true,   // L135
        true,   // L90
        true,   // L45
    };

    private RunStartDataTestOwner owner;
    private AnimationClip[] clips;

    [SetUp]
    public void SetUp()
    {
        owner = ScriptableObject.CreateInstance<RunStartDataTestOwner>();
        clips = new AnimationClip[PlayerRunStartData.DirectionCount];

        for (int i = 0; i < clips.Length; i++)
        {
            clips[i] = new AnimationClip();
        }
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = 0; i < clips.Length; i++)
        {
            UnityEngine.Object.DestroyImmediate(clips[i]);
        }

        UnityEngine.Object.DestroyImmediate(owner);
    }

    [Test]
    public void ValidateAcceptsBakedMotionAndInternalControlTime()
    {
        ConfigureData(1.4f, 0.75f, 0.15f);

        Assert.That(() => owner.Data.Validate(), Throws.Nothing);
    }

    [Test]
    public void ValidateAcceptsImmediateInputControl()
    {
        ConfigureData(1.4f, 0f, 0.15f);

        Assert.That(() => owner.Data.Validate(), Throws.Nothing);
    }

    [Test]
    public void ValidateRejectsControlTimeAtBakedDuration()
    {
        ConfigureData(1.4f, 1.4f, 0.15f);

        Assert.That(owner.Data.Validate, Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void ValidateRejectsNonPositiveBlendDuration()
    {
        ConfigureData(1.4f, 0.75f, 0f);

        Assert.That(owner.Data.Validate, Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void ValidateRejectsDirectionCountOtherThanEight()
    {
        ConfigureData(1.4f, 0.75f, 0.15f);
        SetDirectionCount(7);

        Assert.That(owner.Data.Validate, Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void ValidateRejectsDirectionWithEmptyClip()
    {
        ConfigureData(1.4f, 0.75f, 0.15f);
        SetClip(3, null);

        Assert.That(owner.Data.Validate, Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void ValidateRejectsUnbakedDirection()
    {
        ConfigureData(1.4f, 0.75f, 0.15f);
        SetBakedDuration(5, 0f);

        Assert.That(owner.Data.Validate, Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void GetDirectionDataReturnsDirectionInDeclarationOrder()
    {
        ConfigureData(1.4f, 0.75f, 0.15f);

        for (int i = 0; i < clips.Length; i++)
        {
            Assert.That(owner.Data.GetDirectionData(i).MotionData.Clip, Is.SameAs(clips[i]));
        }
    }

    [Test]
    public void GetDirectionDataThrowsOnNegativeIndex()
    {
        Assert.That(
            () => owner.Data.GetDirectionData(-1),
            Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void GetDirectionDataThrowsOnOutOfRangeIndex()
    {
        Assert.That(
            () => owner.Data.GetDirectionData(PlayerRunStartData.DirectionCount),
            Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void PlayerAssetContainsValidBakedRunStartData()
    {
        PlayerSO player = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");

        Assert.That(player, Is.Not.Null);
        Assert.That(() => player.GroundedData.RunStartData.Validate(), Throws.Nothing);

        PlayerRunStartData runStartData = player.GroundedData.RunStartData;

        for (int i = 0; i < ExpectedClipNames.Length; i++)
        {
            PlayerRunStartDirectionData direction = runStartData.GetDirectionData(i);

            Assert.That(
                direction.MotionData.Clip.name,
                Does.Contain(ExpectedClipNames[i]),
                $"方向索引 {i} 的动画应为 {ExpectedClipNames[i]}（钉死 DirectionData 声明顺序）");
            Assert.That(
                direction.MotionControlEndTime,
                Is.LessThan(direction.MotionData.BakedDuration),
                $"方向索引 {i} 的交权点必须位于烘焙时长内");
            Assert.That(
                direction.EndsOnRightFoot,
                Is.EqualTo(ExpectedEndsOnRightFoot[i]),
                $"方向索引 {i} 的结束脚相应为 {(ExpectedEndsOnRightFoot[i] ? "右足" : "左足")}（钉死 BBB EndPhase 映射）");
        }

        Assert.That(runStartData.VelocityBlendDuration, Is.EqualTo(0.15f));

        // 起步交权按结束脚相选左右足循环：RightFootAnimation 为右足，LeftFootAnimation 为左足，两者都已配。
        Assert.That(player.GroundedData.RunData.RightFootAnimation, Is.Not.Null);
        Assert.That(player.GroundedData.RunData.RightFootAnimation.Clip, Is.Not.Null);
        Assert.That(player.GroundedData.RunData.RightFootAnimation.Clip.name, Does.Contain("Mvm_Jog_Rfoot"));
        Assert.That(player.GroundedData.RunData.LeftFootAnimation, Is.Not.Null);
        Assert.That(player.GroundedData.RunData.LeftFootAnimation.Clip, Is.Not.Null);
        Assert.That(player.GroundedData.RunData.LeftFootAnimation.Clip.name, Does.Contain("Mvm_Jog_Lfoot"));
    }

    private void ConfigureData(
        float bakedDuration,
        float motionControlEndTime,
        float velocityBlendDuration)
    {
        SerializedObject serializedOwner = new SerializedObject(owner);
        SerializedProperty data = serializedOwner.FindProperty("data");
        SerializedProperty directionData = data.FindPropertyRelative("<DirectionData>k__BackingField");

        for (int i = 0; i < directionData.arraySize; i++)
        {
            SetDirectionCore(directionData.GetArrayElementAtIndex(i), i, bakedDuration, motionControlEndTime);
        }

        data.FindPropertyRelative("<VelocityBlendDuration>k__BackingField").floatValue = velocityBlendDuration;
        serializedOwner.ApplyModifiedPropertiesWithoutUndo();
    }

    private void SetDirectionCore(
        SerializedProperty direction,
        int index,
        float bakedDuration,
        float motionControlEndTime)
    {
        SerializedProperty motionData = direction.FindPropertyRelative("<MotionData>k__BackingField");
        SerializedProperty animation = motionData.FindPropertyRelative("animation");
        animation.FindPropertyRelative(ClipTransition.ClipFieldName).objectReferenceValue = clips[index];
        motionData.FindPropertyRelative("speedCurve").animationCurveValue =
            AnimationCurve.Constant(0f, bakedDuration, 1f);
        motionData.FindPropertyRelative("rotationCurve").animationCurveValue =
            AnimationCurve.Constant(0f, bakedDuration, 0f);
        motionData.FindPropertyRelative("bakedDuration").floatValue = bakedDuration;
        direction.FindPropertyRelative("<MotionControlEndTime>k__BackingField").floatValue = motionControlEndTime;
    }

    private void SetDirectionCount(int count)
    {
        SerializedObject serializedOwner = new SerializedObject(owner);
        serializedOwner.FindProperty("data")
            .FindPropertyRelative("<DirectionData>k__BackingField").arraySize = count;
        serializedOwner.ApplyModifiedPropertiesWithoutUndo();
    }

    private void SetClip(int index, AnimationClip clip)
    {
        SerializedObject serializedOwner = new SerializedObject(owner);
        SerializedProperty animation = serializedOwner.FindProperty("data")
            .FindPropertyRelative("<DirectionData>k__BackingField")
            .GetArrayElementAtIndex(index)
            .FindPropertyRelative("<MotionData>k__BackingField")
            .FindPropertyRelative("animation");
        animation.FindPropertyRelative(ClipTransition.ClipFieldName).objectReferenceValue = clip;
        serializedOwner.ApplyModifiedPropertiesWithoutUndo();
    }

    private void SetBakedDuration(int index, float bakedDuration)
    {
        SerializedObject serializedOwner = new SerializedObject(owner);
        serializedOwner.FindProperty("data")
            .FindPropertyRelative("<DirectionData>k__BackingField")
            .GetArrayElementAtIndex(index)
            .FindPropertyRelative("<MotionData>k__BackingField")
            .FindPropertyRelative("bakedDuration").floatValue = bakedDuration;
        serializedOwner.ApplyModifiedPropertiesWithoutUndo();
    }
}
