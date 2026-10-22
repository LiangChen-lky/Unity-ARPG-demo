using Animancer;

public class MechaFireShootingState : MechaFireState
{
    private AnimancerState shootingState;

    public MechaFireShootingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        shootingState = Layer.Play(FiringData.Animation, FiringData.Animation.FadeDuration, FadeMode.FromStart);
        shootingState.Events(this).OnEnd = OnShootingEnded;
    }

    public override void Exit()
    {
        if (shootingState != null)
        {
            shootingState.Events(this).OnEnd = null;
            shootingState = null;
        }

        // 淡出层，避免上半身卡在剪辑末帧。
        Layer.StartFade(0f, FiringData.Animation.FadeDuration);
    }

    private void OnShootingEnded()
    {
        StateMachine.ChangeState(StateMachine.IdlingState);
    }
}
