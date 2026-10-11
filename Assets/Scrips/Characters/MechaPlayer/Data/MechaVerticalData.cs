using System;
using UnityEngine;

/// <summary>
/// 机娘垂直高度轴参数（Flight / Fall / DashGate / Land）。
/// 与 HorizontalData / GroundingData 并列挂在 MechaSO 上：贴地吸附仍归 Grounding，离地积分归本组。
/// </summary>
[Serializable]
public class MechaVerticalData
{
    [field: Header("重力与缓降（仅 Fall / Ballistic）")]
    [field: Tooltip("Fall 时 Thruster 施加的等效重力（负值向下）。不影响 Flight 的 Ascend/Descend。PhysX useGravity 保持关闭。")]
    [field: SerializeField]
    public float Gravity { get; private set; } = -9.81f;

    [field: Tooltip("Fall 终端下落速度幅度（更负会被钳住）。下落手感主要调这个，不是 Gravity。")]
    [field: SerializeField]
    public float GlideSpeed { get; private set; } = 12f;

    [field: Header("升 / 降（FlightControl；DashGate 仅 Ascend）")]
    [field: Tooltip("Ascend 时目标上升速度（正值）。不与 Gravity 叠算。")]
    [field: SerializeField]
    public float AscendSpeed { get; private set; } = 8f;

    [field: Tooltip("Descend 时目标下压速度幅度（正值，写入时取负）。不与 Gravity 叠算。")]
    [field: SerializeField]
    public float DescendSpeed { get; private set; } = 10f;

    [field: Tooltip("当前 vy 逼近升/降目标的加速度（m/s²）。")]
    [field: SerializeField]
    public float VerticalAcceleration { get; private set; } = 40f;

    [field: Header("起飞")]
    [field: Tooltip("从贴地切入 Flight 时赋予的最小向上速度，用于尽快离开地面效应射程。")]
    [field: SerializeField]
    public float TakeoffVerticalSpeed { get; private set; } = 5f;

    [field: Header("落地分级（P1 Land）")]
    // Fall 下落距离超过该阈值走 HardLand，否则 LightLand。
    [field: SerializeField]
    public float HardFallDistance { get; private set; } = 3f;

    // LightLand 占位时长（秒）；无位移，仅锁输入窗口。
    [field: SerializeField]
    public float LightLandDuration { get; private set; } = 0.15f;

    // HardLand 占位时长（秒）；仅 Dash 可打断。
    [field: SerializeField]
    public float HardLandDuration { get; private set; } = 0.45f;
}
