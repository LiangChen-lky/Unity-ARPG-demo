using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 角色模型更换工具的项目级配置：角色列表。
/// 落在 ProjectSettings 下而非 EditorPrefs，理由与 AnimationMotionBakerSettings 一致——
/// 配置属于项目、要进版本控制，窗口只是它的一层视图，不再是配置的权威来源。
/// </summary>
[FilePath(
    "ProjectSettings/CharacterModelSwitcherSettings.asset",
    FilePathAttribute.Location.ProjectFolder)]
internal sealed class CharacterModelSwitcherSettings :
    ScriptableSingleton<CharacterModelSwitcherSettings>
{
    [SerializeField] private List<CharacterModelSwitcherEntry> entries =
        new List<CharacterModelSwitcherEntry>();

    public IReadOnlyList<CharacterModelSwitcherEntry> Entries => entries;

    /// <summary>
    /// 按角色预制件追加一条，并立刻用模型身高把身体尺寸推导成初值。
    /// 只改内存，是否落盘由窗口显式调用 SaveSettings 决定（与烘焙器设置的保存时机一致）。
    /// </summary>
    public CharacterModelSwitcherEntry AddEntry(GameObject characterPrefab)
    {
        if (characterPrefab == null)
        {
            throw new ArgumentNullException(nameof(characterPrefab));
        }

        CharacterModelSwitcherEntry entry = new CharacterModelSwitcherEntry
        {
            CharacterPrefab = characterPrefab
        };

        entry.ApplyDerivedProportions(CharacterModelSwitcherEntry.MeasureHeight(characterPrefab));
        entries.Add(entry);

        return entry;
    }

    /// <summary>移除一条；下标越界属于调用方错误，直接抛而不是静默忽略。</summary>
    public void RemoveEntryAt(int index)
    {
        if (index < 0 || index >= entries.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "条目下标越界。");
        }

        entries.RemoveAt(index);
    }

    /// <summary>将当前配置写入 ProjectSettings，确保关闭窗口或重启 Unity 后仍可恢复。</summary>
    public void SaveSettings()
    {
        Save(true);
    }
}
