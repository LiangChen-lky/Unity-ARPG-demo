using UnityEngine.InputSystem;

public class MechaFireIdlingState : MechaFireState
{
    public MechaFireIdlingState(MechaFiringStateMachine stateMachine) : base(stateMachine) { }

    // 进待命即退订；不在待命状态时收不到开火回调，门限天然生效。
    public override void Enter()
    {
        Layer.StartFade(0f, 0f);
        StateMachine.MechaPlayer.Input.MechaActions.Fire.started += OnFireStarted;
    }

    public override void Exit()
    {
        StateMachine.MechaPlayer.Input.MechaActions.Fire.started -= OnFireStarted;
    }

    // 冲刺与停步占用了本步的位移权。
    private void OnFireStarted(InputAction.CallbackContext context)
    {
        if (StateMachine.MechaPlayer.MovementStateMachine.CurrentState is MechaDashState or MechaStoppingState)
        {
            return;
        }

        StateMachine.ChangeState(StateMachine.ShootingState);
    }
}
