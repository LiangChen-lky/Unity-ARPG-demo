using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 角色模型更换工具的编辑器入口：维护角色列表，并在校验通过后把场景里的玩家角色整体切换到选中条目。
/// 列表数据存放在 <see cref="CharacterModelSwitcherSettings"/>（项目级配置），窗口只是它的一层视图；
/// 真正的场景改动全部交给 <see cref="CharacterModelSwitcherApplier"/>，窗口本身不碰场景对象。
/// </summary>
internal sealed class CharacterModelSwitcherWindow : EditorWindow
{
    // 折叠状态的 EditorPrefs 键前缀。折叠属于"某个使用者自己的视图状态"，不是项目配置，
    // 所以刻意不写进 CharacterModelSwitcherSettings——那个资产进版本控制，
    // 把各人的折叠选择混进去只会制造无意义的 diff 冲突。
    private const string CollapsePrefsPrefix = "CharacterModelSwitcher.Collapsed.";

    // 仅界面用的临时输入，不属于配置。私有字段不会被 EditorWindow 序列化，域重载后自然清空。
    private GameObject newCharacterPrefab;
    private Vector2 entryScroll;

    [MenuItem("Tools/Characters/Character Model Switcher")]
    public static void ShowWindow()
    {
        GetWindow<CharacterModelSwitcherWindow>("Character Switcher");
    }

    private void OnGUI()
    {
        CharacterModelSwitcherSettings settings = CharacterModelSwitcherSettings.instance;

        EditorGUILayout.LabelField("角色模型更换", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("当前角色", DescribeCurrentCharacter(settings));
        EditorGUILayout.LabelField("当前 PlayerSO", DescribeCurrentPlayerData());

        if (Application.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "PlayMode 中不能切换角色：预制件实例状态查询在该状态下不可靠（会定位不到当前角色），" +
                "且场景改动会在退出 PlayMode 时整体丢弃。请退出 PlayMode 后再操作。",
                MessageType.Warning);
        }

        EditorGUILayout.Space();

        // 条目字段直接在配置对象上编辑：条目就是每角色数值的唯一权威来源，不再做窗口侧的副本，
        // 免得出现"窗口显示的值"和"落盘的值"两份。
        int removeIndex = -1;
        EditorGUI.BeginChangeCheck();

        entryScroll = EditorGUILayout.BeginScrollView(entryScroll, GUILayout.MinHeight(120f));

        for (int index = 0; index < settings.Entries.Count; index++)
        {
            DrawEntry(settings, index, ref removeIndex);
        }

        EditorGUILayout.EndScrollView();

        if (EditorGUI.EndChangeCheck())
        {
            settings.SaveSettings();
        }

        // 列表增删会改变遍历结构，统一放到绘制结束之后再执行。
        if (removeIndex >= 0)
        {
            settings.RemoveEntryAt(removeIndex);
            settings.SaveSettings();
        }

        EditorGUILayout.Space();
        DrawAddEntry(settings);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "切换做四件事：替换 Player 根下的角色预制件实例、重指 Animancer 的 _Animator 与武器的攻击挂点、" +
            "换上该角色的 PlayerSO（曲线按各自身高烘焙）、写入胶囊/相机注视高度/地面检测盒三组数值，" +
            "最后登记成一个撤销组。\n" +
            "角色预制件内部的一切（布料 rootBones、碰撞体、BoneRenderer、材质槽）随整块替换，不需要重指。",
            MessageType.Info);
    }

    /// <summary>
    /// 绘制一个角色条目：标题行本身是可点击的折叠开关，展开后才画属性与操作按钮。
    /// 折叠只影响呈现，不影响数据——条目即使被折叠也照常参与切换与落盘。
    /// </summary>
    private void DrawEntry(
        CharacterModelSwitcherSettings settings,
        int index,
        ref int removeIndex)
    {
        CharacterModelSwitcherEntry entry = settings.Entries[index];
        string collapseKey = GetCollapsePrefsKey(entry, index);

        bool wasExpanded = !EditorPrefs.GetBool(collapseKey, false);
        bool isExpanded = EditorGUILayout.Foldout(
            wasExpanded,
            $"角色 {index + 1}：{entry.ResolvedDisplayName}",
            true);

        if (isExpanded != wasExpanded)
        {
            // 存"是否折叠"，于是没有记录过的条目（新加的、或换了预制件的）默认展开。
            EditorPrefs.SetBool(collapseKey, !isExpanded);
        }

        if (!isExpanded)
        {
            EditorGUILayout.Space();
            return;
        }

        entry.DisplayName = EditorGUILayout.TextField("显示名", entry.DisplayName);
        entry.CharacterPrefab = (GameObject)EditorGUILayout.ObjectField(
            "角色预制件", entry.CharacterPrefab, typeof(GameObject), false);
        // 必填：留空会让"切回该角色"时无法确定 Player.Data 该指向哪一份，校验器会按硬失败拒绝。
        // 多个条目填同一份即表示共用一套动画配置（曲线按各自模型身高烘焙）。
        entry.Data = (PlayerSO)EditorGUILayout.ObjectField(
            "角色配置 SO", entry.Data, typeof(PlayerSO), false);

        entry.CapsuleHeight = EditorGUILayout.FloatField("胶囊高度", entry.CapsuleHeight);
        entry.CapsuleYCenter = EditorGUILayout.FloatField("胶囊中心高度", entry.CapsuleYCenter);
        entry.CapsuleRadius = EditorGUILayout.FloatField("胶囊半径", entry.CapsuleRadius);
        entry.GroundCheckSize = EditorGUILayout.Vector3Field("地面检测盒尺寸", entry.GroundCheckSize);
        entry.GroundCheckCenter = EditorGUILayout.Vector3Field("地面检测盒中心", entry.GroundCheckCenter);
        entry.CameraLookAtHeight = EditorGUILayout.FloatField("相机注视高度", entry.CameraLookAtHeight);

        using (new EditorGUILayout.HorizontalScope())
        {
            // 推导只在新增角色时用一次，之后数值允许人工覆盖，所以做成显式按钮而不是自动跟随。
            using (new EditorGUI.DisabledScope(entry.CharacterPrefab == null || Application.isPlaying))
            {
                if (GUILayout.Button("按模型身高推导", GUILayout.Width(140f)))
                {
                    entry.ApplyDerivedProportions(
                        CharacterModelSwitcherEntry.MeasureHeight(entry.CharacterPrefab));
                    settings.SaveSettings();
                }

                if (GUILayout.Button("切换到此角色", GUILayout.Height(24f)))
                {
                    SwitchTo(settings, entry);
                }
            }

            if (GUILayout.Button("移除", GUILayout.Width(48f)))
            {
                removeIndex = index;
            }
        }

        EditorGUILayout.Space();
    }

    /// <summary>
    /// 折叠状态的记忆键：优先用角色预制件的 GUID——改显示名、调列表顺序都不会让它失忆；
    /// 条目还没指定预制件时退回用下标，此时键不稳定但条目本身也还没成形。
    /// </summary>
    private static string GetCollapsePrefsKey(CharacterModelSwitcherEntry entry, int index)
    {
        string identity = $"entry{index}";

        if (entry.CharacterPrefab != null)
        {
            string guid = AssetDatabase.AssetPathToGUID(
                AssetDatabase.GetAssetPath(entry.CharacterPrefab));

            if (!string.IsNullOrEmpty(guid))
            {
                identity = guid;
            }
        }

        return CollapsePrefsPrefix + identity;
    }

    /// <summary>添加新角色：按角色预制件追加一条，并立刻用模型身高推导出初值。</summary>
    private void DrawAddEntry(CharacterModelSwitcherSettings settings)
    {
        EditorGUILayout.LabelField("添加角色", EditorStyles.boldLabel);

        newCharacterPrefab = (GameObject)EditorGUILayout.ObjectField(
            "角色预制件", newCharacterPrefab, typeof(GameObject), false);

        using (new EditorGUI.DisabledScope(newCharacterPrefab == null))
        {
            if (GUILayout.Button("添加并推导初值", GUILayout.Height(28f)))
            {
                settings.AddEntry(newCharacterPrefab);
                settings.SaveSettings();
                newCharacterPrefab = null;
            }
        }
    }

    /// <summary>
    /// 切换到条目对应的角色。
    /// 两级处置：硬失败一律中止（不提供覆盖开关，这些问题会让角色根本不能正常运行）；
    /// 只有警告时列出问题并要求显式确认，因为"这角色还不完整但就是要先用"属于作者的判断。
    /// </summary>
    private void SwitchTo(CharacterModelSwitcherSettings settings, CharacterModelSwitcherEntry entry)
    {
        // 条目缺角色预制件或缺 PlayerSO 都属于硬失败，统一由校验器列出，窗口不再单独预判一遍。
        CharacterModelSwitcherValidator.Report report =
            CharacterModelSwitcherValidator.Validate(entry);

        if (report.HasHardFailure)
        {
            string hardFailures = string.Join("\n", report.HardFailures);
            Debug.LogError($"角色预制件不满足契约，切换已中止：\n{hardFailures}");
            EditorUtility.DisplayDialog(
                "无法切换：角色预制件不满足契约", hardFailures, "知道了");
            return;
        }

        if (report.Warnings.Count > 0)
        {
            string warnings = string.Join("\n", report.Warnings);

            if (!EditorUtility.DisplayDialog(
                    "切换前请确认", $"{warnings}\n\n仍要继续切换吗？", "继续", "取消"))
            {
                return;
            }
        }

        try
        {
            CharacterModelSwitcherApplier.Apply(entry);
            // 切换成功后落盘：条目里的数值可能刚被编辑过，确保下次打开窗口拿到的是同一份。
            settings.SaveSettings();
            ShowNotification(new GUIContent($"已切换到 {entry.ResolvedDisplayName}"));
        }
        catch (Exception exception)
        {
            // 定位失败属于场景被手工改乱，报出原始异常而不是吞掉：它带着具体是哪个位点找不到。
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("切换失败", exception.Message, "确定");
        }
    }

    /// <summary>
    /// 显示当前挂着的角色：取 Player 根下连着预制件的直接子物体，再按资产路径反查列表条目。
    /// 这里只是显示，取第一个匹配即可；"多于一个"的判定由 Applier 负责（它会直接抛）。
    /// </summary>
    private static string DescribeCurrentCharacter(CharacterModelSwitcherSettings settings)
    {
        // PlayMode 下 PrefabUtility 的实例状态查询不可靠，硬查只会误报"没有角色预制件实例"，
        // 不如直接说明原因，免得让人以为场景里真的没挂角色。
        if (Application.isPlaying)
        {
            return "PlayMode 中不识别（实例状态查询在该状态下不可靠），退出 PlayMode 后恢复";
        }

        Player player = UnityEngine.Object.FindAnyObjectByType<Player>();

        if (player == null)
        {
            return "场景里找不到 Player";
        }

        Transform characterRoot = null;

        foreach (Transform child in player.transform)
        {
            if (PrefabUtility.GetPrefabInstanceStatus(child.gameObject)
                == PrefabInstanceStatus.Connected)
            {
                characterRoot = child;
                break;
            }
        }

        if (characterRoot == null)
        {
            return "Player 下没有角色预制件实例";
        }

        string characterPath =
            PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(characterRoot.gameObject);

        foreach (CharacterModelSwitcherEntry entry in settings.Entries)
        {
            if (entry.CharacterPrefab != null
                && AssetDatabase.GetAssetPath(entry.CharacterPrefab) == characterPath)
            {
                return $"{entry.ResolvedDisplayName}（{characterPath}）";
            }
        }

        return $"未识别（{characterPath}），它不在下面的列表里";
    }

    /// <summary>
    /// 显示 Player 组件当下挂着的 PlayerSO。切换会连它一起换，单独列出来是为了让人一眼确认
    /// "模型换了、配置也换了"，而不必去场景里点开 Player 组件看。
    /// 直接读 Player.Data（公开只读属性），不经过序列化路径——它在编辑期与 PlayMode 下都可用。
    /// </summary>
    private static string DescribeCurrentPlayerData()
    {
        Player player = UnityEngine.Object.FindAnyObjectByType<Player>();

        if (player == null)
        {
            return "场景里找不到 Player";
        }

        PlayerSO data = player.Data;

        return data == null ? "<空>" : $"{data.name}（{AssetDatabase.GetAssetPath(data)}）";
    }
}
