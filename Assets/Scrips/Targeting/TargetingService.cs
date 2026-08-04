using System.Collections.Generic;
using UnityEngine;

// 纯粹的候选搜索与评分服务：给定原点、相机和参数，返回最合适的锁定目标。
// 不引用 Player、Enemy、Cinemachine 或战斗系统，只依赖 Physics 与传入的 Camera。
public class TargetingService
{
    // 复用同一个缓冲区，避免每次搜索都分配数组；256 足够覆盖近身范围内的候选。
    private readonly Collider[] overlapBuffer = new Collider[256];

    // 以 origin 为中心搜索最靠近屏幕中心的可锁定目标；找不到时返回 null。
    // camera 用于真实的视口投影：既剔除相机后方目标，也据屏幕中心距离评分。
    public Targetable FindBestTarget(
        Vector3 origin,
        Camera camera,
        float searchRadius,
        LayerMask targetLayerMask,
        float maximumViewportDistance)
    {
        if (camera == null)
        {
            return null;
        }

        int count = Physics.OverlapSphereNonAlloc(
            origin, searchRadius, overlapBuffer, targetLayerMask, QueryTriggerInteraction.Ignore);

        Targetable best = null;
        // 评分越小越好：以“到屏幕中心的视口距离”为主，距离原点作为次级排序。
        float bestScore = float.MaxValue;
        float bestDistanceSqr = float.MaxValue;

        Vector3 viewportCenter = new Vector3(0.5f, 0.5f, 0f);

        for (int i = 0; i < count; i++)
        {
            Collider collider = overlapBuffer[i];
            if (collider == null)
            {
                continue;
            }

            // 允许锁定点挂在子碰撞体上，向父级查找 Targetable。
            Targetable targetable = collider.GetComponentInParent<Targetable>();
            if (targetable == null || !targetable.IsAvailable)
            {
                continue;
            }

            Vector3 viewportPoint = camera.WorldToViewportPoint(targetable.LockPoint.position);

            // z <= 0 表示目标在相机平面之后，直接排除。
            if (viewportPoint.z <= 0f)
            {
                continue;
            }

            Vector2 offsetFromCenter = new Vector2(viewportPoint.x - viewportCenter.x, viewportPoint.y - viewportCenter.y);
            float viewportDistance = offsetFromCenter.magnitude;

            if (viewportDistance > maximumViewportDistance)
            {
                continue;
            }

            float distanceSqr = (targetable.LockPoint.position - origin).sqrMagnitude;

            // 主排序：更靠近屏幕中心；视口距离几乎相等时用世界距离决胜。
            if (viewportDistance < bestScore - Mathf.Epsilon ||
                (Mathf.Abs(viewportDistance - bestScore) <= Mathf.Epsilon && distanceSqr < bestDistanceSqr))
            {
                best = targetable;
                bestScore = viewportDistance;
                bestDistanceSqr = distanceSqr;
            }
        }

        // 临时日志
        if (best == null)
        {
            Debug.Log($"锁定搜索：命中碰撞体 {count} 个，无可用目标（可能被层、视口范围或相机后方剔除）");
        }
        else
        {
            Debug.Log($"锁定搜索：命中碰撞体 {count} 个，选中 {best.name}，屏幕中心距离 {bestScore:F3}，世界距离 {Mathf.Sqrt(bestDistanceSqr):F2}");
        }

        return best;
    }
}
