public class MechaMovementStateMachine : StateMachine
{
    public MechaPlayer MechaPlayer { get; }

    public MechaInputReader IntentReader { get; }

    public MechaReusableData ReusableData { get; }

    public MechaIdlingState IdlingState { get; }
    public MechaLocomotionState LocomotionState { get; }
    public MechaStoppingState StoppingState { get; }
    public MechaFlightState FlightState { get; }
    public MechaFallingState FallingState { get; }

    public string CurrentStateName => currentState == null ? "-" : currentState.GetType().Name;

    public MechaMovementStateMachine(MechaPlayer player)
    {
        MechaPlayer = player;
        ReusableData = new MechaReusableData();
        IntentReader = new MechaInputReader(player.Input.MechaActions, player.Data.HorizontalData);

        IdlingState = new MechaIdlingState(this);
        LocomotionState = new MechaLocomotionState(this);
        StoppingState = new MechaStoppingState(this);
        FlightState = new MechaFlightState(this);
        FallingState = new MechaFallingState(this);
    }
}
