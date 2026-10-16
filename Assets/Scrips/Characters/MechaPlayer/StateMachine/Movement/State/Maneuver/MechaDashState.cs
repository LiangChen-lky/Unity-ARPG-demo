using Animancer;
using UnityEngine;

public class MechaDashState : MechaMovementState
{
    private AnimancerState dashingAnimationState;
    private Vector3 dashDirection;
    private float dashSpeed;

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
    }

    public override void Exit()
    {
        // 清掉 OnEnd。
        dashingAnimationState.Events(this).OnEnd = null;
        dashingAnimationState = null;
        base.Exit();
    }

    public override void PhysicsUpdate()
    {
        // 有输入跟输入转向，没输入保持入场方向。
        Rotate();
        Vector3 direction = HasMovementInput() ? GetMovementDirection() : dashDirection;
        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(direction * dashSpeed);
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
