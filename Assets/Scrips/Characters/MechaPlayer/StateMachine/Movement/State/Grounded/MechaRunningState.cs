// 跑档：跑速 + 跑循环，松手进跑停。
public class MechaRunningState : MechaLocomotionState
{
    public MechaRunningState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    protected override MoveGear Gear => MoveGear.Run;

    protected override MechaStoppingState StoppingState => stateMachine.RunStoppingState;

    public override void Enter()
    {
        base.Enter();
        SetMovementSpeed(stateMachine.MechaPlayer.Data.HorizontalData.RunSpeed);
        PlayAnimation(AnimData.RunAnimation);
    }
}
