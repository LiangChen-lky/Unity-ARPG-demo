using System.Collections.Generic;
using UnityEngine;

public class EnemySteering
{
    private const float ProbeHeight = 1f;
    private const float HysteresisBonus = 0.15f;

    private static readonly Vector3[] Directions = BuildDirections();

    private readonly Transform self;
    private readonly LayerMask obstructionMask;
    private readonly float minEngageDistance;
    private readonly float idealEngageDistance;
    private readonly float maxEngageDistance;
    private readonly float strafeSwitchInterval;
    private readonly float obstacleProbeDistance;
    private readonly float allySeparationDistance;
    private readonly float steeringInterval;
    private readonly float arrivalRadius;

    private readonly float[] interest = new float[8];
    private readonly float[] danger = new float[8];

    private float strafeSign = 1f;
    private float strafeTimer;
    private float sampleTimer;
    private int lastSlotIndex = -1;
    private Vector3 cachedDirection;

    public EnemySteering(
        Transform self,
        LayerMask obstructionMask,
        float minEngageDistance,
        float idealEngageDistance,
        float maxEngageDistance,
        float strafeSwitchInterval,
        float obstacleProbeDistance,
        float allySeparationDistance,
        float steeringInterval = 0.1f,
        float arrivalRadius = 1.5f)
    {
        this.self = self;
        this.obstructionMask = obstructionMask;
        this.minEngageDistance = minEngageDistance;
        this.idealEngageDistance = idealEngageDistance;
        this.maxEngageDistance = maxEngageDistance;
        this.strafeSwitchInterval = strafeSwitchInterval;
        this.obstacleProbeDistance = obstacleProbeDistance;
        this.allySeparationDistance = allySeparationDistance;
        this.steeringInterval = steeringInterval;
        this.arrivalRadius = arrivalRadius;
    }

    public void Resolve(
        EnemyPerceptionSnapshot snapshot,
        IReadOnlyList<Transform> allies,
        float deltaTime,
        out Vector3 moveDirection,
        out MoveGear gear)
    {
        // 未察觉时清空缓存并保持待机。
        if (snapshot.Awareness == EnemyAwarenessState.Unaware)
        {
            ResetCache();
            moveDirection = Vector3.zero;
            gear = MoveGear.Idle;
            return;
        }

        // 计算到已知目标点的水平向量。
        Vector3 toTarget = snapshot.KnownPosition - self.position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;

        // 搜索态抵达最后已知点附近后停步。
        if (snapshot.Awareness == EnemyAwarenessState.Searching && distance <= arrivalRadius)
        {
            ResetCache();
            moveDirection = Vector3.zero;
            gear = MoveGear.Idle;
            return;
        }

        // 推进环绕换向计时并在到点时翻转方向。
        strafeTimer += deltaTime;
        if (strafeSwitchInterval > 0f && strafeTimer >= strafeSwitchInterval)
        {
            strafeTimer -= strafeSwitchInterval;
            strafeSign = -strafeSign;
            sampleTimer = 0f;
        }

        Vector3 desiredDirection = ComputeDesiredDirection(snapshot.Awareness, toTarget, distance);
        if (desiredDirection.sqrMagnitude <= 0.0001f)
        {
            moveDirection = Vector3.zero;
            gear = MoveGear.Idle;
            return;
        }

        // 按固定间隔重算八向兴趣与危险图。
        sampleTimer -= deltaTime;
        if (lastSlotIndex < 0 || sampleTimer <= 0f)
        {
            sampleTimer = steeringInterval;
            cachedDirection = SelectBestDirection(desiredDirection, allies);
        }

        moveDirection = cachedDirection;
        gear = MoveGear.Run;
    }

    private Vector3 ComputeDesiredDirection(EnemyAwarenessState awareness, Vector3 toTarget, float distance)
    {
        if (distance <= 0.0001f)
        {
            return -self.forward;
        }

        Vector3 forwardToTarget = toTarget / distance;

        // 搜索态直奔最后已知点。
        if (awareness == EnemyAwarenessState.Searching)
        {
            return forwardToTarget;
        }

        Vector3 tangent = new Vector3(forwardToTarget.z, 0f, -forwardToTarget.x) * strafeSign;

        // 过近时后撤并带少量侧移。
        if (distance < minEngageDistance)
        {
            return (-forwardToTarget + tangent * 0.35f).normalized;
        }

        // 过远时加速逼近并带轻微侧移。
        if (distance > maxEngageDistance)
        {
            return (forwardToTarget + tangent * 0.2f).normalized;
        }

        // 理想距离带内以切向环绕为主并轻微修正半径。
        float radialError = Mathf.Clamp((distance - idealEngageDistance) / Mathf.Max(idealEngageDistance, 1f), -0.5f, 0.5f);
        return (tangent + forwardToTarget * radialError).normalized;
    }

    private Vector3 SelectBestDirection(Vector3 desiredDirection, IReadOnlyList<Transform> allies)
    {
        // 写入兴趣图与上一方向滞回偏置。
        for (int i = 0; i < Directions.Length; i++)
        {
            interest[i] = Mathf.Max(0f, Vector3.Dot(Directions[i], desiredDirection));
            if (i == lastSlotIndex)
            {
                interest[i] += HysteresisBonus;
            }

            danger[i] = 0f;
        }

        // 探测八个方向的近距环境障碍。
        Vector3 origin = self.position + Vector3.up * ProbeHeight;
        for (int i = 0; i < Directions.Length; i++)
        {
            if (Physics.Raycast(origin, Directions[i], obstacleProbeDistance, obstructionMask, QueryTriggerInteraction.Ignore))
            {
                danger[i] += 1f;
                danger[(i + 7) & 7] += 0.35f;
                danger[(i + 1) & 7] += 0.35f;
            }
        }

        // 对近距同伴所在方向施加排斥危险值。
        if (allies != null && allySeparationDistance > 0f)
        {
            for (int a = 0; a < allies.Count; a++)
            {
                Transform ally = allies[a];
                if (ally == null || ally == self)
                {
                    continue;
                }

                Vector3 toAlly = ally.position - self.position;
                toAlly.y = 0f;
                float allyDistance = toAlly.magnitude;
                if (allyDistance <= 0.0001f || allyDistance >= allySeparationDistance)
                {
                    continue;
                }

                Vector3 allyDirection = toAlly / allyDistance;
                float weight = 1f - allyDistance / allySeparationDistance;
                for (int i = 0; i < Directions.Length; i++)
                {
                    float alignment = Vector3.Dot(Directions[i], allyDirection);
                    if (alignment > 0f)
                    {
                        danger[i] += alignment * weight * 2f;
                    }
                }
            }
        }

        // 选取净分最高的槽位。
        int bestIndex = 0;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < Directions.Length; i++)
        {
            float score = interest[i] - danger[i];
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }

        lastSlotIndex = bestIndex;
        return Directions[bestIndex];
    }

    private void ResetCache()
    {
        sampleTimer = 0f;
        lastSlotIndex = -1;
        cachedDirection = Vector3.zero;
    }

    private static Vector3[] BuildDirections()
    {
        Vector3[] slots = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            float radians = i * 45f * Mathf.Deg2Rad;
            slots[i] = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
        }

        return slots;
    }
}
