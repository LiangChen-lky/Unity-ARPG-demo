public class MechaFireIdlingState : MechaFireState
{
    public MechaFireIdlingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void HandleInput()
    {
        base.HandleInput();

        if (!FireEdge)
        {
            return;
        }

        if (StateMachine.Agent.MovementStateMachine.CurrentState is MechaDashState or MechaStoppingState)
        {
            return;
        }

        // 切换到射击状态。
        StateMachine.ChangeState(StateMachine.ShootingState);
    }
}
