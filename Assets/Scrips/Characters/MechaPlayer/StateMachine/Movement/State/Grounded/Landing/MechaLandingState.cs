using Animancer;

public abstract class MechaLandingState : MechaGroundedState
{
    private AnimancerState landingAnimationState;

    public MechaLandingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected abstract ClipTransition LandAnimation { get; }

    public override void Enter()
    {
        base.Enter();

        // 落地即收速：水平归零，竖直交给 GroundFloat。
        SetMovementSpeed(0f);
        stateMachine.MechaPlayer.Thruster.ClearHorizontalVelocity();
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();

        // 落地动画可重复触发（连续跳跃、Dash 接落地），每次进入状态都必须从头播放。
        landingAnimationState = PlayAnimationFromStart(LandAnimation);
        landingAnimationState.Events(this).OnEnd = OnLandingAnimationEnded;
    }

    public override void Exit()
    {
        // 落地动画被其他状态提前打断时，旧动画不得在淡出结束后再次切换 HFSM。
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
