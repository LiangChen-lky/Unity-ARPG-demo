using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public class MechaFiringTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";

    [Test]
    public void FiringClipIsConfigured()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);
        Assert.That(mecha.FiringData, Is.Not.Null);

        ClipTransition animation = mecha.FiringData.Animation;
        Assert.That(animation, Is.Not.Null);
        Assert.That(animation.Clip, Is.Not.Null, "开火剪辑缺失：开火会直接抛异常。");
        Assert.That(animation.Clip.length, Is.GreaterThan(0f), "剪辑时长决定冷却，必须为正。");
    }

    [Test]
    public void UpperBodyMaskIsConfiguredAndExcludesLegs()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        AvatarMask mask = mecha.FiringData.UpperBodyMask;
        Assert.That(mask, Is.Not.Null, "没有指定上半身遮罩，开火会覆盖移动动画的腿部。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm), Is.True);
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg), Is.False, "腿部必须被遮罩排除。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg), Is.False, "腿部必须被遮罩排除。");
        Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Root), Is.False, "Root 必须被遮罩排除。");
    }

    [Test]
    public void AimParametersAreConfigured()
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath);
        Assert.That(mecha, Is.Not.Null);

        Assert.That(mecha.FiringData.AimDistance, Is.GreaterThan(1f), "瞄准距离太近会让躯干转角被放大，观感会抖。");
        Assert.That(
            mecha.FiringData.TwistLimits.x,
            Is.LessThan(mecha.FiringData.TwistLimits.y),
            "限幅下界必须小于上界。");
        Assert.That(
            mecha.FiringData.AimAxis,
            Is.EqualTo(MultiAimConstraintData.Axis.X_NEG),
            "Aim Axis 应取躯干左侧。");
        Assert.That(mecha.FiringData.HandTargetDistance, Is.GreaterThan(0f), "手臂 IK 目标距离必须为正。");
    }

    [TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab")]
    [TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab")]
    [TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab")]
    public void CharacterModelIsHumanoidWithSpine(string prefabPath)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Assert.That(prefab, Is.Not.Null, "找不到角色预制件：" + prefabPath);

        Animator animator = prefab.GetComponentInChildren<Animator>(true);
        Assert.That(animator, Is.Not.Null, "预制件上没有 Animator。");
        Assert.That(animator.avatar, Is.Not.Null, "Animator 没有指定 Avatar。");
        Assert.That(animator.avatar.isHuman, Is.True, "Avatar 不是 Humanoid。");
        Assert.That(animator.avatar.isValid, Is.True, "Avatar 无效，必填骨没有映射全。");

        bool spineMapped = false;
        foreach (HumanBone bone in animator.avatar.humanDescription.human)
        {
            if (bone.humanName == "Spine" && !string.IsNullOrEmpty(bone.boneName))
            {
                spineMapped = true;
                break;
            }
        }

        Assert.That(spineMapped, Is.True, "Avatar 没有映射 Spine，瞄准方向取不到。");
    }
}
