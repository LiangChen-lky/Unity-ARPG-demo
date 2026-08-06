using System;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class AnimationMotionDataTests
{
    [Test]
    public void MotionDataIsEmbeddedSerializableData()
    {
        Assert.That(typeof(AnimationMotionData).IsDefined(typeof(SerializableAttribute), false), Is.True);
        Assert.That(typeof(ScriptableObject).IsAssignableFrom(typeof(AnimationMotionData)), Is.False);
    }

    [Test]
    public void ComboConfigCreatesMotionDataAndExposesStableSerializedFields()
    {
        ComboConfig comboConfig = ScriptableObject.CreateInstance<ComboConfig>();
        SerializedObject serializedCombo = new SerializedObject(comboConfig);
        SerializedProperty motionData = serializedCombo.FindProperty("motionData");

        Assert.That(comboConfig.MotionData, Is.Not.Null);
        Assert.That(comboConfig.MotionData.SpeedCurve, Is.Not.Null);
        Assert.That(comboConfig.MotionData.RotationCurve, Is.Not.Null);
        Assert.That(motionData, Is.Not.Null);
        SerializedProperty animation = motionData.FindPropertyRelative("animation");
        Assert.That(animation, Is.Not.Null);
        Assert.That(
            animation.FindPropertyRelative(ClipTransition.ClipFieldName),
            Is.Not.Null);
        // 独立 Clip 字段必须彻底移除，避免重新出现动画双来源。
        Assert.That(motionData.FindPropertyRelative("clip"), Is.Null);
        Assert.That(motionData.FindPropertyRelative("speedCurve"), Is.Not.Null);
        Assert.That(motionData.FindPropertyRelative("rotationCurve"), Is.Not.Null);
        Assert.That(motionData.FindPropertyRelative("bakedDuration"), Is.Not.Null);

        UnityEngine.Object.DestroyImmediate(comboConfig);
    }

    [Test]
    public void StopDataCreatesIndependentMotionDataForEveryStopLevel()
    {
        PlayerStopData stopData = new PlayerStopData();

        Assert.That(stopData.LightMotionData, Is.Not.Null);
        Assert.That(stopData.MediumMotionData, Is.Not.Null);
        Assert.That(stopData.HardMotionData, Is.Not.Null);
        Assert.That(stopData.LightMotionData.Animation, Is.Not.Null);
        Assert.That(stopData.MediumMotionData.Animation, Is.Not.Null);
        Assert.That(stopData.HardMotionData.Animation, Is.Not.Null);
        Assert.That(stopData.LightMotionData, Is.Not.SameAs(stopData.MediumMotionData));
        Assert.That(stopData.MediumMotionData, Is.Not.SameAs(stopData.HardMotionData));
    }

    [Test]
    public void ExistingPlayerAndComboAssetsCreateEmbeddedMotionData()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");
        ComboList comboList = AssetDatabase.LoadAssetAtPath<ComboList>(
            "Assets/ScriptableObjects/Characters/Player/CombatSO/AM_ComboList.asset");

        Assert.That(playerData, Is.Not.Null);
        Assert.That(playerData.GroundedData.StopData.LightMotionData, Is.Not.Null);
        Assert.That(playerData.GroundedData.StopData.MediumMotionData, Is.Not.Null);
        Assert.That(playerData.GroundedData.StopData.HardMotionData, Is.Not.Null);
        Assert.That(comboList, Is.Not.Null);

        // 旧连招资产没有运动字段时，也必须由字段初始化器补出可供烘焙器写入的实例。
        foreach (ComboConfig comboConfig in comboList.ComboConfigs)
        {
            Assert.That(comboConfig.MotionData, Is.Not.Null, comboConfig.name);
        }
    }

    [Test]
    public void ExistingPlayerUsesSingleDashTransition()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");
        PlayerDashData dashData = playerData.GroundedData.DashData;

        // 非锁定冲刺只保留一段动画：冲刺时角色会转向冲刺方向，单段前向 Clip 已足够，
        // 方向化表现是锁定闪避的职责，不再由 Dash 承担。
        Assert.That(dashData.Animation, Is.Not.Null);
        Assert.That(dashData.Animation.Clip, Is.Not.Null);
    }

    [Test]
    public void ExistingPlayerConfiguresAllDodgeDirections()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");
        PlayerDodgeData dodgeData = playerData.GroundedData.DodgeData;

        Assert.That(dodgeData, Is.Not.Null);

        // 缺某个方向要闪到那个方向才会炸（Animancer 播空 Clip 时抛），
        // 这里在 EditMode 一次性覆盖八个方向，不必进 PlayMode 逐个试。
        ClipTransition[] transitions = new ClipTransition[PlayerDodgeData.DirectionCount];
        for (int index = 0; index < PlayerDodgeData.DirectionCount; index++)
        {
            transitions[index] = dodgeData.GetAnimation(index);

            Assert.That(transitions[index], Is.Not.Null, $"闪避方向 {index}");
            Assert.That(transitions[index].Clip, Is.Not.Null, $"闪避方向 {index}");
        }

        // 八个方向必须是各自独立的 Transition，否则调整某一方向的淡入时长会波及其他方向。
        Assert.That(transitions, Is.Unique);
    }

    [Test]
    public void ExistingPlayerBakesSharedDodgeMotionCurve()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");
        AnimationMotionData motionData = playerData.GroundedData.DodgeData.MotionData;

        Assert.That(motionData, Is.Not.Null);
        // 烘焙源必须已配置：八个方向共用这一条曲线，缺了它闪避就完全没有位移。
        Assert.That(motionData.Clip, Is.Not.Null);
        Assert.That(motionData.BakedDuration, Is.GreaterThan(0f), "闪避位移曲线尚未烘焙");
        Assert.That(motionData.SpeedCurve.length, Is.GreaterThan(0), "闪避位移曲线尚未烘焙");
    }

    [Test]
    public void ExistingPlayerUsesJumpAndFallTransitions()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");
        PlayerAirborneData airborneData = playerData.AirborneData;

        Assert.That(airborneData.JumpData.Animation, Is.Not.Null);
        Assert.That(airborneData.FallData.Animation, Is.Not.Null);
        // 空中状态的动画来源必须归属于各自数据，避免继续依赖 Animator State 名称。
        Assert.That(
            AssetDatabase.GetAssetPath(airborneData.JumpData.Animation.Clip),
            Is.EqualTo("Assets/Animations/Characters/Player/Clip/Movement/Airborne/Jump.anim"));
        Assert.That(
            AssetDatabase.GetAssetPath(airborneData.FallData.Animation.Clip),
            Is.EqualTo("Assets/Animations/Characters/Player/Clip/Movement/Airborne/Fall.anim"));
    }

    [Test]
    public void ExistingPlayerUsesLandingAndRollTransitions()
    {
        PlayerSO playerData = AssetDatabase.LoadAssetAtPath<PlayerSO>(
            "Assets/ScriptableObjects/Characters/Player/Player.asset");
        PlayerGroundedData groundedData = playerData.GroundedData;

        Assert.That(groundedData.LandingData, Is.Not.Null);
        Assert.That(groundedData.LandingData.LightAnimation, Is.Not.Null);
        Assert.That(groundedData.LandingData.HardAnimation, Is.Not.Null);
        Assert.That(groundedData.RollData.Animation, Is.Not.Null);
        // 落地与翻滚的动画来源必须归属于各自数据，避免继续依赖 Animator State 名称。
        // 事件时间由手动调整，这里只校验 Clip 指向，不做时间断言。
        Assert.That(
            AssetDatabase.GetAssetPath(groundedData.LandingData.LightAnimation.Clip),
            Is.EqualTo("Assets/Animations/Characters/Player/Clip/Movement/Grounded/Landing/LightLand.anim"));
        Assert.That(
            AssetDatabase.GetAssetPath(groundedData.LandingData.HardAnimation.Clip),
            Is.EqualTo("Assets/Animations/Characters/Player/Clip/Movement/Grounded/Landing/HardLand.anim"));
        Assert.That(
            AssetDatabase.GetAssetPath(groundedData.RollData.Animation.Clip),
            Is.EqualTo("Assets/Animations/Characters/Player/Clip/Movement/Grounded/Landing/Roll.anim"));
    }

    [Test]
    public void SerializedMotionDataCanBeReadThroughPublicAccessors()
    {
        ComboConfig comboConfig = ScriptableObject.CreateInstance<ComboConfig>();
        AnimationClip clip = BuildClip();
        SerializedObject serializedCombo = new SerializedObject(comboConfig);
        SerializedProperty motionData = serializedCombo.FindProperty("motionData");

        // 模拟后续烘焙器通过 SerializedProperty 写入离线结果。
        motionData
            .FindPropertyRelative("animation")
            .FindPropertyRelative(ClipTransition.ClipFieldName)
            .objectReferenceValue = clip;
        motionData.FindPropertyRelative("speedCurve").animationCurveValue =
            AnimationCurve.Linear(0f, 0f, 1f, 2f);
        motionData.FindPropertyRelative("rotationCurve").animationCurveValue =
            AnimationCurve.Linear(0f, 0f, 1f, 90f);
        motionData.FindPropertyRelative("bakedDuration").floatValue = 1f;
        serializedCombo.ApplyModifiedPropertiesWithoutUndo();

        Assert.That(comboConfig.MotionData.Clip, Is.SameAs(clip));
        Assert.That(comboConfig.MotionData.Animation.Clip, Is.SameAs(clip));
        Assert.That(comboConfig.MotionData.SpeedCurve.Evaluate(1f), Is.EqualTo(2f).Within(0.001f));
        Assert.That(comboConfig.MotionData.RotationCurve.Evaluate(1f), Is.EqualTo(90f).Within(0.001f));
        Assert.That(comboConfig.MotionData.BakedDuration, Is.EqualTo(1f));

        UnityEngine.Object.DestroyImmediate(clip);
        UnityEngine.Object.DestroyImmediate(comboConfig);
    }

    private static AnimationClip BuildClip()
    {
        AnimationClip clip = new AnimationClip { frameRate = 30f };
        clip.SetCurve(
            string.Empty,
            typeof(Transform),
            "localPosition.x",
            AnimationCurve.Linear(0f, 0f, 1f, 0f));
        return clip;
    }
}
