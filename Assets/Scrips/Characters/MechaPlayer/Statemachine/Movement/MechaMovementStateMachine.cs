/// <summary>
/// 机娘移动状态机：只持有状态与跨状态复用数据，不含任何移动规则。
/// 复用共享 StateMachine 基类的流转，不再另写一套切换逻辑。
/// </summary>
public class MechaMovementStateMachine : StateMachine
{
    public MechaPlayer Player { get; }

    // 输入映射层：唯一接触 MechaActions 的地方，由状态基类在 HandleInput 阶段每帧采样一次。
    public MechaInputReader IntentReader { get; }

    // 跨状态复用数据：状态切换不重置，阻尼状态与「本帧意图」都活在这里。
    public MechaReusableData ReusableData { get; }

    public MechaIdlingState IdlingState { get; }
    public MechaLocomotionState LocomotionState { get; }
    public MechaStoppingState StoppingState { get; }
    public MechaFlightState FlightState { get; }
    public MechaFallingState FallingState { get; }

    // 调试 HUD 用：IState 没有名字，取实现类型名即可，不为此给接口加成员。
    public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;

    public MechaMovementStateMachine(MechaPlayer player)
    {
        Player = player;
        ReusableData = new MechaReusableData();
        // 组合根在构造状态机之前已经 EnsureInitialized，这里取到的是可用的 MechaActions。
        IntentReader = new MechaInputReader(player.Input.MechaActions, player.Data.HorizontalData);

        IdlingState = new MechaIdlingState(this);
        LocomotionState = new MechaLocomotionState(this);
        StoppingState = new MechaStoppingState(this);
        FlightState = new MechaFlightState(this);
        FallingState = new MechaFallingState(this);
    }
}
