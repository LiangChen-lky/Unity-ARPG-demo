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

    public IState CurrentState => currentState;

    public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;

    // 进入状态后对外通知，订阅者按状态身份决定做什么。
    public event Action<IState> StateEntered;

    public MechaMovementStateMachine(MechaPlayer player)
    {
        MechaPlayer = player;
        ReusableData = new MechaReusableData();
        IntentReader = new MechaInputReader(
            player.Input.MechaActions, player.Data.InputData, player.MainCameraTransform);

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

    public override void ChangeState(IState newState)
    {
        base.ChangeState(newState);

        if (newState != null)
        {
            StateEntered?.Invoke(newState);
        }
    }
}
