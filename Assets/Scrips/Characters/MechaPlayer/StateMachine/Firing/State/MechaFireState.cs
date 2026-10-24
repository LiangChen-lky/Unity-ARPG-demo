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

    // 每帧让约束权重跟随开火层权重。
    public virtual void Update()
    {
        StateMachine.FiringAim.Update();
    }

    public virtual void PhysicsUpdate() { }
}
