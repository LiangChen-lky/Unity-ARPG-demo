using System;
using UnityEngine;

// 导弹的飞行阶段：出膛段只沿炮管直飞，追踪段限速限转弯率，直飞段一旦退化不再回头。
public enum MissileFlightPhase
{
    Ejection,
    Homing,
    Ballistic
}

// 单枚导弹：自己管飞行、制导、命中与寿命，不认识发射器、齐射和角色输入。
public class Missile : MonoBehaviour
{
    [field: Tooltip("出膛初速（米/秒）：只由炮管方向决定，不含继承来的角色速度。")]
    [field: SerializeField] public float LaunchSpeed { get; private set; } = 8f;

    [field: Tooltip("追踪段的目标速率（米/秒）。")]
    [field: SerializeField] public float CruiseSpeed { get; private set; } = 35f;

    [field: Tooltip("速率收敛加速度（米/秒²）。")]
    [field: SerializeField] public float Acceleration { get; private set; } = 25f;

    [field: Tooltip("最大转弯角速度（度/秒）：这是导弹可被甩掉的原因。")]
    [field: SerializeField] public float TurnRate { get; private set; } = 120f;

    [field: Tooltip("直线出膛距离（米）：够远才开始制导，避免出膛即急转。")]
    [field: SerializeField] public float EjectionDistance { get; private set; } = 1.5f;

    [field: Tooltip("兜底生存期（秒）。")]
    [field: SerializeField] public float Lifetime { get; private set; } = 8f;

    [field: Tooltip("最大飞行距离（米），超出即销毁。")]
    [field: SerializeField] public float MaxDistance { get; private set; } = 200f;

    [field: Tooltip("扫掠半径（米）：给浮点误差留的容错厚度。")]
    [field: SerializeField] public float HitRadius { get; private set; } = 0.12f;

    [field: SerializeField] public float Damage { get; private set; } = 35f;

    [field: SerializeField] public AttackForce Force { get; private set; } = AttackForce.Hard;

    [field: Tooltip("命中点瞬时特效；留空表示不打特效。")]
    [field: SerializeField] public GameObject ImpactEffect { get; private set; }

    [field: SerializeField] public float ImpactLifetime { get; private set; } = 2f;

    private Targetable target;
    private Transform fireOwner;
    private Vector3 origin;
    private float elapsed;
    private bool initialized;

    public Vector3 Velocity { get; private set; }

    public MissileFlightPhase Phase { get; private set; }

    // 方向与速率分别收敛，避免继承速度在进入制导时瞬间被覆盖。
    public static Vector3 CalculateGuidedVelocity(
        Vector3 currentVelocity,
        Vector3 targetDirection,
        float cruiseSpeed,
        float acceleration,
        float turnRate,
        float deltaTime)
    {
        float speed = Mathf.MoveTowards(
            currentVelocity.magnitude, cruiseSpeed, acceleration * deltaTime);

        Vector3 direction = Vector3.RotateTowards(
            currentVelocity.normalized,
            targetDirection.normalized,
            turnRate * Mathf.Deg2Rad * deltaTime,
            0f);

        return direction * speed;
    }

    // 由发射器在实例化后立刻调用：目标、发射者与炮管朝向都在这一刻固定。
    public void Initialize(
        Targetable target,
        Transform fireOwner,
        Vector3 inheritedVelocity,
        Vector3 launchDirection)
    {
        if (launchDirection.sqrMagnitude < 1e-8f)
        {
            throw new ArgumentException("导弹发射方向是零向量，无法确定出膛弹道。", nameof(launchDirection));
        }

        // 初始化时固定目标和发射者，之后不再读取角色速度。
        this.target = target;
        this.fireOwner = fireOwner;
        origin = transform.position;
        elapsed = 0f;
        Velocity = inheritedVelocity + launchDirection.normalized * LaunchSpeed;
        Phase = MissileFlightPhase.Ejection;
        transform.rotation = Quaternion.LookRotation(launchDirection);
        initialized = true;
    }

    private void Update()
    {
        // 每帧只推进一次，测试则通过同名 Advance 显式注入时间。
        Advance(Time.deltaTime);
    }

    private void Advance(float deltaTime)
    {
        if (!initialized)
        {
            throw new InvalidOperationException("导弹必须先 Initialize 再推进。");
        }

        elapsed += deltaTime;

        // 目标失效只退化一次，保持当前速度直飞且不重新捕获。
        if (target != null && !target.IsAvailable)
        {
            target = null;
            Phase = MissileFlightPhase.Ballistic;
        }

        // 出膛距离足够后才允许进入追踪段。
        if (Phase == MissileFlightPhase.Ejection &&
            (transform.position - origin).magnitude >= EjectionDistance)
        {
            Phase = target == null
                ? MissileFlightPhase.Ballistic : MissileFlightPhase.Homing;
        }

        // 追踪同一目标的实时锁定点，转向与加速都受参数限制。
        if (Phase == MissileFlightPhase.Homing && target != null)
        {
            Vector3 toTarget = target.LockPoint.position - transform.position;
            if (toTarget.sqrMagnitude > 1e-8f)
            {
                Velocity = CalculateGuidedVelocity(
                    Velocity, toTarget, CruiseSpeed, Acceleration, TurnRate, deltaTime);
            }
        }

        // 扫掠本帧线段，命中结算先于位移写入。
        Vector3 next = transform.position + Velocity * deltaTime;
        if (Projectile.TryFindHit(transform.position, next, HitRadius, fireOwner, out RaycastHit hit))
        {
            ResolveHit(hit);
            return;
        }

        transform.position = next;

        if (Velocity.sqrMagnitude > 1e-8f)
        {
            transform.rotation = Quaternion.LookRotation(Velocity);
        }

        if ((transform.position - origin).sqrMagnitude >= MaxDistance * MaxDistance)
        {
            DestroySelf();
            return;
        }

        // 既没命中也没超距时，寿命是最后一道出口。
        if (elapsed >= Lifetime)
        {
            DestroySelf();
        }
    }

    private void ResolveHit(RaycastHit hit)
    {
        // 命中点特效归弹药：打敌人和打环境都播，位置与朝向都取命中事实。
        if (ImpactEffect != null)
        {
            GameObject effect = Instantiate(
                ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(effect, ImpactLifetime);
        }

        // 伤害只通过共享契约传递，不读取具体敌人类型。
        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(
                hit.point, Velocity.normalized, Force, Damage));
        }

        // 单点命中后销毁当前导弹，不穿透也不重复结算。
        DestroySelf();
    }

    // Destroy 在 EditMode 下是非法调用，销毁出口统一在这里分环境。
    private void DestroySelf()
    {
        if (Application.isPlaying)
        {
            Destroy(gameObject);
            return;
        }

        DestroyImmediate(gameObject);
    }
}