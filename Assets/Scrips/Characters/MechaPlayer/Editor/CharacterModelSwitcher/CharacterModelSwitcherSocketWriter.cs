using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 武器挂点的预制件写入侧：缺挂点时按 Humanoid 右手骨自动补一个。
/// 与 <see cref="CharacterModelSwitcherApplier"/> 的分工是「资产 vs 场景」——
/// 这里只改角色预制件资产，不碰场景；Applier 在实例化新角色之前调一次，保证换上来的模型一定带挂点。
///
/// 旋转口径是整套规范的核心，见 <see cref="ComputeSocketLocalRotation"/>。
/// </summary>
internal static class CharacterModelSwitcherSocketWriter
{
    /// <summary>
    /// 确保角色预制件里存在指定名字的挂点，缺则建在右手骨下。
    /// 返回 true 表示这次新建了，false 表示本来就有（幂等，重复调用不会叠出第二个）。
    /// 找不到 Animator 或 Humanoid 右手骨直接抛：那种模型本来就播不了动画，补挂点也救不回来。
    /// </summary>
    public static bool EnsureSocket(GameObject characterPrefab, string socketName)
    {
        if (characterPrefab == null)
        {
            throw new ArgumentNullException(nameof(characterPrefab));
        }

        if (string.IsNullOrEmpty(socketName))
        {
            throw new ArgumentException("挂点名不能为空。", nameof(socketName));
        }

        string assetPath = AssetDatabase.GetAssetPath(characterPrefab);

        // 只有预制件资产才能写；场景里的实例、模型 FBX 本身都不该在这里被改。
        if (string.IsNullOrEmpty(assetPath))
        {
            throw new InvalidOperationException(
                characterPrefab.name + " 不是资产，无法写入挂点。请传入角色预制件。");
        }

        GameObject contents = PrefabUtility.LoadPrefabContents(assetPath);

        try
        {
            if (FindByName(contents.transform, socketName) != null)
            {
                return false;
            }

            Transform hand = ResolveRightHand(contents, characterPrefab.name);
            CreateSocket(hand, contents.transform, socketName);

            PrefabUtility.SaveAsPrefabAsset(contents, assetPath);
            return true;
        }
        finally
        {
            // 无论成功还是抛异常都要卸载，否则预制件内容会一直占着临时场景。
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    /// <summary>
    /// 按名找直接或间接子节点；重名是配置错误，直接抛而不是随便挑一个。
    /// 与 <see cref="MechaWeaponMount"/> 运行时的重名判定保持同一口径。
    /// </summary>
    private static Transform FindByName(Transform root, string name)
    {
        Transform found = null;

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name != name)
            {
                continue;
            }

            if (found != null)
            {
                throw new InvalidOperationException(
                    root.name + " 里有多个名为 " + name + " 的节点，无法判断挂点该用哪个。");
            }

            found = child;
        }

        return found;
    }

    /// <summary>
    /// 用 Humanoid 骨骼语义定位右手，而不是按骨骼名匹配——
    /// 各模型的手骨名字完全不同（Cian 是 Hand.R，洁塔薇和七实是 Right wrist），只有 Humanoid 这一层是通用的。
    /// </summary>
    private static Transform ResolveRightHand(GameObject contents, string prefabName)
    {
        Animator animator = contents.GetComponentInChildren<Animator>(true);

        if (animator == null)
        {
            throw new InvalidOperationException(prefabName + " 内没有 Animator，无法定位右手骨。");
        }

        if (animator.avatar == null || !animator.avatar.isHuman)
        {
            throw new InvalidOperationException(
                prefabName + " 的 Avatar 不是有效的 Humanoid，无法按骨骼语义定位右手骨。");
        }

        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        if (hand == null)
        {
            throw new InvalidOperationException(
                prefabName + " 的 Humanoid 映射里没有 RightHand，请检查 Avatar 的手指映射。");
        }

        return hand;
    }

    private static void CreateSocket(Transform hand, Transform root, string socketName)
    {
        GameObject socket = new GameObject(socketName);
        socket.transform.SetParent(hand, false);

        // 位置固定零偏移：握持位置属于个别模型的微调，不纳入规范。
        // 需要时在预制件里手改，自动补出来的节点就是个普通空节点。
        socket.transform.localPosition = Vector3.zero;
        socket.transform.localRotation = ComputeSocketLocalRotation(hand, root);
        socket.transform.localScale = Vector3.one;
    }

    /// <summary>
    /// 挂点的旋转口径：让挂点的 forward 永远指向手骨的骨长方向（Humanoid 的 Hand.up）。
    ///
    /// 为什么用骨长而不是 identity：
    /// Humanoid 重定向只保证「骨头指向哪」一致，不保证绕骨长轴的扭转一致。
    /// 实测同一 Idle 帧，三个角色的手骨 Y 轴（骨长）误差 1~3 度，
    /// 但绕骨长的扭转差 13~41 度——identity 挂点会让枪在三个角色上指向三个方向。
    /// 骨长方向是重定向守恒量，以它为基准，任何姿势、任何动画下挂点都保持对齐。
    ///
    /// 这个等式在动画中恒成立：挂点是手骨的子节点，localRotation 固定，
    /// 所以手骨怎么转它就怎么转，绑定姿势下对齐了骨长，之后任何姿势都对齐。
    /// </summary>
    private static Quaternion ComputeSocketLocalRotation(Transform hand, Transform root)
    {
        Quaternion socketWorldRotation = Quaternion.LookRotation(hand.up.normalized, root.up);

        return Quaternion.Inverse(hand.rotation) * socketWorldRotation;
    }
}
