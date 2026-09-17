using Animancer;
using UnityEngine;

/// <summary>
/// 收油门：播停步片并用烘焙曲线驱动水平位移（经 MechaMotionCurve → Thruster）。
/// 结束只听 Animancer OnEnd；进 Idle 时由 Thruster 清水平速，不再用速度阈值提前离场。
/// </summary>
public class MechaStoppingState : MechaMovementState
{
    private AnimancerState stoppingAnimationState;

    public MechaStoppingState(MechaMovementStateMachine stateMachine) : base(stateMachine) { }

    public override void Enter()
    {
        base.Enter();

        AnimationMotionData motionData = GetStopMotionForCurrentSpeed();
        stoppingAnimationState = PlayAnimation(motionData);

        // 锁定入场水平方向；几乎静止时退回机头前向，避免 Begin 对零方向抛异常。
        Vector3 direction = GetHorizontalVelocity();
        if (direction.sqrMagnitude <= Mathf.Epsilon)
        {
            direction = stateMachine.Player.Rigidbody.rotation * Vector3.forward;
            direction.y = 0f;
        }

        MechaMotionCurve curve = stateMachine.Player.MotionCurve;
        curve.Begin(motionData, direction);
        stateMachine.Player.Thruster.BindCurve(curve);

        stoppingAnimationState.Events(this).OnEnd = OnStoppingAnimationEnded;
    }

    public override void Exit()
    {
        if (stoppingAnimationState != null)
        {
            // 中途有输入离场时清掉 OnEnd，避免迟到回调再切 Idle。
            stoppingAnimationState.Events(this).OnEnd = null;
        }

        stateMachine.Player.Thruster.UnbindCurve();
        stateMachine.Player.MotionCurve.Stop();
        stoppingAnimationState = null;
        base.Exit();
    }

    public override void Update()
    {
        base.Update();

        if (HasMovementInput())
        {
            stateMachine.ChangeState(stateMachine.LocomotionState);
            return;
        }

        if (stoppingAnimationState != null)
        {
            stateMachine.Player.MotionCurve.SetNormalizedTime(stoppingAnimationState.NormalizedTime);
        }
    }

    public override void PhysicsUpdate()
    {
        // 无输入时基类 Move 不提交连续候选；水平由绑定曲线经 Thruster 写入。
        base.PhysicsUpdate();
    }

    private void OnStoppingAnimationEnded()
    {
        stateMachine.ChangeState(stateMachine.IdlingState);
    }

    private AnimationMotionData GetStopMotionForCurrentSpeed()
    {
        float speed = GetHorizontalVelocity().magnitude;
        float walk = stateMachine.Player.Data.HorizontalData.WalkSpeed;
        float run = stateMachine.Player.Data.HorizontalData.RunSpeed;
        float midpoint = (walk + run) * 0.5f;

        return speed >= midpoint
            ? LocomotionAnimData.RunStopMotion
            : LocomotionAnimData.WalkStopMotion;
    }
}
