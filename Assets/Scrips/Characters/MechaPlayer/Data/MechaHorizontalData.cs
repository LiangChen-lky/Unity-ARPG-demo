using System;
using UnityEngine;

/// <summary>
/// 机娘水平运动参数（设计 §3.2 的水平速度轴）。
/// 由 MechaSO 持有：一个 SO 资产 + 按轴/机制分组的嵌套数据，与 PlayerSO 同款；
/// 做成资产后才能在 Inspector 里实时拖参，不必改代码、不必重进 Play。
/// </summary>
[Serializable]
public class MechaHorizontalData
{
    [field: Header("输入")]
    [field: Tooltip("输入强度低于该值视为走路档，用于区分走与跑。")]
    [field: Range(0f, 1f)]
    [field: SerializeField]
    public float WalkInputThreshold { get; private set; } = 0.5f;

    [field: Header("速度")]
    [field: SerializeField]
    public float WalkSpeed { get; private set; } = 2f;

    [field: SerializeField]
    public float RunSpeed { get; private set; } = 5f;

    // Sprint / Boost 档目标水平速度（P1 起由 Sprint 状态消费）。
    [field: SerializeField]
    public float BoostSpeed { get; private set; } = 28f;

    [field: Header("转向")]
    [field: Tooltip("转向到位所需时间，越小越跟手。阻尼按该时长收敛，不再是恒速转。")]
    [field: SerializeField]
    public float TargetRotationReachTime { get; private set; } = 0.14f;
}
