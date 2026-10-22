using Animancer;

public abstract class MechaFireState : IState
{
    protected readonly MechaFiringStateMachine StateMachine;

    protected MechaFireState(MechaFiringStateMachine stateMachine)
    {
        StateMachine = stateMachine;
    }

    protected MechaFiringData FiringData => StateMachine.MechaPlayer.Data.FiringData;

    protected AnimancerLayer Layer => StateMachine.MechaPlayer.Animancer.Layers[MechaFiringStateMachine.LayerIndex];

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput() { }

    public virtual void Update() { }

    public virtual void PhysicsUpdate() { }
}
