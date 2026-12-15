using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[FilePath(
    "ProjectSettings/CharacterModelSwitcherSettings.asset",
    FilePathAttribute.Location.ProjectFolder)]
internal sealed class CharacterModelSwitcherSettings :
    ScriptableSingleton<CharacterModelSwitcherSettings>
{
    [SerializeField] private List<CharacterModelSwitcherEntry> entries =
        new List<CharacterModelSwitcherEntry>();

    public IReadOnlyList<CharacterModelSwitcherEntry> Entries => entries;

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

    public void RemoveEntryAt(int index)
    {
        if (index < 0 || index >= entries.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "条目下标越界。");
        }

        entries.RemoveAt(index);
    }

    public void SaveSettings()
    {
        Save(true);
    }
}
