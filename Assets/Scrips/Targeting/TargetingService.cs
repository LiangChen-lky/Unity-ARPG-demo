using System.Collections.Generic;
using UnityEngine;

// 纯粹的候选搜索与评分服务：给定原点、相机和参数，返回最合适的锁定目标。
// 不引用 Player、Enemy、Cinemachine 或战斗系统，只依赖 Physics 与传入的 Camera。
public class TargetingService
{
    // 复用同一个缓冲区，避免每次搜索都分配数组；256 足够覆盖近身范围内的候选。
    private readonly Collider[] overlapBuffer = new Collider[256];

    // 本轮候选数量，由 CollectCandidates 写入、PickBestInRect 读取。
    private int candidateCount;

    // 视口距离视为打平的容差，折算到 1920 px 宽约 1 像素。
    private const float ViewportTieTolerance = 5e-4f;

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

        return best;
    }

    // 收集以 origin 为球心、maximumDistance 为半径内的碰撞体，作为本轮候选。
    private void CollectCandidates(Vector3 origin, float maximumDistance, LayerMask targetLayerMask)
    {
        candidateCount = Physics.OverlapSphereNonAlloc(
            origin, maximumDistance, overlapBuffer, targetLayerMask, QueryTriggerInteraction.Ignore);
    }

    // 目标是否落在视口矩形内；矩形以屏幕中心为中心，尺寸由 viewportSize 给出。
    private static bool TryGetViewportOffset(
        Camera camera, Vector2 viewportSize, Targetable targetable, out Vector2 offset)
    {
        offset = Vector2.zero;

        if (camera == null || targetable == null)
        {
            return false;
        }

        Vector3 viewportPoint = camera.WorldToViewportPoint(targetable.LockPoint.position);

        // z <= 0 表示目标在相机平面之后，视口坐标会翻转，按出框处理。
        if (viewportPoint.z <= 0f)
        {
            return false;
        }

        offset = new Vector2(viewportPoint.x - 0.5f, viewportPoint.y - 0.5f);
        return Mathf.Abs(offset.x) <= viewportSize.x * 0.5f
            && Mathf.Abs(offset.y) <= viewportSize.y * 0.5f;
    }

    // 矩形内、距 origin 不超过 maximumDistance 的最佳候选；没有时返回 null。
    public Targetable FindBestTargetInRect(
        Vector3 origin,
        Camera camera,
        Vector2 viewportSize,
        float maximumDistance,
        LayerMask targetLayerMask)
    {
        if (camera == null)
        {
            return null;
        }

        CollectCandidates(origin, maximumDistance, targetLayerMask);
        return PickBestInRect(camera, viewportSize, origin, null, float.MaxValue);
    }

    // 找出明显比当前目标更靠近画面中心的候选；优势不足或没有候选时返回 null。
    public Targetable FindSwitchTarget(
        Vector3 origin,
        Camera camera,
        Vector2 viewportSize,
        float maximumDistance,
        LayerMask targetLayerMask,
        Targetable current,
        float viewportAdvantage)
    {
        if (camera == null)
        {
            return null;
        }

        CollectCandidates(origin, maximumDistance, targetLayerMask);

        // 当前目标已不在矩形内时，任何一个矩形内候选都算更优。
        float limit = TryGetViewportOffset(camera, viewportSize, current, out Vector2 currentOffset)
            ? currentOffset.magnitude - viewportAdvantage
            : float.MaxValue;

        return PickBestInRect(camera, viewportSize, origin, current, limit);
    }

    // 目标是否仍在可锁定矩形内（含相机后方判定）。
    public bool IsInsideLockRect(Camera camera, Vector2 viewportSize, Targetable targetable)
    {
        return TryGetViewportOffset(camera, viewportSize, targetable, out _);
    }

    // 在视口中心距离不超过 limit 的候选里取胜者：先比视口距离，再比世界距离。
    private Targetable PickBestInRect(
        Camera camera,
        Vector2 viewportSize,
        Vector3 origin,
        Targetable exclude,
        float limit)
    {
        Targetable best = null;
        float bestViewportDistance = limit;
        float bestDistanceSqr = float.MaxValue;

        for (int i = 0; i < candidateCount; i++)
        {
            Collider collider = overlapBuffer[i];
            if (collider == null)
            {
                continue;
            }

            // 允许锁定点挂在子碰撞体上，向父级查找 Targetable。
            Targetable targetable = collider.GetComponentInParent<Targetable>();
            if (targetable == null || targetable == exclude || !targetable.IsAvailable)
            {
                continue;
            }

            if (!TryGetViewportOffset(camera, viewportSize, targetable, out Vector2 offset))
            {
                continue;
            }

            float viewportDistance = offset.magnitude;

            // 超出容差才算更差，否则候选要在下面的打平分支里用世界距离竞争。
            if (viewportDistance > bestViewportDistance + ViewportTieTolerance)
            {
                continue;
            }

            float distanceSqr = (targetable.LockPoint.position - origin).sqrMagnitude;

            if (viewportDistance < bestViewportDistance - ViewportTieTolerance
                || (Mathf.Abs(viewportDistance - bestViewportDistance) <= ViewportTieTolerance
                    && distanceSqr < bestDistanceSqr))
            {
                best = targetable;
                bestViewportDistance = viewportDistance;
                bestDistanceSqr = distanceSqr;
            }
        }

        return best;
    }
}
