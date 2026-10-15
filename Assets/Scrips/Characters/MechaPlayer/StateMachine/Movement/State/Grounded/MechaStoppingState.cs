using Animancer;
using UnityEngine;

public class MechaStoppingState : MechaGroundedState
{
    private AnimancerState stoppingAnimationState;

    public MechaStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();

        AnimationMotionData motionData = GetStopMotionForCurrentSpeed();
        stoppingAnimationState = PlayAnimation(motionData);

        // 锁定入场方向；几乎静止时退回机头前向。
        Vector3 direction = GetHorizontalVelocity();
        if (direction.sqrMagnitude <= Mathf.Epsilon)
        {
            direction = stateMachine.MechaPlayer.Rigidbody.rotation * Vector3.forward;
            direction.y = 0f;
        }

        stateMachine.MechaPlayer.CurveSampler.Begin(motionData, direction, stoppingAnimationState.NormalizedTime);

        stoppingAnimationState.Events(this).OnEnd = OnStoppingAnimationEnded;
    }

    public override void Exit()
    {
        if (stoppingAnimationState != null)
        {
            // 清掉 OnEnd，避免迟到回调再切 Idle。
            stoppingAnimationState.Events(this).OnEnd = null;
        }

        stateMachine.MechaPlayer.CurveSampler.Stop();
        stoppingAnimationState = null;
        base.Exit();
    }

    protected override void OnGroundedUpdate()
    {
        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
            return;
        }

        if (stoppingAnimationState != null)
        {
            stateMachine.MechaPlayer.CurveSampler.SetNormalizedTime(stoppingAnimationState.NormalizedTime);
        }
    }

    private void OnStoppingAnimationEnded()
    {
        stateMachine.ChangeState(stateMachine.IdlingState);
    }

    private AnimationMotionData GetStopMotionForCurrentSpeed()
    {
        float speed = GetHorizontalVelocity().magnitude;
        float walk = stateMachine.MechaPlayer.Data.HorizontalData.WalkSpeed;
        float run = stateMachine.MechaPlayer.Data.HorizontalData.RunSpeed;
        float midpoint = (walk + run) * 0.5f;

        return speed >= midpoint
            ? AnimData.RunStopMotion
            : AnimData.WalkStopMotion;
    }
}
