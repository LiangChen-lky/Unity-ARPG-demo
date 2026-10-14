using System;
using UnityEngine;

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

    [field: SerializeField]
    public float BoostSpeed { get; private set; } = 28f;

    [field: Tooltip("空中水平移动的统一速度，Flight 与 Fall 共用，不跟走行档。")]
    [field: SerializeField]
    public float AirSpeed { get; private set; } = 5f;

    [field: Header("转向")]
    [field: Tooltip("转向到位所需时间，越小越跟手。阻尼按该时长收敛，不再是恒速转。")]
    [field: SerializeField]
    public float TargetRotationReachTime { get; private set; } = 0.14f;
}
