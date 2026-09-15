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
    [Header("输入")]
    [Tooltip("输入强度低于该值视为走路档，用于区分走与跑。")]
    [Range(0f, 1f)] [SerializeField] private float walkInputThreshold = 0.5f;

    [Header("速度")]
    [SerializeField] private float walkSpeed = 2f;
    [SerializeField] private float runSpeed = 5f;

    [Header("加减速")]
    // 这个字段目前没有消费者：Move() 用 AddForce(..., VelocityChange) 一帧把水平速度拍到位，
    // 设计 §3.2 要求的加速斜坡要到 M1 的水平速度轴才接线。
    // 先留着它，好让 M1 只加消费者、不改数据形状。
    [Tooltip("逼近目标速度的速率，越大越跟手。暂无消费者，M1 接线。")]
    [SerializeField] private float acceleration = 24f;
    [Tooltip("收油门时的速度衰减率，越大停得越快。")]
    [SerializeField] private float deceleration = 12f;

    [Header("转向")]
    [Tooltip("转向到位所需时间，越小越跟手。阻尼按该时长收敛，不再是恒速转。")]
    [SerializeField] private float targetRotationReachTime = 0.14f;

    [Header("判定")]
    [Tooltip("水平速度低于该值即认为停稳，切回待机。")]
    [SerializeField] private float stopSpeedThreshold = 0.2f;

    public float WalkInputThreshold => walkInputThreshold;
    public float WalkSpeed => walkSpeed;
    public float RunSpeed => runSpeed;
    public float Acceleration => acceleration;
    public float Deceleration => deceleration;
    public float TargetRotationReachTime => targetRotationReachTime;
    public float StopSpeedThreshold => stopSpeedThreshold;
}
