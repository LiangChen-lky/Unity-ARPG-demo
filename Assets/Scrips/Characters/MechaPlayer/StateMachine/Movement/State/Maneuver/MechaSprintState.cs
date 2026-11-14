using UnityEngine;

public class MechaSprintState : MechaMovementState
{
    // 连续无移动输入的累计时长，用于区分「换向空档」与「松手」。
    private float inputClearedDuration;

    public MechaSprintState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        inputClearedDuration = 0f;
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();
        SetMovementSpeed(Data.ManeuverData.SprintData.Speed);

        // 冲刺循环动画。
        PlayAnimation(Data.ManeuverData.SprintData.Animation);
    }

    public override void Update()
    {
        base.Update();

        if (TryEnterDash())
        {
            return;
        }

        // Space 优先于停步判定，与 GroundedState 同序。
        if (TrySwitchToFlightFromAscend())
        {
            return;
        }

        TryExitOnInputCleared();
    }

    // 换向时按键有先后，连续清零超宽限才算松手。
    private void TryExitOnInputCleared()
    {
        if (HasMovementInput())
        {
            inputClearedDuration = 0f;
            return;
        }

        inputClearedDuration += Time.deltaTime;
        if (inputClearedDuration < Data.ManeuverData.SprintData.ExitInputGrace)
        {
            return;
        }

        stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
    }
}
