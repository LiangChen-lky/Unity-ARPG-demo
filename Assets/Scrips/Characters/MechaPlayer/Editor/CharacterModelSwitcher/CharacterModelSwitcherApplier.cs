using System;
using Animancer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class CharacterModelSwitcherApplier
{
    // 相机注视目标是 Player 的直接子物体，按名字定位；不递归查，避免误中角色预制件里的同名对象。
    private const string CameraLookAtObjectName = "CameraLookAt";

    // 整个切换登记为一个撤销组，一次 Ctrl+Z 完整回退。
    private const string UndoGroupName = "切换角色模型";

        private const string GroundingDataPath = "<GroundingData>k__BackingField";

        private const string MechaDataPath = "<Data>k__BackingField";

    public static void Apply(CharacterModelSwitcherEntry entry)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(nameof(entry));
        }

        if (entry.CharacterPrefab == null)
        {
            throw new InvalidOperationException("条目没有指定角色预制件，无法切换。");
        }

        // 校验目标配置资产。
        if (entry.Data == null)
        {
            throw new InvalidOperationException("条目没有指定 MechaSO，无法确定该角色用哪套机娘参数。");
        }

        // 禁止在运行模式下执行切换。
        // 这是作者侧工具，不做"运行中也硬改"的兜底。
        if (Application.isPlaying)
        {
            throw new InvalidOperationException(
                "请在退出 PlayMode 后再切换角色：PlayMode 下预制件实例状态查询不可靠（会定位不到当前角色，" +
                "导致旧角色不被删除），且场景改动会在退出 PlayMode 时整体丢弃。");
        }

        MechaPlayer mecha = FindMecha();
        Transform mechaRoot = mecha.transform;
        Transform oldCharacter = FindCurrentCharacterRoot(mechaRoot);
        Transform cameraLookAt = FindDirectChild(mechaRoot, CameraLookAtObjectName);

        // 补齐目标预制件的武器挂点。
        EnsureWeaponSocket(entry.CharacterPrefab, mecha);

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoGroupName);

        // 实例化新角色并切换引用后删除旧角色。
        GameObject newCharacter =
            InstantiateCharacterPrefab(entry.CharacterPrefab, mechaRoot, oldCharacter);

        RebindAnimator(mecha, newCharacter);
        RebindPlayerData(mecha, entry);
        WriteBodySize(entry, mecha, cameraLookAt);

        if (oldCharacter != null)
        {
            Undo.DestroyObjectImmediate(oldCharacter.gameObject);
        }

        EditorSceneManager.MarkSceneDirty(mecha.gameObject.scene);
        // 全部写完后统一落盘一次，避免逐个保存触发多次资产导入。
        AssetDatabase.SaveAssets();

        Undo.CollapseUndoOperations(undoGroup);
    }

    private static void EnsureWeaponSocket(GameObject characterPrefab, MechaPlayer mecha)
    {
        MechaWeaponMount mount = mecha.GetComponent<MechaWeaponMount>();

        if (mount == null || mount.WeaponPrefab == null)
        {
            return;
        }

        CharacterModelSwitcherSocketWriter.EnsureSocket(characterPrefab, mount.WeaponPrefab.SocketName);
    }

    #region 位点定位

    private static MechaPlayer FindMecha()
    {
        // 查找场景中的机娘对象。
        MechaPlayer mecha = UnityEngine.Object.FindAnyObjectByType<MechaPlayer>();

        if (mecha == null)
        {
            throw new InvalidOperationException(
                "当前场景里找不到 MechaPlayer 组件，无法切换角色：本工具只服务机娘场景（如 MechaSandbox）。");
        }

        return mecha;
    }

    private static Transform FindCurrentCharacterRoot(Transform mechaRoot)
    {
        Transform found = null;

        foreach (Transform child in mechaRoot)
        {
            if (PrefabUtility.GetPrefabInstanceStatus(child.gameObject)
                != PrefabInstanceStatus.Connected)
            {
                continue;
            }

            if (found != null)
            {
                throw new InvalidOperationException(
                    $"{mechaRoot.name} 下有多个预制件实例子物体（{found.name}、{child.name}），" +
                    "无法确定哪一个是当前角色。");
            }

            found = child;
        }

        // 首次接入角色时允许没有旧实例，此时不做位姿继承。
        return found;
    }

    private static Transform FindDirectChild(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName)
            {
                return child;
            }
        }

        throw new InvalidOperationException($"{parent.name} 下找不到名为 {childName} 的子物体。");
    }

    #endregion

    #region 写入

    private static GameObject InstantiateCharacterPrefab(
        GameObject characterPrefab,
        Transform mechaRoot,
        Transform oldCharacter)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(
            characterPrefab, mechaRoot.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(instance, UndoGroupName);
        instance.transform.SetParent(mechaRoot, false);

        // 继承原角色的局部位姿与层级顺序。
        if (oldCharacter != null)
        {
            instance.transform.localPosition = oldCharacter.localPosition;
            instance.transform.localRotation = oldCharacter.localRotation;
            instance.transform.localScale = oldCharacter.localScale;
            // 保持新角色在原兄弟节点中的位置。
            instance.transform.SetSiblingIndex(oldCharacter.GetSiblingIndex());
        }
        else
        {
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
        }

        return instance;
    }

    private static void RebindAnimator(MechaPlayer mecha, GameObject newCharacter)
    {
        AnimancerComponent animancer = mecha.GetComponent<AnimancerComponent>();

        if (animancer == null)
        {
            throw new InvalidOperationException($"{mecha.name} 上没有 AnimancerComponent。");
        }

        Animator animator = newCharacter.GetComponentInChildren<Animator>(true);

        if (animator == null)
        {
            throw new InvalidOperationException($"{newCharacter.name} 内没有 Animator。");
        }

        WriteObjectReference(animancer, "_Animator", animator);
    }

    private static void RebindPlayerData(MechaPlayer mecha, CharacterModelSwitcherEntry entry)
    {
        WriteObjectReference(mecha, MechaDataPath, entry.Data);
    }

    private static void WriteBodySize(
        CharacterModelSwitcherEntry entry,
        MechaPlayer mecha,
        Transform cameraLookAt)
    {
        SerializedObject serializedMecha = new SerializedObject(mecha);
        SerializedProperty grounding = serializedMecha.FindProperty(GroundingDataPath);

        if (grounding == null)
        {
            throw new InvalidOperationException(
                $"{mecha.name} 上找不到 {GroundingDataPath}，MechaPlayer 的字段结构可能已变更。");
        }

        WriteRelativeFloat(grounding, "defaultHeight", entry.CapsuleHeight);
        WriteRelativeFloat(grounding, "defaultYCenter", entry.CapsuleYCenter);
        WriteRelativeFloat(grounding, "defaultRadius", entry.CapsuleRadius);

        serializedMecha.ApplyModifiedProperties();
        EditorUtility.SetDirty(mecha);

        // 相机注视目标是普通 Transform，直接赋值并登记 Undo 即可。
        Undo.RecordObject(cameraLookAt, UndoGroupName);
        Vector3 lookAtPosition = cameraLookAt.localPosition;
        lookAtPosition.y = entry.CameraLookAtHeight;
        cameraLookAt.localPosition = lookAtPosition;
        EditorUtility.SetDirty(cameraLookAt);
    }

    private static void WriteObjectReference(
        UnityEngine.Object target,
        string propertyPath,
        UnityEngine.Object value)
    {
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(propertyPath);

        if (property == null)
        {
            throw new InvalidOperationException(
                $"{target.name} 上找不到序列化字段 {propertyPath}，字段可能已重命名。");
        }

        Undo.RecordObject(target, UndoGroupName);
        property.objectReferenceValue = value;
        serialized.ApplyModifiedProperties();
        EditorUtility.SetDirty(target);
    }

    private static void WriteRelativeFloat(
        SerializedProperty parent,
        string relativePath,
        float value)
    {
        SerializedProperty property = parent.FindPropertyRelative(relativePath);

        if (property == null)
        {
            throw new InvalidOperationException(
                $"找不到序列化字段 {parent.propertyPath}.{relativePath}，字段可能已重命名。");
        }

        property.floatValue = value;
    }

    #endregion
}
