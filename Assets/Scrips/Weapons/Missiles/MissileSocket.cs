using System;
using UnityEngine;

public static class MissileSocket
{
    public static Transform Find(Transform root, string socketName)
    {
        if (root == null)
        {
            throw new InvalidOperationException("找不到挂点 " + socketName + "，角色根节点为空。");
        }

        Transform found = null;
        int count = 0;

        // 遍历层级查找同名挂点。
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name != socketName)
            {
                continue;
            }

            found = child;
            count++;

            if (count > 1)
            {
                break;
            }
        }

        // 校验挂点数量唯一性。
        if (count == 0)
        {
            throw new InvalidOperationException(
                "角色模型里找不到名为 " + socketName + " 的节点，导弹没有挂点。");
        }

        if (count > 1)
        {
            throw new InvalidOperationException(
                "角色模型里有多个名为 " + socketName + " 的节点，无法判断导弹该挂哪个。");
        }

        return found;
    }
}
