using System;
using Animancer;
using UnityEngine;

[Serializable]
public class PlayerDashData
{
    [field: Header("动画")]
    // 非锁定的位移冲刺只需要一段动画：冲刺方向由输入决定，角色也会转向该方向，
    // 因此单段前向 Clip 对任意冲刺方向都成立。八向表现属于锁定闪避的职责。
    [field: SerializeField] public ClipTransition Animation { get; private set; }

    [field: SerializeField]
    [field: Range(1f, 3f)]
    public float SpeedModifier { get; private set; } = 2f;

    [field: SerializeField]
    [field: Range(0f, 2f)]
    public float TimeToBeConsideredConsecutive { get; private set; } = 1f;

    [field: SerializeField]
    [field: Range(1, 10)]
    public int ConsecutiveDashesLimitAmount { get; private set; } = 2;

    [field: SerializeField]
    [field: Range(0f, 5f)]
    public float DashLimitReachedCooldown { get; private set; } = 1.75f;
    
    [field: SerializeField] public PlayerRotationData RotationData { get; private set; }
}
