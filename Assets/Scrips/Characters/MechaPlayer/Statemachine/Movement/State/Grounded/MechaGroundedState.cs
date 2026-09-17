/// <summary>
/// 仅贴地状态的共用基类：Idle / Locomotion / Stopping。
/// 统一 GroundFloat、Space → Flight，以及走下平台（Probe 打空）→ Fall。
/// 地空共用的 Dash/Sprint 不挂在这里。
/// </summary>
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

        // Space 优先于掉落：贴地起跳进 Flight，而不是先被判成 Fall。
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        // 走下平台等：仍挂着 Grounded 但探针已打空 → 进 Fall 才有重力。
        if (TrySwitchToFallIfAirborne())
        {
            return;
        }

        OnGroundedUpdate();
    }

    // 子类写贴地专属转移（走/停/待机），不要再各自判 Space / 离地。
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
        if (stateMachine.Player.Thruster.IsGrounded)
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.FallingState);
        return true;
    }
}
