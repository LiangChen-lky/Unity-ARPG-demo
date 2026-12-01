using System;
using Animancer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 换角色的写入侧：整个工具里唯一会改场景的类，也是唯一会改角色预制件资产的入口。
/// 场景侧触碰面刻意收得很窄——只动 Player 根下那一坨模型子树、重指 2 条跨边界引用（Animator / MechaSO）、
/// 写 4 个身体尺寸数值；不碰任何运行时脚本、不动布料/碰撞体这些预制件内部绑定（它们随整块替换）。
///
/// 两类写入的撤销语义不同：场景写入进同一个撤销组，一次 Ctrl+Z 完整回退；
/// 预制件写入（补武器挂点）不进撤销组，但幂等——重复切换不会叠出第二个挂点。
///
/// 所有位点定位都按"既有名字 + 既有序列化引用"，**找不到就抛**，不做兜底：
/// 静默跳过只会把引用悬空留到运行时才暴露。
/// </summary>
internal static class CharacterModelSwitcherApplier
{
    // 相机注视目标是 Player 的直接子物体，按名字定位；不递归查，避免误中角色预制件里的同名对象。
    private const string CameraLookAtObjectName = "CameraLookAt";

    // 整个切换登记为一个撤销组，一次 Ctrl+Z 完整回退。
    private const string UndoGroupName = "切换角色模型";

    // 胶囊三个数在 MechaPlayer 组件上的实测路径（取自 MechaSandbox 的 YAML）。
    // GroundingData 的属性是 private set，只能走序列化路径写入。
    private const string GroundingDataPath = "<GroundingData>k__BackingField";

    // 角色配置 SO 的字段是 auto-property，序列化名带尖括号（实测取自场景 YAML）。
    private const string MechaDataPath = "<Data>k__BackingField";

    /// <summary>按条目把场景里的机娘角色整体换成目标角色预制件。</summary>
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

        // MechaSO 是第二道闸：校验器已把它列为硬失败，这里再挡一次，
        // 避免将来有人绕过校验直接调用时把场景写成"新模型配旧角色的参数"。
        if (entry.Data == null)
        {
            throw new InvalidOperationException("条目没有指定 MechaSO，无法确定该角色用哪套机娘参数。");
        }

        // PlayMode 下两条理由都不能接受：一是 PrefabUtility 的实例状态查询在该状态下全部返回 NotAPrefab（实测），
        // "当前角色"会定位失败，于是旧角色不被删除、新角色直接叠加成两个；二是场景改动会在退出 PlayMode 时整体丢弃。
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

        // 补挂点必须在实例化之前：MechaPlayer.Start 会立刻 Remount，模型缺挂点就在那一步炸。
        // 这一步写的是预制件资产（不可撤销，但幂等），与下面整段场景写入分属两类操作。
        EnsureWeaponSocket(entry.CharacterPrefab, mecha);

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoGroupName);

        // 先立新角色、再重指、最后删旧：整个过程里场景始终有一个完整角色，
        // 中途任何一步抛异常也不会留下一具"没有模型的 Player"。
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

    /// <summary>
    /// 按场景里 MechaWeaponMount 实际要用的挂点名补挂点。
    /// 名字从挂载组件读而不是写常量：改 Firearm.SocketName 时挂点名要跟着变，写死就会脱节。
    /// 读不到挂载组件或没配武器时静默跳过——那不是本工具的职责，缺武器是另一条独立报错。
    /// </summary>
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
        // FindAnyObjectByType 而非 FindFirstObjectByType：后者在 Unity 6 已废弃（依赖实例 ID 顺序）。
        MechaPlayer mecha = UnityEngine.Object.FindAnyObjectByType<MechaPlayer>();

        if (mecha == null)
        {
            throw new InvalidOperationException(
                "当前场景里找不到 MechaPlayer 组件，无法切换角色：本工具只服务机娘场景（如 MechaSandbox）。");
        }

        return mecha;
    }

    /// <summary>
    /// 当前角色 = Player 根下"连着预制件"的那个直接子物体。
    /// 场景里 Player 的其它子物体（CameraLookAt / GroundCheck 等）都是普通 GameObject，
    /// 据此可以唯一识别；出现第二个预制件实例说明场景已被手工改乱，直接抛而不是猜。
    /// </summary>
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

        // 局部位姿与缩放属于场景摆放、不属于角色资产：换角色不该把它改掉。
        if (oldCharacter != null)
        {
            instance.transform.localPosition = oldCharacter.localPosition;
            instance.transform.localRotation = oldCharacter.localRotation;
            instance.transform.localScale = oldCharacter.localScale;
            // 兄弟顺序同样属于场景摆放：不继承的话新角色会被追加到末尾，场景 diff 会无谓变大。
            instance.transform.SetSiblingIndex(oldCharacter.GetSiblingIndex());
        }
        else
        {
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
        }

        return instance;
    }

    /// <summary>Animancer 的输出设备就是模型内的 Animator，换模型必须把这条引用指向新实例。</summary>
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

    /// <summary>
    /// 角色配置 SO 必须跟着换：参数是按各自模型的身高与骨骼配置的，沿用旧角色的 SO 会让新角色跑错速度曲线。
    /// 条目之间允许指向同一份 SO（即共用一套配置），所以这里不做"是否与当前相同"的判断，一律写入。
    /// </summary>
    private static void RebindPlayerData(MechaPlayer mecha, CharacterModelSwitcherEntry entry)
    {
        WriteObjectReference(mecha, MechaDataPath, entry.Data);
    }

    /// <summary>
    /// 写 4 个与身高相关的数值：GroundingData 的默认胶囊三个数、相机注视高度。
    /// 刻意不在这里重算实体胶囊——MechaPlayer.OnValidate 与 Awake 都会调 MechaCapsuleSizing 派生，
    /// 所以场景里的 CapsuleCollider 只是派生缓存，不是必须立刻同步的状态。
    /// </summary>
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

    /// <summary>
    /// 统一的序列化字段写入。"找不到属性路径"必须独立报错——
    /// 曾经把"路径失效"误读成"引用为 null"，绝不能让这两种情况共用一个输出。
    /// </summary>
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
