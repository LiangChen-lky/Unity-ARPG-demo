using Animancer;
using UnityEngine;

public class MechaDashState : MechaMovementState
{
    private AnimancerState dashingAnimationState;
    private Vector3 dashDirection;
    private MechaDashData dashData;
    private float entrySpeed;
    private float handoffSpeed;
    private float accelDuration;
    private float decelDuration;

    public MechaDashState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();
        stateMachine.ReusableData.VerticalPolicy = MechaVerticalPolicy.DashGate;
        stateMachine.MechaPlayer.Thruster.ClearVerticalVelocity();

        dashData = Data.ManeuverData.DashData;
        dashDirection = HasMovementInput() ? stateMachine.ReusableData.Intent.Move : GetNoseDirection();
        // 方向入场锁定，朝向同时对齐。
        SnapRotationToDirection(dashDirection);
        entrySpeed = GetHorizontalVelocity().magnitude;
        handoffSpeed = Data.ManeuverData.SprintData.Speed;

        dashingAnimationState = PlayAnimationFromStart(dashData.Animation);
        dashingAnimationState.Events(this).OnEnd = FinishDash;
        ResolveRampDurations(dashingAnimationState.Length);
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
        if (dashingAnimationState == null)
        {
            return;
        }

        float elapsed = dashingAnimationState.Time;
        float clipLength = dashingAnimationState.Length;
        float speed = dashData.PeakSpeed;

        if (elapsed < accelDuration)
        {
            speed = Ramp(entrySpeed, dashData.PeakSpeed, accelDuration, elapsed);
        }
        else if (elapsed > clipLength - decelDuration)
        {
            speed = Ramp(dashData.PeakSpeed, handoffSpeed, decelDuration, elapsed - (clipLength - decelDuration));
        }

        stateMachine.MechaPlayer.Thruster.SetHorizontalVelocity(dashDirection * speed);
    }

    // 两段斜坡装不进剪辑时按比例压缩，入状态时算一次；下限是两个物理步，否则加速段会被采样跳过。
    private void ResolveRampDurations(float clipLength)
    {
        float floor = 2f * Time.fixedDeltaTime;
        accelDuration = Mathf.Max(dashData.AccelDuration, floor);
        decelDuration = Mathf.Max(dashData.DecelDuration, floor);

        float total = accelDuration + decelDuration;
        if (total > clipLength && total > 0f)
        {
            float scale = clipLength / total;
            accelDuration *= scale;
            decelDuration *= scale;
        }
    }

    private static float Ramp(float from, float to, float duration, float elapsed)
    {
        if (duration <= 0f)
        {
            return to;
        }

        return Mathf.MoveTowards(from, to, Mathf.Abs(to - from) / duration * elapsed);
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
