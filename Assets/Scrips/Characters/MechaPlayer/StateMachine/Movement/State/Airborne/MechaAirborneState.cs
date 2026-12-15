public abstract class MechaAirborneState : MechaMovementState
{
    public MechaAirborneState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Update()
    {
        base.Update();

        // 处理空中冲刺输入。
        if (TryEnterDash())
        {
            return;
        }

        OnAirborneUpdate();
    }

    // 落地有移动输入即进 Sprint。
    protected bool TrySwitchToSprintOnLanding()
    {
        if (!HasMovementInput())
        {
            return false;
        }

        stateMachine.ChangeState(stateMachine.SprintState);
        return true;
    }

    protected virtual void OnAirborneUpdate() { }
}
