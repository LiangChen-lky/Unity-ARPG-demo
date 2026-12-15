# KESTREL-07「凛音」新角色装配与头发物理防穿模实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 生成完整的 `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`（停用 VRM 原生 SpringBone、配置 `WeaponSocket`、3 组 MagicaCloth2 头发 Bone Cloth 与 8 个身体防穿模碰撞体），接入 `MechaSandbox.unity` 的 `MechaPlayer`，并通过 EditMode 资产护栏测试与 PlayMode 多动作视觉验收。

**Architecture:** 复用项目既有的 `CharacterModelSwitcherSocketWriter` 与 Editor 生成器模式（参照 `EnemyPrefabGenerator`），编写确定性的 `RinneCharacterPrefabBuilder` 负责从 `KESTREL-07_Rinne.vrm` 构建并更新角色 Prefab，同时新增 `RinneCharacterAssetTests`（参照 `MissileAssetTests`）校验预制体结构、无双物理冲突、碰撞体绑定与场景接入。所有 Unity 资产写入与 PlayMode 截图验证均通过 Unity MCP 执行。

**Tech Stack:** Unity 6000.5.3f1, UniVRM 1.0 (`v0.131.4`), MagicaCloth2, Animancer, NUnit (EditMode), Unity MCP.

---

## 文件结构总览

| 操作 | 路径 | 职责 |
|---|---|---|
| Create | `Assets/Tests/Editor/RinneCharacterAssetTests.cs` | 校验 `KESTREL-07_Rinne.prefab`（Humanoid、VRM SpringBone 归零、唯一 `WeaponSocket`、3 组 Bone Cloth、8 个身体碰撞体共用绑定、无 `MissileSocket`）及 `MechaSandbox.unity` 中 `MechaPlayer` 绑定关系 |
| Create | `Assets/Scrips/Characters/MechaPlayer/Editor/RinneCharacterPrefabBuilder.cs` | 从 `KESTREL-07_Rinne.vrm` 确定性生成 `KESTREL-07_Rinne.prefab`（停用 VRM SpringBone、挂载 8 个身体碰撞体、配置 3 组 MagicaCloth2 Bone Cloth 与高速 Dash 稳定参数、调用 `CharacterModelSwitcherSocketWriter.EnsureSocket` 创建 `WeaponSocket`） |
| Create (Unity) | `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab` | 凛音可玩角色模型预制体 |
| Modify (Unity) | `Assets/Scenes/MechaSandbox.unity` | `MechaPlayer` 模型子物体替换为 `KESTREL-07_Rinne.prefab`，重绑 `AnimancerComponent._Animator`，微调 `MissileSocket_L/R` 与 `CameraLookAt` |

---

### Task 1: 编写凛音角色资产护栏测试（RED）

**Files:**
- Create: `Assets/Tests/Editor/RinneCharacterAssetTests.cs`

- [ ] **Step 1: 编写 `RinneCharacterAssetTests.cs`**

创建 `Assets/Tests/Editor/RinneCharacterAssetTests.cs`（LF 行尾），覆盖设计文档中的全部静态契约：

```csharp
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
        "upperArm.L",
        "upperArm.R",
    };

    private static readonly (string Name, string[] Roots)[] ExpectedHairGroups =
    {
        ("MagicaCloth (BackHair)", new[] { "hair_back_l_1", "hair_back_c_1", "hair_back_r_1" }),
        ("MagicaCloth (SideHair)", new[] { "hair_side_l_1", "hair_side_r_1" }),
        ("MagicaCloth (BangsAndAhoge)", new[] { "hair_bangs_l_1", "hair_bangs_r_1", "hair_ahoge_1" }),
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
```

- [ ] **Step 2: 确认文件为 LF 行尾，同步启动/检查 Unity Editor 并运行 EditMode 测试确认 RED**

运行：通过 Unity MCP `refresh_unity` 后执行 `run_tests(mode="EditMode")`（`get_test_job` 轮询）。
预期：`RinneCharacterAssetTests` 中 4 个用例均因缺少 `KESTREL-07_Rinne.prefab` 而 FAIL，其余既有测试全绿。

---

### Task 2: 编写 `RinneCharacterPrefabBuilder` 并生成 `KESTREL-07_Rinne.prefab`

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Editor/RinneCharacterPrefabBuilder.cs`
- Create (generated): `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`

- [ ] **Step 1: 编写 `RinneCharacterPrefabBuilder.cs`**

创建 `Assets/Scrips/Characters/MechaPlayer/Editor/RinneCharacterPrefabBuilder.cs`（LF 行尾），暴露菜单入口 `Tools/Mecha/Build Rinne Character Prefab` 与公开静态方法 `Build()`（供 MCP `execute_code` 或菜单直接调用）：

```csharp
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
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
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
        List<ColliderComponent> colliders = new List<ColliderComponent>
        {
            // 头部球形碰撞体，防刘海/侧发/后发穿头。
            AddSphere(root, "head", "MC_Head", new Vector3(0f, 0.085f, 0.005f), 0.105f),
            // 颈部胶囊，防侧发和后发根部穿颈。
            AddCapsule(root, "neck", "MC_Neck", new Vector3(0f, 0.035f, 0f),
                MagicaCapsuleCollider.Direction.Y, 0.048f, 0.052f, 0.09f),
            // 上胸/上背胶囊，承接长后发主干。
            AddCapsule(root, "upperChest", "MC_UpperChest", new Vector3(0f, 0.03f, -0.01f),
                MagicaCapsuleCollider.Direction.X, 0.105f, 0.105f, 0.24f),
            // 中胸/中背胶囊，承接发梢。
            AddCapsule(root, "chest", "MC_Chest", new Vector3(0f, 0.02f, -0.01f),
                MagicaCapsuleCollider.Direction.X, 0.095f, 0.095f, 0.22f),
            // 左右肩胶囊，防侧发与左右后发穿肩。
            AddCapsule(root, "shoulder.L", "MC_Shoulder_L", new Vector3(0.04f, 0f, 0f),
                MagicaCapsuleCollider.Direction.X, 0.055f, 0.055f, 0.12f),
            AddCapsule(root, "shoulder.R", "MC_Shoulder_R", new Vector3(-0.04f, 0f, 0f),
                MagicaCapsuleCollider.Direction.X, 0.055f, 0.055f, 0.12f),
            // 左右大臂胶囊，防抬臂射击/冲刺穿发。
            AddCapsule(root, "upperArm.L", "MC_UpperArm_L", new Vector3(0.09f, 0f, 0f),
                MagicaCapsuleCollider.Direction.X, 0.048f, 0.042f, 0.22f),
            AddCapsule(root, "upperArm.R", "MC_UpperArm_R", new Vector3(-0.09f, 0f, 0f),
                MagicaCapsuleCollider.Direction.X, 0.048f, 0.042f, 0.22f),
        };
        return colliders;
    }

    private static void BuildHairCloths(Transform root, List<ColliderComponent> colliders)
    {
        // 后发：4 节长发，较柔顺、发梢半径稍大以贴合背部碰撞体。
        CreateBoneCloth(
            root,
            "MagicaCloth (BackHair)",
            new[] { "hair_back_l_1", "hair_back_c_1", "hair_back_r_1" },
            colliders,
            gravity: 3.5f,
            dampingStart: 0.06f,
            dampingEnd: 0.10f,
            radiusStart: 0.018f,
            radiusEnd: 0.032f,
            worldInertia: 0.55f,
            angleStiffnessStart: 0.45f,
            angleStiffnessEnd: 0.18f,
            limitAngleStart: 45f,
            limitAngleEnd: 75f);

        // 侧发：3 节，中等刚度，防止穿颊穿颈。
        CreateBoneCloth(
            root,
            "MagicaCloth (SideHair)",
            new[] { "hair_side_l_1", "hair_side_r_1" },
            colliders,
            gravity: 3.0f,
            dampingStart: 0.08f,
            dampingEnd: 0.12f,
            radiusStart: 0.015f,
            radiusEnd: 0.024f,
            worldInertia: 0.45f,
            angleStiffnessStart: 0.60f,
            angleStiffnessEnd: 0.30f,
            limitAngleStart: 35f,
            limitAngleEnd: 55f);

        // 刘海与呆毛：3 节短发，高刚度与严格角度限制，30 m/s 冲刺不穿脸。
        CreateBoneCloth(
            root,
            "MagicaCloth (BangsAndAhoge)",
            new[] { "hair_bangs_l_1", "hair_bangs_r_1", "hair_ahoge_1" },
            colliders,
            gravity: 2.0f,
            dampingStart: 0.12f,
            dampingEnd: 0.16f,
            radiusStart: 0.014f,
            radiusEnd: 0.020f,
            worldInertia: 0.30f,
            angleStiffnessStart: 0.80f,
            angleStiffnessEnd: 0.50f,
            limitAngleStart: 20f,
            limitAngleEnd: 35f);
    }

    private static void CreateBoneCloth(
        Transform root,
        string objectName,
        string[] rootBoneNames,
        List<ColliderComponent> colliders,
        float gravity,
        float dampingStart,
        float dampingEnd,
        float radiusStart,
        float radiusEnd,
        float worldInertia,
        float angleStiffnessStart,
        float angleStiffnessEnd,
        float limitAngleStart,
        float limitAngleEnd)
    {
        GameObject clothObject = new GameObject(objectName);
        clothObject.transform.SetParent(root, false);
        MagicaCloth cloth = clothObject.AddComponent<MagicaCloth>();

        ClothSerializeData data = cloth.SerializeData;
        data.clothType = ClothProcess.ClothType.BoneCloth;
        data.connectionMode = RenderSetupData.BoneConnectionMode.Line;
        data.updateMode = ClothUpdateMode.AnimatorLinkage;
        data.gravity = gravity;
        data.damping = new CurveSerializeData(1f, dampingStart, dampingEnd);
        data.radius = new CurveSerializeData(1f, radiusStart, radiusEnd);

        // 限制世界惯性与粒子速度，避免 30 m/s 冲刺瞬移穿模。
        data.inertiaConstraint.worldInertia = worldInertia;
        data.inertiaConstraint.movementSpeedLimit = new CheckSliderSerializeData(true, 12f);
        data.inertiaConstraint.particleSpeedLimit = new CheckSliderSerializeData(true, 10f);
        data.inertiaConstraint.teleportMode = InertiaConstraint.TeleportMode.Reset;
        data.inertiaConstraint.teleportDistance = 2.0f;

        data.angleRestorationConstraint.useAngleRestoration = true;
        data.angleRestorationConstraint.stiffness = new CurveSerializeData(1f, angleStiffnessStart, angleStiffnessEnd);
        data.angleRestorationConstraint.velocityAttenuation = 0.7f;

        data.angleLimitConstraint.useAngleLimit = true;
        data.angleLimitConstraint.limitAngle = new CurveSerializeData(1f, limitAngleStart, limitAngleEnd);
        data.angleLimitConstraint.stiffness = 0.9f;

        data.colliderCollisionConstraint.mode = ColliderCollisionConstraint.Mode.Edge;
        data.colliderCollisionConstraint.friction = 0.05f;
        data.colliderCollisionConstraint.colliderList.Clear();
        data.colliderCollisionConstraint.colliderList.AddRange(colliders);

        data.rootBones.Clear();
        foreach (string boneName in rootBoneNames)
        {
            data.rootBones.Add(RequireBone(root, boneName));
        }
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
}
```

- [ ] **Step 2: 刷新编译并通过 Unity MCP 执行 `RinneCharacterPrefabBuilder.Build()`**

先开启 `scripting_ext` 组（`manage_tools(action="activate", group="scripting_ext")`），运行 `refresh_unity`，调用 `execute_code` 执行 `RinneCharacterPrefabBuilder.Build()`。
预期：生成 `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`，Console 零报错；`RinneCharacterAssetTests` 前 3 个用例转绿，仅第 4 个场景绑定用例仍红。

---

### Task 3: 将凛音 Prefab 接入 `MechaSandbox.unity` 并对齐挂点

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`

- [ ] **Step 1: 替换 `MechaPlayer` 模型子物体并重绑 `AnimancerComponent._Animator`**

通过 Unity MCP（打开 `Assets/Scenes/MechaSandbox.unity`）：
1. 在 `MechaPlayer` 下删除旧模型实例 `洁塔薇_泛用式_破晓`（不动 Prefab 资产）。
2. 用 `PrefabUtility.InstantiatePrefab` 实例化 `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab` 为 `MechaPlayer` 子物体，局部位置 `(0, 0, 0)`、旋转 `(0, 0, 0)`、缩放 `(1, 1, 1)`。
3. 将 `MechaPlayer` 上 `AnimancerComponent._Animator` 绑定到新实例的 `Animator`。
4. 保存场景 `Assets/Scenes/MechaSandbox.unity`。

- [ ] **Step 2: 运行全部 EditMode 测试（GREEN）**

执行 `run_tests(mode="EditMode")` 并等待 `get_test_job` 完成。
预期：`RinneCharacterAssetTests` 4/4 全绿，`MissileAssetTests`、`MechaArchitectureTests` 及全部既有 EditMode 测试全绿。

---

### Task 4: Unity 视口校准碰撞体、`WeaponSocket`、`MissileSocket` 与 PlayMode 多动作验收

**Files:**
- Modify (as needed after visual inspection): `Assets/Scrips/Characters/MechaPlayer/Editor/RinneCharacterPrefabBuilder.cs`
- Modify (regenerated if tuned): `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`
- Modify (if sockets adjusted): `Assets/Scenes/MechaSandbox.unity`

- [ ] **Step 1: 静止态与 Gizmo 视口检查**

在 Unity 视口截取正面、背面、侧面近景图（开启 MagicaCloth2 碰撞体 Gizmo），检查：
- `MC_Head` / `MC_Neck` / `MC_UpperChest` / `MC_Chest` / `MC_Shoulder_L/R` / `MC_UpperArm_L/R` 是否紧贴凛音轮廓、无过大顶飞头发或过小漏出身体；
- `MissileSocket_L/R` 是否贴肩且不穿背发。
若偏差 > 2 cm，调参后回写 `RinneCharacterPrefabBuilder.cs` 并重跑 `Build()` 保持代码与资产一致。

- [ ] **Step 2: PlayMode 实机验证与多角度截图**

通过 Unity MCP 进入 PlayMode：
1. 检查静止、走路、跑步、30 m/s Dash、急停、飞行悬停下头发摆动与防穿模表现（截正/背/侧图确认无穿脸、穿颈、穿胸背、穿肩）；
2. 检查开火态：`WeaponSocket` 持枪方向与位置是否自然（若需旋转/偏移微调则回写 `KESTREL-07_Rinne.prefab`）、`MechaFiringAim` 腰部与左臂 IK 是否正常；
3. 检查导弹齐射：`MissileSocket_L/R` 发射仓无穿模；
4. 检查 Console 零报错、零 MagicaCloth2 / VRM 警告。
5. **退出 PlayMode 并回读 `is_playing == false`**。

- [ ] **Step 3: 最终回归复验**

重跑 `run_tests(mode="EditMode")`，核对 `git status` 与 `git diff --numstat`（确保无 CRLF 假差异、无误删/移动用户资产），向用户汇报验收截图与结果，等待用户确认后再决定是否提交或进入**子项目 B（16 条动画导入 + 8 向 Dash 状态机改造）**。
