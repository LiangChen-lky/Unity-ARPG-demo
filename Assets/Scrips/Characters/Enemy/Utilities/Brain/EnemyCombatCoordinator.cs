using System;
using System.Collections.Generic;
using UnityEngine;

public class EnemyCombatCoordinator
{
    private readonly int maxConcurrentMissileSalvos;
    private readonly float tokenHoldDuration;
    private readonly float alertRadius;

    private readonly List<Transform> activeMembers = new List<Transform>();
    private readonly Dictionary<Transform, Action<Vector3>> alertHandlers = new Dictionary<Transform, Action<Vector3>>();
    private readonly Dictionary<object, float> missileTokenExpirations = new Dictionary<object, float>();
    private readonly List<object> expiredOwners = new List<object>();

    public EnemyCombatCoordinator(int maxConcurrentMissileSalvos, float tokenHoldDuration, float alertRadius)
    {
        this.maxConcurrentMissileSalvos = Mathf.Max(0, maxConcurrentMissileSalvos);
        this.tokenHoldDuration = Mathf.Max(0.01f, tokenHoldDuration);
        this.alertRadius = Mathf.Max(0f, alertRadius);
    }

    public IReadOnlyList<Transform> ActiveMembers => activeMembers;

    public void Register(Transform member, Action<Vector3> onAlerted)
    {
        if (member == null || alertHandlers.ContainsKey(member))
        {
            return;
        }

        // 登记活跃成员与警报回调。
        activeMembers.Add(member);
        alertHandlers.Add(member, onAlerted);
    }

    public void Unregister(Transform member)
    {
        if (member == null)
        {
            return;
        }

        // 注销成员并立即回收其导弹配额。
        activeMembers.Remove(member);
        alertHandlers.Remove(member);
        missileTokenExpirations.Remove(member);
    }

    public void BroadcastAlert(Transform source, Vector3 targetPosition)
    {
        if (source == null || alertRadius <= 0f)
        {
            return;
        }

        float radiusSqr = alertRadius * alertRadius;

        // 通知警报半径内的其他同队成员。
        for (int i = 0; i < activeMembers.Count; i++)
        {
            Transform member = activeMembers[i];
            if (member == null || member == source)
            {
                continue;
            }

            if ((member.position - source.position).sqrMagnitude > radiusSqr)
            {
                continue;
            }

            if (alertHandlers.TryGetValue(member, out Action<Vector3> handler))
            {
                handler?.Invoke(targetPosition);
            }
        }
    }

    public bool TryAcquireMissileToken(object owner, float now)
    {
        if (owner == null || maxConcurrentMissileSalvos <= 0)
        {
            return false;
        }

        PruneExpiredTokens(now);

        // 已持有配额时直接续期。
        if (missileTokenExpirations.ContainsKey(owner))
        {
            missileTokenExpirations[owner] = now + tokenHoldDuration;
            return true;
        }

        if (missileTokenExpirations.Count >= maxConcurrentMissileSalvos)
        {
            return false;
        }

        // 分配新的导弹齐射配额。
        missileTokenExpirations.Add(owner, now + tokenHoldDuration);
        return true;
    }

    public void ReleaseMissileToken(object owner)
    {
        if (owner == null)
        {
            return;
        }

        missileTokenExpirations.Remove(owner);
    }

    private void PruneExpiredTokens(float now)
    {
        expiredOwners.Clear();

        foreach (KeyValuePair<object, float> pair in missileTokenExpirations)
        {
            if (now >= pair.Value)
            {
                expiredOwners.Add(pair.Key);
            }
        }

        for (int i = 0; i < expiredOwners.Count; i++)
        {
            missileTokenExpirations.Remove(expiredOwners[i]);
        }
    }
}
