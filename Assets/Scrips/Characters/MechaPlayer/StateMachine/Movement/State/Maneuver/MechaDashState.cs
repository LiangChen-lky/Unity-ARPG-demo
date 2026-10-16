using Animancer;
using UnityEngine;

// 冲刺：用自己的速度沿入场方向推一段（有输入跟输入转），时长由 DashData.Animation 决定，结束按有无输入分流。
public class MechaDashState : MechaMovementState
{
    private AnimancerState dashingAnimationState;
    private Vector3 dashDirection;
    private float dashSpeed;
    private int consecutiveDashes;
    private float startTime;

    public MechaDashState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();

        MechaDashData dashData = Data.ManeuverData.DashData;
        dashSpeed = dashData.Speed;
        dashDirection = HasMovementInput() ? GetMovementDirection() : GetNoseDirection();
        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(dashDirection * dashSpeed);

        dashingAnimationState = PlayAnimationFromStart(dashData.Animation);
        dashingAnimationState.Events(this).OnEnd = FinishDash;

        UpdateConsecutiveDashes();
        startTime = Time.time;
    }

    public override void Exit()
    {
        // 清掉 OnEnd，避免迟到回调再切状态。
        dashingAnimationState.Events(this).OnEnd = null;
        dashingAnimationState = null;
        base.Exit();
    }

    public override void PhysicsUpdate()
    {
        // 自己推自己：有输入就跟着输入转向并换向，没输入保持入场方向。
        Rotate();
        Vector3 direction = HasMovementInput() ? GetMovementDirection() : dashDirection;
        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(direction * dashSpeed);
    }

    private void UpdateConsecutiveDashes()
    {
        MechaDashData dashData = Data.ManeuverData.DashData;

        if (Time.time - startTime >= dashData.TimeToBeConsideredConsecutive)
        {
            consecutiveDashes = 0;
        }

        consecutiveDashes++;
        if (consecutiveDashes < dashData.ConsecutiveDashesLimitAmount)
        {
            return;
        }

        consecutiveDashes = 0;
        stateMachine.ReusableData.DashReadyTime = Time.time + dashData.DashLimitReachedCooldown;
    }

    private void FinishDash()
    {
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.SprintState);
            return;
        }

        stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
    }
}
