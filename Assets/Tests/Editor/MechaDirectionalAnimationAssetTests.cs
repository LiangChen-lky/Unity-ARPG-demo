using System;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class MechaDirectionalAnimationAssetTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
    private const string EnemyMechaAssetPath = "Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset";

    [TestCase(MechaAssetPath)]
    [TestCase(EnemyMechaAssetPath)]
    public void DashData_AllEightOctantsHaveNonLoopingClipsHostingBothRamps(string assetPath)
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
        Assert.That(mecha, Is.Not.Null);

        MechaDashData dashData = mecha.ManeuverData.DashData;
        float requiredDuration = dashData.AccelDuration + dashData.DecelDuration;

        foreach (MechaOctant octant in Enum.GetValues(typeof(MechaOctant)))
        {
            ClipTransition transition = dashData.GetAnimation(octant);
            Assert.That(transition, Is.Not.Null, "Dash transition missing for " + octant);
            Assert.That(transition.Clip, Is.Not.Null, "Dash clip missing for " + octant);
            Assert.That(transition.Clip.isLooping, Is.False, "Dash clip should not loop for " + octant);
            Assert.That(transition.Speed, Is.EqualTo(1f).Within(1e-4f), "Dash clip should play at 1x speed for " + octant);
            Assert.That(
                requiredDuration,
                Is.LessThanOrEqualTo(transition.Clip.length),
                "Dash clip too short for ramps on " + octant);
        }
    }

    [TestCase(MechaAssetPath)]
    [TestCase(EnemyMechaAssetPath)]
    public void SprintData_DirectionalMixerHasFourLoopingClipsAndThresholds(string assetPath)
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
        Assert.That(mecha, Is.Not.Null);

        MixerTransition2D mixer = mecha.ManeuverData.SprintData.DirectionalMixer;
        Assert.That(mixer, Is.Not.Null);
        Assert.That(mixer.Type, Is.EqualTo(MixerTransition2D.MixerType.Directional));
        Assert.That(mixer.Animations, Is.Not.Null);
        Assert.That(mixer.Animations.Length, Is.EqualTo(4));
        Assert.That(mixer.Thresholds, Is.Not.Null);
        Assert.That(mixer.Thresholds.Length, Is.EqualTo(4));

        for (int index = 0; index < mixer.Animations.Length; index++)
        {
            AnimationClip clip = mixer.Animations[index] as AnimationClip;
            Assert.That(clip, Is.Not.Null, "Sprint mixer clip missing at index " + index);
            Assert.That(clip.isLooping, Is.True, "Sprint clip must loop at index " + index);
        }
    }

    [TestCase(MechaAssetPath)]
    [TestCase(EnemyMechaAssetPath)]
    public void RunData_DirectionalMixerHasFourLoopingClipsAndThresholds(string assetPath)
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
        Assert.That(mecha, Is.Not.Null);

        MixerTransition2D mixer = mecha.GroundedData.RunData.DirectionalMixer;
        Assert.That(mixer, Is.Not.Null);
        Assert.That(mixer.Type, Is.EqualTo(MixerTransition2D.MixerType.Directional));
        Assert.That(mixer.Animations, Is.Not.Null);
        Assert.That(mixer.Animations.Length, Is.EqualTo(4));
        Assert.That(mixer.Thresholds, Is.Not.Null);
        Assert.That(mixer.Thresholds.Length, Is.EqualTo(4));

        for (int index = 0; index < mixer.Animations.Length; index++)
        {
            AnimationClip clip = mixer.Animations[index] as AnimationClip;
            Assert.That(clip, Is.Not.Null, "Run mixer clip missing at index " + index);
            Assert.That(clip.isLooping, Is.True, "Run clip must loop at index " + index);
        }
    }

    [TestCase(MechaAssetPath)]
    [TestCase(EnemyMechaAssetPath)]
    public void StopData_AllFourQuadrantsHaveNonLoopingClipsAndBakedPositiveSpeedCurves(string assetPath)
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
        Assert.That(mecha, Is.Not.Null);

        MechaStopData stopData = mecha.StopData;

        foreach (MechaQuadrant quadrant in Enum.GetValues(typeof(MechaQuadrant)))
        {
            AnimationMotionData motion = stopData.GetManeuverMotion(quadrant);
            Assert.That(motion, Is.Not.Null, "Brake motion missing for " + quadrant);
            Assert.That(motion.Animation, Is.Not.Null, "Brake transition missing for " + quadrant);
            Assert.That(motion.Animation.Clip, Is.Not.Null, "Brake clip missing for " + quadrant);
            Assert.That(motion.Animation.Clip.isLooping, Is.False, "Brake clip should not loop for " + quadrant);
            Assert.That(motion.BakedDuration, Is.GreaterThan(0f), "Brake BakedDuration missing for " + quadrant);
            Assert.That(motion.SpeedCurve, Is.Not.Null);
            Assert.That(motion.SpeedCurve.length, Is.GreaterThanOrEqualTo(2));
            Assert.That(motion.SpeedCurve.Evaluate(0f), Is.GreaterThan(1f), "Brake start speed should be positive for " + quadrant);
            Assert.That(
                motion.SpeedCurve.Evaluate(motion.BakedDuration),
                Is.LessThan(motion.SpeedCurve.Evaluate(0f)),
                "Brake curve should decelerate for " + quadrant);
        }
    }
}
