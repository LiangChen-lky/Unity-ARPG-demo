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
        // 方向入场锁定，朝向同时对齐。
        SnapRotationToDirection(dashDirection);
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
        // 每步按锁定方向提交水平速度，冲刺期间不受输入转向。
        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(dashDirection * dashSpeed);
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
