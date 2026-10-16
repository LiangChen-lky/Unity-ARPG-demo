using System;
using Animancer;
using UnityEngine;

[Serializable]
public class MechaDashData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: SerializeField] public float Speed { get; private set; } = 28f;

    [field: Tooltip("多快之内再冲算连冲（秒）。")]
    [field: SerializeField] public float TimeToBeConsideredConsecutive { get; private set; } = 1f;

    [field: Tooltip("连冲次数上限，到达即进入冷却。")]
    [field: SerializeField] public int ConsecutiveDashesLimitAmount { get; private set; } = 2;

    [field: Tooltip("连冲超限后禁止再冲的时长（秒）。")]
    [field: SerializeField] public float DashLimitReachedCooldown { get; private set; } = 1.75f;
}
