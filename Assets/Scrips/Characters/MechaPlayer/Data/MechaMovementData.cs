using System;
using UnityEngine;

/// <summary>
/// 机娘移动参数。先作为可序列化类内联在 MechaPlayer 上，
/// 等参数稳定、需要多套预设时再提升为 ScriptableObject。
/// </summary>
[Serializable]
public class MechaMovementData
{
    [Header("输入")]
    [Tooltip("输入强度低于该值视为走路档，用于区分走与跑。")]
    [Range(0f, 1f)] [SerializeField] private float walkInputThreshold = 0.5f;

    [Header("速度")]
    [SerializeField] private float walkSpeed = 3f;
    [SerializeField] private float runSpeed = 8f;

    [Header("加减速")]
    [Tooltip("逼近目标速度的速率，越大越跟手。")]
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
