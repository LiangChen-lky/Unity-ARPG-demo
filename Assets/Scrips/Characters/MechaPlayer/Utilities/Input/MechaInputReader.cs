using UnityEngine;

/// <summary>
/// 机娘输入映射层：把设备输入翻译成结构化意图（设计 §3.5）。
/// 它是唯一接触 MechaActions 的地方，也是唯一知道玩家在用什么设备的层：
/// 键鼠没有摇杆幅度，走行靠 WalkToggle 开关表达；手柄半推摇杆本身就落在走行区间。
/// 两条通道在这里合成一个与设备无关的判据，运动层于是只对枚举做 switch，不会长出按设备分支的 if。
/// 它不是 MonoBehaviour——没有自己的生命周期，由状态机持有、在 HandleInput 阶段每帧轮询一次；
/// 也不订阅任何输入回调，订阅会把「本帧意图」拆成散落在不同时间点上的碎片。
/// </summary>
public class MechaInputReader
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaHorizontalData horizontalData;

    // 走行意图开关（键鼠专用）。「按一下翻一次」是边沿语义，只有设备侧知道它翻没翻，
    // 所以翻转与翻转之后的状态都留在这一层，运动层只看到「1 档 / 2 档」这个结果。
    // 它表达的是「玩家要慢走」这个意图而不是设备状态，因此切到手柄后继续有效，不需要按设备清理。
    private bool shouldWalk;

    public MechaInputReader(PlayerInputAction.MechaActions mechaActions, MechaHorizontalData horizontalData)
    {
        this.mechaActions = mechaActions;
        this.horizontalData = horizontalData;
    }

    /// <summary>采样本帧意图。每帧读一次，同一帧内的所有物理步都吃这一份。</summary>
    public MechaIntent Read()
    {
        if (mechaActions.WalkToggle.WasPressedThisFrame())
        {
            shouldWalk = !shouldWalk;
        }

        Vector2 move = mechaActions.Movement.ReadValue<Vector2>();

        // 幅度只交给 ResolveTier 判档这一次；Move 传归一化结果，否则运动层的「方向 × 速度」
        // 会再乘一次幅度——手柄半推会得到半速，档位与速度两个通道就互相污染了。
        return new MechaIntent(
            move.normalized,
            ResolveTier(move),
            mechaActions.Throttle.IsPressed(),
            ResolveVertical());
    }

    // 走行判据与设备无关：幅度落在走行区间（手柄半推）或键鼠开关开着，都是 1 档。
    // 键鼠 WASD 恒为 ±1，幅度分支永不触发；手柄满推越过阈值直接进 2 档。
    // 档位只在这里判定，运动层不再自己比阈值——否则「走 / 跑」的定义会散成两处。
    private SpeedTier ResolveTier(Vector2 move)
    {
        if (move == Vector2.zero)
        {
            return SpeedTier.Idle;
        }

        return move.magnitude < horizontalData.WalkInputThreshold || shouldWalk
            ? SpeedTier.Walk
            : SpeedTier.Run;
    }

    // 上升与下压同时按下时上升优先。枚举已经让这种组合无法被表达，冲突规则只需要存在这一处。
    private VerticalIntent ResolveVertical()
    {
        if (mechaActions.Ascend.IsPressed())
        {
            return VerticalIntent.Ascend;
        }

        return mechaActions.Descend.IsPressed() ? VerticalIntent.Descend : VerticalIntent.None;
    }
}
