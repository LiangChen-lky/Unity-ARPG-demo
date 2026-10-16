using System;
using UnityEngine;

[Serializable]
public class MechaGroundingData
{
    [Header("贴地探测")]
    [Tooltip("视为地面的层。探针只在这一层上找地面，避免打到机体自身与武器碰撞体。")]
    [SerializeField] private LayerMask groundLayer = 1 << 6;

    [Tooltip("探针最远距离，也是「地面效应范围」：超出即视为离地，不再施加浮空力。")]
    [SerializeField] private float groundRayDistance = 1.3f;

    [Header("胶囊尺寸（StepHeight）")]
    [Tooltip("未扣除迈步间隙时的全身胶囊高度。实际 height = (1 − StepHeightPercentage) × 本值。")]
    [SerializeField] private float defaultHeight = 1.6f;

    [Tooltip("未扣除迈步间隙时的胶囊中心 Y。重算后中心会上移 (DefaultHeight − 实际 height) / 2。")]
    [SerializeField] private float defaultYCenter = 0.8f;

    [Tooltip("胶囊半径；若大于实际半高会被钳到半高，避免非法胶囊。")]
    [SerializeField] private float defaultRadius = 0.2f;

    [Tooltip("从默认身高底部裁掉的比例（0=全身着地，0.25=底空约 1/4 身高）。改此值会在 OnValidate 重算场景胶囊。")]
    [Range(0f, 1f)]
    [SerializeField] private float stepHeightPercentage = 0.25f;

    [Header("浮空力")]
    [Tooltip("接近目标高度的时间常数：本步竖直速度 = k × 高度误差，约 1/k 秒收敛（25 → 0.04s，5 → 0.2s）。目标高度 = 重算后的胶囊 center.y。它不改变静止时的平衡点公式以外的含义，也不是软硬度——只有存在误差时才看得出来。")]
    [SerializeField] private float groundReachForce = 25f;

    public LayerMask GroundLayer => groundLayer;
    public float GroundRayDistance => groundRayDistance;
    public float DefaultHeight => defaultHeight;
    public float DefaultYCenter => defaultYCenter;
    public float DefaultRadius => defaultRadius;
    public float StepHeightPercentage => stepHeightPercentage;
    public float GroundReachForce => groundReachForce;
}
