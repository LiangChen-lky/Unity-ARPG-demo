using UnityEngine;

public class MechaFlightState : MechaMovementState
{
    public MechaFlightState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.FlightControl;
        SetMovementSpeed(stateMachine.MechaPlayer.Data.HorizontalData.AirSpeed);

        // 贴地起飞时给最小上升速度，避免被 GroundFloat 吸回地面。
        if (stateMachine.MechaPlayer.Thruster.IsGrounded)
        {
            float takeoff = stateMachine.MechaPlayer.Data.VerticalData.TakeoffVerticalSpeed;
            float currentY = stateMachine.MechaPlayer.Rigidbody.linearVelocity.y;
            if (currentY < takeoff)
            {
                stateMachine.MechaPlayer.Thruster.SetVerticalVelocity(takeoff);
            }
        }
    }

    public override void Update()
    {
        base.Update();

        // 空中也可点火冲刺。
        if (ThrottleEdge)
        {
            stateMachine.ChangeState(stateMachine.DashState);
            return;
        }

        VerticalIntent vertical = stateMachine.ReusableData.Intent.Vertical;
        if (vertical == VerticalIntent.None)
        {
            stateMachine.ChangeState(stateMachine.FallingState);
            return;
        }

    }
}
