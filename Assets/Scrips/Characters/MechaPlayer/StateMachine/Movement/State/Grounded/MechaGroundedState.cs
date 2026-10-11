public class MechaGroundedState : MechaMovementState
{
    public MechaGroundedState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.GroundFloat;
    }

    public override void Update()
    {
        base.Update();

        // Space 优先于掉落判定。
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        // 走下平台、探针打空 → 进 Fall。
        if (TrySwitchToFallIfAirborne())
        {
            return;
        }

        OnGroundedUpdate();
    }

    protected virtual void OnGroundedUpdate() { }

    protected bool TrySwitchToFlightFromAscend()
    {
        if (stateMachine.ReusableData.Intent.Vertical != VerticalIntent.Ascend)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.FlightState);
        return true;
    }

    protected bool TrySwitchToFallIfAirborne()
    {
        if (stateMachine.MechaPlayer.Thruster.IsGrounded)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.FallingState);
        return true;
    }
}
