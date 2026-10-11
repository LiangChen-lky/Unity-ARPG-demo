/// <summary>
/// 垂直物理政策：状态只切换政策，Thruster 每物理步按政策写 Y（grill 2026-09-17）。
/// 放在 Physics 下：它是运行时模式契约，不是 SO 可调数据。
/// </summary>
public enum MechaVerticalPolicy
{
    // 贴地吸附（Idle / Locomotion / Stopping）。
    GroundFloat = 0,

    // 空中可控：Ascend/Descend 直接推向目标 vy（Flight；不叠 Gravity）。
    FlightControl = 1,

    // 自由落体 + 缓降钳速（Fall）。
    Ballistic = 2,

    // Dash 门控：重力项关闭，仅 Ascend 时给升力；未 Ascend 则 vy=0 保高度。
    DashGate = 3,
}
