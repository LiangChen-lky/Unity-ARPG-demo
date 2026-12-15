using System;
using System.Collections.Generic;
using MagicaCloth2;
using UniVRM10;
using UnityEditor;
using UnityEngine;

public static class RinneCharacterPrefabBuilder
{
    public const string VrmSourcePath = "Assets/Model/Characters/Player/KESTREL-07_Rinne/KESTREL-07_Rinne.vrm";
    public const string OutputPrefabPath = "Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab";

    [MenuItem("Tools/Mecha/Build Rinne Character Prefab")]
    public static void Build()
    {
        GameObject sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(VrmSourcePath);
        if (sourceAsset == null)
        {
            throw new InvalidOperationException("找不到 VRM 源资产：" + VrmSourcePath);
        }

        GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(sourceAsset);
        try
        {
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = "KESTREL-07_Rinne";
            root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;

            DisableVrmSpringBone(root);
            List<ColliderComponent> colliders = BuildBodyColliders(root.transform);
            BuildHairCloths(root.transform, colliders);

            PrefabUtility.SaveAsPrefabAsset(root, OutputPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        // 复用既有工具在右手骨下写入唯一 WeaponSocket。
        GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OutputPrefabPath);
        CharacterModelSwitcherSocketWriter.EnsureSocket(savedPrefab, "WeaponSocket");
        RegisterInCharacterSwitcher(savedPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void RegisterInCharacterSwitcher(GameObject characterPrefab)
    {
        CharacterModelSwitcherSettings settings = CharacterModelSwitcherSettings.instance;
        MechaSO defaultData = null;
        CharacterModelSwitcherEntry existing = null;
        foreach (CharacterModelSwitcherEntry entry in settings.Entries)
        {
            if (entry == null)
            {
                continue;
            }

            if (defaultData == null && entry.Data != null)
            {
                defaultData = entry.Data;
            }

            if (entry.CharacterPrefab == characterPrefab)
            {
                existing = entry;
            }
        }

        CharacterModelSwitcherEntry target = existing ?? settings.AddEntry(characterPrefab);
        if (target.Data == null && defaultData != null)
        {
            target.Data = defaultData;
        }

        settings.SaveSettings();
    }

    private static void DisableVrmSpringBone(GameObject root)
    {
        Vrm10Instance vrm = root.GetComponentInChildren<Vrm10Instance>(true);
        if (vrm == null)
        {
            return;
        }

        vrm.SpringBone.Springs.Clear();
        vrm.SpringBone.ColliderGroups.Clear();
    }

    private static List<ColliderComponent> BuildBodyColliders(Transform root)
    {
        Animator animator = root.GetComponentInChildren<Animator>(true);
        if (animator == null)
        {
            throw new InvalidOperationException("凛音预制体中缺少 Animator，无法解析小臂骨骼");
        }

        Transform leftUpperArm = RequireBone(root, "upper_arm.L");
        Transform rightUpperArm = RequireBone(root, "upper_arm.R");
        Transform leftLowerArm = RequireBone(root, animator, "lower_arm.L", HumanBodyBones.LeftLowerArm);
        Transform rightLowerArm = RequireBone(root, animator, "lower_arm.R", HumanBodyBones.RightLowerArm);
        Transform leftHand = RequireBone(root, animator, "hand.L", HumanBodyBones.LeftHand);
        Transform rightHand = RequireBone(root, animator, "hand.R", HumanBodyBones.RightHand);

        List<ColliderComponent> colliders = new List<ColliderComponent>
        {
            // 头部球形碰撞体，半径收到刘海静止余量之外，避免顶翘。
            AddSphere(root, "head", "MC_Head", new Vector3(0f, 0.082f, -0.008f), 0.072f),
            // 颈部胶囊，防侧发和后发根部穿颈。
            AddCapsule(root, "neck", "MC_Neck", new Vector3(0f, 0.032f, 0f),
                MagicaCapsuleCollider.Direction.Y, 0.042f, 0.046f, 0.08f),
            // 上胸/上背胶囊，承接长后发主干。
            AddCapsule(root, "upperChest", "MC_UpperChest", new Vector3(0f, 0.025f, -0.025f),
                MagicaCapsuleCollider.Direction.X, 0.095f, 0.095f, 0.22f),
            // 左右锁骨前侧胶囊，正对胸前侧发骨骼后方（x = ±0.115），前跑时阻挡侧发钻进衣领并向外滑开。
            AddCapsule(root, "upperChest", "MC_Collar_L", new Vector3(0.115f, 0.060f, -0.030f),
                MagicaCapsuleCollider.Direction.Y, 0.042f, 0.042f, 0.16f),
            AddCapsule(root, "upperChest", "MC_Collar_R", new Vector3(-0.115f, 0.060f, -0.030f),
                MagicaCapsuleCollider.Direction.Y, 0.042f, 0.042f, 0.16f),
            // 中胸/中背胶囊，承接发梢。
            AddCapsule(root, "chest", "MC_Chest", new Vector3(0f, 0.015f, -0.025f),
                MagicaCapsuleCollider.Direction.X, 0.090f, 0.090f, 0.20f),
            // 左右肩胶囊，沿肩骨本地 Y 轴包覆卫衣肩部。
            AddCapsule(root, "shoulder.L", "MC_Shoulder_L", MidpointCenter(RequireBone(root, "shoulder.L"), leftUpperArm),
                MagicaCapsuleCollider.Direction.Y, 0.058f, 0.058f, 0.12f),
            AddCapsule(root, "shoulder.R", "MC_Shoulder_R", MidpointCenter(RequireBone(root, "shoulder.R"), rightUpperArm),
                MagicaCapsuleCollider.Direction.Y, 0.058f, 0.058f, 0.12f),
            // 左右大臂胶囊，沿上臂本地 Y 轴包覆宽松卫衣袖。
            AddCapsule(root, "upper_arm.L", "MC_UpperArm_L", MidpointCenter(leftUpperArm, leftLowerArm),
                MagicaCapsuleCollider.Direction.Y, 0.058f, 0.052f, 0.22f),
            AddCapsule(root, "upper_arm.R", "MC_UpperArm_R", MidpointCenter(rightUpperArm, rightLowerArm),
                MagicaCapsuleCollider.Direction.Y, 0.058f, 0.052f, 0.22f),
            // 左右前臂胶囊，沿前臂本地 Y 轴防摆臂穿发。
            AddCapsule(root, leftLowerArm.name, "MC_LowerArm_L", MidpointCenter(leftLowerArm, leftHand),
                MagicaCapsuleCollider.Direction.Y, 0.052f, 0.048f, 0.21f),
            AddCapsule(root, rightLowerArm.name, "MC_LowerArm_R", MidpointCenter(rightLowerArm, rightHand),
                MagicaCapsuleCollider.Direction.Y, 0.052f, 0.048f, 0.21f),
        };
        return colliders;
    }

    private static void BuildHairCloths(Transform root, List<ColliderComponent> colliders)
    {
        // 配置长后发物理组。
        CreateBoneCloth(
            root,
            "MagicaCloth (BackHair)",
            new[] { "hair_back_l_1", "hair_back_c_1", "hair_back_r_1" },
            colliders,
            rootRotation: 0.60f,
            gravity: 4.5f,
            dampingStart: 0.10f,
            dampingEnd: 0.14f,
            radiusStart: 0.020f,
            radiusEnd: 0.026f,
            worldInertia: 1.0f,
            movementSpeedLimit: 6.0f,
            particleSpeedLimit: 4.5f,
            angleStiffnessStart: 0.22f,
            angleStiffnessEnd: 0.06f,
            limitAngleStart: 32f,
            limitAngleEnd: 45f,
            limitStiffness: 0.6f,
            collisionMode: ColliderCollisionConstraint.Mode.Edge);

        // 配置侧发物理组。
        MagicaCloth sideHair = CreateBoneCloth(
            root,
            "MagicaCloth (SideHair)",
            new[] { "hair_side_l_1", "hair_side_r_1" },
            colliders,
            rootRotation: 0.55f,
            gravity: 2.0f,
            dampingStart: 0.08f,
            dampingEnd: 0.12f,
            radiusStart: 0.012f,
            radiusEnd: 0.014f,
            worldInertia: 0.85f,
            movementSpeedLimit: 4.0f,
            particleSpeedLimit: 3.0f,
            angleStiffnessStart: 0.22f,
            angleStiffnessEnd: 0.08f,
            limitAngleStart: 16f,
            limitAngleEnd: 26f,
            limitStiffness: 0.70f,
            collisionMode: ColliderCollisionConstraint.Mode.Edge);
        sideHair.SerializeData.motionConstraint.useMaxDistance = true;
        sideHair.SerializeData.motionConstraint.maxDistance = MakeCurve(0.012f, 0.025f);

        // 配置刘海物理组。
        CreateBoneCloth(
            root,
            "MagicaCloth (Bangs)",
            new[] { "hair_bangs_l_1", "hair_bangs_r_1" },
            colliders,
            rootRotation: 0.35f,
            gravity: 1.0f,
            dampingStart: 0.18f,
            dampingEnd: 0.22f,
            radiusStart: 0.010f,
            radiusEnd: 0.012f,
            worldInertia: 0.50f,
            movementSpeedLimit: 2.0f,
            particleSpeedLimit: 1.5f,
            angleStiffnessStart: 0.45f,
            angleStiffnessEnd: 0.25f,
            limitAngleStart: 6f,
            limitAngleEnd: 10f,
            limitStiffness: 0.85f,
            collisionMode: ColliderCollisionConstraint.Mode.Point);

        // 配置头顶呆毛物理组。
        CreateBoneCloth(
            root,
            "MagicaCloth (Ahoge)",
            new[] { "hair_ahoge_1" },
            colliders,
            rootRotation: 0.85f,
            gravity: 0.5f,
            dampingStart: 0.03f,
            dampingEnd: 0.04f,
            radiusStart: 0.010f,
            radiusEnd: 0.012f,
            worldInertia: 1.0f,
            movementSpeedLimit: 8.0f,
            particleSpeedLimit: 6.0f,
            angleStiffnessStart: 0.10f,
            angleStiffnessEnd: 0.03f,
            limitAngleStart: 35f,
            limitAngleEnd: 60f,
            limitStiffness: 0.5f,
            collisionMode: ColliderCollisionConstraint.Mode.Point);
    }

    private static MagicaCloth CreateBoneCloth(
        Transform root,
        string objectName,
        string[] rootBoneNames,
        List<ColliderComponent> colliders,
        float rootRotation,
        float gravity,
        float dampingStart,
        float dampingEnd,
        float radiusStart,
        float radiusEnd,
        float worldInertia,
        float movementSpeedLimit,
        float particleSpeedLimit,
        float angleStiffnessStart,
        float angleStiffnessEnd,
        float limitAngleStart,
        float limitAngleEnd,
        float limitStiffness,
        ColliderCollisionConstraint.Mode collisionMode)
    {
        GameObject clothObject = new GameObject(objectName);
        clothObject.transform.SetParent(root, false);
        MagicaCloth cloth = clothObject.AddComponent<MagicaCloth>();

        ClothSerializeData data = cloth.SerializeData;
        data.clothType = ClothProcess.ClothType.BoneCloth;
        data.connectionMode = RenderSetupData.BoneConnectionMode.Line;
        data.updateMode = ClothUpdateMode.AnimatorLinkage;
        data.rootRotation = rootRotation;
        data.gravity = gravity;
        data.damping = MakeCurve(dampingStart, dampingEnd);
        data.radius = MakeCurve(radiusStart, radiusEnd);

        // 放开局部惯性放活抖动，同时限制世界惯性与粒子速度，避免 30 m/s 冲刺瞬移穿模。
        data.inertiaConstraint.worldInertia = worldInertia;
        data.inertiaConstraint.localInertia = 1.0f;
        data.inertiaConstraint.movementSpeedLimit = new CheckSliderSerializeData(true, movementSpeedLimit);
        data.inertiaConstraint.particleSpeedLimit = new CheckSliderSerializeData(true, particleSpeedLimit);
        data.inertiaConstraint.teleportMode = InertiaConstraint.TeleportMode.Reset;
        data.inertiaConstraint.teleportDistance = 2.0f;

        data.angleRestorationConstraint.useAngleRestoration = true;
        data.angleRestorationConstraint.stiffness = MakeCurve(angleStiffnessStart, angleStiffnessEnd);
        data.angleRestorationConstraint.velocityAttenuation = 0.8f;

        data.angleLimitConstraint.useAngleLimit = true;
        data.angleLimitConstraint.limitAngle = MakeCurve(limitAngleStart, limitAngleEnd);
        data.angleLimitConstraint.stiffness = limitStiffness;

        data.colliderCollisionConstraint.mode = collisionMode;
        data.colliderCollisionConstraint.friction = 0.05f;
        data.colliderCollisionConstraint.colliderList.Clear();
        data.colliderCollisionConstraint.colliderList.AddRange(colliders);

        data.rootBones.Clear();
        foreach (string boneName in rootBoneNames)
        {
            data.rootBones.Add(RequireBone(root, boneName));
        }

        return cloth;
    }

    private static CurveSerializeData MakeCurve(float start, float end)
    {
        float max = Mathf.Max(start, end);
        if (max <= 0f)
        {
            return new CurveSerializeData(0f);
        }

        return new CurveSerializeData(max, start / max, end / max);
    }

    private static ColliderComponent AddSphere(
        Transform root,
        string boneName,
        string colliderName,
        Vector3 center,
        float radius)
    {
        Transform bone = RequireBone(root, boneName);
        GameObject node = new GameObject(colliderName);
        node.transform.SetParent(bone, false);
        MagicaSphereCollider sphere = node.AddComponent<MagicaSphereCollider>();
        sphere.center = center;
        sphere.SetSize(radius);
        return sphere;
    }

    private static ColliderComponent AddCapsule(
        Transform root,
        string boneName,
        string colliderName,
        Vector3 center,
        MagicaCapsuleCollider.Direction direction,
        float startRadius,
        float endRadius,
        float length)
    {
        Transform bone = RequireBone(root, boneName);
        GameObject node = new GameObject(colliderName);
        node.transform.SetParent(bone, false);
        MagicaCapsuleCollider capsule = node.AddComponent<MagicaCapsuleCollider>();
        capsule.center = center;
        capsule.direction = direction;
        capsule.alignedOnCenter = true;
        capsule.SetSize(startRadius, endRadius, length);
        return capsule;
    }

    private static Transform RequireBone(Transform root, string boneName)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == boneName)
            {
                return child;
            }
        }

        throw new InvalidOperationException("凛音骨架中找不到骨骼：" + boneName);
    }

    private static Transform RequireBone(Transform root, Animator animator, string boneName, HumanBodyBones fallback)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == boneName)
            {
                return child;
            }
        }

        Transform bone = animator.GetBoneTransform(fallback);
        if (bone == null)
        {
            throw new InvalidOperationException("凛音骨架中找不到骨骼：" + boneName);
        }

        return bone;
    }

    // 取两根骨骼在世界空间的中点，并转为宿主骨骼的局部坐标作为碰撞体圆心。
    private static Vector3 MidpointCenter(Transform bone, Transform childBone)
    {
        Vector3 worldCenter = (bone.position + childBone.position) * 0.5f;
        return bone.InverseTransformPoint(worldCenter);
    }
}
