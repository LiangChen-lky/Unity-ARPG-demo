using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// 角色条目与工具配置的 EditMode 测试，钉住三件事：
/// 身高推导在基线高度上必须逐值还原现状；从真实角色预制件量出的身高是人体量级；
/// 条目的字段（含角色预制件引用）确实进了 Unity 序列化——internal 可序列化类是容易静默丢数据的点。
/// </summary>
public class CharacterModelSwitcherSettingsTests
{
    private const string CharacterPrefabPath =
        "Assets/Prefabs/Characters/Players/七实_无装甲.prefab";

    // ---- 推导：基线高度上必须还原现状 ----

    [Test]
    public void DerivedProportionsReproduceCurrentBaseline()
    {
        CharacterModelSwitcherEntry entry = new CharacterModelSwitcherEntry();

        entry.ApplyDerivedProportions(CharacterModelSwitcherEntry.ReferenceHeight);

        Assert.That(entry.CapsuleHeight, Is.EqualTo(1.6f));
        Assert.That(entry.CapsuleYCenter, Is.EqualTo(0.8f));
        Assert.That(entry.CameraLookAtHeight, Is.EqualTo(1.2f));
        Assert.That(entry.GroundCheckSize, Is.EqualTo(new Vector3(0.25f, 0.2f, 0.25f)));
        Assert.That(entry.GroundCheckCenter, Is.EqualTo(new Vector3(0f, 0.1f, 0f)));
    }

    [Test]
    public void DerivedProportionsScaleLinearlyAndKeepCapsuleRadius()
    {
        CharacterModelSwitcherEntry entry = new CharacterModelSwitcherEntry();

        entry.ApplyDerivedProportions(2f);

        Assert.That(entry.CapsuleHeight, Is.EqualTo(2f));
        Assert.That(entry.CapsuleYCenter, Is.EqualTo(1f));
        // 2 / 1.6 = 1.25 倍
        Assert.That(entry.CameraLookAtHeight, Is.EqualTo(1.5f).Within(0.0001f));
        // 半径有意不参与缩放，保持基线值。
        Assert.That(entry.CapsuleRadius, Is.EqualTo(CharacterModelSwitcherEntry.ReferenceCapsuleRadius));
    }

    [Test]
    public void DeriveProportionsRejectsNonPositiveHeight()
    {
        CharacterModelSwitcherEntry entry = new CharacterModelSwitcherEntry();

        Assert.That(
            () => entry.ApplyDerivedProportions(0f),
            Throws.TypeOf<System.ArgumentOutOfRangeException>());
    }

    // ---- 测量：真实角色预制件的身高 ----

    [Test]
    public void MeasureHeightReportsHumanScaleForRealCharacterPrefab()
    {
        GameObject characterPrefab = LoadCharacterPrefab();

        float height = CharacterModelSwitcherEntry.MeasureHeight(characterPrefab);

        // 实测值 1.61（Body 蒙皮网格包围盒）；与基线 1.6 基本一致，这正是推导能还原现状的原因。
        Assert.That(height, Is.EqualTo(1.61f).Within(0.05f));
    }

    [Test]
    public void MeasureHeightThrowsWhenPrefabHasNoRenderer()
    {
        GameObject empty = new GameObject("NoRenderer");

        Assert.That(
            () => CharacterModelSwitcherEntry.MeasureHeight(empty),
            Throws.TypeOf<System.InvalidOperationException>());

        Object.DestroyImmediate(empty);
    }

    // ---- 配置：增删条目 + 序列化往返（本类唯一一处创建 ScriptableSingleton 实例）----

    [Test]
    public void SettingsManageEntriesAndSurviveSerializationRoundTrip()
    {
        GameObject characterPrefab = LoadCharacterPrefab();

        // CharacterModelSwitcherSettings 是 ScriptableSingleton 子类：若该单例已经在同一个域里被创建过
        // （工具窗口打开着就会），CreateInstance 会打印
        // "[Error] ScriptableSingleton already exists. Did you query the singleton in a constructor?"，
        // 而 EditMode 把未处理日志判成失败。这条日志与"字段能否序列化"无关，
        // 所以显式忽略它——测试不再依赖"本类是不是本域里第一个创建者"这种环境条件。
        CharacterModelSwitcherSettings settings;
        bool previousIgnoreFailingMessages = LogAssert.ignoreFailingMessages;
        LogAssert.ignoreFailingMessages = true;

        try
        {
            settings = ScriptableObject.CreateInstance<CharacterModelSwitcherSettings>();
        }
        finally
        {
            LogAssert.ignoreFailingMessages = previousIgnoreFailingMessages;
        }

        CharacterModelSwitcherEntry entry = settings.AddEntry(characterPrefab);
        entry.DisplayName = "七实";
        entry.CapsuleRadius = 0.18f;

        // 新建条目就按模型身高推导出初值。
        Assert.That(
            entry.CapsuleHeight,
            Is.EqualTo(CharacterModelSwitcherEntry.MeasureHeight(characterPrefab)));
        Assert.That(settings.Entries, Has.Count.EqualTo(1));
        Assert.That(entry.ResolvedDisplayName, Is.EqualTo("七实"));

        string json = EditorJsonUtility.ToJson(settings);

        settings.RemoveEntryAt(0);
        Assert.That(settings.Entries, Is.Empty);

        // 从 JSON 灌回来：既证明字段真的进了 Unity 序列化，也证明列表能还原。
        EditorJsonUtility.FromJsonOverwrite(json, settings);

        Assert.That(settings.Entries, Has.Count.EqualTo(1));
        Assert.That(settings.Entries[0].DisplayName, Is.EqualTo("七实"));
        Assert.That(settings.Entries[0].CapsuleRadius, Is.EqualTo(0.18f));
        Assert.That(settings.Entries[0].CapsuleHeight, Is.EqualTo(entry.CapsuleHeight));
        Assert.That(settings.Entries[0].CameraLookAtHeight, Is.EqualTo(entry.CameraLookAtHeight));
        Assert.That(settings.Entries[0].GroundCheckSize, Is.EqualTo(entry.GroundCheckSize));
        Assert.That(settings.Entries[0].CharacterPrefab, Is.Not.Null);
        Assert.That(
            AssetDatabase.GetAssetPath(settings.Entries[0].CharacterPrefab),
            Is.EqualTo(CharacterPrefabPath));

        // 越界下标属于调用方错误，必须抛而不是静默忽略。
        Assert.That(() => settings.RemoveEntryAt(1), Throws.TypeOf<System.ArgumentOutOfRangeException>());

        Object.DestroyImmediate(settings);
    }

    // ---- 夹具 ----

    private static GameObject LoadCharacterPrefab()
    {
        GameObject characterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPrefabPath);
        Assert.That(characterPrefab, Is.Not.Null, $"测试夹具缺失：{CharacterPrefabPath}");
        return characterPrefab;
    }
}
