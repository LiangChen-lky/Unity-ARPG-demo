using System;
using UnityEngine;

[Serializable]
public class MechaVerticalData
{
    [field: Header("重力与缓降（Fall / Ballistic；机动族离地同用）")]
    [field: Tooltip("Fall 时 Thruster 施加的等效重力（负值向下）。不影响 Flight 的 Ascend/Descend。机动族（Dash / Sprint / 机动停）离地时同用这一项。PhysX useGravity 保持关闭。")]
    [field: SerializeField]
    public float Gravity { get; private set; } = -9.81f;

    [field: Tooltip("Fall 终端下落速度幅度（更负会被钳住），同时是机动族离地后的终端速度。下落手感主要调这个，不是 Gravity。")]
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
}
