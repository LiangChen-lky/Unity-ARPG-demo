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
/// 验证第一阶段 L0 扇区与配置关系，确保非前向输入不会误入实验状态。
/// </summary>
public class PlayerRunStartDataTests
{
    private RunStartDataTestOwner owner;
    private AnimationClip clip;

    [SetUp]
    public void SetUp()
    {
        owner = ScriptableObject.CreateInstance<RunStartDataTestOwner>();
        clip = new AnimationClip();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(clip);
        UnityEngine.Object.DestroyImmediate(owner);
    }

    [TestCase(0f, 1f, true)]
    [TestCase(0.41421357f, 1f, true)]
    [TestCase(-0.41421357f, 1f, true)]
    [TestCase(1f, 0f, false)]
    [TestCase(0f, -1f, false)]
    [TestCase(0f, 0f, false)]
    public void IsForwardDirectionUsesOnlyL0Sector(float x, float y, bool expected)
    {
        Assert.That(
            PlayerRunStartData.IsForwardDirection(new Vector2(x, y)),
            Is.EqualTo(expected));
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
    public void PlayerAssetContainsValidBakedRunStartData()
    {
        PlayerSO player = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");

        Assert.That(player, Is.Not.Null);
        Assert.That(() => player.GroundedData.RunStartData.Validate(), Throws.Nothing);
        Assert.That(
            player.GroundedData.RunStartData.MotionData.Clip.name,
            Is.EqualTo("Mvm_Jog_Start_L0"));
    }

    private void ConfigureData(
        float bakedDuration,
        float motionControlEndTime,
        float velocityBlendDuration)
    {
        SerializedObject serializedOwner = new SerializedObject(owner);
        SerializedProperty data = serializedOwner.FindProperty("data");
        SerializedProperty motionData =
            data.FindPropertyRelative("<MotionData>k__BackingField");
        SerializedProperty animation = motionData.FindPropertyRelative("animation");
        animation.FindPropertyRelative(ClipTransition.ClipFieldName).objectReferenceValue = clip;
        motionData.FindPropertyRelative("speedCurve").animationCurveValue =
            AnimationCurve.Constant(0f, bakedDuration, 1f);
        motionData.FindPropertyRelative("rotationCurve").animationCurveValue =
            AnimationCurve.Constant(0f, bakedDuration, 0f);
        motionData.FindPropertyRelative("bakedDuration").floatValue = bakedDuration;
        data.FindPropertyRelative("<MotionControlEndTime>k__BackingField").floatValue =
            motionControlEndTime;
        data.FindPropertyRelative("<VelocityBlendDuration>k__BackingField").floatValue =
            velocityBlendDuration;
        serializedOwner.ApplyModifiedPropertiesWithoutUndo();
    }
}
