using UnityEngine;

public class EnemyPerception
{
    private readonly Transform self;
    private readonly LayerMask obstructionMask;
    private readonly float sightRange;
    private readonly float fieldOfView;
    private readonly float proximitySenseRange;
    private readonly float disengageRange;
    private readonly float memoryDuration;

    private EnemyAwarenessState awareness;
    private Vector3 knownPosition;
    private float timeSinceLastSeen;

    public EnemyPerception(
        Transform self,
        LayerMask obstructionMask,
        float sightRange,
        float fieldOfView,
        float proximitySenseRange = 9f,
        float disengageRange = 45f,
        float memoryDuration = 4f)
    {
        this.self = self;
        this.obstructionMask = obstructionMask;
        this.sightRange = sightRange;
        this.fieldOfView = fieldOfView;
        this.proximitySenseRange = proximitySenseRange;
        this.disengageRange = disengageRange;
        this.memoryDuration = memoryDuration;
    }

    public EnemyPerceptionSnapshot Evaluate(Transform target, Vector3 targetAimPoint, float deltaTime)
    {
        if (target == null)
        {
            ResetAwareness();
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        // 已交战时超出脱战距离直接脱战。
        float distanceToTarget = Vector3.Distance(self.position, target.position);
        if (awareness != EnemyAwarenessState.Unaware && distanceToTarget > disengageRange)
        {
            ResetAwareness();
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        // 按当前警觉态执行直视或近身全向检测。
        bool hasLineOfSight = awareness == EnemyAwarenessState.Unaware
            ? HasDirectSight(target, targetAimPoint, checkFieldOfView: true, sightRange)
                || HasDirectSight(target, targetAimPoint, checkFieldOfView: false, proximitySenseRange)
            : HasDirectSight(target, targetAimPoint, checkFieldOfView: false, disengageRange);

        if (hasLineOfSight)
        {
            awareness = EnemyAwarenessState.Combat;
            knownPosition = targetAimPoint;
            timeSinceLastSeen = 0f;
            return new EnemyPerceptionSnapshot(awareness, true, knownPosition, 0f);
        }

        // 未察觉且无视线时保持待机。
        if (awareness == EnemyAwarenessState.Unaware)
        {
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        // 交战中失视切入搜索并在超时后脱战。
        timeSinceLastSeen += deltaTime;
        if (timeSinceLastSeen > memoryDuration)
        {
            ResetAwareness();
            return new EnemyPerceptionSnapshot(EnemyAwarenessState.Unaware, false, Vector3.zero, 0f);
        }

        awareness = EnemyAwarenessState.Searching;
        return new EnemyPerceptionSnapshot(awareness, false, knownPosition, timeSinceLastSeen);
    }

    public void NotifyDamaged(Vector3 sourcePosition)
    {
        // 受击后立即进入交战态并记录攻击来源位置。
        awareness = EnemyAwarenessState.Combat;
        knownPosition = sourcePosition;
        timeSinceLastSeen = 0f;
    }

    public void NotifyAlerted(Vector3 targetPosition)
    {
        // 收到同伴警报后同步进入交战态。
        if (awareness == EnemyAwarenessState.Combat)
        {
            return;
        }

        awareness = EnemyAwarenessState.Combat;
        knownPosition = targetPosition;
        timeSinceLastSeen = 0f;
    }

    private bool HasDirectSight(Transform target, Vector3 targetAimPoint, bool checkFieldOfView, float maxRange)
    {
        if (target == null)
        {
            return false;
        }

        // 计算观察点到目标瞄准点的距离。
        Vector3 eye = self.position + Vector3.up * 1.2f;
        Vector3 toTarget = targetAimPoint - eye;
        float distance = toTarget.magnitude;

        if (distance > maxRange)
        {
            return false;
        }

        if (distance <= 0.0001f)
        {
            return true;
        }

        // 按需检查水平视锥角。
        if (checkFieldOfView)
        {
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flatToTarget.sqrMagnitude > 0.25f)
            {
                float angle = Vector3.Angle(self.forward, flatToTarget);
                if (angle > fieldOfView * 0.5f)
                {
                    return false;
                }
            }
        }

        // 检查视线路径上的环境遮挡。
        return !Physics.Raycast(eye, toTarget / distance, distance, obstructionMask, QueryTriggerInteraction.Ignore);
    }

    private void ResetAwareness()
    {
        awareness = EnemyAwarenessState.Unaware;
        knownPosition = Vector3.zero;
        timeSinceLastSeen = 0f;
    }
}
