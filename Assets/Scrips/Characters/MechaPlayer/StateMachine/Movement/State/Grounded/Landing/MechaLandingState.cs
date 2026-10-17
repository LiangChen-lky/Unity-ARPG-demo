using Animancer;

public abstract class MechaLandingState : MechaGroundedState
{
    private AnimancerState landingAnimationState;

    public MechaLandingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected abstract ClipTransition LandAnimation { get; }

    public override void Enter()
    {
        base.Enter();

        // 落地即收速。
        SetMovementSpeed(0f);
        stateMachine.MechaPlayer.Thruster.ClearHorizontalVelocity();
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();

        // 每次进态都从头播落地动画。
        landingAnimationState = PlayAnimationFromStart(LandAnimation);
        landingAnimationState.Events(this).OnEnd = OnLandingAnimationEnded;
    }

    public override void Exit()
    {
        // 解绑旧动画的 OnEnd。
        if (landingAnimationState != null)
        {
            landingAnimationState.Events(this).OnEnd = null;
            landingAnimationState = null;
        }

        base.Exit();
    }

    private void OnLandingAnimationEnded()
    {
        stateMachine.ChangeState(stateMachine.IdlingState);
    }
}
