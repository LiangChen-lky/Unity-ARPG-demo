using UnityEngine;

public class EnemyPerception
{
    private readonly Transform self;
    private readonly LayerMask obstructionMask;
    private readonly float sightRange;
    private readonly float fieldOfView;

    public EnemyPerception(Transform self, LayerMask obstructionMask, float sightRange, float fieldOfView)
    {
        this.self = self;
        this.obstructionMask = obstructionMask;
        this.sightRange = sightRange;
        this.fieldOfView = fieldOfView;
    }

    public bool CanSee(Transform target, Vector3 targetAimPoint)
    {
        if (target == null)
        {
            return false;
        }

        // 计算观察点到目标瞄准点的距离。
        Vector3 eye = self.position + Vector3.up * 1.2f;
        Vector3 toTarget = targetAimPoint - eye;
        float distance = toTarget.magnitude;

        if (distance > sightRange)
        {
            return false;
        }

        if (distance <= 0.0001f)
        {
            return true;
        }

        // 检查水平视锥角。
        Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
        if (flatToTarget.sqrMagnitude > 0.25f)
        {
            float angle = Vector3.Angle(self.forward, flatToTarget);
            if (angle > fieldOfView * 0.5f)
            {
                return false;
            }
        }

        // 检查视线路径上的环境遮挡。
        return !Physics.Raycast(eye, toTarget / distance, distance, obstructionMask, QueryTriggerInteraction.Ignore);
    }
}
