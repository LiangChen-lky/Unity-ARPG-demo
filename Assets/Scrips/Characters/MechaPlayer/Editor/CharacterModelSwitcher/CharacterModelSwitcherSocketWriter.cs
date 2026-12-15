using System;
using UnityEditor;
using UnityEngine;

internal static class CharacterModelSwitcherSocketWriter
{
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

        // 将新建挂点局部位置归零。
        socket.transform.localPosition = Vector3.zero;
        socket.transform.localRotation = ComputeSocketLocalRotation(hand, root);
        socket.transform.localScale = Vector3.one;
    }

    private static Quaternion ComputeSocketLocalRotation(Transform hand, Transform root)
    {
        Quaternion socketWorldRotation = Quaternion.LookRotation(hand.up.normalized, root.up);

        return Quaternion.Inverse(hand.rotation) * socketWorldRotation;
    }
}
