using UnityEngine;

/// <summary>
/// 空中可控飞行：VerticalPolicy=FlightControl；松 Space → Fall；可水平移动。
/// </summary>
public class MechaFlightState : MechaMovementState
{
    public MechaFlightState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.FlightControl;

        // 贴地切入时给最小上升速，避免仍停在地面效应射程内被下一次 GroundFloat 吸回去。
        if (stateMachine.Player.Thruster.IsGrounded)
        {
            float takeoff = stateMachine.Player.Data.VerticalData.TakeoffVerticalSpeed;
            float currentY = stateMachine.Player.Rigidbody.linearVelocity.y;
            if (currentY < takeoff)
            {
                stateMachine.Player.Thruster.SetVerticalVelocity(takeoff);
            }
        }
    }

    public override void Update()
    {
        base.Update();

        VerticalIntent vertical = stateMachine.ReusableData.Intent.Vertical;
        if (vertical == VerticalIntent.None)
        {
            stateMachine.ChangeState(stateMachine.FallingState);
            return;
        }

        // 空中水平归零不进贴地 Stopping，保留惯性（P0）。
    }
}
