using System;
using UnityEngine;

/// <summary>
/// 机娘贴地与浮空参数（设计 §3.3 的贴地吸附分支）。
/// 与 MechaHorizontalData 分开成组，是因为它属于垂直高度轴：贴地吸附与推力积分同源，
/// 将来由推力器独占消费，而不是水平运动参数的一部分。
/// 本组数据的消费者是推力器：它经由 MechaGrounding 读这些值来决定贴地与浮空。
/// </summary>
[Serializable]
public class MechaGroundingData
{
    // 默认值取 Environment（layer 6）——与工程现有的地面层用法一致。
    // 硬编码只是给「新建资产忘了配」兜底，真正生效的是资产里序列化的那一位。
    [Header("贴地探测")]
    [Tooltip("视为地面的层。探针只在这一层上找地面，避免打到机体自身与武器碰撞体。")]
    [SerializeField] private LayerMask groundLayer = 1 << 6;

    [Tooltip("探针最远距离，也是「地面效应范围」：超出即视为离地，不再施加浮空力。")]
    [SerializeField] private float groundRayDistance = 2f;

    [Tooltip("胶囊中心到地面的目标高度：贴地时由浮空力把机体压在这个高度上。必须小于探针最远距离，否则探针够不着地面（MechaGrounding 构造时校验）；下限约等于胶囊半高，再低会与 PhysX 的接触约束打架。")]
    [SerializeField] private float groundFloatHeight = 1.009f;

    [Header("浮空力")]
    [Tooltip("接近目标高度的时间常数：本步竖直速度 = k × 高度误差，约 1/k 秒收敛（25 → 0.04s，5 → 0.2s）。它不改变静止时的高度，也不是软硬度——只有存在误差时才看得出来。")]
    [SerializeField] private float groundReachForce = 25f;

    public LayerMask GroundLayer => groundLayer;
    public float GroundRayDistance => groundRayDistance;
    public float GroundFloatHeight => groundFloatHeight;
    public float GroundReachForce => groundReachForce;
}
