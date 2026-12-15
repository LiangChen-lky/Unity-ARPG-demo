using System;
using UnityEditor;
using UnityEngine;

internal sealed class CharacterModelSwitcherWindow : EditorWindow
{
        private const string CollapsePrefsPrefix = "CharacterModelSwitcher.Collapsed.";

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
        EditorGUILayout.LabelField("当前 MechaSO", DescribeCurrentMechaData());

        if (Application.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "PlayMode 中不能切换角色：预制件实例状态查询在该状态下不可靠（会定位不到当前角色），" +
                "且场景改动会在退出 PlayMode 时整体丢弃。请退出 PlayMode 后再操作。",
                MessageType.Warning);
        }

        EditorGUILayout.Space();

        // 直接在配置对象上绘制条目列表。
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
            "切换做四件事：替换 Player 根下的角色预制件实例、重指 Animancer 的 _Animator、" +
            "换上该角色的 MechaSO、写入 GroundingData 的默认胶囊三个数与相机注视高度，" +
            "最后登记成一个撤销组。\n" +
            "场景里的 CapsuleCollider 是 MechaCapsuleSizing 的派生值，工具不直接写它；" +
            "角色预制件内部的一切（布料 rootBones、碰撞体、BoneRenderer、材质槽）随整块替换，不需要重指。",
            MessageType.Info);
    }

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
                entry.Data = (MechaSO)EditorGUILayout.ObjectField(
            "角色 MechaSO", entry.Data, typeof(MechaSO), false);

        // 这三项写进 GroundingData，存的是未扣迈步间隙的默认值；实体胶囊由 MechaCapsuleSizing 派生。
        entry.CapsuleHeight = EditorGUILayout.FloatField("默认身高", entry.CapsuleHeight);
        entry.CapsuleYCenter = EditorGUILayout.FloatField("默认中心高度", entry.CapsuleYCenter);
        entry.CapsuleRadius = EditorGUILayout.FloatField("胶囊半径", entry.CapsuleRadius);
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

    private void SwitchTo(CharacterModelSwitcherSettings settings, CharacterModelSwitcherEntry entry)
    {
        // 条目缺角色预制件或缺 MechaSO 都属于硬失败，统一由校验器列出，窗口不再单独预判一遍。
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
            // 保存切换后的配置资产。
            settings.SaveSettings();
            ShowNotification(new GUIContent($"已切换到 {entry.ResolvedDisplayName}"));
        }
        catch (Exception exception)
        {
            // 输出完整异常信息便于定位缺失位点。
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("切换失败", exception.Message, "确定");
        }
    }

    private static string DescribeCurrentCharacter(CharacterModelSwitcherSettings settings)
    {
        // 运行模式下不查询场景预制件实例状态。
        if (Application.isPlaying)
        {
            return "PlayMode 中不识别（实例状态查询在该状态下不可靠），退出 PlayMode 后恢复";
        }

        MechaPlayer mecha = UnityEngine.Object.FindAnyObjectByType<MechaPlayer>();

        if (mecha == null)
        {
            return "场景里找不到 MechaPlayer";
        }

        Transform characterRoot = null;

        foreach (Transform child in mecha.transform)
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

    private static string DescribeCurrentMechaData()
    {
        MechaPlayer mecha = UnityEngine.Object.FindAnyObjectByType<MechaPlayer>();

        if (mecha == null)
        {
            return "场景里找不到 MechaPlayer";
        }

        MechaSO data = mecha.Data;

        return data == null ? "<空>" : $"{data.name}（{AssetDatabase.GetAssetPath(data)}）";
    }
}
