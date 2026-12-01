using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 角色条目的契约校验（角色预制件 + MechaSO）：只读资产、不访问场景，因此可以脱离场景在 EditMode 里独立测试。
/// 结果分两级——硬失败会让角色不能正常运行（必须中止切换），警告只影响表现（可以继续）。
/// 这里只负责"判定并列出问题"，不做任何兜底修复；中止与提示由调用方（工具窗口）负责。
/// </summary>
internal static class CharacterModelSwitcherValidator
{
    // 武器挂点的约定名。与 Firearm.SocketName 的默认值一致；
    // 这里只用于"有没有"的提示，实际补挂点由 Applier 从 MechaWeaponMount 读真实名字。
    private const string WeaponSocketName = "WeaponSocket";

    /// <summary>校验报告：硬失败为空才允许切换。</summary>
    internal sealed class Report
    {
        internal readonly List<string> HardFailures = new List<string>();
        internal readonly List<string> Warnings = new List<string>();

        internal bool HasHardFailure => HardFailures.Count > 0;
    }

    /// <summary>
    /// 对条目跑完整校验。entry 本身为空属于调用方错误，直接抛；
    /// 而"没填角色预制件 / 没填 MechaSO"是可以被作者修好的数据问题，归入硬失败一并列出而不是抛异常——
    /// 这样窗口能把所有问题一次报全。
    /// </summary>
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

    /// <summary>
    /// 武器挂点只给警告不给硬失败：缺它只会在 MechaPlayer.Start 抛错，角色本身仍可正常加载；
    /// 而且切换时 Applier 会自动补一个，报硬失败反而把能自愈的情况挡在门外。
    /// </summary>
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

    /// <summary>
    /// Animancer 的输出设备就是模型内的 Animator，而现有 clip 全是 Humanoid 肌肉曲线
    /// （classID 95、path 为空），没有合法的 Humanoid Avatar 就无法重定向——角色会完全不动，
    /// 所以判为硬失败。注意 Animator Controller 不参与判定：玩家的控制器位是空的，动画全走 Animancer。
    /// </summary>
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

    /// <summary>遍历预制件内所有蒙皮网格：缺 UV0 是硬失败，缺法线/切线或材质槽为空只给警告。</summary>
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

    /// <summary>
    /// 网格数据检查。拆成独立方法是为了能脱离 Renderer 与场景直接测（传合成 Mesh 即可）。
    /// UV0 缺失会让 toon 着色器整个取样错位，算硬失败；法线/切线只影响描边观感。
    /// </summary>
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

    /// <summary>材质槽检查（同样拆成纯函数以便单测）：空槽只是表现层问题，给警告。</summary>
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

    /// <summary>拼出相对预制件根的层级路径，让报错信息能被直接定位到对象。</summary>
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
