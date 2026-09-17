using System;
using UnityEngine;

/// <summary>
/// 机娘垂直高度轴参数（Flight / Fall / 日后 DashGate）。
/// 与 HorizontalData / GroundingData 并列挂在 MechaSO 上：贴地吸附仍归 Grounding，离地积分归本组。
/// </summary>
[Serializable]
public class MechaVerticalData
{
    [field: Header("重力与缓降")]
    [field: Tooltip("Thruster 施加的等效重力加速度（负值向下）。PhysX useGravity 保持关闭。")]
    [field: SerializeField]
    public float Gravity { get; private set; } = -9.81f;

    [field: Tooltip("Fall 时竖直速度下限幅度（更负会被钳住），对应设计缓降约 −4 m/s。")]
    [field: SerializeField]
    public float GlideSpeed { get; private set; } = 4f;

    [field: Header("升 / 降")]
    [field: Tooltip("Ascend 时目标上升速度（正值）。")]
    [field: SerializeField]
    public float AscendSpeed { get; private set; } = 8f;

    [field: Tooltip("Descend 时目标下压速度幅度（正值，写入时取负）。")]
    [field: SerializeField]
    public float DescendSpeed { get; private set; } = 10f;

    [field: Tooltip("当前 vy 逼近升/降目标的加速度（m/s²）。")]
    [field: SerializeField]
    public float VerticalAcceleration { get; private set; } = 40f;

    [field: Header("起飞")]
    [field: Tooltip("从贴地切入 Flight 时赋予的最小向上速度，用于尽快离开地面效应射程。")]
    [field: SerializeField]
    public float TakeoffVerticalSpeed { get; private set; } = 5f;
}
