using UnityEngine;

public class MechaFlightState : MechaAirborneState
{
    public MechaFlightState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.FlightControl;
        SetMovementSpeed(Data.AirborneData.AirSpeed);
        PlayAnimation(Data.AirborneData.FlightData.Animation);

        // 贴地起飞时给最小上升速度，避免被 GroundFloat 吸回地面。
        if (stateMachine.MechaPlayer.Thruster.IsGrounded)
        {
            float takeoff = Data.AirborneData.FlightData.TakeoffVerticalSpeed;
            float currentY = stateMachine.MechaPlayer.Rigidbody.linearVelocity.y;
            if (currentY < takeoff)
            {
                stateMachine.MechaPlayer.Thruster.SetVerticalVelocity(takeoff);
            }
        }
    }

    protected override void OnAirborneUpdate()
    {
        // 贴地且不在爬升即捕获（按住 Space 起飞/爬升不捕，否则起飞首帧会被探针抓回）。
        if (stateMachine.MechaPlayer.Thruster.IsGrounded
            && stateMachine.ReusableData.Intent.Vertical != VerticalIntent.Ascend)
        {
            if (TrySwitchToSprintOnLanding())
            {
                return;
            }

            // 受控下降一律软着陆。
            stateMachine.ChangeState(stateMachine.LightLandingState);
            return;
        }

        if (stateMachine.ReusableData.Intent.Vertical == VerticalIntent.None)
        {
            stateMachine.ChangeState(stateMachine.FallingState);
        }
    }
}
