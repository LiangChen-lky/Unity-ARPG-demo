using UnityEngine;

public class MechaFlightState : MechaMovementState
{
    public MechaFlightState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.FlightControl;

        // 贴地起飞时给最小上升速度，避免被 GroundFloat 吸回地面。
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

    }
}
