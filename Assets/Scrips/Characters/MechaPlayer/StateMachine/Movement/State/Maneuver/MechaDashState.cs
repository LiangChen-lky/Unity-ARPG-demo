using UnityEngine;

// 冲刺脉冲：锁定入场方向回放 Dash 曲线，期间不可打断，结束接 Sprint 或停步。
public class MechaDashState : MechaMovementState
{
    private float normalizedTime;
    private float bakedDuration;

    public MechaDashState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();

        AnimationMotionData motionData = Data.ManeuverData.DashData.Motion;
        stateMachine.MechaPlayer.CurveSampler.Begin(motionData, GetEntryDirection(), 0f);
        bakedDuration = motionData.BakedDuration;
        normalizedTime = 0f;
    }

    public override void Exit()
    {
        stateMachine.MechaPlayer.CurveSampler.Stop();
        base.Exit();
    }

    public override void Update()
    {
        base.Update();

        // 占位曲线无动画：用 timer 推进归一化时间。
        normalizedTime += Time.deltaTime / bakedDuration;
        stateMachine.MechaPlayer.CurveSampler.SetNormalizedTime(normalizedTime);

        if (normalizedTime < 1f)
        {
            return;
        }

        if (stateMachine.ReusableData.Intent.ThrottleHeld)
        {
            stateMachine.ChangeState(stateMachine.SprintState);
            return;
        }

        stateMachine.ChangeState(stateMachine.ManeuverStoppingState);
    }
}
