public abstract class StateMachine
{
    protected IState currentState;

    public void HandleInput()
    {
        currentState?.HandleInput();
    }
    
    public void Update()
    {
        currentState?.Update();
    }

    public void PhysicsUpdate()
    {
        currentState?.PhysicsUpdate();
    }

    
    public virtual void ChangeState(IState newState)
    {
        if (newState != null)
        {
            currentState?.Exit();
            currentState = newState;
            currentState.Enter();
        }
    }
}
