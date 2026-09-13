using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 角色条目契约校验器的 EditMode 测试，分两层：
/// 组装层在真实模型实例上增删组件（覆盖 Animator / Avatar / 挂点三条硬失败，外加条目自身的两条），
/// 纯函数层用合成网格与材质数组直接打校验分支（不触碰模型资产）。
/// </summary>
public class CharacterModelSwitcherValidatorTests
{
    // 夹具直接取项目里在用的玩家模型，避免依赖尚未产出的角色预制件（计划 Task 0）。
    private const string PlayerModelPath =
        "Assets/Model/Characters/Player/七实 芒星之迹/七实_无装甲.fbx";

    // 条目必填的 PlayerSO：直接用项目里在用的那一份。
    private const string PlayerSoPath =
        "Assets/ScriptableObjects/Characters/Player/Player.asset";

    // 纯函数层需要"一个非空材质"，直接借项目里已有的材质资产，避免 Shader.Find 在不同渲染管线下取不到。
    private const string SampleMaterialPath = "Assets/Model/Characters/Player/七实 芒星之迹/Mat/肌2.mat";

    private GameObject characterInstance;

    [TearDown]
    public void TearDown()
    {
        if (characterInstance != null)
        {
            Object.DestroyImmediate(characterInstance);
            characterInstance = null;
        }
    }

    // ---- 组装层：真实模型实例 ----

    [Test]
    public void ValidatorAcceptsCharacterModelWithWeaponAnchorAndPlayerSo()
    {
        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(CreateEntry());

        Assert.That(report.HardFailures, Is.Empty, string.Join("\n", report.HardFailures));
    }

    [Test]
    public void ValidatorRejectsPrefabWithoutAnimator()
    {
        GameObject character = CreateCharacterInstance();
        Object.DestroyImmediate(character.GetComponentInChildren<Animator>(true));

        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(CreateEntry(character));

        Assert.That(report.HardFailures, Has.Some.Contains("没有 Animator"));
    }

    [Test]
    public void ValidatorRejectsInvalidHumanoidAvatar()
    {
        GameObject character = CreateCharacterInstance();
        character.GetComponentInChildren<Animator>(true).avatar = null;

        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(CreateEntry(character));

        Assert.That(report.HardFailures, Has.Some.Contains("Avatar 缺失或不是有效的 Humanoid"));
    }

    [Test]
    public void ValidatorRejectsPrefabWithoutWeaponAnchor()
    {
        GameObject character = CreateCharacterInstance(withWeaponAnchor: false);

        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(CreateEntry(character));

        Assert.That(
            report.HardFailures,
            Has.Some.Contains(CharacterModelSwitcherValidator.WeaponAttackingAnchorName));
    }

    [Test]
    public void ValidatorRejectsEntryWithoutPlayerSo()
    {
        CharacterModelSwitcherEntry entry = CreateEntry();
        entry.Data = null;

        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(entry);

        Assert.That(report.HardFailures, Has.Some.Contains("没有指定 PlayerSO"));
    }

    [Test]
    public void ValidatorRejectsEntryWithoutCharacterPrefab()
    {
        CharacterModelSwitcherEntry entry = CreateEntry();
        entry.CharacterPrefab = null;

        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(entry);

        Assert.That(report.HardFailures, Has.Some.Contains("没有指定角色预制件"));
    }

    [Test]
    public void ValidatorThrowsOnNullEntry()
    {
        Assert.That(
            () => CharacterModelSwitcherValidator.Validate(null),
            Throws.ArgumentNullException);
    }

    // ---- 纯函数层：合成网格 ----

    [Test]
    public void ValidatorRejectsMeshWithoutUv0()
    {
        Mesh mesh = BuildMesh(withUv: false);
        Assert.That(mesh.uv.Length, Is.Zero, "前置条件：未设置 uv 的合成网格 uv 应为空");
        Assert.That(mesh.normals.Length, Is.EqualTo(mesh.vertexCount), "前置条件：法线应已显式设置");

        CharacterModelSwitcherValidator.Report report = new CharacterModelSwitcherValidator.Report();
        CharacterModelSwitcherValidator.ValidateMesh(mesh, "Body", report);

        Assert.That(report.HardFailures, Has.Some.Contains("缺少 UV0"));
        Assert.That(report.Warnings, Is.Empty);

        Object.DestroyImmediate(mesh);
    }

    [Test]
    public void ValidatorWarnsOnMeshWithoutNormalsOrTangents()
    {
        Mesh mesh = BuildMesh(withUv: true, withNormals: false, withTangents: false);
        Assert.That(mesh.normals.Length, Is.Zero, "前置条件：未设置法线的合成网格法线应为空");
        Assert.That(mesh.tangents.Length, Is.Zero, "前置条件：未设置切线的合成网格切线应为空");

        CharacterModelSwitcherValidator.Report report = new CharacterModelSwitcherValidator.Report();
        CharacterModelSwitcherValidator.ValidateMesh(mesh, "Body", report);

        Assert.That(report.HardFailures, Is.Empty);
        Assert.That(report.Warnings, Has.Some.Contains("缺少法线或切线"));

        Object.DestroyImmediate(mesh);
    }

    // ---- 纯函数层：材质槽 ----

    [Test]
    public void ValidatorWarnsOnEmptyMaterialSlot()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(SampleMaterialPath);
        Assert.That(material, Is.Not.Null, $"测试夹具缺失：{SampleMaterialPath}");

        CharacterModelSwitcherValidator.Report report = new CharacterModelSwitcherValidator.Report();
        CharacterModelSwitcherValidator.ValidateMaterialSlots(new[] { material, null }, "Body", report);

        Assert.That(report.HardFailures, Is.Empty);
        Assert.That(report.Warnings, Has.Some.Contains("材质槽 [1] 为空"));
    }

    [Test]
    public void ValidatorReportsNothingForCompleteMaterialSlots()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(SampleMaterialPath);
        Assert.That(material, Is.Not.Null, $"测试夹具缺失：{SampleMaterialPath}");

        CharacterModelSwitcherValidator.Report report = new CharacterModelSwitcherValidator.Report();
        CharacterModelSwitcherValidator.ValidateMaterialSlots(new[] { material }, "Body", report);

        Assert.That(report.Warnings, Is.Empty);
    }

    // ---- 夹具 ----

    /// <summary>
    /// 构造一个条目：默认在真实的七实模型实例与真实的 Player.asset 基础上组装，
    /// 个别用例再破坏其中一项来命中对应的硬失败。传入 characterPrefab 时复用调用方已建好的实例。
    /// </summary>
    private CharacterModelSwitcherEntry CreateEntry(GameObject characterPrefab = null)
    {
        PlayerSO playerSo = AssetDatabase.LoadAssetAtPath<PlayerSO>(PlayerSoPath);
        Assert.That(playerSo, Is.Not.Null, $"测试夹具缺失：{PlayerSoPath}");

        return new CharacterModelSwitcherEntry
        {
            CharacterPrefab = characterPrefab != null ? characterPrefab : CreateCharacterInstance(),
            Data = playerSo
        };
    }

    /// <summary>
    /// 用 Object.Instantiate 而不是 PrefabUtility.InstantiatePrefab：测试要就地破坏组件，
    /// 在 prefab 实例上破坏会变成 override 并污染资产，普通副本则随 TearDown 一起销毁。
    /// </summary>
    private GameObject CreateCharacterInstance(bool withWeaponAnchor = true)
    {
        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerModelPath);
        Assert.That(modelPrefab, Is.Not.Null, $"测试夹具缺失：{PlayerModelPath}");

        characterInstance = Object.Instantiate(modelPrefab);

        if (withWeaponAnchor)
        {
            new GameObject(CharacterModelSwitcherValidator.WeaponAttackingAnchorName)
                .transform.SetParent(characterInstance.transform, false);
        }

        return characterInstance;
    }

    /// <summary>合成网格：顺序有要求（先顶点，再法线/切线/UV），否则长度校验会失败。</summary>
    private static Mesh BuildMesh(bool withUv, bool withNormals = true, bool withTangents = true)
    {
        Mesh mesh = new Mesh();
        mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };

        if (withNormals)
        {
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up };
        }

        if (withTangents)
        {
            mesh.tangents = new[]
            {
                new Vector4(1f, 0f, 0f, 1f),
                new Vector4(1f, 0f, 0f, 1f),
                new Vector4(1f, 0f, 0f, 1f)
            };
        }

        if (withUv)
        {
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.right };
        }

        return mesh;
    }
}
