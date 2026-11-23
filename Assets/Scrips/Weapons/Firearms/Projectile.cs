using UnityEngine;

public class Projectile : MonoBehaviour
{
    [field: Tooltip("米/秒。")]
    [field: SerializeField] public float Speed { get; private set; } = 200f;

    [field: Tooltip("扫掠半径（米）：给浮点误差留的容错厚度，太小会偶发打空。")]
    [field: SerializeField] public float HitRadius { get; private set; } = 0.08f;

    [field: Tooltip("最大飞行距离（米），超出即销毁。")]
    [field: SerializeField] public float MaxDistance { get; private set; } = 60f;

    [field: Tooltip("兜底生存期（秒）：打不到任何东西的子弹必须自己消失。")]
    [field: SerializeField] public float Lifetime { get; private set; } = 2f;

    [field: SerializeField] public float Damage { get; private set; } = 10f;

    [field: SerializeField] public AttackForce Force { get; private set; } = AttackForce.Medium;

    [field: Tooltip("命中点瞬时特效；留空表示不打特效。")]
    [field: SerializeField] public GameObject ImpactEffect { get; private set; }

    [field: SerializeField] public float ImpactLifetime { get; private set; } = 2f;

    private Transform owner;
    private Vector3 direction;
    private Vector3 origin;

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

    // 由 Firearm 在实例化后立刻调用：方向与发射者由枪决定，弹道数据由本组件自己决定。
    public void Initialize(Vector3 fireDirection, Transform fireOwner)
    {
        if (fireDirection.sqrMagnitude < 1e-8f)
        {
            throw new System.ArgumentException("弹丸发射方向是零向量，无法确定弹道。", nameof(fireDirection));
        }

        direction = fireDirection.normalized;
        owner = fireOwner;
        origin = transform.position;
        transform.rotation = Quaternion.LookRotation(direction);

        Destroy(gameObject, Lifetime);
    }

    private void Update()
    {
        Vector3 next = transform.position + direction * (Speed * Time.deltaTime);

        if (TryFindHit(transform.position, next, HitRadius, owner, out RaycastHit hit))
        {
            ResolveHit(hit);
            return;
        }

        transform.position = next;

        if ((transform.position - origin).sqrMagnitude >= MaxDistance * MaxDistance)
        {
            Destroy(gameObject);
        }
    }

    private void ResolveHit(RaycastHit hit)
    {
        // 打敌人：敌人自己决定扣血与受击表现，弹着特效交给它；打场景：只有弹着痕迹。
        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(hit.point, direction, Force, Damage));
        }
        else if (ImpactEffect != null)
        {
            GameObject instance = Instantiate(ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(instance, ImpactLifetime);
        }

        Destroy(gameObject);
    }
}
