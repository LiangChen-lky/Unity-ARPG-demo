using UnityEngine;

// 持续疾跑：有输入转向 + BoostSpeed，零输入沿机头维持；DashGate 高度保持。
public class MechaSprintState : MechaMovementState
{
    public MechaSprintState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();
        SetMovementSpeed(stateMachine.MechaPlayer.Data.HorizontalData.BoostSpeed);

        // 从 Dash 切来时停掉曲线，水平改由本态输入驱动。
        stateMachine.MechaPlayer.CurveSampler.Stop();
    }

    public override void Update()
    {
        base.Update();

        if (stateMachine.ReusableData.Intent.ThrottleHeld)
        {
            return;
        }

        stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
    }

    public override void PhysicsUpdate()
    {
        if (HasMovementInput())
        {
            Rotate();
            Move();
            return;
        }

        // 零输入沿机头维持 Boost。
        Vector3 forward = stateMachine.MechaPlayer.Rigidbody.rotation * Vector3.forward;
        forward.y = 0f;
        forward.Normalize();
        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(forward * GetMovementSpeed());
    }
}
