using System.Collections.Generic;
using System.Linq;
using Animancer;
using MagicaCloth2;
using NUnit.Framework;
using UniVRM10;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class RinneCharacterAssetTests
{
    private const string RinnePrefabPath = "Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab";
    private const string ScenePath = "Assets/Scenes/MechaSandbox.unity";

    private static readonly string[] ExpectedColliderBones =
    {
        "head",
        "neck",
        "upperChest",
        "chest",
        "shoulder.L",
        "shoulder.R",
        "upper_arm.L",
        "upper_arm.R",
    };

    private static readonly (string Name, string[] Roots)[] ExpectedHairGroups =
    {
        ("MagicaCloth (BackHair)", new[] { "hair_back_l_1", "hair_back_c_1", "hair_back_r_1" }),
        ("MagicaCloth (SideHair)", new[] { "hair_side_l_1", "hair_side_r_1" }),
        ("MagicaCloth (Bangs)", new[] { "hair_bangs_l_1", "hair_bangs_r_1" }),
        ("MagicaCloth (Ahoge)", new[] { "hair_ahoge_1" }),
    };

    [Test]
    public void RinnePrefabHasValidHumanoidAndDisabledVrmSpringBone()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RinnePrefabPath);
        Assert.That(prefab, Is.Not.Null, "缺少凛音角色预制体：" + RinnePrefabPath);

        Animator animator = prefab.GetComponentInChildren<Animator>(true);
        Assert.That(animator, Is.Not.Null);
        Assert.That(animator.avatar, Is.Not.Null);
        Assert.That(animator.avatar.isHuman, Is.True);

        // 停用 VRM 原生 SpringBone，防止与 MagicaCloth2 抢写发骨。
        Vrm10Instance vrm = prefab.GetComponentInChildren<Vrm10Instance>(true);
        if (vrm != null)
        {
            Assert.That(vrm.SpringBone.Springs, Is.Empty, "VRM 原生 SpringBone 必须清空。");
        }
    }

    [Test]
    public void RinnePrefabHasUniqueWeaponSocketAndNoMissileSockets()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RinnePrefabPath);
        Assert.That(prefab, Is.Not.Null);

        Transform[] all = prefab.GetComponentsInChildren<Transform>(true);
        Assert.That(all.Count(t => t.name == "WeaponSocket"), Is.EqualTo(1));
        Assert.That(all.Any(t => t.name == "MissileSocket_L" || t.name == "MissileSocket_R"), Is.False);
    }

    [Test]
    public void RinnePrefabHasThreeHairBoneClothsSharingBodyColliders()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RinnePrefabPath);
        Assert.That(prefab, Is.Not.Null);

        ColliderComponent[] bodyColliders = prefab.GetComponentsInChildren<ColliderComponent>(true);
        Assert.That(bodyColliders.Length, Is.GreaterThanOrEqualTo(ExpectedColliderBones.Length));

        HashSet<string> colliderParents = new HashSet<string>(
            bodyColliders.Select(c => c.transform.parent != null ? c.transform.parent.name : c.transform.name));
        foreach (string bone in ExpectedColliderBones)
        {
            Assert.That(colliderParents.Contains(bone) || bodyColliders.Any(c => c.gameObject.name.Contains(bone)),
                Is.True, "缺少骨骼防穿模碰撞体：" + bone);
        }

        MagicaCloth[] cloths = prefab.GetComponentsInChildren<MagicaCloth>(true);
        Assert.That(cloths, Has.Length.EqualTo(ExpectedHairGroups.Length));

        foreach ((string groupName, string[] expectedRoots) in ExpectedHairGroups)
        {
            MagicaCloth cloth = cloths.FirstOrDefault(c => c.gameObject.name == groupName);
            Assert.That(cloth, Is.Not.Null, "缺少头发物理节点：" + groupName);
            Assert.That(cloth.SerializeData.clothType, Is.EqualTo(ClothProcess.ClothType.BoneCloth));

            string[] actualRoots = cloth.SerializeData.rootBones
                .Where(t => t != null)
                .Select(t => t.name)
                .ToArray();
            Assert.That(actualRoots, Is.EquivalentTo(expectedRoots));

            foreach (ColliderComponent collider in bodyColliders)
            {
                Assert.That(cloth.SerializeData.colliderCollisionConstraint.colliderList,
                    Contains.Item(collider),
                    groupName + " 未引用身体碰撞体：" + collider.name);
            }
        }
    }

    [Test]
    public void MechaSandboxUsesRinnePrefabAndBindsAnimator()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool closeAfter = !scene.IsValid() || !scene.isLoaded;
        if (closeAfter)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        try
        {
            MechaPlayer player = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MechaPlayer>(true))
                .Single();
            AnimancerComponent animancer = player.GetComponent<AnimancerComponent>();
            Assert.That(animancer, Is.Not.Null);
            Assert.That(animancer.Animator, Is.Not.Null);

            GameObject modelInstance = PrefabUtility.GetNearestPrefabInstanceRoot(animancer.Animator.gameObject);
            Assert.That(modelInstance, Is.Not.Null);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(modelInstance), Is.EqualTo(RinnePrefabPath));
        }
        finally
        {
            if (closeAfter)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
