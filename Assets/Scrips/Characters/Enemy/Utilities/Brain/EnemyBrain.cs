using UnityEngine;

public class EnemyBrain
{
    private readonly Transform owner;
    private readonly EnemyPerception perception;
    private readonly EnemySteering steering;
    private readonly float maxEngageDistance;
    private readonly float fireInterval;
    private readonly EnemyCombatCoordinator coordinator;

    private EnemyAwarenessState previousAwareness;
    private float fireCooldown;

    public EnemyBrain(
        Transform owner,
        EnemyPerception perception,
        EnemySteering steering,
        float maxEngageDistance,
        float fireInterval,
        EnemyCombatCoordinator coordinator = null)
    {
        this.owner = owner;
        this.perception = perception;
        this.steering = steering;
        this.maxEngageDistance = maxEngageDistance;
        this.fireInterval = fireInterval;
        this.coordinator = coordinator;
    }

    public void Tick(
        Transform target,
        Vector3 targetAimPoint,
        MechaRuntimeData runtimeData,
        float deltaTime,
        float currentTime,
        bool canFire = true,
        MissileRequest readyMissiles = MissileRequest.None)
    {
        // 推进枪械开火冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);

        // 评估感知并处理新接敌时的同伴警报。
        EnemyPerceptionSnapshot snapshot = perception.Evaluate(target, targetAimPoint, deltaTime);
        if (previousAwareness == EnemyAwarenessState.Unaware && snapshot.Awareness != EnemyAwarenessState.Unaware)
        {
            coordinator?.BroadcastAlert(owner, snapshot.KnownPosition);
        }

        previousAwareness = snapshot.Awareness;

        // 未察觉时释放导弹配额并清空意图。
        if (snapshot.Awareness == EnemyAwarenessState.Unaware)
        {
            coordinator?.ReleaseMissileToken(owner);
            runtimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        // 计算八向机动方向与交战朝向。
        steering.Resolve(snapshot, coordinator?.ActiveMembers, deltaTime, out Vector3 move, out MoveGear gear);

        Vector3 toKnown = snapshot.KnownPosition - owner.position;
        toKnown.y = 0f;
        float horizontalDistance = toKnown.magnitude;

        Vector3 facing = snapshot.Awareness == EnemyAwarenessState.Combat && horizontalDistance > 0.0001f
            ? toKnown / horizontalDistance
            : Vector3.zero;

        // 判定枪械与导弹请求。
        bool canAttack = snapshot.Awareness == EnemyAwarenessState.Combat
            && snapshot.HasLineOfSight
            && horizontalDistance <= maxEngageDistance;

        bool shouldFire = canAttack && canFire && fireCooldown <= 0f;
        MissileRequest missile = ResolveMissileRequest(canAttack, readyMissiles, currentTime);

        runtimeData.Intent = new MechaIntent(
            move,
            gear,
            false,
            VerticalIntent.None,
            shouldFire,
            missile,
            facing);

        // 记录本次枪械开火冷却。
        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }

    private MissileRequest ResolveMissileRequest(bool canAttack, MissileRequest readyMissiles, float currentTime)
    {
        if (!canAttack || readyMissiles == MissileRequest.None)
        {
            coordinator?.ReleaseMissileToken(owner);
            return MissileRequest.None;
        }

        if (coordinator != null && !coordinator.TryAcquireMissileToken(owner, currentTime))
        {
            return MissileRequest.None;
        }

        return readyMissiles;
    }
}
