using System;
using Animancer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 换角色的场景写入侧：整个工具里**唯一**会改动场景的类。
/// 触碰面刻意收得很窄——只动 Player 根下那一坨模型子树、重指 3 条跨边界引用（Animator / 武器攻击挂点 / PlayerSO）、写 4 组身体尺寸数值；
/// 不碰任何运行时脚本、不动布料/碰撞体/挂点这些预制件内部绑定（它们随整块替换）。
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

    // 胶囊三个数在 Player 组件上的实测路径（取自 SampleScene 的 YAML）。
    // DefaultColliderData 的属性是 private set，只能走序列化路径写入。
    private const string DefaultColliderDataPath =
        "<ColliderUtility>k__BackingField.<DefaultColliderData>k__BackingField";

    // 武器控制器的攻击挂点字段是 auto-property，序列化名带尖括号（实测确认）。
    private const string WeaponAttackingPositionPath = "<WeaponAttackingPosition>k__BackingField";

    // 角色配置 SO 的字段同样是 auto-property（实测取自场景 YAML）。
    private const string PlayerDataPath = "<Data>k__BackingField";

    /// <summary>按条目把场景里的玩家角色整体换成目标角色预制件。</summary>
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

        // PlayerSO 是第二道闸：校验器已把它列为硬失败，这里再挡一次，
        // 避免将来有人绕过校验直接调用时把场景写成"新模型配旧角色的曲线"。
        if (entry.Data == null)
        {
            throw new InvalidOperationException("条目没有指定 PlayerSO，无法确定该角色用哪套动画配置。");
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

        Player player = FindPlayer();
        Transform playerRoot = player.transform;
        Transform oldCharacter = FindCurrentCharacterRoot(playerRoot);
        Transform cameraLookAt = FindDirectChild(playerRoot, CameraLookAtObjectName);
        BoxCollider groundCheckCollider = ReadGroundCheckCollider(player);

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoGroupName);

        // 先立新角色、再重指、最后删旧：整个过程里场景始终有一个完整角色，
        // 中途任何一步抛异常也不会留下一具"没有模型的 Player"。
        GameObject newCharacter =
            InstantiateCharacterPrefab(entry.CharacterPrefab, playerRoot, oldCharacter);

        RebindAnimator(player, newCharacter);
        RebindPlayerData(player, entry);
        RebindWeaponAttackingAnchor(player, newCharacter);
        WriteBodySize(entry, player, cameraLookAt, groundCheckCollider);

        if (oldCharacter != null)
        {
            Undo.DestroyObjectImmediate(oldCharacter.gameObject);
        }

        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        // 全部写完后统一落盘一次，避免逐个保存触发多次资产导入。
        AssetDatabase.SaveAssets();

        Undo.CollapseUndoOperations(undoGroup);
    }

    #region 位点定位

    private static Player FindPlayer()
    {
        // FindAnyObjectByType 而非 FindFirstObjectByType：后者在 Unity 6 已废弃（依赖实例 ID 顺序）。
        Player player = UnityEngine.Object.FindAnyObjectByType<Player>();

        if (player == null)
        {
            throw new InvalidOperationException("当前场景里找不到 Player 组件，无法切换角色。");
        }

        return player;
    }

    /// <summary>
    /// 当前角色 = Player 根下"连着预制件"的那个直接子物体。
    /// 场景里 Player 的其它子物体（CameraLookAt / WeaponIdling / GroundCheck）都是普通 GameObject，
    /// 据此可以唯一识别；出现第二个预制件实例说明场景已被手工改乱，直接抛而不是猜。
    /// </summary>
    private static Transform FindCurrentCharacterRoot(Transform playerRoot)
    {
        Transform found = null;

        foreach (Transform child in playerRoot)
        {
            if (PrefabUtility.GetPrefabInstanceStatus(child.gameObject)
                != PrefabInstanceStatus.Connected)
            {
                continue;
            }

            if (found != null)
            {
                throw new InvalidOperationException(
                    $"{playerRoot.name} 下有多个预制件实例子物体（{found.name}、{child.name}），" +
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

    /// <summary>地面检测盒直接从 Player 已有的序列化引用读，不按名字找，避免换名字就失效。</summary>
    private static BoxCollider ReadGroundCheckCollider(Player player)
    {
        PlayerTriggerColliderData triggerData = player.ColliderUtility.TriggerColliderData;

        if (triggerData == null || triggerData.GroundCheckCollider == null)
        {
            throw new InvalidOperationException(
                $"{player.name} 的 ColliderUtility.TriggerColliderData.GroundCheckCollider 没有配置。");
        }

        return triggerData.GroundCheckCollider;
    }

    /// <summary>
    /// 武器控制器从 Player 的 weaponControllerSource 私有字段读。
    /// 不转型成具体武器类：运行时特意只依赖 IWeaponController，编辑器工具也没必要反过来拉紧耦合。
    /// </summary>
    private static MonoBehaviour ReadWeaponControllerSource(Player player)
    {
        SerializedObject serializedPlayer = new SerializedObject(player);
        SerializedProperty property = serializedPlayer.FindProperty("weaponControllerSource");

        if (property == null)
        {
            throw new InvalidOperationException(
                $"{player.name} 上找不到序列化字段 weaponControllerSource，字段可能已重命名。");
        }

        MonoBehaviour weapon = property.objectReferenceValue as MonoBehaviour;

        if (weapon == null)
        {
            throw new InvalidOperationException($"{player.name} 的 weaponControllerSource 没有指向武器控制器。");
        }

        return weapon;
    }

    #endregion

    #region 写入

    private static GameObject InstantiateCharacterPrefab(
        GameObject characterPrefab,
        Transform playerRoot,
        Transform oldCharacter)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(
            characterPrefab, playerRoot.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(instance, UndoGroupName);
        instance.transform.SetParent(playerRoot, false);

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
    private static void RebindAnimator(Player player, GameObject newCharacter)
    {
        AnimancerComponent animancer = player.GetComponent<AnimancerComponent>();

        if (animancer == null)
        {
            throw new InvalidOperationException($"{player.name} 上没有 AnimancerComponent。");
        }

        Animator animator = newCharacter.GetComponentInChildren<Animator>(true);

        if (animator == null)
        {
            throw new InvalidOperationException($"{newCharacter.name} 内没有 Animator。");
        }

        WriteObjectReference(animancer, "_Animator", animator);
    }

    /// <summary>
    /// 角色配置 SO 必须跟着换：速度曲线是按各自模型的身高烘焙的绝对值
    /// （humanoid root motion 按 humanScale 等比缩放，实测两模型位移比为 1.13806），
    /// 沿用旧角色的曲线会让身高不同的角色脚步打滑。
    /// 条目之间允许指向同一份 SO（即共用一套配置），所以这里不做"是否与当前相同"的判断，一律写入。
    /// </summary>
    private static void RebindPlayerData(Player player, CharacterModelSwitcherEntry entry)
    {
        WriteObjectReference(player, PlayerDataPath, entry.Data);
    }

    /// <summary>
    /// 攻击挂点必须重指：它挂在角色预制件内的右手腕骨骼下，换角色后旧对象随之销毁。
    /// （收刀挂点在 Player 根下，不在此列。）
    /// </summary>
    private static void RebindWeaponAttackingAnchor(Player player, GameObject newCharacter)
    {
        Transform anchor = CharacterModelSwitcherValidator.FindDescendant(
            newCharacter.transform,
            CharacterModelSwitcherValidator.WeaponAttackingAnchorName);

        if (anchor == null)
        {
            throw new InvalidOperationException(
                $"{newCharacter.name} 内找不到 {CharacterModelSwitcherValidator.WeaponAttackingAnchorName} 挂点。");
        }

        WriteObjectReference(ReadWeaponControllerSource(player), WeaponAttackingPositionPath, anchor);
    }

    /// <summary>
    /// 写 4 组与身高相关的数值：胶囊三个数、相机注视高度、地面检测盒尺寸。
    /// 刻意不在这里调用 CalculateCapsuleColliderDimensions——Player.OnValidate 会重算胶囊实体，
    /// 而运行时 Awake 无论如何都会重算，所以场景里的胶囊数值只是派生缓存，不是必须立刻同步的状态。
    /// </summary>
    private static void WriteBodySize(
        CharacterModelSwitcherEntry entry,
        Player player,
        Transform cameraLookAt,
        BoxCollider groundCheckCollider)
    {
        SerializedObject serializedPlayer = new SerializedObject(player);
        SerializedProperty capsule = serializedPlayer.FindProperty(DefaultColliderDataPath);

        if (capsule == null)
        {
            throw new InvalidOperationException(
                $"{player.name} 上找不到 {DefaultColliderDataPath}，ColliderUtility 的字段结构可能已变更。");
        }

        WriteRelativeFloat(capsule, "<Height>k__BackingField", entry.CapsuleHeight);
        WriteRelativeFloat(capsule, "<YCenter>k__BackingField", entry.CapsuleYCenter);
        WriteRelativeFloat(capsule, "<Radius>k__BackingField", entry.CapsuleRadius);

        serializedPlayer.ApplyModifiedProperties();
        EditorUtility.SetDirty(player);

        // 相机注视高度与地面检测盒是普通 Transform / BoxCollider，直接赋值并各自登记 Undo 即可。
        Undo.RecordObject(cameraLookAt, UndoGroupName);
        Vector3 lookAtPosition = cameraLookAt.localPosition;
        lookAtPosition.y = entry.CameraLookAtHeight;
        cameraLookAt.localPosition = lookAtPosition;
        EditorUtility.SetDirty(cameraLookAt);

        Undo.RecordObject(groundCheckCollider, UndoGroupName);
        groundCheckCollider.size = entry.GroundCheckSize;
        groundCheckCollider.center = entry.GroundCheckCenter;
        EditorUtility.SetDirty(groundCheckCollider);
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
