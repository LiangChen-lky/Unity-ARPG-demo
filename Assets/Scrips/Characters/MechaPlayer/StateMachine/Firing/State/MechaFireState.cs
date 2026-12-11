using Animancer;

public abstract class MechaFireState : IState
{
    protected readonly MechaFiringStateMachine StateMachine;

    protected MechaFireState(MechaFiringStateMachine stateMachine)
    {
        StateMachine = stateMachine;
    }

    protected MechaFiringData FiringData => StateMachine.Agent.Data.FiringData;

    protected AnimancerLayer Layer => StateMachine.Agent.Animancer.Layers[MechaFiringStateMachine.LayerIndex];

    protected MechaRuntimeData RuntimeData => StateMachine.Agent.RuntimeData;

    protected MechaIntent Intent => RuntimeData.Intent;

    protected bool FireEdge { get; private set; }

    public virtual void Enter() { }

    public virtual void Exit() { }

    public virtual void HandleInput()
    {
        // 比较并记录开火电平。
        bool fireHeld = Intent.FireHeld;
        FireEdge = fireHeld && !RuntimeData.WasFireHeld;
        RuntimeData.WasFireHeld = fireHeld;
    }

    public virtual void Update()
    {
        // 驱动上半身瞄准约束跟随开火层权重。
        StateMachine.FiringAim?.Update();
    }

    public virtual void PhysicsUpdate() { }
}
