using UnityEngine;

public class EnemyBrain
{
    private readonly EnemyPerception perception;
    private readonly EnemyIntentSource intentSource;
    private readonly float fireInterval;

    private float fireCooldown;

    public EnemyBrain(EnemyPerception perception, EnemyIntentSource intentSource, float fireInterval)
    {
        this.perception = perception;
        this.intentSource = intentSource;
        this.fireInterval = fireInterval;
    }

    public void Tick(
        Transform target,
        Vector3 targetAimPoint,
        MechaRuntimeData runtimeData,
        float deltaTime,
        bool canFire = true,
        MissileRequest readyMissiles = MissileRequest.None)
    {
        // 推进枪械开火冷却。
        fireCooldown = Mathf.Max(fireCooldown - deltaTime, 0f);

        // 在不可见时清空意图。
        if (!perception.CanSee(target, targetAimPoint))
        {
            runtimeData.Intent = new MechaIntent(
                Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
            return;
        }

        MechaIntent move = intentSource.Read(target);
        bool inRange = move.Gear == MoveGear.Idle;
        bool shouldFire = inRange && canFire && fireCooldown <= 0f;
        MissileRequest missile = inRange ? readyMissiles : MissileRequest.None;

        // 组合移动、开火与导弹意图。
        runtimeData.Intent = new MechaIntent(
            inRange ? Vector3.zero : move.Move,
            inRange ? MoveGear.Idle : move.Gear,
            false,
            VerticalIntent.None,
            shouldFire,
            missile);

        // 记录本次开火冷却。
        if (shouldFire)
        {
            fireCooldown = fireInterval;
        }
    }
}
