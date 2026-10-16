using System;

public class MechaMovementStateMachine : StateMachine
{
    public MechaPlayer MechaPlayer { get; }

    public MechaInputReader IntentReader { get; }

    public MechaReusableData ReusableData { get; }

    public MechaIdlingState IdlingState { get; }
    public MechaWalkingState WalkingState { get; }
    public MechaRunningState RunningState { get; }
    public MechaWalkStoppingState WalkStoppingState { get; }
    public MechaRunStoppingState RunStoppingState { get; }
    public MechaFlightState FlightState { get; }
    public MechaFallingState FallingState { get; }
    public MechaLightLandingState LightLandingState { get; }
    public MechaHardLandingState HardLandingState { get; }
    public MechaDashState DashState { get; }
    public MechaSprintState SprintState { get; }
    public MechaManeuverStoppingState ManeuverStoppingState { get; }

    public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;

    public MechaMovementStateMachine(MechaPlayer player)
    {
        MechaPlayer = player;
        ReusableData = new MechaReusableData();
        IntentReader = new MechaInputReader(player.Input.MechaActions, player.Data.InputData);

        IdlingState = new MechaIdlingState(this);
        WalkingState = new MechaWalkingState(this);
        RunningState = new MechaRunningState(this);
        WalkStoppingState = new MechaWalkStoppingState(this);
        RunStoppingState = new MechaRunStoppingState(this);
        FlightState = new MechaFlightState(this);
        FallingState = new MechaFallingState(this);
        LightLandingState = new MechaLightLandingState(this);
        HardLandingState = new MechaHardLandingState(this);
        DashState = new MechaDashState(this);
        SprintState = new MechaSprintState(this);
        ManeuverStoppingState = new MechaManeuverStoppingState(this);
    }

    // 贴地且有输入时按请求档选状态：档位只在状态机里映射成状态。
    public IState GetLocomotionState(MoveGear gear)
    {
        switch (gear)
        {
            case MoveGear.Walk:
                return WalkingState;

            case MoveGear.Run:
                return RunningState;

            default:
                throw new InvalidOperationException(
                    nameof(MechaMovementStateMachine) + " 在没有移动请求时不该选移动状态。");
        }
    }
}
