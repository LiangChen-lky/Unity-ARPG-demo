using UnityEngine;

public class Projectile : MonoBehaviour
{
    // 沿线段找最近的、不属于 owner 的命中，供弹丸推进与测试共用。
    public static bool TryFindHit(
        Vector3 from, Vector3 to, float radius, Transform owner, out RaycastHit hit)
    {
        hit = default;

        Vector3 delta = to - from;
        float distance = delta.magnitude;

        // 零长线段没有方向，SphereCast 会报错。
        if (distance <= 0f)
        {
            return false;
        }

        RaycastHit[] candidates = Physics.SphereCastAll(
            from,
            radius,
            delta / distance,
            distance,
            Physics.AllLayers,
            QueryTriggerInteraction.Collide);

        float nearest = float.PositiveInfinity;

        foreach (RaycastHit candidate in candidates)
        {
            // 自己的胶囊、模型、HitPoints 都在同一个场景根下，一条规则全排掉。
            if (owner != null && (candidate.transform == owner || candidate.transform.IsChildOf(owner)))
            {
                continue;
            }

            if (candidate.distance >= nearest)
            {
                continue;
            }

            nearest = candidate.distance;
            hit = candidate;
        }

        return nearest < float.PositiveInfinity;
    }
}
