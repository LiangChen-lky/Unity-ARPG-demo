using UnityEngine;

public class EnemyIntentSource
{
    private readonly Transform self;
    private readonly float stopDistance;

    public EnemyIntentSource(Transform self, float stopDistance)
    {
        this.self = self;
        this.stopDistance = stopDistance;
    }

    public MechaIntent Read(Transform target)
    {
        if (target == null)
        {
            return new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }

        // 计算水平追击方向。
        Vector3 toTarget = target.position - self.position;
        toTarget.y = 0f;

        // 在停止距离内保持待机。
        if (toTarget.magnitude <= stopDistance)
        {
            return new MechaIntent(Vector3.zero, MoveGear.Idle, false, VerticalIntent.None, false, MissileRequest.None);
        }

        return new MechaIntent(
            toTarget.normalized, MoveGear.Run, false, VerticalIntent.None, false, MissileRequest.None);
    }
}
