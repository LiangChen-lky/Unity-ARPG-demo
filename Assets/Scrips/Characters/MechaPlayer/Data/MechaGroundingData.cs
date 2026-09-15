using System;
using UnityEngine;

/// <summary>
/// 机娘贴地与浮空参数（设计 §3.3 的贴地吸附分支）。
/// 与 MechaHorizontalData 分开成组，是因为它属于垂直高度轴：贴地吸附与推力积分同源，
/// 将来由推力器独占消费，而不是水平运动参数的一部分。
/// 本组数据由 Task 5a 建档、Task 5b 的推力器接手后才生效。
/// </summary>
[Serializable]
public class MechaGroundingData
{
    // 默认值取 Environment（layer 6）——与工程现有的地面层用法一致。
    // 硬编码只是给「新建资产忘了配」兜底，真正生效的是资产里序列化的那一位。
    [Header("贴地探测")]
    [Tooltip("视为地面的层。探针只在这一层上找地面，避免打到机体自身与武器碰撞体。")]
    [SerializeField] private LayerMask groundLayer = 1 << 6;

    [Tooltip("探针最远距离，超过即视为离地。")]
    [SerializeField] private float groundRayDistance = 2f;

    [Tooltip("胶囊中心到地面的目标高度：贴地时由浮空力把机体压在这个高度上。")]
    [SerializeField] private float groundFloatHeight = 1.009f;

    [Tooltip("判定「是否贴地」的高度容差。")]
    [SerializeField] private float groundTolerance = 0.05f;

    [Header("浮空力")]
    [Tooltip("越大贴地越硬、越小越软（悬浮感越强）。")]
    [SerializeField] private float groundReachForce = 25f;

    public LayerMask GroundLayer => groundLayer;
    public float GroundRayDistance => groundRayDistance;
    public float GroundFloatHeight => groundFloatHeight;
    public float GroundTolerance => groundTolerance;
    public float GroundReachForce => groundReachForce;
}
