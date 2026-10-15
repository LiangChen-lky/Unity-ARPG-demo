public class MechaGroundedState : MechaMovementState
{
    public MechaGroundedState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected MechaGroundedData GroundedData => Data.GroundedData;

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.GroundFloat;
    }

    public override void Update()
    {
        base.Update();

        // 贴地状态油门边沿优先：可直接点火冲刺。
        if (ThrottleEdge)
        {
            stateMachine.ChangeState(stateMachine.DashState);
            return;
        }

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
}
