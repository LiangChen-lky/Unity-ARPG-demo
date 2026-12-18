using System.IO;
using System.Linq;
using System.Reflection;
using Animancer;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MechaFiringTests
{
    private const string MechaAssetPath = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
    private const string FiringClipAssetPath = "Assets/Animations/Characters/Mecha/Mecha_Shoot_R.fbx";
    private const string FiringClipGuid = "d16c8feaefa6de9468e81e4b255a0028";
    private const float Tolerance = 1e-4f;
    private const string EnemyAssetPath = "Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset";
    private const string SandboxScenePath = "Assets/Scenes/MechaSandbox.unity";
    private const string AimScriptPath = "Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs";

    [TestCase(MechaAssetPath)]
    [TestCase("Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset")]
    public void FiringAssetUsesRightHandClip(string assetPath)
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
        Assert.That(mecha, Is.Not.Null);
        Assert.That(mecha.FiringData, Is.Not.Null);

        SerializedProperty animation = GetFiringAnimation(mecha);
        ClipTransition transition = mecha.FiringData.Animation;
        Assert.That(transition.Clip, Is.Not.Null, "开火剪辑缺失：开火会直接抛异常。");
        Assert.That(transition.Clip.name, Is.EqualTo("Mecha_Shoot_R"));
        Assert.That(AssetDatabase.GetAssetPath(transition.Clip), Is.EqualTo(FiringClipAssetPath));
        Assert.That(AssetDatabase.AssetPathToGUID(FiringClipAssetPath), Is.EqualTo(FiringClipGuid));
        Assert.That(animation.FindPropertyRelative(ClipTransition.ClipFieldName).objectReferenceValue, Is.SameAs(transition.Clip));
        Assert.That(transition.Clip.length, Is.EqualTo(0.5f).Within(Tolerance), "剪辑时长决定冷却。");
        Assert.That(transition.Clip.isLooping, Is.False);
        Assert.That(transition.FadeDuration, Is.EqualTo(0.05f).Within(Tolerance));
        Assert.That(animation.FindPropertyRelative("_FadeDuration").floatValue, Is.EqualTo(0.05f).Within(Tolerance));
        Assert.That(animation.FindPropertyRelative("_Speed").floatValue, Is.EqualTo(1f).Within(Tolerance));
        Assert.That(float.IsNaN(animation.FindPropertyRelative("_NormalizedStartTime").floatValue), Is.True);

        string yaml = File.ReadAllText(assetPath).Replace("\r\n", "\n");
        Assert.That(yaml, Does.Not.Contain("<AimAxis>k__BackingField"));
        Assert.That(yaml, Does.Not.Contain("<HandTargetDistance>k__BackingField"));
        Assert.That(yaml, Does.Contain("<HandReachRatio>k__BackingField: 0.9\n"));
        Assert.That(yaml, Does.Contain("_FadeDuration: 0.05\n"));
        Assert.That(yaml, Does.Contain("_Speed: 1\n"));
        Assert.That(yaml, Does.Contain("_NormalizedStartTime: NaN\n"));
        Assert.That(yaml, Does.Contain("guid: " + FiringClipGuid));
        Assert.That(animation.FindPropertyRelative(ClipTransition.ClipFieldName).objectReferenceValue, Is.SameAs(transition.Clip));
        Assert.That(yaml, Does.Contain("<ShootTime>k__BackingField: 0.35\n"));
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

    [TestCase(MechaAssetPath)]
    [TestCase("Assets/ScriptableObjects/Characters/Enemy/Enemy_Mecha.asset")]
    public void AimParametersAreConfigured(string assetPath)
    {
        MechaSO mecha = AssetDatabase.LoadAssetAtPath<MechaSO>(assetPath);
        Assert.That(mecha, Is.Not.Null);

        Assert.That(mecha.FiringData.AimDistance, Is.EqualTo(10f).Within(Tolerance), "瞄准距离太近会让躯干转角被放大，观感会抖。");
        Assert.That(mecha.FiringData.TwistLimits.x, Is.EqualTo(-90f).Within(Tolerance), "限幅下界必须小于上界。");
        Assert.That(mecha.FiringData.TwistLimits.y, Is.EqualTo(90f).Within(Tolerance), "限幅下界必须小于上界。");
        Assert.That(mecha.FiringData.HandReachRatio, Is.EqualTo(0.90f).Within(Tolerance));
        Assert.That(mecha.FiringData.ShootTime, Is.EqualTo(0.35f).Within(Tolerance));
        Assert.That(mecha.FiringData.ShootTime, Is.InRange(0f, 0.99f));
    }

    [Test]
    public void FiringDataDefaultsAreConfigured()
    {
        MechaFiringData data = new MechaFiringData();
        Assert.That(data.HandReachRatio, Is.EqualTo(0.90f).Within(Tolerance));
        Assert.That(data.ShootTime, Is.EqualTo(0.35f).Within(Tolerance));
        Assert.That(data.AimDistance, Is.EqualTo(10f).Within(Tolerance));
        Assert.That(data.TwistLimits.x, Is.EqualTo(-90f).Within(Tolerance));
        Assert.That(data.TwistLimits.y, Is.EqualTo(90f).Within(Tolerance));

        FieldInfo handReachField = typeof(MechaFiringData).GetField("<HandReachRatio>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(handReachField, Is.Not.Null);
        UnityEngine.RangeAttribute range = (UnityEngine.RangeAttribute)System.Attribute.GetCustomAttribute(handReachField, typeof(UnityEngine.RangeAttribute));
        Assert.That(range, Is.Not.Null);
        Assert.That(range.min, Is.EqualTo(0.5f).Within(Tolerance));
        Assert.That(range.max, Is.EqualTo(0.98f).Within(Tolerance));
        Assert.That(typeof(MechaFiringData).GetProperty("AimAxis"), Is.Null);
        Assert.That(typeof(MechaFiringData).GetProperty("HandTargetDistance"), Is.Null);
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


    [TestCase("Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab")]
    [TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab")]
    [TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab")]
    [TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab")]
    [TestCase("Assets/Prefabs/Characters/Players/Cian.prefab")]
    [TestCase("Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab")]
    public void CharacterModelHasRightArmChain(string prefabPath)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            Animator animator = contents.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, prefabPath);
            Assert.That(animator.avatar, Is.Not.Null, prefabPath);
            Assert.That(animator.avatar.isHuman && animator.avatar.isValid, Is.True, prefabPath);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Transform upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            Assert.That(spine, Is.Not.Null, prefabPath);
            Assert.That(upper, Is.Not.Null, prefabPath);
            Assert.That(lower, Is.Not.Null, prefabPath);
            Assert.That(hand, Is.Not.Null, prefabPath);
            Assert.That(lower.IsChildOf(upper), Is.True, "前臂必须在右上臂之下；" + prefabPath);
            Assert.That(hand.IsChildOf(lower), Is.True, "右手必须在右前臂之下；" + prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    [TestCase("Assets/Prefabs/Characters/Players/Y Bot.prefab", 0.554393f, -0.417079f, -0.482185f, -0.534968f)]
    [TestCase("Assets/Prefabs/Characters/Players/七实_无装甲.prefab", -0.575896f, -0.406649f, -0.440870f, 0.555531f)]
    [TestCase("Assets/Prefabs/Characters/Players/洁塔薇_泛用式_破晓.prefab", 0.635567f, 0.312788f, 0.403440f, -0.579184f)]
    [TestCase("Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab", 0.554393f, -0.417079f, -0.482185f, -0.534968f)]
    public void WeaponSocketUsesCalibratedLocalRotation(string prefabPath, float x, float y, float z, float w)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            Transform socket = contents.GetComponentsInChildren<Transform>(true).Single(t => t.name == "WeaponSocket");
            Quaternion rotation = socket.localRotation;
            Assert.That(rotation.x, Is.EqualTo(x).Within(1e-3f), prefabPath);
            Assert.That(rotation.y, Is.EqualTo(y).Within(1e-3f), prefabPath);
            Assert.That(rotation.z, Is.EqualTo(z).Within(1e-3f), prefabPath);
            Assert.That(rotation.w, Is.EqualTo(w).Within(1e-3f), prefabPath);
            Assert.That(socket.localPosition, Is.EqualTo(Vector3.zero), prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    [Test]
    public void EnemyPrefabBindsEnemyMechaData()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/Enemies/Enemy_YBot.prefab");
        MechaEnemy enemy = prefab.GetComponentInChildren<MechaEnemy>(true);
        Assert.That(enemy, Is.Not.Null);
        Assert.That(enemy.Data, Is.SameAs(AssetDatabase.LoadAssetAtPath<MechaSO>(EnemyAssetPath)));
    }

    [Test]
    public void SandboxPlayerBindsMechaData()
    {
        Scene scene = SceneManager.GetSceneByPath(SandboxScenePath);
        bool closeAfter = !scene.IsValid() || !scene.isLoaded;
        if (closeAfter) scene = EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Additive);
        try
        {
            MechaPlayer player = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MechaPlayer>(true)).Single();
            Assert.That(player.Data, Is.SameAs(AssetDatabase.LoadAssetAtPath<MechaSO>(MechaAssetPath)));
        }
        finally
        {
            if (closeAfter) EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void AimImplementationGuardsRightArmAndRotationContract()
    {
        string source = File.ReadAllText(AimScriptPath);
        Assert.That(source, Does.Contain("HumanBodyBones.RightUpperArm"));
        Assert.That(source, Does.Contain("HumanBodyBones.RightLowerArm"));
        Assert.That(source, Does.Contain("HumanBodyBones.RightHand"));
        Assert.That(source, Does.Contain("HandReachRatio"));
        Assert.That(source, Does.Contain("targetRotationWeight = 0f"));
        Assert.That(source, Does.Not.Contain("handTarget.rotation = Quaternion.LookRotation"));
        Assert.That(source, Does.Not.Contain("HandTargetDistance"));
        Assert.That(source, Does.Not.Contain("AimAxis"));
        Assert.That(source, Does.Not.Contain("ResolveAxis(root.up"));
    }
    private static SerializedProperty GetFiringAnimation(MechaSO mecha)
    {
        SerializedProperty firingData = new SerializedObject(mecha).FindProperty("<FiringData>k__BackingField");
        Assert.That(firingData, Is.Not.Null);
        SerializedProperty animation = firingData.FindPropertyRelative("<Animation>k__BackingField");
        Assert.That(animation, Is.Not.Null);
        return animation;
    }
}
