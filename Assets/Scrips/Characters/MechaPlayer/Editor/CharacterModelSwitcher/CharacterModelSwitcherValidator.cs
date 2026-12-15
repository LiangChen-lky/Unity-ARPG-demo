using System;
using System.Collections.Generic;
using UnityEngine;

internal static class CharacterModelSwitcherValidator
{
        private const string WeaponSocketName = "WeaponSocket";

    internal sealed class Report
    {
        internal readonly List<string> HardFailures = new List<string>();
        internal readonly List<string> Warnings = new List<string>();

        internal bool HasHardFailure => HardFailures.Count > 0;
    }

    internal static Report Validate(CharacterModelSwitcherEntry entry)
    {
        if (entry == null)
        {
            throw new ArgumentNullException(nameof(entry));
        }

        Report report = new Report();

        // MechaSO 决定该角色用哪套机娘参数与动画配置，缺了它切换没有意义。
        if (entry.Data == null)
        {
            report.HardFailures.Add(
                $"{entry.ResolvedDisplayName}: 没有指定 MechaSO，无法确定该角色用哪套机娘参数。");
        }

        if (entry.CharacterPrefab == null)
        {
            report.HardFailures.Add("该条目没有指定角色预制件，预制件相关的检查无从进行。");
            return report;
        }

        ValidateAnimator(entry.CharacterPrefab, report);
        ValidateRenderers(entry.CharacterPrefab, report);
        ValidateWeaponSocket(entry.CharacterPrefab, report);

        return report;
    }

    private static void ValidateWeaponSocket(GameObject characterPrefab, Report report)
    {
        foreach (Transform child in characterPrefab.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == WeaponSocketName)
            {
                return;
            }
        }

        report.Warnings.Add(
            $"{characterPrefab.name}: 没有 {WeaponSocketName} 挂点，" +
            "切换时会自动在 Humanoid 右手骨下补一个（沿手骨方向，位置零偏移）。");
    }

    private static void ValidateAnimator(GameObject characterPrefab, Report report)
    {
        Animator animator = characterPrefab.GetComponentInChildren<Animator>(true);

        if (animator == null)
        {
            report.HardFailures.Add($"{characterPrefab.name}: 预制件内没有 Animator，Animancer 没有动画输出设备。");
            return;
        }

        Avatar avatar = animator.avatar;

        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            report.HardFailures.Add(
                $"{GetPath(animator.transform, characterPrefab)}: Avatar 缺失或不是有效的 Humanoid，" +
                "现有动画全是 Humanoid 肌肉曲线，无法重定向，角色不会播放动画。");
        }
    }

    private static void ValidateRenderers(GameObject characterPrefab, Report report)
    {
        SkinnedMeshRenderer[] renderers =
            characterPrefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);

        if (renderers.Length == 0)
        {
            report.HardFailures.Add(
                $"{characterPrefab.name}: 预制件内没有 SkinnedMeshRenderer，角色没有可渲染的蒙皮网格。");
            return;
        }

        foreach (SkinnedMeshRenderer renderer in renderers)
        {
            string path = GetPath(renderer.transform, characterPrefab);

            if (renderer.sharedMesh == null)
            {
                report.HardFailures.Add($"{path}: SkinnedMeshRenderer 的 sharedMesh 为空。");
                continue;
            }

            ValidateMesh(renderer.sharedMesh, path, report);
            ValidateMaterialSlots(renderer.sharedMaterials, path, report);
        }
    }

    internal static void ValidateMesh(Mesh mesh, string path, Report report)
    {
        if (mesh.uv.Length == 0)
        {
            report.HardFailures.Add($"{path}: 网格缺少 UV0，toon 着色器只读 UV0，贴图会全错。");
        }

        if (mesh.normals.Length == 0 || mesh.tangents.Length == 0)
        {
            report.Warnings.Add($"{path}: 网格缺少法线或切线，描边会不正常。");
        }
    }

    internal static void ValidateMaterialSlots(Material[] materials, string path, Report report)
    {
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] == null)
            {
                report.Warnings.Add($"{path}: 材质槽 [{i}] 为空，该子网格会渲染异常。");
            }
        }
    }

    private static string GetPath(Transform target, GameObject root)
    {
        string path = target.name;

        for (Transform current = target.parent;
             current != null && current != root.transform;
             current = current.parent)
        {
            path = $"{current.name}/{path}";
        }

        return path;
    }
}
