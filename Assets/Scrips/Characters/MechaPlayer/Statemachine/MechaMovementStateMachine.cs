using UnityEngine;

/// <summary>
/// 机娘移动状态机：只持有状态与跨状态复用数据，不含任何移动规则。
/// 复用共享 StateMachine 基类的流转，不再另写一套切换逻辑。
/// </summary>
public class MechaMovementStateMachine : StateMachine
{
    public MechaPlayer Player { get; }

    // 本帧移动输入，由状态基类在 HandleInput 阶段写入，供同一帧的 Update/PhysicsUpdate 使用。
    public Vector2 MovementInput { get; set; }

    // 跨状态复用数据：状态切换不重置，阻尼状态靠它活下来。
    // 本轮先把 MovementInput 留在状态机上，Task 4 引入结构化意图时会一并搬进来。
    public MechaReusableData ReusableData { get; }

    // 调试 HUD 用：IState 没有名字，取实现类型名即可，不为此给接口加成员。
    public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;

    public MechaIdlingState IdlingState { get; }
    public MechaMovingState MovingState { get; }
    public MechaStoppingState StoppingState { get; }

    public MechaMovementStateMachine(MechaPlayer player)
    {
        Player = player;
        ReusableData = new MechaReusableData();

        IdlingState = new MechaIdlingState(this);
        MovingState = new MechaMovingState(this);
        StoppingState = new MechaStoppingState(this);
    }
}
