using Animancer;

public class MechaFireShootingState : MechaFireState
{
    private AnimancerState shootingState;
    private bool fired;

    public MechaFireShootingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        fired = false;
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

    public override void Update()
    {
        base.Update();

        if (fired || shootingState == null)
        {
            return;
        }

        // 剪辑还没走到抬枪帧就不出膛，否则子弹早于动作。
        if (shootingState.NormalizedTime < FiringData.ShootTime)
        {
            return;
        }

        // 在射击时机发射弹丸。
        fired = true;
        StateMachine.Agent.Weapon?.Fire(StateMachine.Agent.AttackTargetPosition);
    }

    private void OnShootingEnded()
    {
        StateMachine.ChangeState(StateMachine.IdlingState);
    }
}
